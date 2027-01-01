using System.Text.Json;

namespace Rendlio.Report.Tests;

/// <summary>
/// The report types match <c>schemas/compat-report.v1.schema.json</c> exactly. The schema is
/// a published, versioned API (FS-09 §2), so it — not this code — is the oracle: these tests
/// read the committed schema file and validate real serializer output against it.
/// </summary>
public sealed class SchemaConformanceTests
{
    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    [Fact]
    public void A_report_exercising_every_branch_conforms()
    {
        ReportBuilder builder = ReportFactory.Builder();
        // One row with FS-09 §2's optional `pages` and one without: both shapes have to conform,
        // and a report carrying only one of them would leave the other unvalidated.
        builder.AddSheet(new SheetEntry("Summary", 0, Printed: true, Pages: 4));
        builder.AddSheet(new SheetEntry("Data", 1, Printed: false));

        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForObject("Summary", "chart2"), "Stacked bar charts are not yet rendered (planned post-GA).");
        builder.Add(Features.F_CF_TimePeriod, FeatureStatus.Approximated, ReportLocation.ForCell("Data", "B7:B90"), "timePeriod rules evaluate at the conversion date.");
        builder.Add(Features.F_PARSE_Macros, FeatureStatus.Skipped, ReportLocation.ForSheet("Summary"));
        builder.Add(Features.F_PARSE_ReportEmit, FeatureStatus.Rendered, new ReportLocation(null, null, "workbook"));

