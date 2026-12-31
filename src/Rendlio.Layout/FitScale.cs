namespace Rendlio.Layout;

/// <summary>What FS-03 §5.3 settled for one fitted sheet.</summary>
/// <param name="ScalePercent">The scale the sheet prints at.</param>
/// <param name="ColStrips">The pages side by side at that scale: those of the area that has most of them.</param>
/// <param name="RowBands">The pages one below the other, on the same terms.</param>
/// <param name="TargetMet">
/// Whether the search ended before its floor of 10 %, or both counts are within the targets there.
/// <see langword="false"/> is W3014.
/// </param>
/// <param name="TitlesFillThePage">
/// Whether no column or row fits beside the titles of an axis that is fitted to two pages or more: how far Excel
/// shrinks such a sheet is not known (OPEN-65).
/// </param>
internal sealed record FitScaleResult(int ScalePercent, long ColStrips, long RowBands, bool TargetMet, bool TitlesFillThePage = false);

/// <summary>FS-03 §5.3: the scale Excel prints a sheet at that is fitted to a number of pages.</summary>
/// <remarks>
/// <para>
/// <b>Excel does not look for the largest scale that fits.</b> It starts at 100 % and, as long as the sheet
/// takes too much of the wanted pages, guesses the next scale from what the pages of this one leave free: the
/// paper of the wanted pages, over the sheet and as much waste per page as the full pages have now. The guess is
/// a whole percent, and it always goes down, so the sheet is often smaller than it would have to be.
/// </para>
/// <para>
/// <b>Repeated titles count once for every wanted page,</b> whether a page repeats them or not, and besides as the
/// columns or rows they are. What the pages leave free is taken from them as they print: only a page that begins
/// behind the titles has less room.
/// </para>
/// <para>
/// <b>Everything here is in whole printer pixels,</b> as the page is: a guess that is one pixel off can end at
/// another scale.
/// </para>
/// <para>
/// <b>Bounded whatever a file says.</b> Every round lowers the scale by at least one percent, so there are at most
/// ninety, each one pass over the axis; the targets are multiplied and never iterated.
/// </para>
/// </remarks>
internal static class FitScale
{
    /// <summary>The floor: fit never goes below <b>10</b> %, the same bound §5.3 step 1 clamps to.</summary>
    internal const int MinScalePercent = PageSetupResolver.MinScalePercent;

    /// <summary>The ceiling: fit never enlarges.</summary>
    internal const int MaxScalePercent = 100;

    /// <summary>A target of <b>0</b>: that axis is left free.</summary>
    internal const int Unconstrained = 0;

    /// <summary>§5.3 for one sheet.</summary>
    /// <param name="columns">The column axis of each print area, in §4.1's order.</param>
    /// <param name="widthPt">What §6.3 may fill of the printable width at 100 %, in points.</param>
    /// <param name="fitToWidth"><c>@fitToWidth</c>, defaults applied; <see cref="Unconstrained"/> for none.</param>
    /// <param name="rows">The row axis of each print area, parallel to <paramref name="columns"/>.</param>
    /// <param name="heightPt">What §6.3 may fill of the printable height at 100 %, in points.</param>
    /// <param name="fitToHeight"><c>@fitToHeight</c>, on the same terms.</param>
    /// <param name="headings">The printed row numbers and column letters, or <see langword="null"/>.</param>
    /// <param name="titleColumns">The repeated columns of the sheet, or <see langword="null"/>.</param>
    /// <param name="titleRows">Its repeated rows, or <see langword="null"/>.</param>
    /// <returns>The scale and the pages at it.</returns>
    /// <remarks>
    /// The targets hold for <b>each</b> print area and not for all of them together, and every page of the sheet
    /// has one scale: the smallest any area asks for on either axis (measured).
    /// </remarks>
    /// <exception cref="ArgumentNullException">Either list is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The two lists are not the same length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There is no area, a target is negative, or an extent is not finite.</exception>
    internal static FitScaleResult Resolve(
        IReadOnlyList<PaginationAxis> columns,
        double widthPt,
        int fitToWidth,
        IReadOnlyList<PaginationAxis> rows,
        double heightPt,
        int fitToHeight,
        PrintHeadings? headings = null,
        FitTitles? titleColumns = null,
        FitTitles? titleRows = null)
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

