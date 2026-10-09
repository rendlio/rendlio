using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/merged-overlap</c> — FS-01 §4.7's two rules asserted against the
/// committed bytes: an overlapping merge dropped with W1020, and a merge outside the grid clipped
/// to it silently.
/// </summary>
public sealed class MergedOverlapFixtureTests
{
    [Fact]
    public void The_merges_that_survive_are_the_four_the_rule_accepts()
    {
        // The whole list in one assertion and in document order (§4.1's Merges is the order the
        // file wrote them), so a range landing in the wrong slot cannot pass by agreeing with a
        // per-merge expectation. Both clips are visible here: XFE → XFD, and row 1 048 580 →
        // 1 048 576.
        A1Text.Ranges(Sheet().Merges).ShouldBe([
            "A1:B2",
            "A10:XFD12",
            "A1048575:B1048576",
            "D5:D5",
        ]);
    }

    [Fact]
    public void The_overlapping_merges_are_dropped_with_W1020()
    {
        WorksheetRunResult run = Run();

        // §4.7: "A merge overlapping a previously accepted merge is dropped with W1020". Two of the
        // fixture's six overlap something already accepted, and each takes its own warning quoting
        // its own @ref — the file's spelling, not the clipped range's.
        run.Count(ParseWarnings.OverlappingMergedRange).ShouldBe(2);
        run.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, ParseWarnings.OverlappingMergedRange, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([
                $"Overlapping merged range {ParseFixtures.MergedOverlapOverlapping} dropped.",
                $"Overlapping merged range {ParseFixtures.MergedOverlapAfterClip} dropped.",
            ]);
    }

    [Fact]
    public void An_overlap_that_only_exists_after_the_clip_is_still_caught()
    {
        // XFD12:XFD13 overlaps A10:XFE12 only at XFD12 — a cell the second merge reaches only
        // because §4.7's clip pulled its right edge from column 16 385 back to XFD. So the clip has
        // to run before the overlap test, or the accepted set would end up holding two ranges that
        // share a cell, which is the state the rule exists to prevent.
        IReadOnlyList<CellRange> merges = Sheet().Merges;

        merges.Select(static merge => merge.To.Col1).ShouldAllBe(column => column <= CellRef.MaxColumn);
        A1Text.Ranges(merges).ShouldNotContain(ParseFixtures.MergedOverlapAfterClip);
    }

    [Fact]
    public void Clipping_a_merge_to_the_grid_is_silent()
    {
        WorksheetRunResult run = Run();

        // §4.7 says "merges are clipped to sheet limits (clip silently)" — the one deviation FS-01
        // asks for with no report entry of its own, and it asks in those words. So the two clipped
        // merges must not have produced a W1016 (§4.2's out-of-grid skip, which is what a reader
        // sharing one code path with the cell reader would emit) or any other warning beyond the
        // two W1020s the overlaps account for.
        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeFalse();
        run.Warnings.Select(static warning => warning.Code)
            .ShouldAllBe(code => code == ParseWarnings.OverlappingMergedRange);
    }

    [Fact]
    public void A_single_cell_ref_is_the_degenerate_range()
    {
        // ST_Ref admits a bare cell, and §4.7 gives no separate rule for one — the same reading
        // §4.6's `area` production gets for "$A$1", where a single cell is one of the rect forms.
        Sheet().Merges.ShouldContain(new CellRange(new CellRef(5, 4), new CellRef(5, 4)));
    }

    [Fact]
    public void The_dropped_merges_are_recorded_as_approximated_and_the_accepted_ones_as_rendered()
    {
        WorksheetRunResult run = Run();

        // FS-00 §3: the warning says what happened, and the feature occurrence is what a consumer
        // reading statuses rather than warning text sees. §7's status policy picks `approximated`
        // over `skipped`: the cells of a dropped merge still print, just not as one block.
        FeatureEntry dropped = run.Feature(Features.F_PARSE_MergedCells, FeatureStatus.Approximated);
        dropped.Count.ShouldBe(2);
        dropped.Detail.ShouldNotBeNullOrWhiteSpace();

        run.Feature(Features.F_PARSE_MergedCells, FeatureStatus.Rendered).Count.ShouldBe(4);
        run.HasFeature(Features.F_PARSE_MergedCells, FeatureStatus.Skipped).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_MergedCells, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    [Fact]
    public void The_fixture_exits_with_warnings()
    {
        WorksheetRunResult run = Run();

        // Exit 1, not 2: W1020 is a warn and the approximated occurrence resolves to the same
        // rung of FS-09 §4's ladder. Nothing here is unsupported content.
        run.Status.ShouldBe(ReportStatus.Warnings);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Reading_the_fixture_twice_yields_the_same_merges_and_the_same_report()
    {
        // FS-01 §7: parsing is a pure function of the input bytes. The overlap rule is the part
        // that could drift — it is order-dependent by construction — so the accepted list is
        // compared as text and the report through its canonical JSON.
        WorksheetRunResult first = Run();
        WorksheetRunResult second = Run();

        A1Text.Ranges(second.Only.Sheet.Merges).ShouldBe(A1Text.Ranges(first.Only.Sheet.Merges));
        CompatibilityReportSerializer.ToJson(second.Report)
            .ShouldBe(CompatibilityReportSerializer.ToJson(first.Report));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Reading_the_fixture_under_any_current_culture_changes_nothing(string culture)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)". §4.7's path is all string
        // work — an A1 token split on ':', column letters accumulated by character arithmetic, row
        // digits parsed — and each of those has a culture-sensitive spelling that compiles: tr-TR's
        // dotless i changes how a name compares under a culture-sensitive Equals, ar-SA can select
        // Arabic-Indic digits for a number written back out, and de-DE's separators reach anything
        // formatted without an explicit provider. The report is compared as well as the merges,
        // because the W1020 messages quote the file's own @ref.
        string invariant = Describe(Run());
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Describe(Run()).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static string Describe(WorksheetRunResult run) =>
        string.Join('\n', A1Text.Ranges(run.Only.Sheet.Merges))
        + "\n"
        + CompatibilityReportSerializer.ToJson(run.Report);

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.MergedOverlap));

    private static Sheet Sheet() => Run().Only.Sheet;

}
