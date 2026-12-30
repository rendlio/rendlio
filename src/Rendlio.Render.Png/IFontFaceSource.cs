using Rendlio.Ir;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §11's <c>fontId</c> → face lookup, declared by this front over the font id and the bytes
/// alone.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the rasteriser is handed this instead of a resolver.</b> An IR <c>text</c> op carries a
/// <c>fontId</c> and nothing else about the font: <c>IrFont</c> is family, weight, italic and
/// <c>sourceSha256</c> — no bytes — so a back-end that reads a glyph's outline out of the face has to
/// reach something that holds them. The accessor that does is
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
/// read outlines from. It names no SkiaSharp type either, so the wiring side needs no raster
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
    /// FS-07 §11 reads each glyph's outline out of the face itself and draws it
    /// unhinted, so no instruction in either byte stream moves one. The memory has to stay valid and
    /// unchanged until <c>RasterisePage</c> has returned: glyphs are read from it one by one, for the
    /// whole page, and nothing is copied.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// No face carries that id. That is a wiring fault rather than bad input — the ids come out of
    /// the same document the ops do — so it is raised rather than answered with a substitute face,
    /// which would be a page silently rendered in a font the document never asked for.
    /// </exception>
    public ReadOnlyMemory<byte> FaceBytes(int fontId);

    /// <summary>
    /// What FS-06 §14 leaves this back-end to synthesise for one IR font id.
    /// </summary>
    /// <param name="fontId">
    /// The id as it appears in IR <c>fonts[].id</c> and <c>text.fontId</c> (FS-08 §3).
    /// </param>
    /// <returns>
    /// The flags: <see cref="SyntheticStyle.Bold"/> when bold was requested and the resolved face
    /// is not bold, <see cref="SyntheticStyle.Oblique"/> when italic was and it is not, and
    /// <see cref="SyntheticStyle.None"/> — the overwhelmingly common answer — when the face is the
    /// one that was asked for.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// No face carries that id, for the reason <see cref="FaceBytes"/> gives.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Why this is on the seam rather than derived from the bytes.</b> The face is the one that
    /// <em>was</em> used, so its <c>OS/2</c> and <c>head</c> describe it faithfully and say nothing
    /// about what was asked for; the request lives in <c>ResolvedFont.Requested</c>, a
    /// <c>Rendlio.Text</c> type this front may not name (FS-00 §3 R1), and <c>IrFont</c> carries
    /// the used weight and slant for the same reason (FS-08 §3). So the answer has to cross, and
    /// this is the seam it crosses on — the PDF sibling takes the same flags as the last argument
    /// of <c>EmbedFont</c>, beside the subset bytes (FS-06 §11.6).
    /// </para>
    /// <para>
    /// <b>It still names no FS-06 concept.</b> <see cref="SyntheticStyle"/> is
    /// <c>Rendlio.Ir</c>'s, a leaf both back-ends already reference, and it is a rendering
    /// instruction rather than a resolution: what it says is "embolden" and "shear", not which
    /// family was asked for or which was found. That is what keeps this interface satisfiable
    /// without a raster dependency on either side, as its <c>FaceBytes</c> sibling is.
    /// </para>
    /// </remarks>
    public SyntheticStyle SyntheticStyleOf(int fontId);
}
