namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §5.3 steps 2 and 4–7 — <see cref="FitScale"/> against the section's own words, and against
/// a brute-force scan of the ninety-one candidates on every grid these tests can build.
/// </summary>
/// <remarks>
/// <para>
/// <b>The scan is the oracle, and it is not the implementation.</b> Step 5 defines the answer as
/// "the largest integer <c>s</c> in [10, 100] with <c>CountColStrips(s) ≤ fw</c>", which
/// <see cref="Largest"/> below computes by asking all ninety-one in descending order — the
/// definition, transcribed. <see cref="FitScale.LargestFitting"/> answers the same question with a
/// binary search wherever the count is monotone (FS-03 OPEN-26) and a scan elsewhere, and probes the
/// two end points first in both cases. Holding the two equal on every grid is what catches an
/// off-by-one at either end of the range, a mis-stated monotone regime, and a binary search run over
/// an axis that does not admit one.
/// </para>
/// <para>
/// <b>Grids are declared as extents rather than as sheets</b>, through
/// <see cref="PaginationAxis.Of"/>, so a case is one line and the counter under test is the same
/// method §6.3 walks with. The printable extents are A4 portrait's, so the numbers line up with the
/// fixtures'.
/// </para>
/// </remarks>
public sealed class FitScaleTests
{
    /// <summary>A4 portrait's printable width — the budget at 100 %, and the fixtures' own.</summary>
    private const double Printable = PaginationFixtures.PrintableWidthPt;

    /// <summary>§5.3 step 4's range, as the oracle enumerates it.</summary>
    private static IEnumerable<int> Candidates =>
        Enumerable.Range(FitScale.MinScalePercent, FitScale.CandidateCount);

    /// <summary>The targets the two-axis cross-check pairs: unconstrained, the schema default, and a looser one.</summary>
    private static IReadOnlyList<int> Targets { get; } = [0, 1, 3];

    [Fact]
    public void The_search_range_is_the_ten_to_a_hundred_step_4_states()
    {
        FitScale.MinScalePercent.ShouldBe(10);
        FitScale.MaxScalePercent.ShouldBe(100);
        FitScale.CandidateCount.ShouldBe(91);
        Candidates.ShouldBe(Enumerable.Range(10, 91));

        // "Fit never enlarges": the ceiling is 100 and not §5.3 step 1's 400.
        FitScale.MaxScalePercent.ShouldBeLessThan(PageSetupResolver.MaxScalePercent);
    }

    /// <summary>The scale Excel prints 9 to 40 default columns of Calibri 11 at, fitted to one page of Letter with 1 inch margins.</summary>
    private static IReadOnlyList<int> ExcelByColumns { get; } =
    [
        99, 89, 81, 74, 69, 63, 59, 56, 52, 49, 47, 44, 42, 40, 39, 37,
        35, 34, 33, 31, 30, 29, 28, 27, 27, 26, 25, 24, 24, 23, 22, 22,
    ];

    /// <summary>The same for 44 to 80 rows, with 0.75 inch above and below.</summary>
    private static IReadOnlyList<int> ExcelByRows { get; } =
    [
        100, 100, 100, 100, 97, 96, 93, 92, 90, 88, 87, 85, 83, 82, 81, 79, 78, 77, 75,
        74, 73, 72, 71, 69, 69, 68, 67, 66, 65, 64, 63, 62, 61, 60, 59, 59, 59,
    ];

