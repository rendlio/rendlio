namespace Rendlio.Ooxml;

/// <summary>
/// The workbook-total cell budget of FS-12 §5 (<c>RENDLIO_MAX_CELLS</c>, W8108) as the parse spends it:
/// one for every cell a sheet states.
/// </summary>
/// <remarks>
/// <para>One instance per conversion, because the limit is a <b>workbook total</b>: fifty sheets
/// of a million cells each breach a 50 M cap that no single sheet comes near. The governor does
/// not hold it for the reason FS-12 §6 gives — it owns only what is a function of elapsed time
/// and measured memory, and the size-shaped limits are "checked where the quantity is known".</para>
/// <para><b>Cells that are there, not the rectangle round them.</b> The name is from the time when a sheet
/// spent the extent its cells span. One letter typed in <c>XFD1048576</c> made that 17,179,869,184 cells of a
/// workbook that states 161, and refused a sheet of which Excel prints one page. A cell nobody states takes no
/// memory in the model. What the pages make of an empty one is counted where the pages are known, against the
/// same limit (<c>Rendlio.Layout.PageBudget</c>).</para>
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

    /// <summary>Cells committed by the sheets already parsed.</summary>
    public long Committed => Interlocked.Read(ref _committed);

    /// <summary>
    /// Tests a sheet's running count against what the workbook has already spent, without spending
    /// anything. Called for every cell before it is read, so the one past the limit is never kept.
    /// </summary>
    /// <param name="cells">The cells the sheet in progress has stated so far, this one included.</param>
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
    /// Adds a finished sheet's cells to the workbook total, testing it on the way in.
    /// </summary>
    /// <param name="cells">The cells the sheet states.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cells"/> is negative.</exception>
    /// <exception cref="ResourceLimitException">
    /// The total passes <see cref="Limit"/>: W8108, <c>resource-limit</c>, exit 4 (FS-12 §5).
    /// </exception>
    public void Commit(long cells)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cells);
        Enforce(Interlocked.Add(ref _committed, cells));
    }

    private void Enforce(long total)
    {
        if (total > Limit)
        {
            // The message template is FS-12's: "Cells {where} total {n}; limit is {max}".
            throw new ResourceLimitException(LimitKind.UsedRangeCells, "in the file", total, Limit);
        }
    }
}
