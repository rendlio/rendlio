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
/// <param name="IsGrey">Whether all of it is then made grey, as on a sheet in black and white (FS-03 §5.5).</param>
internal readonly record struct PictureEdit(
    PixelWindow Window,
    ImageOrientation Orientation,
    PictureRecolour? Recolour = null,
    bool IsGrey = false)
{
    /// <summary>Whether the edit leaves a payload as it is stored.</summary>
    /// <param name="image">The payload.</param>
    /// <returns><see langword="true"/> for the whole raster, upright and in its own colours.</returns>
    internal bool KeepsWhole(MediaImage image) =>
        Recolour is null
        && !IsGrey
        && Orientation == ImageOrientation.Upright
        && Window == new PixelWindow(0, 0, image.Width, image.Height);

    /// <summary>The edit as a suffix of a part name: what makes two payloads of one part two entries.</summary>
    /// <returns>The suffix.</returns>
    internal string Key() => string.Create(
        CultureInfo.InvariantCulture,
        $"|{Window.X},{Window.Y},{Window.Width},{Window.Height}|{(Orientation.Mirrored ? "m" : "")}{Orientation.QuarterTurns}{(Recolour is { } recolour ? RecolouredSamples.Key(recolour) : "")}{(IsGrey ? "|grey" : "")}");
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
/// <b>A photograph is cut, turned and made grey as a photograph</b> (<see cref="JpegEdits"/>): its samples
/// written without loss are ten times its file, and twenty of them a gigabyte. What has no such form — a PNG,
/// a picture its effects recolour, a photograph no baseline file can carry — is written without loss.
/// <see cref="EditBudget"/> bounds how much of all this one document may hold.
/// </para>
/// <para>
/// <b>Each edit is made once</b> — per part, window, orientation and colours, for the whole document — and a
/// refusal is remembered like a success, so a broken picture forty frames embed is decoded once.
/// Every decode is registered with the run's governor before it allocates (FS-12 §11 item 3) and is
/// followed by a checkpoint.
/// </para>
/// <para>
/// <b>What a frame is painted with is read as samples</b> (<see cref="Samples"/>), and the ones that were asked for last
/// are held: one logo or one texture stands in hundreds of frames.
/// </para>
/// </remarks>
internal sealed class PictureEdits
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

    /// <summary>
    /// The most pixels of parts that are held for the next frame, and the most of what frames were painted with: a
    /// photograph of a phone, or fifty of them in the size of a print.
    /// </summary>
    private const long MostHeldPixels = 16_000_000;

    /// <summary>
    /// What it costs to cut a part that is held, or to put its pixels together, beside reading it: the eighth part.
    /// </summary>
    private const long HeldShare = 8;

    /// <summary>
    /// The most corners and dashes that the compound lines of a workbook and the dashed ones around letters that are painted have
    /// together: each is some fifty points of a path on every page that shows it.
    /// </summary>
    internal const long MostPieces = 100_000;

    /// <summary>
    /// The most looks the letters of a workbook have together, as <see cref="ShapeTextLayout.LooksOf"/> counts them. A title of
    /// thirty letters with a gradient, an outline and a shadow has 360, and can stand on 277 sheets.
    /// </summary>
    internal const long MostLooks = 100_000;

    /// <summary>How often the pixels of an effect count besides, that are held until another is painted of them.</summary>
    private const long KeptShare = 4;

    private readonly Dictionary<string, EditedPicture?> _made = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _refused = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The parts whose samples were read once, which <see cref="EditBudget"/> does not count.</summary>
    private readonly HashSet<string> _read = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The parts whose samples were cut or put together once, which it does not count either.</summary>
    private readonly HashSet<string> _reduced = new(StringComparer.OrdinalIgnoreCase);

    private readonly RasterMemory _parts = new(MostHeldPixels);

    private readonly RasterMemory _samples = new(MostHeldPixels);

    /// <summary>The photographs that have had their first edit, which <see cref="EditBudget"/> does not count.</summary>
    private readonly HashSet<string> _photographs = new(StringComparer.OrdinalIgnoreCase);

    private EditBudget? _budget;

    private long _pieces;

    private long _looks;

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

        if (edit is { IsGrey: true, Recolour: null } && IsGreyPhotograph(source))
        {
            return Make(source, edit with { IsGrey = false }, governor, out firstRefusal);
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

            made = _refused.Contains(source.PartName) ? null : Edit(source, edit, name, governor, Budget(governor));
            _made.Add(name, made);
            firstRefusal = made is null && _refused.Add(source.PartName);
        }

        return made;
    }

    /// <summary>Whether a payload is a JPEG of one component: a sheet in black and white shows what every sheet does.</summary>
    private static bool IsGreyPhotograph(MediaImage source) =>
        ImageHeader.TryRead(source.Bytes.Span, out ImageHeader header) && header is { Codec: ImageCodec.Jpeg, Components: 1 };

    /// <summary>A part's samples, for a frame that paints with them.</summary>
    /// <param name="source">A <c>jpeg</c> or <c>png</c> payload.</param>
    /// <param name="window">The pixels to keep.</param>
    /// <param name="recolour">What the blip's effects make of them, or <see langword="null"/>.</param>
    /// <param name="isGrey">Whether all of it is then made grey (<see cref="PictureEdit.IsGrey"/>).</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="firstRefusal">As in <see cref="Make"/>.</param>
    /// <returns>The samples, or <see langword="null"/> when the source does not decode.</returns>
    /// <remarks>
    /// <b>A part is read here the first time it is asked for</b>, which says whether it decodes, and that reading is not
    /// counted: the file itself bounds how many parts there are. After that it is read only when something is painted
    /// with it (<see cref="PictureSamples.Reduced"/>) that is no longer held.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The run was composed without a governor.</exception>
    /// <exception cref="ResourceLimitException">As in <see cref="Make"/>.</exception>
    internal PictureSamples? Samples(
        MediaImage source,
        PixelWindow window,
        PictureRecolour? recolour,
        bool isGrey,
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

        if (!_read.Contains(source.PartName) && !Decodes(source, governor))
        {
            firstRefusal = _refused.Add(source.PartName);
            return null;
        }

        return new PictureSamples(this, source, new PictureEdit(window, ImageOrientation.Upright, recolour, isGrey), governor);
    }

    /// <summary>Whether a part can be read, found out by reading it for the first time.</summary>
    private bool Decodes(MediaImage source, ResourceGovernor governor)
    {
        try
        {
            return Whole(source, governor) is not null;
        }
        catch (InvalidDataException)
        {
            // As in Edit: broken bytes are content.
            return false;
        }
    }

    /// <summary>All samples of a part, read again only where they are no longer held.</summary>
    private DecodedImage? Whole(MediaImage source, ResourceGovernor governor)
    {
        if (_parts.Find(source.PartName) is { } held)
        {
            return held;
        }

        if (!TryHeader(source, out ImageHeader header))
        {
            return null;
        }

        long pixels = (long)source.Width * source.Height;
        if (!_read.Add(source.PartName))
        {
            Budget(governor).Charge(pixels);
        }

        _parts.MakeRoom(pixels);
        using Registration registration = new(governor, header.PeakDecodeBytes, 0L);
        DecodedImage decoded = Decode(source.Bytes.Span, header.Codec, MaxPixels(source, governor));
        governor.Checkpoint(PipelineStage.Layout);
        if (decoded.Width != source.Width || decoded.Height != source.Height)
        {
            return null;
        }

        _parts.Keep(source.PartName, decoded);

        return decoded;
    }

    /// <summary>What <see cref="PictureSamples.Reduced"/> gives.</summary>
    /// <param name="samples">Whose pixels.</param>
    /// <param name="source">The part.</param>
    /// <param name="edit">The pixels to keep, upright, and what is made of them.</param>
    /// <param name="across">The columns to leave.</param>
    /// <param name="down">The rows to leave.</param>
    /// <param name="governor">The run's governor.</param>
    /// <returns>The pixels.</returns>
    internal DecodedImage Reduced(
        PictureSamples samples,
        MediaImage source,
        PictureEdit edit,
        int across,
        int down,
        ResourceGovernor governor)
    {
        string name = string.Create(CultureInfo.InvariantCulture, $"{samples.Name}|{across}x{down}");
        if (_samples.Find(name) is { } held)
        {
            return held;
        }

        DecodedImage whole = Whole(source, governor)
            ?? throw new InvalidOperationException($"Picture '{source.PartName}' was read before and does not decode now.");
        long shown = (long)edit.Window.Width * edit.Window.Height;
        bool asRead = edit.KeepsWhole(source) && across == source.Width && down == source.Height;
        if (!asRead && !_reduced.Add(source.PartName))
        {
            Budget(governor).Charge(shown / HeldShare);
        }

        _samples.MakeRoom((long)across * down);
        using Registration registration = new(governor, shown * KeptPixelBytes, 0L);
        DecodedImage made = edit.KeepsWhole(source) ? whole : ImageEdits.Apply(whole, edit.Window, edit.Orientation);
        if (edit.Recolour is { } recolour)
        {
            made = RecolouredSamples.Of(made, recolour);
        }

        if (edit.IsGrey)
        {
            // Never the part's own samples: an edit that makes them grey does not keep them whole, so these are a copy.
            RecolouredSamples.MakeGrey(made);
        }

        if (across != made.Width || down != made.Height)
        {
            made = InkCanvas.Reduced(made, across, down);
        }

        governor.Checkpoint(PipelineStage.Layout);
        _samples.Keep(name, made);
        return made;
    }

    private static bool TryHeader(MediaImage source, out ImageHeader header) =>
        ImageHeader.TryRead(source.Bytes.Span, out header) && header.Width == source.Width && header.Height == source.Height;

    private EditBudget Budget(ResourceGovernor governor) => _budget ??= new EditBudget(governor.Limits.MaxEditedPixels);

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
        Budget(governor).Charge(pixels);
        Registration working = new(governor, pixels * PaintedPixelBytes, 0L);
        governor.Checkpoint(PipelineStage.Layout);
        return working;
    }

    /// <summary>Counts pixels that are gone over once more for a picture that is being painted, before they are.</summary>
    /// <param name="pixels">How many they are.</param>
    /// <param name="governor">The run's governor.</param>
    /// <exception cref="ResourceLimitException">As in <see cref="Make"/>.</exception>
    internal void Counting(long pixels, ResourceGovernor governor) => Budget(governor).Charge(pixels);

    /// <summary>
    /// Counts the pixels of effects that are held until the effect of another frame is painted of them. They were counted when
    /// they were painted, and then given back; those that stay are memory, and a file of a few kilobytes can ask for many.
    /// </summary>
    /// <param name="pixels">How many they are.</param>
    /// <param name="governor">The run's governor.</param>
    /// <exception cref="ResourceLimitException">As in <see cref="Make"/>.</exception>
    internal void Keeping(long pixels, ResourceGovernor governor)
    {
        if (pixels > 0)
        {
            Budget(governor).Charge(pixels * KeptShare);
        }
    }

    /// <summary>Counts what a compound line is cut into, or a dashed one around letters, before it is.</summary>
    /// <param name="pieces">How many corners and dashes it has.</param>
    /// <returns>Whether the workbook still has room for them. If not, they are not counted.</returns>
    internal bool Cut(double pieces)
    {
        if (!(pieces <= MostPieces - _pieces))
        {
            return false;
        }

        _pieces += (long)pieces;
        return true;
    }

    /// <summary>Whether the workbook still has room for the looks of the letters of a text: asked before their outlines are made.</summary>
    /// <param name="looks">How many they are.</param>
    internal bool HasRoomFor(long looks) => looks <= MostLooks - _looks;

    /// <summary>Counts the looks of the letters of a text, before they are painted.</summary>
    /// <param name="looks">How many they are on all pages together.</param>
    /// <returns>Whether the workbook still has room for them. If not, they are not counted.</returns>
    internal bool Dress(double looks)
    {
        if (!(looks <= MostLooks - _looks))
        {
            return false;
        }

        _looks += (long)Math.Ceiling(looks);
        return true;
    }

    private EditedPicture? Edit(
        MediaImage source,
        PictureEdit edit,
        string name,
        ResourceGovernor governor,
        EditBudget budget)
    {
        if (!TryHeader(source, out ImageHeader header))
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

    /// <summary>The photograph's own coefficients, moved and made grey; or null when a baseline JPEG cannot hold them.</summary>
    private static EditedPicture? Rearrange(
        MediaImage source,
        PictureEdit edit,
        string name,
        ImageHeader header,
        ResourceGovernor governor)
    {
        // Reading the coefficients costs less than the decode the header prices, and the new file is about
        // as large as the old one; it is held twice while it grows.
        using Registration registration = new(governor, header.PeakDecodeBytes, 4L * source.Bytes.Length);
        ReadOnlySpan<byte> bytes = source.Bytes.Span;
        long maxPixels = MaxPixels(source, governor);
        JpegEdit? moved = edit.IsGrey
            ? JpegEdits.Grey(bytes, source.Width, source.Height, edit.Window, edit.Orientation, maxPixels)
            : JpegEdits.Rearrange(bytes, source.Width, source.Height, edit.Window, edit.Orientation, maxPixels);
        governor.Checkpoint(PipelineStage.Layout);
        return moved is null
            ? null
            : new EditedPicture(
                new MediaImage(name, "jpeg", moved.Bytes, moved.Width, moved.Height, HasAlpha: false),
                moved.Left,
                moved.Top);
    }

    /// <summary>The kept samples, moved and recoloured, as a PNG.</summary>
    private static EditedPicture? Rewrite(
        MediaImage source,
        PictureEdit edit,
        string name,
        ImageHeader header,
        ResourceGovernor governor)
    {
        long kept = (long)edit.Window.Width * edit.Window.Height;
        using Registration registration = new(governor, header.PeakDecodeBytes, kept * KeptPixelBytes);
        DecodedImage decoded = Decode(source.Bytes.Span, header.Codec, MaxPixels(source, governor));
        if (decoded.Width != source.Width || decoded.Height != source.Height)
        {
            return null;
        }

        DecodedImage cut = ImageEdits.Apply(decoded, edit.Window, edit.Orientation);
        if (edit.Recolour is { } recolour)
        {
            cut = RecolouredSamples.Of(cut, recolour);
        }

        if (edit.IsGrey)
        {
            RecolouredSamples.MakeGrey(cut);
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

/// <summary>
/// The samples of one part as a frame shows them: the window its crop leaves, in the colours its blip's effects give
/// them. They are read when something is painted with them, and not before.
/// </summary>
/// <param name="edits">What reads them.</param>
/// <param name="source">The part, which decodes.</param>
/// <param name="edit">The pixels that are shown, upright, and what is made of their colours.</param>
/// <param name="governor">The run's governor.</param>
internal sealed class PictureSamples(
    PictureEdits edits,
    MediaImage source,
    PictureEdit edit,
    ResourceGovernor governor)
{
    /// <summary>How many columns are shown.</summary>
    internal int Width => edit.Window.Width;

    /// <summary>How many rows are shown.</summary>
    internal int Height => edit.Window.Height;

    /// <summary>The part, the window and the colours: samples of one name are the same.</summary>
    internal string Name { get; } = source.PartName + edit.Key();

    /// <summary>The samples themselves, or fewer, each the mean of the block it stands for.</summary>
    /// <param name="across">The columns to leave: <see cref="Width"/> for all of them, and never more.</param>
    /// <param name="down">The rows to leave.</param>
    /// <returns>The pixels, which others are painted with too: nothing may write over them.</returns>
    /// <exception cref="ResourceLimitException">As in <see cref="PictureEdits.Make"/>.</exception>
    internal DecodedImage Reduced(int across, int down) => edits.Reduced(this, source, edit, across, down, governor);
}
