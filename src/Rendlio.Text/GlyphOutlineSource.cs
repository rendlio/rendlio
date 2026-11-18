using System.Diagnostics.CodeAnalysis;
using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §13's outline service: one resolved face, and each of its glyphs as the path FS-08 §3.1
/// spells — points, glyph origin at <c>(0, 0)</c>, <b>+y down</b> (FS-00 §6) — read from the face's
/// own <c>glyf</c> record with no platform scaler in between.
/// </summary>
/// <remarks>
/// <para>
/// <b>Who asks.</b> FS-03 §8.6 step 5: the IR carries no transform (FS-08 §3.2), so an angled text
/// run is flattened producer-side — layout takes these points, applies the rotation matrix to them
/// and emits <c>fillPath</c> ops. The key is the one a consumer of a shaped run already holds: the
/// <see cref="ResolvedFont"/> behind an <c>IrTextOp.FontId</c> (FS-06 §1's
/// <c>FontResolver.GetFace</c>), a glyph id out of its <c>IrGlyph.Gid</c>, and its
/// <c>IrTextOp.SizePt</c>.
/// </para>
/// <para>
/// <b>Why the outline is read from the record and not asked of a scaler.</b> Not a preference —
/// measured, and measured on the faces FS-06 §2 bundles. The two platform scalers behind
/// <c>SKFont.GetGlyphPath</c> hand back different curves for the same glyph: DirectWrite spells
/// every quadratic as a cubic and Skia folds it back through a single-precision check that fails
/// for larger coordinates, so 150 of Carlito-Regular's 2754 outlines arrive as a cubic FreeType
/// returns as a quadratic — a different curve, and one no rounding of the coordinates repairs. And
/// FreeType works in 26.6 fixed point, which is exact for a 2048-unit em and not for Caladea's
/// 1000: 12, 24, 32 and 59 glyphs of the four Caladea faces rasterised differently on win-x64 and
/// linux-x64 through the scaler route (measured 2026-11-08, FS-07 §11). A <c>glyf</c> record is
/// integers; decoding it is integer arithmetic and the scale below is IEEE binary64 over the same
/// operands on every host, so the coordinates this type returns are the same numbers everywhere.
/// FS-00 §3 R4 is what makes that the requirement rather than a nicety.
/// </para>
/// <para>
/// <b>Nothing is rounded, snapped or tolerated.</b> A coordinate is
/// <c>units × sizePt / unitsPerEm</c> in <see cref="double"/>, the IR's own width, with the y
/// negated for FS-00 §6's downward axis.
/// </para>
/// <para>
/// <b>The fill rule is TrueType's: non-zero winding.</b> Contours are returned in the record's own
/// order and direction, so a consumer emitting <c>IrFillPathOp</c> carries
/// <see cref="IrFillRule.Nonzero"/>; an even-odd fill would hollow out every counter that overlaps
/// its outer contour. Stated here because the segments alone do not carry it.
/// </para>
/// <para>
/// <b>Where it stops: CFF.</b> A face whose outlines are Type 2 charstrings — an <c>OTTO</c> face —
/// carries no <c>glyf</c>, and this service does not read charstrings.
/// <see cref="TryOpen(ResolvedFont, out GlyphOutlineSource)"/> answers <see langword="false"/> for
/// one and the caller decides, which is the same answer <see cref="SfntGlyphSource.TryRead"/>
/// already gives §11 for the same face. No face FS-06 §2 bundles is CFF-flavoured, and §1 admits
/// one only through <c>--fonts-dir</c> or the opt-in system scan, so the case is stated rather than
/// measured — FS-06 §13 and its OPEN-17, whose named remedy is a charstring reader. What a consumer
/// that has no outline to flatten records is its own front's: this one owns no warning code and
/// invents none (FS-00 §15 rule 2).
/// </para>
/// <para>
/// <b>Open once, ask many times.</b> Opening parses the face's directory and its whole <c>loca</c>
/// index; asking for a glyph parses one record. A caller drawing a rotated cell holds one of these
/// per <c>IrFontId</c> rather than one per glyph. The instance holds a window onto
/// <see cref="ResolvedFont.FontBytes"/> and copies nothing, so that array must not be mutated while
/// it lives — it is a fresh array per resolution (FS-06 §2), which is what makes that safe. It owns
/// no unmanaged memory and is not disposable.
/// </para>
/// <para>
/// <b>Thread safety.</b> An instance is immutable once opened — a table window and an offset array,
/// both read-only — and every call allocates its own working state, so one may be shared across
/// threads without a lock. Unlike <see cref="TextShaper"/>, there is no shaping engine underneath
/// with a handle that has to be serialised.
/// </para>
/// </remarks>
/// <example>
/// The call FS-03 §8.6 step 5 makes, once per font id and then once per glyph of the run:
/// <code>
/// if (!GlyphOutlineSource.TryOpen(fonts.GetFace(op.FontId), out GlyphOutlineSource? outlines))
/// {
///     // The face carries no TrueType outlines; §8.6 step 5 has nothing to flatten.
///     return false;
/// }
///
/// foreach (IrGlyph glyph in op.Glyphs)
/// {
///     IReadOnlyList&lt;IrPathSeg&gt; path = outlines.Outline(glyph.Gid, op.SizePt);
///     if (path.Count == 0)
///     {
///         // A space, and every other glyph with no ink. Skipping it is not an optimisation:
///         // FS-08 §3.1 has no empty path, and IrValidator raises EmptyPath for one — so a run
///         // whose every glyph is blank must emit no op at all rather than an op with no segments.
///         continue;
///     }
///
///     // … translate by the pen, rotate, and append to the fillPath op.
/// }
/// </code>
/// </example>
public sealed class GlyphOutlineSource
{
    private readonly SfntGlyphSource _glyphs;

