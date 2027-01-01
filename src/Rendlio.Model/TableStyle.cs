namespace Rendlio.Model;

/// <summary>
/// A part of a table or of a pivot table that a table style can give a look of its own: the values of
/// <c>ST_TableStyleType</c> (FS-01 §6.9, §6.12).
/// </summary>
/// <remarks>
/// The parts that a table has come first, in the order Excel lays them over each other: where two parts cover a cell
/// and both state a property, the later one of this list has its way (measured, sheet <c>All</c> of
/// <c>tools/oracle-probe/fs01-table-paint.py</c>). A pivot table has an order of its own.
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

    /// <summary><c>firstSubtotalColumn</c>: the subtotals of the first column field. This part and those after it only a pivot table has.</summary>
    FirstSubtotalColumn,

    /// <summary><c>secondSubtotalColumn</c>: the subtotals of the second column field.</summary>
    SecondSubtotalColumn,

    /// <summary><c>thirdSubtotalColumn</c>: the subtotals of the third column field.</summary>
    ThirdSubtotalColumn,

    /// <summary><c>firstSubtotalRow</c>: the subtotals of the first row field.</summary>
    FirstSubtotalRow,

    /// <summary><c>secondSubtotalRow</c>: the subtotals of the second row field.</summary>
    SecondSubtotalRow,

    /// <summary><c>thirdSubtotalRow</c>: the subtotals of the third row field.</summary>
    ThirdSubtotalRow,

    /// <summary><c>blankRow</c>: the empty rows that a pivot table sets behind an item.</summary>
    BlankRow,

    /// <summary><c>firstColumnSubheading</c>: the labels of the first column field.</summary>
    FirstColumnSubheading,

    /// <summary><c>secondColumnSubheading</c>: the labels of the second column field.</summary>
    SecondColumnSubheading,

    /// <summary><c>thirdColumnSubheading</c>: the labels of the third column field.</summary>
    ThirdColumnSubheading,

    /// <summary><c>firstRowSubheading</c>: the labels of the first row field, where another field follows it.</summary>
    FirstRowSubheading,

    /// <summary><c>secondRowSubheading</c>: the labels of the second row field, where another field follows it.</summary>
    SecondRowSubheading,

    /// <summary><c>thirdRowSubheading</c>: the labels of the third row field, where another field follows it.</summary>
    ThirdRowSubheading,

    /// <summary><c>pageFieldLabels</c>: the names of the fields above a pivot table that filter it.</summary>
    PageFieldLabels,

    /// <summary><c>pageFieldValues</c>: what these fields are set to.</summary>
    PageFieldValues,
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
