using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.9's W1024 rule reached the way the engine will reach it — from a workbook, through
/// the whole parse, rather than from a hand-built <see cref="ReportBuilder"/>.
/// <see cref="UnrenderedSheetsTests"/> pins the rule itself over every kind × selected
/// combination; these pin that the composition <see cref="WorksheetRun"/> calls "the stages an
/// engine runs back to back" actually contains the stage, and that the two never-rendered kinds
/// <c>PARSE/workbook-sheets</c> declares are the ones it finds — and that its chartsheet, which
/// FS-03 §4.3 renders since RE-1941, is not.
/// </summary>
/// <remarks>
/// The selection is stated outright, for the reason <see cref="UnrenderedSheetsTests"/> gives:
/// FS-10's <c>--sheets</c> default is resolved by FS-03 §4.3 and no part of this front knows it.
/// So these are the answers that stage can hand back for this workbook — all three non-worksheets
/// in, none of them, the chartsheet alone — plus the run that never asks.
/// </remarks>
public sealed class UnrenderedSheetsFixtureTests
{
    /// <summary>The fixture's three sheets that carry no cell grid, by workbook index.</summary>
    private static readonly HashSet<int> NonWorksheets = [3, 4, 5];

    [Fact]
    public void A_run_with_no_selection_reports_no_unrendered_sheet_at_all()
    {
        // The default, and the baseline the others move from: §4.9's reporter takes a resolved print
        // selection, so a run that resolves none does not call it. Pinned so that giving WorksheetRun
        // a default selection — which would silently re-verdict every fixture that carries a dialog
        // or macro sheet — has to be a deliberate act.
        WorksheetRunResult result = Run(selection: null);

        result.Has(ParseWarnings.SheetNotRendered).ShouldBeFalse();
        result.Count(ParseWarnings.UnknownPart).ShouldBe(0);
        result.ExitCode.ShouldBe(0);
        result.Status.ShouldBe(ReportStatus.Success);
    }

    [Fact]
    public void Both_selected_never_rendered_kinds_are_unsupported_and_the_run_exits_2()
    {
        WorksheetRunResult result = Run(NonWorksheets);

        // One W1024 per dialog or macro sheet — the warning is unconditional on selection (§4.9's
        // "when" column), so the count is the same in every direction and only the statuses move.
        result.Count(ParseWarnings.SheetNotRendered).ShouldBe(2);

        // §4.9 names no id for either kind, so both take the feature that produced the sheet list
        // (FS-01 OPEN-26), aggregated into one entry of two. The chartsheet earns nothing here: its
        // occurrences are FS-03 §4.3's, recorded by the layout stage this composition does not run.
        result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Unsupported)
            .Locations.Select(static location => location.Sheet).ShouldBe(["Dialog", "Macro4"]);
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Chartsheet);

        // The point of driving this from a workbook: FS-01 §7 maps any `unsupported` occurrence
        // to `unsupported-content`, and until this stage was in the composition no fixture-driven
        // run could reach that exit code at all.
        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Fact]
    public void An_empty_selection_leaves_both_skipped_and_the_run_at_exit_0()
    {
        // The two sheets are still reported, because §4.9 says silence is a defect, but nothing was
        // asked of them.
        WorksheetRunResult result = Run(new HashSet<int>());

        result.Count(ParseWarnings.SheetNotRendered).ShouldBe(2);
        result.Warnings
            .Where(static one => string.Equals(one.Code, ParseWarnings.SheetNotRendered, StringComparison.Ordinal))
            .ShouldAllBe(static one => one.Severity == WarningSeverity.Info);
        result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Skipped).Count.ShouldBe(2);
        result.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported);
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Chartsheet);
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_selection_naming_only_the_chartsheet_leaves_the_two_unrendered_kinds_skipped()
    {
        // The case a real `--sheets Chart` produces, and the one a reporter keyed on list position
        // rather than on Sheet.Index would get wrong (FS-01 OPEN-20): the fixture's non-worksheets
        // sit at indices 3-5, not 0-2. The chartsheet itself is FS-03 §4.3's and earns nothing here.
        WorksheetRunResult result = Run(new HashSet<int> { 3 });

        result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Skipped)
            .Locations.Select(static location => location.Sheet).ShouldBe(["Dialog", "Macro4"]);
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Chartsheet);
        result.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported);
        result.ExitCode.ShouldBe(0);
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
                $"Sheet 'Dialog' ({UnrenderedSheets.KindOf(SheetKind.DialogSheet)}) not rendered.",
                $"Sheet 'Macro4' ({UnrenderedSheets.KindOf(SheetKind.MacroSheet)}) not rendered.",
            ]);
    }

    [Fact]
    public void Neither_the_worksheets_nor_the_chartsheet_are_reported_however_the_selection_falls()
    {
        // Whether a worksheet or a chartsheet prints is FS-03's answer, reported through FS-09 §2's
        // sheets[] array. Selecting all six sheets must not turn the three worksheets — one
        // visible, one hidden, one veryHidden — or the chartsheet into W1024s.
        WorksheetRunResult result = Run(new HashSet<int> { 0, 1, 2, 3, 4, 5 });

        result.Count(ParseWarnings.SheetNotRendered).ShouldBe(2);
        result.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, ParseWarnings.SheetNotRendered, StringComparison.Ordinal))
            .ShouldAllBe(warning => warning.Location!.Sheet != "Alpha" && warning.Location!.Sheet != "Chart");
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

        result.Count(ParseWarnings.SheetNotRendered).ShouldBe(2);
        result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Unsupported).Count.ShouldBe(2);
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Chartsheet);
        result.ExitCode.ShouldBe(2);
    }

    private static WorksheetRunResult Run(IReadOnlySet<int>? selection) =>
        WorksheetRun.BuildFile(
            RepoPaths.FixtureInput(ParseFixtures.WorkbookSheets),
            printSelection: selection);
}
