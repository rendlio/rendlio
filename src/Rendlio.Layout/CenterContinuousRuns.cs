using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §8.2's <c>centerContinuous</c> row: which cells to the right of an anchor join its run.
/// </summary>
/// <remarks>
/// <para>
/// §8.2 verbatim: "run = this cell plus consecutive cells to the right whose style is also
/// <c>centerContinuous</c> <b>and</b> which have no value; … never crosses a merge or a cell with
/// a value." Every clause is one test in
/// <see cref="LastColumn"/>, in the order the sentence states them, and the walk stops at the first
/// that fails: a cell joins without a value, its style is enough, and only to the right (measured).
/// <c>LAY/center-continuous</c> and <c>LAY/center-across</c> carry a probe for each of the stop conditions.
/// </para>
/// <para>
/// <b>"No value" is §4.2(a)'s reading of a value</b>, <see cref="PrintRegions.HasContent"/>: an empty text is one, and
/// Excel ends the run at it (measured). A cell absent from <c>sheetData</c> has no value and takes its row's or column's
/// default style (FS-01 §6.2), exactly as it would if it were present and empty.
/// </para>
/// <para>
/// <b>Neither a page nor the range ends a run.</b> Excel centres the text over all of it; the page the anchor stands on
/// shows what falls on it, and a later one what reaches the first column that values count in there (§8.2, measured). How
/// far to look is the caller's, because a row may be formatted as a whole.
/// </para>
/// <para>
/// <b>A hidden column is passed over</b>, whatever it holds: a value in it ends no run, and neither does another alignment
/// or none (measured).
/// </para>
/// <para>Pure over the sheet: no clock, no culture, no randomness.</para>
/// </remarks>
internal static class CenterContinuousRuns
{
    /// <summary>The last column of the run an anchor cell begins (§8.2).</summary>
    /// <param name="sheet">The sheet, for its column spans (FS-01 §6.2's third rung).</param>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="row">The anchor's row.</param>
    /// <param name="anchor">The anchor cell — the one whose text is centred across the run.</param>
    /// <param name="lastColumn">The last column to look at.</param>
    /// <param name="merges">The sheet's merged ranges.</param>
    /// <param name="hidden">Whether a column is hidden: such a one is passed over.</param>
    /// <returns>The run's last column that is shown, 1-based; the anchor's own when nothing joins it.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal static int LastColumn(
        Sheet sheet,
        StyleTable styles,
        Row row,
        Cell anchor,
        int lastColumn,
        MergeIndex merges,
        Func<int, bool> hidden)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(merges);
        ArgumentNullException.ThrowIfNull(hidden);

        int last = anchor.Ref.Col1;
        for (int column = anchor.Ref.Col1 + 1; column <= lastColumn; column++)
        {
            if (hidden(column))
            {
                continue;
            }

            // "never crosses a merge": a member of any merged range ends the run before it.
            if (merges.Covering(row.Index1, column) is not null)
            {
                break;
            }

            // "which have no value": a cell with characters ends the run before it, whatever its style.
            Cell? cell = CellAt(row, column);
            if (cell is not null && PrintRegions.HasContent(cell.Value))
            {
                break;
            }

            // "whose style is also centerContinuous": the effective xf, through FS-01 §6.2's ladder. A cell
            // that the file holds has its own, 0 without an @s; a place without a cell takes the row's when it
            // states customFormat, else the column's, else 0.
            Cell probe = cell ?? new Cell(new CellRef(row.Index1, column), CellValue.Blank.Instance, XfIndex: null, Formula: null);
            if (styles.Resolve(StyleTable.StyleIndexFor(probe, row, sheet.Columns)).Alignment.Horizontal
                != HorizontalAlignment.CenterContinuous)
            {
                break;
            }

            last = column;
        }

        return last;
    }

    /// <summary>The last column of the run a text is repeated over (§8.2's <c>fill</c>).</summary>
    /// <param name="sheet">The sheet, for its column spans.</param>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="row">The cell's row.</param>
    /// <param name="anchor">The cell that is repeated.</param>
    /// <param name="merges">The sheet's merged ranges.</param>
    /// <param name="hidden">Whether a column is hidden: such a one is passed over.</param>
    /// <returns>The column, 1-based; the cell's own when nothing joins it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// The next cells join it as long as each has the same alignment, holds nothing and is not merged. Unlike the run of a
    /// centred text, one that the file does not state ends it, whatever its row or its column is formatted in (measured).
    /// </remarks>
    internal static int LastFilledColumn(Sheet sheet, StyleTable styles, Row row, Cell anchor, MergeIndex merges, Func<int, bool> hidden)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(merges);
        ArgumentNullException.ThrowIfNull(hidden);

        int last = anchor.Ref.Col1;
        for (int column = last + 1; column <= row.Cells[^1].Ref.Col1; column++)
        {
            if (hidden(column))
            {
                continue;
            }

            if (merges.Covering(row.Index1, column) is not null
                || CellAt(row, column) is not { } cell
                || PrintRegions.HasContent(cell.Value)
                || styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns)).Alignment.Horizontal != HorizontalAlignment.Fill)
            {
                break;
            }

            last = column;
        }

        return last;
    }

    /// <summary>The cell a row holds at a column, or <see langword="null"/> when the row states none there.</summary>
    /// <param name="row">The row, whose cells ascend by column (FS-01 §4.1).</param>
    /// <param name="column">The 1-based column.</param>
    /// <returns>The cell, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="row"/> is <see langword="null"/>.</exception>
    internal static Cell? CellAt(Row row, int column)
    {
        ArgumentNullException.ThrowIfNull(row);

        IReadOnlyList<Cell> cells = row.Cells;
        int low = 0;
        int high = cells.Count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            int at = cells[middle].Ref.Col1;
            if (at == column)
            {
                return cells[middle];
            }

            if (at < column)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return null;
    }
}
