using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfCfvo"/> against FS-04 §4's cfvo table: what each of the eight types resolves to,
/// and which of the two codes a value object the section will not resolve is refused with.
/// </summary>
/// <remarks>
/// §4's list is eight arrows, and six of them read a statistic. The three sheets below are chosen
/// so the sign matrix <c>autoMin</c>/<c>autoMax</c> exist for is covered on all three of its cases —
/// data entirely above zero, entirely below it, and spanning it — because <c>min(0, min(V))</c> and
/// <c>min(V)</c> agree on one of the three and disagree on another.
/// </remarks>
public sealed class CfCfvoTests
{
    /// <summary>[10, 20, 30] — <c>min(V)</c> and <c>autoMin</c> disagree, <c>max</c> and <c>autoMax</c> agree.</summary>
    private static CfRangeStatistics Positive => Over(10, 20, 30);

    /// <summary>[−30, −20, −10] — the mirror: <c>autoMin</c> agrees, <c>autoMax</c> does not.</summary>
    private static CfRangeStatistics Negative => Over(-30, -20, -10);

    /// <summary>[−10, 5, 20] — zero is inside, so both auto forms agree with their plain ones.</summary>
    private static CfRangeStatistics Spanning => Over(-10, 5, 20);

    [Fact]
    public void Min_and_max_are_the_domains_own_min_and_max()
    {
        Resolve(CfvoType.Min, null, Positive).ShouldBe(10);
        Resolve(CfvoType.Max, null, Positive).ShouldBe(30);
        Resolve(CfvoType.Min, null, Negative).ShouldBe(-30);
        Resolve(CfvoType.Max, null, Negative).ShouldBe(-10);
    }

    [Fact]
    public void AutoMin_and_autoMax_pull_the_span_to_zero_from_whichever_side_it_is_on()
    {
        // §4: "autoMin→min(0, min(V)); autoMax→max(0, max(V))". Each of the three sheets fixes one
        // arm of the matrix, and the two that differ from the plain min/max are the evidence the
        // zero is really in the expression: all-positive data has autoMin 0 where min is 10, and
        // all-negative data has autoMax 0 where max is −10.
        Resolve(CfvoType.AutoMin, null, Positive).ShouldBe(0);
        Resolve(CfvoType.AutoMax, null, Positive).ShouldBe(30);

        Resolve(CfvoType.AutoMin, null, Negative).ShouldBe(-30);
        Resolve(CfvoType.AutoMax, null, Negative).ShouldBe(0);

        Resolve(CfvoType.AutoMin, null, Spanning).ShouldBe(-10);
        Resolve(CfvoType.AutoMax, null, Spanning).ShouldBe(20);
    }

    [Fact]
    public void Num_and_a_numeric_formula_are_the_literal_the_file_states()
    {
        // "num→literal @val (invariant double)" and "formula whose @val parses as a bare numeric
        // literal→that number". Neither reads the statistics, so a literal outside the data's own
        // range comes back untouched rather than clamped into it.
        Resolve(CfvoType.Num, 12.5, Positive).ShouldBe(12.5);
        Resolve(CfvoType.Num, -999, Positive).ShouldBe(-999);
        Resolve(CfvoType.Formula, 42, Positive).ShouldBe(42);
    }

    [Theory]
    [InlineData(0, 10)]      // min(V)
    [InlineData(50, 20)]     // 10 + 0.5 × 20
    [InlineData(100, 30)]    // max(V)
    [InlineData(25, 15)]     // 10 + 0.25 × 20
    public void Percent_interpolates_the_span_between_min_and_max(double percent, double expected)
    {
        // §4: "percent p→min(V) + p/100 × (max(V) − min(V))" over [10, 20, 30].
        Resolve(CfvoType.Percent, percent, Positive).ShouldNotBeNull().ShouldBe(expected, 1e-12);
    }

    [Fact]
    public void A_percent_outside_zero_to_a_hundred_extrapolates_rather_than_being_refused()
    {
        // The asymmetry with `percentile`, asserted so it reads as deliberate. §4's percent
        // expression is total — it interpolates the span and indexes nothing — so 150 gives
        // 10 + 1.5 × 20 = 40 and there is no silence to fill. `percentile` at 150 has no value
        // §4 defines, which is why that one is refused (OPEN-24) and this one is not.
        Resolve(CfvoType.Percent, 150, Positive).ShouldNotBeNull().ShouldBe(40, 1e-12);
        Resolve(CfvoType.Percent, -50, Positive).ShouldNotBeNull().ShouldBe(0, 1e-12);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(50, 20)]
    [InlineData(100, 30)]
    [InlineData(25, 15)]
    public void Percentile_resolves_through_section_4s_PERCENTILE_INC(double percentile, double expected)
    {
        // Over three evenly spaced values percentile and percent agree, which is what makes the
        // pair above and this one a check on the plumbing rather than on the arithmetic — the
        // arithmetic itself is CfStatisticsTests' subject, on data where the two differ.
        Resolve(CfvoType.Percentile, percentile, Positive).ShouldNotBeNull().ShouldBe(expected, 1e-12);
    }

