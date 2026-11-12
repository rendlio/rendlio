using System.Globalization;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §6.3 held to the properties its six steps state, over a family of axes and budgets, rather
/// than to a second copy of its walk.
/// </summary>
/// <remarks>
/// <para>
/// <c>PaginationAxisTests</c> pins each step on an axis chosen so that one step decides one
/// boundary. This class asks the converse: is there <em>any</em> axis on which
/// <see cref="PaginationAxis.Split"/> departs from the section. For every strip of every split it
/// checks what §6.3 says directly — the strips are non-empty, meet exactly and cover the area
/// (steps 1 and 6); a strip of two or more entries fits its <c>avail</c> within EPS (step 3); a
/// strip that is not the last could not have taken the next entry unless a manual break closed it
/// after its last (steps 3 and 5 — the walk never closes early); an entry that alone exceeds
/// <c>avail</c> is a strip of its own and is named to the caller exactly once (step 4); every
/// honoured break is a strip's last entry (step 5); and <see cref="PaginationAxis.Count"/> is the
/// same walk. <c>avail</c> is recomputed here from step 2's own formula, so a title deduction
/// applied on the wrong strips reddens as a strip that holds more than it may, or as one that
/// closed while the next entry still fit.
/// </para>
/// <para>
/// The axes come from a fixed linear congruential sequence written out below, so every run walks
/// the same axes and a failure names a reproducible one. Nothing here reads the clock or the
/// framework's random source, and a change to the sequence is a change to this file.
/// </para>
/// </remarks>
public sealed class PaginationInvariantTests
{
    /// <summary>A4 portrait's printable width with the Normal margins, the extent every §6 fixture paginates against.</summary>
    private const double Printable = 595.2755905511811 - 100.8;

    private static readonly IReadOnlySet<int> NoBreaks = new SortedSet<int>();

    /// <summary>Budgets from FS-03 OPEN-28's zero through a page's worth, at scale 100.</summary>
    private static readonly double[] Budgets = [0.0, 40.0, 100.0, 150.0, 250.0, Printable];

    [Fact]
    public void Every_split_is_the_partition_section_6_3_describes()
    {
        int strips = 0;
        int oversize = 0;
        foreach (Case current in Cases())
        {
            List<(int Index, double Extent)> reported = [];
            IReadOnlyList<PageBand> bands = current.Axis.Split(
                current.Budget,
                100,
                current.Breaks,
                (index, extent) => reported.Add((index, extent)));

            Check(current, bands, reported);
            strips += bands.Count;
            oversize += reported.Count;
        }

        // Not vacuous: the family reaches every arm — thousands of strips, and step 4 many times over.
        strips.ShouldBeGreaterThan(5_000);
        oversize.ShouldBeGreaterThan(200);
    }

    [Fact]
    public void The_counter_is_the_emitting_walk_without_breaks_on_every_axis_and_budget()
    {
        // §5.3 steps 5 and 6 search Count; §6.3 emits through Split. One walk, so one answer.
        int compared = 0;
        foreach (Case current in Cases().Where(static candidate => candidate.Breaks.Count == 0))
        {
            current.Axis.Count(current.Budget, 100)
                .ShouldBe(current.Axis.Split(current.Budget, 100, NoBreaks, oversize: null).Count, current.Describe());
            compared++;
        }

        compared.ShouldBeGreaterThan(1_000);
    }

    [Fact]
    public void Without_titles_the_count_never_falls_as_the_scale_rises_on_any_axis()
    {
        // The direction FS-03 OPEN-26 states, over the whole of §5.3's scale range and every axis
        // of the family: a larger s is a smaller budget, which cuts more strips or the same.
        int swept = 0;
        foreach ((ulong seed, int first, double[] extents) in Axes())
        {
            var axis = PaginationAxis.Of(extents, first);
            int previous = axis.Count(Printable, 10);
            for (int scale = 11; scale <= 400; scale++)
            {
                int count = axis.Count(Printable, scale);
                count.ShouldBeGreaterThanOrEqualTo(previous, $"seed {seed} at scale {scale}");
                previous = count;
            }

            swept++;
        }

        swept.ShouldBeGreaterThan(50);
    }

