using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// An <see cref="IPdfEmitter"/> that drives <see cref="PdfContentWriter"/> and keeps each page's
/// operator text — the paint rows of FS-07 §4, reached through the real playback seam rather than
/// by calling the content stream directly.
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
/// <para>
/// <b>Page text is retained by default and can be turned off.</b> <see cref="EndDoc"/> builds its
/// answer from bytes appended a page at a time, so there is one spelling of "what the document's
/// bytes are" whichever mode a caller picks. What the <c>retainPages</c> constructor drops is the
/// UTF-16 copy <see cref="Pages"/> hands back — irrelevant for the eleven-op fixtures, and the
/// difference between a 50 MB document costing about 220 MB of live objects and costing twice that
/// (FS-07 §12's <c>PDF/size-budget</c> plays 824,000 ops). <see cref="Pages"/> refuses rather than
/// returning an empty list in that mode: a harness that silently forgot what it was asked to keep
/// is how a golden comparison passes against nothing.
/// </para>
/// </remarks>
internal sealed class ContentStreamEmitter : IPdfEmitter
{
    private readonly List<string>? _pages;

    private readonly MemoryStream _bytes;

    private readonly PdfExtGStateTable _extGStates;

    private PdfContentWriter? _page;

    /// <summary>An emitter that keeps every page's text, for the goldens that read it.</summary>
    /// <param name="extGStates">The document's <c>ExtGState</c> table; see the three-argument constructor.</param>
    internal ContentStreamEmitter(PdfExtGStateTable extGStates)
        : this(extGStates, retainPages: true, capacity: 0)
    {
    }

    /// <summary>
    /// Takes the document's <c>ExtGState</c> table, the way a real emitter implementation will, sized
    /// for its document and optionally without keeping the page text.
    /// </summary>
    /// <remarks>
    /// FS-07 §5's names are ascending over the whole document, so the table is collected before any
    /// page is written and the emitter carries it — <see cref="PdfExtGStateTable"/>'s remarks make
    /// the argument. Constructing it here rather than inside <see cref="BeginPage"/> is what makes
    /// this harness the real two-pass shape: <c>Collect</c>, then <see cref="IrPlayback.Play"/>.
    /// </remarks>
    /// <param name="extGStates">
    /// The table, from <see cref="PdfExtGStateTable.Collect"/>. Pass
    /// <see cref="PdfExtGStateTable.Empty"/> for a document that paints nothing translucent, which
    /// is what <c>Collect</c> returns for one.
    /// </param>
    /// <param name="retainPages">Whether <see cref="Pages"/> is available afterwards.</param>
    /// <param name="capacity">
    /// Expected total byte length. Pre-sizing matters only at fixture scale, where a doubling
    /// <see cref="MemoryStream"/> would hold the old and the new buffer at once — 107 MB of copy for
    /// a 53 MB document.
    /// </param>
    internal ContentStreamEmitter(PdfExtGStateTable extGStates, bool retainPages, int capacity)
    {
        _extGStates = extGStates;
        _pages = retainPages ? [] : null;
        _bytes = new MemoryStream(capacity);
    }

    /// <summary>Each page's finished content-stream text, in page order.</summary>
    /// <exception cref="InvalidOperationException">This emitter was built without page retention.</exception>
    internal IReadOnlyList<string> Pages =>
        _pages ?? throw new InvalidOperationException(
            "This ContentStreamEmitter was built with retainPages: false, so the page text was "
            + "never kept. Read the document's bytes from IrPlayback.Play's return value instead.");

    /// <summary>The one page's text, for the single-page fixtures.</summary>
    /// <returns>The content stream.</returns>
    internal string SinglePage() => Assert.Single(Pages);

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
    public void BeginPage(double widthPt, double heightPt) =>
        _page = new PdfContentWriter(heightPt, _extGStates);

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
        // ToStreamText is what refuses an unmatched `q` (FS-08 §7), so it runs in both modes.
        string text = Current.ToStreamText();
        _pages?.Add(text);
        _bytes.Write(Encoding.UTF8.GetBytes(text));
        _page = null;
    }

    /// <inheritdoc/>
    public byte[] EndDoc() => _bytes.ToArray();

    /// <inheritdoc/>
    public void Dispose() => _bytes.Dispose();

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
        Current.FillPath(path, rgba, fillRule);

    /// <inheritdoc/>
    public void StrokePath(
        IReadOnlyList<IrPathSeg> path,
        uint rgba,
        double widthPt,
        IReadOnlyList<double>? dash,
        IrLineCap cap,
        IrLineJoin join) =>
        Current.StrokePath(path, rgba, widthPt, dash, cap, join);

    /// <inheritdoc/>
    public void Line(
        double x1,
        double y1,
        double x2,
        double y2,
        uint rgba,
        double widthPt,
        IReadOnlyList<double>? dash) =>
        Current.Line(x1, y1, x2, y2, rgba, widthPt, dash);

    /// <inheritdoc/>
    public void TextRun(IrTextOp run) => throw Unimplemented("TextRun", "F-PDF-tounicode");

    /// <inheritdoc/>
    public void Image(int imageId, IrRect rect) => throw Unimplemented("Image", "F-PDF-images");

    private static NotSupportedException Unimplemented(string member, string owner) =>
        new($"FS-07 §4's '{member}' row is not implemented here; it lands with {owner}.");
}