    [Fact]
    public void The_scale_is_the_one_Excel_prints_the_same_sheet_at()
    {
        // 14 columns are the telling ones: 64 % of 434 printer pixels is 278 for each of them, 3,892 for all, of
        // a page of 3,900. Excel takes 63.
        for (int at = 0; at < ExcelByColumns.Count; at++)
        {
            Fitted(OnPaper.DefaultColumnPt, 9 + at, 468.0).ShouldBe(ExcelByColumns[at], $"{9 + at} columns");
        }

        for (int at = 0; at < ExcelByRows.Count; at++)
        {
            Fitted(OnPaper.LinePt, 44 + at, 684.0).ShouldBe(ExcelByRows[at], $"{44 + at} rows");
        }

        static int? Fitted(double extentPt, int count, double printablePt) => FitScale.LargestFitting(
            [Axis(Enumerable.Repeat(extentPt, count))],
            printablePt - LayoutConstants.PageReservePt - LayoutConstants.FitReservePt,
            target: 1);
    }

    [Theory]
    [InlineData(434, 63, 273)]
    [InlineData(434, 69, 299)]
    [InlineData(503, 50, 252)]
    [InlineData(987, 50, 494)]
    [InlineData(121, 93, 113)]
    [InlineData(121, 86, 104)]
    [InlineData(4, 10, 0)]
    [InlineData(434, 200, 868)]
    public void A_scaled_column_or_row_is_a_whole_number_of_printer_pixels(int px, int percent, int printed)
    {
        double length = PrintedGrid.AtScale(px * 0.12, percent);

        (length * percent / 100.0).ShouldBe(printed * 0.12, 1e-9);
        PrintedGrid.AtScale(length, percent).ShouldBe(length, 1e-9, "a length that was scaled before stays as it is");
    }

    [Fact]
    public void Both_targets_zero_is_a_hundred_with_nothing_searched()
    {
        // Step 2: "Both 0 → s = 100." Even where the sheet needs far more than one page at 100.
        PaginationAxis wide = Axis(Enumerable.Repeat(200.0, 20));

        FitScaleResult fit = FitScale.Resolve([wide], Printable, 0, [wide], Printable, 0);

        fit.ScalePercent.ShouldBe(100);
        fit.TargetMet.ShouldBeTrue();
        fit.ColStrips.ShouldBe(wide.Count(Printable, 100));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(1, 70)]
    [InlineData(2, 100)]
    [InlineData(int.MaxValue, 100)]
    public void An_axis_takes_the_largest_scale_its_target_admits(int target, int expected)
    {
        // Six 116.76 pt columns: 700.56 pt. One strip needs 70 (705.19 pt of budget) and not 71
        // (695.26); two strips and an unconstrained axis are both met at 100 outright.
        PaginationAxis six = Axis(Enumerable.Repeat(PaginationFixtures.TwentyCharsPt, 6));

        int? found = target == 0 ? FitScale.MaxScalePercent : FitScale.LargestFitting([six], Printable, target);

        found.ShouldBe(expected);
    }

    [Fact]
    public void A_target_no_scale_in_the_range_reaches_is_null_and_becomes_ten_with_the_flag()
    {
        // 46 columns are 5370.96 pt against 4936.36 at the floor — the fixture's second sheet.
        PaginationAxis tooWide = Axis(Enumerable.Repeat(PaginationFixtures.TwentyCharsPt, 46));

        FitScale.LargestFitting([tooWide], Printable, 1).ShouldBeNull();

        FitScaleResult fit = FitScale.Resolve([tooWide], Printable, 1, [Axis([15.0])], Printable, 0);

        fit.ScalePercent.ShouldBe(10);
        fit.TargetMet.ShouldBeFalse();
        fit.ColStrips.ShouldBe(2);
    }

