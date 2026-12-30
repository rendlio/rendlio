using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The cells of a sheet that a rule's range union holds, in the model's own order: the walk behind
/// FS-04 §4's statistics and §5.4's keys.
/// </summary>
/// <remarks>
/// It walks the cells the sheet states and never the addresses the union names, so a whole column costs
/// what the sheet has in it. The rows between two ranges of the union are passed over in one step, found by
/// binary search over FS-01 §4.1's sparse ascending lists, so a rule costs the rows and cells its ranges
/// span and not the ones between them.
/// </remarks>
internal static class CfRangeCells
{
    /// <summary>The stated cells inside a union.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="ranges">The union; may be empty.</param>
    /// <param name="caps">
    /// FS-04 §8's caps, which the walk is charged to before it reads: two look-ups for a range, and for a
    /// row the cells passed in it, or one for a row that holds none. <see langword="null"/> for no charge.
    /// </param>
    /// <returns>
    /// The cells, rows ascending and columns ascending within one, each once. The walk ends where the
    /// budget does, and then the sheet's rules are skipped.
    /// </returns>
    internal static IEnumerable<Cell> In(Sheet sheet, IReadOnlyList<CellRange> ranges, CfCaps? caps = null)
    {
        if (caps?.MayLookUp(2L * ranges.Count) == false || CfRanges.BoundingBox(ranges) is not CellRange span)
        {
            yield break;
        }

        var sweep = new CfRangeSweep(ranges);
        IReadOnlyList<Row> rows = sheet.Rows;
        int at = FirstRow(rows, span.From.Row1);

        while (at < rows.Count && rows[at].Index1 <= span.To.Row1)
        {
            sweep.MoveTo(rows[at].Index1);
            if (sweep.CoveredColumns == 0)
            {
                if (caps?.MayLookUp(1) == false || sweep.NextChange is not long next)
                {
                    yield break;
                }

                at = FirstRow(rows, next);
                continue;
            }

            IReadOnlyList<Cell> cells = rows[at].Cells;
            int first = CfSparseList.LowerBound(
                cells.Count,
                index => cells[index].Ref.Col1.CompareTo(span.From.Col1));
            int end = CfSparseList.LowerBound(
                cells.Count,
                index => ((long)cells[index].Ref.Col1).CompareTo(span.To.Col1 + 1L));

            if (caps?.MayLookUp(Math.Max(1, end - first)) == false)
            {
                yield break;
            }

            for (int on = first; on < end; on++)
            {
                if (sweep.Covers(cells[on].Ref.Col1))
                {
                    yield return cells[on];
                }
            }

            at++;
        }
    }

    private static int FirstRow(IReadOnlyList<Row> rows, long row) =>
        CfSparseList.LowerBound(rows.Count, index => ((long)rows[index].Index1).CompareTo(row));
}
