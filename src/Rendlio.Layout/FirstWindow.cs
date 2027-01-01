using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The rows of a sheet down to the last one that Excel's window shows when it opens the workbook (FS-03 §3.2): those it fits
/// before it calculates, and the rows below them afterwards.
/// </summary>
/// <remarks>
/// <para>
/// Read off the pages of some twelve hundred sheets, 584 of them put together by chance (Excel 16.0.20625, 2027-01-01, with the
/// updating of the screen switched off, as programs do). Excel looks at its window twice. First each row is as high as the file
/// says, or as the formats of the columns make an empty one, and it fits those that state a height, down to the first one that
/// states none. Then it goes on from row to row, each as high as it has become, and fits what there is still room for.
/// </para>
/// <para>
/// Not followed: the one or two rows more of a workbook whose tabs are switched off, a row that states a height of nothing
/// without being hidden, and a display or a window of another size.
/// </para>
/// </remarks>
internal sealed class FirstWindow
{
    /// <summary>The room for rows under the letters of the columns, in pixels of the display.</summary>
    private const int HeightPx = 1337;

    /// <summary>The bar between two panes of which none is frozen, in the same pixels.</summary>
    private const int SplitBarPx = 3;

    /// <summary>What the pane under frozen rows has less than a window without them, in the same pixels.</summary>
    private const int FrozenEdgePx = 5;

    /// <summary>The highest row Excel makes, in points.</summary>
    private const double MaxRowPt = 409.5;

    private readonly Sheet _sheet;
    private readonly int _linePx;
    private readonly int _ownPx;
    private readonly bool _isOwnFixed;

    /// <summary>Finds the rows.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="linePx">The height of a row in the workbook's own font, in pixels of the display.</param>
    /// <param name="emptyPx">The height of an empty row under the formats of the columns, in the same pixels.</param>
    /// <param name="fittedPx">
    /// How high a row becomes, in the same pixels, or <see langword="null"/> for one that Excel does not fit. Only asked of rows
    /// that the window may show.
    /// </param>
    internal FirstWindow(Sheet sheet, int linePx, int emptyPx, Func<Row, int?> fittedPx)
    {
        _sheet = sheet;
        _linePx = linePx;

        // What a row is that states no height: as high as the sheet says where it fixes that, or hides the rows that are not listed.
        double? fixedPt = sheet.Format.CustomHeight || sheet.Format.ZeroHeight ? sheet.Format.DefaultRowHeightPt : null;
        _isOwnFixed = fixedPt is not null;
        _ownPx = fixedPt is { } stated ? RowPx(stated) : emptyPx;

        int asStated = LastAsStated();
        int asFitted = LastWith(row => row.Hidden ? 0 : fittedPx(row) ?? StatedPx(row));
        LastRow = Math.Max(asFitted, AreOfOneHeight() ? asStated : Math.Min(asStated, FirstOfOwnHeight() - 1));
    }

    /// <summary>The last row that Excel fits before it calculates, 0 where there is no room for the first one.</summary>
    internal int LastRow { get; }

    /// <summary>The last row in the window while each is as high as the file says.</summary>
    private int LastAsStated()
    {
        if (_sheet.Window.Lower is not { FrozenRows: > 0 } lower)
        {
            return LastWith(StatedPx);
        }

        // The pane under frozen rows then has nearly the room of a window without them, and a row of which one pixel is in it counts.
        int room = HeightPx - FrozenEdgePx;
        return Down(lower.TopRow1, CellRef.MaxRow, 1, ref room, StatedPx);
    }

    /// <summary>The last row there is room for, each as high as the function says.</summary>
    private int LastWith(Func<Row, int> heightPx)
    {
        SheetWindow window = _sheet.Window;
        int line = Zoomed(_linePx);
        int room = HeightPx + (window.HasHeadings ? 0 : line);
        if (window.Lower is not { } pane)
        {
            return Down(window.TopRow1, CellRef.MaxRow, line, ref room, heightPx);
        }

        if (pane.FrozenRows == 0)
        {
            // The pane above is measured from over the letters of the columns.
            room = HeightPx + line - Px(pane.SplitPt) - SplitBarPx;
            return Down(pane.TopRow1, CellRef.MaxRow, line, ref room, heightPx);
        }

        int lastFrozen = Math.Min(CellRef.MaxRow, window.TopRow1 + pane.FrozenRows - 1);
        int last = Down(window.TopRow1, lastFrozen, line, ref room, heightPx);
        return last < lastFrozen ? last : Down(pane.TopRow1, CellRef.MaxRow, line, ref room, heightPx);
    }

