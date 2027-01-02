using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>One button of a slicer.</summary>
/// <param name="Text">Its text.</param>
/// <param name="Selected">Whether its item is selected.</param>
/// <param name="HasData">Whether the other filters leave something of it.</param>
internal sealed record SlicerButton(string Text, bool Selected, bool HasData);

/// <summary>What is not certain about the buttons of a slicer, or why there are none.</summary>
[Flags]
internal enum SlicerDoubts
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Their order: texts in a script, or names of two lists, that Excel was not asked about.</summary>
    Order = 1,

    /// <summary>Whether one has data: another column has a filter that is not worked out.</summary>
    Data = 2,

    /// <summary>There are none: the file does not hold what the slicer filters, or not in a way that is read.</summary>
    Missing = 4,

    /// <summary>
    /// There are none: the slicers of the workbook look at more rows than <see cref="SlicerItems.MaxRows"/>, or have more
    /// items than <see cref="SlicerItems.MaxItems"/>.
    /// </summary>
    TooManyRows = 8,
}

/// <summary>The buttons of a slicer, in Excel's order.</summary>
/// <param name="Buttons">The buttons.</param>
/// <param name="Doubts">What is not certain about them.</param>
internal sealed record SlicerButtons(IReadOnlyList<SlicerButton> Buttons, SlicerDoubts Doubts);

/// <summary>
/// The items of a slicer (FS-03 §14.2). A pivot table's slicer brings them in its file. A table's has none there: they
/// are the texts its column shows, and which of them are selected and have data follows from the table's filters.
/// </summary>
/// <remarks>One instance for a conversion. A column that several slicers show is read once.</remarks>
internal sealed class SlicerItems
{
    /// <summary>
    /// How many rows all the slicers of a workbook may look at together: twenty columns of a full sheet. A file can
    /// name as many slicers of its longest table as it likes, and each reads it from top to bottom.
    /// </summary>
    internal const long MaxRows = 20L * 1_048_576L;

    /// <summary>
    /// How many items all of them may have together: two columns of a full sheet in which no text comes twice. A text
    /// counts as one more for every <see cref="CharactersOfOne"/>.
    /// </summary>
    internal const int MaxItems = 2 * 1_048_576;

    /// <summary>The characters that are kept or looked at for the price of one item or one button.</summary>
    internal const int CharactersOfOne = 32;

    /// <summary>What Excel calls the item of the empty cells.</summary>
    private const string Blank = "(blank)";

    private const int DayFormat = 14;
    private const int TimeFormat = 19;
    private const int DayAndTimeFormat = 22;

    private static readonly string[][] Lists =
    [
        ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"],
        ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"],
        [
            "January", "February", "March", "April", "May", "June", "July", "August", "September", "October",
            "November", "December",
        ],
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"],
    ];

    private readonly StyleTable _styles;
    private readonly CellDisplayFormatter _display;
    private readonly SlicerFilters _filters;
    private readonly CheckpointCounter? _rows;
    private readonly Dictionary<NumberKey, (Sheet Sheet, SheetTable Table)> _tables = [];
    private readonly Dictionary<SlicerSource, SlicerButtons> _known = [];
    private long _left = MaxRows;
    private int _itemsLeft;

    /// <summary>Creates the reader of a workbook's slicers.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="styles">Its styles.</param>
    /// <param name="culture">What a format that names no language is written in.</param>
    /// <param name="regional">The run's regional profile, or none.</param>
    /// <param name="governor">The run's governor, or none for a caller without one.</param>
    /// <param name="maxItems">How many items they may have together.</param>
    internal SlicerItems(
        WorkbookModel workbook,
        StyleTable styles,
        CultureSpec culture,
        RegionalComposition? regional,
        ResourceGovernor? governor,
        int maxItems = MaxItems)
    {
        _itemsLeft = maxItems;
        _styles = styles;
        _filters = new SlicerFilters(workbook.DateSystem);
        _rows = governor is null ? null : CheckpointCounter.PerRow(governor, PipelineStage.Layout);

        // A report of its own: what there is to say of a number format is said of the cells that have it.
        _display = new CellDisplayFormatter(
            styles, culture, workbook.DateSystem, new ReportBuilder(LayoutStageMessages.Messages), regional);

        foreach (Sheet sheet in workbook.Sheets)
        {
            foreach (SheetTable table in sheet.Tables)
            {
                if (table.Id is int id)
                {
                    _ = _tables.TryAdd(id, (sheet, table));
                }
            }
        }
    }

