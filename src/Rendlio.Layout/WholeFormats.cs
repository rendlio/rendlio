using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §4.2 (g): how far the automatic print range goes for the fills and borders of whole rows and whole columns.
/// </summary>
/// <remarks>
/// <para>
/// Excel keeps its rows in blocks of 16, and of every row the sheet states it looks at the columns up to the last one
/// in which the sheet states a cell somewhere in that block, be it a cell without a value and without a format. A row
/// or a column that is filled as a whole paints there, unless the sheet states the cell itself.
/// </para>
/// <para>
/// What it finds counts for the columns in every block, for the rows only in the block the range ends in.
/// </para>
/// </remarks>
internal sealed class WholeFormats
{
    private const int RowsPerBlock = 16;

    private readonly Sheet _sheet;
    private readonly StyleTable _styles;

    // For every column the nearest one at or before it that has width, and that has width and a format that paints.
    private readonly int[] _shown = new int[CellRef.MaxColumn + 1];
    private readonly int[] _painted = new int[CellRef.MaxColumn + 1];

    /// <summary>The whole rows and columns of one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's styles.</param>
    /// <param name="nextShown">For every column the first one at or after it that has width.</param>
    internal WholeFormats(Sheet sheet, StyleTable styles, int[] nextShown)
    {
        _sheet = sheet;
        _styles = styles;

        bool[] paints = new bool[CellRef.MaxColumn + 1];
        foreach (ColumnSpan span in sheet.Columns.Where(static span => span.StyleXf is not null).Reverse())
        {
            // The first span that states a format counts, as it does for the cells.
            bool isPainted = PrintRegions.Paints(span.StyleXf!.Value, styles);
            for (int column = Math.Max(span.Min, 1); column <= Math.Min(span.Max, CellRef.MaxColumn); column++)
            {
                paints[column] = isPainted;
            }
        }

        for (int column = 1; column <= CellRef.MaxColumn; column++)
        {
            bool isShown = nextShown[column] == column;
            _shown[column] = isShown ? column : _shown[column - 1];
            _painted[column] = isShown && paints[column] ? column : _painted[column - 1];
        }
    }

    /// <summary>How far they reach.</summary>
    /// <param name="lastRow">The last row that counts for what stands in it; <see langword="null"/> when none does.</param>
    /// <returns>
    /// The last row that prints then, 0 when there is still none; and the last painted column of every row that has one,
    /// which can stand below that row.
    /// </returns>
    internal (int Rows, List<RegionEnd> Ends) Reach(int? lastRow)
    {
        IReadOnlyList<Row> rows = _sheet.Rows;
        List<RegionEnd> ends = [];
        int last = lastRow ?? 0;
        int lastBlock = Block(Math.Max(last, 1));
        for (int from = 0, to; from < rows.Count; from = to)
        {
            int block = Block(rows[from].Index1);
            int width = block == lastBlock ? MergedColumns(block) : 0;
            for (to = from; to < rows.Count && Block(rows[to].Index1) == block; to++)
            {
                if (rows[to].Cells is [.., { } cell])
                {
                    width = Math.Max(width, cell.Ref.Col1);
                }
            }

            for (int at = from; at < to; at++)
            {
                // Without a value anywhere Excel prints for filled rows, not for filled columns.
                Row row = rows[at];
                if ((lastRow is not null || row.CustomFormat) && LastPainted(row, width) is > 0 and int column)
                {
                    ends.Add(new RegionEnd(row.Index1, column));
                    last = block == lastBlock ? Math.Max(last, row.Index1) : last;
                }
            }
        }

        return (last, ends);
    }

    private static int Block(int row) => (row - 1) / RowsPerBlock;

    /// <summary>
    /// The last column of the merged ranges that touch a block: Excel keeps a cell for each of theirs, but none for a range that
    /// reaches the last column of the sheet (measured).
    /// </summary>
    private int MergedColumns(int block) => _sheet.Merges
        .Where(merge => merge.To.Col1 < CellRef.MaxColumn && Block(merge.From.Row1) <= block && Block(merge.To.Row1) >= block)
        .Select(static merge => merge.To.Col1)
        .DefaultIfEmpty()
        .Max();

    /// <summary>The last column up to this one that the row's own format paints, or else a column's.</summary>
    private int LastPainted(Row row, int width)
    {
        if (!PrintRegions.IsShown(row, _sheet.Format.ZeroHeight) || (row.CustomFormat && !PrintRegions.Paints(row.StyleXf, _styles)))
        {
            return 0;
        }

        int[] nearest = row.CustomFormat ? _shown : _painted;
        int at = row.Cells.Count - 1;
        int column = nearest[width];
        while (column > 0)
        {
            while (at >= 0 && row.Cells[at].Ref.Col1 > column)
            {
                at--;
            }

            if (at < 0 || row.Cells[at].Ref.Col1 < column)
            {
                break;
            }

            // The sheet states this cell, so its own format counts and not the whole one.
            column = nearest[column - 1];
        }

        return column;
    }
}
