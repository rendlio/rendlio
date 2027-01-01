using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rendlio.Layout;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/black-and-white</c>: one sheet asked for as it is, in black and white, in draft and in both,
/// and a chart sheet that asks for both, against the colours on Excel's own pages (FS-03 §5.5, FS-05 §7.2).
/// </summary>
public sealed partial class BlackAndWhiteFixtureTests : IClassFixture<BlackAndWhiteFixtureTests.Pages>
{
    private const string Directory = "LAY/black-and-white";

    /// <summary>How far a channel of a place may be from Excel's: what the edges of its dots come to.</summary>
    private const int Tolerance = 24;

    /// <summary>The same of a line, whose darkest dot depends on where it falls among them.</summary>
    private const int LineTolerance = 96;

    /// <summary>What prints otherwise on the sheet in colours, and has its own entry in the report.</summary>
    private static readonly string[] Flat = ["gradient fill"];

    private static readonly JsonElement Excel = JsonDocument
        .Parse(File.ReadAllBytes(Path.Combine(RepoPaths.Fixture(Directory), "excel.json")))
        .RootElement.GetProperty("sheets");

    private readonly Pages _ours;

    public BlackAndWhiteFixtureTests(Pages ours)
    {
        _ours = ours;
    }

    public static TheoryData<string> Sheets => [.. Excel.EnumerateObject().Select(static sheet => sheet.Name)];

    /// <summary>
    /// Fills, bars, icons, sparklines, pictures, shapes and the bars of the charts, and the lines of all of them: each has
    /// the colour that Excel gives it, white where it leaves it out.
    /// </summary>
    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_place_has_the_colour_that_Excel_prints(string sheet)
    {
        List<string> wrong = [];
        foreach (JsonProperty place in Excel.GetProperty(sheet).GetProperty("places").EnumerateObject().Where(static place => !Flat.Contains(place.Name)))
        {
            Compare(place, Mean, Tolerance);
        }

        foreach (JsonProperty line in Excel.GetProperty(sheet).GetProperty("lines").EnumerateObject())
        {
            Compare(line, Darkest, LineTolerance);
        }

        wrong.ShouldBeEmpty();

        void Compare(JsonProperty place, Func<IReadOnlyList<SKColor>, SKColor> colour, int tolerance)
        {
            var excel = SKColor.Parse(place.Value[4].GetString());
            SKColor ours = colour(_ours.Dots(sheet, [.. place.Value.EnumerateArray().Take(4).Select(static number => number.GetDouble())]));
            if (Math.Abs(excel.Red - ours.Red) > tolerance || Math.Abs(excel.Green - ours.Green) > tolerance || Math.Abs(excel.Blue - ours.Blue) > tolerance)
            {
                wrong.Add($"{place.Name}: {excel} in Excel, {ours} here");
            }
        }
    }

    /// <summary>Every text of the page is there in the colour that Excel gives it, and no other text is.</summary>
    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_text_has_the_colour_that_Excel_prints(string sheet)
    {
        string[] excel = [.. Excel.GetProperty(sheet).GetProperty("texts").EnumerateArray().Select(static text => $"{text[0].GetString()} {text[1].GetString()}")];
        string[] ours = [.. _ours.Ops(sheet).Where(static op => IsText(op)).Select(static op => $"{op.GetProperty("unicode").GetString()!.Trim()} {op.GetProperty("rgba").GetString()![1..7].ToUpperInvariant()}")];

        ours.Except(excel).ShouldBeEmpty();
        excel.Except(ours).ShouldBeEmpty();
    }

    /// <summary>In a draft nothing is drawn on the paper but the text and the line under the link.</summary>
    [Theory]
    [InlineData("draft")]
    [InlineData("both")]
    public void A_draft_draws_text_alone(string sheet)
    {
        JsonElement[] drawn = [.. _ours.Ops(sheet).Skip(1).Where(static op => !IsText(op) && op.GetProperty("op").GetString() is not ("save" or "clipRect" or "restore"))];

        JsonElement underline = drawn.ShouldHaveSingleItem();
        underline.GetProperty("op").GetString().ShouldBe("fillRect");
        underline.GetProperty("rect").GetProperty("h").GetDouble().ShouldBeLessThan(1.5);
    }

