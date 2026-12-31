using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Images.Tests;
using Rendlio.Ooxml;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-01 §2.1.1 through <see cref="ConversionEngine.Convert"/> (RE-1254): <c>IMG/svg-icons</c> and
/// <c>IMG/svg-fallback</c> as a user meets them — the report, the PDF's content stream and XObjects,
/// the PNG pages' pixels, the same bytes on every run under every culture, and FS-12 §4's string cap
/// refusing a conversion from LAYOUT.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the whole conversion</b>, for <see cref="AnchoredPicturesConversionTests"/>' reason: an SVG
/// picture's two payloads reach the media table only through FS-01 §2.1's images module at MODEL,
/// inside <c>WorkbookLoading</c>, so only a conversion carries one from the file's bytes to a page.
/// </para>
/// <para>
/// <b>Reading the content stream.</b> The PDF emitter writes one <c>1 0 0 -1 0 792 cm</c> and then
/// every coordinate in the IR's own top-left page points, so a path operator's operands are page
/// points a test can hold against the README's rectangles directly.
/// </para>
/// </remarks>
public sealed partial class SvgPicturesConversionTests
{
    private const string Icons = "IMG/svg-icons";

    private const string Fallback = "IMG/svg-fallback";

    private const int Dpi = 150;

    /// <summary>
    /// The five icons' page rectangles on page 1, in drawing order: x, y, w, h in points. Column J is a
    /// page of its own, so the fifth, over I and J, is cut at x = 519.12 and goes on on page 2.
    /// </summary>
    private static readonly (double X, double Y, double W, double H)[] IconRects =
    [
        (50.4, 54, 72, 72),
        (154.56, 54, 72, 72),
        (258.72, 54, 72, 72),
        (362.88, 54, 72, 72),
        (467.04, 54, 72, 72),
    ];

    [Fact]
    public void The_icons_report_nothing_about_a_picture_drawn_exactly()
    {
        using var run = new Run(Icons, OutputFormat.Pdf);
        CompatibilityReport report = run.Outcome.Report;

        // FS-09 §3 drops `rendered` from a conversion's report, and nothing else is owed: no W41xx, no
        // F-IMG-* entry at all — not F-IMG-picture for the PNG blip each picture carries, not
        // F-IMG-transcode for the SVG part, which §2.1's graph stage now leaves to the picture.
        report.Features.ShouldNotContain(static entry => entry.Id.StartsWith("F-IMG-", StringComparison.Ordinal));
        report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W41", StringComparison.Ordinal));

        // The file's own rows reach no further than exit 0.
        report.Warnings.ShouldNotContain(static warning => warning.Severity >= WarningSeverity.Warn);
        run.Outcome.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_diagnose_of_the_icons_grades_each_picture_rendered_once()
    {
        ConversionOutcome outcome = Inspect(InputPath(Icons));

        FeatureEntry entry = outcome.Report.Features
            .Single(static entry => entry.Id == Features.F_IMG_Svg);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(5);
        entry.Locations.Select(static location => $"{location.Sheet}!{location.Ref}!{location.ObjectId}")
            .ShouldBe(["Icons!A1!Theme Leaf", "Icons!C1!Group Steps", "Icons!E1!Badge Shapes", "Icons!G1!Dashed Frame", "Icons!I1!Even-Odd Ring"]);

        outcome.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
        outcome.ExitCode.ShouldBe(0);
    }

    /// <summary>
    /// The vector path, in the PDF: every icon rectangle holds path construction operators and its
    /// fills or stroke, and the document holds no image XObject and paints none — though every
    /// picture carries a PNG fallback beside its SVG.
    /// </summary>
    [Fact]
    public void The_icons_PDF_draws_paths_inside_each_icon_and_no_image()
    {
        using var run = new Run(Icons, OutputFormat.Pdf);
        var pdf = new PdfFile(run.Single());

        pdf.Objects.ShouldNotContain(static candidate => candidate.Name("/Subtype") == "Image");

        List<string> pages = [.. PdfStreams.PageContents(pdf).Select(page => PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, page)))];
        pages.Count.ShouldBe(2);
        pages.ShouldAllBe(static page => Regex.Count(page, @"/[A-Za-z0-9]+\s+Do\b") == 0);

        // Page 2 draws the fifth icon again, one page's width further left.
        PathPoints(pages[1]).Count(static point => Inside(point, (-1.68, 54, 72, 72))).ShouldBeGreaterThan(0);

        string content = pages[0];
        List<(double X, double Y)> points = PathPoints(content);
        int[] perIcon = [.. IconRects.Select(rect => points.Count(point => Inside(point, rect)))];
        perIcon.ShouldAllBe(static count => count > 0, "every icon frame holds path geometry");

