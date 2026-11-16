namespace Rendlio.Layout;

/// <summary>
/// What FS-03 §5.3 steps 2–7 settled for one fit-mode sheet: the scale, and the strip and band
/// totals at that scale against the sheet's two targets.
/// </summary>
/// <param name="ScalePercent">
/// §5.3's <c>s</c>: <c>min(sX, sY)</c> where each is the largest integer in [10, 100] whose axis
/// meets its target (steps 5–7), or <b>10</b> when a target is not met even there (step 7's "proceed
/// at <c>s = 10</c>").
/// </param>
/// <param name="ColStrips">
/// §6.4's sum of <c>CountColStrips(s)</c> across the sheet's print areas at
/// <paramref name="ScalePercent"/> — W3014's <c>{nx}</c>, and the strips §6.3 will cut.
/// </param>
/// <param name="RowBands">The same for the row bands — W3014's <c>{ny}</c>.</param>
/// <param name="TargetMet">
/// Whether both targets hold at <paramref name="ScalePercent"/>. <see langword="false"/> is step
/// 7's W3014: the sheet is emitted at 10 % on more pages than the file asked for.
/// </param>
internal sealed record FitScaleResult(int ScalePercent, long ColStrips, long RowBands, bool TargetMet);

/// <summary>
/// FS-03 §5.3 steps 2 and 4–7 — the scale search of fit-to-page mode, over the pure counters
/// <see cref="PaginationAxis.Count"/> of every print area on the sheet.
/// </summary>
/// <remarks>
/// <para>
/// <b>The steps, as §5.3 states them.</b> Step 2: <c>fw</c> and <c>fh</c> arrive with their defaults
/// applied (<see cref="PageSetupResolver"/>), <c>0</c> means that axis is unconstrained, and both
/// zero is <c>s = 100</c> with nothing searched. Step 4: fit never enlarges, so the range is
/// [<see cref="MinScalePercent"/>, <see cref="MaxScalePercent"/>]. Steps 5 and 6: <c>sX</c> is the
/// <em>largest</em> <c>s</c> in that range with <c>CountColStrips(s) ≤ fw</c>, where the count is
/// §6.4's sum across the sheet's areas — "Fit-mode strip/band counting (§5.3) sums across all
/// ranges" — and it is 10 when even 10 fails; <c>sY</c> the same over the row bands. Step 7:
/// <c>s = min(sX, sY)</c>, and if either axis still exceeds its target at that <c>s</c> the sheet
/// proceeds at 10 with W3014, whose <c>{nx}</c> and <c>{ny}</c> are the counts at the scale the
/// sheet is emitted at. Titles count inside every budget because the counter is §6.3's own walk
/// (§6.1, and <see cref="PaginationAxis"/>'s contract); manual breaks count nowhere because the
/// counter ignores them (step 3).
/// </para>
/// <para>
/// <b>Exact at every scale, and binary-searched only where that is provably sound — FS-03
/// OPEN-26.</b> Step 5 calls the count "monotone non-increasing in s, so binary-search". The row
/// records that the direction is reversed — a larger <c>s</c> is a smaller budget and cuts more
/// strips, so the count is non-<em>decreasing</em> and it is the predicate <c>Count(s) ≤ fw</c> that
/// is monotone — and that the premise fails where the titles alone exceed the budget. It fails in
/// one more shape, measured in <c>PaginationAxisTests</c>: an area that <em>starts before</em> its
/// title band. There a strip that begins inside the titles pays nothing while one that begins after
/// them pays all of them, and a larger budget can carry strip 1 past the band so that strip 2 pays a
/// deduction strip 2 under the smaller budget never did — two strips at budget 100 and three at
/// 110 with a 60 pt title band that fits either budget with room to spare. So the search is a
/// binary search only where the count is monotone on every axis it sums — no titles; titles the
/// area starts after, where every strip pays the same deduction; or titles the area starts at or
/// inside whose extent fits the budget at 100 %, hence at every smaller scale, so that strip 1
/// always carries the whole band and every later strip pays it — and a scan of the ninety-one
/// candidates everywhere else. The two agree wherever both are sound, which
/// <c>FitScaleTests</c> pins against a brute-force scan over every grid it can build, and the
/// scan is the definition of step 5's "largest integer" rather than an approximation of it. Which
/// of the row's two dispositions the FS owner rules is still open; this is (a), with the regime
/// corrected, and the row says so.
/// </para>
/// <para>
/// <b>Step 7's parenthetical is a theorem only in that regime.</b> "Only possible when step 5/6
/// flagged" assumes <c>Count(min(sX, sY)) ≤ fw</c> whenever <c>Count(sX) ≤ fw</c>, which is
/// monotonicity again. Outside the regime <c>min(sX, sY)</c> can exceed a target neither step
/// flagged, and step 7's drop to 10 runs there too. <see cref="FitScaleResult.TargetMet"/> is then
/// read off the counts <em>at 10</em> rather than at <c>min(sX, sY)</c>, so W3014 describes the
/// document and not the scale that was passed over: the drop can land inside both targets — a
/// profile that dips at 100, peaks at <c>sY</c> and dips again at 10 does exactly that, and
/// <c>FitScaleTests</c> builds one — and a warning reading "target 2x1 unreachable at 10%; emitting
/// 1x1 pages" would be contradicted by its own numbers. The FS states no rule for a corner it calls
/// impossible; of the two readings this is the one that cannot publish a false entry, and the row
/// records it. A joint search for the largest <c>s</c> meeting both targets would be the exact
/// generalisation, for the FS owner to rule on; nothing here implements that.
/// </para>
/// <para>
/// <b>Bounded whatever the targets say (G1 criterion 3).</b> The targets are compared and never
/// iterated: <c>fitToWidth = int.MaxValue</c> is met at 100 by the first probe, and <c>1 × 1</c>
/// over a sheet that cannot fit at 10 is refused after the second. Between those a binary search
/// costs at most seven counts per axis and a scan at most ninety-one, each count one pass over the
/// axis (<see cref="PaginationAxis.Count"/>), so the whole search is at most
/// <c>2 × 91 × Σ area extents</c> steps — on the addressable sheet, FS-01 §4.2's 16 384 columns and
/// 1 048 576 rows — and allocates nothing. Sums are <see cref="long"/>s: a union of many whole-sheet
/// areas can carry more strips than an <see cref="int"/>.
/// </para>
/// <para>
/// <b>Pure.</b> A function of the axes, the two printable extents and the two targets (FS-03 §1,
/// FS-00 §3 R4); the report is written by the caller, at the decision, with what this returns.
/// </para>
/// </remarks>
internal static class FitScale
{
    /// <summary>§5.3 step 4's floor: fit never goes below <b>10</b> %, the same bound step 1 clamps to.</summary>
    internal const int MinScalePercent = PageSetupResolver.MinScalePercent;

