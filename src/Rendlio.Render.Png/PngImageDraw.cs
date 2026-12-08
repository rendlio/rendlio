using System.Globalization;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §11's <c>Image</c> row for one rasterisation: each <c>image</c> op decoded once per
/// <c>imageId</c>, filtered onto the whole device pixels its rectangle covers, and blitted there
/// 1:1.
/// </summary>
/// <remarks>
/// <para>
/// <b>One decoder per codec, both first-party, and neither decides the pixels twice.</b> A
/// <c>png</c> payload goes through <c>Rendlio.Ir.PngDecoder</c> and a <c>jpeg</c> payload through
/// <c>Rendlio.Ir.JpegDecoder</c> — the decodes FS-07 §6's implementation note homes below both
/// back-ends precisely so that the samples this row draws and the samples §6 deflates into a PDF
/// are one reading of one file. The JPEG half of that was <see cref="SKCodec"/>'s until RE-1249,
/// because nothing in this tree decoded a DCT stream; FS-12 §14.3's "image codecs are Skia's"
/// clause no longer reaches any path in this repository, and <c>fuzz-jpeg-decode</c> is the target
/// that followed the code here.
/// </para>
/// <para>
/// <b>Neither decode is colour-managed, and that is the determinism rule rather than an
/// oversight.</b> Both paths produce 8-bit sRGB samples with a <see langword="null"/> colour space:
/// Skia's colour management is skcms, whose transforms are CPU-dispatched SIMD, so a transform here
/// would make the page's bytes a function of the host as well as of the file — which FS-00 §3 R4
/// forbids and FS-07 §8's cross-platform identity would catch with no local repro. A <c>gAMA</c>,
/// <c>sRGB</c> or <c>iCCP</c> chunk therefore alters no sample (<c>PngDecoder</c>'s own remarks say
/// the same from the other side), and what a renderer owes those chunks is FS-07's open images
/// question rather than this file's.
/// </para>
/// <para>
/// <b>A CMYK JPEG is no longer the asymmetry it was, and the reason is that both fronts now read
/// it the same way.</b> FS-07 §6 and §11 recorded a document that rasterised to a picture and
/// emitted as a PDF that dropped it, because <see cref="SKCodec"/> converted an Adobe CMYK or YCCK
/// frame itself and §6 row 2's transcode had no decoder behind it. Row 2 has one now and this row
/// calls the same one, so the four-component inversion FS-07 OPEN-3 and OPEN-23 own is applied
/// once, in <c>JpegDecoder</c>, and both back-ends draw its output. Nothing is inverted or chosen
/// here.
/// </para>
/// <para>
/// <b>What moved when the decoder did, and what did not.</b> <c>JpegDecoder</c> reconstructs
/// subsampled chroma by replication where libjpeg interpolates, so a 4:2:0 or 4:2:2 photograph
/// rasterises a few counts differently from the way it did through <see cref="SKCodec"/> — §11
/// states that and <c>JpegDecoderDifferentialTests</c> measures it. No committed pin moved with
/// the swap: <c>PNG/image-resample</c>'s JPEG is the only one any fixture draws and it is a
/// single-component frame with no chroma to reconstruct, which the two decoders agree on byte for
/// byte.
/// </para>
/// <para>
/// <b>Everything below is a fallback, never a throw.</b> FS-00 §10 keeps a document the rest of the
/// engine renders from failing on one picture, so an unresolved id, an unknown codec, bytes that do
/// not decode, a rectangle smaller than a device pixel and a resample larger than the budget are
/// each a <see cref="PngImageFallback"/> recorded on the table — which
/// <see cref="PngImageReport.Record"/> turns into FS-07 §6's <c>unsupported</c> entry and W7005.
/// The one exception is the native-bytes hook: an exception out of it is a resource limit refusing
/// the run, which is FS-09 §4's <c>ResourceLimit</c> and not a page with a picture missing.
/// </para>
/// </remarks>
/// <param name="images">The document's seam: the table, the hook and the budget.</param>
/// <param name="dpi">
/// The resolution the page is being rasterised at, which is what turns the op's points into the
/// device rect the filter's target grid is.
/// </param>
internal sealed class PngImageDraw(PngImageTable images, int dpi) : IDisposable
{
    /// <summary>The page's own points → device pixels factor, FS-07 §10.2's and not a second one.</summary>
    /// <remarks>
    /// Read out of <see cref="PngGeometry.ScaleFor"/> and widened, rather than recomputed as
    /// <c>dpi / 72.0</c>: the canvas prefix every other §11 row plays through is the
    /// <see langword="float"/> that function returns, and the two spellings differ in the last bits
    /// — which is a rounded device edge away from moving a pixel. One scale per page, taken from
    /// where the page took it.
    /// </remarks>
    private readonly double _scale = PngGeometry.ScaleFor(dpi);

