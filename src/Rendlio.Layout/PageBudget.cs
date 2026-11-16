using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>
/// The workbook-total page budget of FS-12 §5 (<c>RENDLIO_MAX_PAGES</c>, W8113), spent by FS-03
/// §6.3's pagination: one print area's <c>strips × bands</c> at a time, before the area's pages exist.
/// </summary>
/// <remarks>
/// <para>
/// <b>One instance per <see cref="ILayoutEngine.Layout"/> call, because the limit is a workbook
/// total</b>: FS-03 §6.4 concatenates every area of every selected sheet into one document, and a
/// cap spent per sheet would let a thousand sheets each print the cap. The shape is
/// <see cref="UsedRangeBudget"/>'s — the FS-12 §5 row FS-01 spends the same way for used-range
/// cells — and for the same reason it is not the governor's: <see cref="ResourceGovernor"/> owns
/// what is a function of elapsed time and measured memory, and a size-shaped limit is "checked
/// where the quantity is known" (FS-12 §6). The page count is known once §6.3 has cut an area's
/// strips and bands, and nowhere earlier.
/// </para>
/// <para>
/// <b>Charged before the pages are materialised, which is the whole point.</b> §6.3 bounds the
/// strips by the area's column count and the bands by its row count, so their product is bounded
/// only by FS-01 §4.2's addressable sheet: an explicit <c>_xlnm.Print_Area</c> over
/// <c>$A$1:$XFD$1048576</c> on an otherwise empty worksheet — which §4.1 prints untrimmed, "pages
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
    private long _committed;

    /// <summary>Creates a budget.</summary>
    /// <param name="limit">The cap, normally <see cref="ResourceLimits.MaxPages"/> from the run's registry.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is negative.</exception>
    internal PageBudget(long limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        Limit = limit;
    }

    /// <summary>Creates a budget from a run's resolved limits.</summary>
    /// <param name="limits">The FS-12 §5 registry for this run.</param>
    /// <returns>A budget capped at <see cref="ResourceLimits.MaxPages"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is null.</exception>
    internal static PageBudget For(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new PageBudget(limits.MaxPages);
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
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pages"/> is negative.</exception>
    /// <exception cref="ResourceLimitException">
    /// The total passes <see cref="Limit"/>: W8113, <c>resource-limit</c>, exit 4 (FS-12 §5).
    /// </exception>
    internal void Commit(long pages)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pages);

        long total = Interlocked.Add(ref _committed, pages);
        if (total > Limit)
        {
            // The message template is FS-12's: "Pagination reached {n} pages; limit is {max}".
            throw new ResourceLimitException(LimitKind.Pages, total, Limit);
        }
    }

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