    private GlyphOutlineSource(SfntGlyphSource glyphs, ushort unitsPerEm)
    {
        _glyphs = glyphs;
        UnitsPerEm = unitsPerEm;
    }

    /// <summary><c>head.unitsPerEm</c> — the face's em square in design units, never zero.</summary>
    public int UnitsPerEm { get; }

    /// <summary>
    /// <c>maxp.numGlyphs</c> — one past the highest glyph id
    /// <see cref="Outline(ushort, double)"/> accepts.
    /// </summary>
    public int GlyphCount => _glyphs.GlyphCount;

    /// <summary>
    /// Opens one resolved face for outlines, when its outlines are TrueType ones.
    /// </summary>
    /// <param name="font">The face, as FS-06 §1 resolved it.</param>
    /// <param name="outlines">
    /// The service, or <see langword="null"/> when the face carries no <c>glyf</c>/<c>loca</c> pair.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the face carries TrueType outlines. <see langword="false"/> for a
    /// CFF-flavoured (<c>OTTO</c>) face and for a bare metrics face — see the type's remarks for
    /// what that leaves the caller.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no font bytes.</exception>
    /// <exception cref="FormatException">
    /// The bytes cannot be read as an sfnt, or the face carries exactly one of <c>glyf</c> and
    /// <c>loca</c>, no readable <c>head</c> or <c>maxp</c>, an <c>indexToLocFormat</c> that is
    /// neither 0 nor 1, or a <c>loca</c> that decreases or runs past <c>glyf</c>. FS-06 §1 step 1 is
    /// the boundary that turns an unreadable file into W5007 and skips it.
    /// </exception>
    public static bool TryOpen(ResolvedFont font, [NotNullWhen(true)] out GlyphOutlineSource? outlines)
    {
        ArgumentNullException.ThrowIfNull(font);

        if (font.FontBytes is not { Length: > 0 })
        {
            // The caller's defect, and distinguished from a malformed font on purpose:
            // ResolvedFont documents that it validates none of its members, while bytes that are
            // not an sfnt are the file's problem and become W5007 at FS-06 §1 step 1.
            throw new ArgumentException(
                "The resolved font carries no font bytes to outline.", nameof(font));
        }

        var face = SfntFont.Read(font.FontBytes);
        if (!SfntGlyphSource.TryRead(face, face.ReadGlyphCount(), out SfntGlyphSource? glyphs))
        {
            outlines = null;
            return false;
        }

        outlines = new GlyphOutlineSource(glyphs, face.ReadUnitsPerEm());
        return true;
    }