    private readonly PngImageTable _images = images;

    /// <summary>
    /// One decode attempt per <c>imageId</c> — the raster, or the cause it was refused for —
    /// cached so a second op naming the same id neither decodes again nor asks the hook again.
    /// </summary>
    private Dictionary<int, Attempt>? _decoded;

    /// <summary>What the hook has been told this rasterisation holds, for the release on dispose.</summary>
    private long _registered;

    /// <summary>
    /// What one pixel of a <c>png</c> payload is registered against FS-12 §7 item 4's cap:
    /// the decoded raster's own four bytes.
    /// </summary>
    /// <remarks>
    /// <b>This is an understatement and it predates RE-1249, which is the only reason it is still
    /// four.</b> <see cref="PngDecoder"/>'s own peak is higher — the inflated scanlines are live
    /// while the colour and alpha planes are being filled, which at 16-bit RGBA is about twelve
    /// bytes a pixel rather than four — and the interleave below adds a fifth to eighth. RE-1249
    /// corrected the <c>jpeg</c> half because RE-1249 is what made it wrong: the route it replaced
    /// decoded row by row into a bitmap and really did peak near the registered figure, and the
    /// route it installed does not. Correcting this half moves two committed expectations
    /// (<c>Fs07ImageRowTests</c>' <c>[4L, -4L]</c> and <c>Fs07ImageResampleFixtureTests</c>'
    /// <c>[16L, 64L, -80L]</c>) on a question no part of this change touched, so it is filed rather
    /// than folded in.
    /// </remarks>
    private const int PngDecodeBytesPerPixel = MitchellResampler.BytesPerPixel;

    /// <summary>
    /// What one pixel of a <c>jpeg</c> payload is registered against the same cap, given the frame's
    /// component count.
    /// </summary>
    /// <param name="components">The <c>SOFn</c> component count the header read, 1, 3 or 4.</param>
    /// <returns>Bytes per pixel, as an upper bound on the decode's live peak.</returns>
    /// <remarks>
    /// <para>
    /// <b>The arithmetic, because a cap denominated in pixels is only as safe as the
    /// bytes-per-pixel behind it.</b> <see cref="JpegDecoder"/> is not a row-at-a-time decoder and
    /// cannot be: a progressive frame's coefficients are complete only after the last scan, so every
    /// block of every component is held before one sample is produced. At the peak — inside the
    /// inverse transform — three things are live at once, per frame pixel:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// <b>4 bytes per component</b> — the quantized coefficients, an <c>int</c> per sample.
    /// </description></item>
    /// <item><description>
    /// <b>1 byte per component</b> — the transformed sample planes, which are filled while the
    /// coefficient arrays are still referenced by the frame.
    /// </description></item>
    /// <item><description>
    /// <b>3 bytes</b> — the RGB plane every route produces.
    /// </description></item>
    /// </list>
    /// <para>
    /// So <c>(5 × components) + 3</c>: 8 for greyscale, 18 for YCbCr or RGB, 23 for CMYK or YCCK.
    /// The figure is an upper bound rather than a measurement, twice over — a subsampled component's
    /// planes are a quarter or a half of a frame pixel each, and the interleave that follows
    /// (<see cref="MitchellResampler.BytesPerPixel"/> beside the RGB plane, so seven) happens after
    /// the coefficients are unreachable and is below every value above. What it does not model is
    /// the MCU alignment slack, which is at most one MCU row and one MCU column and is inside the
    /// rounding at any size where this cap is the thing that matters.
    /// </para>
    /// <para>
    /// FS-12 §11.2 carries the same table, because the clause that caps images in <em>pixels</em> is
    /// where a reader goes to find out what a pixel costs.
    /// </para>
    /// </remarks>
    private static int JpegDecodeBytesPerPixel(int components) => (5 * components) + 3;

