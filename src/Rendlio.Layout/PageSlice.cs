namespace Rendlio.Layout;

/// <summary>
/// One output page's share of a sheet — the cross-product cell FS-03 §6.3 produces and §12 assembles
/// (FS-03 §13).
/// </summary>
/// <remarks>
/// <para>
/// §6.3 closes with "pages = their cross product. A page slice records
/// <c>{r1,r2,c1,c2, hasTitleRows, hasTitleCols}</c>", and this is that record with the two indices
/// that say <em>which</em> cell of the cross product it is. Those indices are what make the page
/// order checkable: §6.4's two orders emit the same set of slices in a different sequence, so a slice
/// that only knew its bounds could not tell the two apart.
/// </para>
/// <para>
/// The slice is <b>sheet-space and pure geometry-free</b>: it names rows and columns, not points. The
/// rectangle follows from a <see cref="SheetGrid"/> by prefix sum, the scale from
/// <see cref="ResolvedPageSetup.ScalePercent"/>, and §6.5's centering offset from both — all of which
/// a page can recompute and none of which is cached here, so there is one encoding of each fact.
/// </para>
/// </remarks>
/// <param name="AreaIndex">
/// Which print-area range this page belongs to: a 0-based index into the ranges §4.1 resolved, in the
/// order the <c>_xlnm.Print_Area</c> value listed them. Always 0 when the sheet has no print area and
/// §4.2's trimmed used range is being paginated. §6.4 concatenates all of range 0's pages before any
/// of range 1's, so this ascends across a sheet's pages.
/// </param>
/// <param name="RowBand">
/// 0-based index into §6.3's <c>rowBands[]</c> for this area — which horizontal band of the area the
/// page shows, counting from the top.
/// </param>
/// <param name="ColStrip">
/// 0-based index into §6.3's <c>colStrips[]</c> for this area — which vertical strip, counting from
/// the left.
/// </param>
/// <param name="R1">First body row on the page, 1-based and inclusive. Excludes repeated title rows.</param>
/// <param name="R2">Last body row on the page, 1-based and inclusive.</param>
/// <param name="C1">First body column on the page, 1-based and inclusive. Excludes repeated title columns.</param>
/// <param name="C2">Last body column on the page, 1-based and inclusive.</param>
/// <param name="TitleRows">
/// Whether §6.1's title rows are <b>repeated on this page</b> — true exactly when the page's first
/// body row is after the last title row. §6.1: a page that naturally contains the title rows does not
/// duplicate them, and pages entirely above them get none. Which rows those are is the sheet's
/// <c>_xlnm.Print_Titles</c>, not the slice's: every page of the sheet repeats the same band, so
/// carrying it per page would be the same fact written once per page.
/// </param>
/// <param name="TitleCols">Whether §6.1's title columns are repeated on this page, symmetrically.</param>
public sealed record PageSlice(
    int AreaIndex,
    int RowBand,
    int ColStrip,
    int R1,
    int R2,
    int C1,
    int C2,
    bool TitleRows,
    bool TitleCols);
