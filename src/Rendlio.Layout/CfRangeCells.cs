using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The cells of a sheet that a rule's range union holds, in the model's own order: the walk behind
/// FS-04 §4's statistics and §5.4's key counts.
/// </summary>
/// <remarks>
/// It walks the cells the sheet states and never the addresses the union names, so a whole column costs
/// what the sheet has in it. It starts at the union's first row and stops at its last, found by binary
/// search over FS-01 §4.1's sparse ascending lists: a rule of one cell costs one cell and not a sheet,
/// which is what keeps the 65 536 rules §8 admits from multiplying the sheet's size.
/// </remarks>
internal static class CfRangeCells
{
    /// <summary>The stated cells inside a union.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="ranges">The union; may be empty.</param>
    /// <returns>The cells, rows ascending and columns ascending within one, each once.</returns>
    internal static IEnumerable<Cell> In(Sheet sheet, IReadOnlyList<CellRange> ranges)
    {
        if (CfRanges.BoundingBox(ranges) is not CellRange span)
        {
            yield break;
        }

        var sweep = new CfRangeSweep(ranges);
        IReadOnlyList<Row> rows = sheet.Rows;
        int firstRow = CfSparseList.LowerBound(rows.Count, index => rows[index].Index1.CompareTo(span.From.Row1));

        for (int at = firstRow; at < rows.Count && rows[at].Index1 <= span.To.Row1; at++)
        {
            sweep.MoveTo(rows[at].Index1);

            IReadOnlyList<Cell> cells = rows[at].Cells;
            int firstCell = CfSparseList.LowerBound(
                cells.Count,
                index => cells[index].Ref.Col1.CompareTo(span.From.Col1));

            for (int on = firstCell; on < cells.Count && cells[on].Ref.Col1 <= span.To.Col1; on++)
            {
                if (sweep.Covers(cells[on].Ref.Col1))
                {
                    yield return cells[on];
                }
            }
        }
    }
}
