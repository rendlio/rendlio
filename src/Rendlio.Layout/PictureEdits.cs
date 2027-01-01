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

/// <summary>A payload and where the picture begins in it.</summary>
/// <param name="Image">The payload, whose last column and row are the picture's.</param>
/// <param name="Left">How many of its columns stand before the picture (<see cref="JpegEdit"/>).</param>
/// <param name="Top">How many of its rows stand above it.</param>
internal sealed record EditedPicture(MediaImage Image, int Left = 0, int Top = 0)
{
    /// <summary>The rectangle the whole payload covers when the picture covers <paramref name="picture"/>.</summary>
    /// <param name="picture">The picture's own rectangle.</param>
    /// <returns><paramref name="picture"/> itself when nothing stands before the picture.</returns>
    internal IrRect Around(IrRect picture)
    {
        if (Left == 0 && Top == 0)
        {
            return picture;
        }

        double left = picture.W * Left / (Image.Width - Left);
        double top = picture.H * Top / (Image.Height - Top);
        return new IrRect(picture.X - left, picture.Y - top, picture.W + left, picture.H + top);
    }
}

/// <summary>
/// The payloads FS-03 §14.1 draws in place of a part's own bytes: only the pixels a page shows of a
/// picture, mirrored and turned as it lies there and in the colours its effects give it. A photograph
/// stays a JPEG, and everything else is a PNG.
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
/// <b>A photograph is cut and turned as a photograph</b> (<see cref="JpegEdits"/>): its samples written
/// without loss are ten times its file, and twenty of them a gigabyte. What has no such form — a PNG, a
/// recoloured picture, a photograph no baseline file can carry — is written without loss.
/// <see cref="EditBudget"/> bounds how much of all this one document may hold.
/// </para>
/// <para>
/// <b>Each edit is made once</b> — per part, window, orientation and colours, for the whole document — and a
/// refusal is remembered like a success, so a broken picture forty frames embed is decoded once. A
/// diagnose, which draws nothing, reads each picture as far as it can be refused and writes none.
/// Every decode is registered with the run's governor before it allocates (FS-12 §11 item 3) and is
/// followed by a checkpoint.
/// </para>
/// </remarks>
/// <param name="writes">
/// Whether the payloads are drawn. <see langword="false"/> is a diagnose: a picture is refused for the same
/// reasons and counted in the same way, and what is handed back for an edit is the part itself. Two things
/// it does not find out: that a photograph does not fit in a baseline file and would be counted as a PNG, and
/// how many pixels a turned or cut picture and an effect are painted with (<see cref="Working"/>).
/// </param>
internal sealed class PictureEdits(bool writes = true)
{
    /// <summary>
    /// What a kept pixel costs beyond the source's decode: the cut raster, the recoloured one and
    /// <see cref="PngEncoder"/>'s three buffers, at most four bytes each.
    /// </summary>
    private const long KeptPixelBytes = 20;

    /// <summary>
    /// What a pixel painted here costs: four bytes of colour, two masks, the distances of
    /// <see cref="InkCanvas"/> and <see cref="PngEncoder"/>'s three buffers.
    /// </summary>
    private const long PaintedPixelBytes = 32;

    /// <summary>What a diagnose is given in place of a picture's samples, once it knows that they can be read.</summary>
    private static readonly DecodedImage Unread = new(1, 1, new byte[3], null);

    private readonly Dictionary<string, EditedPicture?> _made = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _refused = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The photographs that have had their first edit, which <see cref="EditBudget"/> does not count.</summary>
    private readonly HashSet<string> _photographs = new(StringComparer.OrdinalIgnoreCase);

    private EditBudget? _budget;

    /// <summary>Whether anything is drawn: not in a diagnose.</summary>
    internal bool Draws => writes;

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
    /// the source does not decode or the result does not fit in one file, and nothing can be drawn.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An edit is needed and the run was composed without a governor: the decode would escape the
    /// memory limit, so this is a wiring fault and not a picture to skip.
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// The decode would pass the memory limit, the pixels <see cref="EditBudget"/> counts pass
    /// <c>RENDLIO_MAX_EDITED_PIXELS</c> (W8115), or the run's time is up.
    /// </exception>
    internal EditedPicture? Make(MediaImage source, PictureEdit edit, ResourceGovernor? governor, out bool firstRefusal)
    {
        ArgumentNullException.ThrowIfNull(source);

        firstRefusal = false;
        if (edit.KeepsWhole(source))
        {
            return new EditedPicture(source);
        }

        string name = source.PartName + edit.Key();
        if (!_made.TryGetValue(name, out EditedPicture? made))
        {
            if (governor is null)
            {
                throw new InvalidOperationException(
                    $"Picture '{source.PartName}' has to be decoded to be cropped, turned or recoloured, and this layout run "
                    + "was composed without the run's ResourceGovernor (FS-12 §11 item 3).");
            }

            _budget ??= new EditBudget(governor.Limits.MaxEditedPixels);
            made = _refused.Contains(source.PartName) ? null : Edit(source, edit, name, governor, _budget);
            _made.Add(name, made);
            firstRefusal = made is null && _refused.Add(source.PartName);
        }

        return made;
    }

