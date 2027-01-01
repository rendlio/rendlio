using Rendlio.Ir;

namespace Rendlio.Render.Png;

/// <summary>Why FS-07 §6's fallback was taken for one <c>image</c> op instead of drawing it.</summary>
/// <remarks>
/// A closed set, because <see cref="PngWarnings.ImageNotDrawnReasons"/> publishes one phrase per
/// value and FS-09 §6 does not let a call site word a warning. Every value is a property of the
/// document or of the resolution it is drawn at — never of the host — so a cause is reproducible
/// (FS-00 §3 R4).
/// </remarks>
public enum PngImageFallback
{
    /// <summary>
    /// <see cref="IrImageOp.ImageId"/> matched no entry of the table. FS-08 §7 reports such a
    /// document as <c>ImageIdOutOfRange</c>, so this is reachable from a document
    /// <c>IrValidator</c> would refuse — and from a caller that supplied no table at all.
    /// </summary>
    Unresolved,

    /// <summary>
    /// <see cref="IrImage.Codec"/> is neither <c>"png"</c> nor <c>"jpeg"</c>. FS-08 §3 admits only
    /// those two and <c>IrValidator</c> reports anything else as <c>UnsupportedImageCodec</c>.
    /// </summary>
    UnsupportedCodec,

    /// <summary>
    /// The bytes did not decode: they are not the codec they claim, or they break one of its
    /// structural rules.
    /// </summary>
    Undecodable,

    /// <summary>
    /// The op's rectangle covers no whole device pixel at this resolution — an image 0.3 pt wide at
    /// 96 dpi has nowhere to be drawn (FS-07 §11).
    /// </summary>
    SubPixelRect,

    /// <summary>
    /// The resample is larger than the image-pixel budget admits (FS-12 §11's backstop) — the
    /// decoded image or the destination rectangle in whole device pixels, each in the pixels FS-12
    /// §11.2 states the budget in, or what <see cref="MitchellResampler"/> holds between the two,
    /// in the bytes that budget's pixels buy.
    /// </summary>
    BudgetExceeded,
}

/// <summary>What became of one <c>image</c> op (FS-07 §6, §11).</summary>
/// <param name="ImageId">The op's <see cref="IrImageOp.ImageId"/>.</param>
/// <param name="Fallback">
/// Why FS-07 §6's fallback was taken, or <see langword="null"/> when the image was drawn.
/// </param>
public sealed record PngImageOutcome(int ImageId, PngImageFallback? Fallback);

/// <summary>
/// FS-07 §11's <c>images[]</c> seam: the table an <c>image</c> op's <c>imageId</c> indexes, the
/// optional native-buffer hook FS-12 §7.4 wants around each decode, and what became of every
/// <c>image</c> op drawn through it.
/// </summary>
/// <remarks>
/// <para>
/// <b>An argument rather than a field on the document, for the reason §11 makes the face lookup
/// one.</b> <c>PngRasteriser.RasterisePage</c> takes an <see cref="IrPage"/>, and a page does not
/// carry its document's resources — FS-08 §3 puts <c>images[]</c> on <c>DocumentIr</c> because the
/// ids are document-scoped. So the table arrives beside the page, the way
/// <see cref="IFontFaceSource"/> does, and a caller that has one always has it.
/// </para>
/// <para>
/// <b>It accumulates, and that is what carries FS-07 §6's report half back to a caller who has a
/// <c>ReportBuilder</c>.</b> FS-07 §1 freezes the emitter seam as "IR in, bytes out" and nothing on
/// it reaches a <c>ReportBuilder</c>; §10's raster seam owes the same discipline, and the PDF side
/// answers it by counting at the moment of decision and exposing the tallies for
/// <c>PdfNotdefPlaceholders.Record</c> to turn into entries after the fact. This is that shape:
/// the rasteriser appends one <see cref="PngImageOutcome"/> per <c>image</c> op it plays, and
/// <see cref="PngImageReport.Record"/> turns the list into FS-07 §6's <c>unsupported</c> entries
/// and W7005. Nothing here formats a message or names a feature id.
/// </para>
/// <para>
/// <b>One per document, not one per page.</b> <see cref="Outcomes"/> is the document's tally, so
/// the same instance is handed to every page's rasterisation and read once at the end — which is
/// also why the decode cache is <em>not</em> here: a decoded raster is native pixels sized by the
/// page's device rect, and holding one per image across a document would keep every page's
/// resample alive for the last page's benefit. §11's "decoded once, cached per imageId" is
/// therefore per rasterisation, exactly as <c>PngRasteriser</c>'s typeface and outline caches are
/// per page and for the same reason.
/// </para>
/// <para>
/// <b>Not thread-safe, deliberately.</b> FS-07 §10 rasterises a document's pages in order on one
/// thread (FS-12 §5 caps the work rather than parallelising it), and a lock here would buy
/// nothing but the impression that concurrent rasterisation is supported.
/// </para>
/// </remarks>
public sealed class PngImageTable
{
    private readonly IReadOnlyList<IrImage> _images;
    private readonly List<PngImageOutcome> _outcomes = [];

