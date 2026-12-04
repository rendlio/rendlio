using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfAboveAverage"/> — FS-04 §5.6 at the unit the fixture cannot reach: the six variants
/// as a truth table over a value that sits exactly on each boundary, and the <c>@stdDev</c> values
/// outside the range §5.6's parenthetical names.
/// </summary>
/// <remarks>
/// The fixture <c>CF/above-average</c> owns the section's answers over a real workbook. What is
/// here is the boundary itself — a domain whose mean and sample standard deviation are exact, so
/// <c>&gt;</c> against <c>≥</c> is decided by the comparison and not by a rounding — and the
/// attribute values no dialog writes.
/// </remarks>
public sealed class CfAboveAverageTests
{
    /// <summary>The domain every row below is taken over: mean 10, sample standard deviation 4.</summary>
    /// <remarks>
    /// The fixture's own seventeen values in the fixture's own order — the mean, then symmetric
    /// pairs — because that order is what makes §4's Welford pass land on <c>10.0</c> exactly. The
    /// ascending spelling of the same multiset gives <c>10.000000000000002</c>, and every
    /// <c>@equalAverage</c> row here would then answer the same as its strict twin.
    /// </remarks>
    private static readonly double[] Domain =
        [10, 9, 11, 9, 11, 9, 11, 9, 11, 7, 13, 7, 13, 5, 15, 1, 19];

    [Fact]
    public void The_domain_this_class_asserts_over_has_an_exact_mean_and_deviation()
    {
        // Stated first, because every expectation below is a comparison against these two numbers
        // and a domain that drifted would make the rows pass or fail for a reason no row names.
        CfRangeStatistics statistics = Statistics(Domain);

        statistics.Count.ShouldBe(17);
        statistics.Mean.ShouldBe(10d);
        statistics.StandardDeviation.ShouldBe(4d);
    }

    [Theory]

    // §5.6 without @stdDev, at the mean itself — the one value the four variants disagree about.
    [InlineData(10d, true, false, false)]
    [InlineData(10d, true, true, true)]
    [InlineData(10d, false, false, false)]
    [InlineData(10d, false, true, true)]

    // And on either side of it, where @equalAverage changes nothing.
    [InlineData(11d, true, false, true)]
    [InlineData(11d, true, true, true)]
    [InlineData(11d, false, false, false)]
    [InlineData(11d, false, true, false)]
    [InlineData(9d, true, false, false)]
    [InlineData(9d, true, true, false)]
    [InlineData(9d, false, false, true)]
    [InlineData(9d, false, true, true)]
    public void The_plain_branch_is_the_four_variants_of_one_comparison(
        double value,
        bool above,
        bool equal,
        bool expected) =>
        Matches(value, above, equal, stdDev: null).ShouldBe(expected);

    [Theory]

    // m + s×4 for s = 1, 2, 3 is 14, 18 and 22 — asserted AT each threshold, where the strict `>`
    // decides, and just past it.
    [InlineData(14d, 1, false)]
    [InlineData(15d, 1, true)]
    [InlineData(18d, 2, false)]
    [InlineData(19d, 2, true)]
    [InlineData(22d, 3, false)]
    [InlineData(23d, 3, true)]
    public void The_stdDev_branch_is_strictly_above_m_plus_s_deviations(
        double value,
        int deviations,
        bool expected) =>
        Matches(value, above: true, equal: false, deviations).ShouldBe(expected);

    [Theory]
    [InlineData(6d, 1, false)]
    [InlineData(5d, 1, true)]
    [InlineData(2d, 2, false)]
    [InlineData(1d, 2, true)]
    [InlineData(-2d, 3, false)]
    [InlineData(-3d, 3, true)]
    public void The_stdDev_branch_is_strictly_below_m_minus_s_deviations(
        double value,
        int deviations,
        bool expected) =>
        Matches(value, above: false, equal: false, deviations).ShouldBe(expected);

    [Fact]
    public void An_equalAverage_beside_a_stdDev_changes_no_answer_at_any_value()
    {
        // §5.6: "@equalAverage is IGNORED when stdDev is present". Asserted as the property over
        // every threshold and every side — including AT the threshold, which is the only value a
        // widened comparison would move and the one an assertion over the fixture's column cannot
        // reach, because no cell of it holds 14, 18, 6 or 2.
        foreach (int deviations in new[] { 1, 2, 3 })
        {
            foreach (double value in new[] { -3d, -2d, 1d, 2d, 5d, 6d, 10d, 14d, 15d, 18d, 19d, 22d, 23d })
            {
                foreach (bool above in new[] { true, false })
                {
                    Matches(value, above, equal: true, deviations)
                        .ShouldBe(
                            Matches(value, above, equal: false, deviations),
                            $"s={deviations} v={value} above={above}");
                }
            }
        }
    }

    [Theory]

    // FS-04 OPEN-27: §5.6's branch is "@stdDev present" and its arithmetic is total in s, so a
    // value outside the (1–3) its parenthetical names is computed rather than refused or dropped
    // to the plain branch. s = 0 collapses the threshold onto the mean — and is still NOT the
    // plain branch, because @equalAverage stays ignored.
    [InlineData(0, 10d, false)]
    [InlineData(0, 11d, true)]
    [InlineData(4, 25d, false)]
    [InlineData(4, 27d, true)]
    [InlineData(1000, 4010d, false)]
    [InlineData(1000, 4011d, true)]
    public void A_stdDev_outside_one_to_three_is_computed_as_the_section_states_it(
        int deviations,
        double value,
        bool expected)
    {
        Matches(value, above: true, equal: false, deviations).ShouldBe(expected);

        // The half that separates s = 0 from "no @stdDev at all": with the attribute present,
        // @equalAverage cannot widen the comparison, so the cell holding the mean stays out.
        Matches(value, above: true, equal: true, deviations).ShouldBe(expected);
    }

