using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfTop10"/> — FS-04 §5.5 at the unit the fixture cannot reach: the <c>k</c> arithmetic
/// at magnitudes no committed workbook can carry, and the domains a rule may be handed.
/// </summary>
/// <remarks>
/// The fixture <c>CF/top10-variants</c> owns the section's answers over a real workbook; what is
/// here is what a workbook cannot state — an <c>@rank</c> near <see cref="int.MaxValue"/>, a domain
/// of four million values, and the algebraic properties the two branches have to hold at every
/// <c>n</c> rather than at seven.
/// </remarks>
public sealed class CfTop10Tests
{
    [Theory]

    // The plain branch is @rank itself, unaltered — no default substituted for a stated zero, and
    // no clamp at either end (Open 5, resolved).
    [InlineData(0, false, 7, 0L)]
    [InlineData(3, false, 7, 3L)]
    [InlineData(100, false, 7, 100L)]

    // The percent branch: floor of n × rank / 100, raised to 1.
    [InlineData(0, true, 7, 1L)]
    [InlineData(10, true, 7, 1L)]
    [InlineData(80, true, 7, 5L)]
    [InlineData(50, true, 4, 2L)]
    [InlineData(100, true, 7, 7L)]
    [InlineData(150, true, 7, 10L)]

    // n = 0 on the percent branch: the product is 0 and max(1, ·) still lifts it. §5.5 states the
    // lift without an exception for an empty domain, and the matcher answers false on the numeric
    // test long before k is used.
    [InlineData(10, true, 0, 1L)]
    public void The_two_branches_compute_k_as_FS_04_5_5_states_them(
        int rank,
        bool percent,
        int count,
        long expected) =>
        CfTop10.Selected(rank, percent, count).ShouldBe(expected);

    [Fact]
    public void The_percent_branch_floors_rather_than_rounding_at_every_tenth_of_a_rank()
    {
        // The property behind the fixture's one measured row: over n = 10 the product is exactly
        // the rank, so every rank from 0 to 100 has a floor that a round-to-nearest or a ceiling
        // gets wrong somewhere. Written as a sweep because a single rank can only refute one
        // candidate rounding, and FS-04 Open 5's probe needed six columns for the same reason.
        for (int rank = 0; rank <= 100; rank++)
        {
            long expected = Math.Max(1, rank / 10);
            CfTop10.Selected(rank, percent: true, count: 10)
                .ShouldBe(expected, $"@rank={rank}");
        }
    }

    [Fact]
    public void A_rank_and_a_domain_that_would_overflow_an_int_still_compute()
    {
        // §8 caps a rule's domain at four million cells and FS-01's reader admits an @rank up to
        // int.MaxValue, so n × rank reaches 8.6e15 — three orders of magnitude past what an int
        // holds. In int arithmetic this wraps to a small or negative k and the rule matches the
        // wrong cells silently; the long product is exact at these magnitudes.
        const int Count = 4_000_000;

        CfTop10.Selected(int.MaxValue, percent: true, Count)
            .ShouldBe((long)Count * int.MaxValue / 100);
        CfTop10.Selected(int.MaxValue, percent: true, Count).ShouldBeGreaterThan(Count);
    }

    [Fact]
    public void The_integer_division_is_the_floor_the_section_asks_for()
    {
        // Both operands are non-negative — @rank is an xsd:unsignedInt and n a count — so C#'s
        // truncation toward zero IS floor, which is the only reason the expression may be written
        // without a Math.Floor. The check is here rather than in a comment because the equivalence
        // holds on that precondition alone.
        foreach (int count in new[] { 1, 3, 7, 999, 1_000_003 })
        {
            foreach (int rank in new[] { 1, 7, 33, 99, 101, 12_345 })
            {
                CfTop10.Selected(rank, percent: true, count).ShouldBe(
                    Math.Max(1, (long)Math.Floor((decimal)count * rank / 100)),
                    $"n={count} @rank={rank}");
            }
        }
    }

    [Theory]

    // §5.5's threshold and inclusion over `10 9 8 8 7 1 1`, at every k the section names.
    [InlineData(1, false, 10d, true)]
    [InlineData(1, false, 9d, false)]
    [InlineData(3, false, 8d, true)]
    [InlineData(3, false, 7d, false)]
    [InlineData(7, false, 1d, true)]
    [InlineData(8, false, 1d, true)]
    [InlineData(0, false, 1d, true)]

