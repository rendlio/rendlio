namespace Rendlio.Model;

/// <summary>
/// One slicer of the workbook: the box of buttons that filters a table or a pivot table (FS-01 §4.14).
/// </summary>
/// <param name="Name">
/// <c>slicer/@name</c>, unescaped: what the frame in the sheet's drawing names (<see cref="DrawingFrame.SlicerName"/>).
/// </param>
/// <param name="Caption">
/// The text of its header, <c>@caption</c>, or <see langword="null"/> where the file states none: Excel keeps the
/// room of the header then and draws nothing in it.
/// </param>
/// <param name="ShowCaption"><c>@showCaption</c>: whether it has a header.</param>
/// <param name="Columns"><c>@columnCount</c>: how many buttons stand side by side.</param>
/// <param name="RowHeightPt"><c>@rowHeight</c> in points: how high a button is.</param>
/// <param name="Style">
/// <c>@style</c>: one of the workbook's slicer styles or one that comes with Excel. <see langword="null"/> stands for
/// the workbook's own default (<see cref="SlicerStyles.DefaultSlicerStyle"/>).
/// </param>
/// <param name="Source">
/// What the buttons stand for, or <see langword="null"/> when nothing in the file says it in a way this release
/// reads: a slicer of a data model, or one whose cache or pivot cache is missing.
/// </param>
public sealed record Slicer(
    string Name,
    string? Caption,
    bool ShowCaption,
    int Columns,
    double RowHeightPt,
    string? Style,
    SlicerSource? Source)
{
    /// <summary>
    /// <c>@startItem</c>: the first item in view, counted from 0, when the buttons do not all fit.
    /// </summary>
    public int FirstItem { get; init; }
}

/// <summary>What the buttons of a <see cref="Slicer"/> stand for.</summary>
/// <param name="NoData">What it does with an item that the other filters leave nothing of.</param>
public abstract record SlicerSource(SlicerNoData NoData);

/// <summary>
/// What a slicer does with an item that has no data, because another filter hides every row of it. The items of a pivot
/// table are printed as the file lists them, in all cases but <see cref="Hidden"/>.
/// </summary>
public enum SlicerNoData
{
    /// <summary>It stands behind the others, in a look of its own: Excel's default.</summary>
    Last,

    /// <summary>It stands in its place, in a look of its own: <c>@crossFilter="showItemsWithNoData"</c>.</summary>
    InPlace,

    /// <summary>It looks like any other: <c>@crossFilter="none"</c>.</summary>
    NotShown,

    /// <summary>It has no button: <c>x15:slicerCacheHideItemsWithNoData</c>.</summary>
    Hidden,
}

/// <summary>
/// The slicer of a table: a button for each text that the cells of one column show, of which the file lists none.
/// </summary>
/// <param name="TableId"><c>x15:tableSlicerCache/@tableId</c>: <see cref="SheetTable.Id"/> of the table.</param>
/// <param name="ColumnId"><c>@column</c>: the id of the column, one of <see cref="SheetTable.ColumnIds"/>.</param>
/// <param name="Descending"><c>@sortOrder</c> is <c>descending</c>.</param>
/// <param name="CustomLists">
/// <c>@customListSort</c>: the names of the days and of the months stand in their own order.
/// </param>
/// <param name="NoData">What it does with an item that has no data.</param>
public sealed record TableSlicerSource(
    int TableId,
    int ColumnId,
    bool Descending,
    bool CustomLists,
    SlicerNoData NoData)
    : SlicerSource(NoData)
{
    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(TableId, ColumnId, Descending ? 1 : 0, CustomLists ? 1 : 0, (int)NoData);
}

/// <summary>The slicer of a pivot table, whose items the file lists in the order they are shown in.</summary>
/// <param name="Items">
/// The items that it shows: <c>tabular/items/i</c>, each with its value out of the pivot cache. Where the slicer leaves
/// out what is deleted from the source, there are as many less as are deleted, taken from the end as Excel does.
/// </param>
/// <param name="NumberFormatId">
/// The number format of the field, <c>cacheField/@numFmtId</c>: a number or a date shows in it.
/// </param>
/// <param name="NoData">What it does with an item that has no data.</param>
public sealed record PivotSlicerSource(
    IReadOnlyList<PivotSlicerItem> Items,
    int NumberFormatId,
    SlicerNoData NoData)
    : SlicerSource(NoData)
{
    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(Items.GetHashCode(), NumberFormatId, (int)NoData);
}

/// <summary>One item of a pivot table's slicer.</summary>
/// <param name="Value">
/// Its value in the pivot cache; <see cref="CellValue.Blank"/> for the item of the empty cells.
/// </param>
/// <param name="Caption">The name that the pivot table gives it, or <see langword="null"/> when it has none.</param>
/// <param name="Selected">Whether the filter lets it through: <c>i/@s</c>.</param>
/// <param name="HasData">Whether another filter leaves something of it: the opposite of <c>i/@nd</c>.</param>
public sealed record PivotSlicerItem(CellValue Value, string? Caption, bool Selected, bool HasData)
{
    /// <summary>
    /// Whether the pivot cache holds the value as a date, <c>&lt;d&gt;</c>. <see cref="Value"/> is its serial; it shows as
    /// a date also where the field has no number format.
    /// </summary>
    public bool IsDate { get; init; }
}

/// <summary>The steps a timeline counts in: <c>timeline/@level</c>.</summary>
public enum TimelineLevel
{
    /// <summary>Years.</summary>
    Years,

    /// <summary>Quarters.</summary>
    Quarters,

    /// <summary>Months.</summary>
    Months,

    /// <summary>Days.</summary>
    Days,
}

