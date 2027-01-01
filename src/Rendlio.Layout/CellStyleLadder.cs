using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-01 §6.2's <c>s(cell)</c> over one sheet, with each rung skipped when its element is absent —
/// the style index every per-cell pass of this module starts from.
/// </summary>
/// <remarks>
/// <para>
/// <b>§6.2's ladder reaches cells the sheet does not state, and it has to.</b>
/// <see cref="StyleTable.StyleIndexFor"/> takes a <see cref="Cell"/> and a <see cref="Row"/>, and a
/// layer pass meets neither for most of a page: selecting a whole column in Excel and adding a
/// border or a fill writes <c>cols/col/@style</c> and no <c>c</c> elements at all
/// (<see cref="ColumnSpan.StyleXf"/> is the format of every place in the span that has no cell). So
/// the ladder is spelled here over what exists — the cell's own format if the file holds the cell, 0
/// where it states no <c>@s</c>, else the row's <c>@s</c> when the row is stated and carries
/// <c>@customFormat</c>, else a covering <c>cols/col</c>'s <c>@style</c>, else 0 — which is §6.2's
/// order with each rung skipped when its element is absent. A pass that only walked stated cells
/// would drop every border and every fill a fully-styled column declares.
/// </para>
/// <para>
/// <b>One spelling, two consumers.</b> <see cref="SheetBorders"/> (FS-03 §9.1's gather) and
/// <see cref="SheetFills"/> (§7's suppression rule (b)) ask the same question of the same sheet, and
/// a second copy of the ladder is a copy that a change to §6.2's reading can move in one of them.
/// The two hold an instance each rather than sharing one: the only state is the per-column memo
/// below, whose whole cost is a handful of <c>cols</c> spans.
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
/// </remarks>
internal sealed class CellStyleLadder
{
    private readonly Sheet _sheet;
    private readonly Dictionary<int, int?> _columnStyles = [];

    /// <summary>Builds the ladder over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    internal CellStyleLadder(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        _sheet = sheet;
    }

    /// <summary>FS-01 §6.2's <c>s(cell)</c> for one cell of the sheet.</summary>
    /// <param name="cell">The cell; may name a cell the sheet states nothing for.</param>
    /// <returns>
    /// The <c>cellXfs</c> index, or <see cref="StyleTable.DefaultStyleIndex"/> when no rung states one.
    /// </returns>
    internal int IndexAt(CellRef cell)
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
