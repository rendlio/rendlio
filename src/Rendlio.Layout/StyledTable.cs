using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>What a table's style makes of one of its cells, before the cell's own format has its say.</summary>
/// <param name="Font">What it says of the font, property by property; <see cref="DxfFont.None"/> for nothing.</param>
/// <param name="Fill">The fill, <see cref="Rendlio.Model.Fill.None"/> for none.</param>
/// <param name="Left">The line on the cell's left edge, <see cref="BorderEdge.None"/> for none.</param>
/// <param name="Right">The one on its right edge.</param>
/// <param name="Top">The one on its top edge.</param>
/// <param name="Bottom">The one on its bottom edge.</param>
internal sealed record TableLook(
    DxfFont Font,
    Fill Fill,
    BorderEdge Left,
    BorderEdge Right,
    BorderEdge Top,
    BorderEdge Bottom)
{
    /// <summary>Which of the four are lines of <c>table/@tableBorderDxfId</c>: these lie over the cell's own.</summary>
    internal CellSides Framed { get; init; }
}

/// <summary>
/// One table with its style: which parts of the style cover a cell, and what they come to (FS-01 §6.9).
/// </summary>
/// <remarks>
/// <para>
/// <b>Property by property, the later part has its way</b>, in the order of <see cref="TableStylePart"/>, and over all
/// of them the one format that a table names for itself, <c>table/@tableBorderDxfId</c>.
/// </para>
/// <para>
/// <b>A line belongs to an edge and not to a cell.</b> A part covers a rectangle: its <c>left</c>, <c>right</c>,
/// <c>top</c> and <c>bottom</c> are the sides of that rectangle, <c>vertical</c> and <c>horizontal</c> the lines
/// inside. Of all that is said about the edge between two cells of the table the later part has its way too,
/// whichever of the two it covers, and however thin its line: and a side that is stated without a line takes the
/// line of an earlier part away.
/// </para>
/// <para>
/// <b>Hidden rows and columns are as good as not there.</b> The stripes do not count them, and a rectangle ends at
/// the last cell that is shown. All of it measured, <c>tools/oracle-probe/fs01-table-paint.py</c>.
/// </para>
/// <para>
/// <b>The lines of the table's own format lie over the cells'</b>, and those of the style under them:
/// <see cref="TableLook.Framed"/> says which they are.
/// </para>
/// </remarks>
internal sealed class StyledTable
{
    /// <summary>The place of <c>@tableBorderDxfId</c>: behind every part of a style.</summary>
    private const int Own = (int)TableStylePart.LastTotalCell + 1;

    private readonly CellRange _range;
    private readonly bool _headerRow;
    private readonly bool _totalRow;
    private readonly HiddenLines _hiddenRows;
    private readonly HiddenLines _hiddenColumns;
    private readonly DxfRecord?[] _parts = new DxfRecord?[Own + 1];
    private readonly (int First, int Second) _rowStripes;
    private readonly (int First, int Second) _columnStripes;

    // A table has few kinds of places, however long it is: a look is composed once for each.
    private readonly Dictionary<Place, int> _placeIds = [];
    private readonly List<Place> _places = [];
    private readonly Dictionary<int, int> _columns = [];
    private readonly Dictionary<(int Row, int Column), TableLook> _looks = [];
    private (int Row, int Id) _lastRow;

    private StyledTable(SheetTable table, TableStyle? style, HiddenLines rows, HiddenLines columns)
    {
        _range = table.Range;
        _headerRow = table.HeaderRow;
        _totalRow = table.TotalRow;
        _hiddenRows = rows;
        _hiddenColumns = columns;
        _rowStripes = (Size(TableStylePart.FirstRowStripe), Size(TableStylePart.SecondRowStripe));
        _columnStripes = (Size(TableStylePart.FirstColumnStripe), Size(TableStylePart.SecondColumnStripe));

        int Size(TableStylePart part) => style?.Elements.FirstOrDefault(element => element.Part == part)?.Size ?? 1;
    }

