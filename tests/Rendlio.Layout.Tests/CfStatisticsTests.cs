using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfRangeStatistics"/> against FS-04 §4's definitions, at the unit.
/// </summary>
/// <remarks>
/// §4 states five things about a rule's numbers — which cells they come from, IEEE-754 min and max,
/// the arithmetic mean, the <b>sample</b> standard deviation with its <c>n&lt;2</c> hole, and
/// <c>PERCENTILE.INC</c> — plus, through §8, a domain size the caps child meters. Each is asserted
/// against values worked out by hand from the section's own formulae rather than against a second
/// implementation of them.
/// </remarks>
public sealed class CfStatisticsTests
{
    [Fact]
    public void The_values_are_the_numeric_cells_the_ranges_cover_and_nothing_else()
    {
        // §4: "using numeric cached values only (Text/Boolean/Error/Blank excluded)". Every class
        // §2 distinguishes sits inside the range here, so a walk that coerced any of them — a
        // boolean to 1, a blank to 0, an error's literal to a number — shows up in n and in the
        // mean at once. B2 is the control on the other axis: a number the range does not cover.
        Sheet sheet = CfSheet.Of(
            ("A1", new CellValue.Number(10)),
            ("A2", new CellValue.Text(RichText.Plain("20"))),
            ("A3", new CellValue.Boolean(true)),
            ("A4", new CellValue.Error(CellError.Div0)),
            ("A5", CellValue.Blank.Instance),
            ("A6", new CellValue.Number(30)),
            ("B2", new CellValue.Number(1000)));

        CfRangeStatistics statistics = CfSheet.Over(sheet, "A1", "A6");

        statistics.Count.ShouldBe(2);
        statistics.Min.ShouldBe(10);
        statistics.Max.ShouldBe(30);
        statistics.Mean.ShouldBe(20);
    }

    [Fact]
    public void A_domain_holding_no_number_has_no_min_max_mean_or_percentile()
    {
        // §4 defines min, max, mean and percentile over V. With V empty there is no value to
        // return, and the answer has to say so rather than be a zero a caller would compare
        // against — FS-04 §5.8's thresholds and §5.6's mean are both used in comparisons where a
        // silent 0 would match cells.
        CfRangeStatistics statistics = CfSheet.Over(
            CfSheet.Of(("A1", new CellValue.Text(RichText.Plain("x")))),
            "A1",
            "A9");

        statistics.Count.ShouldBe(0);
        statistics.Min.ShouldBeNull();
        statistics.Max.ShouldBeNull();
        statistics.Mean.ShouldBeNull();
        statistics.StandardDeviation.ShouldBeNull();
        statistics.Percentile(50).ShouldBeNull();
    }

    [Fact]
    public void The_standard_deviation_is_undefined_below_two_values()
    {
        // §4: "(sample; undefined for n<2 → rule matches nothing)". Undefined is a null, not a NaN
        // — §5.6's `v > m + s×stddev(V)` with a NaN threshold is false for every cell, which is the
        // same visible outcome reached without the caller ever being told the threshold is not a
        // number.
        CfSheet.Over(CfSheet.OfColumn("A"), "A1", "A9").StandardDeviation.ShouldBeNull();
        CfSheet.Over(CfSheet.OfColumn("A", 7), "A1", "A9").StandardDeviation.ShouldBeNull();
        CfSheet.Over(CfSheet.OfColumn("A", 7, 7), "A1", "A9").StandardDeviation.ShouldBe(0);
    }

    [Fact]
    public void The_standard_deviation_divides_by_n_minus_one_and_not_by_n()
    {
        // The sample/population distinction §4 spells out, on a pair chosen so the two answers are
        // far apart: Σ(v−mean)² is 2 over [2, 4], so the sample value is √(2/1) = √2 and the
        // population value would be √(2/2) = 1. A divisor of n gives exactly 1.0 here.
        CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A", 2, 4), "A1", "A9");

        statistics.StandardDeviation.ShouldNotBeNull().ShouldBe(Math.Sqrt(2), 1e-12);
        statistics.StandardDeviation.ShouldNotBeNull().ShouldBeGreaterThan(1.4);
    }