    /// <summary>
    /// One glyph's outline at a size: FS-08 §3.1's four commands, in points, with the glyph origin
    /// at <c>(0, 0)</c> and +y down (FS-00 §6).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Quadratics are raised to cubics by the exact identity</b>
    /// <c>C1 = P0 + ⅔(P1 − P0)</c>, <c>C2 = P2 + ⅔(P1 − P2)</c> — the same curve, point for point,
    /// not an approximation of it. So no <c>ReportBuilder</c> entry is owed for the raise (FS-00 §3
    /// R2).
    /// TrueType's implied on-curve point midway between two consecutive off-curve ones is the exact
    /// midpoint in design units — a half-integer, which scales like any other coordinate — and a
    /// contour whose first point is off-curve starts at its last on-curve point, or, when it has
    /// none, at the midpoint of its last and first points.
    /// </para>
    /// <para>
    /// <b>The spelling is fixed, and it is the one FS-07 §11 draws.</b> No line back to a contour's
    /// start before its <c>Z</c> — <c>Z</c> draws that edge, also where the record spells it as a
    /// last point repeating the first — and no <c>M</c> for a contour that draws nothing. Both
    /// matter beyond tidiness: the PNG front chooses its anti-aliaser by a path's point count
    /// against its bounds, so an extra point per contour changes pixels, and one spelling is what
    /// makes a glyph's ink a function of the glyph and the size alone.
    /// </para>
    /// <para>
    /// Every call allocates fresh segments. <see cref="IrPathSeg.Args"/> is a mutable array, so a
    /// shared one would let a consumer that bakes a transform into the coordinates — which FS-03
    /// §8.6 step 5 does — move a second consumer's glyph.
    /// </para>
    /// </remarks>
    /// <param name="gid">The glyph id, as the IR carries it; below <see cref="GlyphCount"/>.</param>
    /// <param name="sizePt">The run's em size in points; finite and greater than zero.</param>
    /// <returns>
    /// The outline, in paint order. <b>Empty</b> for a glyph that draws nothing — a space, whose
    /// record the face leaves empty, a glyph FS-06 §11.3 emptied, or contours of single points,
    /// which have no edge. An empty list rather than <see langword="null"/>: "this glyph has no
    /// ink" is an answer, and a caller appending glyph after glyph should not have to spell a null
    /// check per glyph.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sizePt"/> is not a finite number greater than zero, or <paramref name="gid"/>
    /// is not one this face defines.
    /// </exception>
    /// <exception cref="FormatException">
    /// The glyph's record — or a component's — is malformed: it ends inside a field it declares, its
    /// contour end points do not ascend, its flags run past its points, or a composite nests too
    /// deep, grows past the format's point limit, or matches a point neither glyph has.
    /// </exception>
    public IReadOnlyList<IrPathSeg> Outline(ushort gid, double sizePt)
    {
        // IsFinite first: NaN is neither negative nor zero, so ThrowIfNegativeOrZero waves it
        // through and every coordinate below would then be NaN — a path the IR validator rejects
        // far from the call that made it.
        if (!double.IsFinite(sizePt))
        {
            throw new ArgumentOutOfRangeException(
                nameof(sizePt), sizePt, "An em size is a finite number of points (FS-08 §3.1).");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizePt);

        if (gid >= GlyphCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(gid),
                gid,
                $"The face defines {GlyphCount} glyph(s). A glyph id past the face is a wiring "
                + "fault rather than a glyph with no ink, so it is refused instead of drawn as "
                + "nothing (FS-00 §10).");
        }

        GlyphPoints points = new();
        _glyphs.AppendPoints(gid, points);
        if (points.Ends.Count == 0)
        {
            return [];
        }

        List<IrPathSeg> path = [];
        int start = 0;
        foreach (int end in points.Ends)
        {
            AppendContour(path, points, start, end, sizePt);
            start = end + 1;
        }

