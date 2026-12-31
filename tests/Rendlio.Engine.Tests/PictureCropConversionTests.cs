using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Images.Tests;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/IMG/picture-crop</c> through <see cref="ConversionEngine.Convert"/>: FS-03
/// §14.1's crop over markup desktop Excel wrote — the report, what the PDF holds of the picture, and
/// the PNG pages' pixels.
/// </summary>
/// <remarks>
/// <b>The source raster is known pixel for pixel</b>: <c>quad.png</c>, 64 × 32, four quadrants —
/// <c>dc1e1e</c>, <c>1ea01e</c>, <c>1e3cdc</c>, <c>f0dc14</c> clockwise from the top left — and an
/// 8 × 4 black notch in the top-left corner (<c>tools/oracle-probe/fs03-pictures.ps1</c>). Where each
/// picture lies is read off the golden, whose bytes are <c>ImgGoldenTests</c>' to hold; which source
/// pixels lie there is stated here, from the crop Excel wrote.
/// </remarks>
public sealed class PictureCropConversionTests
{
    private const string Fixture = "IMG/picture-crop";

    /// <summary>The fixture's one drawing part, which states every picture's <c>a:srcRect</c>.</summary>
    private const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>FS-08 §8's resolution for these assertions: 150 dpi, the default.</summary>
    private const int Dpi = 150;

    /// <summary>
    /// What each <c>image</c> op of the fixture shows of the source, in document order: the control,
    /// the inset, the outset — whole, inside a larger frame — the same inset mirrored, and the crop
    /// that straddles the break, once a page.
    /// </summary>
    private static readonly Shown[][] Pages =
    [
        [
            new(new PixelWindow(0, 0, 64, 32), Mirrored: false),
            new(new PixelWindow(16, 4, 16, 16), Mirrored: false),
            new(new PixelWindow(0, 0, 64, 32), Mirrored: false),
            new(new PixelWindow(16, 4, 16, 16), Mirrored: true),
            new(new PixelWindow(16, 4, 48, 24), Mirrored: false),
        ],
        [new(new PixelWindow(16, 4, 48, 24), Mirrored: false)],
    ];

    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    private static string GoldenPath => Path.Combine(RepoPaths.Fixture(Fixture), "expected.ir.json");