    /// <summary>
    /// Plays one <c>image</c> op: FS-07 §11's row, or FS-07 §6's fallback with the cause recorded.
    /// </summary>
    /// <param name="canvas">
    /// The canvas, carrying §10.2's scale prefix and whatever clip the ops before it established.
    /// </param>
    /// <param name="op">The op: the table index and the rectangle in IR points.</param>
    internal void Draw(SKCanvas canvas, IrImageOp op)
    {
        if (!TryDeviceRect(
            op.Rect,
            out int left,
            out int top,
            out long deviceWidth,
            out long deviceHeight))
        {
            _images.FellBack(op.ImageId, PngImageFallback.SubPixelRect);
            return;
        }

        // The destination grid is bounded before anything is allocated for it, and by the same
        // budget the decode is: FS-12 §11 puts the real guards upstream and asks this front for a
        // backstop. Both halves are checked — the target itself, and the intermediate the
        // separable filter needs between its passes — because an op whose rectangle lies far off
        // the page is not culled (FS-07 §1) and its device rect is as large as it says.
        //
        // Each side is bounded before their product is formed, and both are still the widths the
        // rounding produced. Snap's clamp admits a rect spanning int's whole range, whose sides
        // are 2^32 - 1 device pixels: narrowed first, such a side reads as a small — or negative —
        // number, both guards admit it, and the resample raises for a target no buffer can hold,
        // out of a page whose document IrValidator accepts (FS-08 §7 bounds an op's rect by
        // finiteness and sign and by nothing else). The bound on one side is the budget itself,
        // because a side above it is already over it — the other side is at least one whole device
        // pixel — and int.MaxValue, because the resampled target is one byte[] indexed by an int
        // whatever the budget is set to. Past both, the product cannot overflow the long it is
        // formed in — which, with the sides unbounded, it can.
        long maxSide = Math.Min(_images.MaxImagePixels, int.MaxValue);
        if (deviceWidth > maxSide
            || deviceHeight > maxSide
            || deviceWidth * deviceHeight > _images.MaxImagePixels)
        {
            _images.FellBack(op.ImageId, PngImageFallback.BudgetExceeded);
            return;
        }

        // The one narrowing, on the far side of the bound that makes it exact.
        int width = (int)deviceWidth;
        int height = (int)deviceHeight;

        if (Decode(op.ImageId) is not { } raster)
        {
            // Decode has already recorded the cause: the id, the codec or the bytes.
            return;
        }

        // The third guard, over what the resample holds that the two grids above are not: the band
        // between its passes and its two tap tables. In BYTES, against what the budget's pixels
        // buy, because those are the buffers whose pixel is not four bytes — a band pixel is four
        // doubles, and a tap table is one window origin and `Count` weights per destination index,
        // where that count grows with the ratio of the two extents rather than with either of
        // them. Holding their pixel counts against a pixel budget made the largest allocation on
        // this path eight times looser than the cost it stood in front of, and held nothing at all
        // in front of the tables; holding the grids' bytes against it would refuse pictures the
        // operator's own limit admits. One ceiling, over exactly what the other two do not bound.
        if (MitchellResampler.WorkingSetBytes(raster.Width, raster.Height, width, height)
            > MitchellResampler.BudgetBytes(_images.MaxImagePixels))
        {
            _images.FellBack(op.ImageId, PngImageFallback.BudgetExceeded);
            return;
        }

        byte[] pixels = MitchellResampler.Resample(
            raster.Pixels,
            raster.Width,
            raster.Height,
            width,
            height);

        // Rgba8888 / Unpremul / no colour space, the way the samples were decoded: the only step
        // Skia takes between this buffer and the surface is the premultiply its own Rgba8888
        // render target needs, and there is no colour transform at all because a null source
        // colour space leaves skcms out of the draw entirely (see the type's remarks).
        SKImageInfo info = new(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);

        using SKImage image = SKImage.FromPixelCopy(info, pixels)
            ?? throw new InvalidOperationException(string.Format(
                CultureInfo.InvariantCulture,
                "Skia refused a {0}x{1} px RGBA image for the {2:N0} resampled bytes of image id "
                + "{3}. The buffer is exactly width x height x 4 and the budget above already "
                + "admitted it, so this is a wiring fault rather than a document.",
                width,
                height,
                pixels.Length,
                op.ImageId));

        // The blit is 1:1 at integer device coordinates, so the matrix is dropped for it and
        // nothing is sampled: FS-07 §11 puts the filtering in the resample above precisely so that
        // Skia's own sampler — whose float paths are CPU-dispatched — never chooses a pixel. Inside
        // a Save/Restore pair, which restores the page prefix and leaves the clip alone: a clip is
        // in device space once it is set, so ResetMatrix cannot widen the one the ops above
        // established (FS-08 §5's save/restore nesting is the document's, and this pair is balanced
        // whatever it does).
        canvas.Save();
        try
        {
            canvas.ResetMatrix();

            // No paint: FS-07 §5 makes the blend mode always Normal, which is Skia's default
            // SrcOver, and a 1:1 Nearest blit has no edge to antialias. Passing a paint would be
            // the one place this row could acquire a state the display list did not ask for.
            canvas.DrawImage(
                image,
                new SKPoint(left, top),
                new SKSamplingOptions(SKFilterMode.Nearest));
        }
        finally
        {
            canvas.Restore();
        }

        _images.Drew(op.ImageId);
    }

