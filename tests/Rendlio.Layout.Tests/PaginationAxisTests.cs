namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §6.3's algorithm over one axis, step for step, against the words of the section — and the
/// two counters §5.3 searches over, pure and, where the section claims it, monotone.
/// </summary>
/// <remarks>
/// Every expectation below is §6.3's own arithmetic over extents chosen so that each step decides
/// exactly one boundary: a case where two steps would agree cannot tell which one fired.
/// </remarks>
public sealed class PaginationAxisTests
{

    private static readonly IReadOnlySet<int> NoBreaks = new SortedSet<int>();

    [Fact]
    public void Columns_pack_left_to_right_and_the_strip_closes_before_the_column_that_overflows()
    {
        // Steps 1–3 and 6: 40 + 40 = 80 ≤ 100, a third 40 would be 120 → the strip closes BEFORE it
        // and the trailing strip closes at the last column.
        var axis = PaginationAxis.Of([40.0, 40.0, 40.0], first: 1);

        axis.Split(100.0, 100, NoBreaks, oversize: null).ShouldBe([new PageBand(1, 2), new PageBand(3, 3)]);
    }

    [Fact]
    public void Strips_meet_exactly_and_cover_the_area()
    {
        var axis = PaginationAxis.Of([30.0, 45.0, 60.0, 10.0, 90.0, 5.0, 5.0], first: 4);

        IReadOnlyList<PageBand> strips = axis.Split(100.0, 100, NoBreaks, oversize: null);

        strips[0].First.ShouldBe(4);
        strips[^1].Last.ShouldBe(10);
        for (int at = 1; at < strips.Count; at++)
        {
            strips[at].First.ShouldBe(strips[at - 1].Last + 1);
        }
    }

    [Fact]
    public void The_budget_is_the_printable_extent_inflated_by_the_scale()
    {
        // §5.3's closing paragraph: pagination runs in sheet space against printable / (s/100). At
        // 50 % a 100 pt body holds 200 pt of columns; at 200 % it holds 50.
        var axis = PaginationAxis.Of([50.0, 50.0, 50.0, 50.0], first: 1);

        axis.Split(100.0, 50, NoBreaks, oversize: null).ShouldBe([new PageBand(1, 4)]);
        axis.Split(100.0, 100, NoBreaks, oversize: null).ShouldBe([new PageBand(1, 2), new PageBand(3, 4)]);
        axis.Split(100.0, 200, NoBreaks, oversize: null).Count.ShouldBe(4);

        PaginationAxis.BudgetPt(100.0, 50).ShouldBe(200.0);
        PaginationAxis.BudgetPt(100.0, 400).ShouldBe(25.0);
    }

