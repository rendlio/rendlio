using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>
/// What FS-03 §14.1 leaves of a cropped picture: the source pixels to draw, and the rectangle to
/// draw them over.
/// </summary>
/// <param name="Window">Whole pixels of the source, in its own columns and rows.</param>
/// <param name="Rect">Where they go, inside the picture's own box and in its coordinates.</param>
/// <remarks>
/// <para>
/// <b>The window is Excel's, snapped to whole pixels</b> (measured, FS-03 §14.1): on each axis the
/// first pixel kept is the visible part's near edge rounded, the number kept is its width rounded, and
/// those pixels are stretched over the visible part of the box. So nothing outside the window has to be
/// in the document, and a crop between two pixels lands where Excel's export puts it.
/// </para>
/// <para>
/// <b>An outset leaves paper.</b> A negative side makes the box larger than the raster; the raster is
/// drawn whole over the part of the box it covers, which is the section's inverse read from the other
/// side, and an inset on the opposite side still cuts.
/// </para>
/// </remarks>
internal readonly record struct PictureWindow(PixelWindow Window, IrRect Rect)
{
    /// <summary><c>a:srcRect</c>'s units in a whole: thousandths of a percent, so 100000.</summary>
    private const long Whole = 100_000;

    /// <summary>The window a crop leaves, or the whole picture over the whole box for none.</summary>
    /// <param name="box">The picture's box — the cropped, visible rectangle.</param>
    /// <param name="crop">
    /// The crop, or <see langword="null"/>. It leaves at least a pixel on both axes
    /// (<see cref="LeavesAPixel"/>).
    /// </param>
    /// <param name="image">The payload, for its pixel extent.</param>
    /// <returns>The window.</returns>
    internal static PictureWindow Of(IrRect box, PictureCrop? crop, MediaImage image)
    {
        if (crop is not { } cut)
        {
            return new PictureWindow(new PixelWindow(0, 0, image.Width, image.Height), box);
        }

        (int x, int width, double left, double right) = Axis(cut.Left, cut.Right, image.Width);
        (int y, int height, double top, double bottom) = Axis(cut.Top, cut.Bottom, image.Height);

        return new PictureWindow(
            new PixelWindow(x, y, width, height),
            new IrRect(
                box.X + (left * box.W),
                box.Y + (top * box.H),
                (right - left) * box.W,
                (bottom - top) * box.H));
    }

    /// <summary>
    /// Whether a crop leaves at least one pixel of its source visible on both axes — the condition
    /// under which Excel's export draws the picture at all.
    /// </summary>
    /// <param name="crop">The crop.</param>
    /// <param name="image">The payload, whose header bounds are the source's pixel extent.</param>
    /// <returns>
    /// <see langword="true"/> when <c>(1 − l − r) × width ≥ 1</c> and <c>(1 − t − b) × height ≥ 1</c>
    /// — exactly, in integers: <c>(100000 − l − r) × width ≥ 100000</c> — and, on an axis that mixes an
    /// inset with an outset, the raster's own part of the box is at least a pixel too.
    /// </returns>
    /// <remarks>
    /// <b>Measured, with the boundary bracketed</b> (FS-03 §14.1): opposite sides summing to 100 % and
    /// to 120 % paint nothing; on a 256-pixel source a window of 0.9907 pixels paints nothing and one
    /// of 1.001 paints one column.
    /// </remarks>
    internal static bool LeavesAPixel(PictureCrop crop, MediaImage image) =>
        Visible(crop.Left, crop.Right, image.Width) >= Whole
        && Visible(crop.Top, crop.Bottom, image.Height) >= Whole;

    /// <summary>The raster's own visible extent on one axis, in 1/100000 of a pixel.</summary>
    private static long Visible(long near, long far, long pixels) =>
        (Whole - Math.Max(near, 0) - Math.Max(far, 0)) * pixels;

    /// <summary>One axis: the pixels kept, and where they start and end as fractions of the box.</summary>
    private static (int First, int Count, double Start, double End) Axis(long near, long far, int pixels)
    {
        // The fractions are formed in integers, so a side that is exactly representable — every
        // quarter, half and eighth — reaches the division exactly.
        long first = RoundedToPixels(Math.Max(near, 0) * pixels);
        long count = Math.Clamp(RoundedToPixels(Visible(near, far, pixels)), 1, pixels);
        first = Math.Min(first, pixels - count);

        double box = Whole - near - far;
        double start = Math.Max(-near, 0) / box;
        double end = (box - Math.Max(-far, 0)) / box;
        return ((int)first, (int)count, start, end);
    }

    private static long RoundedToPixels(long hundredThousandths) => (hundredThousandths + (Whole / 2)) / Whole;
}