    /// <summary>Releases the rasterisation's decoded rasters and the hook's registration.</summary>
    public void Dispose()
    {
        _decoded = null;

        if (_registered > 0)
        {
            // Paired with the registrations Decode made, so a document does not accumulate
            // pressure for pages it has finished (FS-12 §7 item 4's "pass a negative value to
            // release"). Zeroed first: the release must happen once even if the hook throws, and a
            // hook that throws on a release is a host defect this method cannot answer.
            long release = _registered;
            _registered = 0;
            _images.TrackNativeBytes?.Invoke(-release);
        }
    }

    /// <summary>
    /// FS-07 §11's "decoded once, cached per imageId": the raster for one id, or
    /// <see langword="null"/> when FS-07 §6's fallback was taken and recorded.
    /// </summary>
    /// <param name="imageId">The op's table index.</param>
    /// <returns>The decoded raster, or <see langword="null"/>.</returns>
    /// <remarks>
    /// The refusal is cached as a <see langword="null"/> entry, not only the success: a page that
    /// draws one undecodable image four times asks the codec once, records four occurrences — FS-09
    /// §6 counts occurrences — and raises one W7005, which is
    /// <see cref="PngImageReport.Record"/>'s deduplication.
    /// </remarks>
    private Raster? Decode(int imageId)
    {
        _decoded ??= [];
        if (!_decoded.TryGetValue(imageId, out Attempt attempt))
        {
            attempt = DecodeOnce(imageId);
            _decoded[imageId] = attempt;
        }

        if (attempt.Raster is null)
        {
            // The decode happens once and the occurrence is recorded every time: FS-09 §6 counts
            // occurrences, so an op that asks for an undecodable picture is one of them whether or
            // not the codec was consulted for it.
            _images.FellBack(imageId, attempt.Fallback);
        }

        return attempt.Raster;
    }

