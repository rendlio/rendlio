using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// The workbook-total page budget of FS-12 §5 (<c>RENDLIO_MAX_PAGES</c>, W8113), spent by FS-03
/// §6.3's pagination: one print area's <c>strips × bands</c> at a time, before the area's pages exist. It also
/// counts the cells of those pages, against <c>RENDLIO_MAX_CELLS</c> (W8108).
/// </summary>
/// <remarks>
/// <para>
/// <b>One instance per <see cref="ILayoutEngine.Layout"/> call, because the limit is a workbook
/// total</b>: FS-03 §6.4 concatenates every area of every selected sheet into one document, and a
/// cap spent per sheet would let a thousand sheets each print the cap. The shape is
/// <see cref="UsedRangeBudget"/>'s — the FS-12 §5 row FS-01 spends the same way for the cells a file
/// states — and for the same reason it is not the governor's: <see cref="ResourceGovernor"/> owns
/// what is a function of elapsed time and measured memory, and a size-shaped limit is "checked
/// where the quantity is known" (FS-12 §6). The page count is known once §6.3 has cut an area's
/// strips and bands, and nowhere earlier.
/// </para>
/// <para>
/// <b>Charged before the pages are materialised, which is the whole point.</b> §6.3 bounds the
/// strips by the area's column count and the bands by its row count, so their product is bounded
/// only by FS-01 §4.2's addressable sheet: an explicit <c>_xlnm.Print_Area</c> over
/// <c>$A$1:$XFC$1048575</c> on an otherwise empty worksheet — which §4.1 prints untrimmed, "pages
/// may be blank" — is tens of millions of pages of four ops each, gigabytes of <c>IrPage</c> before
/// any emitter runs (FS-12 §2 T17). Everything that runs before this budget is linear in the area's
/// extent — the grid is one entry per row and per column, each axis one pass — and what it refuses
/// is the product. The number W8113 quotes is therefore the running total <em>including</em> the
/// area that breached it: the count the pagination reached, not the count of pages that exist,
/// because none of the breaching area's do.
/// </para>
/// <para>
/// <b>One area may charge twice, and the first charge may be a floor.</b> FS-03 §5.3's fit search
/// cannot know an area's page count when the area is measured — §6.4 sums the strip and band
/// counting across every range, so the scale exists only after the last area — yet the paragraph
/// above has to keep holding for a union of T17 rectangles. So <see cref="SheetPaginator"/> commits
/// each area as it measures it, with <see cref="FitScale.PageFloor"/> where the scale is not settled
/// yet and the exact product where it is, and commits the remainder once §6.3 has cut the axes.
/// Every run that is not refused therefore totals the true page count, and one that is refused
/// quotes a number FS-12 §5 already defines as "a lower bound on what the workbook would have
/// printed". Whether the search's own counting should be metered here as well is FS-12
/// <b>OPEN-16</b>'s last clause, and nothing in this module presumes an answer.
/// </para>
/// <para>
/// <b>Few pages can be many cells.</b> At 10 % and with columns a few pixels wide a page holds a million of
/// them, and a column that is formatted as a whole paints every one: ten million filled cells on 12 pages take
/// 1.9 GB of memory for a file of 2 KB. No other limit sees them, because nobody states them: the parse counts
/// the cells of the file, and an empty one is none. So <see cref="CommitCells"/> is charged as well, with the
/// cells that have width or height, before the first of an area's pages is built.
/// </para>
/// <para>
/// <b>Not graceful.</b> FS-04 §8's caps skip the remaining rules and let the conversion continue;
/// this one ends the run — <see cref="ResourceLimitException"/>, <c>resource-limit</c>, exit 4,
/// FS-12 §10's no-partial-output protocol — because a clamped page count would be a silently
/// truncated document, and there is no page a report entry could point at to say which pages were
/// left out. Nothing is written to the report here: the fault carries its own entry, and FS-12
/// §10's handler records it, exactly as it does for every other <see cref="ResourceLimitException"/>.
/// </para>
/// <para>
/// <b>Deterministic, and safe under a caller this module does not describe.</b> FS-03 §6.4 fixes
/// the order areas are paginated in — sheets in workbook order, areas in the name's order — so the
/// total at which one workbook breaches is the same on every run (FS-00 §3 R4). The counter is
/// interlocked so a host that paginated sheets concurrently would still read a coherent total; the
/// area it then breaches on would be an interleaving, and FS-03 §1 describes no such caller.
/// </para>
/// </remarks>
internal sealed class PageBudget
{
    private readonly long _cellLimit;
    private long _committed;
    private long _cells;

    /// <summary>Creates a budget.</summary>
    /// <param name="limit">The cap, normally <see cref="ResourceLimits.MaxPages"/> from the run's registry.</param>
    /// <param name="cellLimit">
    /// The cap on the cells of the pages, normally <see cref="ResourceLimits.MaxUsedRangeCells"/>; none unless
    /// it is given.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">A limit is negative.</exception>
    internal PageBudget(long limit, long cellLimit = long.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        ArgumentOutOfRangeException.ThrowIfNegative(cellLimit);
        Limit = limit;
        _cellLimit = cellLimit;
    }