    /// <summary>§5.3 step 4's ceiling: fit never enlarges, so <b>100</b> % is the largest candidate.</summary>
    /// <remarks>
    /// Spelled out rather than aliased to <see cref="PageSetupResolver.DefaultScalePercent"/>, which
    /// is also 100 for an unrelated reason — <c>@scale</c>'s schema default, which step 1 reads and
    /// this branch never does. <see cref="MinScalePercent"/> <em>is</em> an alias because there the
    /// two really are one fact: §5.3's single 10 % floor, clamped to by step 1 and searched down to
    /// by step 4.
    /// </remarks>
    internal const int MaxScalePercent = 100;

    /// <summary>§5.3 step 2's spelling of "that axis is unconstrained": a target of <b>0</b>.</summary>
    internal const int Unconstrained = 0;

    /// <summary>How many integer scales steps 5 and 6 can choose between: 10 through 100 inclusive.</summary>
    internal const int CandidateCount = MaxScalePercent - MinScalePercent + 1;

    /// <summary>§5.3 steps 2 and 4–7 for one sheet.</summary>
    /// <param name="columns">The column axis of each print area, in §4.1's order.</param>
    /// <param name="printableWidthPt">§5.4's printable width at scale 1, in points.</param>
    /// <param name="fitToWidth">§5.3 step 2's <c>fw</c>, defaults applied; <see cref="Unconstrained"/> for none.</param>
    /// <param name="rows">The row axis of each print area, parallel to <paramref name="columns"/>.</param>
    /// <param name="printableHeightPt">§5.4's printable height at scale 1, in points.</param>
    /// <param name="fitToHeight">§5.3 step 2's <c>fh</c>, on the same terms.</param>
    /// <returns>The scale and the counts at it.</returns>
    /// <exception cref="ArgumentNullException">Either list is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The two lists are not the same length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// There is no area, a target is negative — <c>@fitToWidth</c> is an <c>xsd:unsignedInt</c> and
    /// FS-01's reader admits no sign, so a negative never arrives from a file — or a printable extent
    /// is not finite.
    /// </exception>
    internal static FitScaleResult Resolve(
        IReadOnlyList<PaginationAxis> columns,
        double printableWidthPt,
        int fitToWidth,
        IReadOnlyList<PaginationAxis> rows,
        double printableHeightPt,
        int fitToHeight)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfZero(columns.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(fitToWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(fitToHeight);
        if (rows.Count != columns.Count)
        {
            throw new ArgumentException("Each print area contributes one column axis and one row axis.", nameof(rows));
        }

        int scale;
        if (fitToWidth == Unconstrained && fitToHeight == Unconstrained)
        {
            // Step 2: "Both 0 → s = 100." Nothing is searched.
            scale = MaxScalePercent;
        }
        else
        {
            // Steps 5 and 6, each on its own axis; an unconstrained axis is 100 and a target not met
            // even at 10 is 10 "and flag" — the flag being that step 7 finds the axis over its
            // target at the final scale.
            int sX = fitToWidth == Unconstrained ? MaxScalePercent : LargestFitting(columns, printableWidthPt, fitToWidth) ?? MinScalePercent;
            int sY = fitToHeight == Unconstrained ? MaxScalePercent : LargestFitting(rows, printableHeightPt, fitToHeight) ?? MinScalePercent;

            // Step 7.
            scale = Math.Min(sX, sY);
        }

        long strips = Total(columns, printableWidthPt, scale);
        long bands = Total(rows, printableHeightPt, scale);
        if (!Meets(strips, fitToWidth) || !Meets(bands, fitToHeight))
        {
            if (scale != MinScalePercent)
            {
                // Step 7's "proceed at s = 10", reached without either step flagging — the regime the
                // type's remarks describe under OPEN-26. W3014 quotes what is emitted, so the counts
                // are re-taken at the scale the sheet proceeds at.
                scale = MinScalePercent;
                strips = Total(columns, printableWidthPt, scale);
                bands = Total(rows, printableHeightPt, scale);
            }
        }

        // Read off the counts this returns, and after the drop rather than before it, so that
        // TargetMet always describes the document the sheet is emitted as. Taking it at
        // min(sX, sY) instead lets the two disagree outside the monotone regime: a profile that
        // dips at 100, peaks at sY and dips again at 10 would raise W3014 — "target 1x1
        // unreachable at 10%; emitting 1x1 pages" — over a document that met the target, and
        // grade F-LAY-fit approximated for a faithful page count. Step 7 calls that corner
        // impossible and so states no rule for it (OPEN-26); of the two readings this is the one
        // that cannot publish a warning contradicted by its own numbers.
        bool met = Meets(strips, fitToWidth) && Meets(bands, fitToHeight);
        return new FitScaleResult(scale, strips, bands, met);
    }

    /// <summary>
    /// §5.3 step 5 (or 6) on one axis: the largest integer scale in [10, 100] at which the summed
    /// count is within <paramref name="target"/>, or <see langword="null"/> when 10 itself is not.
    /// </summary>
    /// <param name="axes">The axis of each print area on this side.</param>
    /// <param name="printablePt">The printable extent at scale 1, in points.</param>
    /// <param name="target">The target, at least 1 — <see cref="Unconstrained"/> is the caller's case.</param>
    /// <returns>The scale, or <see langword="null"/> when no scale in the range meets the target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="axes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is below 1.</exception>
    /// <remarks>
    /// A binary search where <see cref="IsMonotone"/> holds for every axis, a descending scan
    /// otherwise; both answer the same question and <c>FitScaleTests</c> holds them to the same
    /// answer. The two end points are probed first in either case, so the common sheet — one that
    /// fits at 100 — costs one count, and the hostile one — that cannot fit at 10 — costs two.
    /// </remarks>
    internal static int? LargestFitting(IReadOnlyList<PaginationAxis> axes, double printablePt, int target)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentOutOfRangeException.ThrowIfLessThan(target, 1);

        if (Meets(Total(axes, printablePt, MaxScalePercent), target))
        {
            return MaxScalePercent;
        }

        if (!Meets(Total(axes, printablePt, MinScalePercent), target))
        {
            return null;
        }

        if (IsMonotone(axes, printablePt))
        {
            // The predicate is true at `fits` and false at `fails`, and monotone between them: true
            // up to some scale, false above it. Close the gap to one.
            int fits = MinScalePercent;
            int fails = MaxScalePercent;
            while (fails - fits > 1)
            {
                int middle = fits + ((fails - fits) / 2);
                if (Meets(Total(axes, printablePt, middle), target))
                {
                    fits = middle;
                }
                else
                {
                    fails = middle;
                }
            }

            return fits;
        }

        // Where the count can fall as the scale rises, "the largest s with Count(s) ≤ target" is
        // found by asking every candidate from the top; the first that fits is the answer, and 10
        // is known to.
        for (int candidate = MaxScalePercent - 1; candidate > MinScalePercent; candidate--)
        {
            if (Meets(Total(axes, printablePt, candidate), target))
            {
                return candidate;
            }
        }

        return MinScalePercent;
    }