/// <summary>What is done to a part's pixels before a page draws them.</summary>
/// <param name="Window">The pixels to keep.</param>
/// <param name="Orientation">How they lie.</param>
/// <param name="Recolour">What their blip's effects make of them, or <see langword="null"/> for nothing.</param>
internal readonly record struct PictureEdit(PixelWindow Window, ImageOrientation Orientation, PictureRecolour? Recolour = null)
{
    /// <summary>Whether the edit leaves a payload as it is stored.</summary>
    /// <param name="image">The payload.</param>
    /// <returns><see langword="true"/> for the whole raster, upright and in its own colours.</returns>
    internal bool KeepsWhole(MediaImage image) =>
        Recolour is null
        && Orientation == ImageOrientation.Upright
        && Window == new PixelWindow(0, 0, image.Width, image.Height);

    /// <summary>The edit as a suffix of a part name: what makes two payloads of one part two entries.</summary>
    /// <returns>The suffix.</returns>
    internal string Key() => string.Create(
        CultureInfo.InvariantCulture,
        $"|{Window.X},{Window.Y},{Window.Width},{Window.Height}|{(Orientation.Mirrored ? "m" : "")}{Orientation.QuarterTurns}{(Recolour is { } recolour ? RecolouredSamples.Key(recolour) : "")}");
}

/// <summary>
/// The payloads FS-03 §14.1 draws in place of a part's own bytes: only the pixels a page shows of a
/// picture, mirrored and turned as it lies there and in the colours its effects give it, as a PNG.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why pixels move here at all.</b> FS-08 §3.1's <c>image</c> op states a rectangle and a payload
/// and nothing else. A clip could hide what an author cropped away, but the payload would still carry
/// it into the PDF, where any viewer can take it out again; Excel's export keeps only the window
/// (RE-1887). A mirror and a quarter turn have no operator either, and both move whole pixels without
/// changing one, so the edited payload is the same picture.
/// </para>
/// <para>
/// <b>Each edit is made once</b> — per part, window, orientation and colours, for the whole document — and a
/// refusal is remembered like a success, so a broken picture forty frames embed is decoded once.
/// Every decode is registered with the run's governor before it allocates (FS-12 §11 item 3) and is
/// followed by a checkpoint.
/// </para>
/// </remarks>
internal sealed class PictureEdits
{
    /// <summary>
    /// What a kept pixel costs beyond the source's decode: the cut raster, the recoloured one and
    /// <see cref="PngEncoder"/>'s three buffers, at most four bytes each.
    /// </summary>
    private const long KeptPixelBytes = 20;

