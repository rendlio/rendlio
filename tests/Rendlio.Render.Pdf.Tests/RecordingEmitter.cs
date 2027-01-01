using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// An <see cref="IPdfEmitter"/> that writes no PDF and records what it was told, in order.
/// </summary>
/// <remarks>
/// <para>
/// FS-07 §1's playback rules are a statement about a <em>call sequence</em>, so the thing that can
/// check them is a recorder rather than a PDF. Keeping the contract child and the PdfSharp adapter
/// child apart is also ADR-001's claim made real: this double is a second implementation of
/// <see cref="IPdfEmitter"/>, written against nothing but <c>Rendlio.Ir</c>.
/// </para>
/// <para>
/// <b>Ops are recorded by rebuilding them.</b> Each paint member reassembles the <c>IrOp</c> its
/// arguments came from, so a test can compare the recording with the page it played and get a
/// single assertion covering order, arity and every argument value. That works because FS-08 §3.1
/// makes record equality on an op a member-wise comparison in which every collection compares
/// <em>by reference</em>: the driver hands the op's own <c>Path</c>, <c>Dash</c> and <c>Glyphs</c>
/// straight through, so the rebuilt op is equal to the original exactly when nothing was copied,
/// re-ordered or transformed on the way. A driver that "helpfully" materialised a list would fail
/// the comparison, which is the point.
/// </para>
/// </remarks>
internal sealed class RecordingEmitter : IPdfEmitter
{
    private readonly List<string> _calls = [];
    private readonly List<IrOp> _ops = [];
    private readonly List<EmbeddedFont> _fonts = [];
    private readonly List<IrImage> _images = [];
    private readonly List<PageSize> _pages = [];
    private readonly List<IrLink> _links = [];

    /// <summary>Every member called, by name, in call order — including the non-paint ones.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>The paint calls, rebuilt as the ops they came from, in call order.</summary>
    internal IReadOnlyList<IrOp> Ops => _ops;

    /// <summary>The <see cref="EmbedFont"/> arguments, in call order.</summary>
    internal IReadOnlyList<EmbeddedFont> Fonts => _fonts;

    /// <summary>The <see cref="RegisterImage"/> arguments, in call order.</summary>
    internal IReadOnlyList<IrImage> Images => _images;

    /// <summary>The <see cref="BeginPage"/> arguments, in call order.</summary>
    internal IReadOnlyList<PageSize> Pages => _pages;

    /// <summary>The metadata <see cref="BeginDoc"/> received, or <see langword="null"/> if it was never called.</summary>
    internal PdfDocMeta? Meta { get; private set; }

    /// <summary>The profile <see cref="BeginDoc"/> received.</summary>
    internal PdfProfile Profile { get; private set; }

    /// <summary>The determinism bit <see cref="BeginDoc"/> received.</summary>
    internal bool Deterministic { get; private set; }

    /// <summary>How many times <see cref="Dispose"/> was called. The driver must never call it.</summary>
    internal int DisposeCount { get; private set; }

    /// <summary>What <see cref="EndDoc"/> returns — a stand-in for the finished PDF.</summary>
    internal byte[] Document { get; init; } = [0x25, 0x50, 0x44, 0x46];

    /// <inheritdoc/>
    public void BeginDoc(PdfDocMeta meta, PdfProfile profile, bool deterministic)
    {
        _calls.Add(nameof(IPdfEmitter.BeginDoc));
        Meta = meta;
        Profile = profile;
        Deterministic = deterministic;
    }

    /// <inheritdoc/>
    public void EmbedFont(IrFont font, ReadOnlyMemory<byte> subsetBytes, string subsetTag,
                          IReadOnlyList<ushort> usedGids, IReadOnlyDictionary<ushort, string> gidToUnicode,
                          IReadOnlyDictionary<ushort, ushort> gidToAdvance, ushort unitsPerEm,
                          ushort glyphCount, SyntheticStyle synthetic, FontDescriptorFacts descriptor)
    {
        _calls.Add(nameof(IPdfEmitter.EmbedFont));
        _fonts.Add(new EmbeddedFont(
            font, subsetBytes, subsetTag, usedGids, gidToUnicode, gidToAdvance, unitsPerEm, glyphCount,
            synthetic, descriptor));
    }

    /// <inheritdoc/>
    public void RegisterImage(IrImage payload)
    {
        _calls.Add(nameof(IPdfEmitter.RegisterImage));
        _images.Add(payload);
    }

    /// <inheritdoc/>
    public void BeginPage(double widthPt, double heightPt)
    {
        _calls.Add(nameof(IPdfEmitter.BeginPage));
        _pages.Add(new PageSize(widthPt, heightPt));
    }

