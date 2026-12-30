using System.Diagnostics.CodeAnalysis;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §11's outline source: one TrueType-flavoured face, read from the bytes the seam hands
/// over, and each glyph's outline as the <see cref="SKPath"/> its own <c>glyf</c> record spells —
/// design units scaled to the run's size, with no platform scaler between the font file and Skia's
/// scan converter.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the outline is read out of the record and not asked of the scaler.</b> A text blob hands
/// each glyph to the platform's scaler — DirectWrite on Windows, FreeType on Linux — and the two
/// compute anti-aliasing coverage differently, so the same run hashed to different pixels on
/// win-x64 and linux-x64 while a text-free page hashed the same (RE-679; FS-07 OPEN-14). Taking the
/// glyph's <em>outline</em> from the scaler through <c>SKFont.GetGlyphPath</c> and drawing it
/// through <see cref="SKCanvas.DrawPath(SKPath, SKPaint)"/> closed that for the seven glyphs of
/// <c>PNG/text-placement</c>, once every coordinate was snapped back to the half-design-unit grid
/// the two scalers round away from. Walking every glyph of every vendored face showed where that
/// stops. DirectWrite spells every quadratic as a cubic and Skia folds it back through a
/// single-precision check that fails for larger coordinates: 150 of Carlito-Regular's 2754 outlines
/// arrive with a cubic FreeType returns as a quadratic — a different curve on the two platforms, and
/// one no snap of the coordinates repairs. And FreeType works in 26.6 fixed point at Skia's 64 px
/// canonical path size, which is exact for a 2048-unit em and not for Caladea's 1000: a coordinate
/// lands up to one 26.6 unit — 1/4096 em, 0.244 design units — from its design value, half a unit
/// once an implied midpoint's truncation is added, so a snap to the half-unit grid picks the wrong
/// neighbour. Measured 2026-11-08 through the snapped scaler route: 12 of Caladea-Regular's 460
/// glyphs, 24 of Caladea-Bold's, 32 of Caladea-Italic's and 59 of Caladea-BoldItalic's rasterised
/// differently on win-x64 and linux-x64. The information is gone before the outline leaves the
/// scaler, so the outline has to come from somewhere that is not one. It comes from the record the
/// face itself carries.
/// </para>
/// <para>
/// <b>What this type is, since RE-691: the raster spelling of a reader that lives below both
/// back-ends.</b> The decoding — the four tables, the simple- and composite-glyph rules, the
/// on- and off-curve walk and the one fixed contour spelling — is
/// <see cref="SfntGlyphOutlines"/> in <c>Rendlio.Ir</c>, and this type is its
/// <see cref="IGlyphOutlineSink"/>: the segments arrive in points with y already down, and the only
/// thing that happens here is the narrowing to Skia's single precision and the call onto
/// <see cref="SKPath"/>. It moved for the reason FS-07 §4 gives for <c>GlyphPlacement</c> — FS-07
/// §7 row 5 draws gid 0 into the PDF content stream out of the same <c>glyf</c> record, the two
/// back-ends are siblings that must not reference each other (FS-00 §4), and "shared" is not a
/// property a type can have by being written twice. What is <em>not</em> shared is the segment
/// vocabulary: this side keeps TrueType's quadratics, because Skia's scan converter chooses its
/// anti-aliaser by a path's point count and a re-spelled curve moves pixels, while the PDF side
/// raises each one to the cubic FS-08 §3.1 admits.
/// </para>
/// <para>
/// <b>What this buys, by construction rather than by measurement.</b> A <c>glyf</c> record is
/// integers: contour end points, flags, and coordinate deltas. Decoding it is integer arithmetic,
/// the scale to points is IEEE binary64 arithmetic over the same operands on every host, and the
/// narrowing to Skia's single precision happens once, here, on the same value — so the numbers that
/// reach Skia's scan converter are the same numbers on every platform, and the converter itself is
/// the same code everywhere (the RE-679 control: a text-free page hashing the same on both). Nothing
/// is snapped and nothing is tolerated. It is also the outline FS-06 §11.2 embeds in the PDF —
/// the same <c>glyf</c> bytes, with the hinting program dropped — so "raster geometry identical to
/// the PDF outlines" is literally the same record read twice, which is what
/// <c>PNG/pdf-raster-agreement</c> measures.
/// </para>
/// <para>
/// <b>It reads no table itself.</b> <see cref="SfntGlyphOutlines"/> decodes the face, a <c>glyf</c>
/// record by TrueType's rules or, in an <c>.otf</c> face, a charstring (FS-06 §13), and tells there
/// which tables it touches. This project must not become a second font resolver: everything else about
/// a face — its family, its metrics, its coverage — reaches this front through FS-06's own seams.
/// </para>
/// </remarks>
internal sealed class TrueTypeFace
{
    /// <summary>
    /// How deep a composite may nest components before it is refused as a cycle or a hostile
    /// record. <see cref="SfntGlyphOutlines.MaxCompositeDepth"/>, named here because this front's
    /// own tests state the bound they exercise.
    /// </summary>
    internal const int MaxCompositeDepth = SfntGlyphOutlines.MaxCompositeDepth;

    /// <summary>
    /// The most points one glyph may accumulate — <see cref="SfntGlyphOutlines.MaxPoints"/>, the
    /// format's own limit.
    /// </summary>
    internal const int MaxPoints = SfntGlyphOutlines.MaxPoints;

    private readonly SfntGlyphOutlines _outlines;

    private TrueTypeFace(SfntGlyphOutlines outlines)
    {
        _outlines = outlines;
    }

