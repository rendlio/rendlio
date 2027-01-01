using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One pivot table with its style, or one block of the fields above it: which parts of the style cover a cell, and what
/// they come to (FS-01 §6.12).
/// </summary>
/// <remarks>
/// <para>
/// <b>Which part covers what stands in the file.</b> The rows and the columns of the body are listed there one by one,
/// item, subtotal, grand total or empty line, each with the field it belongs to; nothing is read off the cells.
/// </para>
/// <para>
/// <b>The parts lie over each other as those of a table do</b> (<see cref="StyledTable"/>), in an order of their own.
/// Where two rectangles of one part touch, the lower one and the one further right have their way.
/// </para>
/// <para>
/// All of it measured, <c>tools/oracle-probe/fs01-pivot-paint.py</c>.
/// </para>
/// </remarks>
internal sealed class StyledPivot : IStyledRange
{
    private readonly HiddenLines _hiddenRows;
    private readonly HiddenLines _hiddenColumns;
    private readonly Track[] _tracks;

    // A pivot table has few kinds of rows and columns, however long it is: a look is composed once for each pair.
    private readonly Dictionary<Place, int> _placeIds = [];
    private readonly List<Place> _places = [];
    private readonly Dictionary<int, int> _columns = [];
    private readonly Dictionary<(int Row, int Column), TableLook> _looks = [];
    private (int Row, int Id) _lastRow;

    private StyledPivot(CellRange range, Track[] tracks, HiddenLines rows, HiddenLines columns)
    {
        Range = range;
        _tracks = tracks;
        _hiddenRows = rows;
        _hiddenColumns = columns;
    }

    /// <inheritdoc/>
    public CellRange Range { get; }

    /// <summary>The formats that give a pivot table its look: those of the parts it has switched on.</summary>
    /// <param name="pivot">The pivot table.</param>
    /// <param name="styles">The workbook's styles.</param>
    /// <returns>The formats.</returns>
    internal static IEnumerable<DxfRecord> FormatsOf(SheetPivotTable pivot, StyleTable styles) =>
        ElementsOf(pivot, styles).Select(static element => element.Format);

    /// <summary>A pivot table as its style dresses it, and the fields above it.</summary>
    /// <param name="pivot">The pivot table.</param>
    /// <param name="styles">The workbook's styles.</param>
    /// <param name="rows">The hidden rows of its sheet.</param>
    /// <param name="columns">The hidden columns of its sheet.</param>
    /// <returns>Nothing for a pivot table that no style gives a look.</returns>
    internal static IEnumerable<StyledPivot> Of(SheetPivotTable pivot, StyleTable styles, HiddenLines rows, HiddenLines columns)
    {
        var elements = ElementsOf(pivot, styles).ToDictionary(static element => element.Part);
        if (elements.Count == 0)
        {
            yield break;
        }

        foreach ((CellRange range, IEnumerable<PivotPart> parts) in
            new PivotParts(pivot, part => elements.TryGetValue(part, out TableStyleElement? element) ? element.Size : 1).All())
        {
            Track[] tracks =
            [
                .. parts
                    .Where(one => elements.ContainsKey(one.Part))
                    .Select(one => new Track(one.Part, elements[one.Part].Format, one.Rows, one.Columns))
                    .OrderBy(static track => track.Order),
            ];
            if (tracks.Length > 0)
            {
                yield return new StyledPivot(range, tracks, rows, columns);
            }
        }
    }

    private static IEnumerable<TableStyleElement> ElementsOf(SheetPivotTable pivot, StyleTable styles) =>
        pivot.Style is { Name: string name } asked && styles.TableStyles.GetValueOrDefault(name) is TableStyle style
            ? style.Elements.Where(element => IsOn(asked, element.Part))
            : [];

