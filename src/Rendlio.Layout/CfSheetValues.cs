using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One sheet's cached cell values, by address — the sparse grid FS-01 §4.1 built, read the way
/// FS-04 needs it.
/// </summary>
/// <remarks>
/// <para><b>Two callers, one reader.</b> FS-04 §3 asks for the value of the cell being evaluated
/// (through its merge anchor), and §5.1 asks for the value of the cell a <c>cellIs</c> operand
/// reference resolves to. Those are different addresses on the same grid, so the lookup is a type
/// rather than a private method on the evaluator.</para>
/// <para><b>Binary search, not a dictionary</b> (FS-01 §4.1 keeps rows and their cells sparse and
/// ascending): FS-12 §5 lets a file state fifty million cells, and an index of that size would be
/// paid for by every sheet whether or not it carries a single CF rule. §5.1's operand lookup is one
/// probe per (rule, cell) pair, which §8's own evaluation cap already bounds.</para>
/// </remarks>
internal sealed class CfSheetValues
{
    private readonly IReadOnlyList<Row> _rows;

    /// <summary>Wraps a sheet's rows.</summary>
    /// <param name="rows">The rows, ascending by <see cref="Row.Index1"/> (FS-01 §4.1).</param>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is null.</exception>
    internal CfSheetValues(IReadOnlyList<Row> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _rows = rows;
    }

    /// <summary>A sheet with no rows at all — every address is <see cref="CellValue.Blank"/>.</summary>
    internal static CfSheetValues Empty { get; } = new([]);

    /// <summary>
    /// The cell's cached value, or <see cref="CellValue.Blank"/> where the sheet holds no such
    /// cell — which FS-01 §4.1 makes the same thing as an empty one.
    /// </summary>
    /// <param name="cell">The address. One outside the addressable grid simply holds nothing.</param>
    /// <returns>The value.</returns>
    internal CellValue At(CellRef cell)
    {
        if (RowAt(cell.Row1) is not Row row)
        {
            return CellValue.Blank.Instance;
        }

        IReadOnlyList<Cell> cells = row.Cells;
        int column = BinarySearch(cells.Count, index => cells[index].Ref.Col1.CompareTo(cell.Col1));
        return column < 0 ? CellValue.Blank.Instance : cells[column].Value;
    }

    /// <summary>The row the sheet states at an index, or null for one it does not.</summary>
    /// <param name="row1">The row, counted from 1.</param>
    internal Row? RowAt(int row1)
    {
        int at = BinarySearch(_rows.Count, index => _rows[index].Index1.CompareTo(row1));
        return at < 0 ? null : _rows[at];
    }

    /// <summary>Index of the entry <paramref name="compare"/> reports as equal, or −1.</summary>
    private static int BinarySearch(int count, Func<int, int> compare)
    {
        int low = 0;
        int high = count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            int order = compare(middle);
            if (order == 0)
            {
                return middle;
            }

            if (order < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return -1;
    }
}