    [Fact]
    public void Every_type_that_reads_a_statistic_resolves_to_nothing_over_an_empty_domain()
    {
        // min(V) and max(V) have no value when V is empty, so the four forms built on them have
        // none either. Not a silent failure: §5.8, §5.9 and §5.10 each apply only to a numeric
        // cell, and a numeric cell a rule covers is by construction inside its own domain — so a
        // rule whose thresholds are null formats no cell.
        CfRangeStatistics empty = CfSheet.Over(CfSheet.OfColumn("A"), "A1", "A9");

        Resolve(CfvoType.Min, null, empty).ShouldBeNull();
        Resolve(CfvoType.Max, null, empty).ShouldBeNull();
        Resolve(CfvoType.AutoMin, null, empty).ShouldBeNull();
        Resolve(CfvoType.AutoMax, null, empty).ShouldBeNull();
        Resolve(CfvoType.Percent, 50, empty).ShouldBeNull();
        Resolve(CfvoType.Percentile, 50, empty).ShouldBeNull();

        // The two that state their own number still answer, because neither reads V.
        Resolve(CfvoType.Num, 3, empty).ShouldBe(3);
        Resolve(CfvoType.Formula, 3, empty).ShouldBe(3);
    }

    [Theory]
    [InlineData(CfvoType.Num)]
    [InlineData(CfvoType.Formula)]
    [InlineData(CfvoType.Percent)]
    [InlineData(CfvoType.Percentile)]
    public void A_cfvo_section_4_refused_resolves_to_nothing_rather_than_to_a_number(CfvoType type)
    {
        // The other half of the sentence Resolve's own remarks state: a refused cfvo resolves to
        // null, and the guard against acting on it is the caller's — the rule is not applied at
        // all. What must not happen is this method filling the hole itself.
        //
        // The domain is deliberately non-empty, which is what makes the null evidence about the
        // absent @val rather than about V: over [10, 20, 30] a `percent` reading the missing value
        // as zero answers 10 and a `num` answers 0 — plausible numbers, and a threshold a colour
        // scale would paint from while the report says the rule was not applied. The refusal
        // assertion is the control: it is what makes these four the types whose null @val §4
        // refuses, as against the four above whose null is the shape of the element.
        CfCfvo.Refusal(new Cfvo(type, null, true, null), 1).ShouldNotBeNull();

        Resolve(type, null, Positive).ShouldBeNull();
    }

    [Theory]
    [InlineData(CfvoType.Min)]
    [InlineData(CfvoType.Max)]
    [InlineData(CfvoType.AutoMin)]
    [InlineData(CfvoType.AutoMax)]
    public void The_four_types_that_take_no_val_are_not_refused_for_stating_none(CfvoType type)
    {
        // FS-04 §2: "Val=null for min/max/autoMin/autoMax". Their null is the shape of the element
        // rather than a fault in it, so reading "no number" as "malformed" would refuse every
        // ordinary two-colour scale in every workbook.
        CfCfvo.Refusal(new Cfvo(type, null, true, null), 1).ShouldBeNull();
    }

    [Fact]
    public void A_formula_cfvo_that_states_no_number_is_the_W2501_case()
    {
        // §4: "formula whose @val parses as a bare numeric literal→that number, otherwise the WHOLE
        // rule is unsupported (W2501)". FS-01's parse has already applied §5.1's number production,
        // so a null here IS "otherwise" — nothing re-reads the attribute text, and there is none
        // left to re-read.
        CfCfvoRefusal refusal = CfCfvo.Refusal(new Cfvo(CfvoType.Formula, null, true, null), 2)
            .ShouldNotBeNull();

        refusal.Code.ShouldBe(CfWarnings.OperandNotLiteralOrCellRef);
        refusal.MessageArgument.ShouldBe("cfvo 2 (formula)");
    }

