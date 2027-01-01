using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What one cell declares about its borders, after FS-01 §6 style resolution and FS-04's CF
/// borders: the four edges FS-03 §9.1 ranks against a neighbour's, and the diagonal §9.3 step 4
/// draws on its own.
/// </summary>
/// <remarks>
/// A struct that is only ever built by <see cref="SheetBorders"/> or taken from
/// <see cref="None"/>: <see langword="default"/> would carry null edges, which no member here
/// admits, so the type is never defaulted inside this module and never leaves it.
/// </remarks>
/// <param name="Left"><c>border/left</c>, with FS-04's <c>border.left</c> claim composed over it.</param>
/// <param name="Right"><c>border/right</c>.</param>
/// <param name="Top"><c>border/top</c>.</param>
/// <param name="Bottom"><c>border/bottom</c>.</param>
/// <param name="Diagonal">
/// <c>border/diagonal</c> — the style and colour both diagonals share, from the <c>border</c> record
/// alone. FS-04 §6's facets do not include it (<see cref="CfFacet"/>'s remarks list "the
/// diagonal border" among the dxf content ignored with FS-04's W2510), so composing a claim over it
/// would claim a facet FS-04 declines.
/// </param>
/// <param name="DiagonalUp"><c>border/@diagonalUp</c> — bottom-left to top-right.</param>
/// <param name="DiagonalDown"><c>border/@diagonalDown</c> — top-left to bottom-right.</param>
/// <param name="Ruled">
/// Which of the four edges a conditional-formatting rule states, one that it states without a line among them.
/// </param>
/// <param name="Tabled">Which of them are the lines of a table's style (FS-01 §6.9).</param>
/// <param name="Framed">
/// Which of those are lines of the format that the table names for itself, and so come over every other one.
/// </param>
/// <param name="Borrowed">
/// On which of the left and the top a table's line is the end of the cell before alone (<see cref="TableLook.Borrowed"/>).
/// </param>
internal readonly record struct CellBorders(
    BorderEdge Left,
    BorderEdge Right,
    BorderEdge Top,
    BorderEdge Bottom,
    BorderEdge Diagonal,
    bool DiagonalUp,
    bool DiagonalDown,
    CellSides Ruled = CellSides.None,
    CellSides Tabled = CellSides.None,
    CellSides Framed = CellSides.None,
    CellSides Borrowed = CellSides.None)
{
    /// <summary>
    /// A cell declaring nothing — the value for a reference outside FS-01 §4.2's addressable grid, and
    /// the other side of an edge that has one cell on the page.
    /// </summary>
    internal static CellBorders None { get; } = new(
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        DiagonalUp: false,
        DiagonalDown: false);

    /// <summary>One of the four edges.</summary>
    /// <param name="side">Which one.</param>
    /// <returns>What the cell states for it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="side"/> does not name one edge.</exception>
    internal BorderEdge Edge(CellSides side) => side switch
    {
        CellSides.Left => Left,
        CellSides.Right => Right,
        CellSides.Top => Top,
        CellSides.Bottom => Bottom,
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "One edge has to be named."),
    };

    /// <summary>The same cell with one of its edges taken from another cell.</summary>
    /// <param name="side">Which one.</param>
    /// <param name="other">The cell it is taken from.</param>
    /// <param name="from">The edge of that cell.</param>
    /// <returns>The rewritten value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="side"/> does not name one edge.</exception>
    internal CellBorders With(CellSides side, CellBorders other, CellSides from)
    {
        BorderEdge edge = other.Edge(from);
        CellBorders cell = this with
        {
            Ruled = other.Ruled.HasFlag(from) ? Ruled | side : Ruled & ~side,
            Tabled = other.Tabled.HasFlag(from) ? Tabled | side : Tabled & ~side,
            Framed = other.Framed.HasFlag(from) ? Framed | side : Framed & ~side,
            Borrowed = Borrowed & ~side,
        };
        return side switch
        {
            CellSides.Left => cell with { Left = edge },
            CellSides.Right => cell with { Right = edge },
            CellSides.Top => cell with { Top = edge },
            CellSides.Bottom => cell with { Bottom = edge },
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "One edge has to be named."),
        };
    }

    /// <summary>The same cell with its four edges replaced and its diagonal left alone.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <returns>The rewritten value.</returns>
    /// <remarks>
    /// For the edges a conditional-formatting rule gives the cell, and for FS-03 §8.9, which takes from a
    /// member of a merged range the edges that lie inside the range.
    /// </remarks>
    internal CellBorders WithEdges(BorderEdge left, BorderEdge right, BorderEdge top, BorderEdge bottom) =>
        this with { Left = left, Right = right, Top = top, Bottom = bottom };
}

/// <summary>The four edges of a cell.</summary>
[Flags]
internal enum CellSides
{
    /// <summary>No edge.</summary>
    None = 0,

    /// <summary>The left one.</summary>
    Left = 1,

    /// <summary>The right one.</summary>
    Right = 2,

    /// <summary>The top one.</summary>
    Top = 4,

    /// <summary>The bottom one.</summary>
    Bottom = 8,
}

