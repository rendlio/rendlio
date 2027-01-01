using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Images.Tests;
using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/IMG/grouped-pictures</c> through <see cref="ConversionEngine.Convert"/>: what a page
/// shows of a picture inside a group, what the PDF holds of it, and the limit its edits run under.
/// </summary>
/// <remarks>
/// <b>Where a picture lies is read off the golden</b>, whose bytes are <c>ImgGoldenTests</c>' to hold.
/// Which way round it lies there is stated here, from the placement Excel wrote: the source is 64 × 32,
/// red and green over blue and yellow, with a black notch in the top-left corner.
/// </remarks>
public sealed class GroupedPicturesConversionTests
{
    private const string Fixture = "IMG/grouped-pictures";

    private const int Dpi = 150;

    /// <summary>
    /// The pixels the fixture's edits keep: four whole rasters mirrored or turned, and a 16 × 16 crop.
    /// The unedited and the hidden picture cost nothing, nor does reading the tilted one.
    /// </summary>
    private const long EditedPixels = (4 * 64 * 32) + (16 * 16);

    /// <summary>
    /// The pixels the tilted picture is drawn with, which a diagnose does not draw: 136.8 × 115.1 pt at 225
    /// on an inch, and a row and a column for the edge.
    /// </summary>
    private const long PaintedPixels = 429 * 361;

    /// <summary>
    /// The colours at the four sample points of each <c>image</c> op, in document order: top left, top
    /// right, bottom left, bottom right; <c>P</c> is paper, past the page's own clip or beside a picture that
    /// is turned by 30° inside its rectangle.
    /// </summary>
    private static readonly (string Group, string Colours)[][] Pages =
    [
        [
            ("Stretched", "RGBY"),
            ("Upside down", "YBGR"),
            ("Mirrored", "GRYB"),
            ("Quarter turn", "BRYG"),
            ("Cropped member", "RRBB"),
            ("Nested", "BYRG"),
            ("Tilted", "RPPY"),
            ("Across the break", "RGPP"),
        ],
        [("Across the break", "PPBY")],
    ];

    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    /// <summary>Every picture shows its colours the way round Excel shows them, and a break cuts it in two.</summary>
    [Fact]
    public void Every_grouped_picture_lies_the_way_round_Excel_lays_it()
    {
        DocumentIr golden = Golden();
        using var run = new Run(OutputFormat.Png);
        List<byte[]> pages = run.All();
        pages.Count.ShouldBe(Pages.Length);

        for (int page = 0; page < pages.Count; page++)
        {
            using SKBitmap bitmap = Decode(pages[page]);
            List<IrRect> drawn = [.. golden.Pages[page].Ops.OfType<IrImageOp>().Select(static op => op.Rect)];

            drawn.Zip(Pages[page], (rect, expected) => (expected.Group, Colours(bitmap, rect)))
                .ShouldBe(Pages[page], $"page {page + 1}");
            drawn.Count.ShouldBe(Pages[page].Length);
        }
    }

    /// <summary>The SVG picture in a group is drawn from its paths: a magenta third and a green field.</summary>
    [Fact]
    public void A_grouped_SVG_picture_fills_its_box()
    {
        IrPage page = Golden().Pages[0];
        IrRect box = page.Ops.OfType<IrClipRectOp>().Select(static op => op.Rect)
            .Single(static rect => rect.W < 200.0);
        using var run = new Run(OutputFormat.Png);
        using SKBitmap bitmap = Decode(run.All()[0]);

        At(bitmap, box, 0.15, 0.5).ShouldBe(new SKColor(0xC8, 0x1E, 0xC8));
        At(bitmap, box, 0.60, 0.1).ShouldBe(new SKColor(0x1E, 0xA0, 0x1E));
        At(bitmap, box, 0.95, 0.9).ShouldBe(new SKColor(0x1E, 0xA0, 0x1E));
    }

