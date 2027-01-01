namespace Rendlio.Layout;

/// <summary>
/// One column's resolved physical width (FS-03 §13; produced by §2.4).
/// </summary>
/// <remarks>
/// The width is already through the whole of §2: the file's character units have been turned into
/// whole display pixels by §2.2's <c>px(w)</c> and then into whole printer pixels. Nothing
/// downstream re-derives it, and nothing downstream sees the stored <c>col/@width</c> — which is the
/// point of the type: MDW arithmetic happens once, in one place, per sheet.
/// </remarks>
/// <param name="Index">
/// The column's 1-based number, as §2.4 counts them (<c>A</c> is 1). Present rather than implied by
/// list position because a <see cref="SheetGrid"/> may describe a print area rather than the whole
/// sheet, and pagination (§6.3) reports column numbers to the report and to §6.2's break maths.
/// </param>
/// <param name="WidthPt">
/// The width in points. <b>Zero when <paramref name="Hidden"/> is set</b> — §2.4 step 2 resolves a
/// hidden or <c>width="0"</c> column to 0 pt, and §6.3 step 1 paginates over hidden columns because
/// they "simply add 0". Never negative.
/// </param>
/// <param name="Hidden">
/// Whether §2.4 step 2 hid the column, from <c>@hidden="1"</c> or <c>@width="0"</c>. Carried beside
/// a zero width rather than inferred from it, because the two facts are reported differently:
/// <c>F-LAY-col-hidden</c> is an occurrence, a legitimately zero-width column is not. §2.4's closing
/// paragraph is why <c>@collapsed</c> never reaches here — Excel writes <c>hidden="1"</c> on the
/// members of a collapsed group and <c>@collapsed</c> only marks the summary column, which hides
/// nothing.
/// </param>
public sealed record ColMetric(int Index, double WidthPt, bool Hidden);

/// <summary>
/// One row's resolved physical height (FS-03 §13; produced by §3).
/// </summary>
/// <param name="Index">The row's 1-based number, as §3 counts them.</param>
/// <param name="HeightPt">
/// The height in points as Excel prints it: §3.1's stated height or §3.2's fitted one, on the printer's
/// own pixels. <b>Zero when
/// <paramref name="Hidden"/> is set</b> (§3.1's <c>row/@hidden="1"</c>, §3.3). Never negative.
/// </param>
/// <param name="Hidden">
/// Whether the row resolved to zero height — <c>row/@hidden="1"</c>, or
/// <c>sheetFormatPr/@zeroHeight="1"</c> with no explicit <c>row</c> entry (§3.1). §3.3 states what
/// follows: it stays in the range, contributes nothing to pagination budgets, paints nothing, and
/// its cells neither spill nor receive spill.
/// </param>
/// <param name="AutoGrown">
/// Whether §3.2 fitted the row to a height other than the one §3.1 gave it. Always
/// <see langword="false"/> for a row with <c>@customHeight="1"</c>, which keeps its stated height.
/// </param>
public sealed record RowMetric(int Index, double HeightPt, bool Hidden, bool AutoGrown);

