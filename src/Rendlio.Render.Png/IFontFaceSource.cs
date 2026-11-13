namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §11's <c>fontId</c> → face lookup, declared by this front over the font id and the bytes
/// alone.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the rasteriser is handed this instead of a resolver.</b> An IR <c>text</c> op carries a
/// <c>fontId</c> and nothing else about the font: <c>IrFont</c> is family, weight, italic and
/// <c>sourceSha256</c> — no bytes — so a back-end that must build an <c>SKTypeface</c> has to reach
/// something that holds them. The accessor that does is
/// <c>FontResolver.GetFace(int irFontId)</c> in <c>Rendlio.Text</c> (FS-06 §11), and FS-07 §11
/// states why this project does not reference it: <c>Rendlio.Text</c> references
/// <c>Rendlio.Ooxml</c> and <c>Rendlio.Model</c>, so the edge would put stages 1 and 2 into an
/// emitter's reference closure and break FS-00 §3 R1 — "emitters know nothing about spreadsheets".
/// So the lookup arrives as this seam, and <c>Rendlio.Engine</c> wires the resolver into it.
/// </para>
/// <para>
/// <b>The font id and the bytes alone, which is narrower than it looks.</b> This interface names no
/// <c>ResolvedFont</c>, no <c>FontKey</c>, no family and no substitution — every one of which is a
/// FS-06 concept, and naming any of them here would either drag the type in or invent a second
/// spelling of it. What crosses the seam is what the raster path actually consumes: an sfnt to
/// build a typeface from. It names no SkiaSharp type either, so the wiring side needs no raster
/// dependency to satisfy it.
/// </para>
/// <para>
/// <b>The PDF sibling needs no equivalent, for the reason FS-07 §11 gives:</b> §1's
/// <c>EmbedFont</c> already hands that back-end the subset bytes, so its font arrives through the
/// emitter contract rather than through a lookup.
/// </para>
/// <para>
/// <b>An interface rather than a delegate.</b> FS-07 §11 admits either; this follows the sibling
/// front's <c>IFlate</c>, whose remarks make the same case — a named seam is the thing a reader
/// can find every implementation of, and a named method is the thing an exception message can
/// point at when the wiring is missing.
/// </para>
/// </remarks>
public interface IFontFaceSource
{
    /// <summary>
    /// The complete font file behind one IR font id.
    /// </summary>
    /// <param name="fontId">
    /// The id as it appears in IR <c>fonts[].id</c> and <c>text.fontId</c> — dense, 0-based, and
    /// assigned in first-use order (FS-08 §3).
    /// </param>
    /// <returns>
    /// The face's bytes: a complete sfnt, as read from its source. Not a subset — subsetting is
    /// FS-06 §11's and belongs to the PDF path, which is handed the subset through
    /// <c>IPdfEmitter.EmbedFont</c> instead. The raster path draws from the whole face, and FS-06
    /// §11.2's dropped hinting programs are exactly why that still produces the PDF's geometry:
    /// FS-07 §11 reads each glyph's outline out of the face's own <c>glyf</c> record and draws it
    /// unhinted, so no instruction in either byte stream moves one.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// No face carries that id. That is a wiring fault rather than bad input — the ids come out of
    /// the same document the ops do — so it is raised rather than answered with a substitute face,
    /// which would be a page silently rendered in a font the document never asked for.
    /// </exception>
    public ReadOnlyMemory<byte> FaceBytes(int fontId);
}