    /// <summary>
    /// Every crop is drawn, and the mirror beside one of them too, so nothing is said about a picture;
    /// the break's W4212 is said once.
    /// </summary>
    [Fact]
    public void The_report_says_nothing_about_a_picture_drawn_as_Excel_draws_it()
    {
        using var run = new Run(OutputFormat.Pdf);
        CompatibilityReport report = run.Outcome.Report;

        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
        report.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.PictureConstructNotApplied);
        report.Warnings.Single(static warning => warning.Code == ShapeWarnings.FrameCutByPageBreak)
            .Message.ShouldStartWith("1 ");
    }

    /// <summary>
    /// The PDF holds the source whole only because two pictures show it whole; a cropped picture's own
    /// XObject is the window and nothing else (RE-1887). Take those two pictures away and no pixel
    /// outside a window is in the file, which is what Excel's own export does.
    /// </summary>
    [Fact]
    public void The_PDF_holds_no_pixel_a_crop_hides()
    {
        using var run = new Run(OutputFormat.Pdf);
        Sizes(run.Single()).ShouldBe(["16x16", "16x16", "48x24", "64x32"]);

        // The control and the outset cropped too: the same part, and nothing of it whole any more.
        using var scratch = new OutputDirectory();
        using var cropped = new Run(OutputFormat.Pdf, WithCrops(
            scratch.FullPath,
            ("Control", "<a:srcRect l=\"50000\"/>"),
            ("Outset crop", "<a:srcRect b=\"50000\"/>")));
        Sizes(cropped.Single()).ShouldBe(["16x16", "16x16", "32x32", "48x24", "64x16"]);

        static List<string> Sizes(byte[] bytes)
        {
            var pdf = new PdfFile(bytes);
            return
            [
                .. pdf.Objects
                    .Where(static candidate => candidate.Name("/Subtype") == "Image")
                    .Select(static image => $"{PdfFontObjects.Integer(image, "/Width")}x{PdfFontObjects.Integer(image, "/Height")}")
                    .Order(StringComparer.Ordinal),
            ];
        }
    }

    /// <summary>
    /// Every picture shows, on the PNG page, the source pixels its crop leaves and its mirror puts
    /// there, and the frame's margin around an outset is paper.
    /// </summary>
    [Fact]
    public void Every_picture_shows_the_part_of_the_source_Excel_shows()
    {
        DocumentIr golden = IrJson.ReadUtf8(File.ReadAllBytes(GoldenPath));
        using var run = new Run(OutputFormat.Png);
        List<byte[]> pages = run.All();
        pages.Count.ShouldBe(Pages.Length);

        int samples = 0;
        for (int page = 0; page < pages.Count; page++)
        {
            using SKBitmap bitmap = Decode(pages[page]);
            List<(IrRect Clip, IrRect Image)> drawn = Images(golden.Pages[page]);
            drawn.Count.ShouldBe(Pages[page].Length);
            for (int at = 0; at < drawn.Count; at++)
            {
                samples += Compare(bitmap, drawn[at].Clip, drawn[at].Image, Pages[page][at], $"page {page + 1}, picture {at}");
            }
        }

        samples.ShouldBeGreaterThan(50, "a lattice that classified almost nothing tests almost nothing");

        // The outset's frame is a quarter of the raster wider on its left: paper, just left of the raster.
        using SKBitmap first = Decode(pages[0]);
        IrRect raster = Images(golden.Pages[0])[2].Image;
        Classify(first.GetPixel(Px(raster.X - (raster.W / 8.0)), Px(raster.Y + (raster.H / 2.0)))).ShouldBe("paper");
    }

    /// <summary>
    /// A cropped photograph and a turned one go into the PDF as the JPEGs they are, each about as large as
    /// the part, and the page shows the pixels their markup leaves where it puts them.
    /// </summary>
    [Fact]
    public void A_cropped_and_a_turned_photograph_stay_photographs()
    {
        byte[] photograph = File.ReadAllBytes(Path.Combine(RepoPaths.Root, "spec", "jpeg-cases", "baseline-420-colour.jpg"));
        using var scratch = new OutputDirectory();
        string path = scratch.PathTo("photographs.xlsx");
        File.WriteAllBytes(path, MediaPackages.Build(
            "Photographs",
            [new MediaPart("xl/media/image1.jpeg", "jpeg", "image/jpeg", photograph)],
            [
                new PictureFrame("Cropped", MediaPart.EmbedId(0)) { Crop = "l=\"31250\" t=\"12500\" r=\"18750\" b=\"37500\"" },
                new PictureFrame("Turned", MediaPart.EmbedId(0)) { Rotation = 5_400_000 },
            ],
            bundledFont: true));

        using var pdf = new Run(OutputFormat.Pdf, path);
        pdf.Outcome.ExitCode.ShouldBe(0);
        List<PdfObject> images =
            [.. new PdfFile(pdf.Single()).Objects.Where(static candidate => candidate.Name("/Subtype") == "Image")];
        images.Count.ShouldBe(2);
        images.ShouldAllBe(static image => image.Name("/Filter") == "DCTDecode");
        images.ShouldAllBe(image => PdfFontObjects.Integer(image, "/Length") < photograph.Length * 5 / 4);

        DecodedImage source = JpegDecoder.Decode(photograph, 1_000_000);
        using ConversionRunResult laid = ConversionRun.Run(emitIr: true, path: path);
        List<(IrRect Clip, IrRect Image)> drawn = Images(
            IrJson.ReadUtf8(File.ReadAllBytes(laid.Output.PathTo(ConversionRun.IrName))).Pages.ShouldHaveSingleItem());
        using var png = new Run(OutputFormat.Png, path);
        using SKBitmap page = Decode(png.Single());

        // The cropped one is clipped to its frame, and the frame shows columns 10 to 25 and rows 4 to 19.
        Shows(drawn[0].Clip, 16, (x, y) => (10 + x, 4 + y));

        // A clockwise quarter turn: a column of the page is a row of the source, from the bottom up.
        Shows(drawn[1].Image, 32, static (x, y) => (y, 31 - x));

        void Shows(IrRect frame, int side, Func<int, int, (int Column, int Row)> from)
        {
            for (int y = 2; y < side; y += 3)
            {
                for (int x = 2; x < side; x += 3)
                {
                    (int column, int row) = from(x, y);
                    SKColor seen = page.GetPixel(Px(frame.X + (frame.W * (x + 0.5) / side)), Px(frame.Y + (frame.H * (y + 0.5) / side)));
                    int at = ((row * source.Width) + column) * 3;
                    int off = Math.Abs(seen.Red - source.Rgb[at]) + Math.Abs(seen.Green - source.Rgb[at + 1]) + Math.Abs(seen.Blue - source.Rgb[at + 2]);
                    off.ShouldBeLessThan(40, $"({x}, {y}) of {side} shows {seen} and not column {column}, row {row}");
                }
            }
        }
    }

    /// <summary>
    /// A JPEG made to show two sizes — one to a reader that takes the bytes behind <c>FF 00</c> for a
    /// length, one to a decoder that steps over them — is a picture not drawn, whole or turned, and the
    /// document is written.
    /// </summary>
    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.Png)]
    public void A_JPEG_that_shows_two_sizes_is_a_picture_not_drawn(OutputFormat format)
    {
        string cases = Path.Combine(RepoPaths.Root, "spec", "jpeg-cases");
        byte[] hidden = File.ReadAllBytes(Path.Combine(cases, "baseline-444-colour.jpg"));
        byte[] shown = File.ReadAllBytes(Path.Combine(cases, "baseline-420-colour.jpg"));
        byte[] jpeg =
        [
            0xFF, 0xD8, 0xFF, 0x00, (byte)(hidden.Length >> 8), (byte)hidden.Length, .. hidden.AsSpan(2), .. shown.AsSpan(2),
        ];
        using var scratch = new OutputDirectory();
        string path = scratch.PathTo("two-sizes.xlsx");
        File.WriteAllBytes(path, MediaPackages.Build(
            "Two sizes",
            [new MediaPart("xl/media/image1.jpeg", "jpeg", "image/jpeg", jpeg)],
            [
                new PictureFrame("Whole", MediaPart.EmbedId(0)),
                new PictureFrame("Turned", MediaPart.EmbedId(0)) { Rotation = 5_400_000 },
            ]));

        using var run = new Run(format, path);

        run.Outcome.Failure.ShouldBeNull();
        run.Outcome.ExitCode.ShouldBe(2);
        run.All().ShouldNotBeEmpty();
        run.Outcome.Report.Warnings.Count(static warning => warning.Code == Rendlio.Ooxml.ParseWarnings.MediaNotRendered).ShouldBe(1);
        Rows(run.Outcome.Report, FeatureStatus.Unsupported).Count.ShouldBe(2);
        Inspect(path).ExitCode.ShouldBe(2);
    }

    /// <summary>
    /// A crop leaving less than one source pixel visible on one axis paints nothing and is
    /// <c>skipped</c> by both verbs, through the drawing reader and the payload header the product
    /// itself reads — and the rule is read on that axis: two per cent of the source's 64 columns is
    /// 1.28 columns and is drawn, two per cent of its 32 rows is 0.64 of a row and is not.
    /// </summary>
    /// <remarks>
    /// Excel's object model never writes such a crop — it clamps the second side — so a desktop save
    /// cannot hold one, and this rewrites two <c>a:srcRect</c>s of the committed package. Read on the
    /// wrong axis, the rule would draw the 0.64-row sliver and skip the 1.28-column one.
    /// </remarks>
    [Fact]
    public void A_crop_leaving_under_one_source_pixel_on_an_axis_is_skipped_and_one_leaving_more_is_drawn()
    {
        using var scratch = new OutputDirectory();
        string input = WithCrops(
            scratch.FullPath,
            ("Control", "<a:srcRect l=\"20000\" r=\"78000\"/>"),
            ("Outset crop", "<a:srcRect t=\"20000\" b=\"78000\"/>"));

        using ConversionRunResult converted = ConversionRun.Run(emitIr: true, path: input);
        CompatibilityReport report = converted.Report;
        Rows(report, FeatureStatus.Skipped).ShouldBe(["Crop!A10!Outset crop"]);
        Detail(report, FeatureStatus.Skipped).ShouldContain("less than one pixel of its source visible");
        Rows(report, FeatureStatus.Approximated).ShouldBeEmpty();
        Rows(report, FeatureStatus.Unsupported).ShouldBeEmpty();

        DocumentIr ir = IrJson.ReadUtf8(File.ReadAllBytes(converted.Output.PathTo(ConversionRun.IrName)));
        ir.Pages.Select(static page => page.Ops.OfType<IrImageOp>().Count()).ShouldBe([4, 1]);

        // The column sliver is source column 13, red over blue, stretched over its whole frame.
        using var png = new Run(OutputFormat.Png, input);
        using SKBitmap first = Decode(png.All()[0]);
        (IrRect clip, IrRect sliver) = Images(ir.Pages[0])[0];
        Compare(first, clip, sliver, new Shown(new PixelWindow(13, 0, 1, 32), Mirrored: false), "the column sliver")
            .ShouldBeGreaterThanOrEqualTo(10);

        // The diagnose: the same skipped row with the same sentence, and the other four `rendered`.
        ConversionOutcome diagnosed = Inspect(input);
        Rows(diagnosed.Report, FeatureStatus.Skipped).ShouldBe(["Crop!A10!Outset crop"]);
        Detail(diagnosed.Report, FeatureStatus.Skipped).ShouldBe(Detail(report, FeatureStatus.Skipped));
        diagnosed.Report.Features
            .Where(static entry => entry.Id == Features.F_IMG_Picture && entry.Status == FeatureStatus.Rendered)
            .Sum(static entry => entry.Count)
            .ShouldBe(4);
    }

    /// <summary>
    /// Two conversions of the fixture write the same PDF, and the same PNG pages, byte for byte
    /// (FS-00 §3 R4, FS-07 §8).
    /// </summary>
    /// <param name="format">The output format.</param>
    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.Png)]
    public void Two_conversions_write_the_same_bytes(OutputFormat format)
    {
        using var first = new Run(format);
        using var second = new Run(format);

        List<string> digests = [.. first.All().Select(Digest)];
        List<string> again = [.. second.All().Select(Digest)];

        digests.ShouldNotBeEmpty();
        again.ShouldBe(digests, format.ToString());
    }

    /// <summary>
    /// Compares a lattice of page points inside one picture with the source pixels it should show,
    /// and says how many it could compare.
    /// </summary>
    /// <remarks>
    /// A point is left out where the rasteriser's filter could blend two colours: within two source
    /// pixels of a quadrant or notch edge, or within a point and a half of the picture's own edge.
    /// </remarks>
    private static int Compare(SKBitmap page, IrRect clip, IrRect image, Shown shown, string what)
    {
        const double Margin = 2.0;
        double left = Math.Max(clip.X, image.X);
        double top = Math.Max(clip.Y, image.Y);
        double right = Math.Min(clip.X + clip.W, image.X + image.W);
        double bottom = Math.Min(clip.Y + clip.H, image.Y + image.H);

        int compared = 0;
        for (int i = 1; i <= 9; i += 2)
        {
            for (int j = 1; j <= 9; j += 2)
            {
                double x = left + ((right - left) * i / 10.0);
                double y = top + ((bottom - top) * j / 10.0);
                if (x - left < 1.5 || right - x < 1.5 || y - top < 1.5 || bottom - y < 1.5)
                {
                    continue;
                }

                double across = (x - image.X) / image.W;
                double u = shown.Window.X + ((shown.Mirrored ? 1.0 - across : across) * shown.Window.Width);
                double v = shown.Window.Y + ((y - image.Y) / image.H * shown.Window.Height);
                if (Math.Abs(u - 32) < Margin || Math.Abs(v - 16) < Margin || Math.Abs(u - 8) < Margin || Math.Abs(v - 4) < Margin)
                {
                    continue;
                }

                string expected = (u < 8 && v < 4, u < 32, v < 16) switch
                {
                    (true, _, _) => "black",
                    (false, true, true) => "red",
                    (false, false, true) => "green",
                    (false, true, false) => "blue",
                    _ => "yellow",
                };
                Classify(page.GetPixel(Px(x), Px(y))).ShouldBe(expected, $"{what} at ({x:0.##}, {y:0.##})");
                compared++;
            }
        }

        return compared;
    }

    /// <summary>The nearest of the source's five colours and paper, or <c>"other"</c> when none is near.</summary>
    private static string Classify(SKColor colour)
    {
        (string Name, int R, int G, int B)[] palette =
        [
            ("red", 0xDC, 0x1E, 0x1E),
            ("green", 0x1E, 0xA0, 0x1E),
            ("blue", 0x1E, 0x3C, 0xDC),
            ("yellow", 0xF0, 0xDC, 0x14),
            ("black", 0, 0, 0),
            ("paper", 255, 255, 255),
        ];

        (string name, int distance) = palette
            .Select(entry => (entry.Name, Distance: Math.Abs(entry.R - colour.Red) + Math.Abs(entry.G - colour.Green) + Math.Abs(entry.B - colour.Blue)))
            .MinBy(static candidate => candidate.Distance);

        return distance <= 60 ? name : $"other {colour}";
    }

    /// <summary>Every <c>image</c> op on one IR page, with the page clip it is drawn under.</summary>
    private static List<(IrRect Clip, IrRect Image)> Images(IrPage page)
    {
        List<(IrRect Clip, IrRect Image)> images = [];
        for (int at = 0; at < page.Ops.Count; at++)
        {
            if (page.Ops[at] is IrImageOp image)
            {
                images.Add((page.Ops[at - 1].ShouldBeOfType<IrClipRectOp>().Rect, image.Rect));
            }
        }

        return images;
    }

    /// <summary>The picture rows at one status, as <c>sheet!ref!name</c>.</summary>
    private static List<string> Rows(CompatibilityReport report, FeatureStatus status) =>
    [
        .. report.Features
            .Where(entry => entry.Id == Features.F_IMG_Picture && entry.Status == status)
            .SelectMany(static entry => entry.Locations)
            .Select(static location => $"{location.Sheet}!{location.Ref}!{location.ObjectId}"),
    ];

    /// <summary>The <c>detail</c> of the one picture entry at a status.</summary>
    private static string Detail(CompatibilityReport report, FeatureStatus status) =>
        report.Features
            .Single(entry => entry.Id == Features.F_IMG_Picture && entry.Status == status)
            .Detail.ShouldNotBeNull();

    /// <summary>
    /// The fixture's package with the named pictures' <c>a:srcRect</c> replaced by the one given, every
    /// other part copied as it is, written into <paramref name="directory"/>.
    /// </summary>
    /// <param name="directory">A scratch directory to write into.</param>
    /// <param name="crops">Each picture's <c>cNvPr/@name</c> and the element its fill is to state.</param>
    /// <returns>The path of the rewritten workbook.</returns>
    private static string WithCrops(string directory, params (string Picture, string SourceRect)[] crops)
    {
        string path = Path.Combine(directory, "recropped.xlsx");

        using ZipArchive source = ZipFile.OpenRead(InputPath);
        using FileStream file = File.Create(path);
        using var target = new ZipArchive(file, ZipArchiveMode.Create);

        foreach (ZipArchiveEntry entry in source.Entries)
        {
            using Stream reading = entry.Open();
            using Stream writing = target.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();

            if (!string.Equals(entry.FullName, DrawingPart, StringComparison.Ordinal))
            {
                reading.CopyTo(writing);
                continue;
            }

            using var text = new StreamReader(reading, Encoding.UTF8);
            string drawing = text.ReadToEnd();
            foreach ((string picture, string sourceRect) in crops)
            {
                drawing = Recropped(drawing, picture, sourceRect);
            }

            using var rewritten = new StreamWriter(writing, new UTF8Encoding(false));
            rewritten.Write(drawing);
        }

        return path;
    }

    /// <summary>
    /// One picture's <c>xdr:blipFill</c> with its <c>a:srcRect</c> replaced — or, where it states
    /// none, given one where DrawingML puts it, before the <c>a:stretch</c>.
    /// </summary>
    private static string Recropped(string drawing, string picture, string sourceRect)
    {
        int name = drawing.IndexOf($"name=\"{picture}\"", StringComparison.Ordinal);
        name.ShouldBeGreaterThan(0, $"{DrawingPart} of {Fixture} no longer names a picture '{picture}'.");

        int open = drawing.IndexOf("<xdr:blipFill>", name, StringComparison.Ordinal);
        int close = drawing.IndexOf("</xdr:blipFill>", name, StringComparison.Ordinal);
        int next = drawing.IndexOf("<xdr:cNvPr ", name, StringComparison.Ordinal);
        open.ShouldBeGreaterThan(name, $"'{picture}' states no xdr:blipFill");
        close.ShouldBeGreaterThan(open, $"'{picture}' states no xdr:blipFill");
        (next < 0 || next > close).ShouldBeTrue($"the xdr:blipFill after '{picture}' is the next picture's");

        string fill = drawing[open..close];
        int stated = fill.IndexOf("<a:srcRect", StringComparison.Ordinal);
        if (stated >= 0)
        {
            fill = fill.Remove(stated, fill.IndexOf("/>", stated, StringComparison.Ordinal) + 2 - stated);
        }

        int stretch = fill.IndexOf("<a:stretch>", StringComparison.Ordinal);
        stretch.ShouldBeGreaterThan(0, $"'{picture}' states no a:stretch to put a crop before");

        return string.Concat(drawing.AsSpan(0, open), fill.Insert(stretch, sourceRect), drawing.AsSpan(close));
    }

    /// <summary>A diagnose of one workbook through the protocol a conversion takes (FS-09 §5).</summary>
    private static ConversionOutcome Inspect(string path) => ConversionEngine.Convert(
        new ConversionRequest
        {
            Input = new InputInfo(new string('0', 64), new FileInfo(path).Length, Path.GetFileName(path)),
            Mode = ReportMode.Diagnose,
            Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
        },
        WorkbookInspection.ForFile(path, RecalcEngineSources.None),
        static _ => { });

    /// <summary>One output file's SHA-256, for a comparison whose failure names files and not bytes.</summary>
    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>A page point as a device pixel at <see cref="Dpi"/>.</summary>
    private static int Px(double points) => (int)Math.Floor(points * Dpi / 72.0);

    private static SKBitmap Decode(byte[] png) =>
        SKBitmap.Decode(png) ?? throw new InvalidOperationException("a page did not decode.");

    /// <summary>What one drawn picture shows of the source.</summary>
    /// <param name="Window">The source pixels it shows.</param>
    /// <param name="Mirrored">Whether left and right change places.</param>
    private sealed record Shown(PixelWindow Window, bool Mirrored);

    /// <summary>One conversion of the fixture — or of a rewrite of it — to a PDF or to a PNG set, in a fresh directory.</summary>
    private sealed class Run : IDisposable
    {
        internal Run(OutputFormat format, string? path = null)
        {
            string input = path ?? InputPath;
            Output = new OutputDirectory();
            Outcome = ConversionEngine.Convert(
                ConversionRun.Request(input, ConversionRun.Options(format: format, dpi: Dpi)),
                WorkbookConversion.ForFile(
                    input,
                    format == OutputFormat.Png
                        ? ConversionDestination.ToDirectory(Output.FullPath, null)
                        : ConversionDestination.ToFile(Output.PathTo(ConversionRun.DocumentName), null),
                    RecalcEngineSources.None),
                static _ => { });
        }

        internal ConversionOutcome Outcome { get; }

        private OutputDirectory Output { get; }

        /// <summary>Every file the run wrote, in name order — the PDF, or the pages in page order.</summary>
        internal List<byte[]> All() => [.. Output.FileNames().Select(name => File.ReadAllBytes(Output.PathTo(name)))];

        /// <summary>The one file the run wrote.</summary>
        internal byte[] Single() => All().ShouldHaveSingleItem();

        public void Dispose() => Output.Dispose();
    }
}
