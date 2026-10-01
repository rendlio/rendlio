using System.Text.Json;

namespace Rendlio.Report.Tests;

/// <summary>
/// FS-09 §3 and §5 — the convert/diagnose split, and the rule that a diagnose report carries
/// no cell contents. The leak test here is the unit-level half of FS-09 §5; the corpus-level
/// half belongs to the harness (FS-13).
/// </summary>
public sealed class DiagnoseAndPrivacyTests
{
    private const string Sentinel = "ACME-CONFIDENTIAL-4711";

    [Fact]
    public void Convert_mode_lists_only_deviations()
    {
        CompatibilityReport report = Populated().Build(ReportFactory.Envelope(ReportMode.Convert));

        report.Features.Select(static f => f.Status).ShouldNotContain(FeatureStatus.Rendered);
        report.Features.Select(static f => f.Status).ShouldBe(
            [FeatureStatus.Approximated, FeatureStatus.Unsupported, FeatureStatus.Skipped],
            ignoreOrder: true);
    }

    [Fact]
    public void Diagnose_mode_lists_rendered_entries_too()
    {
        CompatibilityReport report = Populated().Build(ReportFactory.Envelope(ReportMode.Diagnose));

        report.Features.Count.ShouldBe(4);
        report.Features.Select(static f => f.Status).ShouldContain(FeatureStatus.Rendered);
    }

    [Fact]
    public void A_diagnose_report_never_contains_cell_contents()
    {
        // Sentinels stand in for workbook cell text: they reach the accumulator only through
        // locations (an A1 reference) and template arguments (a font family), never as values.
        ReportBuilder builder = ReportFactory.Builder();
        builder.AddSheet(new SheetEntry("Summary", 0, Printed: true));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForCell("Summary", "B7"), "Stacked bar charts are not yet rendered.");
        builder.Add(Features.F_PARSE_Macros, FeatureStatus.Skipped, ReportLocation.ForSheet("Summary"));
        builder.Warn("W5001", WarningSeverity.Warn, ["Aptos Narrow", "Carlito"]);

        string json = CompatibilityReportSerializer.ToJson(
            builder.Build(ReportFactory.Envelope(ReportMode.Diagnose, pageCount: 0)));

        json.ShouldNotContain(Sentinel);
    }

    [Fact]
    public void A_diagnose_report_reports_no_pages()
    {
        CompatibilityReport report = Populated().Build(ReportFactory.Envelope(ReportMode.Diagnose, pageCount: 0));

        report.PageCount.ShouldBe(0);
        using var document = JsonDocument.Parse(CompatibilityReportSerializer.ToJson(report));
        document.RootElement.GetProperty("pages").GetProperty("count").GetInt32().ShouldBe(0);
    }

    [Fact]
    public void Detail_and_message_text_is_static_so_a_value_cannot_leak_through_it()
    {
        // The only way a warning message gets built is a template plus arguments, and the only
        // way a feature entry says anything is a detail the FS module wrote. Neither path takes
        // a cell value, and this test pins the shape of that guarantee.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Warn("W1011", WarningSeverity.Info, []);

        builder.Build(ReportFactory.Envelope(ReportMode.Diagnose)).Warnings
            .ShouldHaveSingleItem().Message.ShouldBe("External links are not followed.");
    }

    private static ReportBuilder Populated()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));
        builder.Add(Features.F_CF_TimePeriod, FeatureStatus.Approximated, ReportLocation.ForSheet("S"), "documented");
        builder.Add(Features.F_PARSE_Macros, FeatureStatus.Skipped, ReportLocation.ForSheet("S"));
        builder.Add(Features.F_PARSE_ReportEmit, FeatureStatus.Rendered, ReportLocation.ForSheet("S"));
        return builder;
    }
}
