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
/// <see cref="PdfSharpEmitter"/>'s, PdfSharp's under FS-07 §2's division of labour. This harness
/// stands in for it where a test wants the operator text alone: the content-stream goldens compare
/// text, and a whole document would put PdfSharp's serialisation and FS-07 §8.4's Flate between the
/// writer and the comparison. It emits nothing of its own — every paint row routes to the same
/// <see cref="PdfContentWriter"/> the real emitter drives, and the same table is handed to it, so
/// the text a golden pins here is the text <c>Fs07DoubleRunGateTests</c> inflates back out of the
/// produced document.
/// </para>
/// <para>
/// <b>Why this still lives here now that <see cref="PdfSharpEmitter"/> exists.</b> The shipped
/// emitter deflates every content stream (FS-07 §8.4), so a golden of a whole document is bytes
/// nobody can read against §4's table. This harness keeps the operator half legible: it drives
/// the same <see cref="PdfContentWriter"/> the shipped emitter drives, through the same playback
/// seam, and hands back the text — which is what <c>expected.content.txt</c> in every PDF fixture
/// pins, beside the <c>expected.pdf</c> the fixtures with a real font also carry. Fonts are taken
/// as <see cref="PdfEmbeddedFont"/>, exactly as the shipped emitter takes them, so a <c>TextRun</c>
/// row here spells its <c>TJ</c> numbers from the same <c>/W</c> values.
/// </para>
/// <para>
/// <b>Every row of FS-07 §4 is routed and none throws.</b> The last two to arrive were
/// <c>RegisterImage</c> and <c>Image</c>, which land here the way they land on the shipped emitter:
/// §6's table is applied once per payload through <see cref="PdfImageXObject"/>, and an op naming
/// a payload no row of that table reaches contributes no operator — which is §6's documented
/// fallback and not a silent skip, because the report entry it owes is made beside the seam
/// (<see cref="PdfImageReport"/>) rather than on it.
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

    private readonly Dictionary<int, PdfEmbeddedFont> _fonts = [];

    private readonly Dictionary<int, PdfImageXObject> _images = [];

    private PdfContentWriter? _page;

    /// <summary>The profile <see cref="BeginDoc"/> was asked for — FS-07 §7 row 5's condition.</summary>
    private PdfProfile _profile;

    /// <summary>FS-07 §7 row 5's count, summed off each page's writer as <see cref="EndPage"/> closes it.</summary>
    private int _notdefPlaceholders;

    private int _notdefOutlinesUnavailable;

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
        // The profile is kept — and only the profile: FS-07 §9's DocInfo and §7's catalog entries
        // are written by the layer this harness stands in for, but FS-07 §7 row 5 reaches the
        // content stream, so a harness that dropped it would spell `.notdef` one way while the
        // shipped emitter spelled it another.
        _profile = profile;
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
    public void Link(IrLink link) => _ = Current;

    /// <inheritdoc/>
    public void EndPage()
    {
        // ToStreamText is what refuses an unmatched `q` (FS-08 §7), so it runs in both modes.
        string text = Current.ToStreamText();
        _pages?.Add(text);
        _bytes.Write(Encoding.UTF8.GetBytes(text));
        _notdefPlaceholders += Current.NotdefPlaceholders;
        _notdefOutlinesUnavailable += Current.NotdefOutlinesUnavailable;
        _page = null;
    }

    /// <inheritdoc/>
    public byte[] EndDoc() => _bytes.ToArray();

    /// <inheritdoc/>
    public void Dispose() => _bytes.Dispose();

    /// <summary>The fonts embedded so far, by <c>IrFont.Id</c> — what <see cref="TextRun"/> spells its rows from.</summary>
    internal IReadOnlyDictionary<int, PdfEmbeddedFont> Fonts => _fonts;

    /// <inheritdoc/>
    public void EmbedFont(
        IrFont font,
        ReadOnlyMemory<byte> subsetBytes,
        string subsetTag,
        IReadOnlyList<ushort> usedGids,
        IReadOnlyDictionary<ushort, string> gidToUnicode,
        IReadOnlyDictionary<ushort, ushort> gidToAdvance,
        ushort unitsPerEm,
        ushort glyphCount,
        SyntheticStyle synthetic) =>
        _fonts[font.Id] = new PdfEmbeddedFont(
            font, subsetBytes, subsetTag, usedGids, gidToUnicode, gidToAdvance, unitsPerEm, glyphCount,
            synthetic);

    /// <inheritdoc/>
    /// <remarks>
    /// FS-07 §6's table, decided through the same <see cref="PdfImageXObject"/> the shipped emitter
    /// decides with, so a fixture's golden operator text is written from the same answer. What this
    /// harness does <em>not</em> do is build the XObject: the objects and their streams are the
    /// document half, which is <see cref="PdfSharpEmitter"/>'s under FS-07 §2's division of labour
    /// and is read back out of a produced file by <c>ImageFixtureTests</c>.
    /// </remarks>
    public void RegisterImage(IrImage payload) =>
        _images[payload.Id] = PdfImageXObject.For(payload, PinnedFlate.Instance);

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
    public void TextRun(IrTextOp run) => Current.TextRun(
        run,
        _fonts.TryGetValue(run.FontId, out PdfEmbeddedFont? font)
            ? font
            : throw new InvalidOperationException($"No EmbedFont call embedded font {run.FontId}."),
        _profile);

    /// <summary>How many missing glyphs this harness drew as FS-07 §7 row 5 placeholders.</summary>
    internal int NotdefPlaceholders => _notdefPlaceholders;

    /// <summary>
    /// How many it had to omit instead, the font's subset carrying no <c>glyf</c> outline —
    /// FS-07 OPEN-19, W7004's count.
    /// </summary>
    internal int NotdefOutlinesUnavailable => _notdefOutlinesUnavailable;

    /// <inheritdoc/>
    public void Image(int imageId, IrRect rect)
    {
        PdfImageXObject decided = _images.TryGetValue(imageId, out PdfImageXObject? registered)
            ? registered
            : throw new InvalidOperationException($"No RegisterImage call registered image {imageId}.");

        if (decided.Drawn)
        {
            Current.Image(decided.ResourceName, rect);
        }
    }

    /// <summary>What FS-07 §6's table decided for each registered payload, by <c>IrImage.Id</c>.</summary>
    internal IReadOnlyDictionary<int, PdfImageXObject> Images => _images;
}
