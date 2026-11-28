using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The FS-09 §5 diagnose pipeline as the orchestrator runs it: PARSE and MODEL, no document, and
/// the FS-09 §4 ladder's verdict.
/// </summary>
/// <remarks>
/// Through <see cref="ConversionEngine.Convert"/> rather than by calling the pipeline directly,
/// because half of what makes a diagnose a diagnose belongs to the protocol around it — the report
/// emitted exactly once (FS-12 §10.4), the governor, the empty commit — and a test that skipped it
/// would assert the parse and call it the command.
/// </remarks>
public sealed class WorkbookInspectionTests
{
    /// <summary>A workbook with all four sheet kinds and no cells; see its README.</summary>
    private const string Fixture = "PARSE/cli-diagnose";

    [Fact]
    public void A_diagnose_run_writes_no_document_and_reports_no_pages()
    {
        ConversionOutcome outcome = Inspect();

        outcome.Outputs.ShouldBeEmpty("FS-10 §3: diagnose never writes documents.");
        outcome.Report.PageCount.ShouldBe(0, "FS-09 §5: pages.count is 0 for a diagnose.");
        outcome.Report.Mode.ShouldBe(ReportMode.Diagnose);
        outcome.Failure.ShouldBeNull();
    }

    [Fact]
    public void The_verdict_is_the_ladders_and_the_exit_code_follows_it()
    {
        ConversionOutcome outcome = Inspect();

        outcome.Status.ShouldBe(ReportStatus.UnsupportedContent);
        outcome.ExitCode.ShouldBe(ReportStatus.UnsupportedContent.ToExitCode());
        outcome.Report.Result.ExitCode.ShouldBe(outcome.ExitCode);
    }

    [Fact]
    public void Rendered_entries_survive_because_the_envelope_says_diagnose()
    {
        // FS-09 §3's convert-mode filter is applied by ReportBuilder from the envelope's mode, so
        // this is the assertion that the pipeline set it — and the one thing a convert run of the
        // same bytes would not produce.
        IReadOnlyList<FeatureEntry> features = Inspect().Report.Features;

        features.ShouldContain(entry =>
            entry.Id == Features.F_PARSE_Diagnose && entry.Status == FeatureStatus.Rendered);
        features.ShouldContain(entry =>
            entry.Id == Features.F_PARSE_Worksheet && entry.Status == FeatureStatus.Rendered);
    }

    [Fact]
    public void Every_sheet_reaches_the_reports_sheets_array_in_workbook_order()
    {
        IReadOnlyList<SheetEntry> sheets = Inspect().Report.Sheets;

        sheets.Select(static sheet => sheet.Index).ShouldBe([0, 1, 2, 3, 4, 5]);
        sheets.Select(static sheet => sheet.Name)
            .ShouldBe(["Alpha", "Beta", "Gamma", "Chart", "Dialog", "Macro4"]);
    }

    [Fact]
    public void The_timings_are_the_governors_and_the_two_stages_that_did_not_run_are_zero()
    {
        Timings timings = Inspect().Report.Timings;

        timings.LayoutMs.ShouldBe(0, "no LAYOUT stage runs in a diagnose.");
        timings.RenderMs.ShouldBe(0, "no EMIT stage runs in a diagnose.");
        timings.TotalMs.ShouldBeGreaterThanOrEqualTo(timings.ParseMs);
    }

    [Fact]
    public void An_input_that_is_not_a_container_is_invalid_input_rather_than_a_crash()
    {
        // The FS-12 guards are in force because the pipeline runs inside the §10 protocol: the
        // refusal becomes a terminal condition, the report is still emitted, and the run exits 3.
        string path = Path.Combine(
            Path.GetTempPath(),
            "rendlio-inspect-" + Guid.NewGuid().ToString("N") + ".xlsx");
        File.WriteAllText(path, "not a workbook");

        try
        {
            ConversionOutcome outcome = Inspect(path);

            outcome.Status.ShouldBe(ReportStatus.InvalidInput);
            outcome.ExitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());
            outcome.Report.Mode.ShouldBe(ReportMode.Diagnose);
            outcome.Report.Warnings.ShouldNotBeEmpty("a refusal names its cause (FS-12 §10.4).");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_report_is_emitted_exactly_once_whatever_the_outcome()
    {
        int emitted = 0;
        ConversionEngine.Convert(
            Request(Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx")),
            WorkbookInspection.ForFile(Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx")),
            _ => emitted++);

        emitted.ShouldBe(1);
    }

    [Theory]
    [InlineData(SheetKind.Worksheet, SheetVisibility.Visible, 1, true)]
    [InlineData(SheetKind.Worksheet, SheetVisibility.Visible, 0, false)]
    [InlineData(SheetKind.Worksheet, SheetVisibility.Hidden, 1, false)]
    [InlineData(SheetKind.Worksheet, SheetVisibility.VeryHidden, 1, false)]
    [InlineData(SheetKind.Chartsheet, SheetVisibility.Visible, 1, false)]
    [InlineData(SheetKind.DialogSheet, SheetVisibility.Visible, 1, false)]
    [InlineData(SheetKind.MacroSheet, SheetVisibility.Visible, 1, false)]
    public void WouldPrint_is_a_visible_worksheet_carrying_content(
        SheetKind kind,
        SheetVisibility visibility,
        int rows,
        bool expected)
    {
        // FS-09 OPEN-6: the parse-level reading of FS-10 §2's "all sheets with print content"
        // default. The half it cannot answer — whether the print area excludes that content — is
        // FS-03 §4.3's and arrives with LAYOUT.
        WorkbookInspection.WouldPrint(Sheet(kind, visibility, rows)).ShouldBe(expected);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () => WorkbookInspection.For(null!));
        Should.Throw<ArgumentException>(static () => WorkbookInspection.ForFile(string.Empty));
        Should.Throw<ArgumentNullException>(static () => WorkbookInspection.WouldPrint(null!));
    }

    private static ConversionOutcome Inspect(string? path = null)
    {
        string input = path ?? Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");
        return ConversionEngine.Convert(
            Request(input),
            WorkbookInspection.ForFile(input),
            static _ => { });
    }

    private static ConversionRequest Request(string path) => new()
    {
        Input = new InputInfo(new string('0', 64), new FileInfo(path).Length, Path.GetFileName(path)),
        Mode = ReportMode.Diagnose,
    };

    private static Sheet Sheet(SheetKind kind, SheetVisibility visibility, int rows) => new(
        Index: 0,
        SheetId: 1,
        Name: "S",
        kind,
        visibility,
        RightToLeft: false,
        SheetFormat.Unspecified,
        Columns: [],
        Rows:
        [
            .. Enumerable.Range(0, rows).Select(static index => new Row(
                index + 1,
                HeightPt: null,
                Hidden: false,
                CustomHeight: false,
                StyleXf: 0,
                CustomFormat: false,
                OutlineLevel: 0,
                Cells: [])),
        ],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        SheetDetections.None,
        Drawings: []);
}
