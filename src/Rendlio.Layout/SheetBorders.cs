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
/// alone. FS-04 §6's eleven facets do not include it (<see cref="CfFacet"/>'s remarks list "the
/// diagonal border" among the dxf content ignored with FS-04's W2510), so composing a claim over it
/// would claim a facet FS-04 declines.
/// </param>
/// <param name="DiagonalUp"><c>border/@diagonalUp</c> — bottom-left to top-right.</param>
/// <param name="DiagonalDown"><c>border/@diagonalDown</c> — top-left to bottom-right.</param>
internal readonly record struct CellBorders(
    BorderEdge Left,
    BorderEdge Right,
    BorderEdge Top,
    BorderEdge Bottom,
    BorderEdge Diagonal,
    bool DiagonalUp,
    bool DiagonalDown)
{
    /// <summary>
    /// A cell declaring nothing — the value for a reference outside FS-01 §4.2's addressable grid,
    /// which is §9.3 step 2's "≤2 adjacent cells" case.
    /// </summary>
    internal static CellBorders None { get; } = new(
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        DiagonalUp: false,
        DiagonalDown: false);

    /// <summary>The same cell with its four edges replaced and its diagonal left alone.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <returns>The rewritten value.</returns>
    /// <remarks>
    /// The one rewrite the module performs: FS-03 §8.9's merge mapping, which replaces a member
    /// cell's four sides and says nothing about its diagonal (§9.3 step 4 keeps that per-cell).
    /// </remarks>
    internal CellBorders WithEdges(BorderEdge left, BorderEdge right, BorderEdge top, BorderEdge bottom) =>
        this with { Left = left, Right = right, Top = top, Bottom = bottom };
}