    [Fact]
    public void With_titles_the_count_never_falls_as_the_scale_rises_while_the_titles_fit_the_budget()
    {
        // FS-03 OPEN-26's sound regime, as its row argues it: while the title extent fits the budget
        // the strip that holds the titles is the first one whatever the budget, every later strip
        // pays the same deduction, and greedy packing of what is left under a larger capacity never
        // needs more strips. Swept over every scale whose budget still holds the titles; where the
        // titles alone exceed the budget the row itself records the counterexample.
        int swept = 0;
        foreach ((ulong seed, int first, double[] extents) in Axes().Where(static axis => axis.Extents.Length >= 3))
        {
            int titleLast = first + (int)(seed % (ulong)(extents.Length - 2));
            var axis = PaginationAxis.Of(extents, first, titles: new PageBand(first, titleLast));
            axis.LastTitleIndex.ShouldBe(titleLast);

            int previous = axis.Count(Printable, 10);
            for (int scale = 11; scale <= 400 && PaginationAxis.BudgetPt(Printable, scale) >= axis.TitleExtent; scale++)
            {
                int count = axis.Count(Printable, scale);
                count.ShouldBeGreaterThanOrEqualTo(
                    previous,
                    string.Create(CultureInfo.InvariantCulture, $"seed {seed}, titles {first}-{titleLast} ({axis.TitleExtent} pt) at scale {scale}"));
                previous = count;
            }

            swept++;
        }

        swept.ShouldBeGreaterThan(40);
    }

