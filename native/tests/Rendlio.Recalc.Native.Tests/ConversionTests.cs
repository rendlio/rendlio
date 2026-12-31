using System.Globalization;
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
            "expression-gantt", ReportMode.Diagnose, static path => WorkbookInspection.ForFile(path));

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
            fixture,
            ReportMode.Convert,
            path => WorkbookConversion.ForFile(path, ConversionDestination.ToStream(document)));
        return (report, document.ToArray());
    }

    private static CompatibilityReport Run(
        string fixture,
        ReportMode mode,
        Func<string, ConversionPipeline> pipeline)
    {
        NativeShim.Require();
        string path = Path.Combine(NativeShim.RepoRoot, "spec", "fixtures", "CF", fixture, "input.xlsx");

        ConversionOutcome outcome = ConversionEngine.Convert(
            new ConversionRequest
            {
                Input = new InputInfo(new string('0', 64), new FileInfo(path).Length, "input.xlsx"),
                Mode = mode,
                Options = new ConvertOptions { Deterministic = true, ReferenceDate = NativeShim.ReferenceDate },
            },
            pipeline(path),
            static _ => { });

        outcome.Failure.ShouldBeNull();
        return outcome.Report;
    }
}
