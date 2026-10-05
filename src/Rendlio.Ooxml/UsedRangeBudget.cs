namespace Rendlio.Ooxml;

/// <summary>
/// The workbook-total used-range cell budget of FS-12 §5 (<c>RENDLIO_MAX_CELLS</c>, W8108) —
/// "dimension accounting during parse".
/// </summary>
/// <remarks>
/// <para>One instance per conversion, because the limit is a <b>workbook total</b>: fifty sheets
/// of a million cells each breach a 50 M cap that no single sheet comes near. The governor does
/// not hold it for the reason FS-12 §6 gives — it owns only what is a function of elapsed time
/// and measured memory, and the size-shaped limits are "checked where the quantity is known".</para>
/// <para>A sheet's contribution is the extent its cells <em>span</em>, not how many it has:
/// FS-01 §3 makes <c>dimension</c> ignored and the used range "computed from actual cells", so a
/// sheet holding two cells at <c>A1</c> and <c>XFD3663</c> spends 60 014 592 cells of budget. That
/// is the whole of threat T9 — <c>SEC/cells-cap</c> is a 1.6 KB file that asks for sixty million
/// cells of work — and it is why <see cref="Verify"/> exists separately from
/// <see cref="Commit"/>: the parse tests the running extent as it grows instead of discovering the
/// breach after the cells have been allocated.</para>
/// <para><b>Account in sheet order.</b> FS-01 §7 makes parsing a pure function of the input bytes,
/// and §3 permits parallel parsing across sheets while requiring model assembly and warning
/// emission to follow sheet order. The total this type quotes in W8108 is a running one, so a
/// driver that parsed sheets concurrently and committed them in completion order could report a
/// different number for the same file twice. Concurrent <em>parsing</em> is fine; the
/// <see cref="Commit"/> calls must be ordered by <c>Sheet.Index</c>. The members are individually
/// thread-safe so that an out-of-order caller reads a coherent total rather than a torn one.</para>
/// </remarks>
public sealed class UsedRangeBudget
{
    private long _committed;

    /// <summary>Creates a budget.</summary>
    /// <param name="limit">
    /// The cap, normally <see cref="ResourceLimits.MaxUsedRangeCells"/> from the run's registry.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is negative.</exception>
    public UsedRangeBudget(long limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        Limit = limit;
    }

    /// <summary>Creates a budget from a run's resolved limits.</summary>
    /// <param name="limits">The FS-12 §5 registry for this run.</param>
    /// <returns>A budget capped at <see cref="ResourceLimits.MaxUsedRangeCells"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is null.</exception>
    public static UsedRangeBudget For(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new UsedRangeBudget(limits.MaxUsedRangeCells);
    }

    /// <summary>The cap this budget measures against.</summary>
    public long Limit { get; }

    /// <summary>Used-range cells committed by the sheets already parsed.</summary>
    public long Committed => Interlocked.Read(ref _committed);

    /// <summary>
    /// Tests a sheet's running used range against what the workbook has already spent, without
    /// spending anything. Called as the extent grows so a breach is refused before the cells
    /// behind it are materialised.
    /// </summary>
    /// <param name="cells">The extent the sheet in progress spans so far.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cells"/> is negative.</exception>
    /// <exception cref="ResourceLimitException">
    /// The total passes <see cref="Limit"/>: W8108, <c>resource-limit</c>, exit 4 (FS-12 §5).
    /// </exception>
    public void Verify(long cells)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cells);
        Enforce(Committed + cells);
    }

    /// <summary>
    /// Adds a finished sheet's used range to the workbook total, testing it on the way in.
    /// </summary>
    /// <param name="cells">The extent the sheet spans.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cells"/> is negative.</exception>
    /// <exception cref="ResourceLimitException">
    /// The total passes <see cref="Limit"/>: W8108, <c>resource-limit</c>, exit 4 (FS-12 §5).
    /// </exception>
    public void Commit(long cells)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cells);
        Enforce(Interlocked.Add(ref _committed, cells));
    }

    /// <summary>
    /// The cells a rectangular extent spans, or 0 for an empty one. The corners are 1-based and
    /// inclusive, so a single cell spans 1.
    /// </summary>
    /// <param name="rows">Rows in the extent.</param>
    /// <param name="columns">Columns in the extent.</param>
    /// <returns>The product, as a <see cref="long"/> so a full-width sheet cannot overflow.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Either argument is negative.</exception>
    public static long Extent(int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);

        // long before the multiply: 1 048 576 × 16 384 is 2^34, four bits past an int.
        return (long)rows * columns;
    }

    private void Enforce(long total)
    {
        if (total > Limit)
        {
            // The message template is FS-12's: "Used range totals {n} cells; limit is {max}".
            throw new ResourceLimitException(LimitKind.UsedRangeCells, total, Limit);
        }
    }
}