    /// <summary>Builds the seam over a document's image table.</summary>
    /// <param name="images">
    /// <c>DocumentIr.Images</c>, whose entry at index <c>i</c> has <c>Id == i</c> (FS-08 §3 makes
    /// the ids dense and 0-based). May be empty — a document with no images is the common case, and
    /// a page that then carries an <c>image</c> op takes FS-07 §6's fallback with
    /// <see cref="PngImageFallback.Unresolved"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="images"/> is <see langword="null"/>.</exception>
    public PngImageTable(IReadOnlyList<IrImage> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        _images = images;
    }

    /// <summary>
    /// FS-12 §7.4's hook: called with the bytes a decode is about to allocate natively, before it
    /// allocates them, and with the same count negated when the rasterisation releases them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A delegate, because this project references no governor.</b> FS-00 §4 makes EMIT's job IR
    /// → bytes; <c>ResourceGovernor</c> is <c>Rendlio.Ooxml</c>'s and a reference to it from here
    /// would give an emitter the parse stage's closure — the same rule that keeps
    /// <c>Rendlio.Text</c> out of this project (§11). <c>Rendlio.Engine</c> wires
    /// <c>governor.AddTrackedNativeBytes</c> into it, which is where the cap and the refusal live.
    /// </para>
    /// <para>
    /// <b>Who owns what.</b> This front owns the <em>count</em> — <c>width × height × 4</c>, the
    /// decoded raster's own size, read out of the codec header before the decode so the number is
    /// known in time — and the pairing: every positive call is matched by a negative one when the
    /// rasterisation's cache is released, so a multi-page document does not accumulate pressure for
    /// pages it has finished. The hook owns the policy: FS-12 §7 item 4's cap, the
    /// <c>ResourceLimitException</c> that refuses a decode the cap cannot absorb, and the GC
    /// pressure. An exception out of the hook is therefore a run-level refusal and is <em>not</em>
    /// caught as an image fallback — a resource limit is FS-09 §4's <c>ResourceLimit</c> status,
    /// not a document that renders with one picture missing.
    /// </para>
    /// <para>
    /// The release call is made with the cap already satisfied, so it cannot refuse; it is still
    /// routed through the same delegate because the registration it undoes went through it.
    /// </para>
    /// </remarks>
    public Action<long>? TrackNativeBytes { get; init; }

    /// <summary>
    /// Called every so many ops of a page, so that a host can end a long one by throwing (FS-12 §6), or
    /// <see langword="null"/>. It stands here because this table is what a host hands to the rasteriser.
    /// </summary>
    public Action? Checkpoint { get; init; }