    [Fact]
    public void A_domain_of_one_number_leaves_the_deviation_undefined_and_matches_nothing()
    {
        // §4: "undefined for n<2 → rule matches nothing", inherited by §5.6. The plain branch over
        // the SAME domain is the control: the mean of one number is that number, so a rule with no
        // @stdDev still matches it — which is what makes the first assertion a statement about the
        // standard deviation rather than about the domain.
        Statistics([42]).StandardDeviation.ShouldBeNull();

        foreach (int deviations in new[] { 1, 2, 3 })
        {
            Matches(42, above: true, equal: true, deviations, [42]).ShouldBeFalse($"s={deviations}");
            Matches(42, above: false, equal: true, deviations, [42]).ShouldBeFalse($"s={deviations}");
        }

        Matches(42, above: true, equal: true, stdDev: null, [42]).ShouldBeTrue();
    }

    [Fact]
    public void An_undefined_deviation_matches_nothing_at_a_value_the_mean_would_have_answered_for()
    {
        // "undefined for n<2 → rule matches nothing" is unconditional in the value, and the row
        // above cannot say so: over the domain [42] it probes 42, where the section's answer (there
        // is no threshold, so nothing matches) and the one alternative reading — falling through to
        // the plain branch — are both false, because 42 > 42 and 42 < 42 are. A value off the mean
        // separates them, and it is the separation §5.6's own text turns on: a rule stating a
        // @stdDev that silently answered as though it had stated none would render a rule the file
        // did not write. Reachable at this seam because §3 hands a merged region its ANCHOR's
        // value, which the rule's own union need not hold.
        Statistics([42]).StandardDeviation.ShouldBeNull();

        foreach (int deviations in new[] { 1, 2, 3 })
        {
            Matches(50, above: true, equal: false, deviations, [42]).ShouldBeFalse($"s={deviations}");
            Matches(50, above: true, equal: true, deviations, [42]).ShouldBeFalse($"s={deviations}");
            Matches(30, above: false, equal: false, deviations, [42]).ShouldBeFalse($"s={deviations}");
            Matches(30, above: false, equal: true, deviations, [42]).ShouldBeFalse($"s={deviations}");
        }

        // The control, and the whole reason the four rows above are about the deviation: with no
        // @stdDev stated, the second branch answers for exactly those two values off the mean.
        Matches(50, above: true, equal: false, stdDev: null, [42]).ShouldBeTrue();
        Matches(30, above: false, equal: false, stdDev: null, [42]).ShouldBeTrue();
    }

    [Fact]
    public void A_domain_of_no_number_leaves_the_mean_undefined_and_every_variant_vacuous()
    {
        // n = 0. Unreachable from a cell inside the rule's own ranges, and answered rather than
        // asserted for the reason §5.5's own empty-domain arm gives.
        Statistics([]).Mean.ShouldBeNull();

        foreach (bool above in new[] { true, false })
        {
            foreach (bool equal in new[] { true, false })
            {
                Matches(1, above, equal, stdDev: null, []).ShouldBeFalse($"above={above} equal={equal}");
                Matches(1, above, equal, stdDev: 1, []).ShouldBeFalse($"above={above} equal={equal}");
            }
        }
    }

    [Fact]
    public void Non_numeric_cells_never_match_any_variant()
    {
        // §5.6's closing sentence, over every class FS-01 §4.3 admits. A boolean is the one worth
        // stating: TRUE would coerce to 1, which is below this domain's mean, so a matcher that
        // coerced would answer TRUE for the below-average variants and nothing else here moves.
        foreach (CellValue value in NonNumeric())
        {
            foreach (int? deviations in new int?[] { null, 1 })
            {
                CfAboveAverage.Matches(Compiled(RuleWith(above: true, equal: true, deviations), Domain), value)
                    .ShouldBeFalse(value.ToString());
                CfAboveAverage.Matches(Compiled(RuleWith(above: false, equal: true, deviations), Domain), value)
                    .ShouldBeFalse(value.ToString());
            }
        }
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () =>
            CfAboveAverage.Matches(null!, new CellValue.Number(1)));
        Should.Throw<ArgumentNullException>(static () => CfAboveAverage.Matches(
            Compiled(RuleWith(above: true, equal: false, stdDev: null), Domain),
            null!));
    }

    private static IEnumerable<CellValue> NonNumeric() =>
    [
        CellValue.Blank.Instance,
        new CellValue.Text(RichText.Plain("100")),
        new CellValue.Boolean(true),
        new CellValue.Boolean(false),
        new CellValue.Error(CellError.NA),
    ];

    private static bool Matches(double value, bool above, bool equal, int? stdDev, double[]? domain = null) =>
        CfAboveAverage.Matches(
            Compiled(RuleWith(above, equal, stdDev), domain ?? Domain),
            new CellValue.Number(value));

    private static CfRangeStatistics Statistics(double[] domain) => CfSheet.Over(
        CfSheet.OfColumn("A", domain),
        CfSheet.Range("A1", "A" + Math.Max(domain.Length, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>One rule with a §7 statistics slot over a column holding the given values.</summary>
    private static CfCompiledRule Compiled(CfRule rule, double[] domain) => new(
        rule,
        Dxf: null,
        Duplicates: null,
        Refused: false,
        new Lazy<CfRangeStatistics>(() => Statistics(domain)),
        Scale: null,
        new CfPreparedRule());

    private static CfRule RuleWith(bool above, bool equal, int? stdDev) => new(
        Priority: 1,
        Type: CfRuleType.AboveAverage,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        above,
        equal,
        stdDev,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);
}