    [Fact]
    public void A_drop_to_ten_that_meets_the_target_after_all_is_not_reported_as_unreachable()
    {
        // Step 7's parenthetical calls this corner impossible, so the FS states no rule for it and
        // OPEN-26 records the reading taken. It is reachable outside the monotone regime, on the
        // very axis PaginationAxisTests pins: [50, 30, 30, 35, 35] with the titles at columns 2–3,
        // whose strip count against a 101 pt printable is 2 at s = 100, 3 at s = 91 and 1 at s = 10.
        var columns = PaginationAxis.Of([50.0, 30.0, 30.0, 35.0, 35.0], first: 1, titles: new PageBand(2, 3));
        var rows = PaginationAxis.Of([54.5, 54.5], first: 1);

        columns.Count(101.0, 100).ShouldBe(2);
        columns.Count(101.0, 91).ShouldBe(3);
        columns.Count(101.0, 10).ShouldBe(1);

        // sX = 100, because the first probe already meets fw = 2 and the search never looks lower.
        // sY = 91, because two 54.5 pt rows are 109, which the 109.89 pt budget at 91 holds and the
        // 108.70 pt at 92 does not. So step 7 takes 91 — where the columns need three strips, a
        // target that neither step 5 nor step 6 flagged.
        FitScale.LargestFitting([columns], 101.0, 2).ShouldBe(100);
        FitScale.LargestFitting([rows], 100.0, 1).ShouldBe(91);

        FitScaleResult fit = FitScale.Resolve([columns], 101.0, 2, [rows], 100.0, 1);

        // The drop happens, and at 10 both axes are inside their targets — so the document is
        // faithful and nothing may say otherwise. Reading TargetMet at min(sX, sY) instead would
        // raise "Fit-to-page target 2x1 unreachable at 10%; emitting 1x1 pages" over a sheet that
        // met 2x1, and grade F-LAY-fit approximated for it.
        fit.ScalePercent.ShouldBe(10);
        fit.ColStrips.ShouldBe(1);
        fit.RowBands.ShouldBe(1);
        fit.TargetMet.ShouldBeTrue();
    }

    [Fact]
    public void The_scale_is_the_smaller_of_the_two_axes_answers()
    {
        // Step 7: "s = min(sX, sY)". Width alone would allow 75; height alone 50 — 1200 pt of rows
        // against 733.89 needs the budget at 50 % (1467.78) and 51 % gives 1439, still enough…
        // so the case is stated by measuring both and asserting the min, not by guessing either.
        PaginationAxis columns = Axis(Enumerable.Repeat(PaginationFixtures.TwentyCharsPt, 6));
        PaginationAxis rows = Axis(Enumerable.Repeat(15.0, 80));

        int sX = FitScale.LargestFitting([columns], Printable, 1)!.Value;
        int sY = FitScale.LargestFitting([rows], PaginationFixtures.PrintableHeightPt, 1)!.Value;
        sX.ShouldNotBe(sY);

        FitScaleResult fit = FitScale.Resolve(
            [columns], Printable, 1, [rows], PaginationFixtures.PrintableHeightPt, 1);

        fit.ScalePercent.ShouldBe(Math.Min(sX, sY));
        fit.TargetMet.ShouldBeTrue();
    }

    [Fact]
    public void The_counting_sums_across_every_print_area()
    {
        // §6.4: "Fit-mode strip/band counting (§5.3) sums across all ranges." Two areas of four
        // 116.76 pt columns each are one strip apiece at 100 %, so the sheet is two — a search that
        // counted only the first area would answer 100 for a target of 1.
        PaginationAxis area = Axis(Enumerable.Repeat(PaginationFixtures.TwentyCharsPt, 4));

        FitScale.Total([area, area], Printable, 100).ShouldBe(2);
        FitScale.Total([area], Printable, 100).ShouldBe(1);

        FitScale.LargestFitting([area, area], Printable, 1).ShouldBeNull();
        FitScale.LargestFitting([area, area], Printable, 2).ShouldBe(100);
    }