    [Fact]
    public void A_sum_one_representation_step_over_the_budget_does_not_open_a_new_strip()
    {
        // Step 3's `used + w > avail + EPS`, with EPS = 0.005 pt (§1): 50 + 50.004 is over the budget
        // by less than EPS and stays; 50 + 50.006 is over by more and closes.
        LayoutConstants.Eps.ShouldBe(0.005);

        PaginationAxis.Of([50.0, 50.004], first: 1).Split(100.0, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 2)]);
        PaginationAxis.Of([50.0, 50.006], first: 1).Split(100.0, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 1), new PageBand(2, 2)]);

        // And the arithmetic that is the reason EPS exists: three tenths do not sum to the double
        // nearest 0.3, and a page break must not turn on that.
        PaginationAxis.Of([0.1, 0.1, 0.1], first: 1).Split(0.3, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 3)]);
    }

    [Fact]
    public void Hidden_columns_are_inside_a_strip_at_zero_extent_and_move_no_boundary()
    {
        // Step 1: "including width-0 (hidden) columns, which simply add 0". Column 3 is hidden; the
        // strip that would have closed before column 4 without it closes before column 4 with it.
        var withHidden = PaginationAxis.Of([60.0, 30.0, 0.0, 30.0], first: 1);
        var without = PaginationAxis.Of([60.0, 30.0, 30.0], first: 1);

        withHidden.Split(100.0, 100, NoBreaks, oversize: null).ShouldBe([new PageBand(1, 3), new PageBand(4, 4)]);
        without.Split(100.0, 100, NoBreaks, oversize: null).ShouldBe([new PageBand(1, 2), new PageBand(3, 3)]);

        withHidden.Extent(new PageBand(1, 3)).ShouldBe(90.0);
    }

    [Fact]
    public void A_first_column_wider_than_the_budget_gets_a_strip_of_its_own_and_is_reported_once()
    {
        // Step 4. The oversize column is named to the caller exactly once, with its extent; the
        // strip it gets is exactly it, and the next column opens the next strip.
        var axis = PaginationAxis.Of([20.0, 150.0, 20.0], first: 1);
        List<(int Index, double Extent)> reported = [];

        IReadOnlyList<PageBand> strips = axis.Split(100.0, 100, NoBreaks, (index, extent) => reported.Add((index, extent)));

        strips.ShouldBe([new PageBand(1, 1), new PageBand(2, 2), new PageBand(3, 3)]);
        reported.ShouldBe([(2, 150.0)]);
    }

    [Fact]
    public void An_oversize_column_is_judged_against_avail_with_the_same_tolerance_as_step_3()
    {
        // A column that exceeds the budget by less than EPS is not oversize — §1 applies the one
        // tolerance to every FP-sensitive comparison, and a boundary that fired on 1e-13 pt would be
        // a page break decided by representation.
        List<int> reported = [];

        PaginationAxis.Of([100.004], first: 1).Split(100.0, 100, NoBreaks, (index, _) => reported.Add(index));
        reported.ShouldBeEmpty();

        PaginationAxis.Of([100.006], first: 1).Split(100.0, 100, NoBreaks, (index, _) => reported.Add(index));
        reported.ShouldBe([1]);
    }

    [Fact]
    public void Zero_extent_columns_after_an_oversize_one_form_a_strip_of_their_own_which_is_OPEN_25()
    {
        // The verbatim reading FS-03 OPEN-25 records: step 4 closes the oversized column's strip, step
        // 3 opens the next at the first hidden column, and step 6 closes it at the area's end — a
        // strip with nothing visible in it. Pinned as data so a ruling that removes it has something
        // to red.
        var axis = PaginationAxis.Of([150.0, 0.0, 0.0], first: 1);

        IReadOnlyList<PageBand> strips = axis.Split(100.0, 100, NoBreaks, oversize: null);

        strips.ShouldBe([new PageBand(1, 1), new PageBand(2, 3)]);
        axis.Extent(strips[1]).ShouldBe(0.0);
    }

    [Fact]
    public void A_manual_break_closes_the_strip_after_its_column_whatever_the_budget_has_left()
    {
        // Step 5: four 10 pt columns fit one 100 pt strip; a break after column 2 makes two.
        var axis = PaginationAxis.Of([10.0, 10.0, 10.0, 10.0], first: 1);

        axis.Split(100.0, 100, new SortedSet<int> { 2 }, oversize: null)
            .ShouldBe([new PageBand(1, 2), new PageBand(3, 4)]);
    }

    [Fact]
    public void A_break_after_the_last_column_or_after_an_oversize_one_does_not_open_an_empty_strip()
    {
        // The axis tolerates a break it is handed at its own edge — ManualBreaks filters those, but a
        // walk that double-closed on one would emit a strip with no columns in it.
        var axis = PaginationAxis.Of([10.0, 150.0, 10.0], first: 1);

        axis.Split(100.0, 100, new SortedSet<int> { 2, 3 }, oversize: null)
            .ShouldBe([new PageBand(1, 1), new PageBand(2, 2), new PageBand(3, 3)]);
    }

    [Fact]
    public void A_break_and_an_overflow_on_the_same_column_close_the_strip_once()
    {
        // Column 3 both overflows the strip started at 1 (step 3 closes before it) and carries a
        // break after it (step 5 closes after it): the result is three strips, none of them empty.
        var axis = PaginationAxis.Of([60.0, 30.0, 30.0, 30.0], first: 1);

        axis.Split(100.0, 100, new SortedSet<int> { 3 }, oversize: null)
            .ShouldBe([new PageBand(1, 2), new PageBand(3, 3), new PageBand(4, 4)]);
    }

    [Fact]
    public void A_strip_that_starts_after_the_title_columns_pays_their_extent_and_one_inside_them_does_not()
    {
        // Step 2: `avail = budget − (stripFirstCol > lastTitleCol ? titleW : 0)`. Column 1 is the
        // title (40). Strip 1 starts at 1, pays nothing, holds 1–2 (80) and closes before 3 (120).
        // Strip 2 starts at 3 > 1, pays 40, has 60 left: holds 3 and closes before 4 (80 > 60). Then
        // 4, then 5. Without titles the same columns cut three strips.
        var titled = PaginationAxis.Of([40.0, 40.0, 40.0, 40.0, 40.0], first: 1, titles: new PageBand(1, 1));
        var plain = PaginationAxis.Of([40.0, 40.0, 40.0, 40.0, 40.0], first: 1);

        titled.LastTitleIndex.ShouldBe(1);
        titled.TitleExtent.ShouldBe(40.0);
        titled.Split(100.0, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 2), new PageBand(3, 3), new PageBand(4, 4), new PageBand(5, 5)]);
        plain.Split(100.0, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 2), new PageBand(3, 4), new PageBand(5, 5)]);

        titled.RepeatsTitles(1).ShouldBeFalse();
        titled.RepeatsTitles(2).ShouldBeTrue();
    }

    [Fact]
    public void A_hidden_title_column_adds_nothing_to_the_title_extent()
    {
        // §6.1: "hidden title rows/cols have size 0 (effectively skipped)".
        var axis = PaginationAxis.Of([40.0, 0.0, 30.0, 30.0], first: 1, titles: new PageBand(1, 2));

        axis.TitleExtent.ShouldBe(40.0);
        axis.LastTitleIndex.ShouldBe(2);
    }

    [Fact]
    public void Titles_the_area_ends_inside_or_above_are_never_repeated_so_the_axis_carries_none()
    {
        // §6.1: pages that naturally contain the titles do not duplicate them, and pages entirely
        // above get none — so an area whose last column is inside the title band has no page that
        // could start after the titles, and the axis drops them before any strip is cut.
        var inside = PaginationAxis.Of([40.0, 40.0], first: 1, titles: new PageBand(1, 2));
        var above = PaginationAxis.Of([40.0, 40.0], first: 1, titles: new PageBand(5, 6));

        inside.LastTitleIndex.ShouldBe(0);
        inside.TitleExtent.ShouldBe(0.0);
        above.LastTitleIndex.ShouldBe(0);
        inside.RepeatsTitles(2).ShouldBeFalse();
    }

    [Fact]
    public void Titles_outside_the_area_are_measured_from_the_extents_handed_in_for_them()
    {
        // The area is columns 5–8 and the titles are 1–2, which the print area excludes; §6.1 takes
        // them from the sheet anyway, so their extents arrive separately.
        var axis = PaginationAxis.Of([40.0, 40.0, 40.0, 40.0], first: 5, titles: new PageBand(1, 2), titleExtents: [25.0, 15.0]);

        axis.LastTitleIndex.ShouldBe(2);
        axis.TitleExtent.ShouldBe(40.0);

        // Every strip starts after column 2, so every strip pays 40 and holds one column of 40 in 100.
        axis.Split(100.0, 100, NoBreaks, oversize: null).Count.ShouldBe(4);
        axis.RepeatsTitles(5).ShouldBeTrue();
    }

    [Fact]
    public void What_is_on_the_pages_is_every_entry_and_the_titles_again_on_each_page_behind_them()
    {
        // Columns 1 and 2 are the titles and 2 is hidden; 4 is hidden too. Of 40 pt each, two fit a strip. Strip 1
        // holds 1 to 3 and shows two, strips 2 and 3 show one each and title column 1 before it.
        var titled = PaginationAxis.Of([40.0, 0.0, 40.0, 0.0, 40.0, 40.0], first: 1, titles: new PageBand(1, 2));
        IReadOnlyList<PageBand> strips = titled.Split(100.0, 100, NoBreaks, oversize: null);

        strips.Count.ShouldBe(3);
        titled.OnPages(strips).ShouldBe((2 + (1 + 1) + (1 + 1), 6 + 2 + 2));

        // Without titles each shown entry once, however many pages there are.
        var plain = PaginationAxis.Of([40.0, 0.0, 40.0, 0.0, 40.0, 40.0], first: 1);
        plain.OnPages(plain.Split(100.0, 100, NoBreaks, oversize: null)).ShouldBe((4, 6));
        plain.OnPages(plain.Split(40.0, 100, NoBreaks, oversize: null)).ShouldBe((4, 6));

        // Titles that stand before the area are on every page of it.
        var before = PaginationAxis.Of(
            [40.0, 40.0], first: 5, titles: new PageBand(1, 3), titleExtents: [25.0, 0.0, 15.0]);
        before.OnPages(before.Split(100.0, 100, NoBreaks, oversize: null)).ShouldBe((2 * (1 + 2), 2 * (1 + 3)));

        Should.Throw<ArgumentNullException>(() => plain.OnPages(null!));
    }

    [Fact]
    public void The_counter_agrees_with_the_split_when_no_break_is_given_and_ignores_breaks_otherwise()
    {
        // §5.3 step 3: manual breaks are ignored in fit mode, and the counter is the fit search's.
        var axis = PaginationAxis.Of([30.0, 30.0, 30.0, 30.0, 30.0, 30.0], first: 1);

        axis.Count(100.0, 100).ShouldBe(axis.Split(100.0, 100, NoBreaks, oversize: null).Count);
        axis.Count(100.0, 100).ShouldBe(2);
        axis.Split(100.0, 100, new SortedSet<int> { 1, 2, 3, 4, 5 }, oversize: null).Count.ShouldBe(6);
        axis.Count(100.0, 100).ShouldBe(2);
    }

    [Fact]
    public void The_counter_is_pure_and_the_same_twice()
    {
        var axis = PaginationAxis.Of([56.25, 800.25, 56.25, 48.0, 0.0, 48.0], first: 1, titles: new PageBand(1, 1));

        int[] first = [.. Enumerable.Range(10, 391).Select(scale => axis.Count(494.4755905511811, scale))];
        int[] second = [.. Enumerable.Range(10, 391).Select(scale => axis.Count(494.4755905511811, scale))];

        first.ShouldBe(second);
        axis.Split(494.4755905511811, 100, NoBreaks, oversize: null)
            .ShouldBe(axis.Split(494.4755905511811, 100, NoBreaks, oversize: null));
    }

    [Theory]
    [InlineData(new[] { 48.0, 48.0, 48.0, 48.0, 48.0, 48.0, 48.0, 48.0, 48.0, 48.0 })]
    [InlineData(new[] { 108.75, 108.75, 0.0, 56.25, 800.25, 12.0, 300.0, 0.0, 48.0, 48.0, 48.0 })]
    [InlineData(new[] { 0.0, 0.0, 0.0, 15.0, 409.5, 15.0, 15.0, 30.0, 30.0, 1.5 })]
    [InlineData(new[] { 494.48, 494.48, 494.48, 1.0 })]
    public void Without_titles_the_count_never_falls_as_the_scale_rises(double[] extents)
    {
        // The direction FS-03 OPEN-26 states: a larger s is a smaller budget, which cuts more strips
        // or the same, never fewer. Swept over every integer scale §5.3 admits.
        var axis = PaginationAxis.Of(extents, first: 1);

        int previous = axis.Count(494.4755905511811, 10);
        for (int scale = 11; scale <= 400; scale++)
        {
            int count = axis.Count(494.4755905511811, scale);
            count.ShouldBeGreaterThanOrEqualTo(previous, $"scale {scale}");
            previous = count;
        }
    }

    [Theory]
    [InlineData(new[] { 40.0, 40.0, 40.0, 40.0, 40.0, 40.0, 40.0, 40.0 }, 1, 1)]
    [InlineData(new[] { 20.0, 30.0, 0.0, 45.0, 60.0, 15.0, 90.0, 30.0, 30.0 }, 1, 2)]
    [InlineData(new[] { 10.0, 10.0, 48.0, 48.0, 48.0, 48.0, 48.0, 48.0, 48.0 }, 3, 3)]
    public void With_titles_that_fit_the_budget_the_count_still_never_falls_as_the_scale_rises(
        double[] extents,
        int titleFirst,
        int titleLast)
    {
        // OPEN-26's sound regime: while the title extent fits the budget at s = 100 — and so at
        // every smaller s — the strip that holds the titles is the first one whatever the budget,
        // every later strip pays the same deduction, and greedy packing under a larger capacity
        // never needs more strips. The sweep stops at the largest scale whose budget still holds
        // the titles, which is where the premise ends.
        var axis = PaginationAxis.Of(extents, first: 1, titles: new PageBand(titleFirst, titleLast));
        const double Printable = 120.0;

        axis.TitleExtent.ShouldBeLessThanOrEqualTo(Printable);

        int previous = axis.Count(Printable, 10);
        for (int scale = 11; scale <= 100; scale++)
        {
            int count = axis.Count(Printable, scale);
            count.ShouldBeGreaterThanOrEqualTo(previous, $"scale {scale}");
            previous = count;
        }
    }

    [Fact]
    public void Where_the_titles_alone_exceed_the_budget_a_larger_budget_can_cut_more_strips_which_is_OPEN_26()
    {
        // The counterexample FS-03 OPEN-26 records. Title columns 1–2 are 60 and 45 (105 together).
        // Budget 100: column 1 alone (60 + 45 > 100); then a strip starting at 2 — INSIDE the titles,
        // so it pays nothing — holds 45 + 20 + 20 = 85 and closes before column 5 (105); then columns
        // 5 and 6, each its own strip because a strip starting after the titles has 100 − 105 < 0
        // left. Four strips. Budget 105: columns 1–2 together (105 ≤ 105); then every later strip
        // starts after the titles with 105 − 105 = 0 left, so 3, 4, 5, 6 are one strip each. Five
        // strips from the larger budget.
        var axis = PaginationAxis.Of([60.0, 45.0, 20.0, 20.0, 20.0, 20.0], first: 1, titles: new PageBand(1, 2));

        axis.Split(100.0, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 1), new PageBand(2, 4), new PageBand(5, 5), new PageBand(6, 6)]);
        axis.Split(105.0, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 2), new PageBand(3, 3), new PageBand(4, 4), new PageBand(5, 5), new PageBand(6, 6)]);

        axis.Count(100.0, 100).ShouldBe(4);
        axis.Count(105.0, 100).ShouldBe(5);
        axis.TitleExtent.ShouldBeGreaterThan(100.0);
    }

    [Fact]
    public void An_area_that_starts_before_its_title_band_is_not_monotone_either_which_is_OPEN_26()
    {
        // The second shape OPEN-26 records, and the one that decides FitScale.IsMonotone's extra
        // clause: the band fits either budget with room to spare — 60 pt against 100 — so the
        // counterexample above does not cover it, and a regime test that asked only "do the titles
        // fit?" would binary-search an axis that does not admit one.
        //
        // Columns 2–3 are the titles (30 + 30 = 60); the area starts at column 1, BEFORE them.
        // Budget 100: strip 1 is 50 + 30 and cannot take column 3 (110); strip 2 opens at column 3,
        // which is INSIDE the band, so it pays nothing and holds 30 + 35 + 35 = 100 exactly. Two
        // strips. Budget 110: strip 1 now swallows the whole band (50 + 30 + 30 = 110), so strip 2
        // opens at column 4 — AFTER the band — with 110 − 60 = 50, which holds one 35 pt column and
        // not two. Three strips from the larger budget.
        var axis = PaginationAxis.Of([50.0, 30.0, 30.0, 35.0, 35.0], first: 1, titles: new PageBand(2, 3));

        axis.Split(100.0, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 2), new PageBand(3, 5)]);
        axis.Split(110.0, 100, NoBreaks, oversize: null)
            .ShouldBe([new PageBand(1, 3), new PageBand(4, 4), new PageBand(5, 5)]);

        axis.Count(100.0, 100).ShouldBe(2);
        axis.Count(110.0, 100).ShouldBe(3);

        // The premise the other counterexample turns on does NOT hold here: the titles fit both
        // budgets several times over. What breaks monotonicity is where the band sits.
        axis.TitleExtent.ShouldBe(60.0);
        axis.TitleExtent.ShouldBeLessThan(100.0);
        axis.FirstTitleIndex.ShouldBe(2);
        axis.First.ShouldBe(1);

        // So the fit search must not binary-search it, and does not.
        FitScale.IsMonotone([axis], 100.0).ShouldBeFalse();
        FitScale.IsMonotone([axis], 110.0).ShouldBeFalse();
    }

    [Fact]
    public void Ten_thousand_breaks_cost_one_lookup_per_column_and_nothing_per_break()
    {
        // G1 criterion 3: the walk is one pass over the axis; the break set is consulted once per
        // column. A set of ten thousand positions over a hundred columns yields at most a hundred
        // strips, and the walk visits each column once.
        var axis = PaginationAxis.Of([.. Enumerable.Repeat(10.0, 100)], first: 1);
        var breaks = new SortedSet<int>(Enumerable.Range(1, 10_000));

        IReadOnlyList<PageBand> strips = axis.Split(1_000.0, 100, breaks, oversize: null);

        strips.Count.ShouldBe(100);
        strips.ShouldAllBe(strip => strip.Count == 1);
    }

    [Fact]
    public void A_negative_or_zero_budget_makes_every_column_its_own_strip_and_names_each_once()
    {
        // FS-03 OPEN-28's regime — margins wider than the page — reaches step 4 for every column
        // rather than an exception, and every column is reported exactly once.
        var axis = PaginationAxis.Of([48.0, 0.0, 48.0], first: 1);
        List<int> reported = [];

        axis.Split(0.0, 100, NoBreaks, (index, _) => reported.Add(index)).Count.ShouldBe(3);
        reported.ShouldBe([1, 3]);
    }

    [Fact]
    public void The_axis_refuses_what_it_cannot_paginate()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => PaginationAxis.Of([], first: 1));
        Should.Throw<ArgumentOutOfRangeException>(() => PaginationAxis.Of([1.0], first: 0));
        Should.Throw<ArgumentOutOfRangeException>(() => PaginationAxis.Of([-1.0], first: 1));
        Should.Throw<ArgumentOutOfRangeException>(() => PaginationAxis.Of([double.NaN], first: 1));
        Should.Throw<ArgumentOutOfRangeException>(() => PaginationAxis.Of([1.0, 1.0, 1.0], first: 5, titles: new PageBand(1, 2)));
        Should.Throw<ArgumentOutOfRangeException>(() => PaginationAxis.BudgetPt(100.0, 0));
        Should.Throw<ArgumentOutOfRangeException>(() => PaginationAxis.BudgetPt(double.PositiveInfinity, 100));
        Should.Throw<ArgumentOutOfRangeException>(() => PaginationAxis.Of([1.0, 1.0], first: 1).Extent(new PageBand(1, 3)));
        Should.Throw<ArgumentNullException>(() => PaginationAxis.Of([1.0], first: 1).Split(1.0, 100, null!, null));
    }

    [Fact]
    public void The_axes_are_built_from_the_grid_over_the_area_and_the_title_band()
    {
        // Columns() and Rows() read a SheetGrid: the area's entries by index, and the title band's
        // extents from the same grid, which covers both.
        var grid = new SheetGrid(
            [new ColMetric(1, 30.0, false), new ColMetric(2, 0.0, true), new ColMetric(3, 48.0, false), new ColMetric(4, 48.0, false), new ColMetric(5, 48.0, false)],
            [new RowMetric(1, 15.0, false, false), new RowMetric(2, 15.0, false, false), new RowMetric(3, 20.0, false, false)],
            48.0,
            15.0,
            7);
        var area = new Model.CellRange(new Model.CellRef(1, 3), new Model.CellRef(3, 5));

        var columns = PaginationAxis.Columns(grid, area, new PageBand(1, 2));
        var rows = PaginationAxis.Rows(grid, area, titles: null);

        columns.First.ShouldBe(3);
        columns.Last.ShouldBe(5);
        columns.EntryCount.ShouldBe(3);
        columns.TitleExtent.ShouldBe(30.0);
        columns.LastTitleIndex.ShouldBe(2);
        columns.Extent(new PageBand(3, 5)).ShouldBe(144.0);

        rows.EntryCount.ShouldBe(3);
        rows.Extent(new PageBand(1, 3)).ShouldBe(50.0);
        rows.LastTitleIndex.ShouldBe(0);

        Should.Throw<ArgumentOutOfRangeException>(() =>
            PaginationAxis.Columns(grid, new Model.CellRange(new Model.CellRef(1, 3), new Model.CellRef(3, 9)), null));
    }
}