        builder.AddFontSubstitution(new FontSubstitution("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute));
        builder.AddFontSubstitution(new FontSubstitution("Aptos Narrow", "Carlito", FontSubstitutionReason.MissingDefault));
        builder.AddFontSubstitution(new FontSubstitution("Wingdings", "DejaVu Sans", FontSubstitutionReason.Fallback));
        builder.AddMissingFont("Aptos Narrow");

        builder.Warn("W5001", WarningSeverity.Warn, ["Aptos Narrow", "Carlito"]);
        builder.Warn("W1011", WarningSeverity.Info, [], ReportLocation.ForSheet("Data"));
        builder.Warn("W3001", WarningSeverity.Error, ["Data"], ReportLocation.ForCell("Data", "A1"));

        CompatibilityReport report = builder.Build(ReportFactory.Envelope(
            ReportMode.Diagnose,
            formulas: new FormulaReport(1420, 12, RecalcMode.StrictV1, 480)));

        ShouldConform(report);
    }

    [Fact]
    public void A_minimal_report_conforms()
    {
        CompatibilityReport report = ReportFactory.Builder().Build(ReportFactory.Envelope(
            fileName: null,
            pageCount: 0,
            formulas: FormulaReport.None,
            options: []));

        ShouldConform(report);
        string json = CompatibilityReportSerializer.ToJson(report);
        json.ShouldNotContain("fileName");
        json.ShouldContain("\"closureSize\": null");
    }

    [Theory]
    [InlineData(TerminalCondition.InvalidInput)]
    [InlineData(TerminalCondition.ResourceLimit)]
    [InlineData(TerminalCondition.InternalError)]
    public void A_failed_run_still_produces_a_conforming_report(TerminalCondition terminal)
    {
        CompatibilityReport report = ReportFactory.Builder().Build(ReportFactory.Envelope(
            terminal: terminal,
            pageCount: 0,
            formulas: FormulaReport.None));

        ShouldConform(report);
    }

    [Fact]
    public void Every_feature_status_token_is_one_the_schema_accepts()
    {
        string[] schemaTokens = [.. Schema.RootElement
            .GetProperty("properties").GetProperty("features").GetProperty("items")
            .GetProperty("properties").GetProperty("status").GetProperty("enum")
            .EnumerateArray().Select(static e => e.GetString()!)];

        Enum.GetValues<FeatureStatus>().Select(static s => s.ToToken()).ShouldBe(schemaTokens, ignoreOrder: true);
    }

    [Fact]
    public void Every_result_status_token_is_one_the_schema_accepts()
    {
        string[] schemaTokens = [.. Schema.RootElement
            .GetProperty("properties").GetProperty("result")
            .GetProperty("properties").GetProperty("status").GetProperty("enum")
            .EnumerateArray().Select(static e => e.GetString()!)];

        Enum.GetValues<ReportStatus>().Select(static s => s.ToToken()).ShouldBe(schemaTokens, ignoreOrder: true);
    }

    [Fact]
    public void Every_severity_reason_and_recalc_token_is_one_the_schema_accepts()
    {
        SchemaEnum("warnings", "severity").ShouldBe(
            [.. Enum.GetValues<WarningSeverity>().Select(static s => s.ToToken())],
            ignoreOrder: true);

        string[] reasons = [.. Schema.RootElement
            .GetProperty("properties").GetProperty("fonts")
            .GetProperty("properties").GetProperty("substitutions").GetProperty("items")
            .GetProperty("properties").GetProperty("reason").GetProperty("enum")
            .EnumerateArray().Select(static e => e.GetString()!)];
        reasons.ShouldBe(
            [.. Enum.GetValues<FontSubstitutionReason>().Select(static r => r.ToToken())],
            ignoreOrder: true);

        string[] recalcModes = [.. Schema.RootElement
            .GetProperty("properties").GetProperty("formulas")
            .GetProperty("properties").GetProperty("recalcMode").GetProperty("enum")
            .EnumerateArray().Select(static e => e.GetString()!)];
        recalcModes.ShouldBe(
            [.. Enum.GetValues<RecalcMode>().Except([RecalcMode.Auto]).Select(static m => m.ToToken())],
            ignoreOrder: true,
            "A report says what was done: `auto` is what was asked for, and it ends as one of the other two.");

        SchemaEnum("mode", null).ShouldBe([.. Enum.GetValues<ReportMode>().Select(static m => m.ToToken())], ignoreOrder: true);
    }

    [Fact]
    public void The_schema_version_written_matches_the_schema_pattern()
    {
        string pattern = Schema.RootElement
            .GetProperty("properties").GetProperty("schemaVersion").GetProperty("pattern").GetString()!;

        System.Text.RegularExpressions.Regex
            .IsMatch(CompatibilityReport.SchemaVersion, pattern, System.Text.RegularExpressions.RegexOptions.None)
            .ShouldBeTrue();
    }

    [Fact]
    public void Every_generated_feature_id_satisfies_the_schema_id_pattern()
    {
        string pattern = Schema.RootElement
            .GetProperty("properties").GetProperty("features").GetProperty("items")
            .GetProperty("properties").GetProperty("id").GetProperty("pattern").GetString()!;

        string[] offenders = [.. Features.All.Where(id => !System.Text.RegularExpressions.Regex
            .IsMatch(id, pattern, System.Text.RegularExpressions.RegexOptions.None))];

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void The_locations_cap_matches_the_schema_max_items()
    {
        int schemaMax = Schema.RootElement
            .GetProperty("properties").GetProperty("features").GetProperty("items")
            .GetProperty("properties").GetProperty("locations").GetProperty("maxItems").GetInt32();

        ReportBuilder.MaxLocations.ShouldBe(schemaMax);
    }

    private static string[] SchemaEnum(string property, string? itemProperty)
    {
        JsonElement node = Schema.RootElement.GetProperty("properties").GetProperty(property);
        if (itemProperty is not null)
        {
            node = node.GetProperty("items").GetProperty("properties").GetProperty(itemProperty);
        }

        return [.. node.GetProperty("enum").EnumerateArray().Select(static e => e.GetString()!)];
    }

    private static void ShouldConform(CompatibilityReport report)
    {
        using var document = JsonDocument.Parse(CompatibilityReportSerializer.ToJson(report));
        JsonSchemaValidator.Validate(Schema.RootElement, document.RootElement).ShouldBeEmpty();
    }
}