    /// <summary>A part's samples, cut to what is shown and in the colours its blip's effects give them.</summary>
    /// <param name="source">A <c>jpeg</c> or <c>png</c> payload.</param>
    /// <param name="window">The pixels to keep.</param>
    /// <param name="recolour">What the blip's effects make of them, or <see langword="null"/>.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="firstRefusal">As in <see cref="Make"/>.</param>
    /// <returns>The samples, or <see langword="null"/> when the source does not decode.</returns>
    /// <exception cref="InvalidOperationException">The run was composed without a governor.</exception>
    /// <exception cref="ResourceLimitException">As in <see cref="Make"/>.</exception>
    internal DecodedImage? Samples(
        MediaImage source,
        PixelWindow window,
        PictureRecolour? recolour,
        ResourceGovernor? governor,
        out bool firstRefusal)
    {
        ArgumentNullException.ThrowIfNull(source);

        firstRefusal = false;
        if (_refused.Contains(source.PartName))
        {
            return null;
        }

        if (governor is null)
        {
            throw new InvalidOperationException(
                $"Picture '{source.PartName}' has to be decoded to be turned or cut, and this layout run was composed "
                + "without the run's ResourceGovernor (FS-12 §11 item 3).");
        }

        long kept = (long)window.Width * window.Height;
        (_budget ??= new EditBudget(governor.Limits.MaxEditedPixels)).Charge(kept);
        DecodedImage? samples = null;
        try
        {
            samples = Read(source, window, recolour, kept, governor);
        }
        catch (InvalidDataException)
        {
            // As in Edit: broken bytes are content.
        }

        firstRefusal = samples is null && _refused.Add(source.PartName);
        return samples;
    }

    private DecodedImage? Read(
        MediaImage source,
        PixelWindow window,
        PictureRecolour? recolour,
        long kept,
        ResourceGovernor governor)
    {
        ReadOnlySpan<byte> bytes = source.Bytes.Span;
        if (!ImageHeader.TryRead(bytes, out ImageHeader header) || header.Width != source.Width || header.Height != source.Height)
        {
            return null;
        }

        if (!writes && header.Codec == ImageCodec.Jpeg)
        {
            using Registration verified = new(governor, header.PeakVerifyBytes, 0L);
            (int width, int height) = JpegDecoder.Verify(bytes, MaxPixels(source, governor));
            governor.Checkpoint(PipelineStage.Layout);
            return width == source.Width && height == source.Height ? Unread : null;
        }

        using Registration registration = new(governor, header.PeakDecodeBytes, writes ? kept * KeptPixelBytes : 0L);
        DecodedImage decoded = Decode(bytes, header.Codec, MaxPixels(source, governor));
        governor.Checkpoint(PipelineStage.Layout);
        if (decoded.Width != source.Width || decoded.Height != source.Height)
        {
            return null;
        }

        if (!writes)
        {
            return Unread;
        }

        DecodedImage cut = ImageEdits.Apply(decoded, window, ImageOrientation.Upright);
        return recolour is null ? cut : RecolouredSamples.Of(cut, recolour);
    }

    /// <summary>
    /// Counts the pixels of a picture this module paints itself, before it does: with the budget of the
    /// workbook, and with the run's memory for as long as the answer is held.
    /// </summary>
    /// <param name="pixels">How many it will have.</param>
    /// <param name="governor">The run's governor.</param>
    /// <returns>What to dispose of when the picture is made.</returns>
    /// <exception cref="ResourceLimitException">As in <see cref="Make"/>.</exception>
    internal IDisposable Working(long pixels, ResourceGovernor governor)
    {
        (_budget ??= new EditBudget(governor.Limits.MaxEditedPixels)).Charge(pixels);
        Registration working = new(governor, pixels * PaintedPixelBytes, 0L);
        governor.Checkpoint(PipelineStage.Layout);
        return working;
    }

