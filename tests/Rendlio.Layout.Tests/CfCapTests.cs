using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfCaps"/> itself: what §8's meters do to a sheet that is inside every cap, what they
/// report when one is passed, and the two cadences §8 states no rule for.
/// </summary>
/// <remarks>
/// The rules are <c>CF/text-rules</c>'s own, re-ranged and re-prioritised — the shape
/// <c>CfEvaluatorRuleShapeTests</c> and <c>CfStatisticsSlotTests</c> use, and for the same reason:
/// a spec built this way is one FS-01 actually produced. §5.2's four types are chosen because they
/// are the ones this front reports <c>rendered</c> from the rule's type alone, which is what makes
/// "reported by its type, then skipped" and "skipped instead of reported by its type" two
/// distinguishable outcomes rather than one.
/// </remarks>
public sealed class CfCapTests
{
    /// <summary>The two-cell range every block below is stated over.</summary>
    private static readonly CellRange Pair = new(new CellRef(1, 1), new CellRef(2, 1));

    [Fact]
    public void A_sheet_inside_every_cap_is_metered_and_never_skips_anything()
    {
        // The control the rest of this class needs: the meters run on every sheet, and a sheet
        // under the caps pays a count and nothing else. Without it "the rules were skipped" below
        // is consistent with a meter that skips everything.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(report, CfRun.Limits, Rules(3));

        evaluator.Evaluate(new CellRef(1, 1));
        evaluator.Evaluate(new CellRef(2, 1));

        evaluator.Caps.Tripped.ShouldBeFalse();
        evaluator.Caps.SkipFrom.ShouldBe(int.MaxValue);
        evaluator.Caps.Evaluations.ShouldBe(6);

        CompatibilityReport built = CfRun.Seal(report);
        built.Warnings.ShouldBeEmpty();
        Entry(built, Features.F_CF_TextMatch, FeatureStatus.Rendered).Count.ShouldBe(3);
        built.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Skipped);
    }

    [Fact]
    public void A_rule_cut_before_any_cell_is_reported_skipped_and_not_by_its_type()
    {
        // §8's rule-count cap fires at collection, so the rules past it are never looked at — and
        // FS-09 §3's `rendered` is "faithful per the FS rule for this feature", which this module
        // cannot claim for a rule it did not evaluate. Two rendered and one skipped, not three and
        // one: the count is what a report reader takes as the number of rules that ran.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(report, CfRun.Limits with { MaxCfRulesPerSheet = 2 }, Rules(3));

        evaluator.Caps.SkipFrom.ShouldBe(2);

        CompatibilityReport built = CfRun.Seal(report);
        Entry(built, Features.F_CF_TextMatch, FeatureStatus.Rendered).Count.ShouldBe(2);
        Entry(built, Features.F_CF_TextMatch, FeatureStatus.Skipped).Count.ShouldBe(1);
    }

    [Fact]
    public void A_rule_cut_mid_sheet_keeps_the_occurrence_its_type_already_earned()
    {
        // The half §8 states no cadence for, and FS-04 Open 29 records: a rule the evaluation
        // counter cuts has already been reported by its type, truthfully — it ran for the cells
        // before the breach. So it carries both entries, and the report says what happened rather
        // than choosing one of the two facts. Three rendered and two skipped over the same three
        // rules is the shape that would be impossible if either half were suppressed.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(report, CfRun.Limits with { MaxCfEvaluations = 4 }, Rules(3));

        // Three pairs, inside the cap of four.
        evaluator.Evaluate(new CellRef(1, 1));
        evaluator.Caps.Tripped.ShouldBeFalse();

        // The fourth pair is the cap and the fifth is past it, so the breach lands on rule 1.
        evaluator.Evaluate(new CellRef(2, 1));
        evaluator.Caps.SkipFrom.ShouldBe(1);

        CompatibilityReport built = CfRun.Seal(report);
        Entry(built, Features.F_CF_TextMatch, FeatureStatus.Rendered).Count.ShouldBe(3);
        Entry(built, Features.F_CF_TextMatch, FeatureStatus.Skipped).Count.ShouldBe(2);
    }

    [Fact]
    public void One_W2512_per_cap_however_many_times_it_is_passed()
    {
        // W2512's template is singular — "CF limit exceeded ({what}); remaining rules skipped" —
        // and the breach is a fact about the sheet, so a sheet whose budget runs out owes the
        // report one warning however many cells go on to find it spent. The cadence W2504 and
        // W2502 already use, one level up.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(report, CfRun.Limits with { MaxCfEvaluations = 1 }, Rules(3));

        for (int row = 1; row <= 2; row++)
        {
            evaluator.Evaluate(new CellRef(row, 1));
        }

        CfRun.Seal(report).Warnings
            .Count(static warning =>
                string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_skip_point_only_ever_falls()
    {
        // The state §8 keeps is one integer and passing a cap can only lower it — which is what
        // makes "remaining rules are skipped" monotone, and what stops a later cell re-admitting a
        // rule an earlier one took out. A meter that recomputed the skip point per cell would
        // reopen the sheet on the very next call.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(report, CfRun.Limits with { MaxCfEvaluations = 4 }, Rules(3));

        int previous = int.MaxValue;
        for (int row = 1; row <= 2; row++)
        {
            evaluator.Evaluate(new CellRef(row, 1));
            evaluator.Caps.SkipFrom.ShouldBeLessThanOrEqualTo(previous);
            previous = evaluator.Caps.SkipFrom;
        }

        previous.ShouldBe(1);
    }

    [Fact]
    public void A_skipped_rule_matches_nothing_and_claims_nothing()
    {
        // The consequence, read off an answer rather than off the report. The three rules are
        // `containsText` with an empty needle, which §5.2 matches against every cell including a
        // blank one — so all three match while the caps allow it, and none of them does after.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(report, CfRun.Limits with { MaxCfRulesPerSheet = 2 }, Matching(3));

        evaluator.Rules.Count.ShouldBe(3);
        evaluator.Candidates(new CellRef(1, 1)).Count.ShouldBe(3);
        evaluator.Evaluate(new CellRef(1, 1)).Matched.Count.ShouldBe(2);
    }

    [Fact]
    public void The_meter_refuses_an_index_that_is_not_a_rule_of_the_sheet()
    {
        // Both meters are addressed by position in §3 step 2's list, so an index outside it is a
        // caller bug rather than a cap decision — answering `true` would evaluate a rule that does
        // not exist and answering `false` would skip the sheet for no stated reason.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(report, CfRun.Limits, Rules(2));

        Should.Throw<ArgumentOutOfRangeException>(() => evaluator.Caps.MayEvaluate(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => evaluator.Caps.MayEvaluate(2));
        Should.Throw<ArgumentOutOfRangeException>(() => evaluator.Caps.MeterDomain(2));
    }

    [Fact]
    public void A_meter_is_bound_to_one_sheets_rules_once()
    {
        // The rule list is what both per-cell meters index into and what a breach reports over, so
        // rebinding would leave the memoised domain flags addressing the previous sheet's rules.
        var caps = new CfCaps(
            CfRun.Limits,
            new ReportBuilder(CfWarnings.Messages),
            "Sheet1",
            new CfDomain(CfRun.Of(CfFixtureNames.TextRules).Sheet));

        caps.Bind([]);
        Should.Throw<InvalidOperationException>(() => caps.Bind([]));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        CfDomain domain = new(CfRun.Of(CfFixtureNames.TextRules).Sheet);
        var report = new ReportBuilder(CfWarnings.Messages);

        Should.Throw<ArgumentNullException>(() => new CfCaps(null!, report, "Sheet1", domain));
        Should.Throw<ArgumentNullException>(() => new CfCaps(CfRun.Limits, null!, "Sheet1", domain));
        Should.Throw<ArgumentNullException>(() => new CfCaps(CfRun.Limits, report, null!, domain));
        Should.Throw<ArgumentNullException>(() => new CfCaps(CfRun.Limits, report, "Sheet1", null!));
        Should.Throw<ArgumentNullException>(
            () => new CfCaps(CfRun.Limits, report, "Sheet1", domain).Bind(null!));
    }

    [Fact]
    public void The_rule_cap_refuses_only_a_sheet_that_exceeds_it()
    {
        // §8 says "exceeding any cap", and the comparison is therefore strict: a sheet holding
        // exactly the cap converts whole. Both sides in one test because the boundary is the
        // subject — every other assertion in this file and in `CapFixtureTests` sits far to one
        // side of it (three rules against 65 536, or 65 537 against it), so a meter that fired one
        // rule early would pass all of them while refusing the one file a published cap has to
        // convert: a workbook sitting exactly on the limit.
        ResourceLimits cap = CfRun.Limits with { MaxCfRulesPerSheet = 2 };

        var kept = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator whole = Over(kept, cap, Rules(2));

        whole.Caps.Tripped.ShouldBeFalse();
        whole.Caps.SkipFrom.ShouldBe(int.MaxValue);

        CompatibilityReport report = CfRun.Seal(kept);
        report.Warnings.ShouldBeEmpty();
        report.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Skipped);

        // One rule more, against the same cap, is the other side of the same comparison.
        Over(new ReportBuilder(CfWarnings.Messages), cap, Rules(3)).Caps.SkipFrom.ShouldBe(2);
    }

    [Fact]
    public void The_statistics_domain_cap_refuses_only_a_rule_that_exceeds_it()
    {
        // The same boundary for the second meter, read off the model rather than assumed: whatever
        // `Pair` clips to against this sheet's used range, a cap of exactly that many cells lets the
        // rule run and a cap one cell smaller does not. `CapFixtureTests` measures 4 915 200 against
        // 4 000 000, which cannot tell a strict comparison from a loose one.
        CfEvaluator measured = Over(new ReportBuilder(CfWarnings.Messages), CfRun.Limits, Matching(1));
        long cells = measured.Domain.CellsFor(measured.Rules[0].Ranges);
        cells.ShouldBeGreaterThan(1);

        CfCaps exact = Swept(CfRun.Limits with { MaxCfStatsDomainCells = cells });
        exact.Tripped.ShouldBeFalse();

        // Not an evaluation either way, so the rule refused for its domain has spent nothing
        // against the third cap — which is what makes the two meters separable at the boundary.
        CfCaps over = Swept(CfRun.Limits with { MaxCfStatsDomainCells = cells - 1 });
        over.SkipFrom.ShouldBe(0);
        over.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void The_evaluation_cap_refuses_only_the_pair_that_exceeds_it()
    {
        // And the third. Three rules over one cell is three pairs: a budget of exactly three spends
        // them all and skips nothing, and a budget of two stops on the third — which is counted
        // either way, because the breaching pair is the one past the cap and W2512 quotes its
        // number.
        CfCaps exact = OneCell(CfRun.Limits with { MaxCfEvaluations = 3 });
        exact.Tripped.ShouldBeFalse();
        exact.Evaluations.ShouldBe(3);

        CfCaps over = OneCell(CfRun.Limits with { MaxCfEvaluations = 2 });
        over.SkipFrom.ShouldBe(2);
        over.Evaluations.ShouldBe(3);
    }

    [Fact]
    public void Two_caps_passed_on_one_sheet_are_two_warnings()
    {
        // The plural half of the cadence `One_W2512_per_cap_however_many_times_it_is_passed`
        // measures in the singular. `Trip` remembers which *kinds* it has already reported, so a
        // sheet that runs out of rules and then out of evaluations owes the report both facts: the
        // two breaches name different quantities and different `RENDLIO_MAX_CF_*` variables, and an
        // operator told only the first would raise a cap that changes nothing. A meter that
        // remembered "reported" as one flag would print one of them and pass every other test here.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(
            report,
            CfRun.Limits with { MaxCfRulesPerSheet = 2, MaxCfEvaluations = 1 },
            Rules(3));

        evaluator.Caps.SkipFrom.ShouldBe(2);
        evaluator.Evaluate(new CellRef(1, 1));
        evaluator.Caps.SkipFrom.ShouldBe(1);

        IReadOnlyList<string> raised =
        [
            .. CfRun.Seal(report).Warnings
                .Where(static warning =>
                    string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal))
                .Select(static warning => warning.Message),
        ];

        raised.Count.ShouldBe(2);
        raised.ShouldContain(static message =>
            message.Contains("RENDLIO_MAX_CF_RULES", StringComparison.Ordinal));
        raised.ShouldContain(static message =>
            message.Contains("RENDLIO_MAX_CF_EVALUATIONS", StringComparison.Ordinal));
    }

    [Fact]
    public void The_domain_meter_refuses_a_negative_index()
    {
        // The corner `The_meter_refuses_an_index_that_is_not_a_rule_of_the_sheet` leaves open: it
        // pins both meters' upper bound and only `MayEvaluate`'s lower one. Unguarded, this index
        // reaches the memo array and throws `IndexOutOfRangeException` — a different contract from
        // the one the sibling meter states for the same mistake.
        var report = new ReportBuilder(CfWarnings.Messages);
        Should.Throw<ArgumentOutOfRangeException>(
            () => Over(report, CfRun.Limits, Rules(2)).Caps.MeterDomain(-1));
    }

    /// <summary>Evaluates one cell of a one-rule sheet and hands back what §8's meters recorded.</summary>
    private static CfCaps Swept(ResourceLimits limits)
    {
        CfEvaluator evaluator = Over(new ReportBuilder(CfWarnings.Messages), limits, Matching(1));
        evaluator.Evaluate(new CellRef(1, 1));
        return evaluator.Caps;
    }

    /// <summary>Evaluates one cell of a three-rule sheet — three (rule × cell) pairs exactly.</summary>
    private static CfCaps OneCell(ResourceLimits limits)
    {
        CfEvaluator evaluator = Over(new ReportBuilder(CfWarnings.Messages), limits, Rules(3));
        evaluator.Evaluate(new CellRef(1, 1));
        return evaluator.Caps;
    }

    /// <summary>The first <paramref name="count"/> of §5.2's rules, over <see cref="Pair"/>.</summary>
    /// <remarks>
    /// Priorities are re-stated ascending so §3 step 2's sort leaves this order intact and "rule 1
    /// was the breach" names the rule this method put there.
    /// </remarks>
    private static CfRule[] Rules(int count) =>
    [
        .. CfRun.Of(CfFixtureNames.TextRules).Rules
            .Where(static rule => rule.Type == CfRuleType.ContainsText && rule.Text is not null)
            .Take(count)
            .Select((rule, at) => Needle(rule, "2024") with { Priority = at + 1, Ranges = [Pair], StopIfTrue = false }),
    ];

    /// <summary>The same rules with §5.2's empty needle, which matches every cell.</summary>
    private static CfRule[] Matching(int count) =>
        [.. Rules(count).Select(static rule => rule with
        {
            Type = CfRuleType.BeginsWith,
            Operands = [CfTestRules.Formula("LEFT(" + Pair.From.ToA1() + ",0)=\"\"")],
        })];

    /// <summary>The rule looking for a text in the first cell of <see cref="Pair"/>, as Excel writes it.</summary>
    private static CfRule Needle(CfRule rule, string text) => rule with
    {
        Operands = [CfTestRules.Formula("NOT(ISERROR(SEARCH(\"" + text + "\"," + Pair.From.ToA1() + ")))")],
    };

    private static CfEvaluator Over(ReportBuilder report, ResourceLimits limits, params CfRule[] rules) =>
        CfEvaluator.Create(
            CfRun.Of(CfFixtureNames.TextRules).Sheet with
            {
                ConditionalFormatting = [new CfBlock([Pair], rules, Pivot: false)],
                ConditionalFormattingExtensions = [],
            },
            CfRun.Of(CfFixtureNames.TextRules).Styles,
            report,
            CfRun.Context,
            limits);

    private static FeatureEntry Entry(CompatibilityReport report, string id, FeatureStatus status) =>
        report.Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();
}
