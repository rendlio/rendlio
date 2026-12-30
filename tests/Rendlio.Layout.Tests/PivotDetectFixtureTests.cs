using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/pivot-detect</c> — FS-04 §Scope's pivot row: "pivot-table conditional
/// formatting (@pivot=1) → detect → unsupported", with W2513 and <c>F-CF-pivot</c>.
/// </summary>
public sealed class PivotDetectFixtureTests
{
    [Fact]
    public void The_parse_hands_over_a_block_that_declares_itself_a_pivot_block()
    {
        // FS-01 carries @pivot and acts on it nowhere, so the flag being here is the precondition
        // for everything else in this class — and a fixture whose flag failed to survive the parse
        // would make every assertion below pass for the wrong reason.
        Run().Sheet.ConditionalFormatting.Select(static block => block.Pivot).ShouldBe([true, false]);
    }

    [Fact]
    public void The_pivot_blocks_rules_never_reach_the_sorted_list()
    {
        // §Scope: "rules skipped". The pivot block's two rules hold priorities 1 and 2, ahead of
        // the ordinary block's 3 — so a collector that kept them would put them at the head of this
        // list rather than leave it with one entry.
        Run().Rules.Select(static rule => (rule.Priority, rule.Type)).ShouldBe(
            [(3, CfRuleType.NotContainsBlanks)]);
    }

    [Fact]
    public void A_cell_the_pivot_block_covers_has_no_candidate_at_all()
    {
        CfRunResult run = Run();

        run.Evaluator.Candidates(A1.Parse("A2")).ShouldBeEmpty();
        run.At("A2").IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void The_ordinary_block_beside_it_is_untouched()
    {
        // The control. Skipping is per block, so a module that skipped the sheet — or that stopped
        // collecting at the first pivot block — passes every assertion above and fails this one.
        CfRunResult run = Run();

        run.MatchedPriorities("B2").ShouldBe([3]);
        run.ClaimedBy("B2").ShouldBe(
            [(CfFacet.Fill, 3), (CfFacet.FillPattern, 3), (CfFacet.FillPatternColor, 3), (CfFacet.BorderLeft, 3)]);
    }

    [Fact]
    public void Each_skipped_rule_is_reported_unsupported_against_its_registered_feature()
    {
        FeatureEntry entry = Run().Feature(Features.F_CF_Pivot, FeatureStatus.Unsupported);

        entry.Count.ShouldBe(2);
        entry.Detail.ShouldBe(CfRuleCollection.PivotDetail);
        entry.Locations.ShouldAllBe(location =>
            location == ReportLocation.ForCell(CfFixtureNames.PivotDetectSheet, "A1:A3"));
    }

    [Fact]
    public void W2513_is_raised_once_per_skipped_rule_with_FS_04s_own_wording()
    {
        // The template says "rule skipped", singular, so the count is the number of rules that did
        // not run — which is also what makes the feature's own count mean something.
        CfRunResult run = Run();

        run.Count(CfWarnings.PivotUnsupported).ShouldBe(2);
        run.Warnings
            .Where(static warning => string.Equals(warning.Code, CfWarnings.PivotUnsupported, StringComparison.Ordinal))
            .ShouldAllBe(warning =>
                warning.Severity == WarningSeverity.Warn
                && warning.Message == "Pivot-table CF not supported; rule skipped"
                && warning.Location == ReportLocation.ForCell(CfFixtureNames.PivotDetectSheet, "A1:A3"));
    }

    [Fact]
    public void Nothing_else_is_reported()
    {
        Run().Warnings.Select(static warning => warning.Code).Distinct().ShouldBe([CfWarnings.PivotUnsupported]);
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.PivotDetect);
}
