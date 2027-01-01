using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/pivot-detect</c> — FS-04 §Scope's pivot row: the rules of a block with <c>@pivot="1"</c> are drawn
/// as every other, and counted under <c>F-CF-pivot</c>.
/// </summary>
public sealed class PivotDetectFixtureTests
{
    [Fact]
    public void The_parse_hands_over_a_block_that_declares_itself_a_pivot_block()
    {
        Run().Sheet.ConditionalFormatting.Select(static block => block.Pivot).ShouldBe([true, false]);
    }

    [Fact]
    public void The_pivot_blocks_rules_are_in_the_sorted_list_with_those_of_every_other_block()
    {
        Run().Rules.Select(static rule => (rule.Priority, rule.Type)).ShouldBe(
        [
            (1, CfRuleType.NotContainsBlanks),
            (2, CfRuleType.ContainsBlanks),
            (3, CfRuleType.NotContainsBlanks),
        ]);
    }

    [Fact]
    public void A_cell_the_pivot_block_covers_has_what_its_rule_gives_and_the_cell_beside_it_what_the_other_does()
    {
        CfRunResult run = Run();

        run.MatchedPriorities("A2").ShouldBe([1]);
        run.ClaimedBy("A2").ShouldNotBeEmpty();
        run.MatchedPriorities("B2").ShouldBe([3]);
        run.ClaimedBy("B2").ShouldBe(
            [(CfFacet.Fill, 3), (CfFacet.FillPattern, 3), (CfFacet.FillPatternColor, 3), (CfFacet.BorderLeft, 3)]);
    }

    [Fact]
    public void Each_rule_of_the_pivot_block_is_one_occurrence_and_no_warning()
    {
        CfRunResult run = Run();
        FeatureEntry entry = run.Feature(Features.F_CF_Pivot, FeatureStatus.Rendered);

        entry.Count.ShouldBe(2);
        entry.Locations.ShouldAllBe(location =>
            location == ReportLocation.ForCell(CfFixtureNames.PivotDetectSheet, "A1:A3"));
        run.Warnings.ShouldBeEmpty();
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.PivotDetect);
}