    /// <summary>The formats that give a table its look: those of the parts it has switched on, and its own.</summary>
    /// <param name="table">The table.</param>
    /// <param name="styles">The workbook's styles.</param>
    /// <returns>The formats, the later over the earlier.</returns>
    internal static IEnumerable<DxfRecord> FormatsOf(SheetTable table, StyleTable styles) =>
        PartsOf(table, styles).Select(static one => one.Format);

    private static IEnumerable<(int Part, DxfRecord Format)> PartsOf(SheetTable table, StyleTable styles)
    {
        if (table.Style is TableStyleInfo asked)
        {
            foreach (TableStyleElement element in StyleOf(table, styles)?.Elements ?? [])
            {
                if (IsOn(asked, element.Part))
                {
                    yield return ((int)element.Part, element.Format);
                }
            }
        }

        if (OwnFormatOf(table, styles) is DxfRecord own)
        {
            yield return (Own, own);
        }
    }

    /// <summary>The one format that a table names for itself, <c>table/@tableBorderDxfId</c>.</summary>
    /// <param name="table">The table.</param>
    /// <param name="styles">The workbook's styles.</param>
    /// <returns><see langword="null"/> for a table that names none the workbook has.</returns>
    internal static DxfRecord? OwnFormatOf(SheetTable table, StyleTable styles) =>
        table.BorderDxfId is int index && styles.TryResolveDifferentialFormat(index, out DxfRecord own) ? own : null;

    private static TableStyle? StyleOf(SheetTable table, StyleTable styles) =>
        table.Style?.Name is string name ? styles.TableStyles.GetValueOrDefault(name) : null;

    private static bool IsOn(TableStyleInfo asked, TableStylePart part) => part switch
    {
        TableStylePart.FirstColumnStripe or TableStylePart.SecondColumnStripe => asked.ColumnStripes,
        TableStylePart.FirstRowStripe or TableStylePart.SecondRowStripe => asked.RowStripes,
        TableStylePart.FirstColumn or TableStylePart.FirstHeaderCell or TableStylePart.FirstTotalCell => asked.FirstColumn,
        TableStylePart.LastColumn or TableStylePart.LastHeaderCell or TableStylePart.LastTotalCell => asked.LastColumn,
        _ => true,
    };

    /// <summary>A table as its style dresses it.</summary>
    /// <param name="table">The table.</param>
    /// <param name="styles">The workbook's styles.</param>
    /// <param name="rows">The hidden rows of its sheet.</param>
    /// <param name="columns">The hidden columns of its sheet.</param>
    /// <returns><see langword="null"/> for a table that nothing gives a look.</returns>
    internal static StyledTable? Of(SheetTable table, StyleTable styles, HiddenLines rows, HiddenLines columns)
    {
        var styled = new StyledTable(table, StyleOf(table, styles), rows, columns);
        bool any = false;
        foreach ((int part, DxfRecord format) in PartsOf(table, styles))
        {
            styled._parts[part] = format;
            any = true;
        }

        return any ? styled : null;
    }

    /// <summary>What the style makes of one cell.</summary>
    /// <param name="cell">A cell of the table.</param>
    /// <returns>The look, always the same object for cells that lie alike.</returns>
    internal TableLook At(CellRef cell)
    {
        if (_lastRow.Row != cell.Row1)
        {
            _lastRow = (cell.Row1, Id(PlaceOf(RowSpot, cell.Row1, _range.From.Row1, _range.To.Row1, _hiddenRows)));
        }

        if (!_columns.TryGetValue(cell.Col1, out int column))
        {
            column = Id(PlaceOf(ColumnSpot, cell.Col1, _range.From.Col1, _range.To.Col1, _hiddenColumns));
            _columns.Add(cell.Col1, column);
        }

        if (!_looks.TryGetValue((_lastRow.Id, column), out TableLook? look))
        {
            look = Compose(_places[_lastRow.Id], _places[column]);
            _looks.Add((_lastRow.Id, column), look);
        }

        return look;
    }