    /// <inheritdoc/>
    public void Save() => Record(nameof(IPdfEmitter.Save), new IrSaveOp());

    /// <inheritdoc/>
    public void Restore() => Record(nameof(IPdfEmitter.Restore), new IrRestoreOp());

    /// <inheritdoc/>
    public void ClipRect(IrRect rect) => Record(nameof(IPdfEmitter.ClipRect), new IrClipRectOp(rect));

    /// <inheritdoc/>
    public void FillRect(IrRect rect, uint rgba, IrTile? tile = null) =>
        Record(nameof(IPdfEmitter.FillRect), new IrFillRectOp(rect, rgba) { Tile = tile });

    /// <inheritdoc/>
    public void FillPath(IReadOnlyList<IrPathSeg> path, uint rgba, IrFillRule fillRule, IrTile? tile = null) =>
        Record(nameof(IPdfEmitter.FillPath), new IrFillPathOp(path, rgba, fillRule) { Tile = tile });

    /// <inheritdoc/>
    public void StrokePath(IReadOnlyList<IrPathSeg> path, uint rgba, double widthPt,
                           IReadOnlyList<double>? dash, IrLineCap cap, IrLineJoin join) =>
        Record(nameof(IPdfEmitter.StrokePath), new IrStrokePathOp(path, rgba, widthPt, dash, cap, join));

    /// <inheritdoc/>
    public void Line(double x1, double y1, double x2, double y2, uint rgba, double widthPt,
                     IReadOnlyList<double>? dash) =>
        Record(nameof(IPdfEmitter.Line), new IrLineOp(x1, y1, x2, y2, rgba, widthPt, dash));

    /// <inheritdoc/>
    public void TextRun(IrTextOp run) => Record(nameof(IPdfEmitter.TextRun), run);

    /// <inheritdoc/>
    public void Image(int imageId, IrRect rect) =>
        Record(nameof(IPdfEmitter.Image), new IrImageOp(imageId, rect));

    /// <summary>The links, in call order.</summary>
    internal IReadOnlyList<IrLink> Links => _links;

    /// <inheritdoc/>
    public void Link(IrLink link)
    {
        _calls.Add(nameof(IPdfEmitter.Link));
        _links.Add(link);
    }

    /// <inheritdoc/>
    public void EndPage() => _calls.Add(nameof(IPdfEmitter.EndPage));

    /// <inheritdoc/>
    public byte[] EndDoc()
    {
        _calls.Add(nameof(IPdfEmitter.EndDoc));
        return Document;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _calls.Add(nameof(IDisposable.Dispose));
        DisposeCount++;
    }

    private void Record(string member, IrOp op)
    {
        _calls.Add(member);
        _ops.Add(op);
    }

    /// <summary>One <see cref="IPdfEmitter.EmbedFont"/> call, argument for argument.</summary>
    /// <param name="Font">The <c>fonts[]</c> record that was embedded.</param>
    /// <param name="SubsetBytes">The subset font file.</param>
    /// <param name="SubsetTag">The six-letter subset tag.</param>
    /// <param name="UsedGids">The retained gids.</param>
    /// <param name="GidToUnicode">The gid-to-cluster map.</param>
    /// <param name="GidToAdvance">The gid-to-design-unit-advance map.</param>
    /// <param name="UnitsPerEm">The face's em square.</param>
    /// <param name="GlyphCount">The subset program's <c>maxp.numGlyphs</c>, as handed over.</param>
    /// <param name="Synthetic">FS-06 §14's flags, as handed over.</param>
    /// <param name="Descriptor">What its font descriptor states.</param>
    internal sealed record EmbeddedFont(
        IrFont Font,
        ReadOnlyMemory<byte> SubsetBytes,
        string SubsetTag,
        IReadOnlyList<ushort> UsedGids,
        IReadOnlyDictionary<ushort, string> GidToUnicode,
        IReadOnlyDictionary<ushort, ushort> GidToAdvance,
        ushort UnitsPerEm,
        ushort GlyphCount,
        SyntheticStyle Synthetic,
        FontDescriptorFacts Descriptor)
    {
        /// <summary>The <c>IrFont.Id</c> of <see cref="Font"/> — the key the driver looked the payload up by.</summary>
        internal int FontId => Font.Id;
    }

    /// <summary>One <see cref="IPdfEmitter.BeginPage"/> call.</summary>
    /// <param name="WidthPt">Page width, pt.</param>
    /// <param name="HeightPt">Page height, pt.</param>
    internal readonly record struct PageSize(double WidthPt, double HeightPt);
}
