using System.Text;
using Rendlio.Engine;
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
public sealed class ConversionTests
{
    [Fact]
    public void A_converted_Gantt_chart_has_its_four_formula_rules_evaluated()
    {
        (CompatibilityReport report, byte[] pdf) = Convert("expression-gantt");

        report.Warnings.Where(static warning => warning.Code == "W2502").ShouldBeEmpty();
        report.Features
            .Where(static entry => entry.Id == Features.F_CF_Expression && entry.Status == FeatureStatus.Unsupported)
            .ShouldBeEmpty();
        TheEngine(report, prepared: 4, refused: 0);

        // What the rules put on the page is ExpressionGanttEvaluatedTests' question; the document is
        // only asked to be one.
        Encoding.ASCII.GetString(pdf, 0, 5).ShouldBe("%PDF-");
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