    private int Id(Place place)
    {
        if (!_placeIds.TryGetValue(place, out int id))
        {
            id = _places.Count;
            _places.Add(place);
            _placeIds.Add(place, id);
        }

        return id;
    }

    private static Place PlaceOf(Func<int, Spot> spot, int line, int first, int last, HiddenLines hidden) => new(
        line > first && !hidden.Contains(line - 1) ? spot(line - 1) : null,
        spot(line),
        line < last && !hidden.Contains(line + 1) ? spot(line + 1) : null);

    private Spot RowSpot(int row)
    {
        int first = _range.From.Row1;
        int last = _range.To.Row1;
        var whole = Lines.Of(row, first, last, _hiddenRows);
        if (_headerRow && row == first)
        {
            return new Spot(Kind.Header, whole);
        }

        if (_totalRow && row == last)
        {
            return new Spot(Kind.Total, whole);
        }

        first += _headerRow ? 1 : 0;
        last -= _totalRow ? 1 : 0;
        return Striped(row, first, last, whole, _rowStripes, _hiddenRows);
    }

    private Spot ColumnSpot(int column)
    {
        int first = _range.From.Col1;
        int last = _range.To.Col1;
        var whole = Lines.Of(column, first, last, _hiddenColumns);
        return Striped(column, first, last, whole, _columnStripes, _hiddenColumns) with
        {
            First = column == first,
            Last = column == last,
        };
    }

    private static Spot Striped(int line, int first, int last, Lines whole, (int First, int Second) sizes, HiddenLines hidden)
    {
        int shown = hidden.ShownIn(first, line);
        long at = shown % ((long)sizes.First + sizes.Second);
        bool inFirst = at < sizes.First;
        return new Spot(Kind.Body, whole)
        {
            Body = Lines.Of(line, first, last, hidden),
            Stripe = inFirst ? 1 : 2,
            StripeGoesBack = at != 0 && at != sizes.First,
            StripeGoesOn = at + 1 != sizes.First && at + 1 != (long)sizes.First + sizes.Second && line < last,
            OpensStripes = shown == 0 || shown == sizes.First,
        };
    }

    private TableLook Compose(Place row, Place column)
    {
        DxfFont font = DxfFont.None;
        DxfFill? fill = null;
        for (int part = 0; part < _parts.Length; part++)
        {
            if (_parts[part] is DxfRecord format && Joins.Of(part, row.Here, column.Here) is not null)
            {
                font = format.Font is DxfFont stated ? Over(font, stated) : font;
                fill = format.Fill is DxfFill painted ? Over(fill, painted) : fill;
            }
        }

        CellSides framed = CellSides.None;
        return new TableLook(
            font,
            Painted(fill),
            Edge(CellSides.Left, column.Before is Spot before ? (row.Here, before) : null),
            Edge(CellSides.Right, column.After is Spot after ? (row.Here, after) : null),
            Edge(CellSides.Top, row.Before is Spot above ? (above, column.Here) : null),
            Edge(CellSides.Bottom, row.After is Spot below ? (below, column.Here) : null)) with
        {
            Framed = framed,
        };

        // What the later of the parts says that cover this cell or the one across the edge.
        BorderEdge Edge(CellSides side, (Spot Row, Spot Column)? across)
        {
            (int Part, BorderEdge Edge)? own = Stated(row.Here, column.Here, side);
            (int Part, BorderEdge Edge)? other = across is (Spot theRow, Spot theColumn)
                ? Stated(theRow, theColumn, Opposite(side))
                : null;
            (int Part, BorderEdge Edge)? last = other?.Part > (own?.Part ?? -1) ? other : own;
            framed |= last?.Part == Own ? side : CellSides.None;
            return last?.Edge ?? BorderEdge.None;
        }
    }

