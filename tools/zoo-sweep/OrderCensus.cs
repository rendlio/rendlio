namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// The FS-01 <b>OPEN-9</b> population counters for one file, or for a whole dataset once summed.
/// </summary>
/// <remarks>
/// <para>OPEN-9 was decided on a probe (Excel refuses to open a workbook with out-of-order
/// <c>row/@r</c> or <c>c/@r</c>) plus FS-13's intake rules, and it records that the frequency
/// scan over a real population "was NOT run — there is no corpus". These counters are that scan.
/// Three quantities settle it, and W1030 measures only the first two — conflated into one code,
/// once per sheet:</para>
/// <list type="number">
/// <item>how often a real producer emits rows out of ascending <c>@r</c> order,</item>
/// <item>how often it emits a row's cells out of ascending column order,</item>
/// <item>how often it omits <c>@r</c> altogether — the shape FS-01 §3 says is ordinary input and
/// must never warn, so the count of files relying on it is what shows the never-warn rule
/// carrying real weight rather than being a theoretical nicety.</item>
/// </list>
/// </remarks>
/// <param name="SheetsScanned">Worksheet parts the census read.</param>
/// <param name="SheetsWithOutOfOrderRows">Sheets holding at least one row whose <c>@r</c> is not above its predecessor's.</param>
/// <param name="SheetsWithOutOfOrderCells">Sheets holding at least one row whose cells are not in ascending column order.</param>
/// <param name="SheetsWithImplicitRows">Sheets holding at least one <c>row</c> with no <c>@r</c>.</param>
/// <param name="SheetsWithImplicitCells">Sheets holding at least one <c>c</c> with no <c>@r</c>.</param>
/// <param name="Rows">Rows seen.</param>
/// <param name="RowsWithoutR">Rows with no <c>@r</c>.</param>
/// <param name="RowsOutOfOrder">Rows whose <c>@r</c> is strictly lower than a preceding row's — FS-01 §3's wording exactly.</param>
/// <param name="RowsDuplicate">Rows repeating an index already declared. Equal is not lower, so these are NOT out of order (FS-01 OPEN-23 (d)); counted separately because folding them in is the easy way to overstate OPEN-9.</param>
/// <param name="Cells">Cells seen.</param>
/// <param name="CellsWithoutR">Cells with no <c>@r</c>.</param>
/// <param name="CellsOutOfOrder">Cells whose column is strictly lower than a preceding cell's in the same row.</param>
/// <param name="CellsDuplicate">Cells repeating a column already declared in the same row.</param>
/// <param name="UnusableRefs">
/// <c>@r</c> values the census cannot place: not an integer, not an A1 reference, or outside the
/// <c>1..CellRef.MaxRow</c> / <c>1..CellRef.MaxColumn</c> grid. They are counted and then left
/// out of the ordering comparison entirely — an index that addresses nothing is not evidence
/// either way, and treating it as one is how a fuzzer-mutated <c>r="231999999999940"</c> turns
/// into a fabricated out-of-order finding. Counted rather than dropped, so the scan never
/// reports a population it did not actually measure.
/// </param>
internal sealed record OrderCensus(
    long SheetsScanned,
    long SheetsWithOutOfOrderRows,
    long SheetsWithOutOfOrderCells,
    long SheetsWithImplicitRows,
    long SheetsWithImplicitCells,
    long Rows,
    long RowsWithoutR,
    long RowsOutOfOrder,
    long Cells,
    long CellsWithoutR,
    long CellsOutOfOrder,
    long RowsDuplicate,
    long CellsDuplicate,
    long UnusableRefs)
{
    /// <summary>A census that saw nothing.</summary>
    internal static OrderCensus Empty { get; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Whether this file, or this dataset, holds any out-of-order row at all.</summary>
    internal bool HasOutOfOrderRows => RowsOutOfOrder > 0;

    /// <summary>Whether this file, or this dataset, holds any out-of-order cell at all.</summary>
    internal bool HasOutOfOrderCells => CellsOutOfOrder > 0;

    /// <summary>Whether any <c>@r</c> was omitted — the shape FS-01 §3 never warns about.</summary>
    internal bool HasImplicitReferences => RowsWithoutR > 0 || CellsWithoutR > 0;

    /// <summary>Whether the census read anything at all.</summary>
    internal bool IsEmpty => SheetsScanned == 0 && Rows == 0 && Cells == 0;

    /// <summary>Adds two censuses member by member.</summary>
    /// <param name="left">One census.</param>
    /// <param name="right">The other.</param>
    /// <returns>Their sum.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static OrderCensus operator +(OrderCensus left, OrderCensus right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return new OrderCensus(
            left.SheetsScanned + right.SheetsScanned,
            left.SheetsWithOutOfOrderRows + right.SheetsWithOutOfOrderRows,
            left.SheetsWithOutOfOrderCells + right.SheetsWithOutOfOrderCells,
            left.SheetsWithImplicitRows + right.SheetsWithImplicitRows,
            left.SheetsWithImplicitCells + right.SheetsWithImplicitCells,
            left.Rows + right.Rows,
            left.RowsWithoutR + right.RowsWithoutR,
            left.RowsOutOfOrder + right.RowsOutOfOrder,
            left.Cells + right.Cells,
            left.CellsWithoutR + right.CellsWithoutR,
            left.CellsOutOfOrder + right.CellsOutOfOrder,
            left.RowsDuplicate + right.RowsDuplicate,
            left.CellsDuplicate + right.CellsDuplicate,
            left.UnusableRefs + right.UnusableRefs);
    }

    /// <summary>The operator's named form, for callers that cannot use it (CA2225).</summary>
    /// <param name="other">The census to add.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    public OrderCensus Add(OrderCensus other) => this + other;
}