        return path;
    }

    /// <summary>
    /// Appends one contour to the path, with the start point chosen as every TrueType decomposer
    /// chooses it.
    /// </summary>
    /// <param name="path">The segments so far.</param>
    /// <param name="points">The glyph's decoded points, in design units, y up.</param>
    /// <param name="start">Index of the contour's first point.</param>
    /// <param name="end">Index of its last.</param>
    /// <param name="sizePt">The em size in points.</param>
    private void AppendContour(List<IrPathSeg> path, GlyphPoints points, int start, int end, double sizePt)
    {
        int count = end - start + 1;
        if (count < 2)
        {
            // A contour of one point has no edge. Carlito's gid 2781 is one — the anchor its
            // composites match other components against — and a decomposer emits a move and a close
            // for it, which draw nothing. The point still counted while decoding, so a composite's
            // point matching numbers it as the format does.
            return;
        }

        bool firstOn = points.OnCurve[start];
        bool lastOn = points.OnCurve[end];

        double startX, startY;
        int from, to;
        if (firstOn)
        {
            startX = points.Xs[start];
            startY = points.Ys[start];
            from = start + 1;
            to = end;
        }
        else if (lastOn)
        {
            startX = points.Xs[end];
            startY = points.Ys[end];
            from = start;
            to = end - 1;
        }
        else
        {
            // Every point off-curve: the contour starts at the implied on-curve point between its
            // last and first points.
            startX = (points.Xs[end] + points.Xs[start]) * 0.5;
            startY = (points.Ys[end] + points.Ys[start]) * 0.5;
            from = start;
            to = end;
        }

        // A record may spell its closing edge as a point — an on-curve last point repeating the
        // start; 48 to 71 glyphs of each Carlito face do, one contour each. Z draws that edge, so
        // the point is dropped and the spelling stays the one this type promises.
        while (to >= from && points.OnCurve[to] && points.Xs[to] == startX && points.Ys[to] == startY)
        {
            to--;
        }

        if (to < from)
        {
            // Every point is the start: nothing to draw, and no move for it.
            return;
        }

        path.Add(new IrPathSeg('M', [X(startX, sizePt), Y(startY, sizePt)]));

        // The quadratic's P0 is wherever the pen already is, in design units — tracked rather than
        // read back out of the last segment, so the raise below never has to know how many
        // arguments the command before it carried.
        double currentX = startX;
        double currentY = startY;
        bool pending = false;
        double controlX = 0.0, controlY = 0.0;

        for (int point = from; point <= to; point++)
        {
            double x = points.Xs[point];
            double y = points.Ys[point];
            if (points.OnCurve[point])
            {
                if (pending)
                {
                    AppendQuadratic(path, currentX, currentY, controlX, controlY, x, y, sizePt);
                    pending = false;
                }
                else
                {
                    path.Add(new IrPathSeg('L', [X(x, sizePt), Y(y, sizePt)]));
                }

                currentX = x;
                currentY = y;
            }
            else
            {
                if (pending)
                {
                    // Two off-curve points in a row imply an on-curve point midway between them.
                    double midX = (controlX + x) * 0.5;
                    double midY = (controlY + y) * 0.5;
                    AppendQuadratic(path, currentX, currentY, controlX, controlY, midX, midY, sizePt);
                    currentX = midX;
                    currentY = midY;
                }

                controlX = x;
                controlY = y;
                pending = true;
            }
        }

        if (pending)
        {
            AppendQuadratic(path, currentX, currentY, controlX, controlY, startX, startY, sizePt);
        }

        path.Add(new IrPathSeg('Z', []));
    }

    /// <summary>
    /// Appends one quadratic as the cubic FS-08 §3.1 admits:
    /// <c>C1 = P0 + ⅔(P1 − P0)</c>, <c>C2 = P2 + ⅔(P1 − P2)</c>.
    /// </summary>
    /// <remarks>
    /// The two control points are computed in <b>design units</b> and scaled with the rest, so all
    /// six coordinates of the segment go through one conversion and the identity is spelled the way
    /// FS-06 §13 writes it. It is an identity and not an approximation — the same curve, point for
    /// point — which is why no <c>ReportBuilder</c> entry is owed for it (FS-00 §3 R2).
    /// </remarks>
    /// <param name="path">The segments so far.</param>
    /// <param name="x0">P0's x, the pen's current position, in design units.</param>
    /// <param name="y0">P0's y, in design units, y up.</param>
    /// <param name="x1">P1's x — the quadratic's control point.</param>
    /// <param name="y1">P1's y.</param>
    /// <param name="x2">P2's x — where the curve ends.</param>
    /// <param name="y2">P2's y.</param>
    /// <param name="sizePt">The em size in points.</param>
    private void AppendQuadratic(
        List<IrPathSeg> path,
        double x0,
        double y0,
        double x1,
        double y1,
        double x2,
        double y2,
        double sizePt)
    {
        const double twoThirds = 2.0 / 3.0;

        path.Add(new IrPathSeg(
            'C',
            [
                X(x0 + (twoThirds * (x1 - x0)), sizePt),
                Y(y0 + (twoThirds * (y1 - y0)), sizePt),
                X(x2 + (twoThirds * (x1 - x2)), sizePt),
                Y(y2 + (twoThirds * (y1 - y2)), sizePt),
                X(x2, sizePt),
                Y(y2, sizePt),
            ]));
    }

    /// <summary>A design-unit x as points: <c>units × sizePt / unitsPerEm</c>.</summary>
    /// <param name="units">The coordinate in design units.</param>
    /// <param name="sizePt">The em size in points.</param>
    /// <returns>The coordinate in points.</returns>
    private double X(double units, double sizePt) => Canonical(units * sizePt / UnitsPerEm);

    /// <summary>
    /// A design-unit y as points, y down (FS-00 §6) — a <c>glyf</c> record's y grows upward and the
    /// IR's grows downward, so the flip is a subtraction from the origin.
    /// </summary>
    /// <param name="units">The coordinate in design units, y up.</param>
    /// <param name="sizePt">The em size in points.</param>
    /// <returns>The coordinate in points, y down.</returns>
    private double Y(double units, double sizePt) => Canonical((0.0 - units) * sizePt / UnitsPerEm);

    /// <summary>
    /// One coordinate, with negative zero normalised to positive zero — the invariant that
    /// <b>no coordinate this type returns is a <c>-0</c></b>, on either axis.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Not to keep the serialized bytes canonical.</b> Both serializers below this already
    /// normalise: <c>CanonicalJsonBuilder</c> returns <c>"0"</c> for a rounded zero of either sign
    /// (FS-08 §6) and <c>PdfOperands</c> does the same for the same reason. Claiming otherwise would
    /// be a rule that is not one.
    /// </para>
    /// <para>
    /// <b>It is for the value, before any serializer sees it.</b> These coordinates are handed to a
    /// consumer that transforms them — FS-03 §8.6 step 5 multiplies every one by a rotation matrix
    /// and appends the result to a <c>fillPath</c> op — and a run's IR is compared against a second
    /// run's to show it is a pure function of its input (FS-00 §3 R4). A <c>-0</c> surviving into
    /// such a comparison, a hash or a bounding box is a difference where there is none, in a place
    /// no formatter is standing.
    /// </para>
    /// <para>
    /// Both axes, because one guarded and the other not is a rule nobody could state. It is not
    /// only <c>y</c> that can produce one: <c>x</c> does for a point at the origin under a 2×2 whose
    /// <c>xscale</c> and <c>scale10</c> are both negative, since <c>-0 + -0</c> is <c>-0</c> where
    /// every mixed-sign sum is <c>+0</c> —
    /// <c>A_coordinate_this_type_hands_back_is_never_a_negative_zero</c> is that face.
    /// </para>
    /// <para>
    /// One comparison rather than a sign test, and it is the idiom <c>CanonicalJsonBuilder</c>
    /// already uses: <c>-0.0 == 0.0</c> is true, so the single test catches both zeros and returns
    /// the positive one.
    /// </para>
    /// </remarks>
    /// <param name="valuePt">The coordinate in points.</param>
    /// <returns>The coordinate, with <c>-0</c> replaced by <c>+0</c>.</returns>
    private static double Canonical(double valuePt) => valuePt == 0.0 ? 0.0 : valuePt;
}
