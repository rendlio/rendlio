using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What the report owes for one <c>iconSet</c> rule, and how many times — FS-04 §5.10's two
/// whole-rule decisions where they meet §4's, in <c>CfRuleCollection.Collect</c>.
/// </summary>
/// <remarks>
/// <para><b>The gap this file closes.</b> <see cref="IconSetsAllFixtureTests"/> pins the cadence
/// over a workbook whose twenty-nine rules are each refused by at most one section, and
/// <see cref="CfCfvoRefusalTests.A_refused_icon_set_is_counted_against_its_own_feature"/> pins the
/// <em>status</em> a §4-refused icon rule reports under. Neither pins the <em>count</em>, and a
/// <see cref="FeatureEntry"/> aggregates by id and status — so a rule reported twice is a
/// <c>Count</c> of 2 behind an entry that still reads as the single item both of those assert.
/// That is the whole of what <c>Collect</c>'s <c>!refused</c> guard prevents, and with the guard
/// deleted the Layout suite stays green.</para>
/// <para><b>Two directions, and the second is the worse one.</b> A rule §4 refused that §5.10 would
/// also refuse is counted <c>unsupported</c> twice — one rule, two occurrences of a number a
/// consumer keys on. A rule §4 refused whose set and cfvo count are both fine is counted
/// <c>rendered</c>, which says a rule drew something when it was withheld before any cell was
/// looked at (FS-00 §7: the report is the contract, and a wrong entry is worse than a missing one).
/// </para>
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
    public void A_rule_both_sections_refuse_is_counted_once_and_not_once_per_section()
    {
        // §4 refuses the `percentile 101` outright (W2505), and the single cfvo it leaves behind is
        // also Open 32's shape against a three-icon set — so both sections have something to say
        // about one rule. `Collect` runs §5.10's tests only when §4 has not already refused, because
        // a rule that is not applied is not applied *once*: the count is what a consumer reads to
        // learn how many rules this engine declined, and one rule appearing as two is a wrong
        // answer to that question.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Icons(spec => spec with
        {
            Cfvos = [new Cfvo(CfvoType.Percentile, 101, Gte: true, Formula: null)],
        }));

        FeatureEntry entry = Occurrence(report, Features.F_CF_IconSet);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);

        // §4's is the more specific fact — it is about the very value objects a §5.10 walk would
        // read — so it is the one reported, and §5.10 stays silent rather than adding its own.
        //
        // Excluded by the section §5.10's detail names, never by that section's open-decision id.
        // The id moves: authored 25, this row has been renumbered by every sibling front that
        // reached `main` first, and an id left behind would name another front's row — a string §5.10
        // cannot write — so the assertion would pass whatever `Collect` did. Both §4 details cite
        // `FS-04 §4` (CfCfvo.MalformedDetail, CfCfvo.FormulaDetail), so the marker separates the
        // two sections and not merely their two sentences. The four citations that do carry the
        // number are pinned in
        // Fs04FixtureWiringTests.The_cfvo_count_rows_number_is_the_one_every_document_citing_it_prints;
        // this one deliberately carries none, and neither does this comment: a number written here
        // is pinned by nothing and goes stale on the next renumber, which is how it got here.
        entry.Detail.ShouldNotBeNull().ShouldNotContain("FS-04 §5.10", Case.Sensitive);
        Warnings(report, CfWarnings.MalformedCfvo).ShouldHaveSingleItem();
        Warnings(report, CfWarnings.UnknownIconSet).ShouldBeEmpty();

        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldBeNull();
    }

    [Fact]
    public void A_rule_section_4_refused_is_never_counted_rendered()
    {
        // The direction that matters more. This rule's set name and cfvo count are both fine — only
        // one threshold is malformed — so §5.10 has no refusal of its own and would report it
        // `rendered`, the status §5.10's applied arm hands out. But §4 already withheld it, and a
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
    public void An_unknown_set_leaves_the_icon_slot_to_a_well_formed_rule_below_it()
    {
        // FS-04 Open 32 and §5.10's W2508 sentence both say "not applied", and CfRuleCollection's
        // `Refused` doc spells out what that is stronger than: "it does not take §3 step 5's
        // one-bar/one-icon slot either, so a well-formed rule of the same kind below it still wins
        // the cell". Nothing pinned that for §5.10's two refusals — the fixture gives every rule a
        // row of its own precisely so glyph ids are not also asserting the claiming, and every
        // other test in this file states one rule — so a §5.10 refusal that reported correctly and
        // still held the slot would suppress the rule underneath with the whole suite green.
        (CompatibilityReport report, CfEvaluator evaluator) = Stack(
            Withheld(static spec => spec with { SetName = CfFixtureNames.UnknownIconSetName }),
            Applied());

        CfIconPlan plan = evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldNotBeNull();
        plan.Rule.Priority.ShouldBe(2);
        Selection(plan).ShouldBe(Alone());

        Statuses(report).ShouldBe([FeatureStatus.Rendered, FeatureStatus.Unsupported]);
        Warnings(report, CfWarnings.UnknownIconSet).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_cfvo_count_its_set_does_not_take_leaves_the_slot_the_same_way()
    {
        // The other half of the same sentence, and the one FS-04 Open 32 states in so many words:
        // the withheld rule "matches no cell, claims no facet and takes no §3 step 5 slot, so a
        // well-formed `iconSet` rule below it still wins the cell". Its cfvos are each well formed
        // — one of them is simply missing — so §4 has nothing to say and this is §5.10's refusal
        // alone.
        (CompatibilityReport report, CfEvaluator evaluator) = Stack(
            Withheld(static spec => spec with { Cfvos = [.. spec.Cfvos.SkipLast(1)] }),
            Applied());

        CfIconPlan plan = evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldNotBeNull();
        plan.Rule.Priority.ShouldBe(2);
        Selection(plan).ShouldBe(Alone());

        Statuses(report).ShouldBe([FeatureStatus.Rendered, FeatureStatus.Unsupported]);

        // Open 32's shape has no row in FS-04's Warning-codes table and inventing one is banned,
        // so the stack raises nothing at all — including W2508, which is the other refusal's.
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_withheld_rule_stating_stopIfTrue_truncates_nothing()
    {
        // The third clause of the same skip, and the one @stopIfTrue makes visible: §3 truncates
        // the matched list "after the first match with stopIfTrue", and a rule §5.10 withheld never
        // matches — so it cannot end the walk either. A refusal applied after the match instead of
        // before it would leave this rule matching, truncating, and drawing nothing.
        (_, CfEvaluator evaluator) = Stack(
            Withheld(static spec => spec with { SetName = CfFixtureNames.UnknownIconSetName }) with
            {
                StopIfTrue = true,
            },
            Applied());

        CfResolvedFacets facets = evaluator.Evaluate(A1.Parse("B2"));

        facets.Matched.Select(static rule => rule.Priority).ShouldBe([2]);
        facets.Icon.ShouldNotBeNull().Rule.Priority.ShouldBe(2);
    }

    [Fact]
    public void The_first_well_formed_rule_of_the_kind_still_wins_over_the_second()
    {
        // The control the three above need. Their subject is the *withheld* rule releasing the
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

    /// <summary>The same rule with its <c>iconSet</c> changed into one §5.10 will not apply.</summary>
    private static CfRule Withheld(Func<IconSetSpec, IconSetSpec> change) =>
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
