using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Engine;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// A workbook converted and inspected the way the command line does it, with the formula library
/// loaded: the shipped pipelines, which are handed no engine and have to find it themselves.
/// </summary>
/// <remarks>
/// The rest of this lane asks the library, or puts it into the rules' evaluation by hand. Only here
/// does a build that stopped looking for the library, and so refused every formula rule in every
/// conversion, fail.
/// </remarks>
public sealed partial class ConversionTests
{
    /// <summary>One cell of the chart, in points: what two rectangles differ by that are one cell apart in size.</summary>
    private const double CellWidthPt = 52.08;
    private const double CellHeightPt = 15.24;

    [Fact]
    public void A_converted_Gantt_chart_has_its_four_formula_rules_evaluated()
    {
        (CompatibilityReport report, byte[] pdf) = Convert("expression-gantt");

        report.Warnings.Where(static warning => warning.Code == "W2502").ShouldBeEmpty();
        report.Features
            .Where(static entry => entry.Id == Features.F_CF_Expression && entry.Status == FeatureStatus.Unsupported)
            .ShouldBeEmpty();
        TheEngine(report, prepared: 4, refused: 0);

        Encoding.ASCII.GetString(pdf, 0, 5).ShouldBe("%PDF-");
    }

    /// <summary>
    /// What a person looks for in the PDF: the today line, the weekends, the bars and the rule over two
    /// areas. The numbers are the cells that Excel computed TRUE in the workbook's helper block, the
    /// earlier rule first, as the fixture's README has them. Neighbours of one colour are one rectangle, so
    /// what is counted is the cells that a rectangle covers.
    /// </summary>
    [Theory]
    [InlineData("1.0000 0.0000 0.0000", 12, "the today line")]
    [InlineData("0.7529 0.7529 0.7529", 72, "the weekends")]
    [InlineData("0.0000 0.0000 1.0000", 26, "the bars")]
    [InlineData("0.0000 1.0000 0.0000", 20, "the rule over two areas")]
    public void Every_cell_a_rule_paints_is_filled_on_the_pages(string colour, int cells, string what)
    {
        (_, byte[] pdf) = Convert("expression-gantt");
        var file = new PdfFile(pdf);

        int filled = 0;
        foreach (PdfObject page in PdfStreams.PageContents(file))
        {
            string current = string.Empty;
            foreach (Match match in ColourOrRectangle().Matches(
                PdfStreams.InflateToText(PdfStreams.StreamBytes(file, page))))
            {
                if (match.Groups["colour"] is { Success: true } stated)
                {
                    current = stated.Value;
                }
                else if (current == colour)
                {
                    filled += Cells(match.Groups["width"], CellWidthPt) * Cells(match.Groups["height"], CellHeightPt);
                }
            }
        }

        filled.ShouldBe(cells, what);
    }

    /// <summary>The same workbook and options are the same bytes, whatever the computer's settings.</summary>
    [Fact]
    public void A_Gantt_chart_is_the_same_file_again_and_where_a_comma_is_the_decimal_point()
    {
        byte[] first = Convert("expression-gantt").Pdf;

        Convert("expression-gantt").Pdf.ShouldBe(first);
        NativeShim.WhereACommaIsTheDecimalPoint(static () => Convert("expression-gantt").Pdf).ShouldBe(first);
    }

    [Fact]
    public void An_inspected_Gantt_chart_reports_its_four_rules_as_rendered()
    {
        CompatibilityReport report = Run(
            Fixture("expression-gantt"), ReportMode.Diagnose, static path => WorkbookInspection.ForFile(path));

        report.Warnings.Where(static warning => warning.Code == "W2502").ShouldBeEmpty();
        report.Features
            .Where(static entry => entry.Id == Features.F_CF_Expression)
            .Select(static entry => (entry.Status, entry.Count))
            .ShouldBe([(FeatureStatus.Rendered, 4)]);
        TheEngine(report, prepared: 4, refused: 0);
    }

    [Fact]
    public void A_rule_the_library_does_not_answer_is_named_in_the_conversions_report()
    {
        (CompatibilityReport report, _) = Convert("defined-name-today");

        ReportWarning warning =
            report.Warnings.Where(static warning => warning.Code == "W2502").ToList().ShouldHaveSingleItem();
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe("Sheet1");
        warning.Message.ShouldContain("function INDIRECT is on the excluded-by-design list");
        TheEngine(report, prepared: 4, refused: 1);
    }

    /// <summary>
    /// A letter in the last cell of the sheet changes nothing on the page of the chart: the library reads the same
    /// values, and what it keeps for them does not grow to the sheet's last row and column.
    /// </summary>
    [Fact]
    public void A_stray_letter_in_the_last_cell_changes_nothing_that_the_rules_paint()
    {
        (_, byte[] chart) = ConvertedWith(string.Empty);
        (CompatibilityReport report, byte[] pdf) = ConvertedWith(
            """<row r="1048576"><c r="XFD1048576" t="inlineStr"><is><t>x</t></is></c></row>""");

        TheEngine(report, prepared: 4, refused: 0);
        report.Warnings.ShouldNotContain(static warning => warning.Code == "W2502");
        PageContents(pdf).ShouldBe(PageContents(chart));
    }