    /// <summary>The kinds of item in the order Excel lists them.</summary>
    private enum ItemKind
    {
        Number,
        Text,
        False,
        True,
        Error,
        Blank,
    }

    /// <summary>The buttons of one slicer.</summary>
    /// <param name="source">What it filters, or <see langword="null"/> when the file does not say.</param>
    /// <returns>The buttons; none when they are <see cref="SlicerDoubts.Missing"/> or there are too many rows to look at.</returns>
    internal SlicerButtons Of(SlicerSource? source)
    {
        if (source is null)
        {
            return new SlicerButtons([], SlicerDoubts.Missing);
        }

        if (!_known.TryGetValue(source, out SlicerButtons? buttons))
        {
            buttons = source switch
            {
                PivotSlicerSource pivot => Listed(pivot),
                TableSlicerSource table => Read(table),
                _ => new SlicerButtons([], SlicerDoubts.Missing),
            };
            _known.Add(source, buttons);
        }

        return buttons;
    }

    private static List<SlicerButton> Arranged(List<SlicerButton> buttons, SlicerNoData noData) => noData switch
    {
        SlicerNoData.NotShown => [.. buttons.Select(static button => button with { HasData = true })],
        SlicerNoData.Hidden => [.. buttons.Where(static button => button.HasData)],
        SlicerNoData.Last =>
            [.. buttons.Where(static button => button.HasData), .. buttons.Where(static button => !button.HasData)],
        _ => buttons,
    };

    /// <summary>The place of the first row from an index on.</summary>
    private static int FirstRow(IReadOnlyList<Row> rows, int index)
    {
        (int low, int high) = (0, rows.Count);
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            (low, high) = rows[middle].Index1 < index ? (middle + 1, high) : (low, middle);
        }