    [Fact]
    public void The_standard_deviation_matches_the_section_4_formula_worked_out_by_hand()
    {
        // [2,4,4,4,5,5,7,9]: mean 40/8 = 5, Σ(v−mean)² = 9+1+1+1+0+0+4+16 = 32, so §4's
        // sqrt(32/(8−1)). Welford is an algebraic rearrangement of that sum, not an approximation
        // of it, so the two agree to the last bits a tolerance of 1e−12 leaves.
        CfRangeStatistics statistics = CfSheet.Over(
            CfSheet.OfColumn("A", 2, 4, 4, 4, 5, 5, 7, 9),
            "A1",
            "A9");

        statistics.Mean.ShouldNotBeNull().ShouldBe(5);
        statistics.StandardDeviation.ShouldNotBeNull().ShouldBe(Math.Sqrt(32d / 7d), 1e-12);
    }

    [Fact]
    public void The_standard_deviation_of_a_domain_far_from_zero_is_still_section_4s_own_sum()
    {
        // §4 defines the deviation as sqrt(Σ(v−mean)²/(n−1)), and §8 asks only that the pass be
        // streaming — which the textbook single-pass rearrangement Σv² − (Σv)²/n also is, while being
        // a different computation in floating point. [1e9+4, 1e9+7, 1e9+13, 1e9+16] is where the two
        // part company: mean = 1e9+10, Σ(v−mean)² = 36+9+9+36 = 90, so §4's answer is sqrt(90/3).
        // The rearrangement subtracts two quantities near 4e18, where consecutive doubles are 512
        // apart — it cannot resolve 90 at all, and answers zero or a negative radicand, which is the
        // NaN this type's remarks say it never hands back.
        //
        // Every other deviation assertion in this class holds values of magnitude 9 or less, where
        // the two computations agree to the last bit, so this is the case that pins Compute's
        // Welford update to something more than its comment. Both the values and every Welford
        // intermediate over them are exact doubles — the running mean lands on 1e9+4, 1e9+5.5,
        // 1e9+8, 1e9+10 and the accumulator on 0, 4.5, 42, 90 — so the expectation is sqrt(30)
        // itself rather than a neighbourhood of it.
        CfRangeStatistics statistics = CfSheet.Over(
            CfSheet.OfColumn("A", 1e9 + 4, 1e9 + 7, 1e9 + 13, 1e9 + 16),
            "A1",
            "A9");

        statistics.Mean.ShouldNotBeNull().ShouldBe(1e9 + 10);

        double deviation = statistics.StandardDeviation.ShouldNotBeNull();
        double.IsNaN(deviation).ShouldBeFalse();
        deviation.ShouldBe(Math.Sqrt(30d), 1e-12);
    }

    [Theory]

    // §4: r = p/100 × (n−1); i = floor(r); f = r − i; v[i] + f × (v[i+1] − v[i]), f=0 → v[i].
    // n = 5 over [10,20,30,40,50], so r = p/100 × 4 and every rank below is worked from that.
    [InlineData(0, 10)]        // r = 0,   f = 0 → v[0]
    [InlineData(12.5, 15)]     // r = 0.5, f = 0.5 → 10 + 0.5×10
    [InlineData(25, 20)]       // r = 1,   f = 0 → v[1]: the f=0 arm away from either end
    [InlineData(50, 30)]       // r = 2,   f = 0 → v[2]
    [InlineData(62.5, 35)]     // r = 2.5, f = 0.5 → 30 + 0.5×10
    [InlineData(87.5, 45)]     // r = 3.5, f = 0.5 → 40 + 0.5×10
    [InlineData(100, 50)]      // r = 4,   f = 0 → v[4], which is also what keeps v[i+1] in range
    public void Percentile_INC_interpolates_the_ranks_section_4_prints(double percentile, double expected)
    {
        CfSheet.Over(CfSheet.OfColumn("A", 10, 20, 30, 40, 50), "A1", "A9")
            .Percentile(percentile)
            .ShouldNotBeNull()
            .ShouldBe(expected, 1e-12);
    }