/// <summary>One timeline of the workbook: the strip of dates that filters a pivot table (FS-01 §4.14).</summary>
/// <param name="Name"><c>timeline/@name</c>, unescaped: what the frame in the sheet's drawing names.</param>
/// <param name="Caption">The text of its header: <c>@caption</c>, or empty where the file states none.</param>
/// <param name="Level"><c>@level</c>: what one block stands for.</param>
/// <param name="SelectionLevel"><c>@selectionLevel</c>: the level the selection was made in, and is written in.</param>
/// <param name="ScrollPosition"><c>@scrollPosition</c>: the first day in view, or <see langword="null"/> where the file states none.</param>
/// <param name="Style">
/// <c>@style</c>, or <see langword="null"/> for the workbook's own default
/// (<see cref="SlicerStyles.DefaultTimelineStyle"/>).
/// </param>
/// <param name="First">The first day of its axis: <c>state/bounds/@startDate</c>.</param>
/// <param name="End">The day behind the last one of its axis: <c>bounds/@endDate</c>.</param>
/// <param name="Selection">The days selected, or <see langword="null"/> when nothing is filtered.</param>
public sealed record Timeline(
    string Name,
    string Caption,
    TimelineLevel Level,
    TimelineLevel SelectionLevel,
    DateOnly? ScrollPosition,
    string? Style,
    DateOnly First,
    DateOnly End,
    TimelineSelection? Selection)
{
    /// <summary><c>@showHeader</c>: whether it has a header.</summary>
    public bool ShowHeader { get; init; } = true;

    /// <summary><c>@showSelectionLabel</c>: whether the selection is written above the blocks.</summary>
    public bool ShowSelectionLabel { get; init; } = true;

    /// <summary><c>@showTimeLevel</c>: whether the name of the level is written there.</summary>
    public bool ShowTimeLevel { get; init; } = true;

    /// <summary><c>@showHorizontalScrollbar</c>: whether it has a scroll bar.</summary>
    public bool ShowScrollBar { get; init; } = true;
}

/// <summary>The days a timeline has selected: <c>state/selection</c>.</summary>
/// <param name="First">The first one.</param>
/// <param name="Last">The last one, which is selected too.</param>
public sealed record TimelineSelection(DateOnly First, DateOnly Last);

/// <summary>
/// The look of a slicer: the parts of one <c>x14:slicerStyle</c>, and of the <c>tableStyle</c> of the same name that
/// holds the first two (FS-01 §6.10). A part that the style leaves out is <see langword="null"/>.
/// </summary>
/// <param name="Whole">The slicer: its font, its fill and the line around it.</param>
/// <param name="Header">Its header.</param>
/// <param name="Selected">A button whose item is selected.</param>
/// <param name="SelectedNoData">A selected one without data.</param>
/// <param name="Unselected">A button whose item is not selected.</param>
/// <param name="UnselectedNoData">One of these without data.</param>
/// <remarks>The style also has parts for the button under the pointer. No page has a pointer.</remarks>
public sealed record SlicerStyle(
    DxfRecord? Whole,
    DxfRecord? Header,
    DxfRecord? Selected,
    DxfRecord? SelectedNoData,
    DxfRecord? Unselected,
    DxfRecord? UnselectedNoData);

/// <summary>
/// The look of a timeline: the parts of one <c>x15:timelineStyle</c>, and of the <c>tableStyle</c> of the same name
/// that holds the first two (FS-01 §6.10). A part that the style leaves out is <see langword="null"/>.
/// </summary>
/// <param name="Whole">The timeline: its font, its fill and the line around it.</param>
/// <param name="Header">Its header.</param>
/// <param name="SelectionLabel">The selection in words.</param>
/// <param name="Level">The name of the level.</param>
/// <param name="FirstLabel">The upper row above the blocks: the years, or the months over days.</param>
/// <param name="SecondLabel">The lower row: what one block stands for.</param>
/// <param name="SelectedBlock">A block inside the selection.</param>
/// <param name="UnselectedBlock">A block outside it.</param>
/// <param name="SelectedGap">The room between two selected blocks.</param>
public sealed record TimelineStyle(
    DxfRecord? Whole,
    DxfRecord? Header,
    DxfRecord? SelectionLabel,
    DxfRecord? Level,
    DxfRecord? FirstLabel,
    DxfRecord? SecondLabel,
    DxfRecord? SelectedBlock,
    DxfRecord? UnselectedBlock,
    DxfRecord? SelectedGap);

/// <summary>The slicer styles and the timeline styles a workbook can name (FS-01 §6.10).</summary>
/// <param name="Slicers">The slicer styles by name, without regard to case.</param>
/// <param name="Timelines">The timeline styles by name, without regard to case.</param>
/// <param name="DefaultSlicerStyle"><c>x14:slicerStyles/@defaultSlicerStyle</c>.</param>
/// <param name="DefaultTimelineStyle"><c>x15:timelineStyles/@defaultTimelineStyle</c>.</param>
public sealed record SlicerStyles(
    IReadOnlyDictionary<string, SlicerStyle> Slicers,
    IReadOnlyDictionary<string, TimelineStyle> Timelines,
    string DefaultSlicerStyle,
    string DefaultTimelineStyle)
{
    /// <summary>The style of a slicer in a workbook that states no default.</summary>
    public const string FirstSlicerStyle = "SlicerStyleLight1";

    /// <summary>The style of a timeline in a workbook that states no default.</summary>
    public const string FirstTimelineStyle = "TimeSlicerStyleLight1";

    /// <summary>No style at all: what a workbook without a slicer and without a timeline has.</summary>
    public static SlicerStyles None { get; } = new(
        new Dictionary<string, SlicerStyle>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, TimelineStyle>(StringComparer.OrdinalIgnoreCase),
        FirstSlicerStyle,
        FirstTimelineStyle);
}