    // @bottom reverses the sort and the comparison, and nothing else.
    [InlineData(1, true, 1d, true)]
    [InlineData(1, true, 7d, false)]
    [InlineData(3, true, 7d, true)]
    [InlineData(3, true, 8d, false)]
    public void The_threshold_is_the_kth_element_and_ties_at_it_are_included(
        int rank,
        bool bottom,
        double value,
        bool expected) =>
        Matches(rank, percent: false, bottom, value).ShouldBe(expected);

    [Fact]
    public void Every_value_of_the_domain_matches_at_k_equal_to_n_and_beyond()
    {
        // "k ≥ n → all numeric cells match", asserted over the whole domain rather than at one
        // value: at k = n the general arm and this clause have to agree, and past n only the clause
        // can answer at all. The bottom direction is the same sentence read the other way.
        foreach (double value in Domain)
        {
            foreach (int rank in new[] { 7, 8, 4000 })
            {
                Matches(rank, percent: false, bottom: false, value).ShouldBeTrue($"@rank={rank} v={value}");
                Matches(rank, percent: false, bottom: true, value).ShouldBeTrue($"@rank={rank} v={value}");
            }
        }
    }

    [Fact]
    public void At_k_equal_to_n_the_clause_answers_and_not_the_threshold_below_it()
    {
        // "k ≥ n → all numeric cells match" is unconditional in the value, and the row above cannot
        // say so: it walks the domain, and over the domain's own values the general arm agrees with
        // the clause at k = n (the n-th descending element is the minimum, so every value is ≥ it;
        // the n-th ascending is the maximum, so every value is ≤ it). A value off the domain's span
        // is what separates them — under @bottom the general arm would compare 1000 against the
        // maximum 10 and refuse it, and §5.5 has the clause answer first. Reachable at this seam
        // because §3 hands a merged region its ANCHOR's value, which the rule's own union need not
        // hold.
        Matches(Domain.Length, percent: false, bottom: true, 1000d).ShouldBeTrue("v above max");
        Matches(Domain.Length, percent: false, bottom: false, -1000d).ShouldBeTrue("v below min");

        // Past n the clause is the only arm there is, at the same two values.
        Matches(Domain.Length + 1, percent: false, bottom: true, 1000d).ShouldBeTrue("k > n, v above max");
        Matches(Domain.Length + 1, percent: false, bottom: false, -1000d).ShouldBeTrue("k > n, v below min");
    }

    [Fact]
    public void Over_distinct_values_a_rank_of_k_selects_exactly_k_cells_from_either_end()
    {
        // A property the fixture's fixed columns cannot state, over a domain with no ties so that
        // "ties beyond k are included" cannot mask an off-by-one: at every k from 1 to n each
        // direction selects exactly k values, and the top k and the bottom n−k partition the
        // domain. Both halves are needed — a threshold index one too low still selects k+1 from one
        // end, and one too high selects k−1 — and the partition catches the slip that keeps the
        // count right while taking it from the wrong end.
        double[] distinct = [50, 40, 30, 20, 10];

        // 1 to n−1: at k = n the complementary rank is 0, which is Open 5's "matches everything"
        // clause rather than "the empty end" — that case is its own test above.
        for (int rank = 1; rank < distinct.Length; rank++)
        {
            double[] top = [.. distinct.Where(value =>
                Matches(rank, percent: false, bottom: false, value, distinct))];
            double[] bottom = [.. distinct.Where(value =>
                Matches(distinct.Length - rank, percent: false, bottom: true, value, distinct))];

            top.ShouldBe(distinct.Take(rank), $"top @rank={rank}");
            top.Concat(bottom).Order().ShouldBe(distinct.Order(), $"partition at @rank={rank}");
        }
    }

