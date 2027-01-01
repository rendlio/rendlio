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
    private readonly Dictionary<CellRef, Cell> _cells =
        sheet.Rows.SelectMany(static row => row.Cells).ToDictionary(static cell => cell.Ref);

    private readonly HashSet<int> _hiddenRows =
        [.. sheet.Rows.Where(static row => row.Hidden).Select(static row => row.Index1)];

    /// <summary>The sheet they are on.</summary>
    internal Sheet Sheet => sheet;

    internal Cell? At(CellRef at) => _cells.GetValueOrDefault(at);

    internal bool IsHiddenRow(int row) => _hiddenRows.Contains(row);

    internal bool IsHiddenColumn(int column) =>
        sheet.Columns.Any(span => span.Hidden && span.Min <= column && column <= span.Max);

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
}
