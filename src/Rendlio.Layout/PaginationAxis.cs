namespace Rendlio.Layout;

/// <summary>
/// FS-03 §6.3's automatic pagination along one axis of one print area — the column strips, or the
/// identical algorithm transposed for the row bands — in sheet space, over the extents a
/// <see cref="SheetGrid"/> resolved.
/// </summary>
/// <remarks>
/// <para>
/// <b>The algorithm is §6.3's, step for step.</b> Given <c>budget = printable / (s/100)</c>
/// (§5.3's closing paragraph: pagination runs unscaled against inflated budgets), the walk visits the
/// area's columns left to right, hidden ones included at zero extent (step 1); opens a strip at the
/// first column with <c>avail = budget − (stripFirst &gt; lastTitle ? titleExtent : 0)</c> (step 2);
/// closes the strip before a column <c>c</c> when it is non-empty and
/// <c>used + w &gt; avail + EPS</c>, never splitting a column (step 3); gives a first column that
/// alone exceeds <c>avail</c> a strip of its own and tells the caller so (step 4 — whether it is also
/// larger than the page, W3003/W3004, is the caller's question); closes the strip after a manual break
/// (step 5); and
/// closes the trailing strip at the area's last column (step 6). Rows are the same code over row
/// heights.
/// </para>
/// <para>
/// <b>Two entry points, one walk.</b> <see cref="Split"/> is the emitting form — it honours breaks,
/// reports oversize entries and returns the bands. <see cref="Count"/> is the pure counter: the same
/// walk with no breaks (§5.3: an axis with a target ignores them), no callback and no allocation. The two
/// cannot disagree because they are one method.
/// </para>
/// <para>
/// <b>The counter is not monotone in the scale where the axis repeats titles — FS-03 OPEN-26.</b>
/// Without titles greedy contiguous packing under a larger budget never needs more strips, so the count
/// never falls as the scale rises. But with title columns a strip that starts after the titles pays
/// <c>titleExtent</c> where one that starts inside them does not, so shifting where strips start can cost
/// a strip — measured in <c>PaginationAxisTests</c> with a counterexample where budget 100 gives three
/// strips and budget 101 gives four. Excel's own way to a scale (<see cref="FitScale"/>) does not rest on
/// this; the page limit's lower bound does, and asks <see cref="FitScale.IsMonotone"/>.
/// </para>
/// <para>
/// <b>Bounded by the axis.</b> Every entry point is one pass over the area's columns or rows, each
/// step doing constant work plus one set lookup, so the cost is the area's width or height in
/// entries — the same quantity <see cref="SheetGridBuilder.Build"/> already materialised and whose
/// upper bound is FS-01 §4.2's addressable sheet (16 384 columns, 1 048 576 rows). A manual-break set
/// of any size adds one lookup per entry and nothing per break.
/// </para>
/// <para>
/// <b>Pure.</b> A function of the extents, the budget, the titles and the break set; no clock, no
/// locale, no randomness (FS-03 §1, FS-00 §3 R4). Equal inputs give equal bands in equal order.
/// </para>
/// </remarks>
internal sealed class PaginationAxis
{
    private readonly double[] _extents;
    private readonly double[] _titles;
    private readonly int _first;

    private PaginationAxis(double[] extents, int first, int firstTitleIndex, int lastTitleIndex, double[] titles)
    {
        _extents = extents;
        _first = first;
        _titles = titles;
        FirstTitleIndex = firstTitleIndex;
        LastTitleIndex = lastTitleIndex;
        TitleExtent = titles.Sum();
    }

    /// <summary>The area's first column or row, 1-based.</summary>
    internal int First => _first;

    /// <summary>The area's last column or row, 1-based and inclusive.</summary>
    internal int Last => _first + _extents.Length - 1;

    /// <summary>How many columns or rows the area spans, hidden ones included.</summary>
    internal int EntryCount => _extents.Length;

