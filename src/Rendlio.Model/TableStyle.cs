namespace Rendlio.Model;

/// <summary>
/// The style a table asks for, and the parts of it the table switches on: <c>tableStyleInfo</c>
/// (FS-01 §4.11).
/// </summary>
/// <param name="Name">
/// The name of the style: one of Excel's own or one of the workbook's <c>tableStyles</c>.
/// <see langword="null"/> when the element names none, and the table then has no style.
/// </param>
/// <param name="FirstColumn"><c>@showFirstColumn</c>: the first column is set apart.</param>
/// <param name="LastColumn"><c>@showLastColumn</c>: the last column is set apart.</param>
/// <param name="RowStripes"><c>@showRowStripes</c>: the rows are striped.</param>
/// <param name="ColumnStripes"><c>@showColumnStripes</c>: the columns are striped.</param>
public sealed record TableStyleInfo(
    string? Name,
    bool FirstColumn,
    bool LastColumn,
    bool RowStripes,
    bool ColumnStripes);

/// <summary>One table of a sheet: <c>xl/tables/tableN.xml</c> (FS-01 §4.11).</summary>
/// <param name="Name"><c>@displayName</c>, the name formulas use, unescaped.</param>
/// <param name="Range"><c>@ref</c>: the whole table, its header row and its total row included.</param>
/// <param name="HeaderRow">Whether the first row of the range is the header row.</param>
/// <param name="TotalRow">Whether the last row of the range is the total row.</param>
/// <param name="Style">The style it asks for, or <see langword="null"/> when it states none.</param>
public sealed record SheetTable(
    string Name,
    CellRange Range,
    bool HeaderRow,
    bool TotalRow,
    TableStyleInfo? Style)
{
    /// <summary>
    /// The range of the table's filter, its header row included, while a column of it has a criterion;
    /// <see langword="null"/> otherwise (as <see cref="Sheet.Filter"/>).
    /// </summary>
    public CellRange? Filter { get; init; }
}

/// <summary>
/// The style a pivot table asks for, and the parts of it the pivot table switches on:
/// <c>pivotTableStyleInfo</c> (FS-01 §4.11).
/// </summary>
/// <param name="Name">
/// The name of the style, as for a table. <see langword="null"/> when the element names none.
/// </param>
/// <param name="RowHeaders"><c>@showRowHeaders</c>: the row labels are set apart.</param>
/// <param name="ColumnHeaders"><c>@showColHeaders</c>: the column labels are set apart.</param>
/// <param name="RowStripes"><c>@showRowStripes</c>: the rows are striped.</param>
/// <param name="ColumnStripes"><c>@showColStripes</c>: the columns are striped.</param>
/// <param name="LastColumn"><c>@showLastColumn</c>: the last column is set apart.</param>
public sealed record PivotTableStyleInfo(
    string? Name,
    bool RowHeaders,
    bool ColumnHeaders,
    bool RowStripes,
    bool ColumnStripes,
    bool LastColumn);

/// <summary>One pivot table of a sheet: <c>xl/pivotTables/pivotTableN.xml</c> (FS-01 §4.11).</summary>
/// <param name="Name"><c>@name</c>, unescaped, or <see langword="null"/> when the part states none.</param>
/// <param name="Range">
/// <c>location/@ref</c>: the pivot table without its page fields, which stand above it.
/// </param>
/// <param name="FirstHeaderRow">
/// <c>location/@firstHeaderRow</c> as the file states it, counted from the first row of the range.
/// </param>
/// <param name="FirstDataRow">
/// <c>location/@firstDataRow</c>: the row of the range the values begin in, the first being 0.
/// </param>
/// <param name="FirstDataColumn">
/// <c>location/@firstDataCol</c>: the column of the range the values begin in, the first being 0.
/// </param>
/// <param name="Style">The style it asks for, or <see langword="null"/> when it states none.</param>
public sealed record SheetPivotTable(
    string? Name,
    CellRange Range,
    int FirstHeaderRow,
    int FirstDataRow,
    int FirstDataColumn,
    PivotTableStyleInfo? Style);