    /// <summary>
    /// Values so far from each other that the library would keep sixty million empty cells beside them: it is
    /// not given them. Every rule with a formula is left out and says why, and the page is printed without.
    /// </summary>
    [Fact]
    public void Values_too_far_apart_cost_the_rules_and_not_the_document()
    {
        const int apart = 32 * 1024;
        var far = new StringBuilder();
        for (int row = apart + 1; row <= 31 * apart + 1; row += apart)
        {
            far.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\">");
            far.Insert(far.Length, "<c><v>1</v></c>", count: 65).Append("</row>");
        }

        (CompatibilityReport report, byte[] pdf) = ConvertedWith(far.ToString());

        ReportWarning[] refused = [.. report.Warnings.Where(static warning => warning.Code == "W2502")];
        refused.Length.ShouldBe(4);
        refused.ShouldAllBe(static warning =>
            warning.Message.Contains("lie too far apart to be read") && warning.Location!.Sheet == "Gantt");
        report.Features
            .Where(static entry => entry.Id == Features.F_CF_Expression)
            .Select(static entry => entry.Status)
            .ShouldBe([FeatureStatus.Unsupported]);

        // The texts and numbers of the chart, and none of the four colours.
        string page = PageContents(pdf);
        page.ShouldContain(" Tf");
        string chart = PageContents(ConvertedWith(string.Empty).Pdf);
        string[] colours =
            ["1.0000 0.0000 0.0000 rg", "0.7529 0.7529 0.7529 rg", "0.0000 0.0000 1.0000 rg", "0.0000 1.0000 0.0000 rg"];
        colours.ShouldAllBe(colour => chart.Contains(colour) && !page.Contains(colour));
    }

    /// <summary>The Gantt chart alone, <c>A1:W17</c> of a workbook with these rows behind it.</summary>
    private static (CompatibilityReport Report, byte[] Pdf) ConvertedWith(string rows)
    {
        string folder = Directory.CreateTempSubdirectory("rendlio-far-values-").FullName;
        try
        {
            string path = Path.Combine(folder, "input.xlsx");
            File.Copy(Fixture("expression-gantt"), path);
            using (ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update))
            {
                ZipArchiveEntry sheet = package.GetEntry("xl/worksheets/sheet1.xml").ShouldNotBeNull();
                string markup;
                using (var reader = new StreamReader(sheet.Open()))
                {
                    markup = reader.ReadToEnd();
                }

                sheet.Delete();
                using var writer = new StreamWriter(package.CreateEntry("xl/worksheets/sheet1.xml").Open());
                writer.Write(markup.Replace("</sheetData>", rows + "</sheetData>", StringComparison.Ordinal));
            }

            using var document = new MemoryStream();
            CompatibilityReport report = Run(
                path,
                ReportMode.Convert,
                file => WorkbookConversion.ForFile(file, ConversionDestination.ToStream(document)),
                "Gantt!A1:W17");
            return (report, document.ToArray());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>What is drawn on the pages, as the PDF states it.</summary>
    private static string PageContents(byte[] pdf)
    {
        var file = new PdfFile(pdf);
        return string.Concat(PdfStreams.PageContents(file)
            .Select(page => PdfStreams.InflateToText(PdfStreams.StreamBytes(file, page))));
    }

    /// <summary>How many cells lie along one side of a rectangle, which is a little longer than they are.</summary>
    private static int Cells(Group side, double cellPt) =>
        (int)Math.Round(double.Parse(side.Value, CultureInfo.InvariantCulture) / cellPt);

    [GeneratedRegex(@"(?<colour>\S+ \S+ \S+) rg\s|(?<width>\S+) (?<height>\S+) re f\s")]
    private static partial Regex ColourOrRectangle();

    private static void TheEngine(CompatibilityReport report, int prepared, int refused)
    {
        ExpressionEvaluatorReport evaluator = report.Formulas.ExpressionEvaluator.ShouldNotBeNull();
        evaluator.Name.ShouldBe("Formualizer");
        evaluator.Version.ShouldBe("0.9.3");
        evaluator.Prepared.ShouldBe(prepared);
        evaluator.Refused.ShouldBe(refused);
    }

    private static (CompatibilityReport Report, byte[] Pdf) Convert(string fixture)
    {
        using var document = new MemoryStream();
        CompatibilityReport report = Run(
            Fixture(fixture),
            ReportMode.Convert,
            path => WorkbookConversion.ForFile(path, ConversionDestination.ToStream(document)));
        return (report, document.ToArray());
    }

    private static string Fixture(string name) =>
        Path.Combine(NativeShim.RepoRoot, "spec", "fixtures", "CF", name, "input.xlsx");

    private static CompatibilityReport Run(
        string path,
        ReportMode mode,
        Func<string, ConversionPipeline> pipeline,
        params string[] ranges)
    {
        NativeShim.Require();

        ConversionOutcome outcome = ConversionEngine.Convert(
            new ConversionRequest
            {
                Input = new InputInfo(new string('0', 64), new FileInfo(path).Length, "input.xlsx"),
                Mode = mode,
                Options = new ConvertOptions
                {
                    Deterministic = true,
                    ReferenceDate = NativeShim.ReferenceDate,
                    Ranges = ranges,
                },
            },
            pipeline(path),
            static _ => { });

        outcome.Failure.ShouldBeNull();
        return outcome.Report;
    }
}
