using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §8.2's <c>centerContinuous</c> row: which cells to the right of an anchor join its run.
/// </summary>
/// <remarks>
/// <para>
/// §8.2 verbatim: "run = this cell plus consecutive cells to the right whose style is also
/// <c>centerContinuous</c> <b>and</b> which have no value; … never crosses a merge, a non-empty
/// cell, or a page-strip edge. Run conditions verified by OPEN-15." Every clause is one test in
/// <see cref="LastColumn"/>, in the order the sentence states them, and the walk stops at the first
/// that fails. Which is the provisional membership OPEN-15's row asks the rig about — whether the
/// run cells must be value-empty, whether style-only cells qualify, whether it extends left — and
/// the implementation is the sentence as written: value-empty, style-only qualifies, right only.
/// <c>LAY/center-continuous</c> carries a probe for each of the stop conditions.
/// </para>
/// <para>
/// <b>"No value" is §4.2(a)'s reading of a value.</b> A cell with characters has one, a cell with
/// none — blank, or text of zero length — has not; <see cref="PrintRegions.HasContent"/> is the one
/// predicate for both sections, so a cell that §4.2 says is not content is also a cell a run may
/// pass through. A cell absent from <c>sheetData</c> has no value and takes its row's or column's
/// default style (FS-01 §6.2), exactly as it would if it were present and empty.
/// </para>
/// <para>
/// <b>The strip edge is an input.</b> The walk is handed the last column of the page's column
/// segment the anchor sits in — the title band or the body strip — and never looks past it, which
/// is what "never crosses a page-strip edge" comes to on a page that draws only its own slice. A
/// run that would have continued onto the next strip therefore centres inside this page's columns,
/// and the next page, whose cells of the run have no value, draws nothing for it.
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
    /// <param name="lastColumn">The last column of the page segment the anchor is in; the run never passes it.</param>
    /// <param name="merges">The sheet's merged ranges.</param>
    /// <returns>The run's last column, 1-based; the anchor's own when nothing joins it.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal static int LastColumn(
        Sheet sheet,
        StyleTable styles,
        Row row,
        Cell anchor,
        int lastColumn,
        MergeIndex merges)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(merges);

        int last = anchor.Ref.Col1;
        for (int column = anchor.Ref.Col1 + 1; column <= lastColumn; column++)
        {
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

            // "whose style is also centerContinuous": the effective xf, through FS-01 §6.2's ladder —
            // the cell's own @s, else the row's when it states customFormat, else the column's, else 0.
            // An absent cell has no @s of its own and takes the same ladder from its second rung.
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
