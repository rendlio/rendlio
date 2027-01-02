using Rendlio.Model;

namespace Rendlio.Engine;

/// <summary>
/// The cells of a workbook by sheet and place, for what shows a cell somewhere else: a chart, a linked shape.
/// A sheet is gone through once, when it is first asked for.
/// </summary>
/// <param name="workbook">The workbook.</param>
internal sealed class WorkbookCells(WorkbookModel workbook)
{
    private readonly Dictionary<string, SheetCells?> _sheets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The cells of the sheet with a name, or <see langword="null"/> where the workbook has none.</summary>
    /// <param name="sheet">The name, in capital or small letters.</param>
    internal SheetCells? On(string sheet)
    {
        if (!_sheets.TryGetValue(sheet, out SheetCells? cells))
        {
            cells = workbook.Sheets.FirstOrDefault(
                one => string.Equals(one.Name, sheet, StringComparison.OrdinalIgnoreCase)) is { } found
                ? new SheetCells(found)
                : null;
            _sheets[sheet] = cells;
        }

        return cells;
    }
}

/// <summary>The cells of one sheet by their place, and which of its rows and columns are hidden.</summary>
/// <param name="sheet">The sheet.</param>
internal sealed class SheetCells(Sheet sheet)
{
    private readonly HashSet<int> _hiddenRows =
        [.. sheet.Rows.Where(static row => row.Hidden).Select(static row => row.Index1)];

    private readonly bool[] _hiddenColumns = HiddenColumns(sheet.Columns);

    /// <summary>The sheet they are on.</summary>
    internal Sheet Sheet => sheet;

    /// <summary>The cell at a place, or <see langword="null"/>. Rows and cells stand in their order, and no list of them is made.</summary>
    /// <param name="at">The place.</param>
    internal Cell? At(CellRef at) =>
        Find(sheet.Rows, at.Row1, static row => row.Index1) is { } row ? Find(row.Cells, at.Col1, static cell => cell.Ref.Col1) : null;

    /// <summary>Which cell format a place has: that of its cell, or where there is none its row's own, its column's, or the first.</summary>
    /// <param name="at">The place.</param>
    internal int StyleAt(CellRef at)
    {
        Row? row = Find(sheet.Rows, at.Row1, static row => row.Index1);
        return (row is null ? null : Find(row.Cells, at.Col1, static cell => cell.Ref.Col1)?.XfIndex ?? (row.CustomFormat ? row.StyleXf : null))
            ?? sheet.Columns.FirstOrDefault(span => span.StyleXf is not null && span.Min <= at.Col1 && at.Col1 <= span.Max)?.StyleXf
            ?? StyleTable.DefaultStyleIndex;
    }

    internal bool IsHiddenRow(int row) => _hiddenRows.Contains(row);

    internal bool IsHiddenColumn(int column) => _hiddenColumns[column];

    /// <summary>
    /// A range without the total row of a table, if that is its last one, it has others and the table holds
    /// all of it. Excel plots the row where the range goes on below it, is that row alone, or stands beside
    /// the table.
    /// </summary>
    internal CellRange WithoutTotals(CellRange range) =>
        range.From.Row1 < range.To.Row1 && sheet.Tables.Any(table =>
            table.TotalRow
            && table.Range.To.Row1 == range.To.Row1
            && table.Range.From.Row1 <= range.From.Row1
            && table.Range.From.Col1 <= range.From.Col1
            && range.To.Col1 <= table.Range.To.Col1)
            ? new CellRange(range.From, new CellRef(range.To.Row1 - 1, range.To.Col1))
            : range;

    /// <summary>Whether each column is hidden, in one pass over the spans: a file can have as many of them as columns.</summary>
    private static bool[] HiddenColumns(IReadOnlyList<ColumnSpan> spans)
    {
        int[] begun = new int[CellRef.MaxColumn + 2];
        foreach (ColumnSpan span in spans.Where(static span => span.Hidden && span.Min <= Math.Min(span.Max, CellRef.MaxColumn)))
        {
            begun[Math.Max(span.Min, 0)]++;
            begun[Math.Min(span.Max, CellRef.MaxColumn) + 1]--;
        }

        bool[] hidden = new bool[CellRef.MaxColumn + 1];
        for (int column = 0, open = 0; column < hidden.Length; column++)
        {
            open += begun[column];
            hidden[column] = open > 0;
        }

        return hidden;
    }

    private static T? Find<T>(IReadOnlyList<T> ascending, int place, Func<T, int> placeOf)
        where T : class
    {
        int from = 0;
        int to = ascending.Count - 1;
        while (from <= to)
        {
            int middle = from + ((to - from) / 2);
            int found = placeOf(ascending[middle]);
            if (found == place)
            {
                return ascending[middle];
            }

            (from, to) = found < place ? (middle + 1, to) : (from, middle - 1);
        }

        return null;
    }
}