    /// <summary>
    /// The first title column or row this area's pages can repeat, or <b>0</b> when none can — zero
    /// exactly when <see cref="LastTitleIndex"/> is. It may lie before <see cref="First"/>: §6.1 takes
    /// the titles from the sheet even when the print area excludes them.
    /// </summary>
    /// <remarks>
    /// Carried for FS-03 §5.3's fit search, whose binary search is sound only while every strip after
    /// the first pays the title deduction — which needs the band to begin at or before the area's
    /// first entry (<see cref="FitScale"/>'s remarks derive it). Nothing in §6.3's walk reads it.
    /// </remarks>
    internal int FirstTitleIndex { get; }

    /// <summary>
    /// The last title column or row this area's pages can repeat, or <b>0</b> when none can: the
    /// sheet states no titles on this axis, or the area ends inside or above them, so no strip or
    /// band can start after the titles (§6.1: pages that naturally contain the titles do not
    /// duplicate them, and pages entirely above them get none).
    /// </summary>
    internal int LastTitleIndex { get; }

    /// <summary>
    /// §6.3's <c>titleW</c> / <c>titleH</c>: the sum of the title columns' or rows' extents in sheet
    /// space, hidden ones at zero (§6.1). Zero whenever <see cref="LastTitleIndex"/> is zero.
    /// </summary>
    internal double TitleExtent { get; }

    /// <summary>Every column or row of the area in whole printer pixels, hidden ones at 0.</summary>
    /// <returns>A new array.</returns>
    internal int[] EntriesPx() => Array.ConvertAll(_extents, Px);

    /// <summary>Whether §6.1's titles are repeated on a strip or band that starts at <paramref name="first"/>.</summary>
    /// <param name="first">The band's first column or row.</param>
    /// <returns>§6.1's predicate: the first body index is after the last title index.</returns>
    internal bool RepeatsTitles(int first) => LastTitleIndex > 0 && first > LastTitleIndex;

