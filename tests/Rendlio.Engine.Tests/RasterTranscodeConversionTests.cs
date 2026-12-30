using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Rendlio.Images.Tests;
using Rendlio.Ooxml;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/IMG/raster-transcode</c> through <see cref="ConversionEngine.Convert"/>: FS-01
/// §2.1's raster transcode (RE-1253) as a user meets it — the report a conversion and a diagnose
/// write, the PDF's image XObjects and the operators that draw them, the PNG page's pixels, and the
/// same bytes on every run under every culture.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the whole conversion.</b> The transcode runs at MODEL inside <c>WorkbookLoading</c>, and
/// its PNGs reach a page only through layer 7's picture arm and a back-end — so only a conversion
/// carries a BMP, a GIF and a TIFF from the file's bytes to ink. <c>ImgGoldenTests</c> holds the IR
/// this run writes; this holds what the report says and what the two back-ends make of the IR.
/// </para>
/// <para>
/// <b>Pixels are read where nothing but one picture can paint them</b>, at the centre of each of a
/// picture's four source pixels mapped through FS-08 §8's 150 dpi, and are asserted by what
/// dominates rather than by exact value: the rasteriser resamples a 2 × 2 picture with a cubic
/// filter, so a quadrant's centre carries a little of its neighbours.
/// </para>
/// </remarks>
public sealed class RasterTranscodeConversionTests
{
    private const string Fixture = "IMG/raster-transcode";

    /// <summary>FS-08 §8's resolution for these assertions: 150 dpi, the default.</summary>
    private const int Dpi = 150;

    /// <summary>The three parts, in the order the drawing embeds them and <c>images[]</c> lists them.</summary>
    private static readonly string[] Parts = ["xl/media/image1.bmp", "xl/media/image2.gif", "xl/media/image3.tif"];

    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    [Fact]
    public void A_conversion_reports_three_transcodes_and_no_codec_gap()
    {
        using var run = new Run(OutputFormat.Pdf);
        CompatibilityReport report = run.Outcome.Report;

        report.Warnings.Where(static warning => warning.Code == ParseWarnings.ImageTranscoded)
            .Select(static warning => (warning.Severity, warning.Message))
            .ShouldBe(
            [
                (WarningSeverity.Info, "Image 'xl/media/image1.bmp' transcoded (bmp → png)."),
                (WarningSeverity.Info, "Image 'xl/media/image2.gif' transcoded (gif → png)."),
                (WarningSeverity.Info, "Image 'xl/media/image3.tif' transcoded (tiff → png)."),
            ]);

        // No W4103 and no unsupported, approximated or skipped picture or transcode: the three are
        // drawn, which FS-09 §3 keeps out of a conversion's report, so neither id appears at all.
        report.Warnings.ShouldNotContain(static warning => warning.Code == ParseWarnings.MediaNotRendered);
        report.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Picture);

        // The verdict is FS-09 §4's success, which is the exit 0 FS-01 §2.1 gives a lossless
        // transcode: W4101 is information and moves no run off it.
        report.Warnings.ShouldNotContain(static warning => warning.Severity >= WarningSeverity.Warn);
        run.Outcome.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_diagnose_grades_three_transcodes_and_three_pictures_rendered_at_exit_0()
    {
        ConversionOutcome outcome = ConversionEngine.Convert(
            new ConversionRequest
            {
                Input = new InputInfo(new string('0', 64), new FileInfo(InputPath).Length, "input.xlsx"),
                Mode = ReportMode.Diagnose,
                Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
            },
            WorkbookInspection.ForFile(InputPath, RecalcEngineSources.None),
            static _ => { });

        FeatureEntry transcodes = outcome.Report.Features
            .Single(static entry => entry.Id == Features.F_IMG_Transcode);
        transcodes.Status.ShouldBe(FeatureStatus.Rendered);
        transcodes.Count.ShouldBe(3);
        transcodes.Locations.Select(static location => location.ObjectId).ShouldBe(Parts);

        FeatureEntry pictures = outcome.Report.Features.Single(static entry => entry.Id == Features.F_IMG_Picture);
        pictures.Status.ShouldBe(FeatureStatus.Rendered);
        pictures.Count.ShouldBe(3);

        outcome.Report.Warnings.Select(static warning => warning.Code)
            .ShouldBe([ParseWarnings.ImageTranscoded, ParseWarnings.ImageTranscoded, ParseWarnings.ImageTranscoded]);
        outcome.Status.ShouldBe(ReportStatus.Success);
        outcome.ExitCode.ShouldBe(0);
    }