        int scale = MaxScalePercent;
        for (int area = 0; area < columns.Count; area++)
        {
            scale = Math.Min(scale, Search(columns[area], widthPt, fitToWidth, headings?.WidthPx(MaxScalePercent) ?? 0, titleColumns));
            scale = Math.Min(scale, Search(rows[area], heightPt, fitToHeight, headings?.HeightPx(MaxScalePercent) ?? 0, titleRows));
        }

        long strips = Most(columns, PageGeometry.Beside(widthPt, headings?.WidthPx(scale)), scale);
        long bands = Most(rows, PageGeometry.Beside(heightPt, headings?.HeightPx(scale)), scale);
        bool met = scale > MinScalePercent || (Meets(strips, fitToWidth) && Meets(bands, fitToHeight));
        return new FitScaleResult(
            scale, strips, bands, met, FillThePage(titleColumns, widthPt, fitToWidth) || FillThePage(titleRows, heightPt, fitToHeight));
    }

    /// <summary>The scale one axis of one print area ends at.</summary>
    /// <param name="axis">The axis.</param>
    /// <param name="pagePt">What §6.3 may fill of the page at 100 %, in points.</param>
    /// <param name="target">The pages the file asks for, or <see cref="Unconstrained"/>.</param>
    /// <param name="headingPx">What the printed row numbers or column letters take at 100 %, in printer pixels.</param>
    /// <param name="titles">The repeated columns or rows of the sheet, or <see langword="null"/>.</param>
    /// <returns>A scale in [10, 100].</returns>
    /// <exception cref="ArgumentNullException"><paramref name="axis"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pagePt"/> is not finite.</exception>
    internal static int Search(PaginationAxis axis, double pagePt, int target, int headingPx = 0, FitTitles? titles = null)
    {
        ArgumentNullException.ThrowIfNull(axis);
        if (!double.IsFinite(pagePt))
        {
            throw new ArgumentOutOfRangeException(nameof(pagePt), pagePt, "The page must be a finite number of points.");
        }

        if (target == Unconstrained)
        {
            return MaxScalePercent;
        }

        titles ??= FitTitles.None;
        double page = pagePt / PrintedGrid.PrinterPixelPt;
        int[] entries = axis.EntriesPx();
        int scale = MaxScalePercent;
        while (true)
        {
            double band = titles.Px(scale);
            (int pages, double sheet, double waste) = FillPages(entries, scale, page, band, titles.Last - axis.First + 1);
            double taken = sheet + PrintedGrid.ScaledPx(headingPx, scale) + (target * band);
            if ((pages <= target && taken + ((pages - 1.0) * waste) <= (target * page) + LayoutConstants.Eps) || scale <= MinScalePercent)
            {
                return scale;
            }

            scale = Next(scale, 100.0 * target * page / (taken + ((target - 1.0) * waste)));
        }
    }

    /// <summary>Fills one page after the other at a scale, as they print. All lengths are printer pixels.</summary>
    /// <param name="entries">Every column or row at 100 %.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="page">The room of a page.</param>
    /// <param name="band">What the titles take of a page that begins behind them.</param>
    /// <param name="upToTitles">How many entries stand up to the last title; none where it is not above 0.</param>
    /// <returns>The pages, the length of all entries, and what the pages before the last leave free on the average.</returns>
    private static (int Pages, double Sheet, double Waste) FillPages(int[] entries, int scale, double page, double band, int upToTitles)
    {
        double reserve = LayoutConstants.FitReservePt / PrintedGrid.PrinterPixelPt;
        double sheet = 0.0;
        double left = 0.0;
        int counted = 0;
        int pages = 1;
        double used = 0.0;
        double room = page;
        for (int at = 0; at < entries.Length; at++)
        {
            double length = PrintedGrid.ScaledPx(entries[at], scale);
            if (at > 0 && used + length > room - reserve + LayoutConstants.Eps)
            {
                // Measured: a page whose one column is wider than its room takes from what the others leave free, but
                // beside titles it does not count at all.
                if (band <= 0.0 || used <= room)
                {
                    left += room - used;
                    counted++;
                }

                pages++;
                used = 0.0;
                room = at < upToTitles ? page : page - band;
            }

            used += length;
            sheet += length;
        }

        return (pages, sheet, counted == 0 ? 0.0 : left / counted);
    }

    private static bool FillThePage(FitTitles? titles, double pagePt, int target) =>
        target > 1 && titles is not null && titles.Px(MaxScalePercent) * PrintedGrid.PrinterPixelPt >= pagePt - LayoutConstants.FitReservePt;

    // The guess is a whole percent of this scale, and then a whole scale again. Where columns wider than several
    // pages leave no sensible guess it is one percent less.
    private static int Next(int scale, double ratio)
    {
        double guess = Math.Floor((scale * Math.Floor(ratio + 0.5) / 100.0) + 0.5);
        return ratio > 0.0 && guess < scale
            ? (int)Math.Max(guess, MinScalePercent)
            : scale - 1;
    }

    /// <summary>
    /// Whether <see cref="PaginationAxis.Count"/> is non-decreasing in the scale on every one of
    /// <paramref name="axes"/>, so that no scale gives fewer pages than 10 %.
    /// </summary>
    /// <param name="axes">The axes.</param>
    /// <param name="printablePt">The printable extent at scale 1: the smallest budget the range reaches.</param>
    /// <returns><see langword="true"/> when every count is monotone over [10, 100].</returns>
    /// <exception cref="ArgumentNullException"><paramref name="axes"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// Per axis, one of three shapes, each argued in the type's remarks: no titles; a title band the
    /// area starts after, so every strip pays the same deduction; or a title band the area starts at
    /// or inside, beginning no later than the area does, whose extent fits the budget at 100 % — so
    /// strip 1 carries the whole band at every scale in the range and every later strip pays it.
    /// An area that starts <em>before</em> its band is not monotone, and neither is a band wider
    /// than the budget (OPEN-26's own counterexample).
    /// </para>
    /// <para>
    /// Strict <c>≤</c> on the extent, with no EPS: the test may be narrower than the truth and stay
    /// correct, because its only consequence is that every scale is asked.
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
    /// <param name="headings">The printed row numbers and column letters, or <see langword="null"/>.</param>
    /// <returns>The floor, at least 1.</returns>
    /// <exception cref="ArgumentNullException">Either axis is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>Why a floor exists at all.</b> FS-12 §5 charges the page cap "per print area before its
    /// pages are materialised", so that a breaching area "allocates nothing beyond its grid and its
    /// two axis passes — linear in <em>the area's</em> extent, not in the product". Fit mode cannot
    /// charge the exact count there, because all areas print at one scale, and that does not exist
    /// until the last of them has been measured. It can charge this, which is exact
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
        double printableHeightPt,
        PrintHeadings? headings = null)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        return PageBudget.Pages(
            AxisFloor(columns, printableWidthPt, headings?.WidthPx(MaxScalePercent)),
            AxisFloor(rows, printableHeightPt, headings?.HeightPx(MaxScalePercent)));
    }

    /// <summary>The fewest strips or bands one axis is cut into at any scale in [10, 100].</summary>
    /// <param name="axis">The axis.</param>
    /// <param name="printablePt">The printable extent at scale 1, in points.</param>
    /// <param name="headingPx">What the headings take of it at 100 %; <see langword="null"/> without them.</param>
    /// <returns>The minimum of <see cref="PaginationAxis.Count"/> over the range; at least 1.</returns>
    private static int AxisFloor(PaginationAxis axis, double printablePt, int? headingPx)
    {
        // Headings only take room, so a page without them is the smallest count here too.
        if (IsMonotone([axis], PageGeometry.Beside(printablePt, headingPx)))
        {
            // Non-decreasing in the scale throughout the range, so the smallest scale carries the
            // smallest count and one pass settles it — the case every axis without titles is in,
            // FS-12 §2 T17's included.
            return axis.Count(printablePt, MinScalePercent);
        }

        if (headingPx is not null)
        {
            return 1;
        }

        // Otherwise the count can fall as the scale rises, so the minimum is found by asking every
        // scale: ninety-one passes, spent only for a sheet whose titles make it so.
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

    /// <summary>The pages of the area that has most of them, on one axis at one scale.</summary>
    /// <param name="axes">The axis of each area.</param>
    /// <param name="printablePt">What §6.3 may fill at 100 %, in points.</param>
    /// <param name="scalePercent">The scale.</param>
    /// <returns>The count.</returns>
    private static long Most(IReadOnlyList<PaginationAxis> axes, double printablePt, int scalePercent) =>
        axes.Max(axis => (long)axis.Count(printablePt, scalePercent));

    private static bool Meets(long count, int target) => target == Unconstrained || count <= target;
}
