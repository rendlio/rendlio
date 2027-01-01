namespace Rendlio.Model;

/// <summary>
/// A part of a table that a table style can give a look of its own: the values of
/// <c>ST_TableStyleType</c> that a table has (FS-01 §6.9).
/// </summary>
/// <remarks>
/// In the order Excel lays them over each other: where two parts cover a cell and both state a property, the
/// later one of this list has its way (measured, sheet <c>All</c> of <c>tools/oracle-probe/fs01-table-paint.py</c>).
/// </remarks>
public enum TableStylePart
{
    /// <summary><c>wholeTable</c>: every cell.</summary>
    WholeTable,

    /// <summary><c>firstColumnStripe</c>: every other band of columns, from the first column on.</summary>
    FirstColumnStripe,

    /// <summary><c>secondColumnStripe</c>: the bands of columns between those.</summary>
    SecondColumnStripe,

    /// <summary><c>firstRowStripe</c>: every other band of rows, from the first row under the heading on.</summary>
    FirstRowStripe,

    /// <summary><c>secondRowStripe</c>: the bands of rows between those.</summary>
    SecondRowStripe,

    /// <summary><c>lastColumn</c>.</summary>
    LastColumn,

    /// <summary><c>firstColumn</c>.</summary>
    FirstColumn,

    /// <summary><c>headerRow</c>.</summary>
    HeaderRow,

    /// <summary><c>totalRow</c>.</summary>
    TotalRow,

    /// <summary><c>firstHeaderCell</c>: the heading's cell in a first column that is set apart.</summary>
    FirstHeaderCell,

    /// <summary><c>lastHeaderCell</c>: the heading's cell in a last column that is set apart.</summary>
    LastHeaderCell,

    /// <summary><c>firstTotalCell</c>: the total row's cell in a first column that is set apart.</summary>
    FirstTotalCell,

    /// <summary><c>lastTotalCell</c>: the total row's cell in a last column that is set apart.</summary>
    LastTotalCell,
}

/// <summary>What a table style says of one part of a table: one <c>tableStyleElement</c> (FS-01 §6.9).</summary>
/// <param name="Part"><c>@type</c>.</param>
/// <param name="Format">The <c>dxf</c> it names. What the record leaves out, the part leaves as it is.</param>
/// <param name="Size"><c>@size</c>: how many rows or columns one band of a stripe has.</param>
public sealed record TableStyleElement(TableStylePart Part, DxfRecord Format, int Size = 1);

/// <summary>
/// The look a table can ask for by name: one <c>tableStyles/tableStyle</c> of the workbook, or one of the 60 that
/// come with Excel and that a workbook only names (FS-01 §6.9).
/// </summary>
/// <param name="Name">Its name, unescaped.</param>
/// <param name="Elements">The parts it says something of.</param>
public sealed record TableStyle(string Name, IReadOnlyList<TableStyleElement> Elements);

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
    /// <c>@id</c>, by which a slicer names the table (<see cref="TableSlicerSource.TableId"/>), or
    /// <see langword="null"/> when the part states none that can be read.
    /// </summary>
    public int? Id { get; init; }

    /// <summary><c>tableColumn/@id</c> of each column, from the first one on.</summary>
    public IReadOnlyList<int> ColumnIds { get; init; } = [];

    /// <summary>What the table's columns are filtered by; empty for a table without a filter.</summary>
    public IReadOnlyList<TableColumnFilter> Filters { get; init; } = [];

    /// <summary>
    /// The range of the table's filter, its header row included, while a column of it has a criterion;
    /// <see langword="null"/> otherwise (as <see cref="Sheet.Filter"/>).
    /// </summary>
    public CellRange? Filter { get; init; }

    /// <summary>
    /// <c>@tableBorderDxfId</c>: the format of the table itself, an index of the workbook's <c>dxfs</c> that lies over
    /// every part of the style (§6.9), or <see langword="null"/>.
    /// </summary>
    public int? BorderDxfId { get; init; }

    /// <summary>The names of its columns, as formulas say them.</summary>
    public IReadOnlyList<string> Columns { get; init; } = [];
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