    [Fact]
    public void Titles_count_inside_the_budget_the_search_measures()
    {
        // §6.1: titles "therefore also count inside the fit-mode strip/band counting (§5.3)". Six
        // 116.76 pt columns at C–H, with A–B repeated as titles on every strip that starts after
        // them — which here is every strip, since the area begins at C. One strip then needs
        // budget − 233.52 ≥ 700.56, so the search settles at 52 (715.78 pt of room) where the same
        // columns without titles reach 70.
        IReadOnlyList<double> extents = [.. Enumerable.Repeat(PaginationFixtures.TwentyCharsPt, 6)];
        double[] band = [PaginationFixtures.TwentyCharsPt, PaginationFixtures.TwentyCharsPt];
        var bare = PaginationAxis.Of(extents, first: 3);
        var titled = PaginationAxis.Of(extents, first: 3, titles: new PageBand(1, 2), titleExtents: band);

        titled.TitleExtent.ShouldBe(2 * PaginationFixtures.TwentyCharsPt);
        FitScale.LargestFitting([bare], Printable, 1).ShouldBe(70);
        FitScale.LargestFitting([titled], Printable, 1).ShouldBe(52);
    }

    [Fact]
    public void The_page_floor_is_never_above_the_pages_any_scale_in_the_range_yields()
    {
        // The property FS-12 §5's charge rests on, asserted rather than argued: SheetPaginator
        // commits PageFloor while measuring and `pageCount − floor` once the axes are cut, so a
        // floor above the truth is a negative Commit — an ArgumentOutOfRangeException escaping as a
        // crash rather than a ResourceLimitException — and, below the cap, a refusal of a workbook
        // the cap admits, quoting a page count the document never had. Low is safe; high is not.
        int checks = 0;
        foreach ((string name, PaginationAxis columns, double width, PaginationAxis rows, double height) in FloorCases())
        {
            long floor = FitScale.PageFloor(columns, width, rows, height);
            floor.ShouldBeGreaterThanOrEqualTo(1, name);

            foreach (int scale in Candidates)
            {
                long actual = (long)columns.Count(width, scale) * rows.Count(height, scale);
                floor.ShouldBeLessThanOrEqualTo(actual, $"{name} at s={scale}");
                checks++;
            }
        }

        checks.ShouldBe(FloorCases().Count() * FitScale.CandidateCount);
    }

    [Fact]
    public void The_two_shapes_a_zero_extent_entry_makes_are_counted_and_not_assumed()
    {
        // Both are §6.3 step 4 read exactly: its test is `extent > avail + EPS`, and `0 > 0.005` is
        // false, so a zero-extent entry is never oversize however small the budget. A floor derived
        // from the axis extent instead of from the counter gets both wrong in the unsafe direction.

        // FS-03 OPEN-28's empty printable body. Consecutive hidden entries share a strip, so three
        // by three is one page and not nine — the row's "every column and row is step 4's own strip"
        // does not reach a zero-extent one.
        var hiddenColumns = PaginationAxis.Of([0.0, 0.0, 0.0], first: 1);
        var hiddenRows = PaginationAxis.Of([0.0, 0.0, 0.0], first: 1);
        hiddenColumns.Count(0.0, 100).ShouldBe(1);
        FitScale.PageFloor(hiddenColumns, 0.0, hiddenRows, 0.0).ShouldBe(1);

        // A hundred zeroHeight rows against no printable height: still one band.
        var zeroHeight = PaginationAxis.Of([.. Enumerable.Repeat(0.0, 100)], first: 1);
        zeroHeight.Count(0.0, 100).ShouldBe(1);
        FitScale.PageFloor(PaginationAxis.Of([48.0], first: 1), 0.0, zeroHeight, 0.0).ShouldBe(1);

        // FS-03 OPEN-25's second shape: an oversize entry with hidden ones behind it. Step 4 gives
        // the 3000 pt entry its own strip and the two hidden ones join the next — two strips over
        // three entries, so the entry count is a ceiling and not the answer.
        var oversizeThenHidden = PaginationAxis.Of([3000.0, 0.0, 0.0], first: 1);
        oversizeThenHidden.Count(100.0, 100).ShouldBe(2);
        FitScale.PageFloor(oversizeThenHidden, 100.0, PaginationAxis.Of([10.0], first: 1), 100.0).ShouldBe(2);
    }

