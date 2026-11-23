namespace Rendlio.Layout;

/// <summary>
/// One printed page of a probe run — FS-03 §13's probe surface, and the input FS-13 §3 step 4 maps a
/// cell range through to per-page rectangles.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a consumer does with it.</b> A cell range lands on this page when it meets
/// <see cref="Slice"/>; where it lands is a prefix sum over <see cref="Grid"/> from the slice's first
/// body row and column, scaled by <see cref="ScaleFactor"/> and offset by
/// <see cref="BodyOriginXPt"/>/<see cref="BodyOriginYPt"/>. That is the same arithmetic
/// <c>BorderLayer</c> and <c>PageContent</c> do to place a stroke and a glyph, over the same three
/// numbers, which is the point: a probe that carried its own projection could disagree with the
/// document it is measuring.
/// </para>
/// <para>
/// <b>The grid is the area's, not the sheet's.</b> §6.1 takes titles from the sheet even where the
/// print area excludes them, so <see cref="SheetPaginator"/> builds one grid per print area over the
/// area widened to the title band — and a sheet with a comma-separated <c>_xlnm.Print_Area</c>
/// (§4.1) therefore has one grid per rectangle, each starting at its own column and row. Every page
/// carries the grid it was paginated over, by reference, so the pages of one area share one grid and
/// a consumer never has to ask which of a sheet's grids applies. <see cref="PageSlice.AreaIndex"/> is
/// which rectangle it was.
/// </para>
/// <para>
/// <b>Hidden rows and columns are present at zero extent</b> — <see cref="ColMetric.Hidden"/> and
/// <see cref="RowMetric.Hidden"/>, §2.4 step 2 and §3.1 — because §6.3 step 1 paginates over them.
/// So the prefix sum runs over every index between the slice's bounds with no gaps, and a consumer
/// that skipped them would place every later column short.
/// </para>
/// </remarks>
/// <param name="PageNumber">
/// The page's 1-based number in the document, in the order the pages come out: sheets in FS-10's
/// selection order, that sheet's print areas in §4.1's order, and each area's pages in §6.4's. It is
/// therefore the 1-based index of the matching <c>IrPage</c> in
/// <see cref="LayoutResult.Ir"/>'s <c>Pages</c> — the numbering a rasteriser's page index shares, and
/// the reason a probe run over the same (model, options) can be aligned page-for-page with an emitted
/// document. Not §11.3's logical page number, which restarts per sheet and can be set by
/// <c>firstPageNumber</c>; that one is a header field and nothing addresses a page by it.
/// </param>
/// <param name="SheetIndex">The sheet's index in the workbook, as <c>Rendlio.Model.Sheet.Index</c> assigns it — <see cref="SheetPageMap.SheetIndex"/>.</param>
/// <param name="SheetName">The sheet's name, verbatim from the model.</param>
/// <param name="Grid">The grid this page's print area was paginated over (§2, §3).</param>
/// <param name="Slice">The page's body rows and columns, and whether it repeats §6.1's titles.</param>
/// <param name="ScaleFactor">
/// §5.3's <c>s/100</c> — the factor every sheet-space extent on this page is multiplied by, after
/// fit-to-page has narrowed it (§5.3 steps 2–7). Never a percentage.
/// </param>
/// <param name="BodyOriginXPt">
/// The page x of the top-left corner of the <b>body</b> slice, in points on a top-left origin: §6.5's
/// placement of the whole content block, plus the repeated title columns' extent at final scale where
/// this page repeats them. It is <em>not</em> the block's own origin — a page that repeats titles
/// starts its body one title band in, and a consumer given the block origin would place every body
/// cell of every such page too far left.
/// </param>
/// <param name="BodyOriginYPt">The page y of the same corner, on the same terms.</param>
public sealed record ProbePage(
    int PageNumber,
    int SheetIndex,
    string SheetName,
    SheetGrid Grid,
    PageSlice Slice,
    double ScaleFactor,
    double BodyOriginXPt,
    double BodyOriginYPt);

/// <summary>
/// FS-03 §13's probe mode: §4–§6 over a workbook, published as <see cref="ProbePage"/> records and
/// without emitting an IR.
/// </summary>
/// <remarks>
/// <para>
/// <b>It reads the pagination the engine did; it does not paginate again.</b>
/// <see cref="LayoutEngine.Probe"/> runs the same pass 1 as
/// <see cref="ILayoutEngine.Layout"/> — one <see cref="SheetPaginator.Paginate"/> per selected sheet,
/// over the same <see cref="LayoutInputs"/>, the same FS-12 §5 budgets and the same §3.2 measurement
/// — and this type only reads what came back. A probe that re-derived a page boundary would be a
/// second implementation of §6.3, free to disagree with the document on exactly the workbooks a
/// harness is measuring.
/// </para>
/// <para>
/// <b>The body origin is <c>BorderLayer</c>'s expression, not a second one.</b> §6.5 places the whole
/// content block — the repeated titles, then the body slice — so the body's own origin is the block
/// origin plus the titles' extent at final scale. <c>BorderLayer.PagePass</c> computes exactly that
/// for its edge grids, off the same <see cref="PaginationAxis.TitleExtent"/> gated on the same two
/// <see cref="PageSlice"/> flags.
/// </para>
/// </remarks>
internal static class LayoutProbe
{
    /// <summary>
    /// Flattens a paginated selection into FS-13 §3 step 4's per-page records, numbering the pages
    /// in emission order.
    /// </summary>
    /// <param name="paginated">The selection as pass 1 paginated it, in FS-10's sheet order.</param>
    /// <returns>One record per printed page, ascending by <see cref="ProbePage.PageNumber"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paginated"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The walk is <see cref="LayoutEngine.Layout"/>'s pass-2 walk with the drawing left out: sheet,
    /// then area, then page. A sheet that printed nothing has no areas and so contributes no record
    /// and consumes no number — which is what makes <see cref="ProbePage.PageNumber"/> agree with the
    /// IR's page index, since pass 2 skips such a sheet before it appends a page.
    /// </remarks>
    internal static IReadOnlyList<ProbePage> Pages(IReadOnlyList<SheetPages> paginated)
    {
        ArgumentNullException.ThrowIfNull(paginated);

        List<ProbePage> probed = [];
        int number = 0;
        foreach (SheetPages sheet in paginated)
        {
            foreach (AreaPages area in sheet.Areas)
            {
                foreach (PagePlacement placement in area.Pages)
                {
                    PageSlice slice = placement.Slice;

                    // §6.1's band costs the page nothing where the page does not repeat it — the
                    // same two flags §12's layers are placed against (LayoutEngine's pass 2).
                    double titleWidthPt = slice.TitleCols ? area.Columns.TitleExtent : 0.0;
                    double titleHeightPt = slice.TitleRows ? area.Rows.TitleExtent : 0.0;

                    probed.Add(new ProbePage(
                        ++number,
                        sheet.Sheet.Index,
                        sheet.Sheet.Name,
                        area.Grid,
                        slice,
                        placement.ScaleFactor,
                        placement.OriginXPt + (titleWidthPt * placement.ScaleFactor),
                        placement.OriginYPt + (titleHeightPt * placement.ScaleFactor)));
                }
            }
        }

        return probed;
    }
}