    /// <summary>Creates a budget from a run's resolved limits.</summary>
    /// <param name="limits">The FS-12 §5 registry for this run.</param>
    /// <returns>
    /// A budget capped at <see cref="ResourceLimits.MaxPages"/> and <see cref="ResourceLimits.MaxUsedRangeCells"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is null.</exception>
    internal static PageBudget For(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new PageBudget(limits.MaxPages, limits.MaxUsedRangeCells);
    }

    /// <summary>The cap this budget measures against.</summary>
    internal long Limit { get; }

    /// <summary>Pages committed by the print areas paginated so far.</summary>
    internal long Committed => Interlocked.Read(ref _committed);

    /// <summary>
    /// Adds one print area's page count to the workbook total, testing it on the way in — called
    /// with §6.3's <c>strips × bands</c> before the first of those pages is built.
    /// </summary>
    /// <param name="pages">The pages the area would emit.</param>
    /// <param name="area">The area, for the report: its far corner is where a stray cell shows.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pages"/> is negative.</exception>
    /// <exception cref="ResourceLimitException">
    /// The total passes <see cref="Limit"/>: W8113, <c>resource-limit</c>, exit 4 (FS-12 §5).
    /// </exception>
    internal void Commit(long pages, ReportLocation? area = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pages);

        long total = Interlocked.Add(ref _committed, pages);
        if (total > Limit)
        {
            // The message template is FS-12's: "Pagination reached {n} pages; limit is {max}".
            throw ResourceLimitException.At(area, LimitKind.Pages, total, Limit);
        }
    }

    /// <summary>
    /// Adds the cells of one print area's pages to the workbook total, testing it on the way in — called with
    /// <see cref="Cells"/> before the first of those pages is built.
    /// </summary>
    /// <param name="cells">The cells, each once for every page it is on.</param>
    /// <param name="area">The area, for the report.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cells"/> is negative.</exception>
    /// <exception cref="ResourceLimitException">
    /// The total passes the cap: W8108, <c>resource-limit</c>, exit 4 (FS-12 §5).
    /// </exception>
    internal void CommitCells(long cells, ReportLocation? area = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cells);

        // Added up in 128 bits: the limit may be set as high as a long goes, and a sum that wrapped would pass it.
        Int128 total = (Int128)Interlocked.Read(ref _cells) + cells;
        if (total > _cellLimit)
        {
            throw ResourceLimitException.At(
                area, LimitKind.UsedRangeCells, "on the pages", Saturated(total), _cellLimit);
        }

        Interlocked.Add(ref _cells, cells);
    }

    /// <summary>
    /// The cells of one area's pages: on every page those of its shown rows and those of its shown columns, title
    /// bands included (<see cref="PaginationAxis.OnPages"/>).
    /// </summary>
    /// <remarks>
    /// A cell in a hidden column of a shown row draws nothing, but it is gone over with its row, and where the
    /// gridlines are printed the line beside it is drawn: four hundred thousand rows with all columns hidden between
    /// the first and the last are a file of 2 KB, and took all memory. One that is hidden both ways costs nothing.
    /// </remarks>
    /// <param name="columns">The shown columns and all columns, summed over the strips.</param>
    /// <param name="rows">The shown rows and all rows, summed over the bands.</param>
    /// <returns>
    /// The number, at most <see cref="long.MaxValue"/>: titles of a million rows on each of a million pages are
    /// more than a <see cref="long"/> holds, and a number that wrapped would pass the cap.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative, or more are shown than there are.</exception>
    internal static long Cells((long Shown, long All) columns, (long Shown, long All) rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(columns.Shown, nameof(columns));
        ArgumentOutOfRangeException.ThrowIfLessThan(columns.All, columns.Shown, nameof(columns));
        ArgumentOutOfRangeException.ThrowIfNegative(rows.Shown, nameof(rows));
        ArgumentOutOfRangeException.ThrowIfLessThan(rows.All, rows.Shown, nameof(rows));
        return Saturated(((Int128)columns.All * rows.Shown) + ((Int128)columns.Shown * (rows.All - rows.Shown)));
    }

    private static long Saturated(Int128 cells) => cells > long.MaxValue ? long.MaxValue : (long)cells;

    /// <summary>
    /// The pages one area's cross product yields (§6.3: "pages = their cross product"), as a
    /// <see cref="long"/> so the full addressable sheet cannot overflow.
    /// </summary>
    /// <param name="strips">How many column strips §6.3 cut.</param>
    /// <param name="bands">How many row bands §6.3 cut.</param>
    /// <returns>The product.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Either count is negative.</exception>
    /// <remarks>
    /// <c>long</c> before the multiply: a column wider than the printable width is a strip of its
    /// own and a row taller than the printable height a band of its own (§6.3 step 4), so a hostile
    /// sheet can reach 16 384 × 1 048 576 = 2^34 pages, four bits past an <see cref="int"/> — and
    /// an <see cref="int"/> product would wrap to exactly zero there, which is the one number a cap
    /// waves through.
    /// </remarks>
    internal static long Pages(int strips, int bands)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(strips);
        ArgumentOutOfRangeException.ThrowIfNegative(bands);
        return (long)strips * bands;
    }
}