    /// <summary>
    /// The PDF holds the part once for the pictures that show it as it is, one payload for each edit, of the
    /// cropped member the window alone, and of the tilted one its pixels and what they cover.
    /// </summary>
    /// <param name="format">Plain PDF, or PDF/A.</param>
    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    public void The_PDF_holds_one_payload_for_each_way_a_picture_lies(OutputFormat format)
    {
        using var run = new Run(format);

        Payloads(run.Single()).ShouldBe(["16x16", "32x64", "429x361", "429x361", "64x32", "64x32", "64x32", "64x32"]);
    }

    /// <summary>
    /// A picture that is hidden, or stands in a hidden group at whatever depth, puts nothing on a page and
    /// leaves nothing in the file: what its author hid cannot be taken out of the PDF.
    /// </summary>
    /// <param name="picture">Whether the picture itself says so.</param>
    /// <param name="group">Which of the two nested groups says so, or -1.</param>
    [Theory]
    [InlineData(true, -1)]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    public void A_picture_hidden_with_its_group_leaves_nothing_in_the_file(bool picture, int group)
    {
        PictureFrame logo = new PictureFrame("Logo", MediaPart.EmbedId(0)) with { InGroup = true, NestedGroups = 1 };
        Convert(logo).ShouldBe(["2x1", "8x4"]);
        Convert(logo with { Hidden = picture, HiddenGroup = group < 0 ? null : group }).ShouldBe(["2x1"]);

        // Beside a picture of its own that prints, so there is a page either way.
        static List<string> Convert(PictureFrame frame)
        {
            using var scratch = new OutputDirectory();
            string path = scratch.PathTo("input.xlsx");
            File.WriteAllBytes(path, MediaPackages.Build(
                "Grouped",
                [
                    new MediaPart("xl/media/image1.png", "png", "image/png", Png(8, 4)),
                    new MediaPart("xl/media/image2.png", "png", "image/png", Png(2, 1)),
                ],
                [frame, new PictureFrame("Beside", MediaPart.EmbedId(1))],
                bundledFont: true));

            using var run = new Run(OutputFormat.Pdf, path);
            run.Outcome.Failure.ShouldBeNull();
            run.Outcome.ExitCode.ShouldBe(0);
            return Payloads(run.Single());
        }
    }

    /// <summary>
    /// A bitmap in a group is cut and turned as the PNG of the same samples is: the same page, byte for
    /// byte, and the right half of the source with its top to the right.
    /// </summary>
    [Fact]
    public void A_transcoded_bitmap_is_cut_and_turned_like_a_PNG()
    {
        using var scratch = new OutputDirectory();
        PictureFrame frame = new PictureFrame("Logo", MediaPart.EmbedId(0)) with
        {
            InGroup = true,
            Crop = "l=\"50000\"",
            Rotation = 5_400_000,
        };
        string bitmap = Package(scratch, "bitmap.xlsx", frame, new MediaPart("xl/media/image1.bmp", "bmp", "image/bmp", Bitmap()));
        string png = Package(scratch, "png.xlsx", frame);

        using var transcoded = new Run(OutputFormat.Png, bitmap);
        using var control = new Run(OutputFormat.Png, png);

        transcoded.Outcome.ExitCode.ShouldBe(0);
        Digests(transcoded).ShouldBe(Digests(control));

        using ConversionRunResult laid = ConversionRun.Run(emitIr: true, path: bitmap);
        IrRect rect = IrJson.ReadUtf8(File.ReadAllBytes(laid.Output.PathTo(ConversionRun.IrName)))
            .Pages.ShouldHaveSingleItem().Ops.OfType<IrImageOp>().ShouldHaveSingleItem().Rect;
        using SKBitmap page = Decode(transcoded.Single());
        Colours(page, rect).ShouldBe("YGYG");
    }