    /// <summary>Decodes one image, for the one call per id <see cref="Decode(int)"/> makes.</summary>
    /// <param name="imageId">The op's table index.</param>
    /// <returns>The raster, or the cause it was refused for.</returns>
    private Attempt DecodeOnce(int imageId)
    {
        if (_images.Find(imageId) is not { } entry)
        {
            return new Attempt(null, PngImageFallback.Unresolved);
        }

        bool png = string.Equals(entry.Codec, "png", StringComparison.Ordinal);
        bool jpeg = string.Equals(entry.Codec, "jpeg", StringComparison.Ordinal);
        if (!png && !jpeg)
        {
            // FS-08 §3 admits the two tokens and IrValidator reports anything else as
            // UnsupportedImageCodec, so this is a document IrValidator would refuse — answered with
            // the fallback rather than a throw, because FS-00 §10 keeps a refusal upstream.
            return new Attempt(null, PngImageFallback.UnsupportedCodec);
        }

        // The header before the decode, and for two reasons at once: it is what the pixel count
        // the hook is told comes from — FS-12 §11.2's own guard reads exactly this, without
        // calling a codec — and it is how the declared codec is checked against the bytes. A png
        // entry carrying JPEG bytes is not a png this front can decode, and reporting it as
        // undecodable is what it is.
        if (!ImageHeader.TryRead(entry.Bytes, out ImageHeader header)
            || (png && header.Codec != ImageCodec.Png)
            || (jpeg && header.Codec != ImageCodec.Jpeg))
        {
            return new Attempt(null, PngImageFallback.Undecodable);
        }

        long pixels = (long)header.Width * header.Height;
        if (pixels > _images.MaxImagePixels)
        {
            return new Attempt(null, PngImageFallback.BudgetExceeded);
        }

        // Registered before the allocation, which is the whole point of FS-12 §7 item 4: the cap
        // refuses a decode it cannot absorb rather than discovering it afterwards. An exception out
        // of the hook ends the run; it is not caught here (see the type's remarks).
        long bytes = pixels * (png ? PngDecodeBytesPerPixel : JpegDecodeBytesPerPixel(header.Components));
        _images.TrackNativeBytes?.Invoke(bytes);
        _registered += bytes;

        try
        {
            return DecodePayload(entry, png);
        }
        catch (InvalidDataException)
        {
            // Both decoders' one refusal type: every structural rule of the format, the cap each
            // takes as defence in depth, a zlib stream whose Adler-32 does not hold, a JPEG frame
            // outside the Huffman 8-bit processes, entropy data that stops short. The message names
            // the chunk or the marker; W7005 names the image, and the two are different audiences.
            return new Attempt(null, PngImageFallback.Undecodable);
        }
    }

    /// <summary>Either first-party decode, interleaved to the RGBA layout this row blits.</summary>
    /// <param name="entry">The table entry.</param>
    /// <param name="png">Whether the payload is a PNG; a JPEG otherwise.</param>
    /// <returns>The raster.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a decodable image of that codec.</exception>
    /// <remarks>
    /// <para>
    /// <b>One method for both codecs, because the two decoders now return the same thing.</b> Each
    /// hands back a <see cref="DecodedImage"/> — three bytes a pixel and a separate alpha plane —
    /// which is the shape FS-07 §6 row 4's <c>SMask</c> wants and not the one this row wants, so
    /// the interleave is here. A JPEG's alpha plane is always <see langword="null"/>: no coding
    /// process ITU-T T.81 defines carries one.
    /// </para>
    /// <para>
    /// A null alpha plane is an image every pixel of which is opaque — never an absent channel —
    /// so it becomes 255 rather than 0, which is the difference between a picture and a hole.
    /// </para>
    /// <para>
    /// The count comes off the colour plane rather than from width × height, because both decoders'
    /// contract is that it is exactly three bytes a pixel — so the loop bound and the indices it
    /// uses are one number and cannot disagree at a large size.
    /// </para>
    /// </remarks>
    private Attempt DecodePayload(IrImage entry, bool png)
    {
        DecodedImage decoded = png
            ? PngDecoder.Decode(entry.Bytes, _images.MaxImagePixels)
            : JpegDecoder.Decode(entry.Bytes, _images.MaxImagePixels);

        int count = decoded.Rgb.Length / 3;
        byte[] rgba = new byte[count * MitchellResampler.BytesPerPixel];
        for (int i = 0; i < count; i++)
        {
            int at = i * MitchellResampler.BytesPerPixel;
            rgba[at] = decoded.Rgb[i * 3];
            rgba[at + 1] = decoded.Rgb[(i * 3) + 1];
            rgba[at + 2] = decoded.Rgb[(i * 3) + 2];
            rgba[at + 3] = decoded.Alpha is null ? byte.MaxValue : decoded.Alpha[i];
        }

        return new Attempt(new Raster(decoded.Width, decoded.Height, rgba), default);
    }