    /// <summary>Takes the rows from one to another out of the room, and says which was the last that had enough.</summary>
    /// <param name="from">The first row.</param>
    /// <param name="to">The last one.</param>
    /// <param name="least">How much of a row has to be in the window, or all of a lower one.</param>
    /// <param name="room">The room, in pixels of the zoomed sheet.</param>
    /// <param name="heightPx">How high a row of the file is, before the zoom.</param>
    /// <returns>The row, or the one before the first where that has no room.</returns>
    private int Down(int from, int to, int least, ref int room, Func<Row, int> heightPx)
    {
        IReadOnlyList<Row> rows = _sheet.Rows;
        int unlisted = _sheet.Format.ZeroHeight ? 0 : Zoomed(_ownPx);
        int row = from;
        for (int at = IndexFrom(rows, from); at < rows.Count && rows[at].Index1 <= to; at++)
        {
            Row entry = rows[at];
            row += Take(entry.Index1 - row, unlisted, least, ref room);
            if (row < entry.Index1 || room < 0 || Take(1, Zoomed(heightPx(entry)), least, ref room) == 0)
            {
                return row - 1;
            }

            row++;
        }

        return row + Take(to - row + 1, unlisted, least, ref room) - 1;
    }

    /// <summary>Takes so many rows of one height out of the room, and says for how many there was enough.</summary>
    private static int Take(int count, int height, int least, ref int room)
    {
        int seen = Math.Min(least, height);
        int fits = room < seen ? 0 : height == 0 ? count : Math.Min(count, ((room - seen) / height) + 1);
        room -= fits * height;
        return fits;
    }

    /// <summary>The height a row has before Excel fits it.</summary>
    private int StatedPx(Row row) => row switch
    {
        { Hidden: true } => 0,
        { HeightPt: { } stated } when !IsOfOwnHeight(row) => RowPx(stated),
        _ => _ownPx,
    };

    /// <summary>Whether a row states no height, or the sheet's own without fixing it, which is the same to Excel.</summary>
    private bool IsOfOwnHeight(Row row) =>
        row.HeightPt is not { } stated || (!row.CustomHeight && stated == _sheet.Format.DefaultRowHeightPt);

    /// <summary>Whether the rows that the file lists are all of one height, none of them fixed or hidden.</summary>
    private bool AreOfOneHeight()
    {
        int? first = _sheet.Rows.Count > 0 ? StatedPx(_sheet.Rows[0]) : null;
        return _sheet.Rows.All(row => row is { Hidden: false } and not { CustomHeight: true, HeightPt: not null } && StatedPx(row) == first);
    }

    /// <summary>
    /// The first row in the window that is as high as the sheet's rows are, or one behind the last row there can be. A frozen
    /// one does not count.
    /// </summary>
    private int FirstOfOwnHeight()
    {
        if (_isOwnFixed)
        {
            return CellRef.MaxRow + 1;
        }

        IReadOnlyList<Row> rows = _sheet.Rows;
        for (int at = IndexFrom(rows, _sheet.Window.Lower?.TopRow1 ?? _sheet.Window.TopRow1); at < rows.Count; at++)
        {
            if (!rows[at].Hidden && IsOfOwnHeight(rows[at]))
            {
                return rows[at].Index1;
            }
        }

        return CellRef.MaxRow + 1;
    }

    /// <summary>A height in pixels of the zoomed sheet. What has one at all keeps one, so that a window holds no more rows than it has pixels.</summary>
    private int Zoomed(int px) => px == 0 ? 0 : Math.Max(1, ((px * _sheet.Window.ZoomPercent) + 50) / 100);

    /// <summary>A height that a row states, in pixels of the display.</summary>
    internal static int RowPx(double heightPt) => Px(Math.Min(heightPt, MaxRowPt));

    /// <summary>A length of the file, of which Excel takes the whole pixels after it has rounded it to a quarter of one.</summary>
    private static int Px(double lengthPt) => (int)(Math.Floor((Math.Max(lengthPt, 0.0) * PrintedGrid.DisplayDpi * 4.0 / 72.0) + 0.5) / 4.0);

    private static int IndexFrom(IReadOnlyList<Row> rows, int index1)
    {
        int low = 0;
        int high = rows.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            (low, high) = rows[middle].Index1 < index1 ? (middle + 1, high) : (low, middle);
        }

        return low;
    }
}