    /// <summary>
    /// The report warns of neither option, and names what is not on the page as left out: Excel leaves it out too. What a
    /// diagnose expects is what the conversion finds.
    /// </summary>
    [Fact]
    public void The_report_says_what_was_left_out_and_that_nothing_is_missing()
    {
        CompatibilityReport diagnosed = ConversionEngine.Convert(
            ConversionRun.Request(_ours.Path, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
            WorkbookInspection.ForFile(_ours.Path, RecalcEngineSources.None),
            static _ => { }).Report;

        diagnosed.Features.Where(static entry => entry.Id == Features.F_LAY_BwDraft)
            .Select(static entry => (entry.Status, entry.Count)).ShouldBe([(FeatureStatus.Rendered, 6)]);
        foreach (CompatibilityReport report in new[] { _ours.Report, diagnosed })
        {
            report.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.PrintOptionIgnored);
            report.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported && !entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal));
            foreach (string id in new[] { Features.F_CF_DataBar, Features.F_CF_SparklineColumn })
            {
                FeatureEntry skipped = report.Features.Single(entry => entry.Id == id && entry.Status == FeatureStatus.Skipped);
                skipped.Count.ShouldBe(3, id);
                skipped.Detail.ShouldNotBeNull().ShouldContain("black and white or in draft quality");
            }
        }

        // The patterns of the series are the one thing that prints otherwise.
        _ours.Report.Features.Single(static entry => entry.Id == Features.F_CHT_SeriesColors && entry.Status == FeatureStatus.Approximated)
            .Detail.ShouldNotBeNull().ShouldContain("pattern of black dots");
    }

    /// <summary>
    /// No sheet changes what another one prints: the same four sheets, which share a picture and every format, asked for
    /// in the reverse order, are the same pages in the reverse order.
    /// </summary>
    [Fact]
    public void The_four_ways_in_the_reverse_order_are_the_same_pages()
    {
        using var directory = new OutputDirectory();
        string path = directory.PathTo("input.xlsx");
        File.Copy(_ours.Path, path);
        File.SetAttributes(path, FileAttributes.Normal);
        using (ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            string[] parts = [.. Enumerable.Range(1, 4).Select(static number => string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{number}.xml"))];
            string[] sheets = [.. parts.Select(part => Encoding.UTF8.GetString(Bytes(package.GetEntry(part).ShouldNotBeNull(part))))];
            string[] asked = [.. sheets.Select(static sheet => Asked().Match(sheet).Value)];
            asked.Distinct().Count().ShouldBe(4);
            for (int index = 0; index < parts.Length; index++)
            {
                package.GetEntry(parts[index])!.Delete();
                using Stream into = package.CreateEntry(parts[index]).Open();
                into.Write(Encoding.UTF8.GetBytes(Asked().Replace(sheets[index], asked[^(index + 1)])));
            }
        }

        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);
        using var ir = JsonDocument.Parse(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        string[] before = Shown(_ours.Ir);

        before.Distinct().Count().ShouldBe(5);
        Shown(ir.RootElement).ShouldBe([.. before.Take(4).Reverse(), before[4]]);

        // The number of a picture or a font goes by the page that first shows it, so what it stands for is compared.
        static string[] Shown(JsonElement document) =>
        [
            .. document.GetProperty("pages").EnumerateArray().Select(page => string.Join(
                '\n',
                page.GetProperty("ops").EnumerateArray().SelectMany(static op => op.EnumerateObject()).Select(part => part.Name switch
                {
                    "fontId" => document.GetProperty("fonts")[part.Value.GetInt32()].GetProperty("sourceSha256").GetString(),
                    "imageId" => document.GetProperty("images")[part.Value.GetInt32()].GetProperty("sha256").GetString(),
                    _ => $"{part.Name} {part.Value.GetRawText()}",
                }))),
        ];

        static byte[] Bytes(ZipArchiveEntry entry)
        {
            using Stream from = entry.Open();
            using var to = new MemoryStream();
            from.CopyTo(to);
            return to.ToArray();
        }
    }

    [GeneratedRegex("<pageSetup [^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Asked();

    private static bool IsText(JsonElement op) => op.GetProperty("op").GetString() == "text";

    private static SKColor Mean(IReadOnlyList<SKColor> dots) => new(
        (byte)Math.Round(dots.Average(static dot => dot.Red)),
        (byte)Math.Round(dots.Average(static dot => dot.Green)),
        (byte)Math.Round(dots.Average(static dot => dot.Blue)));

    private static SKColor Darkest(IReadOnlyList<SKColor> dots) =>
        dots.MinBy(static dot => (2126 * dot.Red) + (7152 * dot.Green) + (722 * dot.Blue));

    /// <summary>Our pages of the workbook, drawn once: one of each sheet, in the order of the sheets.</summary>
    public sealed class Pages : IDisposable
    {
        private const int Dpi = 288;

        private static readonly string[] Names = [.. Excel.EnumerateObject().Select(static sheet => sheet.Name)];

        private readonly ConversionRunResult _document;
        private readonly SKBitmap[] _pictures;
        private readonly JsonDocument _ir;

        public Pages()
        {
            _document = ConversionRun.Run(emitIr: true, path: Path);
            _ir = JsonDocument.Parse(File.ReadAllBytes(_document.Output.PathTo(ConversionRun.IrName)));
            using ConversionRunResult drawn = ConversionRun.Run(ConversionRun.Options(format: OutputFormat.Png, dpi: Dpi, pngPattern: "p{page}.png"), path: Path);
            // From their bytes: a file that Skia opens itself is held by every program another test starts in that moment.
            _pictures = [.. Names.Select((_, index) => SKBitmap.Decode(File.ReadAllBytes(drawn.Output.PathTo(string.Create(CultureInfo.InvariantCulture, $"p{index + 1}.png")))))];
        }

        internal string Path { get; } = System.IO.Path.Combine(RepoPaths.Fixture(Directory), "input.xlsx");

        internal CompatibilityReport Report => _document.Report;

        public void Dispose()
        {
            foreach (SKBitmap picture in _pictures)
            {
                picture.Dispose();
            }

            _ir.Dispose();
            _document.Dispose();
        }

        internal JsonElement Ir => _ir.RootElement;

        internal IEnumerable<JsonElement> Ops(string sheet) => Ir.GetProperty("pages")[Array.IndexOf(Names, sheet)].GetProperty("ops").EnumerateArray();

        internal IReadOnlyList<SKColor> Dots(string sheet, double[] place)
        {
            SKBitmap page = _pictures[Array.IndexOf(Names, sheet)];
            (int left, int top) = (At(place[0]), At(place[1]));
            (int right, int bottom) = (At(place[0] + place[2]), At(place[1] + place[3]));
            return [.. Enumerable.Range(top, bottom - top).SelectMany(y => Enumerable.Range(left, right - left).Select(x => page.GetPixel(x, y)))];
        }

        private static int At(double points) => (int)Math.Round(points * Dpi / 72.0);
    }
}
