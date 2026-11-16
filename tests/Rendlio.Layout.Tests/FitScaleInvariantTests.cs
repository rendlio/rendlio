using System.Globalization;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §5.3's search held to the three properties its correctness rests on, over a family of axes
/// and budgets rather than over a list of shapes.
/// </summary>
/// <remarks>
/// <para>
/// <c>FitScaleTests</c> pins each step of §5.3 on an axis chosen so that one step decides one
/// number, and cross-checks the search against a scan on the grids it builds. This class asks the
/// converse of the claims that are not about one number and cannot be read off one shape: is there
/// <em>any</em> axis in the family on which the regime test, the page floor or the search departs
/// from what §5.3 and FS-12 §5 promise.
/// </para>
/// <para>
/// <b>The regime test is a promise about every axis, not about five.</b>
/// <see cref="FitScale.IsMonotone"/> decides whether step 5 is answered by a binary search, and a
/// binary search over a count that dips returns a scale the section did not ask for. So wherever
/// the predicate says yes, the count is walked at all ninety-one candidates and held
/// non-decreasing. The family carries the shape FS-03 OPEN-26 records as the one the predicate must
/// say no to — an area that starts <em>before</em> its title band, at the extents and budget the row
/// measures — so a predicate weakened to <see langword="true"/> reddens here rather than in
/// whichever fixture happens to be built that way. <c>PaginationInvariantTests</c> sweeps the same
/// direction for §6.3's own counter, but only over bands that begin at the area's first entry: the
/// shape OPEN-26 added is outside its family by construction.
/// </para>
/// <para>
/// <b>The page floor is a promise in one direction.</b> <see cref="SheetPaginator"/> commits it
/// while measuring and <c>pageCount − floor</c> once the axes are cut, so a floor above the truth is
/// a negative <see cref="PageBudget.Commit(long)"/> — a crash rather than FS-12 §10's refusal — and,
/// below the cap, a workbook refused for pages it never had. Low is safe and high is not, so the
/// sweep is one-sided; that a floor of a flat <c>1</c> would satisfy it is why the counting beside
/// it asserts the floor does real work.
/// </para>
/// <para>
/// The family is a fixed cross product written out below — no clock, no random source (FS-00 §3 R4)
/// — so every run walks the same axes and a failure names one reproducible (shape, titles, budget).
/// </para>
/// </remarks>
public sealed class FitScaleInvariantTests
{
    /// <summary>A4 portrait's printable width — the extent every §6 fixture paginates against.</summary>
    private const double Printable = PaginationFixtures.PrintableWidthPt;

    /// <summary>Budgets from FS-03 OPEN-28's zero through a page's worth, at scale 100.</summary>
    private static readonly double[] Budgets = [0.0, 44.0, 101.0, 250.0, Printable];

    /// <summary>The extent patterns the family is built from, each in sheet-space points.</summary>
    private static readonly (string Name, double[] Extents)[] Shapes =
    [
        ("one", [108.75]),
        ("uniform-small", [40.0, 40.0, 40.0, 40.0, 40.0, 40.0, 40.0]),
        ("uniform-column", [108.75, 108.75, 108.75, 108.75, 108.75, 108.75]),
        ("uniform-wide", [250.0, 250.0, 250.0, 250.0]),
        ("each-oversize", [600.0, 600.0, 600.0]),
        ("hidden-run", [200.0, 0.0, 0.0, 200.0, 300.0, 0.0, 150.0]),
        ("oversize-first", [3000.0, 100.0, 100.0, 0.0, 100.0]),
        ("oversize-last", [100.0, 100.0, 0.0, 100.0, 3000.0]),
        ("ascending", [10.0, 20.0, 40.0, 80.0, 160.0, 320.0]),
        ("descending", [320.0, 160.0, 80.0, 40.0, 20.0, 10.0]),
        ("all-hidden", [0.0, 0.0, 0.0, 0.0]),

        // FS-03 OPEN-26's second counterexample, at the extents the row and PaginationAxisTests
        // measure it with: against the 101 pt budget below, this axis with its band at 2-3 counts
        // two strips at s = 100, three at s = 91 and one at s = 10. It is in the family so that the
        // sweep provably reaches a count that falls as the scale rises.
        ("open-26", [50.0, 30.0, 30.0, 35.0, 35.0]),
    ];

