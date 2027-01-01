using System.Diagnostics.CodeAnalysis;
using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §13's outline service: one resolved face, and each of its glyphs as the path FS-08 §3.1
/// spells — points, glyph origin at <c>(0, 0)</c>, <b>+y down</b> (FS-00 §6) — read from the face
/// itself with no platform scaler in between.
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
/// <b>One reader decodes a glyph in this tree, and it is not this type.</b>
/// <see cref="SfntGlyphOutlines"/> reads the <c>glyf</c> record or the charstring for both back-ends
/// and for this service, so turned text and upright text cannot be drawn from two readings of one
/// glyph. Why the outline is read from the face and not asked of a scaler is told there. What is this
/// type's own is the door: it takes a <see cref="ResolvedFont"/>, and answers a malformed face with the
/// <see cref="FormatException"/> every other reader of <c>Rendlio.Text</c> answers it with.
/// </para>
/// <para>
/// <b>Nothing is rounded, snapped or tolerated.</b> A coordinate is
/// <c>units × sizePt / unitsPerEm</c> in <see cref="double"/>, the IR's own width, with the y
/// negated for FS-00 §6's downward axis.
/// </para>
/// <para>
/// <b>The fill rule is non-zero winding.</b> Contours are returned in the face's own order and
/// direction, so a consumer emitting <c>IrFillPathOp</c> carries <see cref="IrFillRule.Nonzero"/>; an
/// even-odd fill would hollow out every counter that overlaps its outer contour. Stated here because
/// the segments alone do not carry it.
/// </para>
/// <para>
/// <b>Open once, ask many times.</b> Opening parses the face's directory and its whole glyph index;
/// asking for a glyph parses one record. A caller drawing a rotated cell holds one of these per
/// <c>IrFontId</c> rather than one per glyph. The instance holds a window onto
/// <see cref="ResolvedFont.FontBytes"/> and copies nothing, so that array must not be mutated while
/// it lives — it is a fresh array per resolution (FS-06 §2), which is what makes that safe. It owns
/// no unmanaged memory and is not disposable.
/// </para>
/// <para>
/// <b>Thread safety.</b> An instance is immutable once opened and every call allocates its own working
/// state, so one may be shared across threads without a lock.
/// </para>
/// </remarks>
/// <example>
/// The call FS-03 §8.6 step 5 makes, once per font id and then once per glyph of the run:
/// <code>
/// if (!GlyphOutlineSource.TryOpen(fonts.GetFace(op.FontId), out GlyphOutlineSource? outlines))
/// {
///     // The face carries no outlines; §8.6 step 5 has nothing to flatten.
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
    /// <summary>The sentence the shared reader ends every message with.</summary>
    internal const string Provenance =
        "The bytes are a font file that the run had chosen, so the file is damaged.";

    private readonly SfntGlyphOutlines _outlines;

    private GlyphOutlineSource(SfntGlyphOutlines outlines)
    {
        _outlines = outlines;
    }

    /// <summary><c>head.unitsPerEm</c> — the face's em square in design units, never zero.</summary>
    public int UnitsPerEm => _outlines.UnitsPerEm;

    /// <summary>
    /// <c>maxp.numGlyphs</c> — one past the highest glyph id
    /// <see cref="Outline(ushort, double)"/> accepts.
    /// </summary>
    public int GlyphCount => _outlines.GlyphCount;

    /// <summary>
    /// Opens one resolved face for outlines, when it has any.
    /// </summary>
    /// <param name="font">The face, as FS-06 §1 resolved it.</param>
    /// <param name="outlines">
    /// The service, or <see langword="null"/> when the face carries neither a <c>glyf</c>/<c>loca</c>
    /// pair nor a <c>CFF&#160;</c> table.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the face carries outlines, TrueType or CFF.
    /// <see langword="false"/> for a bare metrics face.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no font bytes.</exception>
    /// <exception cref="FormatException">
    /// The bytes cannot be read as an sfnt, or the face carries exactly one of <c>glyf</c> and
    /// <c>loca</c>, no readable <c>head</c> or <c>maxp</c>, or a glyph index or <c>CFF&#160;</c> table
    /// that contradicts itself. FS-06 §1 is the boundary that turns such a file into W5007 and skips it.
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

        // Read for its refusals: the shared reader answers "no" to bytes that are not an sfnt, and
        // here that is a file that has to be named and not a face without outlines.
        _ = SfntFont.Read(font.FontBytes);
        outlines = Read(font.FontBytes) is { } read ? new GlyphOutlineSource(read) : null;
        return outlines is not null;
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
    /// R2). A charstring's curves are cubics already.
    /// </para>
    /// <para>
    /// <b>The spelling is fixed, and it is the one FS-07 §11 draws.</b> No line back to a contour's
    /// start before its <c>Z</c> — <c>Z</c> draws that edge, also where the record spells it as a
    /// last point repeating the first — and no <c>M</c> for a contour that draws nothing.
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
    /// The glyph's record — or a component's — is malformed, or its charstring cannot be run.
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

        try
        {
            return _outlines.Outline(gid, sizePt) ?? [];
        }
        catch (InvalidOperationException malformed)
        {
            throw new SfntFormatException(malformed.Message);
        }
    }

    /// <summary>
    /// The shared reader over one face's bytes, with its refusal in this assembly's own exception.
    /// </summary>
    /// <param name="fontBytes">The complete font file.</param>
    /// <returns>The outlines, or <see langword="null"/> for a face that carries none.</returns>
    /// <exception cref="SfntFormatException">The outline tables are malformed.</exception>
    internal static SfntGlyphOutlines? Read(ReadOnlyMemory<byte> fontBytes)
    {
        try
        {
            return SfntGlyphOutlines.TryRead(fontBytes, Provenance, out SfntGlyphOutlines? read) ? read : null;
        }
        catch (InvalidOperationException malformed)
        {
            throw new SfntFormatException(malformed.Message);
        }
    }
}
