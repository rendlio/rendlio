using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// An <see cref="IPdfEmitter"/> that drives <see cref="PdfContentWriter"/> and keeps each page's
/// operator text — the four rows of FS-07 §4 this change implements, reached through the real
/// playback seam rather than by calling the content stream directly.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the fixture is played through <see cref="IrPlayback"/> and not op by op.</b> FS-07 §1's
/// playback order — <c>BeginPage</c>, then one call per op in array order, then <c>EndPage</c> — is
/// the thing that decides which operator lands where in the stream, so a test that walked the page
/// itself would be pinning the golden against its own walk instead of against the driver the engine
/// uses.
/// </para>
/// <para>
/// <b>Why this lives here and not in <c>src/</c>.</b> The document half of the emitter —
/// <see cref="BeginDoc"/>'s catalog and <see cref="EndDoc"/>'s objects, xref and serialisation — is
/// PdfSharp's under FS-07 §2's division of labour, and the reference that would supply it is not in
/// the tree yet — ADR-001 Addendum A §A.7's containment decision is settled (RE-823), so the pins and
/// the policy rows no longer block it, and the emitter child that takes it is what lands the
/// document half. A shipped
/// <see cref="IPdfEmitter"/> whose <see cref="EndDoc"/> could not return a PDF would be a public
/// type that fails its own contract, and every caller of <see cref="IrPlayback.Play"/> — which ends
/// on <see cref="EndDoc"/> — would have to know to avoid it. So the operator half ships as
/// <see cref="PdfContentWriter"/>, which names no document type at all, and this harness is what
/// exercises it end to end meanwhile.
/// </para>
/// <para>
/// <b>The unimplemented rows throw, and are not no-ops.</b> A silent no-op would let a later
/// fixture pass because nothing was drawn, which is the failure mode FS-00 §10 exists to prevent —
/// so each names the sibling that lands it.
/// </para>
/// </remarks>
internal sealed class ContentStreamEmitter : IPdfEmitter
{
    private readonly List<string> _pages = [];

    private PdfContentWriter? _page;

    /// <summary>Each page's finished content-stream text, in page order.</summary>
    internal IReadOnlyList<string> Pages => _pages;

    /// <summary>The one page's text, for the single-page fixtures.</summary>
    /// <returns>The content stream.</returns>
    internal string SinglePage() => Assert.Single(_pages);

    /// <summary>The page currently open, for tests that need its state mid-play.</summary>
    internal PdfContentWriter Current =>
        _page ?? throw new InvalidOperationException("No page is open.");

    /// <inheritdoc/>
    public void BeginDoc(PdfDocMeta meta, PdfProfile profile, bool deterministic)
    {
        // Nothing to do without a document object model: FS-07 §9's DocInfo and §7's catalog
        // entries are written by the layer this harness stands in for.
    }

    /// <inheritdoc/>
    public void BeginPage(double widthPt, double heightPt) => _page = new PdfContentWriter(heightPt);

    /// <inheritdoc/>
    public void Save() => Current.Save();

    /// <inheritdoc/>
    public void Restore() => Current.Restore();

    /// <inheritdoc/>
    public void ClipRect(IrRect rect) => Current.ClipRect(rect);

    /// <inheritdoc/>
    public void FillRect(IrRect rect, uint rgba) => Current.FillRect(rect, rgba);

    /// <inheritdoc/>
    public void EndPage()
    {
        _pages.Add(Current.ToStreamText());
        _page = null;
    }

    /// <inheritdoc/>
    public byte[] EndDoc() => System.Text.Encoding.UTF8.GetBytes(string.Concat(_pages));

    /// <inheritdoc/>
    public void Dispose()
    {
        // Nothing is held: the harness owns only strings.
    }

    /// <inheritdoc/>
    public void EmbedFont(
        int fontId,
        ReadOnlyMemory<byte> subsetBytes,
        string subsetTag,
        IReadOnlyList<ushort> usedGids,
        IReadOnlyDictionary<ushort, string> gidToUnicode,
        IReadOnlyDictionary<ushort, ushort> gidToAdvance,
        ushort unitsPerEm) =>
        throw Unimplemented("EmbedFont", "F-PDF-embed-subset");

    /// <inheritdoc/>
    public void RegisterImage(IrImage payload) => throw Unimplemented("RegisterImage", "F-PDF-images");

    /// <inheritdoc/>
    public void FillPath(IReadOnlyList<IrPathSeg> path, uint rgba, IrFillRule fillRule) =>
        throw Unimplemented("FillPath", "the FS-07 §4 path child");

    /// <inheritdoc/>
    public void StrokePath(
        IReadOnlyList<IrPathSeg> path,
        uint rgba,
        double widthPt,
        IReadOnlyList<double>? dash,
        IrLineCap cap,
        IrLineJoin join) =>
        throw Unimplemented("StrokePath", "the FS-07 §4 stroke child (OPEN-5)");

    /// <inheritdoc/>
    public void Line(
        double x1,
        double y1,
        double x2,
        double y2,
        uint rgba,
        double widthPt,
        IReadOnlyList<double>? dash) =>
        throw Unimplemented("Line", "the FS-07 §4 stroke child");

    /// <inheritdoc/>
    public void TextRun(IrTextOp run) => throw Unimplemented("TextRun", "F-PDF-tounicode");

    /// <inheritdoc/>
    public void Image(int imageId, IrRect rect) => throw Unimplemented("Image", "F-PDF-images");

    private static NotSupportedException Unimplemented(string member, string owner) =>
        new($"FS-07 §4's '{member}' row is not implemented here; it lands with {owner}.");
}