    [Fact]
    public void An_absurd_target_terminates_on_the_range_and_not_on_the_sheet()
    {
        // G1 criterion 3. int.MaxValue is met by the first probe; 1 × 1 over an axis that cannot fit
        // at 10 is refused by the second. Neither iterates the target, and the whole search is
        // bounded by the ninety-one candidates however hostile the file is.
        PaginationAxis huge = Axis(Enumerable.Repeat(400.0, 4096));

        FitScale.LargestFitting([huge], Printable, int.MaxValue).ShouldBe(100);
        FitScale.LargestFitting([huge], Printable, 1).ShouldBeNull();

        FitScaleResult fit = FitScale.Resolve([huge], Printable, 1, [huge], Printable, 1);
        fit.ScalePercent.ShouldBe(10);
        fit.TargetMet.ShouldBeFalse();

        // The sums are longs because a union of large areas can carry more strips than an int: 4096
        // columns of 400 pt at the floor is well past one page, and eight such areas are counted
        // whole rather than wrapped.
        FitScale.Total(Enumerable.Repeat(huge, 8).ToArray(), Printable, 100)
            .ShouldBe(8L * huge.Count(Printable, 100));
    }

    [Fact]
    public void A_negative_target_and_a_missing_axis_are_refused_at_the_boundary()
    {
        PaginationAxis axis = Axis([100.0]);

        Should.Throw<ArgumentNullException>(() => FitScale.Resolve(null!, Printable, 1, [axis], Printable, 1));
        Should.Throw<ArgumentNullException>(() => FitScale.Resolve([axis], Printable, 1, null!, Printable, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => FitScale.Resolve([], Printable, 1, [], Printable, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => FitScale.Resolve([axis], Printable, -1, [axis], Printable, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => FitScale.Resolve([axis], Printable, 1, [axis], Printable, -1));
        Should.Throw<ArgumentException>(() => FitScale.Resolve([axis], Printable, 1, [axis, axis], Printable, 1));

        // The unconstrained case is the caller's, so the per-axis entry point refuses a zero target
        // rather than quietly answering 100 for it.
        Should.Throw<ArgumentOutOfRangeException>(() => FitScale.LargestFitting([axis], Printable, 0));
    }

    [Fact]
    public void The_monotone_regime_is_the_one_a_binary_search_is_exact_on()
    {
        IReadOnlyList<double> extents = [.. Enumerable.Repeat(100.0, 12)];

        // No titles at all.
        FitScale.IsMonotone([PaginationAxis.Of(extents, first: 1)], Printable).ShouldBeTrue();

        // A band the area starts after: every strip pays the same deduction.
        FitScale.IsMonotone(
            [PaginationAxis.Of(extents, first: 5, titles: new PageBand(1, 2), titleExtents: [40.0, 20.0])],
            Printable).ShouldBeTrue();

        // A band the area starts at, whose extent fits the smallest budget in the range: strip 1
        // always carries the whole band, so every later strip pays it.
        FitScale.IsMonotone([PaginationAxis.Of(extents, first: 1, titles: new PageBand(1, 2))], Printable)
            .ShouldBeTrue();

        // The two shapes that are not: an area that starts BEFORE its band, where a strip beginning
        // inside the titles pays nothing and one beginning after them pays all of them…
        FitScale.IsMonotone([PaginationAxis.Of(extents, first: 1, titles: new PageBand(3, 4))], Printable)
            .ShouldBeFalse();

        // …and a band wider than the budget itself, which is OPEN-26's own counterexample.
        FitScale.IsMonotone(
            [PaginationAxis.Of([.. Enumerable.Repeat(600.0, 12)], first: 1, titles: new PageBand(1, 2))],
            Printable).ShouldBeFalse();
    }

    [Fact]
    public void The_search_answers_the_brute_force_scan_on_every_grid_these_tests_can_build()
    {
        // The DONE-WHEN of this change: binary search versus a linear scan of [10, 100], same answer
        // everywhere. The grids below span the monotone regime and the two shapes outside it, at
        // budgets from "fits at 100" through "cannot fit at 10", so both arms of LargestFitting run.
        int monotone = 0;
        int scanned = 0;
        int reached = 0;
        int refused = 0;

        foreach (IReadOnlyList<PaginationAxis> grid in Grids())
        {
            if (FitScale.IsMonotone(grid, Printable))
            {
                monotone++;
            }
            else
            {
                scanned++;
            }

            for (int target = 1; target <= 8; target++)
            {
                int? expected = Largest(grid, target);
                FitScale.LargestFitting(grid, Printable, target).ShouldBe(expected, Describe(grid, target));

                if (expected is null)
                {
                    refused++;
                }
                else
                {
                    reached++;
                }
            }
        }

        // Not vacuous: both arms ran, and both outcomes were reached.
        monotone.ShouldBeGreaterThan(0);
        scanned.ShouldBeGreaterThan(0);
        reached.ShouldBeGreaterThan(0);
        refused.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void The_resolved_scale_is_the_scan_answer_on_both_axes_at_once()
    {
        // The same cross-check one level up, over Resolve: the pair (sX, sY) from the oracle, its
        // min, and — where the min does not hold — step 7's drop to 10.
        int dropped = 0;

        foreach (IReadOnlyList<PaginationAxis> columns in Grids())
        {
            foreach (IReadOnlyList<PaginationAxis> rows in Grids())
            {
                if (rows.Count != columns.Count)
                {
                    continue;
                }

                foreach (int fw in Targets)
                {
                    foreach (int fh in Targets)
                    {
                        FitScaleResult fit = FitScale.Resolve(columns, Printable, fw, rows, Printable, fh);

                        int sX = fw == 0 ? 100 : Largest(columns, fw) ?? 10;
                        int sY = fh == 0 ? 100 : Largest(rows, fh) ?? 10;
                        int min = Math.Min(sX, sY);
                        bool holds = Meets(FitScale.Total(columns, Printable, min), fw)
                            && Meets(FitScale.Total(rows, Printable, min), fh);

                        fit.ScalePercent.ShouldBe(holds ? min : 10);
                        fit.TargetMet.ShouldBe(
                            Meets(fit.ColStrips, fw) && Meets(fit.RowBands, fh),
                            $"fw={fw} fh={fh}");

                        // The counts W3014 quotes are the ones at the scale the sheet proceeds at.
                        fit.ColStrips.ShouldBe(FitScale.Total(columns, Printable, fit.ScalePercent));
                        fit.RowBands.ShouldBe(FitScale.Total(rows, Printable, fit.ScalePercent));

                        if (!holds)
                        {
                            dropped++;
                        }
                    }
                }
            }
        }

        // Step 7's drop is reachable — outside the monotone regime min(sX, sY) really can miss a
        // target neither step 5 nor step 6 flagged, which is the half of the step the FS calls
        // impossible (OPEN-26).
        dropped.ShouldBeGreaterThan(0);
    }

    /// <summary>
    /// The grids <see cref="The_page_floor_is_never_above_the_pages_any_scale_in_the_range_yields"/>
    /// runs over: ordinary ones, both shapes a zero-extent entry makes, and both title regimes.
    /// </summary>
    private static IEnumerable<(string Name, PaginationAxis Columns, double Width, PaginationAxis Rows, double Height)> FloorCases()
    {
        yield return ("ordinary", Axis([108.75, 108.75, 108.75]), Printable, Axis([.. Enumerable.Repeat(15.0, 40)]), 733.89);
        yield return ("one entry", Axis([48.0]), Printable, Axis([15.0]), 733.89);

        // FS-12 §2 T17's rectangle, at the sizes the fixtures use.
        yield return (
            "T17",
            Axis([.. Enumerable.Repeat(48.0, 4096)]),
            Printable,
            Axis([.. Enumerable.Repeat(15.0, 8192)]),
            733.89);

        // OPEN-28: no printable body at all, with and without zero-extent entries.
        yield return ("empty body, hidden", Axis([0.0, 0.0, 0.0]), 0.0, Axis([0.0, 0.0, 0.0]), 0.0);
        yield return ("empty body, sized", Axis([48.0, 48.0]), 0.0, Axis([15.0, 15.0]), 0.0);
        yield return ("empty body, mixed", Axis([48.0, 0.0, 0.0, 48.0]), 0.0, Axis([0.0, 15.0, 0.0]), 0.0);

        // OPEN-25's second shape, and its transpose.
        yield return ("oversize then hidden", Axis([3000.0, 0.0, 0.0]), 100.0, Axis([10.0]), 100.0);
        yield return ("hidden then oversize", Axis([0.0, 0.0, 3000.0]), 100.0, Axis([10.0, 0.0]), 100.0);
        yield return ("255-char column", Axis([1342.5]), 44.0, Axis([.. Enumerable.Repeat(15.0, 20)]), 44.0);

        // Both title regimes, since AxisFloor picks its arm off IsMonotone.
        yield return (
            "titles, monotone",
            PaginationAxis.Of([108.75, 108.75, 108.75, 108.75], first: 1, titles: new PageBand(1, 1)),
            Printable,
            Axis([.. Enumerable.Repeat(15.0, 30)]),
            733.89);
        yield return (
            "titles, not monotone",
            PaginationAxis.Of([50.0, 30.0, 30.0, 35.0, 35.0], first: 1, titles: new PageBand(2, 3)),
            101.0,
            Axis([54.5, 54.5]),
            100.0);
    }

    /// <summary>Step 5's definition, transcribed: the largest of the ninety-one that fits, or none.</summary>
    private static int? Largest(IReadOnlyList<PaginationAxis> axes, int target)
    {
        foreach (int candidate in Candidates.Reverse())
        {
            if (FitScale.Total(axes, Printable, candidate) <= target)
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool Meets(long count, int target) => target == 0 || count <= target;

    /// <summary>The grids both cross-checks run over: monotone and not, at several budgets.</summary>
    private static IEnumerable<IReadOnlyList<PaginationAxis>> Grids()
    {
        double[] widths = [40.0, 108.75, 250.0, 600.0];
        foreach (double width in widths)
        {
            foreach (int count in (int[])[1, 3, 7, 20])
            {
                IReadOnlyList<double> extents = [.. Enumerable.Repeat(width, count)];

                yield return [PaginationAxis.Of(extents, first: 1)];

                if (count > 2)
                {
                    // Monotone with titles: the area starts at the band.
                    yield return [PaginationAxis.Of(extents, first: 1, titles: new PageBand(1, 1))];

                    // Not monotone: the area starts before the band.
                    yield return [PaginationAxis.Of(extents, first: 1, titles: new PageBand(2, 3))];

                    // Two areas, so §6.4's sum is exercised by the cross-check too.
                    yield return
                    [
                        PaginationAxis.Of(extents, first: 1),
                        PaginationAxis.Of(extents, first: 1, titles: new PageBand(2, 3)),
                    ];
                }
            }
        }

        // A hidden run inside the area — zero extents the walk carries at no cost (§6.3 step 1).
        yield return [PaginationAxis.Of([200.0, 0.0, 0.0, 200.0, 300.0, 0.0, 150.0], first: 1)];
    }

    private static string Describe(IReadOnlyList<PaginationAxis> grid, int target) =>
        $"areas={grid.Count} entries={grid[0].EntryCount} titles={grid[0].LastTitleIndex} target={target}";

    /// <summary>One area's axis from bare extents, starting at column 1 with no titles.</summary>
    private static PaginationAxis Axis(IEnumerable<double> extents) => PaginationAxis.Of([.. extents], first: 1);
}