    private readonly Dictionary<string, MediaImage?> _made = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _refused = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The payload that holds only what a page shows of a part.</summary>
    /// <param name="source">A <c>jpeg</c> or <c>png</c> payload.</param>
    /// <param name="edit">The pixels to keep, and how they lie.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="firstRefusal">
    /// Whether this is the first time <paramref name="source"/> was found not to decode: the one time
    /// its W4103 is owed.
    /// </param>
    /// <returns>
    /// <paramref name="source"/> itself when the edit changes nothing; the edited payload, whose
    /// <see cref="MediaImage.PartName"/> names the part and the edit; or <see langword="null"/> when
    /// the source does not decode or the result does not fit in one PNG, and nothing can be drawn.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An edit is needed and the run was composed without a governor: the decode would escape the
    /// memory limit, so this is a wiring fault and not a picture to skip.
    /// </exception>
    /// <exception cref="ResourceLimitException">The decode would pass the memory limit, or the run's time is up.</exception>
    /// <remarks>
    /// A cropped JPEG becomes a PNG and is larger for it: a JPEG cannot be cut at an arbitrary pixel
    /// without being encoded again, and that would change its samples.
    /// </remarks>
    internal MediaImage? Make(MediaImage source, PictureEdit edit, ResourceGovernor? governor, out bool firstRefusal)
    {
        ArgumentNullException.ThrowIfNull(source);

        firstRefusal = false;
        if (edit.KeepsWhole(source))
        {
            return source;
        }

        string name = source.PartName + edit.Key();
        if (!_made.TryGetValue(name, out MediaImage? made))
        {
            if (governor is null)
            {
                throw new InvalidOperationException(
                    $"Picture '{source.PartName}' has to be decoded to be cropped, turned or recoloured, and this layout run "
                    + "was composed without the run's ResourceGovernor (FS-12 §11 item 3).");
            }

            made = _refused.Contains(source.PartName) ? null : Edit(source, edit, name, governor);
            _made.Add(name, made);
            firstRefusal = made is null && _refused.Add(source.PartName);
        }

        return made;
    }

    private static MediaImage? Edit(
        MediaImage source,
        PictureEdit edit,
        string name,
        ResourceGovernor governor)
    {
        ReadOnlySpan<byte> bytes = source.Bytes.Span;
        if (!ImageHeader.TryRead(bytes, out ImageHeader header))
        {
            return null;
        }

        long kept = (long)edit.Window.Width * edit.Window.Height * KeptPixelBytes;
        long registered = header.PeakDecodeBytes > long.MaxValue - kept ? long.MaxValue : header.PeakDecodeBytes + kept;
        governor.AddTrackedNativeBytes(registered);

        try
        {
            if (Decode(bytes, header.Codec, governor.Limits.MaxImagePixels) is not { } decoded
                || decoded.Width != source.Width
                || decoded.Height != source.Height)
            {
                return null;
            }

            DecodedImage cut = ImageEdits.Apply(decoded, edit.Window, edit.Orientation);
            if (edit.Recolour is { } recolour)
            {
                cut = RecolouredSamples.Of(cut, recolour);
            }

            if (Encode(cut) is not { } png)
            {
                return null;
            }

            // Inside the registration, so that the check sees the peak it was made for. What outlives
            // it is the PNG alone, which every later checkpoint counts as the process's memory.
            governor.Checkpoint(PipelineStage.Layout);
            return new MediaImage(name, "png", png, cut.Width, cut.Height, cut.Alpha is not null);
        }
        finally
        {
            governor.AddTrackedNativeBytes(-registered);
        }
    }

    private static DecodedImage? Decode(ReadOnlySpan<byte> bytes, ImageCodec codec, long maxPixels)
    {
        try
        {
            return codec == ImageCodec.Jpeg
                ? JpegDecoder.Decode(bytes, maxPixels)
                : PngDecoder.Decode(bytes, maxPixels);
        }
        catch (InvalidDataException)
        {
            // The decoders' one refusal type. Broken bytes are content and not a fault (FS-00 §10):
            // the picture arm reports the picture, and neither back-end is handed it.
            return null;
        }
    }

    private static byte[]? Encode(DecodedImage cut)
    {
        try
        {
            return PngEncoder.Encode(cut);
        }
        catch (ArgumentException)
        {
            // The raster has the encoder's shape by construction, so the one way here is a PNG that
            // does not fit in one array: only past an operator's raised pixel limit.
            return null;
        }
    }
}