    /// <summary>
    /// The most pixels any one grid this front holds for an image may cover — FS-12 §11.2's
    /// <c>RENDLIO_MAX_IMAGE_PIXELS</c> as this front sees it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A backstop, not the product's limit</b> (FS-12 §11): the parse stage checks a codec
    /// header against the same budget before an image ever reaches the IR, so a value refused here
    /// means that guard was bypassed or a hand-authored display list carried the bytes directly.
    /// It bounds the two grids in the pixels FS-12 §11.2 states it in — the decoded image, through
    /// <c>Rendlio.Ir.PngDecoder</c>'s own <c>maxPixels</c> parameter and the codec header read
    /// before it, and the destination rectangle in whole device pixels — because for those two the
    /// unit also describes the cost, at <c>MitchellResampler.BytesPerPixel</c> each.
    /// </para>
    /// <para>
    /// <b>And it bounds, in bytes, everything the resample between them holds.</b> Neither of the
    /// filter's own buffers has a four-byte pixel: a row of the band between its two passes is four
    /// <see langword="double"/>s a pixel, and a tap table is one window origin and a weight per tap
    /// per destination index, where the tap count grows with the <em>ratio</em> of the two extents
    /// and not with either of them. Counting those in pixels against a pixel budget would leave the
    /// largest allocation on this path eight times looser than its cost and the tables unbounded
    /// altogether; counting the two grids' bytes against it instead would refuse pictures inside
    /// the operator's own limit. So the budget is spent in the one unit each buffer has, and the
    /// conversion between them is written once, in <c>MitchellResampler.BudgetBytes</c>: this many
    /// pixels, as an image, is what resampling one is allowed to hold.
    /// </para>
    /// <para>
    /// The default is <c>ResourceLimits.Default.MaxImagePixels</c>' value, written here as a
    /// literal because this project references neither that type nor the environment
    /// (RENDLIO001/002); <c>Rendlio.Engine</c> passes the run's own limit.
    /// </para>
    /// </remarks>
    public long MaxImagePixels { get; init; } = 100_000_000L;

    /// <summary>
    /// One entry per <c>image</c> op played through this table, in the order the ops were played —
    /// which is page order, then FS-08 §5 array order within a page.
    /// </summary>
    /// <remarks>
    /// One entry per <em>op</em> and not per image: FS-09 §6 counts occurrences, and an image drawn
    /// on four pages is four of them. A caller with a <c>ReportBuilder</c> hands the list to
    /// <see cref="PngImageReport.Record"/>; a caller without one may read it, and the rasteriser
    /// overloads that take no table discard theirs.
    /// </remarks>
    public IReadOnlyList<PngImageOutcome> Outcomes => _outcomes;

    /// <summary>The entry an op's <c>imageId</c> names, or <see langword="null"/>.</summary>
    /// <param name="imageId">The op's <see cref="IrImageOp.ImageId"/>.</param>
    /// <returns>The image, or <see langword="null"/> when the table has no such id.</returns>
    /// <remarks>
    /// Indexed when the ids are the dense 0-based sequence FS-08 §3 requires, and searched
    /// otherwise: a hand-authored display list can carry ids in another order (<c>IrValidator</c>
    /// reports that as <c>NonDenseResourceId</c>), and resolving it by index would hand back the
    /// wrong picture rather than none.
    /// </remarks>
    internal IrImage? Find(int imageId)
    {
        if (imageId >= 0 && imageId < _images.Count && _images[imageId].Id == imageId)
        {
            return _images[imageId];
        }

        foreach (IrImage image in _images)
        {
            if (image.Id == imageId)
            {
                return image;
            }
        }

        return null;
    }

    /// <summary>Records that one <c>image</c> op was drawn as §11's row describes.</summary>
    /// <param name="imageId">The op's <see cref="IrImageOp.ImageId"/>.</param>
    internal void Drew(int imageId) => _outcomes.Add(new PngImageOutcome(imageId, Fallback: null));

    /// <summary>Records that one <c>image</c> op took FS-07 §6's fallback.</summary>
    /// <param name="imageId">The op's <see cref="IrImageOp.ImageId"/>.</param>
    /// <param name="fallback">Why.</param>
    internal void FellBack(int imageId, PngImageFallback fallback) =>
        _outcomes.Add(new PngImageOutcome(imageId, fallback));
}
