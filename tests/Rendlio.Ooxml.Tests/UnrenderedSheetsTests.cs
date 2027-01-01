using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.9's W1024 rule, driven by an explicit print selection — the two sheet kinds that are
/// never rendered, each in and out of the selection, and the chartsheet that left the rule when
/// FS-03 §4.3 began rendering one (RE-1941).
/// </summary>
/// <remarks>
/// The selection is handed in rather than derived, because FS-10's <c>--sheets</c> default
/// ("all-with-print-content") is resolved by FS-03 §4.3 and parse time knows nothing about it.
/// So these tests state the selection outright, which is also the only way the six combinations
/// can be pinned before that stage exists.
/// </remarks>
public sealed class UnrenderedSheetsTests
{
    /// <summary>Kind, whether it is in the selection, and the entry that follows.</summary>
    public static TheoryData<SheetKind, bool, string, FeatureStatus, int> Cases => new()
    {
        // §4.9 spells the dialog/macro rule out: "unsupported only if explicitly selected,
        // otherwise skipped". FS-01 names no feature id for either, so both take the id that
        // produced the sheet list (FS-01 OPEN-26).
        { SheetKind.DialogSheet, true, Features.F_PARSE_Workbook, FeatureStatus.Unsupported, 2 },
        { SheetKind.DialogSheet, false, Features.F_PARSE_Workbook, FeatureStatus.Skipped, 0 },
        { SheetKind.MacroSheet, true, Features.F_PARSE_Workbook, FeatureStatus.Unsupported, 2 },
        { SheetKind.MacroSheet, false, Features.F_PARSE_Workbook, FeatureStatus.Skipped, 0 },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_kind_reports_by_whether_it_was_selected(
        SheetKind kind,
        bool selected,
        string featureId,
        FeatureStatus status,
        int exitCode)
    {
        var builder = new ReportBuilder(GuardedRun.Messages);

        UnrenderedSheets.Report(
            [Sheet("Target", 0, kind)],
            selected ? new HashSet<int> { 0 } : [],
            builder);

        CompatibilityReport report = GraphRun.Seal(builder);

        // W1024 fires either way: its own "when" column names a dialog/macro sheet
        // unconditionally, and "Sheet 'X' (kind) not rendered." is true of an unselected one too.
        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(ParseWarnings.SheetNotRendered);
        warning.Severity.ShouldBe(selected ? WarningSeverity.Warn : WarningSeverity.Info);
        warning.Message.ShouldBe($"Sheet 'Target' ({UnrenderedSheets.KindOf(kind)}) not rendered.");
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe("Target");

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(featureId);
        entry.Status.ShouldBe(status);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();

        report.Result.ExitCode.ShouldBe(exitCode);
    }

    [Theory]
    [InlineData(SheetKind.Worksheet)]
    [InlineData(SheetKind.Chartsheet)]
    public void A_worksheet_and_a_chartsheet_are_never_this_helper_s_business(SheetKind kind)
    {
        // Whether a worksheet or a chartsheet prints is FS-03's answer, and FS-09 §2 reports it
        // through the sheets[] array — and, for a chartsheet, through the F-LAY-chartsheet
        // occurrences FS-03 §4.3 records at the moment it decides — rather than here, selected or not.
        var builder = new ReportBuilder(GuardedRun.Messages);

        UnrenderedSheets.Report(
            [Sheet("Data", 0, kind), Sheet("More", 1, kind)],
            new HashSet<int> { 0 },
            builder);

        CompatibilityReport report = GraphRun.Seal(builder);
        report.Warnings.ShouldBeEmpty();
        report.Features.ShouldBeEmpty();
        report.Result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_selection_is_matched_on_workbook_index_not_list_position()
    {
        // FS-01 OPEN-20 leaves a gap in Sheet.Index where a schema-invalid entry was dropped, and
        // §4.6's @localSheetId addresses that number — so a helper matching on list position
        // would report the wrong sheet in exactly the workbook where it matters most.
        var builder = new ReportBuilder(GuardedRun.Messages);

        UnrenderedSheets.Report(
            [Sheet("Dialog", 3, SheetKind.DialogSheet), Sheet("Macro4", 5, SheetKind.MacroSheet)],
            new HashSet<int> { 3 },
            builder);

        CompatibilityReport report = GraphRun.Seal(builder);

        report.Features
            .Single(static entry => entry.Status == FeatureStatus.Unsupported)
            .Locations
            .ShouldHaveSingleItem()
            .Sheet
            .ShouldBe("Dialog");

        report.Features
            .Single(static entry => entry.Status == FeatureStatus.Skipped)
            .Locations
            .ShouldHaveSingleItem()
            .Sheet
            .ShouldBe("Macro4");
    }

    [Fact]
    public void An_empty_selection_is_a_meaningful_answer_and_not_a_mistake()
    {
        // "Nothing was selected" is what FS-03 §4.3 resolves to for a workbook with no print
        // content, and §4.9 makes that `skipped` — nothing is missing that was asked for, and
        // the run ends with 0.
        var builder = new ReportBuilder(GuardedRun.Messages);

        UnrenderedSheets.Report(
            [Sheet("Macro4", 0, SheetKind.MacroSheet), Sheet("Dialog", 1, SheetKind.DialogSheet)],
            new HashSet<int>(),
            builder);

        CompatibilityReport report = GraphRun.Seal(builder);
        report.Warnings.Count.ShouldBe(2);
        report.Features.ShouldAllBe(entry => entry.Status == FeatureStatus.Skipped);
        report.Result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Two_selected_sheets_of_one_kind_aggregate_into_one_entry()
    {
        var builder = new ReportBuilder(GuardedRun.Messages);

        UnrenderedSheets.Report(
            [Sheet("Dialog1", 0, SheetKind.DialogSheet), Sheet("Dialog2", 1, SheetKind.DialogSheet)],
            new HashSet<int> { 0, 1 },
            builder);

        FeatureEntry entry = GraphRun.Seal(builder).Features.ShouldHaveSingleItem();
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Sheet).ShouldBe(["Dialog1", "Dialog2"]);
    }

    [Fact]
    public void A_sheet_kind_word_is_stated_for_each_unrendered_kind()
    {
        // The vocabulary FS-01 never spells for W1024's {kind} hole, pinned so that changing one
        // of the two words is a deliberate act (FS-01 OPEN-26). A worksheet and a chartsheet have
        // none: W1024 never names a kind that is rendered.
        UnrenderedSheets.KindOf(SheetKind.DialogSheet).ShouldBe("dialog sheet");
        UnrenderedSheets.KindOf(SheetKind.MacroSheet).ShouldBe("macro sheet");
        UnrenderedSheets.KindOf(SheetKind.Worksheet).ShouldBeEmpty();
        UnrenderedSheets.KindOf(SheetKind.Chartsheet).ShouldBeEmpty();
    }

    [Fact]
    public void The_helper_refuses_a_null_argument()
    {
        var builder = new ReportBuilder(GuardedRun.Messages);

        Should.Throw<ArgumentNullException>(() => UnrenderedSheets.Report(null!, new HashSet<int>(), builder));
        Should.Throw<ArgumentNullException>(() => UnrenderedSheets.Report([], null!, builder));
        Should.Throw<ArgumentNullException>(() => UnrenderedSheets.Report([], new HashSet<int>(), null!));
    }

    private static Sheet Sheet(string name, int index, SheetKind kind) => new(
        index,
        SheetId: null,
        name,
        kind,
        SheetVisibility.Visible,
        RightToLeft: false,
        SheetFormat.Unspecified,
        Columns: [],
        Rows: [],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        SheetDetections.None,
        Drawings: []);
}