    /// <summary>
    /// FS-07 §11's device rect: the op's rectangle through the page's own scale, rounded to whole
    /// device pixels.
    /// </summary>
    /// <param name="rect">The op's rectangle, in IR points.</param>
    /// <param name="left">The rect's left edge in device pixels.</param>
    /// <param name="top">The rect's top edge in device pixels.</param>
    /// <param name="width">
    /// The rect's width in whole device pixels; at least 1 on success, and a
    /// <see langword="long"/> because two clamped edges differ by up to 2^32 - 1 — a width the
    /// caller refuses against FS-12 §11.2's budget rather than one this method narrows to fit.
    /// </param>
    /// <param name="height">The rect's height in whole device pixels, on the same terms.</param>
    /// <returns>
    /// Whether the rectangle covers at least one whole device pixel. <see langword="false"/> is
    /// FS-07 §11's "a destination rect smaller than one device pixel draws nothing", and a
    /// rectangle carrying a non-finite number — which FS-08 §7 reports as <c>NonFiniteValue</c> —
    /// takes the same branch rather than rounding to something.
    /// </returns>
    /// <remarks>
    /// <b>Each of the four edges is rounded, and then the sides are the differences.</b> Rounding
    /// the origin and the sides separately would let a rect of constant width change width as it
    /// moves; rounding the edges keeps every edge within half a device pixel of where the display
    /// list put it, which is the property FS-07 §11's row states and OPEN-24 carries the question
    /// about. Half-to-even, so an edge exactly between two pixels does not always go the same way
    /// — FS-08 §6.1's rule for a number, applied to a coordinate.
    /// </remarks>
    private bool TryDeviceRect(
        IrRect rect,
        out int left,
        out int top,
        out long width,
        out long height)
    {
        left = 0;
        top = 0;
        width = 0L;
        height = 0L;

        if (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y)
            || !double.IsFinite(rect.W) || !double.IsFinite(rect.H))
        {
            return false;
        }

        int snappedLeft = Snap(rect.X * _scale);
        int snappedTop = Snap(rect.Y * _scale);
        long snappedWidth = (long)Snap((rect.X + rect.W) * _scale) - snappedLeft;
        long snappedHeight = (long)Snap((rect.Y + rect.H) * _scale) - snappedTop;

        if (snappedWidth < 1L || snappedHeight < 1L)
        {
            return false;
        }

        left = snappedLeft;
        top = snappedTop;
        width = snappedWidth;
        height = snappedHeight;
        return true;
    }

    /// <summary>One device coordinate, rounded half to even and clamped to what an int can hold.</summary>
    /// <param name="value">The coordinate in device pixels, unrounded.</param>
    /// <returns>The whole device pixel.</returns>
    /// <remarks>
    /// The clamp is not decoration: FS-08 §7 admits a page side up to 14400 pt but puts no bound on
    /// an op's own coordinates, so a hand-authored display list can carry 1e300 — and a
    /// <see langword="double"/> outside <see langword="int"/>'s range has no defined conversion.
    /// Clamped, the rect is enormous and the budget above refuses it — which is why the sides leave
    /// <see cref="TryDeviceRect"/> as a <see langword="long"/>: two clamped edges differ by up to
    /// 2^32 - 1, so narrowing them before that budget has read them would hand it a wrapped width
    /// and deny this sentence. Unclamped, the sides would be whatever the conversion happened to
    /// produce.
    /// </remarks>
    private static int Snap(double value) => (int)Math.Clamp(
        Math.Round(value, MidpointRounding.ToEven),
        int.MinValue,
        int.MaxValue);

    /// <summary>One decoded image: RGBA, un-premultiplied, row-major from the top-left.</summary>
    /// <param name="Width">Pixel width.</param>
    /// <param name="Height">Pixel height.</param>
    /// <param name="Pixels">Exactly <c>Width × Height × 4</c> bytes.</param>
    private sealed record Raster(int Width, int Height, byte[] Pixels);

    /// <summary>What one decode attempt produced, cached per <c>imageId</c>.</summary>
    /// <param name="Raster">The decoded image, or <see langword="null"/> when it was refused.</param>
    /// <param name="Fallback">
    /// Why it was refused, meaningful only when <paramref name="Raster"/> is
    /// <see langword="null"/>. Kept beside the refusal rather than re-derived, so a second op
    /// naming the same id records the same cause without asking the codec again.
    /// </param>
    private readonly record struct Attempt(Raster? Raster, PngImageFallback Fallback);
}
