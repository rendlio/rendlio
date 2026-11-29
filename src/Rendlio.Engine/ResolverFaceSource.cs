using Rendlio.Ir;
using Rendlio.Render.Png;
using Rendlio.Text;

namespace Rendlio.Engine;

/// <summary>
/// FS-07 §11's <c>fontId</c> → face lookup, wired: the raster front's <see cref="IFontFaceSource"/>
/// over this conversion's <see cref="FontResolver"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>This class is the whole of what FS-07 §11 asks the Engine for.</b> §11 names
/// <c>FontResolver.GetFace(int irFontId)</c> as the accessor a <c>text</c> op's <c>fontId</c> is
/// turned back into bytes through, and says in the same paragraph why the rasteriser may not reach
/// it directly: <c>Rendlio.Text</c> references <c>Rendlio.Ooxml</c> and <c>Rendlio.Model</c>, so a
/// project reference from <c>Rendlio.Render.Png</c> would put stages 1 and 2 into an emitter's
/// reference closure and break FS-00 §3 R1. The lookup therefore arrives as a seam the raster front
/// declares, and this project — which already references both sides — is the one that can satisfy
/// it. <c>Fs07CrossFrontTests</c> holds the emitter projects to the absent reference; nothing holds
/// this one, because this one is where the edge is supposed to be.
/// </para>
/// <para>
/// <b>The whole face, and never a subset.</b> <see cref="ResolvedFont.FontBytes"/> is the font file
/// as it was read (FS-06 §11), which is what <see cref="IFontFaceSource.FaceBytes"/> is declared
/// over: the PDF back-end is handed FS-06 §11.6's subset through <c>IPdfEmitter.EmbedFont</c>, and
/// the raster path draws each glyph's outline out of the face's own <c>glyf</c> record instead. So
/// there is deliberately no <c>FontSubsetter</c> on this route — a PNG run does not subset at all,
/// and the geometry still matches the PDF's for the reason FS-07 §11 gives (FS-06 §11.2 drops the
/// hinting programs, so no instruction in either byte stream moves an outline).
/// </para>
/// <para>
/// <b>Internal, because the wiring is not a surface.</b> A consumer converts through
/// <see cref="ConversionEngine"/> and never assembles the stage-7 arguments itself; publishing this
/// would be publishing a constructor for one internal call site and would put
/// <see cref="FontResolver"/> into this package's public signature graph.
/// </para>
/// </remarks>
internal sealed class ResolverFaceSource : IFontFaceSource
{
    private readonly FontResolver _fonts;

    /// <summary>Wires one conversion's resolver into the seam.</summary>
    /// <param name="fonts">
    /// The conversion's resolver — the same instance LAYOUT resolved through, so the ids the
    /// display list carries are the ids it has assigned (FS-08 §3, dense and in first-use order).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="fonts"/> is <see langword="null"/>.</exception>
    internal ResolverFaceSource(FontResolver fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        _fonts = fonts;
    }

    /// <summary>The complete font file behind one IR font id.</summary>
    /// <param name="fontId">The id as it appears in IR <c>fonts[].id</c> and <c>text.fontId</c>.</param>
    /// <returns>The face's bytes, as read from its source.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// No face carries that id. Raised by the resolver and passed through unchanged rather than
    /// rewrapped: <see cref="FontResolver.GetFace"/>'s own message says how many ids resolution has
    /// assigned so far, which is the fact that diagnoses the fault, and the interface asks for this
    /// exception type rather than for a particular parameter name. Never answered with a substitute
    /// face — that would be a page silently rendered in a font the document never asked for.
    /// </exception>
    public ReadOnlyMemory<byte> FaceBytes(int fontId) => _fonts.GetFace(fontId).FontBytes;

    /// <summary>What FS-06 §14 leaves the raster back-end to synthesise for one IR font id.</summary>
    /// <param name="fontId">The id as it appears in IR <c>fonts[].id</c> and <c>text.fontId</c>.</param>
    /// <returns>The flags, off the same <c>ResolvedFont</c> <see cref="FaceBytes"/> reads.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// No face carries that id, raised and passed through for the reason <see cref="FaceBytes"/>
    /// gives.
    /// </exception>
    /// <remarks>
    /// The PDF sibling gets the same value off the same record, through
    /// <c>FontSubset.Synthetic</c> — <c>FontSubsetter</c> reads
    /// <c>ResolvedFont.Synthetic</c> exactly as this does — so the two back-ends cannot be told
    /// different things about one font.
    /// </remarks>
    public SyntheticStyle SyntheticStyleOf(int fontId) => _fonts.GetFace(fontId).Synthetic;
}