    /// <summary>§6.3's invariants over one split.</summary>
    private static void Check(Case current, IReadOnlyList<PageBand> bands, IReadOnlyList<(int Index, double Extent)> reported)
    {
        string where = current.Describe();
        PaginationAxis axis = current.Axis;

        // Steps 1 and 6: non-empty, meeting exactly, covering the area.
        bands.Count.ShouldBeGreaterThan(0, where);
        bands[0].First.ShouldBe(axis.First, where);
        bands[^1].Last.ShouldBe(axis.Last, where);

        List<(int Index, double Extent)> expectedOversize = [];
        for (int at = 0; at < bands.Count; at++)
        {
            PageBand band = bands[at];
            band.Last.ShouldBeGreaterThanOrEqualTo(band.First, where);
            if (at > 0)
            {
                band.First.ShouldBe(bands[at - 1].Last + 1, where);
            }

            // Step 2, recomputed from the section's formula rather than read off the walk.
            double avail = current.Budget - (band.First > axis.LastTitleIndex ? axis.TitleExtent : 0.0);
            double used = axis.Extent(band);

            if (band.Count > 1)
            {
                // Step 3: a strip that took a second entry never exceeds avail, within EPS.
                (used <= avail + LayoutConstants.Eps).ShouldBeTrue(
                    string.Create(CultureInfo.InvariantCulture, $"{where}: strip {band} holds {used} pt against avail {avail} pt"));
            }
            else if (used > avail + LayoutConstants.Eps)
            {
                // Step 4: alone, and the caller must have been told once.
                expectedOversize.Add((band.First, used));
            }

            if (at < bands.Count - 1)
            {
                // Steps 3 and 5: the strip closed only because the next entry would not fit, or
                // because a manual break sits after its last entry. Anything else closed early.
                double next = current.Extents[bands[at + 1].First - axis.First];
                bool overflow = used + next > avail + LayoutConstants.Eps;
                bool broken = current.Breaks.Contains(band.Last);
                (overflow || broken).ShouldBeTrue(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{where}: strip {band} closed although the next entry ({next} pt) still fit and no break follows it"));
            }
        }

        reported.ShouldBe(expectedOversize, where);

        // Step 5: every honoured break is the last entry of some strip.
        foreach (int position in current.Breaks.Where(position => position >= axis.First && position < axis.Last))
        {
            bands.ShouldContain(band => band.Last == position, $"{where}: break after {position}");
        }
    }

    private static IEnumerable<Case> Cases()
    {
        foreach ((ulong seed, int first, double[] extents) in Axes())
        {
            foreach ((PageBand? band, string titles) in TitleBands(seed, first, extents.Length))
            {
                var axis = PaginationAxis.Of(extents, first, band);
                foreach (double budget in Budgets)
                {
                    foreach ((IReadOnlySet<int> breaks, string kind) in BreakSets(seed, first, extents.Length))
                    {
                        yield return new Case(seed, extents, axis, budget, breaks, titles, kind);
                    }
                }
            }
        }
    }

    /// <summary>No titles; a band the area ends after; and a band the area ends inside, which repeats nothing.</summary>
    private static IEnumerable<(PageBand? Band, string Titles)> TitleBands(ulong seed, int first, int count)
    {
        yield return (null, "none");
        if (count >= 2)
        {
            int last = first + (int)(seed % (ulong)(count - 1));
            yield return (new PageBand(first, last), $"{first}-{last}");
        }

        yield return (new PageBand(first, first + count - 1), "the whole area (none repeat)");
    }

    /// <summary>No breaks; a break after every second entry; and a scattered set that reaches past the area's edge.</summary>
    private static IEnumerable<(IReadOnlySet<int> Breaks, string Kind)> BreakSets(ulong seed, int first, int count)
    {
        yield return (NoBreaks, "none");

        var everySecond = new SortedSet<int>(Enumerable.Range(first, count).Where(index => (index - first) % 2 == 1));
        yield return (everySecond, "after every second entry");

        // Positions at and past the edge are included on purpose: ManualBreaks filters them, and
        // the axis has to tolerate a set that was not filtered.
        var scattered = new SortedSet<int>();
        ulong state = Next(seed ^ 0x9E3779B97F4A7C15UL);
        for (int index = first; index <= first + count + 1; index++)
        {
            state = Next(state);
            if ((state >> 62) == 0)
            {
                scattered.Add(index);
            }
        }

        yield return (scattered, "after " + string.Join(",", scattered));
    }

    /// <summary>Seventy-two axes of one to sixteen entries, starting at columns 1 to 5.</summary>
    private static IEnumerable<(ulong Seed, int First, double[] Extents)> Axes()
    {
        for (ulong seed = 1; seed <= 72; seed++)
        {
            ulong state = Next(seed * 0x2545F4914F6CDD1DUL);
            int count = 1 + (int)(state >> 60);
            int first = 1 + (int)(seed % 5);
            yield return (seed, first, Extents(state, count));
        }
    }

    /// <summary>Extents drawn from the sequence: hidden entries, ordinary columns, and columns that exceed a page.</summary>
    private static double[] Extents(ulong state, int count)
    {
        double[] extents = new double[count];
        for (int at = 0; at < count; at++)
        {
            state = Next(state);
            int bucket = (int)(state >> 60);
            state = Next(state);
            double unit = (state >> 11) / (double)(1UL << 53);
            extents[at] = bucket switch
            {
                0 or 1 => 0.0,
                2 or 3 => Math.Round(600.0 * unit, 2),
                _ => Math.Round(5.0 + (95.0 * unit), 2),
            };
        }

        return extents;
    }

    /// <summary>Knuth's MMIX multiplier and increment: a fixed sequence, not a random source.</summary>
    private static ulong Next(ulong state) => unchecked((state * 6364136223846793005UL) + 1442695040888963407UL);

    private sealed record Case(
        ulong Seed,
        double[] Extents,
        PaginationAxis Axis,
        double Budget,
        IReadOnlySet<int> Breaks,
        string Titles,
        string BreakKind)
    {
        internal string Describe() => string.Create(
            CultureInfo.InvariantCulture,
            $"seed {Seed} from {Axis.First}: [{string.Join(", ", Extents.Select(static extent => extent.ToString(CultureInfo.InvariantCulture)))}], titles {Titles}, budget {Budget}, breaks {BreakKind}");
    }
}