    private EditedPicture? Edit(
        MediaImage source,
        PictureEdit edit,
        string name,
        ResourceGovernor governor,
        EditBudget budget)
    {
        ReadOnlySpan<byte> bytes = source.Bytes.Span;
        if (!ImageHeader.TryRead(bytes, out ImageHeader header) || header.Width != source.Width || header.Height != source.Height)
        {
            return null;
        }

        long kept = (long)edit.Window.Width * edit.Window.Height;
        bool photograph = edit.Recolour is null && header.Codec == ImageCodec.Jpeg;
        bool first = photograph && _photographs.Add(source.PartName);
        if (!first)
        {
            budget.Charge(kept);
        }

        try
        {
            if (photograph && Rearrange(source, edit, name, header, governor) is { } moved)
            {
                return moved;
            }

            if (first)
            {
                budget.Charge(kept);
            }

            return Rewrite(source, edit, name, header, governor);
        }
        catch (InvalidDataException)
        {
            // The decoders' one refusal type. Broken bytes are content and not a fault (FS-00 §10):
            // the picture arm reports the picture, and neither back-end is handed it.
            return null;
        }
    }

    /// <summary>The photograph's own coefficients, moved; or null when a baseline JPEG cannot hold them.</summary>
    private EditedPicture? Rearrange(
        MediaImage source,
        PictureEdit edit,
        string name,
        ImageHeader header,
        ResourceGovernor governor)
    {
        if (!writes)
        {
            using Registration verified = new(governor, header.PeakVerifyBytes, 0L);
            (int width, int height) = JpegDecoder.Verify(source.Bytes.Span, MaxPixels(source, governor));
            governor.Checkpoint(PipelineStage.Layout);
            return width == source.Width && height == source.Height ? new EditedPicture(source) : null;
        }

        // Reading the coefficients costs less than the decode the header prices, and the new file is about
        // as large as the old one; it is held twice while it grows.
        using Registration registration = new(governor, header.PeakDecodeBytes, 4L * source.Bytes.Length);
        JpegEdit? moved = JpegEdits.Rearrange(
            source.Bytes.Span,
            source.Width,
            source.Height,
            edit.Window,
            edit.Orientation,
            MaxPixels(source, governor));
        governor.Checkpoint(PipelineStage.Layout);
        return moved is null
            ? null
            : new EditedPicture(
                new MediaImage(name, "jpeg", moved.Bytes, moved.Width, moved.Height, HasAlpha: false),
                moved.Left,
                moved.Top);
    }

    /// <summary>The kept samples, moved and recoloured, as a PNG.</summary>
    private EditedPicture? Rewrite(
        MediaImage source,
        PictureEdit edit,
        string name,
        ImageHeader header,
        ResourceGovernor governor)
    {
        long kept = writes ? (long)edit.Window.Width * edit.Window.Height : 0L;
        using Registration registration = new(governor, header.PeakDecodeBytes, kept * KeptPixelBytes);
        DecodedImage decoded = Decode(source.Bytes.Span, header.Codec, MaxPixels(source, governor));
        if (decoded.Width != source.Width || decoded.Height != source.Height)
        {
            return null;
        }

        if (!writes)
        {
            governor.Checkpoint(PipelineStage.Layout);
            return new EditedPicture(source);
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
        return new EditedPicture(new MediaImage(name, "png", png, cut.Width, cut.Height, cut.Alpha is not null));
    }

    /// <summary>The decoder's cap: no more than the header stated, which is what was registered.</summary>
    private static long MaxPixels(MediaImage source, ResourceGovernor governor) =>
        Math.Min(governor.Limits.MaxImagePixels, (long)source.Width * source.Height);

    private static DecodedImage Decode(ReadOnlySpan<byte> bytes, ImageCodec codec, long maxPixels) =>
        codec == ImageCodec.Jpeg ? JpegDecoder.Decode(bytes, maxPixels) : PngDecoder.Decode(bytes, maxPixels);

    private static byte[]? Encode(DecodedImage cut)
    {
        try
        {
            return PngEncoder.EncodeCompressed(cut);
        }
        catch (ArgumentException)
        {
            // The raster has the encoder's shape by construction, so the one way here is a PNG that
            // does not fit in one array: only past an operator's raised pixel limit.
            return null;
        }
    }

    /// <summary>What an edit costs beside the process's own memory, for as long as it runs (FS-12 §11 item 3).</summary>
    private sealed class Registration : IDisposable
    {
        private readonly ResourceGovernor _governor;
        private readonly long _bytes;

        internal Registration(ResourceGovernor governor, long decode, long beside)
        {
            _governor = governor;
            _bytes = decode > long.MaxValue - beside ? long.MaxValue : decode + beside;
            governor.AddTrackedNativeBytes(_bytes);
        }

        public void Dispose() => _governor.AddTrackedNativeBytes(-_bytes);
    }
}
