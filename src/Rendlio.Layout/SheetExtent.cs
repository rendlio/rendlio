using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-01 §3's used range: the rectangle a sheet's cells span, and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>One sheet, one used range, one derivation.</b> FS-04 clips a whole-column rule to it, through
/// <see cref="CfDomain"/>. FS-01 §3 makes <c>dimension</c> ignored and the used range "computed from
/// actual cells".
/// </para>
/// <para>
/// <b>It is not FS-03 §4.2's printed block.</b> §4.2 asks which cells are <em>significant</em>, and its
/// clauses read the style table, the drawings, the sparklines and the length of the texts beside the cells.
/// FS-01 §3's is the extent the cells span, a function of the model alone, which is what a rule's range needs.
/// </para>
/// <para>
/// <b>Derived from the rows' ends, not from every cell.</b> FS-01 §4.1 makes each row's cells sparse
/// and <em>ascending by column</em> — the reader normalises a file that states them otherwise (FS-01
/// §3) — so a row's leftmost and rightmost cells are its first and last, and the extent is the min
/// and max of those over the rows that hold one. A pass over the <em>rows</em>, reading no value.
/// </para>
/// </remarks>
internal static class SheetExtent
{
    /// <summary>The rectangle <paramref name="sheet"/>'s cells span (FS-01 §3).</summary>
    /// <param name="sheet">The sheet, from the FS-01 §4.1 model.</param>
    /// <returns>
    /// The used range, or <see langword="null"/> when the sheet holds no cell at all and there is no
    /// extent to speak of. A <c>row</c> element carrying only a height or a style is not a cell.
    /// </returns>
    internal static CellRange? Of(Sheet sheet)
    {
        bool any = false;
        int top = 0;
        int bottom = 0;
        int left = 0;
        int right = 0;

        IReadOnlyList<Row> rows = sheet.Rows;
        for (int at = 0; at < rows.Count; at++)
        {
            Row row = rows[at];
            IReadOnlyList<Cell> cells = row.Cells;
            if (cells.Count == 0)
            {
                // A `row` element carrying only a height or a style extends nothing: FS-01 §3 grows
                // the extent per accepted *cell*, so an empty row between two populated ones is
                // inside the used range and an empty row past the last one is not.
                continue;
            }

            int first = cells[0].Ref.Col1;
            int last = cells[cells.Count - 1].Ref.Col1;

            if (any)
            {
                top = Math.Min(top, row.Index1);
                bottom = Math.Max(bottom, row.Index1);
                left = Math.Min(left, first);
                right = Math.Max(right, last);
            }
            else
            {
                top = bottom = row.Index1;
                left = first;
                right = last;
                any = true;
            }
        }

        return any ? new CellRange(new CellRef(top, left), new CellRef(bottom, right)) : null;
    }
}