    /// <summary>§5.3 step 4's range, as the oracle enumerates it.</summary>
    private static IEnumerable<int> Candidates =>
        Enumerable.Range(FitScale.MinScalePercent, FitScale.CandidateCount);

    [Fact]
    public void Wherever_the_regime_test_admits_a_binary_search_the_count_never_falls_as_the_scale_rises()
    {
        int monotone = 0;
        int scanned = 0;
        int dipped = 0;

        foreach ((string name, PaginationAxis axis, double budget) in Family())
        {
            int[] counts = [.. Candidates.Select(scale => axis.Count(budget, scale))];
            bool falls = false;
            for (int at = 1; at < counts.Length; at++)
            {
                falls |= counts[at] < counts[at - 1];
            }

            if (FitScale.IsMonotone([axis], budget))
            {
                monotone++;
                falls.ShouldBeFalse(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{name}: admitted a binary search over counts [{string.Join(", ", counts)}]"));
            }
            else
            {
                scanned++;
                if (falls)
                {
                    dipped++;
                }
            }
        }

        // Not vacuous in either direction: the predicate admits most of the family, refuses part of
        // it, and what it refuses really does include an axis whose count falls — so neither a
        // predicate stuck at true nor one stuck at false passes this.
        monotone.ShouldBeGreaterThan(100);
        scanned.ShouldBeGreaterThan(10);
        dipped.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void The_page_floor_is_at_or_below_the_pages_every_scale_in_the_range_yields()
    {
        (string Name, PaginationAxis Axis, double Budget)[] family = [.. Family()];
        int checks = 0;
        int working = 0;
        int attained = 0;

        for (int at = 0; at < family.Length; at++)
        {
            (string columnName, PaginationAxis columns, double width) = family[at];

            // Paired with a different member of the family, so the two axes of a page are not the
            // same shape at the same budget — a floor that happened to be right on square grids
            // alone would not be caught by pairing an axis with itself.
            (string rowName, PaginationAxis rows, double height) = family[(at + 7) % family.Length];
            string where = $"{columnName} x {rowName}";

            long floor = FitScale.PageFloor(columns, width, rows, height);
            floor.ShouldBeGreaterThanOrEqualTo(1L, where);
            if (floor > 1)
            {
                working++;
            }

            foreach (int scale in Candidates)
            {
                long pages = (long)columns.Count(width, scale) * rows.Count(height, scale);
                floor.ShouldBeLessThanOrEqualTo(
                    pages,
                    string.Create(CultureInfo.InvariantCulture, $"{where} at s={scale}: floor {floor} over {pages} pages"));
                if (floor == pages)
                {
                    attained++;
                }

                checks++;
            }
        }

        checks.ShouldBe(family.Length * FitScale.CandidateCount);

        // Not vacuous: `≤` alone is satisfied by a floor of a flat 1, so the sweep also asks that
        // the floor is above 1 on many pairs and is reached exactly on many scales — a bound that
        // is both non-trivial and not slack everywhere.
        working.ShouldBeGreaterThan(50);
        attained.ShouldBeGreaterThan(50);
    }

    [Fact]
    public void The_search_answers_a_scan_of_the_ninety_one_candidates_on_every_axis_of_the_family()
    {
        (string Name, PaginationAxis Axis, double Budget)[] family = [.. Family()];
        int reached = 0;
        int refused = 0;

        for (int at = 0; at < family.Length; at++)
        {
            (string name, PaginationAxis axis, double budget) = family[at];

            // One area, and — at the same budget — two, because §6.4 sums the counting across every
            // range and a search that shortcut on the first area would answer both alike here.
            PaginationAxis second = family[(at + 3) % family.Length].Axis;
            IReadOnlyList<PaginationAxis>[] grids = [[axis], [axis, second]];

            foreach (IReadOnlyList<PaginationAxis> grid in grids)
            {
                foreach (int target in (int[])[1, 2, 5])
                {
                    string where = string.Create(
                        CultureInfo.InvariantCulture, $"{name} over {grid.Count} area(s), target {target}");

                    int? expected = Scan(grid, budget, target);
                    FitScale.LargestFitting(grid, budget, target).ShouldBe(expected, where);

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
        }

        // Both outcomes of step 5 are reached — a target some scale in the range meets, and one no
        // scale does.
        reached.ShouldBeGreaterThan(0);
        refused.ShouldBeGreaterThan(0);
    }

    /// <summary>Step 5's definition, transcribed: the largest of the ninety-one that fits, or none.</summary>
    private static int? Scan(IReadOnlyList<PaginationAxis> axes, double printablePt, int target)
    {
        foreach (int candidate in Candidates.Reverse())
        {
            if (FitScale.Total(axes, printablePt, candidate) <= target)
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Every (shape, title band, budget) the sweeps run over.</summary>
    private static IEnumerable<(string Name, PaginationAxis Axis, double Budget)> Family()
    {
        foreach ((string shape, double[] extents) in Shapes)
        {
            foreach ((string titles, PaginationAxis axis) in Axes(extents))
            {
                foreach (double budget in Budgets)
                {
                    yield return (
                        string.Create(CultureInfo.InvariantCulture, $"{shape}/{titles} at {budget} pt"),
                        axis,
                        budget);
                }
            }
        }
    }

    /// <summary>
    /// One extent pattern as every position §6.1 can put a title band in relative to the area: none,
    /// before it, at its first entry, across its first entry, and after it.
    /// </summary>
    private static IEnumerable<(string Titles, PaginationAxis Axis)> Axes(double[] extents)
    {
        // No titles: every strip has the same budget, the regime's simplest member.
        yield return ("no-titles", PaginationAxis.Of(extents, first: 1));

        // A band the area starts AFTER, so every strip pays the same deduction whatever the scale…
        yield return (
            "area-after-band",
            PaginationAxis.Of(extents, first: 5, titles: new PageBand(1, 2), titleExtents: [30.0, 30.0]));

        // …including one no budget in the range holds, where every entry is its own strip.
        yield return (
            "area-after-wide-band",
            PaginationAxis.Of(extents, first: 5, titles: new PageBand(1, 2), titleExtents: [600.0, 600.0]));

        if (extents.Length >= 2)
        {
            // A band that is the area's own first entry.
            yield return ("band-at-first", PaginationAxis.Of(extents, first: 1, titles: new PageBand(1, 1)));
        }

        if (extents.Length >= 3)
        {
            yield return ("band-at-first-two", PaginationAxis.Of(extents, first: 1, titles: new PageBand(1, 2)));

            // A band that begins before the area and ends inside it: strip 1 pays nothing and every
            // later strip pays all of it — monotone only while the band fits the budget at 100 %.
            yield return (
                "area-inside-band",
                PaginationAxis.Of(extents, first: 2, titles: new PageBand(1, 3), titleExtents: [30.0]));
            yield return (
                "area-inside-wide-band",
                PaginationAxis.Of(extents, first: 2, titles: new PageBand(1, 3), titleExtents: [900.0]));
        }

        if (extents.Length >= 4)
        {
            // FS-03 OPEN-26's second shape: the area starts BEFORE its band, so which strip pays the
            // deduction depends on how far the first one reaches — and that moves with the budget.
            yield return ("area-before-band", PaginationAxis.Of(extents, first: 1, titles: new PageBand(2, 3)));
        }
    }
}