    /// <summary>What the last part that covers a cell and speaks of one of its sides says there.</summary>
    private (int Part, BorderEdge Edge)? Stated(Spot row, Spot column, CellSides side)
    {
        for (int part = _parts.Length - 1; part >= 0; part--)
        {
            if (_parts[part]?.Border is DxfBorder border && Joins.Of(part, row, column) is Joins joins)
            {
                BorderEdge? edge = side switch
                {
                    CellSides.Left => joins.Left ? border.Vertical : border.Left,
                    CellSides.Right => joins.Right ? border.Vertical : border.Right,
                    CellSides.Top => joins.Top ? border.Horizontal : border.Top,
                    _ => joins.Bottom ? border.Horizontal : border.Bottom,
                };

                // The table's own format takes no line away: only what it draws counts (measured, sheet BorderLines).
                if (edge is not null && (part != Own || edge.IsDrawn))
                {
                    return (part, edge);
                }
            }
        }

        return null;
    }

    private static CellSides Opposite(CellSides side) => side switch
    {
        CellSides.Left => CellSides.Right,
        CellSides.Right => CellSides.Left,
        CellSides.Top => CellSides.Bottom,
        _ => CellSides.Top,
    };

    private static DxfFont Over(DxfFont under, DxfFont over) => new(
        over.Name ?? under.Name,
        over.SizePt ?? under.SizePt,
        over.Bold ?? under.Bold,
        over.Italic ?? under.Italic,
        over.Underline ?? under.Underline,
        over.Strike ?? under.Strike,
        over.VertAlign ?? under.VertAlign,
        over.Color ?? under.Color,
        over.Name is null ? under.Family : over.Family,
        over.Name is null ? under.Charset : over.Charset,
        over.Name is null ? under.Scheme : over.Scheme);

    /// <summary>One part's fill over what the parts before it come to: the pattern and its two colours one at a time.</summary>
    /// <remarks>
    /// One that takes the pattern away leaves the colours, and a later part that names a pattern shows them (measured,
    /// sheet <c>Fills</c>).
    /// </remarks>
    private static DxfFill Over(DxfFill? under, DxfFill over) =>
        under is null || over.Gradient is not null
            ? over
            : new DxfFill(
                over.Pattern ?? (under.Pattern is PatternType.None ? null : under.Pattern),
                over.Foreground ?? under.Foreground,
                over.Background ?? under.Background);

    /// <summary>The fill of a cell that the parts come to: a solid one is the colour behind the pattern.</summary>
    private static Fill Painted(DxfFill? fill) => fill switch
    {
        null or { Pattern: PatternType.None } => Fill.None,
        { Gradient: Fill.Gradient gradient } => gradient,
        { Pattern: null or PatternType.Solid } => new Fill.Pattern(PatternType.Solid, fill.Background ?? Rgba.White, Rgba.White),
        { Pattern: PatternType hatch } => new Fill.Pattern(hatch, fill.Foreground ?? Rgba.Black, fill.Background ?? Rgba.White),
    };

    private enum Kind
    {
        Body,
        Header,
        Total,
    }

    /// <summary>What a rectangle has before and behind one of its rows or columns.</summary>
    /// <param name="Before">Whether one before it is shown.</param>
    /// <param name="After">Whether one behind it is shown.</param>
    /// <param name="BeforeAny">Whether there is one before it, shown or not.</param>
    /// <param name="AfterAny">Whether there is one behind it, shown or not.</param>
    /// <param name="FirstHidden">Whether the first of them all is hidden.</param>
    /// <param name="LastHidden">Whether the last of them all is.</param>
    private readonly record struct Lines(
        bool Before,
        bool After,
        bool BeforeAny,
        bool AfterAny,
        bool FirstHidden,
        bool LastHidden)
    {
        internal static Lines Of(int line, int first, int last, HiddenLines hidden) => new(
            hidden.ShownIn(first, line) > 0,
            hidden.ShownIn(line + 1, last + 1) > 0,
            line > first,
            line < last,
            hidden.Contains(first),
            hidden.Contains(last));
    }