    /// <summary>
    /// Whether <see cref="PaginationAxis.Count"/> is non-decreasing in the scale on every one of
    /// <paramref name="axes"/> — the regime in which a binary search over §5.3's range is exact.
    /// </summary>
    /// <param name="axes">The axes whose counts are summed.</param>
    /// <param name="printablePt">The printable extent at scale 1: the smallest budget the range reaches.</param>
    /// <returns><see langword="true"/> when the sum of the counts is monotone over [10, 100].</returns>
    /// <exception cref="ArgumentNullException"><paramref name="axes"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// Per axis, one of three shapes, each argued in the type's remarks: no titles; a title band the
    /// area starts after, so every strip pays the same deduction; or a title band the area starts at
    /// or inside, beginning no later than the area does, whose extent fits the budget at 100 % — so
    /// strip 1 carries the whole band at every scale in the range and every later strip pays it.
    /// An area that starts <em>before</em> its band is not monotone, and neither is a band wider
    /// than the budget (OPEN-26's own counterexample). A sum of non-decreasing counts is
    /// non-decreasing, so the sheet is monotone when each of its areas is.
    /// </para>
    /// <para>
    /// Strict <c>≤</c> on the extent, with no EPS: the regime test may be narrower than the truth
    /// and stay correct, because its only consequence is a scan instead of a search.
    /// </para>
    /// </remarks>
    internal static bool IsMonotone(IReadOnlyList<PaginationAxis> axes, double printablePt)
    {
        ArgumentNullException.ThrowIfNull(axes);

        foreach (PaginationAxis axis in axes)
        {
            if (axis.LastTitleIndex == 0 || axis.LastTitleIndex < axis.First)
            {
                continue;
            }

            if (axis.FirstTitleIndex <= axis.First && axis.TitleExtent <= printablePt)
            {
                continue;
            }

            return false;
        }

        return true;
    }