/// <summary>
/// One sheet's resolved grid — the output of FS-03 §2 and §3, and the input every later section
/// measures against (FS-03 §13).
/// </summary>
/// <remarks>
/// <para>
/// This is where §2's and §3's arithmetic stops. Cumulative offsets — §14's <c>colX</c>/<c>rowY</c>
/// for drawing anchors, and the cell rectangles §8.1 lays content into — are prefix sums over
/// <see cref="Cols"/> and <see cref="Rows"/> in index order, and are computed by the children that
/// need them rather than cached here: a stored offset is a second encoding of the same fact, free to
/// disagree with the widths it was derived from.
/// </para>
/// <para>
/// <b>Order is part of the contract.</b> <see cref="Cols"/> is left→right and <see cref="Rows"/> is
/// top→bottom, both ascending by <c>Index</c> and both including the hidden entries at zero extent
/// (§6.3 step 1 paginates over them). FS-00 §3 R4 makes the IR a pure function of (model, options),
/// and §12's row-major emission order is defined over these two lists, so an unordered grid would
/// make the IR depend on enumeration order.
/// </para>
/// <para>
/// Record equality compares <see cref="Cols"/> and <see cref="Rows"/> by <em>reference</em>, as it
/// does for every collection member of a C# record — the same caveat <c>DocumentIr</c> carries
/// (FS-08 §6: compare documents by their canonical JSON, never by record equality). Two grids built
/// from the same sheet are equal only if they share their lists.
/// </para>
/// </remarks>
/// <param name="Cols">Every column of the grid, left→right, ascending by index, hidden ones included.</param>
/// <param name="Rows">Every row of the grid, top→bottom, ascending by index, hidden ones included.</param>
/// <param name="DefaultColWidthPt">
/// The sheet's default column width in points (§2.3) — the width <see cref="Cols"/> entries with no
/// <c>cols/col</c> match already carry, kept because a column outside the grid's own range still has
/// one and because it is what §2.3's two branches produced.
/// </param>
/// <param name="DefaultRowHeightPt">
/// The sheet's default row height in points (§3.1): <c>sheetFormatPr/@defaultRowHeight</c> where
/// <c>@customHeight</c> fixes it, else one line of the grid font.
/// </param>
/// <param name="MdwPx">
/// The Maximum Digit Width of the grid font, in whole pixels of the reference display (§2.1). Every width
/// above was computed from it.
/// </param>
public sealed record SheetGrid(
    IReadOnlyList<ColMetric> Cols,
    IReadOnlyList<RowMetric> Rows,
    double DefaultColWidthPt,
    double DefaultRowHeightPt,
    int MdwPx)
{
    /// <summary>
    /// The width of a column that is not in <see cref="Cols"/>, in points: a text runs over it into the ones that are
    /// (§8.8). <see langword="null"/> where nothing asks.
    /// </summary>
    internal Func<int, double>? WidthBeside { get; init; }

    /// <summary>
    /// What a run of columns that are not in <see cref="Cols"/> takes together, from the first to the last, in points: a range
    /// that is merged over them is laid out over their room too (§8.9). <see langword="null"/> where nothing asks.
    /// </summary>
    internal Func<int, int, double>? ColumnsBeside { get; init; }

    /// <summary><see cref="ColumnsBeside"/> for the rows that are not in <see cref="Rows"/>.</summary>
    internal Func<int, int, double>? RowsBeside { get; init; }

    /// <summary>
    /// How high above the foot of a row a text of one line stands that is aligned with the bottom, in points: the same for
    /// every cell of the row (§8.3). <see langword="null"/> where nothing asks, and each cell stands as it would alone.
    /// </summary>
    internal Func<int, double>? BaselineOf { get; init; }

    /// <summary>
    /// How high a row that fits itself would be if none of its turned texts wrapped into it, in points at 100 %;
    /// <see langword="null"/> for a row whose height the workbook fixes, and where nothing asks.
    /// </summary>
    internal Func<int, double?>? HeightWithoutTurnedLinesOf { get; init; }

    /// <summary>
    /// The next shown column on either side of another, for the texts that run on over hidden ones;
    /// <see langword="null"/> where no page is placed on the grid.
    /// </summary>
    internal ShownColumns? Shown { get; init; }

    /// <summary>
    /// The grid of a page printed at a scale (§5.3): every column and row a whole number of printer pixels there, and no
    /// column wider than the page (§6.6).
    /// </summary>
    /// <param name="scalePercent">The scale.</param>
    /// <param name="widestColumnPt">The width of the widest column that page has room for, in points at 100 %.</param>
    /// <returns>A grid whose widths and heights are the scaled page's, in points at 100 %.</returns>
    internal SheetGrid AtScale(int scalePercent, double widestColumnPt = double.PositiveInfinity)
    {
        double Width(double widthPt) => Math.Min(PrintedGrid.AtScale(widthPt, scalePercent), widestColumnPt);

        return this with
        {
            Cols = [.. Cols.Select(column => column with { WidthPt = Width(column.WidthPt) })],
            Rows = scalePercent == 100 ? Rows : [.. Rows.Select(row => row with { HeightPt = PrintedGrid.AtScale(row.HeightPt, scalePercent) })],
            WidthBeside = WidthBeside is Func<int, double> width ? column => Width(width(column)) : null,
            Shown = null,
        };
    }
}