    private static bool IsOn(PivotTableStyleInfo asked, TableStylePart part) => part switch
    {
        TableStylePart.FirstRowStripe or TableStylePart.SecondRowStripe => asked.RowStripes,
        TableStylePart.FirstColumnStripe or TableStylePart.SecondColumnStripe => asked.ColumnStripes,
        TableStylePart.LastColumn => asked.LastColumn,
        TableStylePart.FirstColumn
            or TableStylePart.FirstRowSubheading
            or TableStylePart.SecondRowSubheading
            or TableStylePart.ThirdRowSubheading => asked.RowHeaders,
        TableStylePart.FirstHeaderCell => asked.RowHeaders && asked.ColumnHeaders,
        TableStylePart.HeaderRow
            or TableStylePart.FirstColumnSubheading
            or TableStylePart.SecondColumnSubheading
            or TableStylePart.ThirdColumnSubheading => asked.ColumnHeaders,
        _ => true,
    };

    private static readonly TableStylePart[] PaintOrder =
    [
        TableStylePart.WholeTable,
        TableStylePart.FirstColumnStripe,
        TableStylePart.SecondColumnStripe,
        TableStylePart.FirstRowStripe,
        TableStylePart.SecondRowStripe,
        TableStylePart.FirstColumn,
        TableStylePart.HeaderRow,
        TableStylePart.FirstHeaderCell,
        TableStylePart.FirstSubtotalColumn,
        TableStylePart.SecondSubtotalColumn,
        TableStylePart.ThirdSubtotalColumn,
        TableStylePart.BlankRow,
        TableStylePart.FirstSubtotalRow,
        TableStylePart.SecondSubtotalRow,
        TableStylePart.ThirdSubtotalRow,
        TableStylePart.FirstColumnSubheading,
        TableStylePart.SecondColumnSubheading,
        TableStylePart.ThirdColumnSubheading,
        TableStylePart.FirstRowSubheading,
        TableStylePart.SecondRowSubheading,
        TableStylePart.ThirdRowSubheading,
        TableStylePart.LastColumn,
        TableStylePart.TotalRow,
        TableStylePart.PageFieldLabels,
        TableStylePart.PageFieldValues,
    ];

    /// <inheritdoc/>
    public TableLook At(CellRef cell)
    {
        if (_lastRow.Row != cell.Row1)
        {
            _lastRow = (cell.Row1, Id(cell.Row1, Range.From.Row1, Range.To.Row1, _hiddenRows, static track => track.Rows));
        }

        if (!_columns.TryGetValue(cell.Col1, out int column))
        {
            column = Id(cell.Col1, Range.From.Col1, Range.To.Col1, _hiddenColumns, static track => track.Columns);
            _columns.Add(cell.Col1, column);
        }

        if (!_looks.TryGetValue((_lastRow.Id, column), out TableLook? look))
        {
            look = Compose(_places[_lastRow.Id], _places[column]);
            _looks.Add((_lastRow.Id, column), look);
        }

        return look;
    }

    private int Id(int line, int first, int last, HiddenLines hidden, Func<Track, Lines> of)
    {
        var place = new Place(
            line > first && !hidden.Contains(line - 1) ? Spot(line - 1) : null,
            Spot(line),
            line < last && !hidden.Contains(line + 1) ? Spot(line + 1) : null);
        if (!_placeIds.TryGetValue(place, out int id))
        {
            id = _places.Count;
            _places.Add(place);
            _placeIds.Add(place, id);
        }

        return id;

        string Spot(int at) => string.Create(_tracks.Length, (_tracks, at, hidden, of), static (span, said) =>
        {
            for (int track = 0; track < span.Length; track++)
            {
                span[track] = (char)said.of(said._tracks[track]).At(said.at, said.hidden);
            }
        });
    }

    private TableLook Compose(Place row, Place column)
    {
        DxfFont font = DxfFont.None;
        DxfFill? fill = null;
        for (int track = 0; track < _tracks.Length; track++)
        {
            if (row.Here[track] != 0 && column.Here[track] != 0)
            {
                DxfRecord format = _tracks[track].Format;
                font = format.Font is DxfFont stated ? TableLook.Over(font, stated) : font;
                fill = format.Fill is DxfFill painted ? TableLook.Over(fill, painted) : fill;
            }
        }

        return new TableLook(
            font,
            TableLook.Painted(fill),
            Edge(row.Here, column.Before, row.Here, column.Here, CellSides.Right),
            Edge(row.Here, column.Here, row.Here, column.After, CellSides.Right),
            Edge(row.Before, column.Here, row.Here, column.Here, CellSides.Bottom),
            Edge(row.Here, column.Here, row.After, column.Here, CellSides.Bottom))
        {
            Borrowed = Unsaid(CellSides.Left) | Unsaid(CellSides.Top),
        };

        CellSides Unsaid(CellSides side) => Stated(row.Here, column.Here, side) is { Edge.IsDrawn: true } ? CellSides.None : side;
    }

