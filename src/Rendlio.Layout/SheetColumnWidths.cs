using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §2.4 over a sheet's <b>whole</b> column axis — the widths a pass needs for columns no one
/// area's <see cref="SheetGrid"/> describes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why anything needs this.</b> A <see cref="SheetGrid"/> "may describe a print area rather than
/// the whole sheet" (<see cref="ColMetric"/>'s own remarks), and every §2/§3.1 consumer was content
/// with that because none of them read a cell. §3.2 is the first that does, and a row height is a
/// sheet-level fact — §3.1's sources are <c>row/@ht</c> and <c>sheetFormatPr/@defaultRowHeight</c>,
/// one number per row each — so its candidate set is the row's cells and not the cells one area
/// happens to enclose. Measuring a cell needs its column's width, and outside the area's grid there
/// is none; this answers for any column of the sheet.
/// </para>
/// <para>
/// <b>Not a second §2.4.</b> Steps 2–4 are <see cref="SheetGridBuilder.ColumnMetric"/>'s, called
/// here with the same three inputs a grid gives it, and step 1's "last <c>cols/col</c> in document
/// order wins" is <see cref="SheetGridBuilder.WinningSpans"/>' — over the addressable axis instead
/// of over a range. A width a row height was computed from and a width a page slice was cut from
/// have to be the same number.
/// </para>
/// <para>
/// <b>The MDW and the default width are taken from a grid rather than re-measured.</b> Both are
/// sheet-level (<see cref="SheetGrid.MdwPx"/>, <see cref="SheetGrid.DefaultColWidthPt"/>), so every
/// area's grid carries the same pair, and re-deriving them would measure the Normal font's digits a
/// second time for a number the caller is already holding.
/// </para>
/// <para>
/// <b>Stamped once, not searched per column.</b> §2.4 step 1's tie-break is document order, so a
/// per-column answer is the <em>last</em> covering span — which a backwards scan would find in
/// O(spans) per column, and one <c>col</c> per column is legal markup, so a sheet asking about every
/// column of a full-width row would be quadratic. The array is one reference per addressable column
/// (<see cref="CellRef.MaxColumn"/>), which is the same trade
/// <see cref="SheetGridBuilder.WinningSpans"/>' own remarks make one level down, and it is built
/// once per sheet.
/// </para>
/// <para>
/// Pure over its inputs; no clock, no culture, no randomness, and nothing is reported — a column
/// this answers about is not a column of any grid, and <c>F-LAY-col-width</c> and
/// <c>F-LAY-col-hidden</c> are the grid's entries.
/// </para>
/// </remarks>
internal sealed class SheetColumnWidths
{
    private readonly ColumnSpan?[] _winners;
    private readonly int _mdwPx;
    private readonly double _defaultWidthPt;

    /// <summary>Resolves the sheet's whole column axis under one grid's sheet-level constants.</summary>
    /// <param name="sheet">The sheet, for its <c>cols</c> spans in document order.</param>
    /// <param name="grid">
    /// Any of the sheet's area grids, for <see cref="SheetGrid.MdwPx"/> and
    /// <see cref="SheetGrid.DefaultColWidthPt"/> — both computed once per sheet by
    /// <see cref="SheetGridBuilder.Build"/> and therefore the same on every one of them.
    /// </param>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    internal SheetColumnWidths(Sheet sheet, SheetGrid grid)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(grid);

        _winners = SheetGridBuilder.WinningSpans(
            sheet.Columns,
            new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)));
        _mdwPx = grid.MdwPx;
        _defaultWidthPt = grid.DefaultColWidthPt;
    }

    /// <summary>The §2 metric of one column of the sheet.</summary>
    /// <param name="column">The 1-based column number; must be addressable (FS-01 §4.2).</param>
    /// <returns>The metric — the same one an area grid covering that column would carry.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside <c>[1, 16384]</c>.</exception>
    internal ColMetric At(int column)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(column, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(column, CellRef.MaxColumn);

        return SheetGridBuilder.ColumnMetric(column, _winners[column - 1], _mdwPx, _defaultWidthPt);
    }
}
