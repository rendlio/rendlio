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
/// <b>Two decoders, and neither of them decides the pixels twice.</b> A <c>png</c> payload goes
/// through <c>Rendlio.Ir.PngDecoder</c> — the first-party decode FS-07 §6's implementation note
/// homes below both back-ends precisely so the samples this row draws and the samples §6 row 3
/// deflates into a PDF are one reading of one file. A <c>jpeg</c> payload goes through
/// <see cref="SKCodec"/>, because nothing in this tree decodes a DCT stream (§6 row 1 copies its
/// bytes verbatim into the PDF and decodes nothing), and FS-12 §14.3's "image codecs are Skia's"
/// clause still covers exactly that one.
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
/// <b>The asymmetry a CMYK JPEG creates, stated where it is made.</b> <see cref="SKCodec"/> decodes
/// an Adobe CMYK or YCCK JPEG to RGBA itself, so this back-end draws a picture the PDF back-end
/// refuses until §6 row 2's transcode lands — FS-07 §6 and §11 record the asymmetry and OPEN-3
/// carries the inversion question the PDF row is waiting on. Nothing is inverted or converted here:
/// what Skia hands back is what is drawn.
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

    /// <summary>Decodes one image, for the one call per id <see cref="Decode"/> makes.</summary>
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
        // refuses a decode it cannot absorb rather than discovering it afterwards. The count is the
        // decoded raster's own size — four bytes a pixel, the shape both branches below produce —
        // and it covers the transient buffer Skia's JPEG decode fills as well as the managed copy
        // this cache keeps for the rasterisation. An exception out of the hook ends the run; it is
        // not caught here (see the type's remarks).
        long bytes = pixels * MitchellResampler.BytesPerPixel;
        _images.TrackNativeBytes?.Invoke(bytes);
        _registered += bytes;

        try
        {
            return png ? DecodePng(entry) : DecodeJpeg(entry);
        }
        catch (InvalidDataException)
        {
            // Rendlio.Ir.PngDecoder's refusal for every structural rule of the format, the cap it
            // takes as defence in depth, and a zlib stream whose Adler-32 does not hold. Its
            // message names the chunk; W7005 names the image, and the two are different audiences.
            return new Attempt(null, PngImageFallback.Undecodable);
        }
    }

    /// <summary>The <c>png</c> branch: the first-party decode, interleaved to RGBA.</summary>
    /// <param name="entry">The table entry.</param>
    /// <returns>The raster.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a decodable PNG.</exception>
    private Attempt DecodePng(IrImage entry)
    {
        DecodedImage decoded = PngDecoder.Decode(entry.Bytes, _images.MaxImagePixels);

        // Three planes into one: the decoder hands back RGB and a separate alpha plane because
        // that is the shape FS-07 §6 row 4's SMask wants, and this row wants them interleaved.
        // A null alpha plane is an image every pixel of which is opaque — never an absent channel
        // — so it becomes 255 rather than 0, which is the difference between a picture and a hole.
        //
        // The count comes off the colour plane rather than from width x height, because the
        // decoder's own contract is that it is exactly three bytes a pixel — so the loop bound and
        // the indices it uses are one number and cannot disagree at a large size.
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

    /// <summary>The <c>jpeg</c> branch: <see cref="SKCodec"/>, into the same layout.</summary>
    /// <param name="entry">The table entry.</param>
    /// <returns>The raster, or the cause it was refused for.</returns>
    /// <remarks>
    /// The codec's own <see cref="SKCodec.Info"/> dimensions are what the buffer is sized from, not
    /// the header walk above: the header is the guard's reading and the codec is the decode's, and
    /// a disagreement between them must not produce a buffer neither of them describes.
    /// </remarks>
    private static Attempt DecodeJpeg(IrImage entry)
    {
        using var data = SKData.CreateCopy(entry.Bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return new Attempt(null, PngImageFallback.Undecodable);
        }

        int width = codec.Info.Width;
        int height = codec.Info.Height;
        if (width <= 0 || height <= 0)
        {
            return new Attempt(null, PngImageFallback.Undecodable);
        }

        SKImageInfo info = new(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using SKBitmap bitmap = new(info);

        SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            return new Attempt(null, PngImageFallback.Undecodable);
        }

        // IncompleteInput is admitted on purpose: Skia has filled every scanline it could read and
        // left the rest as the bitmap was allocated, which is a truncated picture rather than no
        // picture — and FS-00 §10 prefers the part that decoded to a page with a hole in it. The
        // report says nothing extra about it: what this front decided is "drawn", and that the
        // part was short is FS-01's finding about the part.
        return Pack(bitmap, width, height) is { } pixels
            ? new Attempt(new Raster(width, height, pixels), default)
            : new Attempt(null, PngImageFallback.Undecodable);
    }

    /// <summary>One decoded bitmap's rows, packed to the layout <see cref="Raster"/> promises.</summary>
    /// <param name="bitmap">The bitmap the codec filled.</param>
    /// <param name="width">Its pixel width, as the codec reports it.</param>
    /// <param name="height">Its pixel height, as the codec reports it.</param>
    /// <returns>
    /// Exactly <paramref name="width"/> × <paramref name="height"/> × 4 bytes, or
    /// <see langword="null"/> when the bitmap is not that picture.
    /// </returns>
    /// <remarks>
    /// Row by row rather than one span copy, because the two lengths are not the same number:
    /// <see cref="SKBitmap.RowBytes"/> is the allocation's stride and <see cref="Raster"/>'s
    /// contract is the packed size. Skia gives the RGBA info above its minimum stride on the
    /// toolchain this is built against, so the rows are contiguous today and the loop copies them
    /// whole; a padded stride would otherwise reach <c>Resample</c> as a raster longer than its own
    /// sides describe, which that method raises for — outside the
    /// <see cref="InvalidDataException"/> the branch above answers. The length is checked rather
    /// than assumed for the same reason: a bitmap Skia could not back has an empty span, and
    /// FS-00 §10's answer to either is the fallback and not a throw.
    /// </remarks>
    private static byte[]? Pack(SKBitmap bitmap, int width, int height)
    {
        long rowBytes = (long)width * MitchellResampler.BytesPerPixel;
        int stride = bitmap.RowBytes;
        ReadOnlySpan<byte> decoded = bitmap.GetPixelSpan();
        if (rowBytes > stride || decoded.Length < (stride * (long)(height - 1)) + rowBytes)
        {
            return null;
        }

        int row = (int)rowBytes;
        byte[] packed = new byte[row * height];
        for (int y = 0; y < height; y++)
        {
            decoded.Slice(y * stride, row).CopyTo(packed.AsSpan(y * row));
        }

        return packed;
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
    /// list put it, which is the property FS-07 §11's row states and OPEN-23 carries the question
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