    /// <summary>The column axis of one area.</summary>
    /// <param name="grid">The grid, covering every column of <paramref name="area"/> and of <paramref name="titles"/>.</param>
    /// <param name="area">The print area.</param>
    /// <param name="titles">§6.1's title columns, or <see langword="null"/>.</param>
    /// <returns>The axis.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="grid"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The grid does not cover the area or the titles.</exception>
    internal static PaginationAxis Columns(SheetGrid grid, Model.CellRange area, PageBand? titles)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return Build(grid.Cols, static column => column.Index, static column => column.WidthPt, area.From.Col1, area.To.Col1, titles);
    }

    /// <summary>The row axis of one area — the column algorithm transposed.</summary>
    /// <param name="grid">The grid, covering every row of <paramref name="area"/> and of <paramref name="titles"/>.</param>
    /// <param name="area">The print area.</param>
    /// <param name="titles">§6.1's title rows, or <see langword="null"/>.</param>
    /// <returns>The axis.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="grid"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The grid does not cover the area or the titles.</exception>
    internal static PaginationAxis Rows(SheetGrid grid, Model.CellRange area, PageBand? titles)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return Build(grid.Rows, static row => row.Index, static row => row.HeightPt, area.From.Row1, area.To.Row1, titles);
    }

    /// <summary>
    /// An axis from bare extents — for the callers that have no grid: FS-03 §5.3's fit search over
    /// a candidate scale, and the tests that pin the algorithm against §6.3's own words.
    /// </summary>
    /// <param name="extents">The extents in sheet-space points, in axis order; hidden entries are 0.</param>
    /// <param name="first">The 1-based index of the first entry.</param>
    /// <param name="titles">The title band, or <see langword="null"/>. Must lie inside the entries or before them.</param>
    /// <param name="titleExtents">
    /// The extents of the title band's entries, in band order, when the band is not inside
    /// <paramref name="extents"/>; ignored when it is. <see langword="null"/> when there are no titles.
    /// </param>
    /// <returns>The axis.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="extents"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="extents"/> is empty, <paramref name="first"/> is below 1, an extent is negative
    /// or not finite, or the title band reaches past the entries without <paramref name="titleExtents"/>.
    /// </exception>
    internal static PaginationAxis Of(
        IReadOnlyList<double> extents,
        int first,
        PageBand? titles = null,
        IReadOnlyList<double>? titleExtents = null)
    {
        ArgumentNullException.ThrowIfNull(extents);
        ArgumentOutOfRangeException.ThrowIfZero(extents.Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(first, 1);

        double[] copy = new double[extents.Count];
        for (int at = 0; at < copy.Length; at++)
        {
            copy[at] = Extent(extents[at]);
        }

        int last = first + copy.Length - 1;
        if (titles is not { } band || band.Last >= last)
        {
            return new PaginationAxis(copy, first, 0, 0, []);
        }

        double[] repeated = new double[band.Last - band.First + 1];
        for (int index = band.First; index <= band.Last; index++)
        {
            if (index >= first)
            {
                repeated[index - band.First] = copy[index - first];
            }
            else if (titleExtents is not null && index - band.First < titleExtents.Count)
            {
                repeated[index - band.First] = Extent(titleExtents[index - band.First]);
            }
            else
            {
                throw new ArgumentOutOfRangeException(
                    nameof(titles), titles, "The title band reaches entries the axis does not carry.");
            }
        }

        return new PaginationAxis(copy, first, band.First, band.Last, repeated);
    }

    /// <summary>§6.3's inflated budget: <c>printable / (s/100)</c>, in sheet-space points.</summary>
    /// <param name="printablePt">The printable width or height at scale 1 (§5.4), in points.</param>
    /// <param name="scalePercent">The effective scale <c>s</c> as an integer percent (§5.3).</param>
    /// <returns>The budget one strip or band may hold before titles are deducted.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="scalePercent"/> is below 1, or <paramref name="printablePt"/> is not finite.
    /// </exception>
    /// <remarks>
    /// Spelled as §5.3 spells it — divide by <c>s/100</c> — rather than multiplied by <c>100/s</c>:
    /// the two are not the same <see cref="double"/> for every <c>s</c>, and a page break is the most
    /// visible thing this module decides. A printable extent of zero or below is admitted, so that a
    /// margin pair wider than the page (FS-03 OPEN-28) reaches step 4 rather than an exception.
    /// </remarks>
    internal static double BudgetPt(double printablePt, int scalePercent)
    {
        if (!double.IsFinite(printablePt))
        {
            throw new ArgumentOutOfRangeException(
                nameof(printablePt), printablePt, "A printable extent must be a finite number of points.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(scalePercent, 1);
        return printablePt / (scalePercent / 100.0);
    }

    /// <summary>
    /// FS-03 §5.3's <c>CountColStrips(s)</c> / <c>CountRowBands(s)</c>: how many strips or bands
    /// §6.3 cuts on this axis at a candidate scale, with manual breaks ignored (§5.3 step 3).
    /// </summary>
    /// <param name="printablePt">The printable extent at scale 1, in points.</param>
    /// <param name="scalePercent">The candidate scale <c>s</c>, an integer percent.</param>
    /// <returns>The count; at least 1.</returns>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="BudgetPt"/>.</exception>
    /// <remarks>
    /// Pure and allocation-free: nothing is emitted, nothing is reported, and an oversize entry
    /// counts as the strip §6.3 step 4 gives it without anybody being told. Read the type's remarks
    /// before assuming it is monotone in <paramref name="scalePercent"/> — with titles it is not.
    /// </remarks>
    internal int Count(double printablePt, int scalePercent) =>
        Walk(BudgetPt(printablePt, scalePercent), scalePercent, breaksAfter: null, oversize: null, emit: null);

    /// <summary>§6.3 steps 1–6 on this axis: the ordered strips or bands.</summary>
    /// <param name="printablePt">The printable extent at scale 1, in points.</param>
    /// <param name="scalePercent">The effective scale <c>s</c>, an integer percent.</param>
    /// <param name="breaksAfter">
    /// §6.2's honoured manual breaks — the positions after which a strip or band closes — or an
    /// empty set. Fit mode passes an empty set (§5.3 step 3).
    /// </param>
    /// <param name="oversize">
    /// Called once for each entry that alone exceeds its strip's <c>avail</c> (§6.3 step 4), with
    /// the 1-based index and the extent in sheet-space points, in axis order. The caller raises
    /// W3003/W3004 — once per column or row, which is what one call per entry is.
    /// </param>
    /// <param name="pivots">§6.7: the pivot tables of the sheet, which end pages too.</param>
    /// <param name="pivotEnd">Called for each row after which one of them does.</param>
    /// <returns>The bands, in axis order, meeting exactly and covering the area.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="breaksAfter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="BudgetPt"/>.</exception>
    internal IReadOnlyList<PageBand> Split(
        double printablePt,
        int scalePercent,
        IReadOnlySet<int> breaksAfter,
        Action<int, double>? oversize,
        PivotBreaks? pivots = null,
        Action<int>? pivotEnd = null)
    {
        ArgumentNullException.ThrowIfNull(breaksAfter);

        List<PageBand> bands = [];
        Walk(BudgetPt(printablePt, scalePercent), scalePercent, breaksAfter, oversize, bands.Add, pivots, pivotEnd);
        return bands;
    }

    /// <summary>
    /// How many entries of the axis are on its pages: those of each band, and before them the repeated title entries
    /// on every page that begins after the titles.
    /// </summary>
    /// <param name="bands">The bands <see cref="Split"/> cut.</param>
    /// <returns>The sum over the bands: of the entries with an extent, and of all, the hidden ones among them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bands"/> is <see langword="null"/>.</exception>
    internal (long Shown, long All) OnPages(IReadOnlyList<PageBand> bands)
    {
        ArgumentNullException.ThrowIfNull(bands);

        long titles = _titles.LongCount(static extent => extent > 0.0);
        long shown = 0;
        long all = 0;
        foreach (PageBand band in bands)
        {
            for (int index = band.First; index <= band.Last; index++)
            {
                shown += _extents[index - _first] > 0.0 ? 1 : 0;
            }

            all += band.Count;
            if (RepeatsTitles(band.First))
            {
                shown += titles;
                all += _titles.Length;
            }
        }

        return (shown, all);
    }

    /// <summary>The sum of a band's extents in sheet-space points — a strip's width or a band's height.</summary>
    /// <param name="band">A band inside this axis.</param>
    /// <returns>The extent, hidden entries contributing zero.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="band"/> reaches outside the axis.</exception>
    internal double Extent(PageBand band)
    {
        if (band.First < First || band.Last > Last || band.Last < band.First)
        {
            throw new ArgumentOutOfRangeException(nameof(band), band, "The band is not inside this axis.");
        }

        double sum = 0.0;
        for (int index = band.First; index <= band.Last; index++)
        {
            sum += _extents[index - _first];
        }

        return sum;
    }

    private static PaginationAxis Build<T>(
        IReadOnlyList<T> metrics,
        Func<T, int> indexOf,
        Func<T, double> extentOf,
        int first,
        int last,
        PageBand? titles)
    {
        if (metrics.Count == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(metrics), "The grid carries no entries on this axis.");
        }

        // SheetGrid's contract: ascending by index and contiguous, so an index maps to a position
        // by subtraction — asserted at both ends rather than assumed, because a grid built over the
        // wrong range would otherwise paginate the wrong columns in silence.
        int gridFirst = indexOf(metrics[0]);
        int gridLast = indexOf(metrics[metrics.Count - 1]);
        if (gridLast - gridFirst + 1 != metrics.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(metrics), "The grid's entries are not contiguous.");
        }

        if (first < gridFirst || last > gridLast || last < first)
        {
            throw new ArgumentOutOfRangeException(nameof(first), first, "The grid does not cover the area.");
        }

        double[] extents = new double[last - first + 1];
        for (int index = first; index <= last; index++)
        {
            extents[index - first] = Extent(extentOf(metrics[index - gridFirst]));
        }

        if (titles is not { } band || band.Last >= last)
        {
            // No page of this area can start after the titles, so none repeats them (§6.1).
            return new PaginationAxis(extents, first, 0, 0, []);
        }

        if (band.First < gridFirst)
        {
            throw new ArgumentOutOfRangeException(nameof(titles), titles, "The grid does not cover the title band.");
        }

        double[] repeated = new double[band.Last - band.First + 1];
        for (int index = band.First; index <= band.Last; index++)
        {
            repeated[index - band.First] = Extent(extentOf(metrics[index - gridFirst]));
        }

        return new PaginationAxis(extents, first, band.First, band.Last, repeated);
    }

    /// <summary>A length in whole printer pixels.</summary>
    /// <param name="extent">The length in points.</param>
    /// <returns>The pixels.</returns>
    internal static int Px(double extent) => (int)Math.Min(Math.Round(extent / PrintedGrid.PrinterPixelPt), int.MaxValue);

    /// <summary>One extent as the walk may hold it: finite and non-negative.</summary>
    private static double Extent(double value)
    {
        if (!double.IsFinite(value) || value < 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value), value, "An extent must be a finite, non-negative number of points.");
        }

        return value;
    }

    /// <summary>§6.3 steps 1–6, once. Returns the number of bands; emits each when asked to.</summary>
    private int Walk(
        double budget,
        int scalePercent,
        IReadOnlySet<int>? breaksAfter,
        Action<int, double>? oversize,
        Action<PageBand>? emit,
        PivotBreaks? pivots = null,
        Action<int>? pivotEnd = null)
    {
        int count = 0;
        bool open = false;
        int stripFirst = 0;
        int stripLast = 0;
        double used = 0.0;
        double avail = 0.0;
        int nextEnd = pivots?.After(_first) ?? PivotBreaks.None;

        // §5.3: on a scaled page an entry is a whole number of printer pixels too. An axis that was cut from the
        // scaled grid already is one, and does not change.
        double titles = 0.0;
        foreach (double title in _titles)
        {
            titles += PrintedGrid.AtScale(title, scalePercent);
        }

        for (int at = 0; at < _extents.Length; at++)
        {
            int index = _first + at;
            double extent = PrintedGrid.AtScale(_extents[at], scalePercent);

            if (!open)
            {
                Open(index, extent);
            }
            else if (used + extent > avail + LayoutConstants.Eps)
            {
                // Step 3: close BEFORE this entry, never splitting it, and start the next strip at it.
                Close();
                Open(index, extent);
                nextEnd = pivots?.After(index) ?? PivotBreaks.None;
            }
            else
            {
                used += extent;
                stripLast = index;
            }

            // Step 5: a manual break after this entry closes the strip here, whatever is left of the
            // budget. Absent in fit mode, where the caller passes no set.
            if (breaksAfter is not null && breaksAfter.Contains(index))
            {
                Close();
            }

            if (index == nextEnd)
            {
                if (open)
                {
                    Close();
                }

                pivotEnd?.Invoke(index);
                nextEnd = pivots?.After(index + 1) ?? PivotBreaks.None;
            }
        }

        // Step 6: the trailing strip closes at the area's last entry.
        if (open)
        {
            Close();
        }

        return count;

        void Open(int index, double extent)
        {
            // Step 2: the title deduction applies to a strip that starts after the titles.
            avail = budget - (index > LastTitleIndex ? titles : 0.0);
            used = extent;
            stripFirst = index;
            stripLast = index;
            open = true;

            // Step 4: a first entry that alone exceeds avail keeps its strip — the next entry will
            // close it, since used already exceeds avail — and the caller is told once, here, for
            // this entry. The tolerance is §1's, applied on the same side as step 3's comparison.
            if (extent > avail + LayoutConstants.Eps)
            {
                oversize?.Invoke(index, extent);
            }
        }

        void Close()
        {
            emit?.Invoke(new PageBand(stripFirst, stripLast));
            count++;
            open = false;
        }
    }
}