    [Theory]
    [InlineData(CfvoType.Num, "num")]
    [InlineData(CfvoType.Percent, "percent")]
    [InlineData(CfvoType.Percentile, "percentile")]
    public void A_num_percent_or_percentile_that_states_no_number_is_the_W2505_case(
        CfvoType type,
        string spelling)
    {
        // The other side of §4's split: "Missing/non-numeric @val where required → W2505, rule not
        // applied". Same null on the record, a different code — which is why the mapping is by type
        // rather than by the null.
        CfCfvoRefusal refusal = CfCfvo.Refusal(new Cfvo(type, null, true, null), 1).ShouldNotBeNull();

        refusal.Code.ShouldBe(CfWarnings.MalformedCfvo);
        refusal.MessageArgument.ShouldBe($"cfvo 1 ({spelling}) states no numeric @val");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    [InlineData(150)]
    public void A_percentile_outside_zero_to_a_hundred_is_refused_with_the_value_it_states(double value)
    {
        // FS-04 OPEN-24's documented fallback. §4's percentile(V, p) indexes the sorted values, and
        // outside 0–100 the index it computes is off the array — so the file states a threshold §4
        // gives no meaning to, and the rule is not applied rather than the value being clamped into
        // range behind the operator's back.
        CfCfvoRefusal refusal = CfCfvo.Refusal(new Cfvo(CfvoType.Percentile, value, true, null), 3)
            .ShouldNotBeNull();

        refusal.Code.ShouldBe(CfWarnings.MalformedCfvo);
        refusal.MessageArgument.ShouldContain("cfvo 3 (percentile)");
        refusal.MessageArgument.ShouldContain("outside 0-100");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void A_percentile_at_either_end_of_the_range_is_accepted(double value)
    {
        // The bounds are inclusive: §4's r = p/100 × (n−1) is 0 at p = 0 and n−1 at p = 100, both
        // of which land on a value of the array. A refusal that used `< 0 || >= 100` would refuse
        // the commonest three-colour scale's top threshold.
        CfCfvo.Refusal(new Cfvo(CfvoType.Percentile, value, true, null), 1).ShouldBeNull();
    }

    [Fact]
    public void The_cfvos_of_a_rule_are_the_ones_its_own_kind_states_in_document_order()
    {
        // §5.8 and §5.10 read their cfvos positionally and §5.9's two are the bar's min and max, so
        // the order is part of the answer — and a rule of any other type states none at all, which
        // is what keeps §4's refusal off the fourteen types that have no threshold to malform.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        CfRule scale = run.Rules.First(static rule => rule.Type == CfRuleType.ColorScale);
        CfCfvo.Of(scale).Select(static cfvo => cfvo.Type).ShouldBe([CfvoType.Min, CfvoType.Max]);

        CfRule bar = run.Rules.First(static rule => rule.Type == CfRuleType.DataBar);
        CfCfvo.Of(bar).ShouldBe([bar.DataBar.ShouldNotBeNull().Min, bar.DataBar.Max]);

        CfRule icons = run.Rules.First(static rule => rule.Type == CfRuleType.IconSet);
        CfCfvo.Of(icons).Count.ShouldBe(3);

        CfRule blanks = run.Rules.First(static rule => rule.Type == CfRuleType.NotContainsBlanks);
        CfCfvo.Of(blanks).ShouldBeEmpty();
    }

    [Fact]
    public void A_visual_rule_whose_own_element_is_absent_states_no_cfvo()
    {
        // A `cfRule type="dataBar"` with no <dataBar> child reaches the evaluator (FS-01's reader
        // drops only an incomplete one), and it has nothing to resolve — so it must not be read as
        // a rule whose thresholds are missing, which would refuse it with a warning about a value
        // object it never declared.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule bar = run.Rules.First(static rule => rule.Type == CfRuleType.DataBar);

        CfCfvo.Of(bar with { DataBar = null }).ShouldBeEmpty();
        CfCfvo.Of(bar with { Type = CfRuleType.ColorScale, DataBar = null }).ShouldBeEmpty();
        CfCfvo.Of(bar with { Type = CfRuleType.IconSet, DataBar = null }).ShouldBeEmpty();
    }

    [Fact]
    public void The_two_lookups_refuse_the_arguments_they_cannot_answer_for()
    {
        Should.Throw<ArgumentNullException>(static () => CfCfvo.Of(null!));
        Should.Throw<ArgumentNullException>(static () => CfCfvo.Refusal(null!, 1));
        Should.Throw<ArgumentOutOfRangeException>(static () =>
            CfCfvo.Refusal(new Cfvo(CfvoType.Min, null, true, null), 0));
        Should.Throw<ArgumentNullException>(static () => CfCfvo.Resolve(null!, Positive));
        Should.Throw<ArgumentNullException>(static () =>
            CfCfvo.Resolve(new Cfvo(CfvoType.Min, null, true, null), null!));
    }

    private static CfRangeStatistics Over(params double[] values) =>
        CfSheet.Over(CfSheet.OfColumn("A", values), "A1", "A9");

    private static double? Resolve(CfvoType type, double? value, CfRangeStatistics statistics) =>
        CfCfvo.Resolve(new Cfvo(type, value, true, null), statistics);
}
