using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>
/// The workbook-total grid budget of FS-12 §5 (<c>RENDLIO_MAX_GRID_ENTRIES</c>, W8114), spent by
/// FS-03 §6.3's pagination: one sheet's print areas at a time, before the first of their grids is
/// built.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it counts.</b> One entry per row and one per column of each print area's grid range —
/// the area widened to the title band it repeats (§6.1), because that rectangle is what
/// <see cref="SheetGridBuilder.Build"/> materialises a <see cref="RowMetric"/> or a
/// <see cref="ColMetric"/> for. That is the cost <see cref="PageBudget"/> describes as "linear in
/// the area's extent" and leaves unbounded, and nothing else bounds it either: a full-height area is
/// 1 048 576 row records however few pages it cuts to, and FS-03 §3.1's <c>zeroHeight</c> lets one
/// attribute cut it to exactly one — every row the file does not state is a hidden row at zero
/// extent, so §6.3 never closes a band. A <c>_xlnm.Print_Area</c> union repeats that area once per
/// member, and the only thing that bounds the member count is FS-12 §5's 32 767-character cap on
/// the name's text: about 2 500 full-height areas, about 2 500 pages under <c>RENDLIO_MAX_PAGES</c>,
/// and 2.6 × 10⁹ row records — on the order of 100 GB — asked of a one-cell workbook
/// (FS-12 §2 T18).
/// </para>
/// <para>
/// <b>Charged per sheet, before its first grid, which is where it differs from the page cap.</b>
/// <see cref="PageBudget"/> is charged per area because an area's page count is known only after
/// §6.3 has cut it. Every area's grid range is known the moment §4 has decided the rectangles and
/// §6.1 the titles, so a sheet's whole total is known before any of it is built — and the sheet's
/// total is the quantity that matters, because <see cref="SheetPages"/> holds every area's grid of
/// one sheet at once. Charging the sum first means the breaching sheet allocates nothing: T18's
/// workbook is refused before its first <see cref="RowMetric"/> exists, where a per-area charge
/// would have built nine full-height grids before refusing the tenth. Per sheet rather than per
/// workbook because §4 and §6.1 are resolved inside each sheet's own pass, in sheet order, with
/// their report entries written at the moment of decision (FS-00 §3 R2); resolving every sheet's
/// rectangles ahead of every sheet's pagination would reorder the report.
/// </para>
/// <para>
/// <b>One instance per <see cref="ILayoutEngine.Layout"/> call</b>, because the limit is a workbook
/// total — the same reasoning and the same shape as <see cref="PageBudget"/> and
/// <see cref="UsedRangeBudget"/>: a size-shaped limit is "checked where the quantity is known"
/// (FS-12 §6), and the governor owns only what is a function of elapsed time and measured memory.
/// </para>
/// <para>
/// <b>Not graceful.</b> A grid clamped or skipped would be pages never laid out, with nothing on the
/// page to say which — the silently truncated document FS-12 §10 forbids — so a breach ends the
/// run: <see cref="ResourceLimitException"/>, <c>resource-limit</c>, exit 4. Nothing is written to
/// the report here; the fault carries its own entry and FS-12 §10's handler records it. The number
/// W8114 quotes is the running total including the sheet that breached it, a lower bound on what
/// the workbook would have materialised.
/// </para>
/// <para>
/// <b>Deterministic.</b> Sheets are charged in workbook order and each sheet's areas are summed in
/// the name's order (FS-03 §6.4), so the total at which one workbook breaches is the same on every
/// run (FS-00 §3 R4). The counter is interlocked for the reason <see cref="PageBudget"/> gives.
/// </para>
/// </remarks>
internal sealed class GridBudget
{
    private long _committed;

    /// <summary>Creates a budget.</summary>
    /// <param name="limit">The cap, normally <see cref="ResourceLimits.MaxGridEntries"/> from the run's registry.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is negative.</exception>
    internal GridBudget(long limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        Limit = limit;
    }

    /// <summary>Creates a budget from a run's resolved limits.</summary>
    /// <param name="limits">The FS-12 §5 registry for this run.</param>
    /// <returns>A budget capped at <see cref="ResourceLimits.MaxGridEntries"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is null.</exception>
    internal static GridBudget For(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new GridBudget(limits.MaxGridEntries);
    }

    /// <summary>The cap this budget measures against.</summary>
    internal long Limit { get; }

    /// <summary>Grid entries committed by the sheets paginated so far.</summary>
    internal long Committed => Interlocked.Read(ref _committed);

    /// <summary>
    /// Adds one sheet's grid entries to the workbook total, testing it on the way in — called with
    /// the sum of <see cref="Entries"/> over the sheet's print areas before the first of their grids
    /// is built.
    /// </summary>
    /// <param name="entries">The rows and columns the sheet's grids would materialise.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="entries"/> is negative.</exception>
    /// <exception cref="ResourceLimitException">
    /// The total passes <see cref="Limit"/>: W8114, <c>resource-limit</c>, exit 4 (FS-12 §5).
    /// </exception>
    internal void Commit(long entries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entries);

        long total = Interlocked.Add(ref _committed, entries);
        if (total > Limit)
        {
            // The message template is FS-12's: "Print-area grids total {n} rows and columns; limit is {max}".
            throw new ResourceLimitException(LimitKind.GridEntries, total, Limit);
        }
    }

    /// <summary>
    /// The entries one grid range materialises: one per row plus one per column —
    /// <see cref="SheetGridBuilder.Build"/>'s "every column and row of it is materialised, hidden
    /// ones included at zero extent".
    /// </summary>
    /// <param name="gridRange">
    /// The rectangle the grid is built over: the print area widened to the title band it repeats,
    /// as <see cref="SheetPaginator"/> derives it.
    /// </param>
    /// <returns>Rows plus columns, as a <see cref="long"/> so a sum over a union cannot overflow.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The rectangle's corners are the wrong way round.</exception>
    /// <remarks>
    /// One area is at most 1 048 576 + 16 384 and fits an <see cref="int"/> with room to spare; the
    /// sum a caller takes over a union does not — T18's 2 500 full-height areas are 2.6 × 10⁹, past
    /// <see cref="int.MaxValue"/> — which is why the return type is the one the sum is taken in.
    /// </remarks>
    internal static long Entries(CellRange gridRange)
    {
        if (gridRange.From.Row1 > gridRange.To.Row1 || gridRange.From.Col1 > gridRange.To.Col1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(gridRange), gridRange, "A grid range must run top-left to bottom-right.");
        }

        long rows = gridRange.To.Row1 - gridRange.From.Row1 + 1L;
        long columns = gridRange.To.Col1 - gridRange.From.Col1 + 1L;
        return rows + columns;
    }
}