/// <summary>
/// One sheet's effective border declarations, cell by cell: FS-01 §6.2's style ladder, §6.6's
/// <c>border</c> record, and FS-04's CF border claims composed over it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything §9.1 needs before the conflict, and nothing after it.</b> §9.1 resolves an edge
/// "after FS-01 style resolution, FS-04 CF borders, and merge perimeter mapping": the first two are
/// here and the third is <see cref="BorderLayer"/>'s, because a merge maps a <em>range's</em>
/// perimeter onto its members' sides and is therefore not a fact about one cell's declaration.
/// </para>
/// <para>
/// <b>§6.2's ladder reaches cells the sheet does not state, and it has to.</b>
/// <see cref="StyleTable.StyleIndexFor"/> takes a <see cref="Cell"/> and a <see cref="Row"/>, and a
/// border pass meets neither for most of a page: selecting a whole column in Excel and adding a
/// border writes <c>cols/col/@style</c> and no <c>c</c> elements at all
/// (<see cref="ColumnSpan.StyleXf"/> is "applied to cells in the span that carry no <c>@s</c> of
/// their own"). So the ladder is spelled here over what exists — the cell's own <c>@s</c> if the
/// cell is stated and states one, else the row's <c>@s</c> when the row is stated and carries
/// <c>@customFormat</c>, else a covering <c>cols/col</c>'s <c>@style</c>, else 0 — which is §6.2's
/// order with each rung skipped when its element is absent. A pass that only walked stated cells
/// would drop every border a fully-styled column declares.
/// </para>
/// <para>
/// <b>Lookups are binary searches, not a materialised index.</b> FS-01 §4.1 makes
/// <see cref="Sheet.Rows"/> "sparse and ascending by <c>Index1</c>" and a row's
/// <see cref="Row.Cells"/> "sparse and ascending by column", so a cell is two binary searches and
/// no allocation. A dictionary over a sheet's cells would double the model's own footprint on the
/// sheets FS-12 §5 sizes at a million cells, for a pass that visits each cell a bounded number of
/// times anyway. The one memo kept is per <em>column</em>: a covering <c>cols</c> span is a linear
/// scan of a handful of spans and the answer is the same for every row, which is the hoist
/// <see cref="StyleTable.StyleIndexFor"/>'s own remarks ask a hot consumer to make.
/// </para>
/// <para>
/// <b>The CF path costs nothing when there is no CF.</b> <see cref="CfComposition.Base"/> resolves a
/// font, a fill and a number format that a border pass has no use for, so it is reached only for a
/// cell whose <see cref="CfResolvedFacets.Claims"/> is non-empty. With <see cref="NoCellFacets"/> —
/// what <see cref="LayoutEngine"/> wires today — that is never, and the composed edges are the
/// <c>border</c> record's own. When a claim does arrive, the composition is
/// <see cref="CfComposition.Compose"/>'s and not a second spelling of it.
/// </para>
/// </remarks>
internal sealed class SheetBorders
{
    private readonly Sheet _sheet;
    private readonly StyleTable _styles;
    private readonly ICellFacets _facets;
    private readonly Dictionary<int, int?> _columnStyles = [];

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
    }

    /// <summary>What one cell declares about its borders.</summary>
    /// <param name="cell">The cell; may name a cell the sheet states nothing for, or none at all.</param>
    /// <returns>
    /// The declaration, or <see cref="CellBorders.None"/> for a reference outside FS-01 §4.2's
    /// addressable grid — the case §9.3 step 2's "≤2 adjacent cells" covers, where an edge on the
    /// sheet's outer boundary has one neighbour and not two.
    /// </returns>
    internal CellBorders At(CellRef cell)
    {
        if (!cell.IsAddressable)
        {
            return CellBorders.None;
        }

        int styleIndex = StyleIndex(cell);
        BorderRecord border = _styles.ResolveBorder(_styles.Resolve(styleIndex).BorderId);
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
            return declared;
        }

        CfCellFormat composed = CfComposition.Compose(
            resolved,
            CfComposition.Base(_styles, styleIndex),
            _styles);

        return declared.WithEdges(composed.Left, composed.Right, composed.Top, composed.Bottom);
    }

    /// <summary>FS-01 §6.2's <c>s(cell)</c>, with each rung skipped when its element is absent.</summary>
    private int StyleIndex(CellRef cell)
    {
        Row? row = RowAt(cell.Row1);
        if (row is not null)
        {
            if (CellAt(row, cell.Col1) is { XfIndex: int own })
            {
                return own;
            }

            if (row.CustomFormat)
            {
                return row.StyleXf;
            }
        }

        return ColumnStyle(cell.Col1) ?? StyleTable.DefaultStyleIndex;
    }

    /// <summary>The <c>@style</c> of the first <c>cols</c> span covering a column, memoised.</summary>
    /// <remarks>
    /// "First in document order" is what <see cref="StyleTable.StyleIndexFor"/> resolves an overlap
    /// to, and repeating that reading rather than choosing one keeps the two spellings of §6.2's
    /// third rung answering alike. A span that states no <c>@style</c> does not end the search —
    /// §6.2's condition is that a covering span <em>defines</em> one.
    /// </remarks>
    private int? ColumnStyle(int column)
    {
        if (_columnStyles.TryGetValue(column, out int? memo))
        {
            return memo;
        }

        int? style = null;
        foreach (ColumnSpan span in _sheet.Columns)
        {
            if (column >= span.Min && column <= span.Max && span.StyleXf is int spanStyle)
            {
                style = spanStyle;
                break;
            }
        }

        _columnStyles[column] = style;
        return style;
    }

    private Row? RowAt(int row1)
    {
        IReadOnlyList<Row> rows = _sheet.Rows;
        int low = 0;
        int high = rows.Count - 1;
        while (low <= high)
        {
            int mid = low + ((high - low) / 2);
            int index = rows[mid].Index1;
            if (index == row1)
            {
                return rows[mid];
            }

            if (index < row1)
            {
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return null;
    }

    private static Cell? CellAt(Row row, int column)
    {
        IReadOnlyList<Cell> cells = row.Cells;
        int low = 0;
        int high = cells.Count - 1;
        while (low <= high)
        {
            int mid = low + ((high - low) / 2);
            int index = cells[mid].Ref.Col1;
            if (index == column)
            {
                return cells[mid];
            }

            if (index < column)
            {
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return null;
    }
}