    /// <summary>
    /// The limit on edited pixels counts the pictures inside groups, and stands at the same pixel for a PDF
    /// and for PNG pages, and at that less the pixels a tilted picture is drawn with for a diagnose, which
    /// draws none: the number passes and one less ends the run at exit 4 with nothing written.
    /// </summary>
    /// <param name="format">What is written, or <see langword="null"/> for a diagnose.</param>
    /// <param name="limit">The pixels counted.</param>
    [Theory]
    [InlineData(OutputFormat.Pdf, EditedPixels + PaintedPixels)]
    [InlineData(OutputFormat.Png, EditedPixels + PaintedPixels)]
    [InlineData(null, EditedPixels)]
    public void The_limit_on_edited_pixels_stands_at_one_pixel_for_every_verb(OutputFormat? format, long limit)
    {
        using var passes = new Run(format, limits: ResourceLimits.Defaults with { MaxEditedPixels = limit });
        passes.Outcome.Failure.ShouldBeNull();

        // The font no font folder here has is a conversion's exit 1; a diagnose asks for none.
        passes.Outcome.ExitCode.ShouldBe(format is null ? 0 : 1);

        using var refused = new Run(format, limits: ResourceLimits.Defaults with { MaxEditedPixels = limit - 1 });
        refused.Outcome.ExitCode.ShouldBe(4);
        refused.Outcome.Report.Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        refused.Outcome.Report.Warnings.Single(static warning => warning.Code == SecurityWarnings.EditedPixelsExceeded)
            .Message.ShouldContain(limit.ToString(CultureInfo.InvariantCulture));
        refused.All().ShouldBeEmpty();
    }