        // The paint: the leaf's two fills, the steps' two, the badge's three and the ring's one in
        // the theme- and file-declared colours, and the dashed frame's one stroke, dash [3 3 9 3].
        content.ShouldContain("0.2667 0.4471 0.7686 rg");
        content.ShouldContain("0.9569 0.6941 0.5137 rg");
        content.ShouldContain("[3 3 9 3] 0 d");
        Regex.Count(content, @"^S$", RegexOptions.Multiline).ShouldBe(1);
    }

    /// <summary>
    /// The vector path, in pixels: each icon's colours at the device pixels its geometry covers, and
    /// magenta — the PNG fallback, and the colour every theme hook declares — nowhere in any frame.
    /// </summary>
    [Fact]
    public void The_icons_PNG_shows_each_icons_colours_and_no_fallback()
    {
        using var run = new Run(Icons, OutputFormat.Png);
        List<byte[]> pages = run.All();
        pages.Count.ShouldBe(2);
        using SKBitmap page = Decode(pages[0]);

        Near(page.GetPixel(Px(72.9), Px(99)), 0x4472C4).ShouldBeTrue("the leaf is the theme's accent1");
        Near(page.GetPixel(Px(86.4), Px(95)), 0xF4B183).ShouldBeTrue("the vein is accent2 at lumMod 60 / lumOff 40");
        Near(page.GetPixel(Px(213.16), Px(100)), 0x2E7D32).ShouldBeTrue("the steps");
        Near(page.GetPixel(Px(271.32), Px(70)), 0xFFC107).ShouldBeTrue("the badge");
        Near(page.GetPixel(Px(294.72), Px(82.5)), 0x6D4C41).ShouldBeTrue("the badge's circle");
        Near(page.GetPixel(Px(374.88), Px(64.5)), 0xC62828).ShouldBeTrue("the first dash of the frame");
        Near(page.GetPixel(Px(480.54), Px(90)), 0x8AB2DF).ShouldBeTrue("the ring, half-opaque over paper");
        IsWhite(page.GetPixel(Px(503.04), Px(90))).ShouldBeTrue("the ring's hole is left open by evenodd");

        using SKBitmap rest = Decode(pages[1]);
        Near(rest.GetPixel(Px(56.82), Px(90)), 0x8AB2DF).ShouldBeTrue("the ring's right side, on the page of column J");

        foreach ((double x, double y, double w, double h) in IconRects)
        {
            for (int py = Px(y); py < Px(y + h); py++)
            {
                for (int px = Px(x); px < Px(x + w); px++)
                {
                    SKColor pixel = page.GetPixel(px, py);
                    (pixel.Red > 200 && pixel.Green < 80 && pixel.Blue > 200).ShouldBeFalse($"magenta at ({px}, {py})");
                }
            }
        }
    }

    [Fact]
    public void The_fallback_report_names_each_picture_once_and_why()
    {
        using var run = new Run(Fallback, OutputFormat.Pdf);
        CompatibilityReport report = run.Outcome.Report;

        Rows(report, FeatureStatus.Approximated).ShouldBe(["Fallbacks!A1!Gradient Sunrise", "Fallbacks!E1!Dangling Icon"]);
        Rows(report, FeatureStatus.Unsupported).ShouldBe(["Fallbacks!C1!Text Label"]);

        report.Warnings.Single(static warning => warning.Code == ParseWarnings.SvgNotRendered).Message
            .ShouldBe("SVG picture 'Text Label' not rendered.");
        report.Warnings.Where(static warning => warning.Code == ParseWarnings.SvgConstructNotCarried)
            .Select(static warning => Regex.Match(warning.Message, "construct '([^']+)'").Groups[1].Value)
            .ShouldBe(["fill", "text", "asvg:svgBlip/@r:embed"]);

        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture || entry.Id == Features.F_IMG_Transcode);
        report.Warnings.ShouldNotContain(static warning => warning.Code == ParseWarnings.PictureBytesMissing);
        run.Outcome.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void The_fallback_PDF_draws_the_two_blips_and_nothing_for_the_third()
    {
        using var run = new Run(Fallback, OutputFormat.Pdf);
        var pdf = new PdfFile(run.Single());

        pdf.Objects.Count(static candidate => candidate.Name("/Subtype") == "Image").ShouldBe(2);
        string content = PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, PdfStreams.PageContents(pdf).ShouldHaveSingleItem()));
        Regex.Count(content, @"/[A-Za-z0-9]+\s+Do\b").ShouldBe(2);

        using var png = new Run(Fallback, OutputFormat.Png);
        using SKBitmap page = Decode(png.All().ShouldHaveSingleItem());

        Near(page.GetPixel(Px(86.4), Px(90)), ImageFixturesColour.Teal).ShouldBeTrue("the gradient picture's teal blip");
        IsWhite(page.GetPixel(Px(190.56), Px(90))).ShouldBeTrue("the text picture has no blip and draws nothing");
        Near(page.GetPixel(Px(294.72), Px(90)), ImageFixturesColour.Orange).ShouldBeTrue("the dangling picture's orange blip");
    }

    [Theory]
    [InlineData(Icons, OutputFormat.Pdf)]
    [InlineData(Icons, OutputFormat.Png)]
    [InlineData(Fallback, OutputFormat.Pdf)]
    public void Two_runs_write_the_same_bytes(string fixture, OutputFormat format)
    {
        using var first = new Run(fixture, format);
        using var second = new Run(fixture, format);

        Digests(second.All()).ShouldBe(Digests(first.All()));
    }

    [Theory]
    [InlineData("de-DE", OutputFormat.Pdf)]
    [InlineData("tr-TR", OutputFormat.Pdf)]
    [InlineData("de-DE", OutputFormat.Png)]
    [InlineData("tr-TR", OutputFormat.Png)]
    public void A_hostile_culture_writes_the_same_bytes(string culture, OutputFormat format)
    {
        // Every coordinate the translator flattens reaches a content stream, the SVG's own numbers are
        // parsed from text, and W4105 formats a picture name: de-DE writes a comma where an operand
        // needs a dot, tr-TR folds an I. Self-check first, so a host applying no culture data cannot
        // make this pass testing nothing.
        ConversionRun.ReferenceDate.ToString("d", new CultureInfo(culture))
            .ShouldNotBe(ConversionRun.ReferenceDate.ToString("d", CultureInfo.InvariantCulture), culture);

        Digests(Under(new CultureInfo(culture), Icons, format)).ShouldBe(Digests(Under(CultureInfo.InvariantCulture, Icons, format)), culture);
    }

    /// <summary>
    /// A <c>path/@d</c> past <c>RENDLIO_MAX_STRING_LENGTH</c>, which Excel writes for a detailed outline,
    /// costs the picture its paths and not the user the document: both verbs end at exit 1 with one
    /// W4105, and the PDF holds the PNG beside it (FS-01 §2.1.1).
    /// </summary>
    [Fact]
    public void A_path_data_past_the_string_cap_draws_the_png_and_keeps_the_document()
    {
        string data = "M0 0" + string.Concat(Enumerable.Repeat(" L1 1", (ResourceLimits.Defaults.MaxStringLength / 5) + 1));
        byte[] svg = Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><path d="{data}"/></svg>""");

        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        File.WriteAllBytes(path, MediaPackages.Build(
            "Huge",
            [
                new MediaPart("xl/media/image1.png", "png", "image/png", ImageGuardFixtures.Png(1, 1)),
                new MediaPart("xl/media/image2.svg", "svg", "image/svg+xml", svg),
            ],
            [new PictureFrame("Huge Icon", MediaPart.EmbedId(0)) { SvgEmbedId = MediaPart.EmbedId(1) }],
            bundledFont: true));

        using var run = new Run(path, OutputFormat.Pdf, isPath: true);

        foreach (ConversionOutcome outcome in new[] { run.Outcome, Inspect(path) })
        {
            outcome.ExitCode.ShouldBe(1);
            ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
            warning.Code.ShouldBe(ParseWarnings.SvgConstructNotCarried);
            warning.Message.ShouldContain("'limit:string-length'");
        }

        run.All().ShouldNotBeEmpty();
    }

    /// <summary>
    /// An icon with a tinted path under an opaque one, as Office's own icons have it, is drawn by both
    /// back-ends in the same colours: the opaque path is opaque, and not tinted by what stands before it.
    /// </summary>
    [Fact]
    public void An_opaque_path_over_a_tinted_one_is_opaque()
    {
        byte[] svg = Encoding.UTF8.GetBytes(
            """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><path d="M0 0H10V10H0Z" fill="#FF0000" fill-opacity="0.5"/><path d="M5 0H10V10H5Z" fill="#0000FF"/></svg>""");

        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        File.WriteAllBytes(path, MediaPackages.Build(
            "Tinted",
            [
                new MediaPart("xl/media/image1.png", "png", "image/png", ImageGuardFixtures.Png(1, 1)),
                new MediaPart("xl/media/image2.svg", "svg", "image/svg+xml", svg),
            ],
            [new PictureFrame("Tinted Icon", MediaPart.EmbedId(0)) { SvgEmbedId = MediaPart.EmbedId(1) }],
            bundledFont: true));

        using var pdf = new Run(path, OutputFormat.Pdf, isPath: true);
        pdf.Outcome.Failure.ShouldBeNull();
        pdf.Outcome.ExitCode.ShouldBe(0);
        pdf.All().ShouldNotBeEmpty();

        using var png = new Run(path, OutputFormat.Png, isPath: true);
        using SKBitmap page = Decode(png.All().ShouldHaveSingleItem());
        List<SKColor> seen = [.. page.Pixels.Distinct().Where(static pixel => !IsWhite(pixel))];
        seen.ShouldContain(static pixel => Near(pixel, 0xFF7F7Fu));
        seen.ShouldContain(static pixel => Near(pixel, 0x0000FFu));
    }

    private static string InputPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    /// <summary>One diagnose of a workbook, the way <c>WorkbookInspectionTests</c> asks for one.</summary>
    private static ConversionOutcome Inspect(string path) => ConversionEngine.Convert(
        new ConversionRequest
        {
            Input = new InputInfo(new string('0', 64), new FileInfo(path).Length, Path.GetFileName(path)),
            Mode = ReportMode.Diagnose,
            Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
        },
        WorkbookInspection.ForFile(path, RecalcEngineSources.None),
        static _ => { });

    /// <summary>Every coordinate pair a <c>m</c>, <c>l</c> or <c>c</c> operator in the stream takes.</summary>
    private static List<(double X, double Y)> PathPoints(string content)
    {
        List<(double X, double Y)> points = [];
        foreach (Match match in PathOperator().Matches(content))
        {
            double[] operands = [.. match.Groups["operands"].Value
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(static token => double.Parse(token, CultureInfo.InvariantCulture))];

            for (int at = 0; at + 1 < operands.Length; at += 2)
            {
                points.Add((operands[at], operands[at + 1]));
            }
        }

        return points;
    }

    private static bool Inside((double X, double Y) point, (double X, double Y, double W, double H) rect) =>
        point.X >= rect.X && point.X <= rect.X + rect.W && point.Y >= rect.Y && point.Y <= rect.Y + rect.H;

    /// <summary>The picture rows at one status, as <c>sheet!ref!name</c>.</summary>
    private static List<string> Rows(CompatibilityReport report, FeatureStatus status) =>
    [
        .. report.Features
            .Where(entry => entry.Id == Features.F_IMG_Svg && entry.Status == status)
            .SelectMany(static entry => entry.Locations)
            .Select(static location => $"{location.Sheet}!{location.Ref}!{location.ObjectId}"),
    ];

    private static List<string> Digests(List<byte[]> files) =>
        [.. files.Select(static bytes => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant())];

    private static List<byte[]> Under(CultureInfo culture, string fixture, OutputFormat format)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            using var run = new Run(fixture, format);
            return run.All();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static int Px(double points) => (int)Math.Floor(points * Dpi / 72.0);

    private static SKBitmap Decode(byte[] png) =>
        SKBitmap.Decode(png) ?? throw new InvalidOperationException("a page did not decode.");

    private static bool IsWhite(SKColor color) => color.Red > 250 && color.Green > 250 && color.Blue > 250;

    /// <summary>Whether a pixel is within a few levels of an sRGB colour on every channel.</summary>
    private static bool Near(SKColor pixel, uint rgb)
    {
        const int tolerance = 8;
        return Math.Abs(pixel.Red - (int)((rgb >> 16) & 0xFF)) <= tolerance
            && Math.Abs(pixel.Green - (int)((rgb >> 8) & 0xFF)) <= tolerance
            && Math.Abs(pixel.Blue - (int)(rgb & 0xFF)) <= tolerance;
    }

    /// <summary>A path construction operator and its operands: <c>x y m</c>, <c>x y l</c>, <c>x1 y1 x2 y2 x3 y3 c</c>.</summary>
    [GeneratedRegex(@"^(?<operands>(?:-?\d+(?:\.\d+)?\s+){2}(?:(?:-?\d+(?:\.\d+)?\s+){4})?)[mlc]$", RegexOptions.Multiline)]
    private static partial Regex PathOperator();

    /// <summary>The two fallback colours <c>IMG/svg-fallback</c>'s README states.</summary>
    private static class ImageFixturesColour
    {
        internal const uint Teal = 0x008080;

        internal const uint Orange = 0xFF8000;
    }

    /// <summary>One conversion of a fixture, or of the workbook at a path, to a PDF or a PNG set, in a fresh directory.</summary>
    private sealed class Run : IDisposable
    {
        internal Run(string fixtureOrPath, OutputFormat format, bool isPath = false)
        {
            string input = isPath ? fixtureOrPath : InputPath(fixtureOrPath);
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

        internal List<byte[]> All() => [.. Output.FileNames().Select(name => File.ReadAllBytes(Output.PathTo(name)))];

        internal byte[] Single() => All().ShouldHaveSingleItem();

        public void Dispose() => Output.Dispose();
    }
}
