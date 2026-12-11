using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Rendlio.Layout;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/IMG/anchored-pictures</c> through <see cref="ConversionEngine.Convert"/>: FS-03
/// §14.1's picture arm as a user meets it — the report, the PDF's image XObjects and the operators
/// that draw them, the PNG pages' pixels, and the same bytes on every run under every culture.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the whole conversion.</b> The arm draws from <c>WorkbookModel.Media</c>, which FS-01 §2.1's
/// images module fills at MODEL inside <c>WorkbookLoading</c> — so the layout suite sees the ops only
/// over a media table it built itself, and only a conversion carries a picture from the file's bytes
/// to a page. <c>ImgGoldenTests</c> holds the IR this run writes; this holds what the two back-ends
/// make of it.
/// </para>
/// <para>
/// <b>Pixels are read where nothing but one picture can paint them.</b> Each sample sits at the
/// centre of one of a picture's source pixels, mapped through FS-08 §8's 150 dpi
/// (<c>px = pt × 150 / 72</c>), and is asserted by the channel that dominates rather than by exact
/// value: the rasteriser resamples a 2 × 2 picture with a cubic filter, so a quadrant's centre is its
/// own colour blended a little with its neighbours'. The JPEG is the exception and is asserted
/// exactly — every one of its samples is 128, so no filter can move them.
/// </para>
/// </remarks>
public sealed class AnchoredPicturesConversionTests
{
    private const string Fixture = "IMG/anchored-pictures";

