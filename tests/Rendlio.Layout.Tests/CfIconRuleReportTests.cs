using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What the report owes for one <c>iconSet</c> rule, and how many times — FS-04 §5.10's occurrence
/// where it meets §4's refusal, in <c>CfRuleCollection.Collect</c>.
/// </summary>
/// <remarks>
/// <para>A <see cref="FeatureEntry"/> aggregates by id and status, so a rule reported twice is a
/// <c>Count</c> of 2 behind an entry that still reads as one item. And a rule §4 refused whose set is
/// fine must not be counted <c>rendered</c>: that says a rule drew something when it was withheld before
/// any cell was looked at.</para>
/// <para>The rules are <c>CF/priority-stop</c>'s own with one member changed, the shape
/// <see cref="CfCfvoRefusalTests"/> uses and for the reason it gives: no committed workbook states a
/// malformed cfvo, and the four CF fixtures carry a measured Excel verdict pinned to their bytes.
/// </para>
/// </remarks>
public sealed class CfIconRuleReportTests
{
    /// <summary>B1:B3 of the fixture sheet, which holds the numbers 0, 5 and 10.</summary>
    private static readonly CellRange Column = new(new CellRef(1, 2), new CellRef(3, 2));

    [Fact]
    public void A_rule_section_4_refuses_is_counted_once_and_its_set_is_not_looked_at()
    {
        // §4 refuses the `percentile 101` outright (W2505). The name is one Excel does not know either,
        // which would be W2508 on a rule that is drawn.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Icons(spec => spec with
        {
            SetName = CfFixtureNames.UnknownIconSetName,
            Cfvos = [new Cfvo(CfvoType.Percentile, 101, Gte: true, Formula: null)],
        }));

        FeatureEntry entry = Occurrence(report, Features.F_CF_IconSet);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        Warnings(report, CfWarnings.MalformedCfvo).ShouldHaveSingleItem();
        Warnings(report, CfWarnings.UnknownIconSet).ShouldBeEmpty();

        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldBeNull();
    }

    [Fact]
    public void A_rule_section_4_refused_is_never_counted_rendered()
    {
        // The direction that matters more. This rule's set name is fine and one threshold is
        // malformed, so §5.10 on its own would report it `rendered`. But §4 already withheld it, and a
        // withheld rule draws nothing: `rendered` here would be the report claiming ink that no cell
        // receives, with the `unsupported` entry beside it saying the opposite about the same rule.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Icons(spec => spec with
        {
            Cfvos = [spec.Cfvos[0], new Cfvo(CfvoType.Num, null, Gte: true, Formula: null), spec.Cfvos[2]],
        }));

        Occurrences(report, Features.F_CF_IconSet)
            .Select(static entry => entry.Status)
            .ShouldBe([FeatureStatus.Unsupported]);

        Warnings(report, CfWarnings.MalformedCfvo).ShouldHaveSingleItem();
        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldBeNull();
    }

    [Fact]
    public void An_applied_rule_is_counted_rendered_exactly_once()
    {
        // The control both assertions above need: the same rule with nothing wrong with it is
        // reported, once, as rendered — so the two tests are about §4 having refused and not about
        // §5.10 having gone quiet. A `rendered` entry carries no detail (FS-09 §3).
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Icons(static spec => spec));

        FeatureEntry entry = Occurrence(report, Features.F_CF_IconSet);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBeNull();

        report.Warnings.ShouldBeEmpty();
        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldNotBeNull();
    }

    [Fact]
    public void A_rule_stating_no_iconSet_child_is_not_counted_at_all()
    {
        // §5.10 describes what an `iconSet` rule renders and never what an empty one reserves — FS-04
        // §1 has the parse drop a child it cannot read — so there is no set to look up, no count to
        // compare and nothing to record. An occurrence here would be the report naming a feature the
        // file states nothing about, which is the mirror of FS-00 §7's "silence is a defect": a rule
        // that reserved F-CF-icon-set would inflate the very count the tests above pin.
        (CompatibilityReport report, CfEvaluator evaluator) =
            Run(Rule(CfRuleType.IconSet) with { IconSet = null });

        Occurrences(report, Features.F_CF_IconSet).ShouldBeEmpty();
        report.Warnings.ShouldBeEmpty();
        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldBeNull();
    }

    [Fact]
    public void An_unknown_set_and_a_missing_threshold_are_rendered_as_Excel_draws_them()
    {
        // Both rules draw, so the first of them has the cell (§3 step 5). W2508 names the set the file
        // asked for; a threshold count is nobody's warning.
        (CompatibilityReport report, CfEvaluator evaluator) = Stack(
            Changed(static spec => spec with { SetName = CfFixtureNames.UnknownIconSetName }),
            Changed(static spec => spec with { Cfvos = [.. spec.Cfvos.SkipLast(1)] }));

        CfIconPlan plan = evaluator.Evaluate(A1.Parse("B3")).Icon.ShouldNotBeNull();
        plan.Rule.Priority.ShouldBe(1);
        plan.IconId.ShouldBe("circle-green");

        FeatureEntry entry = Occurrence(report, Features.F_CF_IconSet);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(2);
        report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(CfWarnings.UnknownIconSet);
    }

    [Fact]
    public void A_withheld_rule_leaves_the_slot_and_truncates_nothing()
    {
        // A rule §4 refuses matches no cell: it takes no §3 step 5 slot, so a well-formed `iconSet` rule
        // below it still wins the cell, and its @stopIfTrue ends no walk.
        (CompatibilityReport report, CfEvaluator evaluator) = Stack(
            Changed(static spec => spec with
            {
                Cfvos = [spec.Cfvos[0], new Cfvo(CfvoType.Num, null, Gte: true, Formula: null), spec.Cfvos[2]],
            }) with
            {
                StopIfTrue = true,
            },
            Applied());

        CfResolvedFacets facets = evaluator.Evaluate(A1.Parse("B2"));

        facets.Matched.Select(static rule => rule.Priority).ShouldBe([2]);
        CfIconPlan plan = facets.Icon.ShouldNotBeNull();
        plan.Rule.Priority.ShouldBe(2);
        Selection(plan).ShouldBe(Alone());
        Statuses(report).ShouldBe([FeatureStatus.Rendered, FeatureStatus.Unsupported]);
    }

    [Fact]
    public void The_first_well_formed_rule_of_the_kind_still_wins_over_the_second()
    {
        // The control the one above needs. Its subject is the *withheld* rule releasing the
        // slot, not the stack handing it to whichever rule comes last: §3 step 5's "the first
        // matching rule of each kind in priority order wins" is unchanged, so two rules with
        // nothing wrong with them leave the glyph with priority 1.
        (CompatibilityReport report, CfEvaluator evaluator) = Stack(Applied(), Applied());

        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldNotBeNull().Rule.Priority.ShouldBe(1);

        FeatureEntry entry = Occurrence(report, Features.F_CF_IconSet);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(2);
    }

    /// <summary>What §5.10 decided for B2 when the well-formed rule is the sheet's only one.</summary>
    /// <remarks>
    /// Read out of the engine rather than spelled as an id, so the tests above assert that the
    /// stack's answer is the lower rule's own answer whatever <c>CF/priority-stop</c>'s
    /// <c>@iconSet</c> comes to name. Projected rather than compared as a record for the reason
    /// <see cref="IconSetsAllFixtureTests.The_same_bytes_evaluate_to_the_same_answer_twice"/> gives:
    /// each <see cref="Stack"/> parses the fixture again, so the two plans hold different
    /// <see cref="IconSetSpec"/> objects whose <c>Cfvos</c> lists compare by reference and never
    /// equal.
    /// </remarks>
    private static (double Value, int Index, string IconId) Alone()
    {
        (_, CfEvaluator evaluator) = Stack(Applied());

        return Selection(evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldNotBeNull());
    }

    /// <summary>The three answers §5.10 owes one cell, without the objects around them.</summary>
    private static (double Value, int Index, string IconId) Selection(CfIconPlan plan) =>
        (plan.Value, plan.Index, plan.IconId);

    /// <summary>
    /// The fixture's <c>iconSet</c> rule with nothing wrong with it, and §3 step 4 out of play —
    /// <c>CF/priority-stop</c> is a workbook about <c>@stopIfTrue</c>, so a stack that did not say
    /// what it wanted would be asserting the fixture's answer to a different question.
    /// </summary>
    private static CfRule Applied() => Icons(static spec => spec) with { StopIfTrue = false };

    /// <summary>The same rule with its <c>iconSet</c> changed.</summary>
    private static CfRule Changed(Func<IconSetSpec, IconSetSpec> change) =>
        Icons(change) with { StopIfTrue = false };

    /// <summary>The statuses <c>F-CF-icon-set</c> is recorded under, in a stable order.</summary>
    private static IReadOnlyList<FeatureStatus> Statuses(CompatibilityReport report) =>
        [.. Occurrences(report, Features.F_CF_IconSet).Select(static entry => entry.Status).Order()];

    /// <summary>The fixture's <c>iconSet</c> rule with its spec put through <paramref name="change"/>.</summary>
    private static CfRule Icons(Func<IconSetSpec, IconSetSpec> change)
    {
        CfRule rule = Rule(CfRuleType.IconSet);

        return rule with { IconSet = change(rule.IconSet.ShouldNotBeNull()) };
    }

    private static CfRule Rule(CfRuleType type) =>
        CfRun.Of(CfFixtureNames.PriorityStop).Rules.First(rule => rule.Type == type);

    /// <summary>One rule over <see cref="Column"/>, with §3 steps 4 and 5 out of play.</summary>
    private static (CompatibilityReport Report, CfEvaluator Evaluator) Run(CfRule rule) =>
        Stack(rule with { StopIfTrue = false });

    /// <summary>
    /// The rules over <see cref="Column"/> at ascending priorities, so §3 step 5's one-icon slot is
    /// in play and the first of them is the one that would claim it.
    /// </summary>
    /// <param name="rules">The rules, highest priority first.</param>
    private static (CompatibilityReport Report, CfEvaluator Evaluator) Stack(params CfRule[] rules)
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        var report = new ReportBuilder(CfWarnings.Messages);

        CfRule[] placed =
            [.. rules.Select((rule, at) => rule with { Priority = at + 1, Ranges = [Column] })];

        var evaluator = CfEvaluator.Create(
            run.Sheet with { ConditionalFormatting = [new CfBlock([Column], placed, Pivot: false)] },
            run.Styles,
            report,
            CfRun.Context,
            CfRun.Limits);

        return (Seal(report), evaluator);
    }

    private static IReadOnlyList<ReportWarning> Warnings(CompatibilityReport report, string code) =>
        [.. report.Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))];

    private static FeatureEntry Occurrence(CompatibilityReport report, string featureId) =>
        Occurrences(report, featureId).ShouldHaveSingleItem();

    private static IReadOnlyList<FeatureEntry> Occurrences(CompatibilityReport report, string featureId) =>
        [.. report.Features.Where(entry => string.Equals(entry.Id, featureId, StringComparison.Ordinal))];

    private static CompatibilityReport Seal(ReportBuilder report) => report.Build(
        new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            new JsonObject(),
            ReportMode.Diagnose,
            PageCount: 0,
            new FormulaReport(0, 0, RecalcMode.Off, null),
            Timings.Zero,
            TerminalCondition.None));
}