    /// <summary>
    /// A lower bound on the pages one print area yields at <em>every</em> scale §5.3 step 4 admits —
    /// the FS-12 §5 charge a fit-mode area can already justify before the search has run.
    /// </summary>
    /// <param name="columns">The area's column axis.</param>
    /// <param name="printableWidthPt">§5.4's printable width at scale 1, in points.</param>
    /// <param name="rows">The area's row axis.</param>
    /// <param name="printableHeightPt">§5.4's printable height at scale 1, in points.</param>
    /// <returns>The floor, at least 1.</returns>
    /// <exception cref="ArgumentNullException">Either axis is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>Why a floor exists at all.</b> FS-12 §5 charges the page cap "per print area before its
    /// pages are materialised", so that a breaching area "allocates nothing beyond its grid and its
    /// two axis passes — linear in <em>the area's</em> extent, not in the product". Fit mode cannot
    /// charge the exact count there, because §6.4 sums the counting across every range and the scale
    /// does not exist until the last area has been measured. It can charge this, which is exact
    /// enough to refuse FS-12 §2 T17 on the first area: <see cref="SheetPaginator"/> commits it as
    /// each area is measured and commits only the remainder once the scale is known, so the total is
    /// the true page count on every run that is not refused, and on one that is refused it is what
    /// FS-12 §5 already says the number is — "a lower bound on what the workbook would have printed".
    /// </para>
    /// <para>
    /// <b>Why it is sound — read off the counter, never argued beside it.</b> Each axis contributes
    /// the smallest <see cref="PaginationAxis.Count"/> any scale in the range produces, so it is by
    /// construction no larger than the count at the scale the search will settle on; and since
    /// <c>min(strips) × min(bands) ≤ strips(s) × bands(s)</c> for every <c>s</c>, so is the product.
    /// <b>Low is safe and high is not</b>: a floor above the truth would make
    /// <see cref="SheetPaginator"/> commit a negative remainder, and would refuse a workbook the cap
    /// admits, quoting a page count the document never had.
    /// </para>
    /// <para>
    /// An earlier version derived the bound from the axis extent instead — <c>E / budget(10)</c>,
    /// floored — and was wrong in both of the shapes a <b>zero-extent</b> entry makes, because
    /// §6.3 step 4's test is <c>extent &gt; avail + EPS</c> and a hidden column is not oversize
    /// however small the budget: consecutive zero-extent entries share a strip rather than taking
    /// one each (so an empty printable body, FS-03 OPEN-28, is not "one strip per entry"), and an
    /// oversize entry with hidden ones behind it is fewer strips than entries (FS-03 OPEN-25's
    /// second shape, <c>[3000, 0, 0]</c> being two strips and not three). The counter has always
    /// known both; nothing else needs to.
    /// </para>
    /// </remarks>
    internal static long PageFloor(
        PaginationAxis columns,
        double printableWidthPt,
        PaginationAxis rows,
        double printableHeightPt)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        return PageBudget.Pages(AxisFloor(columns, printableWidthPt), AxisFloor(rows, printableHeightPt));
    }

    /// <summary>The fewest strips or bands one axis is cut into at any scale in [10, 100].</summary>
    /// <param name="axis">The axis.</param>
    /// <param name="printablePt">The printable extent at scale 1, in points.</param>
    /// <returns>The minimum of <see cref="PaginationAxis.Count"/> over the range; at least 1.</returns>
    private static int AxisFloor(PaginationAxis axis, double printablePt)
    {
        if (IsMonotone([axis], printablePt))
        {
            // Non-decreasing in the scale throughout the range, so the smallest scale carries the
            // smallest count and one pass settles it — the case every axis without titles is in,
            // FS-12 §2 T17's included.
            return axis.Count(printablePt, MinScalePercent);
        }

        // Outside the regime the count can fall as the scale rises, so the minimum is found by
        // asking every candidate — the same ninety-one passes the search itself falls back to on
        // this axis, spent here only for a sheet whose titles put it outside the regime.
        int fewest = axis.Count(printablePt, MinScalePercent);
        for (int candidate = MinScalePercent + 1; candidate <= MaxScalePercent; candidate++)
        {
            int count = axis.Count(printablePt, candidate);
            if (count < fewest)
            {
                fewest = count;
            }
        }

        return fewest;
    }

    /// <summary>§6.4's sum of one side's counts across the sheet's areas at one scale.</summary>
    /// <param name="axes">The axis of each area.</param>
    /// <param name="printablePt">The printable extent at scale 1, in points.</param>
    /// <param name="scalePercent">The candidate scale.</param>
    /// <returns>The total, as a <see cref="long"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="axes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="PaginationAxis.BudgetPt"/>.</exception>
    internal static long Total(IReadOnlyList<PaginationAxis> axes, double printablePt, int scalePercent)
    {
        ArgumentNullException.ThrowIfNull(axes);

        long total = 0;
        foreach (PaginationAxis axis in axes)
        {
            total += axis.Count(printablePt, scalePercent);
        }

        return total;
    }

    /// <summary>Step 5's predicate: an unconstrained axis is always met; a constrained one when the count is within its target.</summary>
    private static bool Meets(long count, int target) => target == Unconstrained || count <= target;
}
