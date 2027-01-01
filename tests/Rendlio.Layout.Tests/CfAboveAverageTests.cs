using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfAboveAverage"/> — FS-04 §5.6 at the unit the fixture cannot reach: the six variants
/// as a truth table over a value that sits exactly on each boundary, and the <c>@stdDev</c> values
/// outside the range §5.6's parenthetical names.
/// </summary>
/// <remarks>
/// The fixture <c>CF/above-average</c> owns the section's answers over a real workbook. What is
/// here is the boundary itself — a domain whose mean and standard deviation are exact, so
/// <c>&gt;</c> against <c>≥</c> is decided by the comparison and not by a rounding — and the
/// attribute values no dialog writes.
/// </remarks>
public sealed class CfAboveAverageTests
{
    /// <summary>The domain every row below is taken over: mean 10, standard deviation 4.</summary>
    /// <remarks>
    /// The fixture's own symmetric pairs in the fixture's own order, without the mean before them —
    /// sixteen values with a sum of squares of 256 — because that order is what makes §4's Welford pass land on <c>10.0</c> exactly. The
    /// ascending spelling of the same multiset gives <c>10.000000000000002</c>, and every
    /// <c>@equalAverage</c> row here would then answer the same as its strict twin.
    /// </remarks>
    private static readonly double[] Domain =
        [9, 11, 9, 11, 9, 11, 9, 11, 7, 13, 7, 13, 5, 15, 1, 19];

    [Fact]
    public void The_domain_this_class_asserts_over_has_an_exact_mean_and_deviation()
    {
        // Stated first, because every expectation below is a comparison against these two numbers
        // and a domain that drifted would make the rows pass or fail for a reason no row names.
        CfRangeStatistics statistics = Statistics(Domain);

        statistics.Count.ShouldBe(16);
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

    // m + s×4 for s = 1, 2, 3 is 14, 18 and 22, and the bound itself is in: Excel marks the 7 of 2, 4,
    // 4, 4, 5, 5, 7, 9, whose mean is 5 and whose deviation is 2 (sheet AverageEdge of the probe).
    [InlineData(14d, 1, true)]
    [InlineData(13d, 1, false)]
    [InlineData(18d, 2, true)]
    [InlineData(17d, 2, false)]
    [InlineData(22d, 3, true)]
    [InlineData(21d, 3, false)]
    public void The_stdDev_branch_is_m_plus_s_deviations_and_above(
        double value,
        int deviations,
        bool expected) =>
        Matches(value, above: true, equal: false, deviations).ShouldBe(expected);

    [Theory]
    [InlineData(6d, 1, true)]
    [InlineData(7d, 1, false)]
    [InlineData(2d, 2, true)]
    [InlineData(3d, 2, false)]
    [InlineData(-2d, 3, true)]
    [InlineData(-1d, 3, false)]
    public void The_stdDev_branch_is_m_minus_s_deviations_and_below(
        double value,
        int deviations,
        bool expected) =>
        Matches(value, above: false, equal: false, deviations).ShouldBe(expected);

    [Fact]
    public void An_equalAverage_beside_a_stdDev_changes_no_answer_at_any_value()
    {
        // §5.6: "@equalAverage is IGNORED when stdDev is present", on both sides and at the bounds too.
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
    [InlineData(0, 10d, true)]
    [InlineData(0, 9d, false)]
    [InlineData(4, 26d, true)]
    [InlineData(4, 25d, false)]
    [InlineData(1000, 4010d, true)]
    [InlineData(1000, 4009d, false)]
    public void A_stdDev_outside_one_to_three_is_computed_as_the_section_states_it(
        int deviations,
        double value,
        bool expected)
    {
        Matches(value, above: true, equal: false, deviations).ShouldBe(expected);

        Matches(value, above: true, equal: true, deviations).ShouldBe(expected);
    }

    [Fact]
    public void One_number_is_on_both_bounds()
    {
        // Its deviation is zero, and Excel marks it on either side (sheet AverageFew).
        Statistics([42]).StandardDeviation.ShouldBe(0);

        foreach (bool above in new[] { true, false })
        {
            Matches(42, above, equal: false, stdDev: 1, [42]).ShouldBeTrue();
            Matches(42, above, equal: false, stdDev: null, [42]).ShouldBeFalse();
        }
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
                CfAboveAverage.Matches(Compiled(RuleWith(above: true, equal: true, deviations), Domain), value, Anywhere)
                    .ShouldBeFalse(value.ToString());
                CfAboveAverage.Matches(Compiled(RuleWith(above: false, equal: true, deviations), Domain), value, Anywhere)
                    .ShouldBeFalse(value.ToString());
            }
        }
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () =>
            CfAboveAverage.Matches(null!, new CellValue.Number(1), Anywhere));
        Should.Throw<ArgumentNullException>(static () => CfAboveAverage.Matches(
            Compiled(RuleWith(above: true, equal: false, stdDev: null), Domain),
            null!,
            Anywhere));
    }

    /// <summary>The cell's place, which only a rule of a pivot table asks for (<see cref="CfPivotGroupsTests"/>).</summary>
    private static CellRef Anywhere => new(1, 1);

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
            new CellValue.Number(value),
            Anywhere);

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