    [Fact]
    public void A_tie_at_the_threshold_widens_the_answer_past_k_and_only_there()
    {
        // The other side of the same property: over `10 9 8 8 7 1 1` a rank of 3 selects four
        // cells because the third and fourth values are equal, and a rank of 2 selects two because
        // they are not. So the widening is a fact about the data at the threshold rather than a
        // constant slack — a matcher that always took k+1 would answer three at @rank=2.
        Selected(rank: 2).ShouldBe([10, 9]);
        Selected(rank: 3).ShouldBe([10, 9, 8, 8]);
        Selected(rank: 4).ShouldBe([10, 9, 8, 8]);
        Selected(rank: 5).ShouldBe([10, 9, 8, 8, 7]);

        static double[] Selected(int rank) =>
            [.. Domain.Where(value => Matches(rank, percent: false, bottom: false, value))];
    }

    [Fact]
    public void A_domain_of_one_value_matches_that_value_at_every_rank()
    {
        // n = 1: k = 1 selects the single element and every larger k is the "k ≥ n" clause, so the
        // only cell in scope matches whatever the rule states. The degenerate case the fixture's
        // seven-value column cannot reach.
        foreach (int rank in new[] { 0, 1, 2, 100 })
        {
            Matches(rank, percent: false, bottom: false, 42, [42]).ShouldBeTrue($"@rank={rank}");
            Matches(rank, percent: true, bottom: true, 42, [42]).ShouldBeTrue($"@rank={rank}");
        }
    }

    [Fact]
    public void A_rule_stating_no_rank_matches_nothing_whatever_the_domain_holds()
    {
        // FS-04 OPEN-26's documented fallback. §5.5 defines k as @rank and gives it no default, and
        // FS-01's reader lands both an absent attribute and a malformed one here as null. The
        // refusal is reported once per rule by CfRuleCollection; what this asserts is that the
        // matcher declines rather than picking a k.
        foreach (double value in Domain)
        {
            Match(RuleWith(rank: null, percent: false, bottom: false), value)
                .ShouldBeFalse(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        CfTop10.RankOf(RuleWith(rank: null, percent: false, bottom: false)).ShouldBeNull();
        CfTop10.RankOf(RuleWith(rank: 0, percent: false, bottom: false)).ShouldBe(0);
    }

    [Fact]
    public void A_domain_holding_no_number_matches_nothing()
    {
        // Unreachable from a cell inside the rule's own ranges — a cell holding a cached value is
        // inside FS-01 §3's used range by construction, so §4's domain holds it — but answered
        // rather than asserted, because "the value is in the domain" is that section's invariant
        // and not §5.5's to enforce.
        Matches(1, percent: false, bottom: false, 1, []).ShouldBeFalse();
        Matches(0, percent: false, bottom: false, 1, []).ShouldBeFalse();
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () =>
            CfTop10.Matches(null!, new CellValue.Number(1), Anywhere));
        Should.Throw<ArgumentNullException>(static () =>
            CfTop10.Matches(Compiled(RuleWith(1, percent: false, bottom: false), Domain), null!, Anywhere));
        Should.Throw<ArgumentNullException>(static () => CfTop10.RankOf(null!));
    }

    /// <summary>The fixture's own seven values, which every threshold row above is taken over.</summary>
    private static readonly double[] Domain = [10, 9, 8, 8, 7, 1, 1];

    /// <summary>The cell's place, which only a rule of a pivot table asks for (<see cref="CfPivotGroupsTests"/>).</summary>
    private static CellRef Anywhere => new(1, 1);

    private static bool Matches(int rank, bool percent, bool bottom, double value, double[]? domain = null) =>
        Match(RuleWith(rank, percent, bottom), value, domain);

    private static bool Match(CfRule rule, double value, double[]? domain = null) =>
        CfTop10.Matches(Compiled(rule, domain ?? Domain), new CellValue.Number(value), Anywhere);

    /// <summary>One rule with a §7 statistics slot over a column holding the given values.</summary>
    private static CfCompiledRule Compiled(CfRule rule, double[] domain) => new(
        rule,
        Dxf: null,
        Duplicates: null,
        Refused: false,
        new Lazy<CfRangeStatistics>(() => CfSheet.Over(
            CfSheet.OfColumn("A", domain),
            CfSheet.Range("A1", "A" + Math.Max(domain.Length, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)))),
        Scale: null,
        new CfPreparedRule());

    private static CfRule RuleWith(int? rank, bool percent, bool bottom) => new(
        Priority: 1,
        Type: CfRuleType.Top10,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [],
        Operator: null,
        Text: null,
        TimePeriod: null,
        rank,
        percent,
        bottom,
        AboveAverage: true,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);
}