    /// <summary>
    /// Two conversions write the same bytes, and so does one under a culture that writes numbers and dates
    /// another way; the report says the same in both.
    /// </summary>
    /// <param name="format">The output format.</param>
    /// <param name="culture">The second run's culture.</param>
    [Theory]
    [InlineData(OutputFormat.Pdf, "")]
    [InlineData(OutputFormat.Pdf, "de-DE")]
    [InlineData(OutputFormat.Pdf, "tr-TR")]
    [InlineData(OutputFormat.Png, "de-DE")]
    public void Every_run_writes_the_same_bytes_and_says_the_same(OutputFormat format, string culture)
    {
        using var first = new Run(format);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            using var second = new Run(format);

            Digests(second).ShouldBe(Digests(first), culture);
            second.Outcome.Report.Warnings.Select(static warning => warning.Message)
                .ShouldBe(first.Outcome.Report.Warnings.Select(static warning => warning.Message), culture);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static DocumentIr Golden() =>
        IrJson.ReadUtf8(File.ReadAllBytes(Path.Combine(RepoPaths.Fixture(Fixture), "expected.ir.json")));

    /// <summary>One workbook with one frame over an 8 × 4 raster: a PNG, or the part given.</summary>
    private static string Package(OutputDirectory directory, string name, PictureFrame frame, MediaPart? part = null)
    {
        string path = directory.PathTo(name);
        File.WriteAllBytes(path, MediaPackages.Build(
            "Grouped",
            [part ?? new MediaPart("xl/media/image1.png", "png", "image/png", Png(8, 4))],
            [frame],
            bundledFont: true));
        return path;
    }

    /// <summary>The colour of one pixel of the 8 × 4 raster: red and green over blue and yellow.</summary>
    private static SKColor Quadrant(int x, int y) => (x < 4, y < 2) switch
    {
        (true, true) => new SKColor(0xDC, 0x1E, 0x1E),
        (false, true) => new SKColor(0x1E, 0xA0, 0x1E),
        (true, false) => new SKColor(0x1E, 0x3C, 0xDC),
        (false, false) => new SKColor(0xF0, 0xDC, 0x14),
    };

    /// <summary>As much of that raster as fits, from its top left, as a PNG.</summary>
    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, Quadrant(x, y));
            }
        }

        using SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>The same raster as a 24-bit bitmap, whose rows run from the bottom up and need no padding.</summary>
    private static byte[] Bitmap()
    {
        const int Header = 54;
        byte[] file = new byte[Header + (8 * 4 * 3)];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), Header);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), 8);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), 4);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(28), 24);

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                SKColor colour = Quadrant(x, y);
                int at = Header + ((((3 - y) * 8) + x) * 3);
                (file[at], file[at + 1], file[at + 2]) = (colour.Blue, colour.Green, colour.Red);
            }
        }

        return file;
    }

    /// <summary>
    /// The colours at 30 % and 80 % across and 30 % and 90 % down a rectangle: away from the notch in every
    /// orientation, and on both sides of the break and of the cropped member's one edge.
    /// </summary>
    private static string Colours(SKBitmap page, IrRect rect) => string.Concat(
        from down in (double[])[0.3, 0.9]
        from across in (double[])[0.3, 0.8]
        select Classify(At(page, rect, across, down)));

    private static SKColor At(SKBitmap page, IrRect rect, double across, double down) =>
        page.GetPixel(Px(rect.X + (rect.W * across)), Px(rect.Y + (rect.H * down)));

    /// <summary>The nearest of the source's four colours and paper by its letter, or the colour itself.</summary>
    private static string Classify(SKColor colour)
    {
        (string Name, SKColor Colour)[] palette =
        [
            ("R", Quadrant(0, 0)),
            ("G", Quadrant(4, 0)),
            ("B", Quadrant(0, 2)),
            ("Y", Quadrant(4, 2)),
            ("P", SKColors.White),
        ];

        (string name, int distance) = palette
            .Select(entry => (entry.Name, Distance: Math.Abs(entry.Colour.Red - colour.Red)
                + Math.Abs(entry.Colour.Green - colour.Green)
                + Math.Abs(entry.Colour.Blue - colour.Blue)))
            .MinBy(static candidate => candidate.Distance);

        return distance <= 40 ? name : $"({colour})";
    }

    /// <summary>The size of every image in a PDF, in ordinal order.</summary>
    private static List<string> Payloads(byte[] pdf) =>
    [
        .. new PdfFile(pdf).Objects
            .Where(static candidate => candidate.Name("/Subtype") == "Image")
            .Select(static image => $"{PdfFontObjects.Integer(image, "/Width")}x{PdfFontObjects.Integer(image, "/Height")}")
            .Order(StringComparer.Ordinal),
    ];

    private static List<string> Digests(Run run) =>
        [.. run.All().Select(static bytes => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant())];

    /// <summary>A page point as a device pixel at <see cref="Dpi"/>.</summary>
    private static int Px(double points) => (int)Math.Floor(points * Dpi / 72.0);

    private static SKBitmap Decode(byte[] png) =>
        SKBitmap.Decode(png) ?? throw new InvalidOperationException("a page did not decode.");

    /// <summary>One conversion of the fixture, or of the workbook given, or one diagnose of it.</summary>
    private sealed class Run : IDisposable
    {
        internal Run(OutputFormat? format, string? path = null, ResourceLimits? limits = null)
        {
            string input = path ?? InputPath;
            Output = new OutputDirectory();
            ConversionRequest request = ConversionRun.Request(
                input,
                ConversionRun.Options(format: format ?? OutputFormat.Pdf, dpi: Dpi)) with
            {
                Mode = format is null ? ReportMode.Diagnose : ReportMode.Convert,
                Limits = limits ?? ResourceLimits.Defaults,
            };

            Outcome = ConversionEngine.Convert(
                request,
                format is null
                    ? WorkbookInspection.ForFile(input, RecalcEngineSources.None)
                    : WorkbookConversion.ForFile(
                        input,
                        format == OutputFormat.Png
                            ? ConversionDestination.ToDirectory(Output.FullPath, null)
                            : ConversionDestination.ToFile(Output.PathTo(ConversionRun.DocumentName), null),
                        RecalcEngineSources.None),
                static _ => { });
        }

        internal ConversionOutcome Outcome { get; }

        private OutputDirectory Output { get; }

        /// <summary>Every file the run wrote, in name order.</summary>
        internal List<byte[]> All() => [.. Output.FileNames().Select(name => File.ReadAllBytes(Output.PathTo(name)))];

        internal byte[] Single() => All().ShouldHaveSingleItem();

        public void Dispose() => Output.Dispose();
    }
}