    /// <summary>
    /// The three <c>images[]</c> entries are three XObjects under either PDF profile — opaque, so no
    /// <c>/SMask</c> — and the three ops on the one page are three <c>Do</c>s.
    /// </summary>
    /// <param name="format">The PDF profile.</param>
    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    public void The_PDF_carries_three_image_XObjects_drawn_by_three_Do_operators(OutputFormat format)
    {
        using var run = new Run(format);
        var pdf = new PdfFile(run.Single());

        List<PdfObject> images = [.. pdf.Objects.Where(static candidate => candidate.Name("/Subtype") == "Image")];

        images.Count.ShouldBe(3);
        images.ShouldAllBe(static image => !image.Dictionary.Contains("/SMask", StringComparison.Ordinal));
        images.Select(static image => image.Dictionary).ShouldAllBe(static dictionary =>
            dictionary.Contains("/Width 2", StringComparison.Ordinal) && dictionary.Contains("/Height 2", StringComparison.Ordinal));

        PdfStreams.PageContents(pdf)
            .Select(content => DoOperators(PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, content))))
            .ShouldBe([3]);
    }

    [Fact]
    public void The_PNG_page_shows_each_pattern_at_its_rectangle()
    {
        using var run = new Run(OutputFormat.Png);
        using SKBitmap page = Decode(run.All().ShouldHaveSingleItem());

        // Bitmap at (50.4, 54, 72, 72): red over blue — the BMP's rows are stored bottom-up.
        Dominant(page.GetPixel(Px(68.4), Px(72))).ShouldBe("red");
        Dominant(page.GetPixel(Px(104.4), Px(72))).ShouldBe("red");
        Dominant(page.GetPixel(Px(68.4), Px(108))).ShouldBe("blue");
        Dominant(page.GetPixel(Px(104.4), Px(108))).ShouldBe("blue");

        // Gif at (158.4, 54, 72, 72): indices 0 1 / 1 0 over black and white.
        Dominant(page.GetPixel(Px(176.4), Px(72))).ShouldBe("black");
        Dominant(page.GetPixel(Px(212.4), Px(72))).ShouldBe("white");
        Dominant(page.GetPixel(Px(176.4), Px(108))).ShouldBe("white");
        Dominant(page.GetPixel(Px(212.4), Px(108))).ShouldBe("black");

        // Tiff at (266.4, 54, 72, 72): the ramp 00 40 80 FF, grey, rising in reading order.
        int[] ramp =
        [
            Grey(page.GetPixel(Px(284.4), Px(72))),
            Grey(page.GetPixel(Px(320.4), Px(72))),
            Grey(page.GetPixel(Px(284.4), Px(108))),
            Grey(page.GetPixel(Px(320.4), Px(108))),
        ];

        ramp.ShouldBeInOrder(SortDirection.Ascending);
        ramp[0].ShouldBeLessThan(0x30);
        ramp[3].ShouldBeGreaterThan(0xD0);

        // And paper between the pictures: the anchors are two columns apart, so nothing paints there.
        IsWhite(page.GetPixel(Px(140), Px(90))).ShouldBeTrue();
    }

    /// <summary>
    /// FS-01 §2.1's grouped-raster rule through a whole conversion: the fixture's bitmap, embedded
    /// only by a picture inside a group, is <b>W4103</b> and <c>F-IMG-transcode</c>
    /// <c>unsupported</c> — no transcode, no <c>images[]</c> entry, no <c>image</c> op — and that is
    /// the conversion's one <c>unsupported</c> entry, so the exit 2 is that loss's.
    /// </summary>
    /// <remarks>
    /// Not the fixture itself but a package built around its first part: the group states a whole
    /// child space, so layer 7 maps it rather than grading OPEN-37's group without one, and what the
    /// group painter says about the picture it does not draw (RE-1857) is warn-level and nothing
    /// worse. Before this rule a raster in that position reached exit 1, which is the regression
    /// this row holds shut.
    /// </remarks>
    [Fact]
    public void A_raster_only_a_grouped_picture_embeds_is_unsupported_and_drawn_nowhere()
    {
        byte[] bitmap;
        using (ZipArchive fixture = ZipFile.OpenRead(InputPath))
        using (Stream entry = fixture.GetEntry(Parts[0]).ShouldNotBeNull().Open())
        using (var bytes = new MemoryStream())
        {
            entry.CopyTo(bytes);
            bitmap = bytes.ToArray();
        }

        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        File.WriteAllBytes(
            path,
            MediaPackages.Build(
                "Grouped",
                [new MediaPart(Parts[0], "bmp", "image/bmp", bitmap)],
                [new PictureFrame("Group", MediaPart.EmbedId(0)) { InGroup = true }]));

        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);
        CompatibilityReport report = run.Report;

        report.Warnings.Single(static warning => warning.Code == ParseWarnings.MediaNotRendered).Message
            .ShouldBe("Image 'xl/media/image1.bmp' (bmp) not rendered.");
        report.Warnings.ShouldNotContain(static warning => warning.Code == ParseWarnings.ImageTranscoded);

        FeatureEntry transcode = report.Features.Single(static entry => entry.Id == Features.F_IMG_Transcode);
        transcode.Status.ShouldBe(FeatureStatus.Unsupported);
        transcode.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(Parts[0]);
        transcode.Detail.ShouldNotBeNull().ShouldContain("inside a group (xdr:grpSp)");

        report.Features.Where(static entry => entry.Status == FeatureStatus.Unsupported)
            .Select(static entry => entry.Id)
            .ShouldBe([Features.F_IMG_Transcode]);
        run.Outcome.ExitCode.ShouldBe(2);

        Rendlio.Ir.DocumentIr ir = Rendlio.Ir.IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        ir.Images.ShouldBeEmpty();
        ir.Pages.SelectMany(static page => page.Ops).OfType<Rendlio.Ir.IrImageOp>().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    [InlineData(OutputFormat.Png)]
    public void Two_runs_write_the_same_bytes(OutputFormat format)
    {
        using var first = new Run(format);
        using var second = new Run(format);

        Digests(second.All()).ShouldBe(Digests(first.All()));
    }

    [Theory]
    [InlineData("de-DE", OutputFormat.Pdf)]
    [InlineData("tr-TR", OutputFormat.Pdf)]
    [InlineData("de-DE", OutputFormat.Png)]
    [InlineData("tr-TR", OutputFormat.Png)]
    public void A_hostile_culture_writes_the_same_bytes_and_the_same_report(string culture, OutputFormat format)
    {
        // Self-check first, for WorkbookToPdfFixtureTests' reason: on a host applying no culture data
        // every culture formats as the invariant one, and this theory would pass testing nothing.
        ConversionRun.ReferenceDate.ToString("d", new CultureInfo(culture))
            .ShouldNotBe(ConversionRun.ReferenceDate.ToString("d", CultureInfo.InvariantCulture), culture);

        (List<byte[]> invariant, IReadOnlyList<string> invariantMessages) = Under(CultureInfo.InvariantCulture, format);
        (List<byte[]> hostile, IReadOnlyList<string> hostileMessages) = Under(new CultureInfo(culture), format);

        Digests(hostile).ShouldBe(Digests(invariant), culture);
        hostileMessages.ShouldBe(invariantMessages, culture);
    }

    /// <summary>One run's output files and its warning messages, under a culture.</summary>
    private static (List<byte[]> Files, IReadOnlyList<string> Messages) Under(CultureInfo culture, OutputFormat format)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            using var run = new Run(format);
            return (run.All(), [.. run.Outcome.Report.Warnings.Select(static warning => warning.Message)]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Each file's SHA-256, lower-case hex, in the order given.</summary>
    private static List<string> Digests(List<byte[]> files) =>
        [.. files.Select(static bytes => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant())];

    /// <summary>How many XObjects one page's operator text paints.</summary>
    private static int DoOperators(string operators) =>
        Regex.Count(operators, @"/[A-Za-z0-9]+\s+Do\b", RegexOptions.None);

    /// <summary>A page point as a device pixel at <see cref="Dpi"/>.</summary>
    private static int Px(double points) => (int)Math.Floor(points * Dpi / 72.0);

    private static SKBitmap Decode(byte[] png) =>
        SKBitmap.Decode(png) ?? throw new InvalidOperationException("the page did not decode.");

    private static bool IsWhite(SKColor color) => color.Red > 250 && color.Green > 250 && color.Blue > 250;

    /// <summary>A grey pixel's level, failing when the pixel is not grey.</summary>
    private static int Grey(SKColor color)
    {
        Math.Abs(color.Red - color.Green).ShouldBeLessThanOrEqualTo(2, color.ToString());
        Math.Abs(color.Green - color.Blue).ShouldBeLessThanOrEqualTo(2, color.ToString());
        return color.Green;
    }

    /// <summary>Which of the four colours a pixel is, by its dominant channels, or <c>"other"</c>.</summary>
    private static string Dominant(SKColor color) => (color.Red > 200, color.Green > 200, color.Blue > 200, color.Red < 60, color.Green < 60, color.Blue < 60) switch
    {
        (true, false, false, false, true, true) => "red",
        (false, false, true, true, true, false) => "blue",
        (false, false, false, true, true, true) => "black",
        (true, true, true, false, false, false) => "white",
        _ => "other " + color,
    };

    /// <summary>One conversion of the fixture to a PDF or to a PNG set, in a fresh directory.</summary>
    private sealed class Run : IDisposable
    {
        internal Run(OutputFormat format)
        {
            Output = new OutputDirectory();
            Outcome = ConversionEngine.Convert(
                ConversionRun.Request(InputPath, ConversionRun.Options(format: format, dpi: Dpi)),
                WorkbookConversion.ForFile(
                    InputPath,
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
