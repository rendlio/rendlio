namespace Rendlio.Model;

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

/// <summary>What one row or one column of a pivot table's body holds: <c>i/@t</c> (<c>ST_ItemType</c>, FS-01 §4.11).</summary>
public enum PivotLineKind
{
    /// <summary><c>data</c>: values under one item, or an item's own line above the items of the next field.</summary>
    Item,

    /// <summary><c>default</c>, <c>sum</c>, <c>avg</c> and the other functions: a subtotal.</summary>
    Subtotal,

    /// <summary><c>grand</c>: a grand total.</summary>
    GrandTotal,

    /// <summary><c>blank</c>: the empty row behind an item.</summary>
    Blank,
}

/// <summary>One row or one column of a pivot table's body: <c>rowItems/i</c> or <c>colItems/i</c> (FS-01 §4.11).</summary>
/// <param name="Kind">What it holds.</param>
/// <param name="Level">
/// <c>@r</c>: the first field, counted from 0, whose item begins here; for a subtotal the field whose item it adds up.
/// </param>
/// <param name="Labels">How many fields, from that one on, begin an item here: the number of <c>x</c> elements.</param>
/// <param name="Value"><c>@i</c>: which of the value fields it holds, counted from 0.</param>
public readonly record struct PivotLine(PivotLineKind Kind, int Level, int Labels, int Value = 0)
{
    /// <summary>Whether an item of a field begins here.</summary>
    /// <param name="field">The field's place on its axis, counted from 0.</param>
    /// <returns><see langword="true"/> when the line has the label of such an item.</returns>
    public bool Begins(int field) => Kind is PivotLineKind.Item && Level <= field && field < (long)Level + Labels;
}

/// <summary>What a cell of a pivot table is to the buttons that fold an item (FS-01 §6.12).</summary>
public enum PivotLabelKind
{
    /// <summary>No label with such a button, and what every cell outside a pivot table is.</summary>
    None,

    /// <summary>The label of an item: the button has its room before the text.</summary>
    Foldable,

    /// <summary>The same, and each step of the cell's indent is wider by half a button.</summary>
    FoldableInSteps,
}

/// <summary>One field on the rows or the columns of a pivot table: <c>rowFields/field</c>, <c>colFields/field</c>.</summary>
/// <param name="IsValues">Whether it is no field of the data but the place of several value fields, <c>@x="-2"</c>.</param>
/// <param name="Outline"><c>pivotField/@outline</c>: its items stand on lines of their own above those of the next field.</param>
/// <param name="Compact"><c>pivotField/@compact</c>: the next field shares its column.</param>
/// <param name="BreaksPages"><c>pivotField/@insertPageBreak</c>: each of its items but the first begins a page.</param>
public sealed record PivotAxisField(bool IsValues, bool Outline, bool Compact, bool BreaksPages)
{
    /// <summary>Whether the next field has its labels in the column of this one, as in the compact form.</summary>
    public bool SharesItsColumn => Outline && Compact;
}

/// <summary>The rows or the columns of a pivot table: its fields and the lines of its body (FS-01 §4.11).</summary>
/// <param name="Fields">The fields from the outermost to the innermost.</param>
/// <param name="Lines">The lines in their order, the first being that of the first value.</param>
public sealed record PivotAxis(IReadOnlyList<PivotAxisField> Fields, IReadOnlyList<PivotLine> Lines)
{
    /// <summary>The axis of a pivot table that says nothing of it.</summary>
    public static PivotAxis None { get; } = new([], []);
}

/// <summary>The fields above a pivot table that filter it: <c>pageFields</c> (FS-01 §4.11).</summary>
/// <param name="Count">How many there are.</param>
/// <param name="Rows"><c>location/@rowPageCount</c>: how many rows they take.</param>
/// <param name="Columns"><c>location/@colPageCount</c>: in how many groups they stand beside each other.</param>
/// <param name="OverThenDown"><c>@pageOverThenDown</c>: the second stands beside the first and not under it.</param>
public readonly record struct PivotPageFields(int Count, int Rows, int Columns, bool OverThenDown);

/// <summary>
/// A rule of the sheet that Excel works out for each group of a pivot table and not over all of its cells:
/// <c>conditionalFormats/conditionalFormat</c> with <c>@type</c> <c>row</c> or <c>column</c> (FS-04 §5.5).
/// </summary>
/// <param name="Priority"><c>@priority</c>: the one of the <c>cfRule</c> on the sheet.</param>
/// <param name="ByColumns">
/// Whether a group is the cells of one row under one item on the columns, and not those of one column beside one item on
/// the rows.
/// </param>
public readonly record struct PivotGroupedRule(int Priority, bool ByColumns);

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
    PivotTableStyleInfo? Style)
{
    /// <summary>The part it stands in; a pivot chart's buttons have their names from there.</summary>
    public string? PartName { get; init; }

    /// <summary>The first cell of its values; past the end of the range in a direction in which it has none.</summary>
    public (int Row1, int Col1) FirstValue => (
        Range.From.Row1 + Math.Min(FirstDataRow, Range.To.Row1 - Range.From.Row1 + 1),
        Range.From.Col1 + Math.Min(FirstDataColumn, Range.To.Col1 - Range.From.Col1 + 1));

    /// <summary>The row with the labels of its first column field; those of the others stand below it one by one.</summary>
    public int FirstColumnLabels => Math.Max(Range.From.Row1, FirstValue.Row1 - Columns.Fields.Count);

    /// <summary>Its rows, or <see cref="PivotAxis.None"/> when the part does not state them.</summary>
    public PivotAxis Rows { get; init; } = PivotAxis.None;

    /// <summary>Its columns, or <see cref="PivotAxis.None"/>.</summary>
    public PivotAxis Columns { get; init; } = PivotAxis.None;

    /// <summary>Whether it has a value field; one without is a list of its items.</summary>
    public bool HasValues { get; init; }

    /// <summary>Whether it has a column of grand totals: <c>@colGrandTotals</c>.</summary>
    public bool GrandTotals { get; init; } = true;

    /// <summary>The fields that filter it.</summary>
    public PivotPageFields PageFields { get; init; }

    /// <summary><c>@showDrill</c>: an item that can be folded has a button on the screen, and room for it on paper.</summary>
    public bool FoldButtons { get; init; } = true;

    /// <summary>Whether Excel prints these buttons, too: <c>@printDrill</c>. This engine leaves them out (FS-01 §6.12).</summary>
    public bool PrintsFoldButtons { get; init; }

    /// <summary>
    /// <c>@itemPrintTitles</c>: a page that begins between two labels has those of the items it goes on with in its first row.
    /// </summary>
    public bool RepeatsLabels { get; init; }

    /// <summary>The rules of the sheet that are worked out group by group.</summary>
    public IReadOnlyList<PivotGroupedRule> GroupedRules { get; init; } = [];

    /// <summary><c>@indent</c>: how many steps further right a field stands that shares the column of the one before it.</summary>
    public int Indent { get; init; } = 1;
}