    /// <summary><c>head.unitsPerEm</c> — the em square in design units, never zero.</summary>
    internal int UnitsPerEm => _outlines.UnitsPerEm;

    /// <summary>How many glyphs the face defines — <c>maxp.numGlyphs</c>.</summary>
    internal int GlyphCount => _outlines.GlyphCount;

    /// <summary>
    /// Reads one face's outline tables, when the bytes are an sfnt that has some.
    /// </summary>
    /// <param name="face">The complete font file, as <see cref="IFontFaceSource.FaceBytes"/> hands it over.</param>
    /// <param name="read">The face, or <see langword="null"/> when the bytes are not this reader's.</param>
    /// <returns>
    /// <see langword="true"/> when the bytes are an sfnt whose directory declares <c>glyf</c> and
    /// <c>loca</c>, or <c>CFF&#160;</c>, inside the file; <see langword="false"/> for anything else,
    /// which the caller refuses.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The outline tables are malformed (<see cref="SfntGlyphOutlines.TryRead"/>).
    /// </exception>
    internal static bool TryRead(ReadOnlyMemory<byte> face, [NotNullWhen(true)] out TrueTypeFace? read)
    {
        if (SfntGlyphOutlines.TryRead(face, Provenance, out SfntGlyphOutlines? outlines))
        {
            read = new TrueTypeFace(outlines);
            return true;
        }

        read = null;
        return false;
    }

    /// <summary>
    /// One glyph's outline at a size, with the glyph origin at (0, 0), in FS-00 §6's coordinates:
    /// points, y down.
    /// </summary>
    /// <param name="gid">The glyph id, as the IR carries it.</param>
    /// <param name="sizePt">The run's em size in points.</param>
    /// <returns>
    /// The outline, which the caller owns and disposes, or <see langword="null"/> for a glyph that
    /// draws nothing — no contours, a space most commonly, or contours of single points.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizePt"/> is not positive and finite.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="gid"/> is not one this face defines, or its record — or a component's — is
    /// malformed: it ends inside a field it declares, its contour end points do not ascend, a
    /// composite nests past <see cref="MaxCompositeDepth"/>, grows past <see cref="MaxPoints"/>, or
    /// matches a point neither glyph has.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The scale is <c>units × sizePt / unitsPerEm</c> in binary64, narrowed to Skia's single
    /// precision once per coordinate; the y axis is flipped, because a <c>glyf</c> record's y grows
    /// upward and the IR's and Skia's grow downward (FS-00 §6). An implied on-curve point is the
    /// exact midpoint of its two off-curve neighbours in design units, so it is a half-integer and
    /// scales like any other coordinate. A composite's transform is applied in design units, before
    /// the scale, which is where the format defines it.
    /// </para>
    /// <para>
    /// The fill is non-zero winding, TrueType's own rule, and the spelling is fixed: no line back to
    /// a contour's start before its close — <see cref="SKPath.Close"/> draws that edge, also when
    /// the record spells it as a last point repeating the first — and no move for a contour that
    /// draws nothing. Fixed because it reaches the pixels: Skia draws the
    /// same edges from either spelling but chooses between its analytic and its supersampling
    /// anti-aliaser by the path's point count against its bounds (<c>SkScan::AntiFillPath</c>,
    /// <c>countPoints() &lt; max(width, height) / 2 − 10</c>), so the extra point FreeType's
    /// decomposer emits per contour flips a small polygon from one to the other
    /// — measured 2026-11-12: Carlito-Regular's 'F' rasterises 98 bytes differently, by up to 16
    /// levels, in the two spellings, while its '=' rasterises the same. One spelling, always, is
    /// what makes a glyph's pixels a function of the glyph and the size alone.
    /// </para>
    /// </remarks>
    internal SKPath? Outline(ushort gid, double sizePt)
    {
        SKPath path = new() { FillType = SKPathFillType.Winding };
        try
        {
            if (!_outlines.Walk(gid, sizePt, new SkiaSink(path)))
            {
                // No contours, or only ones that draw nothing — Carlito's gid 2781 is one on-curve
                // point, the anchor its composites place other components against. The scaler
                // answers the same for them, and the walk emitted no segment at all.
                path.Dispose();
                return null;
            }
        }
        catch
        {
            path.Dispose();
            throw;
        }

        return path;
    }

    /// <summary>The sentence every diagnostic from this front's faces ends with.</summary>
    private static string Provenance =>
        "The bytes come from FS-07 §11's face lookup, which FS-06 §11 fills with a complete sfnt, so "
        + "this is a corrupt source face or a wiring fault; the page is refused rather than drawn "
        + "with a glyph missing (FS-00 §10).";

    /// <summary>
    /// The raster spelling of a walked outline: the shared reader's points, narrowed once to Skia's
    /// single precision, onto the path Skia's own scan converter will fill.
    /// </summary>
    /// <param name="path">The path being built.</param>
    private sealed class SkiaSink(SKPath path) : IGlyphOutlineSink
    {
        /// <inheritdoc/>
        public void MoveTo(double x, double y) => path.MoveTo((float)x, (float)y);

        /// <inheritdoc/>
        public void LineTo(double x, double y) => path.LineTo((float)x, (float)y);

        /// <inheritdoc/>
        public void QuadTo(double controlX, double controlY, double x, double y) =>
            path.QuadTo((float)controlX, (float)controlY, (float)x, (float)y);

        /// <inheritdoc/>
        public void CubicTo(double control1X, double control1Y, double control2X, double control2Y, double x, double y) =>
            path.CubicTo((float)control1X, (float)control1Y, (float)control2X, (float)control2Y, (float)x, (float)y);

        /// <inheritdoc/>
        public void Close() => path.Close();
    }
}