        return low;
    }

    /// <summary>The items in Excel's order: numbers, texts, FALSE, TRUE, errors, and at the end the empty cells.</summary>
    private static List<Item> Ordered(Item[] items, TableSlicerSource source, ref SlicerDoubts doubts)
    {
        foreach (Item item in items)
        {
            item.Word = SlicerOrder.Read(item.Text);
        }

        if (source.CustomLists && !Place(items))
        {
            doubts |= SlicerDoubts.Order;
        }

        Array.Sort(items, static (x, y) => Compare(x, y) is int order and not 0 ? order : SlicerOrder.Instance.Compare(x.Word, y.Word));
        for (int at = 1; at < items.Length; at++)
        {
            if (Compare(items[at - 1], items[at]) == 0 && !SlicerOrder.IsCertain(items[at - 1].Word, items[at].Word))
            {
                doubts |= SlicerDoubts.Order;
                break;
            }
        }

        List<Item> ordered = [.. items];
        if (source.Descending)
        {
            // The mirror image, but for the empty cells, which stay at the end.
            int blank = ordered.Count > 0 && ordered[^1].Kind == ItemKind.Blank ? 1 : 0;
            ordered.Reverse(0, ordered.Count - blank);
        }

        return ordered;

        static int Compare(Item x, Item y)
        {
            int order = x.Kind.CompareTo(y.Kind);
            order = order != 0 ? order : x.Listed.CompareTo(y.Listed);
            return order != 0 ? order : x.Number.CompareTo(y.Number);
        }
    }

    /// <summary>
    /// Gives the names of days and months their place in the week and in the year, in front of every other text.
    /// </summary>
    /// <returns>Whether the order is known: names of more than one list follow no rule that was found.</returns>
    private static bool Place(Item[] items)
    {
        Item[] named = [.. items.Where(static item =>
            item.Kind == ItemKind.Text && Lists.Any(list => list.Contains(item.Text, StringComparer.OrdinalIgnoreCase)))];
        if (named.Length == 0)
        {
            return true;
        }

        string[]? one = Array.Find(Lists, list =>
            Array.TrueForAll(named, item => list.Contains(item.Text, StringComparer.OrdinalIgnoreCase)));
        string[] order = one ?? [.. Lists.SelectMany(static list => list)];
        foreach (Item item in named)
        {
            item.Listed = Array.FindIndex(order, name => string.Equals(name, item.Text, StringComparison.OrdinalIgnoreCase));
        }

        return one is not null;
    }

    /// <summary>The number format of a date in a field without one (measured): a time, a day, or both.</summary>
    private static int DateFormat(double serial) =>
        serial < 1.0 ? TimeFormat : serial % 1.0 == 0.0 ? DayFormat : DayAndTimeFormat;

    private SlicerButtons Listed(PivotSlicerSource source)
    {
        bool general = string.Equals(
            BuiltInFormatCodes.Resolve(_styles.NumberFormats, source.NumberFormatId).Code,
            BuiltInFormatCodes.General,
            StringComparison.OrdinalIgnoreCase);
        List<SlicerButton> buttons = new(source.Items.Count);
        foreach (PivotSlicerItem item in source.Items)
        {
            _rows?.Advance();
            double? number = (item.Value as ModelValue.Number)?.Value;
            string text = item.Caption ?? Shown(item.Value, number is not { } serial
                ? CellFormat.Default
                : CellFormat.Default with { NumberFormatId = general && item.IsDate ? DateFormat(serial) : source.NumberFormatId });

            // A number that shows nothing, a negative one in a format for dates, has a button without a text.
            buttons.Add(new SlicerButton(text.Length == 0 && number is null ? Blank : text, item.Selected, item.HasData));
        }

        // Measured: they stand as the file lists them, whatever it says of the ones without data. Where these have no
        // button, Excel prints as many from the top as have data; its own files list the others behind them.
        return new SlicerButtons(
            source.NoData == SlicerNoData.Hidden ? buttons[..buttons.Count(static button => button.HasData)] : buttons,
            SlicerDoubts.None);
    }

    private SlicerButtons Read(TableSlicerSource source)
    {
        if (!_tables.TryGetValue(source.TableId, out (Sheet Sheet, SheetTable Table) at)
            || Column(at.Table, source.ColumnId) is not int column)
        {
            return new SlicerButtons([], SlicerDoubts.Missing);
        }

        (Sheet sheet, SheetTable table) = at;
        int first = table.Range.From.Row1 + (table.HeaderRow ? 1 : 0);
        int last = table.Range.To.Row1 - (table.TotalRow ? 1 : 0);
        TableColumnFilter? own = table.Filters.FirstOrDefault(filter => filter.Column == column);
        TableColumnFilter[] others = [.. table.Filters.Where(filter => filter.Column != column)];

        long cost = Math.Max(0L, (long)last - first + 1L) * (1L + others.Length);
        if (cost > _left)
        {
            return new SlicerButtons([], SlicerDoubts.TooManyRows);
        }

        _left -= cost;
        Dictionary<string, Item> items = new(StringComparer.OrdinalIgnoreCase);
        int next = FirstRow(sheet.Rows, first);
        for (int index = first; index <= last; index++)
        {
            _rows?.Advance();
            Row? row = next < sheet.Rows.Count && sheet.Rows[next].Index1 == index ? sheet.Rows[next++] : null;
            (ModelValue value, string text) = Cell(sheet, row, table.Range.From.Col1 + column);
            if (!items.TryGetValue(text, out Item? item))
            {
                _itemsLeft -= 1 + (text.Length / CharactersOfOne);
                if (_itemsLeft < 0)
                {
                    _itemsLeft = 0;
                    return new SlicerButtons([], SlicerDoubts.TooManyRows);
                }

                items.Add(text, item = new Item(text, value));
            }

            // A filter that is not a list selects none of the buttons.
            bool passes = own is null || _filters.Passes(own, value, text) == true;
            item.Selected |= passes;
            if (item.HasData)
            {
                continue;
            }

            if (!(row?.Hidden ?? sheet.Format.ZeroHeight))
            {
                item.HasData = true;
            }
            else if (own is not null && !passes)
            {
                // Hidden by the slicer's own column: it has data when no other column hides it as well.
                bool? left = Left(others, sheet, row, table.Range.From.Col1);
                item.HasData = left == true;
                item.MayHaveData |= left is null;
            }
        }

        SlicerDoubts doubts = items.Values.Any(static item => item is { HasData: false, MayHaveData: true })
            ? SlicerDoubts.Data
            : SlicerDoubts.None;
        List<SlicerButton> buttons = Ordered([.. items.Values], source, ref doubts).ConvertAll(static item =>
            new SlicerButton(item.Text.Length == 0 ? Blank : item.Text, item.Selected, item.HasData));
        return new SlicerButtons(Arranged(buttons, source.NoData), doubts);
    }

    private static int? Column(SheetTable table, int id)
    {
        for (int at = 0; at < table.ColumnIds.Count && at <= table.Range.To.Col1 - table.Range.From.Col1; at++)
        {
            if (table.ColumnIds[at] == id)
            {
                return at;
            }
        }

        return null;
    }

    /// <summary>Whether a row passes all of the filters; <see langword="null"/> when that cannot be told.</summary>
    private bool? Left(TableColumnFilter[] filters, Sheet sheet, Row? row, int firstColumn)
    {
        bool? passes = true;
        foreach (TableColumnFilter filter in filters)
        {
            (ModelValue value, string text) = Cell(sheet, row, firstColumn + filter.Column);
            bool? one = _filters.Passes(filter, value, text);
            if (one == false)
            {
                return false;
            }

            passes = one is null ? null : passes;
        }

        return passes;
    }

    private (ModelValue Value, string Text) Cell(Sheet sheet, Row? row, int column) =>
        row is not null && CenterContinuousRuns.CellAt(row, column) is { } cell
            ? (cell.Value, Shown(cell.Value, _styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns))))
            : (ModelValue.Blank.Instance, string.Empty);

    /// <summary>What a cell shows, without the blanks around it.</summary>
    private string Shown(ModelValue value, CellFormat format) => value is ModelValue.Blank
        ? string.Empty
        : string.Concat(_display
            .Display(value, format, ErrorDisplay.Displayed, ReportLocation.ForSheet("-"))
            .Segments
            .OfType<OutText>()
            .Select(static segment => segment.Text))
            .Trim(' ');

    /// <summary>One item while its column is read.</summary>
    private sealed class Item(string text, ModelValue value)
    {
        /// <summary>Its text as the first cell shows it; empty for the empty cells.</summary>
        internal string Text { get; } = text;

        /// <summary>What it is, by its first cell.</summary>
        internal ItemKind Kind { get; } = value switch
        {
            _ when text.Length == 0 => ItemKind.Blank,
            ModelValue.Number => ItemKind.Number,
            ModelValue.Boolean { Value: false } => ItemKind.False,
            ModelValue.Boolean => ItemKind.True,
            ModelValue.Error => ItemKind.Error,
            _ => ItemKind.Text,
        };

        /// <summary>The number in its first cell.</summary>
        internal double Number { get; } = value is ModelValue.Number number ? number.Value : 0.0;

        /// <summary>Its text taken apart for the order.</summary>
        internal SlicerOrder.Word Word { get; set; }

        /// <summary>Its place among the days or the months; behind all of them when it is neither.</summary>
        internal int Listed { get; set; } = int.MaxValue;

        /// <summary><see cref="SlicerButton.Selected"/>.</summary>
        internal bool Selected { get; set; }

        /// <summary><see cref="SlicerButton.HasData"/>.</summary>
        internal bool HasData { get; set; }

        /// <summary>Whether it has data for all that can be told.</summary>
        internal bool MayHaveData { get; set; }
    }
}