    /// <summary>Where a row or a column lies in the table.</summary>
    /// <param name="Kind">Heading, total or neither; a column is neither.</param>
    /// <param name="Whole">What the table has before and behind it.</param>
    private readonly record struct Spot(Kind Kind, Lines Whole)
    {
        /// <summary>What the rows between heading and total have before and behind it.</summary>
        internal Lines Body { get; init; }

        /// <summary>1 in a first stripe, 2 in a second one, 0 in the heading and the total.</summary>
        internal int Stripe { get; init; }

        internal bool StripeGoesBack { get; init; }

        internal bool StripeGoesOn { get; init; }

        /// <summary>Whether the first of all first stripes, or of all second ones, begins here.</summary>
        internal bool OpensStripes { get; init; }

        internal bool First { get; init; }

        internal bool Last { get; init; }
    }

    /// <summary>A row or a column with its two neighbours: <see langword="null"/> for one that is hidden or not of the table.</summary>
    private readonly record struct Place(Spot? Before, Spot Here, Spot? After);

    /// <summary>
    /// On which sides of a cell the rectangle of a part goes on, so that the part's inner line stands there.
    /// </summary>
    /// <remarks>
    /// Where the first or the last rows or columns of a table are hidden, the whole table, the heading and the total
    /// begin and end with those that are shown; the stripes go on under the hidden ones, and the two set-apart columns do
    /// at their end (measured, sheets <c>EveryHeads</c> and <c>EveryEnds</c>). Beside a hidden first column the first row
    /// of the first stripe of each kind begins and ends at the rim all the same (sheet <c>RimRow</c>). The table's own
    /// format begins and ends with the rows that are shown, but for a hidden last row together with a hidden first or last
    /// column. Beside a hidden first or last column it has its left or right line in the first shown row alone (sheets
    /// <c>FramesFirst</c> and <c>FramesLast</c>).
    /// </remarks>
    private readonly record struct Joins(bool Left, bool Right, bool Top, bool Bottom)
    {
        /// <summary>The sides, or <see langword="null"/> when the part does not cover the cell.</summary>
        internal static Joins? Of(int part, Spot row, Spot column)
        {
            Lines across = column.Whole;
            Lines down = row.Whole;
            bool header = row.Kind is Kind.Header;
            bool total = row.Kind is Kind.Total;
            return part switch
            {
                (int)TableStylePart.WholeTable => new Joins(across.Before, across.After, down.Before, down.After),
                Own => new Joins(
                    across.Before || (across.BeforeAny && down.Before),
                    across.After || (across.AfterAny && down.Before),
                    down.Before,
                    down.After || (down.AfterAny && (across.FirstHidden || across.LastHidden))),
                (int)TableStylePart.FirstColumnStripe => ColumnStripe(1),
                (int)TableStylePart.SecondColumnStripe => ColumnStripe(2),
                (int)TableStylePart.FirstRowStripe => RowStripe(1),
                (int)TableStylePart.SecondRowStripe => RowStripe(2),
                (int)TableStylePart.LastColumn when column.Last => new Joins(false, false, down.Before, down.AfterAny),
                (int)TableStylePart.FirstColumn when column.First => new Joins(false, false, down.Before, down.AfterAny),
                (int)TableStylePart.HeaderRow when header => new Joins(across.Before, across.After, false, false),
                (int)TableStylePart.TotalRow when total => new Joins(across.Before, across.After, false, false),
                (int)TableStylePart.FirstHeaderCell when header && column.First => default(Joins),
                (int)TableStylePart.LastHeaderCell when header && column.Last => default(Joins),
                (int)TableStylePart.FirstTotalCell when total && column.First => default(Joins),
                (int)TableStylePart.LastTotalCell when total && column.Last => default(Joins),
                _ => null,
            };

            Joins? ColumnStripe(int stripe) => !header && !total && column.Stripe == stripe
                ? new Joins(column.StripeGoesBack, column.StripeGoesOn, row.Body.BeforeAny, row.Body.AfterAny)
                : null;

            Joins? RowStripe(int stripe) => row.Stripe == stripe
                ? new Joins(
                    across.Before || (across.BeforeAny && !row.OpensStripes),
                    across.After || (across.AfterAny && !(across.FirstHidden && row.OpensStripes)),
                    row.StripeGoesBack,
                    row.StripeGoesOn)
                : null;
        }
    }
}