    /// <summary>FS-08 §8's resolution for these assertions: 150 dpi, the default.</summary>
    private const int Dpi = 150;

    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    [Fact]
    public void The_report_carries_every_disposition_once_per_picture()
    {
        using var run = new Run(OutputFormat.Pdf);
        CompatibilityReport report = run.Outcome.Report;

        Rows(report, FeatureStatus.Approximated).ShouldBe(["Pictures!A10!Turned JPEG", "Pictures!D10!Cropped PNG"]);
        Rows(report, FeatureStatus.Skipped).ShouldBe(["Pictures!C6!Hidden picture", "Pictures!E6!Unprinted picture"]);

        // FS-09 §3: a conversion's report drops `rendered`, and nothing about a picture is lost.
        Rows(report, FeatureStatus.Rendered).ShouldBeEmpty();
        Rows(report, FeatureStatus.Unsupported).ShouldBeEmpty();

        report.Warnings.Where(static warning => warning.Code == LayoutWarnings.PictureConstructNotApplied)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Picture 'Turned JPEG': a:xfrm/@rot (30°) not applied; the whole picture is drawn stretched to its anchor rectangle (FS-03 §14.1)",
                "Picture 'Cropped PNG': a:srcRect not applied; the whole picture is drawn stretched to its anchor rectangle (FS-03 §14.1)",
            ]);

        ReportWarning cut = report.Warnings.Single(static warning => warning.Code == ShapeWarnings.FrameCutByPageBreak);
        cut.Location.ShouldNotBeNull().Sheet.ShouldBe("Break");

        // Every part is a pass-through payload: no codec row and no media warning.
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Metafile);
        report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W41", StringComparison.Ordinal));

        // Two `approximated` occurrences are FS-09 §4's exit 1, and nothing here is unsupported.
        run.Outcome.Status.ShouldBe(ReportStatus.Warnings);
        run.Outcome.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void The_PDF_carries_three_image_XObjects_drawn_by_seven_Do_operators()
    {
        using var run = new Run(OutputFormat.Pdf);
        var pdf = new PdfFile(run.Single());

        List<PdfObject> images = [.. pdf.Objects.Where(static candidate => candidate.Name("/Subtype") == "Image")];

        // FS-07 §6 row 4: the RGBA PNG's alpha is an /SMask image of its own, referenced by its
        // picture's XObject. The three images[] entries are the rest — one each, however many ops
        // name one, because the back-end writes an XObject per IR image.
        List<int> masks =
        [
            .. images.Select(static image => Regex.Match(image.Dictionary, @"/SMask\s+(\d+)\s+0\s+R", RegexOptions.None))
                .Where(static match => match.Success)
                .Select(static match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)),
        ];

        masks.ShouldHaveSingleItem();
        images.Count(image => !masks.Contains(image.Number)).ShouldBe(3);

        // Five pictures drawn on page 1, and the straddling one once on each of pages 2 and 3.
        PdfStreams.PageContents(pdf)
            .Select(content => DoOperators(PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, content))))
            .ShouldBe([5, 1, 1]);
    }

    [Fact]
    public void The_PNG_pages_show_each_picture_at_its_rectangle_and_the_fill_through_its_transparent_pixel()
    {
        using var run = new Run(OutputFormat.Png);
        List<byte[]> pages = run.All();
        pages.Count.ShouldBe(3);

        using SKBitmap first = Decode(pages[0]);

        // Alpha PNG at (106.65, 74, 112.5, 40): its four source pixels' centres, a quarter of the
        // frame in from each edge. Top-right is fully transparent over the yellow B2:C3 fill.
        Dominant(first.GetPixel(Px(134.775), Px(84))).ShouldBe("red");
        Dominant(first.GetPixel(Px(191.025), Px(84))).ShouldBe("yellow");
        Dominant(first.GetPixel(Px(134.775), Px(104))).ShouldBe("blue");
        Dominant(first.GetPixel(Px(191.025), Px(104))).ShouldBe("green");

        // Grey JPEG at (275.4, 74, 112.5, 40), and the JPEG again, unturned, at (50.4, 234, …).
        first.GetPixel(Px(331.65), Px(94)).ShouldBe(new SKColor(128, 128, 128));
        first.GetPixel(Px(106.65), Px(254)).ShouldBe(new SKColor(128, 128, 128));

        // The absolute-anchored PNG at (50.4, 154, …): its top-left pixel is red over no fill.
        Dominant(first.GetPixel(Px(78.525), Px(164))).ShouldBe("red");

        // Neither absence painted: the hidden picture's and the unprinted one's rectangles are paper.
        IsWhite(first.GetPixel(Px(219.15), Px(174))).ShouldBeTrue("the hidden picture is on no page");
        IsWhite(first.GetPixel(Px(331.65), Px(174))).ShouldBeTrue("the unprinted picture is on no page");

        // Split PNG: the same rectangle on two pages, cut twice. Page 2 shows its top row (red) down
        // to the clip at y 254 and nothing below; page 3 its bottom row (blue) from the clip at y 54.
        using SKBitmap second = Decode(pages[1]);
        Dominant(second.GetPixel(Px(162.9), Px(234))).ShouldBe("red");
        IsWhite(second.GetPixel(Px(162.9), Px(262))).ShouldBeTrue("page 2's clip ends at the break");

        using SKBitmap third = Decode(pages[2]);
        Dominant(third.GetPixel(Px(162.9), Px(74))).ShouldBe("blue");
        IsWhite(third.GetPixel(Px(162.9), Px(46))).ShouldBeTrue("page 3's clip starts at the break");
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.Png)]
    public void Two_runs_write_the_same_bytes(OutputFormat format)
    {
        // FS-00 §3 R4 over the arm's two outputs that are a function of an order: images[]'s ids,
        // which name the XObjects and decide the PDF's object numbering, and the paint order of the
        // ops on each page.
        using var first = new Run(format);
        using var second = new Run(format);

        Digests(second.All()).ShouldBe(Digests(first.All()));
    }

    [Theory]
    [InlineData("de-DE", OutputFormat.Pdf)]
    [InlineData("tr-TR", OutputFormat.Pdf)]
    [InlineData("de-DE", OutputFormat.Png)]
    [InlineData("tr-TR", OutputFormat.Png)]
    public void A_hostile_culture_writes_the_same_bytes(string culture, OutputFormat format)
    {
        // Every coordinate the arm produces is formatted into a content stream, and W3023 formats a
        // turn in degrees: de-DE writes a comma where an operand needs a dot, tr-TR lower-cases an I
        // to a dotless one. The reference run is taken under the invariant culture, so a path that
        // read the ambient culture cannot agree with itself and pass.
        //
        // Self-check first, for WorkbookToPdfFixtureTests' reason: on a host applying no culture data
        // every culture formats as the invariant one, and this theory would pass testing nothing.
        ConversionRun.ReferenceDate.ToString("d", new CultureInfo(culture))
            .ShouldNotBe(ConversionRun.ReferenceDate.ToString("d", CultureInfo.InvariantCulture), culture);

        List<byte[]> invariant = Under(CultureInfo.InvariantCulture, format, out string invariantTurn);
        List<byte[]> hostile = Under(new CultureInfo(culture), format, out string hostileTurn);

        Digests(hostile).ShouldBe(Digests(invariant), culture);
        hostileTurn.ShouldBe(invariantTurn, culture);
    }

    /// <summary>Each file's SHA-256, lower-case hex, in the order given.</summary>
    private static List<string> Digests(List<byte[]> files) =>
        [.. files.Select(static bytes => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant())];

    [Theory]
    [InlineData("IMG/raster-transcode", 3)]
    [InlineData("IMG/vector-metafile", 2)]
    public void A_picture_whose_payload_is_not_drawn_is_still_one_unsupported_occurrence_per_frame(string fixture, int frames)
    {
        // The two packages whose parts FS-01 §2.1 does not admit: their verdict is the one they had
        // before layer 7 drew pictures — one `unsupported` per frame, one codec row and one W41xx per
        // part, exit 2 — now written by the picture arm rather than the pre-render emitter, and with
        // no `image` op on any page.
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
        CompatibilityReport report = run.Report;

        FeatureEntry pictures = report.Features.Single(static entry => entry.Id == Features.F_IMG_Picture);
        pictures.Status.ShouldBe(FeatureStatus.Unsupported);
        pictures.Count.ShouldBe(frames);

        report.Features.Single(static entry => entry.Id is Features.F_IMG_Transcode or Features.F_IMG_Metafile)
            .Count.ShouldBe(frames);
        report.Warnings.Count(static warning => warning.Code.StartsWith("W41", StringComparison.Ordinal)).ShouldBe(frames);
        report.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.PictureConstructNotApplied);
        run.Outcome.ExitCode.ShouldBe(2);

        Rendlio.Ir.DocumentIr ir = Rendlio.Ir.IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        ir.Images.ShouldBeEmpty();
        ir.Pages.SelectMany(static page => page.Ops).OfType<Rendlio.Ir.IrImageOp>().ShouldBeEmpty();
    }

    /// <summary>One run's output files and its W3023 turn, under a culture.</summary>
    private static List<byte[]> Under(CultureInfo culture, OutputFormat format, out string turn)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            using var run = new Run(format);
            turn = run.Outcome.Report.Warnings
                .First(static warning => warning.Code == LayoutWarnings.PictureConstructNotApplied)
                .Message;
            return run.All();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>The picture rows at one status, as <c>sheet!ref!name</c>.</summary>
    private static List<string> Rows(CompatibilityReport report, FeatureStatus status) =>
    [
        .. report.Features
            .Where(entry => entry.Id == Features.F_IMG_Picture && entry.Status == status)
            .SelectMany(static entry => entry.Locations)
            .Select(static location => $"{location.Sheet}!{location.Ref}!{location.ObjectId}"),
    ];

    /// <summary>How many XObjects one page's operator text paints.</summary>
    private static int DoOperators(string operators) =>
        Regex.Count(operators, @"/[A-Za-z0-9]+\s+Do\b", RegexOptions.None);

    /// <summary>A page point as a device pixel at <see cref="Dpi"/>.</summary>
    private static int Px(double points) => (int)Math.Floor(points * Dpi / 72.0);

    private static SKBitmap Decode(byte[] png) =>
        SKBitmap.Decode(png) ?? throw new InvalidOperationException("a page did not decode.");

    private static bool IsWhite(SKColor color) => color.Red > 250 && color.Green > 250 && color.Blue > 250;

    /// <summary>Which of five colours a pixel is, by its dominant channels, or <c>"other"</c>.</summary>
    private static string Dominant(SKColor color) => (color.Red > 200, color.Green > 200, color.Blue > 200, color.Red < 80, color.Green < 80, color.Blue < 80) switch
    {
        (true, false, false, false, true, true) => "red",
        (false, true, false, true, false, true) => "green",
        (false, false, true, true, true, false) => "blue",
        (true, true, false, false, false, true) => "yellow",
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
                    ConversionRun.Unlicensed,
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
