using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.9's W1024 rule reached the way the engine will reach it — from a workbook, through
/// the whole parse, rather than from a hand-built <see cref="ReportBuilder"/>.
/// <see cref="UnrenderedSheetsTests"/> pins the rule itself over all six kind × selected
/// combinations; these pin that the composition <see cref="WorksheetRun"/> calls "the stages an
/// engine runs back to back" actually contains the stage, and that the three kinds
/// <c>PARSE/workbook-sheets</c> declares are the ones it finds.
/// </summary>
/// <remarks>
/// The selection is stated outright, for the reason <see cref="UnrenderedSheetsTests"/> gives:
/// FS-10's <c>--sheets</c> default is resolved by FS-03 §4.3 and no part of this front knows it.
/// So these are the two answers that stage can hand back for this workbook — all three
/// non-worksheets in, and none of them — plus the run that never asks.
/// </remarks>
public sealed class UnrenderedSheetsFixtureTests
{
    /// <summary>The fixture's three sheets that carry no cell grid, by workbook index.</summary>
    private static readonly HashSet<int> NonWorksheets = [3, 4, 5];

    [Fact]
    public void A_run_with_no_selection_reports_no_unrendered_sheet_at_all()
    {
        // The default, and the baseline the two below move from: §4.9's reporter takes a resolved
        // print selection, so a run that resolves none does not call it. Pinned so that giving
        // WorksheetRun a default selection — which would silently re-verdict every fixture that
        // carries a chartsheet — has to be a deliberate act.
        WorksheetRunResult result = Run(selection: null);

        result.Has(ParseWarnings.SheetNotRendered).ShouldBeFalse();
        result.Count(ParseWarnings.UnknownPart).ShouldBe(3);
        result.ExitCode.ShouldBe(1);
        result.Status.ShouldBe(ReportStatus.Warnings);
    }

    [Fact]
    public void All_three_selected_kinds_are_unsupported_and_the_run_exits_2()
    {
        WorksheetRunResult result = Run(NonWorksheets);

        // One W1024 per sheet — the warning is unconditional on selection (§4.9's "when" column),
        // so the count is the same in both directions and only the statuses move.
        result.Count(ParseWarnings.SheetNotRendered).ShouldBe(3);

        // §4.9 names F-LAY-chartsheet for the chartsheet and no id for the other two, so those
        // take the feature that produced the sheet list (FS-01 OPEN-26). Aggregated per id, which
        // is why the dialog and macro sheets are one entry of two.
        result.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported)
            .Locations.Select(static location => location.Sheet).ShouldBe(["Chart"]);
        result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Unsupported)
            .Locations.Select(static location => location.Sheet).ShouldBe(["Dialog", "Macro4"]);

        // The point of driving this from a workbook: FS-01 §7 maps any `unsupported` occurrence
        // to `unsupported-content`, and until this stage was in the composition no fixture-driven
        // run could reach that exit code at all.
        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Fact]
    public void An_empty_selection_leaves_all_three_skipped_and_the_run_at_exit_1()
    {
        // What FS-03 §4.3 resolves to for a workbook with no print content: the three sheets are
        // still reported, because §4.9 says silence is a defect, but nothing was asked of them.
        WorksheetRunResult result = Run(new HashSet<int>());

        result.Count(ParseWarnings.SheetNotRendered).ShouldBe(3);
        result.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Skipped).Count.ShouldBe(1);
        result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Skipped).Count.ShouldBe(2);
        result.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported);
        result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_selection_naming_only_the_chartsheet_splits_the_three_statuses()
    {
        // The mixed case, which is the one a real `--sheets Chart` produces and the one a reporter
        // keyed on list position rather than on Sheet.Index would get wrong (FS-01 OPEN-20): the
        // fixture's non-worksheets sit at indices 3-5, not 0-2.
        WorksheetRunResult result = Run(new HashSet<int> { 3 });

        result.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported).Count.ShouldBe(1);
        result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Skipped)
            .Locations.Select(static location => location.Sheet).ShouldBe(["Dialog", "Macro4"]);
        result.HasFeature(Features.F_LAY_Chartsheet, FeatureStatus.Skipped).ShouldBeFalse();
        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void Every_selected_kind_names_its_own_sheet_and_its_own_word()
    {
        // W1024's two holes, filled from the model rather than from a literal: the fixture's own
        // names in workbook order, each beside the word its SheetKind takes.
        WorksheetRunResult result = Run(NonWorksheets);

        result.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, ParseWarnings.SheetNotRendered, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([
                $"Sheet 'Chart' ({UnrenderedSheets.KindOf(SheetKind.Chartsheet)}) not rendered.",
                $"Sheet 'Dialog' ({UnrenderedSheets.KindOf(SheetKind.DialogSheet)}) not rendered.",
                $"Sheet 'Macro4' ({UnrenderedSheets.KindOf(SheetKind.MacroSheet)}) not rendered.",
            ]);
    }

    [Fact]
    public void The_three_worksheets_are_never_reported_however_the_selection_falls()
    {
        // Whether an ordinary worksheet prints is FS-03's answer, reported through FS-09 §2's
        // sheets[] array. Selecting all six sheets must not turn the three worksheets — one
        // visible, one hidden, one veryHidden — into W1024s.
        WorksheetRunResult result = Run(new HashSet<int> { 0, 1, 2, 3, 4, 5 });

        result.Count(ParseWarnings.SheetNotRendered).ShouldBe(3);
        result.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, ParseWarnings.SheetNotRendered, StringComparison.Ordinal))
            .ShouldAllBe(warning => warning.Location!.Sheet != "Alpha");
    }

    [Fact]
    public void The_in_memory_overload_reaches_the_stage_the_same_way_the_file_one_does()
    {
        // Both entry points grew the parameter and only one of them is driven above, but the
        // container overload is the one every hostile-input and limits test builds a run from —
        // so it is the one a later edit is most likely to reach for. Same workbook, same
        // selection, same verdict, read through the other door.
        WorksheetRunResult result = WorksheetRun.Build(
            File.ReadAllBytes(RepoPaths.FixtureInput(ParseFixtures.WorkbookSheets)),
            printSelection: NonWorksheets);

        result.Count(ParseWarnings.SheetNotRendered).ShouldBe(3);
        result.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported).Count.ShouldBe(1);
        result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Unsupported).Count.ShouldBe(2);
        result.ExitCode.ShouldBe(2);
    }

    private static WorksheetRunResult Run(IReadOnlySet<int>? selection) =>
        WorksheetRun.BuildFile(
            RepoPaths.FixtureInput(ParseFixtures.WorkbookSheets),
            printSelection: selection);
}