/// <summary>
/// One sheet's effective border declarations, cell by cell: FS-01 §6.2's style ladder, §6.6's
/// <c>border</c> record, and FS-04's CF border claims composed over it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything §9.1 needs before the conflict, and nothing after it.</b> §9.1 resolves an edge
/// "after FS-01 style resolution, FS-04 CF borders, and §8.9's rule for merged ranges": the first two are
/// here and the third is <see cref="BorderLayer"/>'s, which knows where a cell lies in its range.
/// </para>
/// <para>
/// <b>§6.2's ladder is <see cref="CellStyleLadder"/>'s</b>, because §7's fill pass
/// (<see cref="SheetFills"/>) asks the same question of the same sheet and a second copy is a copy
/// a change can move in one of them. What that type carries, and why the walk cannot simply call
/// <see cref="StyleTable.StyleIndexFor"/>, is stated there.
/// </para>
/// <para>
/// <b>The CF path costs nothing when there is no CF.</b> <see cref="CfComposition.Base"/> resolves a
/// font, a fill and a number format that a border pass has no use for, so it is reached only for a
/// cell whose <see cref="CfResolvedFacets.Claims"/> is non-empty; for every other the edges are the
/// <c>border</c> record's own. The composition is <see cref="CfComposition.Compose"/>'s and not a second
/// spelling of it.
/// </para>
/// <para>
/// <b>A side for which neither the cell nor a rule has a line takes the one of its table's style</b> (FS-01 §6.9), also
/// where the cell has the line of the Normal style and names no other style,
/// and is marked, for that line gives way to every other one on the same edge
/// (<see cref="CellBorders.Tabled"/>). A rule that states a side without a line leaves it without one.
/// <b>A line of <c>table/@tableBorderDxfId</c> comes over all of these</b> (<see cref="CellBorders.Framed"/>).
/// </para>
/// </remarks>
internal sealed class SheetBorders
{
    private readonly Sheet _sheet;
    private readonly StyleTable _styles;
    private readonly ICellFacets _facets;
    private readonly CellStyleLadder _ladder;
    private readonly SheetTables _tables;
    private readonly int _normalBorder;

    /// <summary>Builds the resolver over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="facets">The CF seam; <see cref="NoCellFacets.Instance"/> for a pass with no evaluation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal SheetBorders(Sheet sheet, StyleTable styles, ICellFacets facets)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(facets);
        _sheet = sheet;
        _styles = styles;
        _facets = facets;
        _ladder = new CellStyleLadder(sheet);
        _tables = SheetTables.Of(sheet, styles);
        _normalBorder = SheetTables.NormalOf(styles).BorderId;
    }

    /// <summary>Whether a table of the sheet has a look, and so may give a cell lines.</summary>
    internal bool HasTables => !_tables.IsEmpty;

    /// <summary>What one cell declares about its borders.</summary>
    /// <param name="cell">The cell; may name a cell the sheet states nothing for, or none at all.</param>
    /// <returns>
    /// The declaration, or <see cref="CellBorders.None"/> for a reference outside FS-01 §4.2's
    /// addressable grid.
    /// </returns>
    internal CellBorders At(CellRef cell)
    {
        if (!cell.IsAddressable)
        {
            return CellBorders.None;
        }

        int styleIndex = _ladder.IndexAt(cell);
        CellFormat format = _styles.Resolve(styleIndex);
        BorderRecord border = _styles.ResolveBorder(format.BorderId);
        var declared = new CellBorders(
            border.Left,
            border.Right,
            border.Top,
            border.Bottom,
            border.Diagonal,
            border.DiagonalUp,
            border.DiagonalDown);

        CfResolvedFacets resolved = _facets.For(_sheet, cell);
        if (resolved.Claims.Count == 0)
        {
            return OverTable(declared, format, cell);
        }

        CfCellFormat composed = CfComposition.Compose(
            resolved,
            CfComposition.Base(_styles, styleIndex),
            _styles);

        CellSides Side(CfFacet facet, CellSides side) => resolved.Claim(facet) is null ? CellSides.None : side;

        return OverTable(
            declared.WithEdges(composed.Left, composed.Right, composed.Top, composed.Bottom) with
            {
                Ruled = Side(CfFacet.BorderLeft, CellSides.Left)
                    | Side(CfFacet.BorderRight, CellSides.Right)
                    | Side(CfFacet.BorderTop, CellSides.Top)
                    | Side(CfFacet.BorderBottom, CellSides.Bottom),
            },
            format,
            cell);
    }

    /// <summary>The same sides, with the lines of the table's style where the cell has none.</summary>
    /// <remarks>
    /// The lines of a Normal style that has some are no cell's own: where the table's style has a line for the cell,
    /// none of them is left (measured, sheet <c>Filled</c>). A border counts as Normal's by its record: the same one
    /// written a second time is the cell's own.
    /// </remarks>
    private CellBorders OverTable(CellBorders own, CellFormat format, CellRef cell)
    {
        if (_tables.At(cell) is not { } table
            || !(table.Left.IsDrawn || table.Right.IsDrawn || table.Top.IsDrawn || table.Bottom.IsDrawn))
        {
            return own;
        }

        bool isNormals = format.BorderId == _normalBorder
            && SheetTables.ParentOf(_styles, format).BorderId == _normalBorder;
        CellSides tabled = CellSides.None;
        return own.WithEdges(
            Edge(CellSides.Left, table.Left),
            Edge(CellSides.Right, table.Right),
            Edge(CellSides.Top, table.Top),
            Edge(CellSides.Bottom, table.Bottom)) with
        {
            Tabled = tabled,
            Framed = table.Framed,
            Borrowed = table.Borrowed & tabled,
        };

        BorderEdge Edge(CellSides side, BorderEdge line)
        {
            if (!table.Framed.HasFlag(side) && (own.Ruled.HasFlag(side) || (own.Edge(side).IsDrawn && !isNormals)))
            {
                return own.Edge(side);
            }

            tabled |= line.IsDrawn ? side : CellSides.None;
            return line;
        }
    }
}
