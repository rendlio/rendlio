using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/expression-detect</c> — FS-04 §5's disposition of <c>expression</c>:
/// "M1, evaluated through the external engine per §5.11 — rendered against F-CF-expression when it
/// ran, unsupported + W2502 once per rule when §5.11's preflight refused it". No evaluator is
/// integrated in this build, so the preflight refuses on its first listed cause and this fixture
/// asserts the second limb; the fixture's README states which change flips it.
/// </summary>
/// <remarks>
/// Gate G1's second criterion is pass/fail on this fixture (URS §2: the report must "correctly flag
/// 100% of deliberately-unsupported fixtures"), so the assertions below are the three halves of
/// that claim separately: the warning fires with FS-04's own wording, the feature is counted
/// against its registered id with a status, and the rule does not silently apply anything.
/// </remarks>
public sealed class ExpressionDetectFixtureTests
{
    [Fact]
    public void The_expression_rule_is_reported_unsupported_against_its_registered_feature()
    {
        FeatureEntry entry = Run().Feature(Features.F_CF_Expression, FeatureStatus.Unsupported);

        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(CfRuleCollection.ExpressionDetail);
        entry.Locations.ShouldBe([ReportLocation.ForCell(CfFixtureNames.ExpressionDetectSheet, "A1:A3")]);
    }

    [Fact]
    public void W2502_is_raised_once_with_FS_04s_own_wording()
    {
        // The wording moved with FS-04's amended row and the disposition did not: §5.11 gives W2502
        // a `{reason}` hole so the report says WHY a CF expression was not evaluated, and at this
        // milestone the reason is the first cause on FS-11 §2.7's preflight list — there is no
        // engine to hand the formula to. Still one warning, still `warn`, still located at the
        // rule's own range, and the feature is still `unsupported`.
        ReportWarning warning = Run().Warning(CfWarnings.ExpressionNeedsRecalc);

        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe(
            "CF expression not evaluated (" + CfRuleCollection.ExpressionUnevaluatedReason + "); rule not applied");
        warning.Location.ShouldBe(ReportLocation.ForCell(CfFixtureNames.ExpressionDetectSheet, "A1:A3"));
    }

    [Fact]
    public void The_rule_is_reported_even_though_it_covers_cells_no_page_may_render()
    {
        // The occurrence is recorded when the sheet's rules are collected, not when a cell matches,
        // because FS-00 §7 makes detection mandatory — "silence is a defect" — and a rule whose
        // range falls outside the printed area would otherwise never be looked at.
        CfRunResult run = Run();

        run.Rules.Select(static rule => (rule.Priority, rule.Type)).ShouldBe(
        [
            (1, CfRuleType.Expression),
            (2, CfRuleType.NotContainsBlanks),
        ]);
        run.At("A1").Matched.ShouldNotContain(static rule => rule.Type == CfRuleType.Expression);
    }

    [Fact]
    public void The_expression_rules_own_dxf_is_not_graded_rendered_beside_the_unsupported()
    {
        // Gate G1's criterion is about the report as a whole, and one rule may not appear in it
        // twice saying opposite things. This rule carries `dxfId=0`, and §6 grading it `rendered`
        // would vouch for a composition §7 never performs — at the same location as the
        // F-CF-expression `unsupported` above, on the same rule. What is left is the ordinary rule
        // at priority 2, whose dxf §7 really does compose.
        CfRunResult run = Run();

        run.Rules.Single(static rule => rule.Type == CfRuleType.Expression).DxfId.ShouldBe(0);
        run.Feature(Features.F_CF_Dxf, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.HasFeature(Features.F_CF_Dxf, FeatureStatus.Approximated).ShouldBeFalse();
    }

    [Fact]
    public void The_rule_applies_nothing_and_truncates_nothing()
    {
        // §5: "rule not applied". It sits at priority 1 with a dxf that claims font.bold and fill,
        // so a matcher that evaluated its formula would claim both before anything else could —
        // and it carries no stopIfTrue, but a rule that "matched" at priority 1 would still be in
        // the matched list. What is left is the ordinary rule at priority 2 and its two facets.
        CfRunResult run = Run();

        run.MatchedPriorities("A3").ShouldBe([2]);
        run.ClaimedBy("A3").ShouldBe([(CfFacet.FontItalic, 2), (CfFacet.FontColor, 2)]);
    }

    [Fact]
    public void The_expression_rules_operands_reached_the_model_and_were_not_read()
    {
        // FS-04 §2 parses `formula` children for every rule and §5 interprets them for none but
        // cellIs. The fixture's expression states one, so a matcher that had started reading
        // operands would have something to read — which is what makes "not applied" a claim about
        // this rule rather than about an empty one.
        CfRule expression = Run().Rules.Single(static rule => rule.Type == CfRuleType.Expression);

        expression.Operands.Select(static operand => operand.Str).ShouldBe(["$A1>1"]);
        expression.DxfId.ShouldBe(0);
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.ExpressionDetect);
}