    [Fact]
    public void Percentile_INC_interpolates_between_unevenly_spaced_values()
    {
        // The even spacing above would hide an interpolation that used the rank instead of the two
        // neighbouring values. [2,3,5,8] at p=75: r = 0.75×3 = 2.25, i = 2, f = 0.25, so
        // v[2] + 0.25×(v[3] − v[2]) = 5 + 0.25×3 = 5.75.
        CfSheet.Over(CfSheet.OfColumn("A", 2, 3, 5, 8), "A1", "A9")
            .Percentile(75)
            .ShouldNotBeNull()
            .ShouldBe(5.75, 1e-12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void Every_percentile_of_a_single_value_is_that_value(double percentile)
    {
        // n = 1 makes r = p/100 × 0 = 0 whatever p is, so i = 0 and f = 0 — the case where the
        // f=0 arm is the whole of the answer, and the one where an implementation reaching for
        // v[i+1] indexes off the end of a one-element array.
        CfSheet.Over(CfSheet.OfColumn("A", 7), "A1", "A9")
            .Percentile(percentile)
            .ShouldBe(7);
    }

    [Fact]
    public void Every_rank_of_every_domain_size_lands_between_the_smallest_and_largest_value()
    {
        // §4's result reads v[i] and v[i+1], and i comes from p/100 × (n−1) — so at the top of the
        // range the f=0 arm is the only thing keeping v[i+1] on the array, and the ranks worked out
        // by hand above exercise that for n=5 alone. A sweep says it for every size a domain can
        // have: n=1, where there is no v[i+1] to reach for at all, and every n where p=100 lands on
        // the last element. Bounds and monotonicity rather than values, because the values are the
        // hand-checked cases' subject and this is the shape of the function around them.
        double[] ranks = [0, 0.5, 1, 12.5, 25, 33.3, 50, 66.7, 75, 87.5, 99, 99.5, 100];

        for (int size = 1; size <= 12; size++)
        {
            double[] values = [.. Enumerable.Range(1, size).Select(static value => value * 1.5)];
            CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A", values), "A1", "A99");
            double previous = double.NegativeInfinity;

            foreach (double rank in ranks)
            {
                string at = $"n={size}, p={rank}";
                double answer = statistics.Percentile(rank).ShouldNotBeNull(at);

                answer.ShouldBeGreaterThanOrEqualTo(values[0], at);
                answer.ShouldBeLessThanOrEqualTo(values[size - 1], at);
                answer.ShouldBeGreaterThanOrEqualTo(previous, at);
                previous = answer;
            }
        }
    }

    [Fact]
    public void Asking_for_a_percentile_leaves_every_other_member_exactly_as_it_was()
    {
        // §4 sorts V ascending for a percentile, and the buffer §8 sanctions is kept once rather
        // than copied per call — so the sort is in place and the values a later reader would see
        // are no longer in the model order the streaming pass consumed. Every member here is read
        // off that pass and must therefore be unmoved by the sort; a member computed from the
        // buffer afterwards would answer differently, and would answer differently only sometimes,
        // which is the kind of drift no assertion on one number catches.
        Sheet sheet = CfSheet.OfColumn("A", 1e16, 1, 2, 3, -1e16, 4);
        CfRangeStatistics statistics = CfSheet.Over(sheet, "A1", "A99");

        (long, long, long, long, int, long) Members() =>
            (Bits(statistics.Min), Bits(statistics.Max), Bits(statistics.Mean),
                Bits(statistics.StandardDeviation), statistics.Count, statistics.DomainCells);

        (long, long, long, long, int, long) before = Members();

        statistics.Percentile(50).ShouldNotBeNull();

        Members().ShouldBe(before);

        // Non-vacuity, and the reason the values above are the ones they are: §8 fixes the input
        // order as the model order and a single-pass summation is a function of it, so the same
        // six numbers in ascending order really do give a different mean — 1.25 against 1.5, which
        // is a difference no tolerance hides. Should a later child ever make the summation
        // order-insensitive this line is where to re-read §8, not a defect in it.
        CfSheet.Over(CfSheet.OfColumn("A", -1e16, 1, 2, 3, 4, 1e16), "A1", "A99")
            .Mean
            .ShouldNotBe(statistics.Mean);
    }

    [Fact]
    public void The_values_are_sorted_for_a_percentile_whatever_order_the_sheet_states_them_in()
    {
        // §4 says "sort V ascending" and the model order is whatever the cells are in. Descending
        // input is the shape that answers differently if the sort is skipped: unsorted, p=50 over
        // [30,20,10] would read v[1] = 20 by luck, so the ends are asserted too.
        CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A", 30, 10, 20), "A1", "A9");

        statistics.Percentile(0).ShouldBe(10);
        statistics.Percentile(50).ShouldBe(20);
        statistics.Percentile(100).ShouldBe(30);
    }

    [Theory]
    [InlineData(-0.001)]
    [InlineData(100.001)]
    [InlineData(150)]
    [InlineData(double.NaN)]
    public void A_percentile_outside_zero_to_a_hundred_is_refused_rather_than_clamped(double percentile)
    {
        // §4 states the arithmetic and no range for p, and outside 0–100 the index it computes
        // steps off one end of the sorted array or the other. Clamping would be this module
        // inventing a threshold the file does not state, so the domain is a precondition here and
        // the file-level refusal is CfCfvo's W2505 (FS-04 OPEN-24).
        Should.Throw<ArgumentOutOfRangeException>(
            () => CfSheet.Over(CfSheet.OfColumn("A", 1, 2, 3), "A1", "A9").Percentile(percentile));
    }

    [Fact]
    public void The_domain_counts_cells_while_n_counts_values()
    {
        // §8 caps "cells in one rule's statistics domain" and §5.5's k is computed from the count
        // of numeric cells, so the two quantities are different and both are needed. A1:C3 is nine
        // cells of which two hold numbers.
        Sheet sheet = CfSheet.OfNumbers(("A1", 1), ("C3", 2));

        CfRangeStatistics statistics = CfSheet.Over(sheet, "A1", "C3");

        statistics.DomainCells.ShouldBe(9);
        statistics.Count.ShouldBe(2);
    }

    [Fact]
    public void The_domain_is_clipped_to_the_used_range_the_sheets_own_cells_span()
    {
        // §4 intersects with the used range, which FS-01 §3 computes "from actual cells". A whole
        // column is 1 048 576 cells of @sqref and three cells of domain here — the clip that makes
        // §8's four-million cap meaningful for a rule stating a full column or row.
        Sheet sheet = CfSheet.OfColumn("A", 1, 2, 3);

        CfRangeStatistics statistics = CfSheet.Over(sheet, "A1", "A1048576");

        statistics.DomainCells.ShouldBe(3);
        statistics.Count.ShouldBe(3);
    }

    [Fact]
    public void The_used_range_starts_where_the_cells_do_and_not_at_A1()
    {
        // FS-01 §3's used range is the extent the cells span, both corners of it — the reader
        // tracks a minimum row and column as well as a maximum. A sheet whose only cells are C3 and
        // E5 therefore has a nine-cell used range, and a whole-sheet @sqref has a nine-cell domain;
        // an implementation clipping only the far corner would answer 25 (A1:E5) here.
        Sheet sheet = CfSheet.OfNumbers(("C3", 1), ("E5", 2));

        CfSheet.Over(sheet, "A1", "Z100").DomainCells.ShouldBe(9);

        // And a range wholly outside that extent covers nothing at all.
        CfSheet.Over(sheet, "A1", "B100").DomainCells.ShouldBe(0);
    }

    [Fact]
    public void A_sheet_with_no_cells_at_all_has_an_empty_domain()
    {
        // No cells means no used range to intersect with, so every range of such a sheet covers
        // nothing — rather than the 17 179 869 184 cells a whole-sheet @sqref names.
        CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A"), "A1", "XFD1048576");

        statistics.DomainCells.ShouldBe(0);
        statistics.Count.ShouldBe(0);
    }

    [Fact]
    public void Overlapping_ranges_are_a_union_and_not_a_sum()
    {
        // §4: "the union of that rule's ranges". A1:B2 and B1:C2 share the B column, so the union
        // is six cells and the four numbers in it are four values — summing the rectangles would
        // give eight cells, and counting the cells twice would give six values and a mean of 2.5
        // for data whose mean is 2.5 either way, which is why n is asserted as well.
        Sheet sheet = CfSheet.OfNumbers(("A1", 1), ("B1", 2), ("B2", 3), ("C2", 4));

        CfRangeStatistics statistics = CfSheet.Over(
            sheet,
            CfSheet.Range("A1", "B2"),
            CfSheet.Range("B1", "C2"));

        statistics.DomainCells.ShouldBe(6);
        statistics.Count.ShouldBe(4);
        statistics.Mean.ShouldBe(2.5);
    }

    [Fact]
    public void One_range_stated_twice_is_one_domain()
    {
        // The degenerate overlap, which a sum would double outright.
        Sheet sheet = CfSheet.OfColumn("A", 1, 2, 3);
        CellRange range = CfSheet.Range("A1", "A3");

        CfSheet.Over(sheet, range, range).DomainCells.ShouldBe(3);
        CfSheet.Over(sheet, range, range).Count.ShouldBe(3);
    }

    [Fact]
    public void Disjoint_ranges_add_up()
    {
        // The other half of the union: rectangles that share nothing contribute all of their cells,
        // so the merge above cannot be over-merging. A1:A3 and C1:C3 are three cells each.
        Sheet sheet = CfSheet.OfNumbers(("A1", 1), ("A3", 2), ("C1", 3), ("C3", 4));

        CfSheet.Over(sheet, CfSheet.Range("A1", "A3"), CfSheet.Range("C1", "C3"))
            .DomainCells
            .ShouldBe(6);
    }

    [Fact]
    public void An_inverted_range_covers_the_same_cells_as_the_one_written_the_right_way_round()
    {
        // CellRange is a public struct and a rule's ranges arrive as they were parsed, so corners
        // can be either way round — the same reason CfRanges.Contains compares them both ways. A
        // domain that read From as the smaller corner would report zero cells and no values for a
        // rule that covers three of each, and a walk bounded by such a rectangle would read none.
        Sheet sheet = CfSheet.OfColumn("A", 1, 2, 3);
        var inverted = new CellRange(A1.Parse("A3"), A1.Parse("A1"));

        CfRangeStatistics statistics = CfSheet.Over(sheet, inverted);

        statistics.DomainCells.ShouldBe(3);
        statistics.Count.ShouldBe(3);
    }

    [Fact]
    public void Two_computations_over_the_same_sheet_agree_in_every_member()
    {
        // FS-00 §3 R4, at this module's grain: the same model and the same ranges give the same
        // numbers, bit for bit. Welford's result depends on the order it sees the values in, so
        // this is what pins the walk to FS-01 §4.1's model order rather than to a set's enumeration.
        Sheet sheet = CfSheet.OfColumn("A", 3.1, -7.25, 0, 12.75, 4);

        CfRangeStatistics first = CfSheet.Over(sheet, "A1", "A9");
        CfRangeStatistics second = CfSheet.Over(sheet, "A1", "A9");

        (first.DomainCells, first.Count, first.Min, first.Max, first.Mean, first.StandardDeviation)
            .ShouldBe(
                (second.DomainCells,
                    second.Count,
                    second.Min,
                    second.Max,
                    second.Mean,
                    second.StandardDeviation));

        foreach (double percentile in new[] { 0d, 17d, 50d, 83d, 100d })
        {
            first.Percentile(percentile).ShouldBe(second.Percentile(percentile));
        }
    }

    [Fact]
    public void Negative_zero_and_a_run_of_equal_values_are_handled_as_IEEE_754_says()
    {
        // §4 says "IEEE-754 min/max" rather than "the smallest and largest", and −0.0 is the one
        // pair of doubles where the two readings differ in the bits. Math.Min/Math.Max are the IEEE
        // rules, so min(−0.0, 0.0) is −0.0 — asserted through the sign bit, because −0.0 == 0.0.
        CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A", 0.0, -0.0), "A1", "A9");

        double.IsNegative(statistics.Min.ShouldNotBeNull()).ShouldBeTrue();
        double.IsNegative(statistics.Max.ShouldNotBeNull()).ShouldBeFalse();
    }

    [Fact]
    public void Computing_statistics_refuses_a_null_sheet_or_a_null_range_union()
    {
        Should.Throw<ArgumentNullException>(static () => new CfDomain(null!));
        Should.Throw<ArgumentNullException>(static () =>
            new CfDomain(CfSheet.OfColumn("A", 1)).StatisticsFor(null!));
        Should.Throw<ArgumentNullException>(static () =>
            new CfDomain(CfSheet.OfColumn("A", 1)).CellsFor(null!));
    }

    [Fact]
    public void A_rule_stating_no_range_at_all_has_no_domain_and_no_values()
    {
        // FS-01 §4.2 can refuse every token of a @sqref, which leaves a rule whose range union is
        // empty — the shape CfRanges.Locate already falls back to the sheet for. There is nothing
        // to bound a walk with and nothing to intersect, so both quantities are zero rather than
        // the whole sheet.
        CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A", 1, 2, 3));

        statistics.DomainCells.ShouldBe(0);
        statistics.Count.ShouldBe(0);
        statistics.Min.ShouldBeNull();
    }

    /// <summary>A member's exact bits, so a comparison cannot pass on a rounded agreement.</summary>
    private static long Bits(double? value) =>
        value is double number ? BitConverter.DoubleToInt64Bits(number) : long.MinValue;
}