    /// <summary>
    /// The line between two cells, the second under the first or on its right: what the later of the parts says there that
    /// cover one of them. Of one part in two rectangles the stronger of the two lines.
    /// </summary>
    private BorderEdge Edge(string? firstRow, string? firstColumn, string? secondRow, string? secondColumn, CellSides side)
    {
        (int Order, BorderEdge Edge)? first = Stated(firstRow, firstColumn, side);
        (int Order, BorderEdge Edge)? second = Stated(secondRow, secondColumn, TableLook.Opposite(side));
        if (first is { } one && second is { } other && one.Order == other.Order)
        {
            // As between two cells.
            return BorderPrecedence.Winner(one.Edge, other.Edge) == BorderPaint.Of(one.Edge) ? one.Edge : other.Edge;
        }

        return ((second?.Order ?? -1) >= (first?.Order ?? -1) ? second : first)?.Edge ?? BorderEdge.None;
    }

    private (int Order, BorderEdge Edge)? Stated(string? row, string? column, CellSides side)
    {
        if (row is null || column is null)
        {
            return null;
        }

        for (int track = _tracks.Length - 1; track >= 0; track--)
        {
            if (row[track] != 0
                && column[track] != 0
                && _tracks[track].Format.Border is DxfBorder border
                && TableLook.EdgeOf(border, side, GoesOn(_tracks[track], row[track], column[track], side)) is BorderEdge edge)
            {
                return (_tracks[track].Order, edge);
            }
        }

        return null;
    }

    /// <summary>Whether a part's rectangle goes on across a side of a cell, so that its inner line stands there.</summary>
    /// <remarks>
    /// Where the lines of a rectangle on that side are hidden, it ends with the shown ones below; to the left, to the right
    /// and above it does so in the first of its rows and columns alone, and goes on in the others.
    /// </remarks>
    private static bool GoesOn(Track track, int row, int column, CellSides side) => side switch
    {
        CellSides.Left => Has(column, Lines.GoesBack) || (Has(column, Lines.BeginsHidden) && !Has(row, Lines.IsFirst)),
        CellSides.Right => Has(column, Lines.GoesOn) || (Has(column, Lines.EndsHidden) && !Has(row, Lines.IsFirst)),
        CellSides.Top => Has(row, Lines.GoesBack) || (Has(row, Lines.BeginsHidden) && !(track.BeginsShown && Has(column, Lines.IsFirst))),
        _ => Has(row, Lines.GoesOn),
    };

    private static bool Has(int line, int what) => (line & what) != 0;

    /// <summary>The rectangles of one part that have the same rows or the same columns.</summary>
    private sealed record Track(TableStylePart Part, DxfRecord Format, Lines Rows, Lines Columns)
    {
        /// <summary>Its place in the order in which Excel lays the parts over each other.</summary>
        internal int Order { get; } = Array.IndexOf(PaintOrder, Part);

        /// <summary>Whether it has its upper line under a hidden first row, in the first of its columns.</summary>
        internal bool BeginsShown { get; } = Part is not (
            TableStylePart.WholeTable
            or TableStylePart.HeaderRow
            or TableStylePart.FirstSubtotalColumn
            or TableStylePart.SecondSubtotalColumn
            or TableStylePart.ThirdSubtotalColumn
            or TableStylePart.PageFieldValues);
    }

    /// <summary>
    /// A row or a column with its two neighbours, <see langword="null"/> for one that is hidden or not of the table: one
    /// character for each track, what <see cref="Lines.At"/> says of it.
    /// </summary>
    private readonly record struct Place(string? Before, string Here, string? After);
}
