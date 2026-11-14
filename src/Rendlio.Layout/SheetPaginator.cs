using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// What FS-03 §6 produced for one print area: its grid, its two axes, the strips and bands §6.3 cut,
/// and the pages §6.4 emitted from them, each already placed by §6.5.
/// </summary>
/// <param name="AreaIndex">The area's 0-based position in §4.1's ordered list — <see cref="PageSlice.AreaIndex"/>.</param>
/// <param name="Area">The area's rectangle, as §4 decided it.</param>
/// <param name="Grid">The grid the area was paginated over; covers the area and any title band it repeats.</param>
/// <param name="Columns">The column axis: extents, title budget, and the strip counter.</param>
/// <param name="Rows">The row axis, on the same terms.</param>
/// <param name="ColStrips">§6.3's <c>colStrips[]</c>, left to right.</param>
/// <param name="RowBands">§6.3's <c>rowBands[]</c>, top to bottom.</param>
/// <param name="Pages">The area's pages in §6.4's order, each with §6.5's placement.</param>
internal sealed record AreaPages(
    int AreaIndex,
    CellRange Area,
    SheetGrid Grid,
    PaginationAxis Columns,
    PaginationAxis Rows,
    IReadOnlyList<PageBand> ColStrips,
    IReadOnlyList<PageBand> RowBands,
    IReadOnlyList<PagePlacement> Pages);

/// <summary>
/// What FS-03 §4–§6 produced for one sheet: the page setup, the print regions, the titles, and one
/// <see cref="AreaPages"/> per print area, in §4.1's order.
/// </summary>
/// <param name="Sheet">The sheet.</param>
/// <param name="Setup">
/// §5's resolution, or <see langword="null"/> for a sheet §4.3 never lays out (a chartsheet at M1).
/// </param>
/// <param name="Regions">§4's answer — which rectangles, or none.</param>
/// <param name="Titles">§6.1's titles; <see cref="PrintTitles.None"/> where the sheet prints nothing.</param>
/// <param name="Areas">One entry per printed rectangle, in order; empty when the sheet prints nothing.</param>
internal sealed record SheetPages(
    Sheet Sheet,
    ResolvedPageSetup? Setup,
    SheetPrintRegions Regions,
    PrintTitles Titles,
    IReadOnlyList<AreaPages> Areas)
{
    /// <summary>The pages of every area, in emission order — range 0's pages, then range 1's (§6.4).</summary>
    internal IEnumerable<PagePlacement> Pages => Areas.SelectMany(static area => area.Pages);

    /// <summary>How many pages the sheet contributed, summed across its areas (§6.4).</summary>
    internal int PageCount => Areas.Sum(static area => area.Pages.Count);

    /// <summary>FS-03 §13's <see cref="SheetPageMap"/> for this sheet — FS-09's <c>sheets[]</c> row.</summary>
    internal SheetPageMap Map => new(Sheet.Index, Sheet.Name, Regions.Printed, PageCount);
}

/// <summary>
/// FS-03 §6 for one sheet: §6.1's titles, §6.2's breaks, §6.3's strips and bands per print area, §6.4's
/// emission order and §6.5's placement — over the rectangles §4 decided and the page setup §5 resolved.
/// </summary>
/// <remarks>
/// <para>
/// <b>Composes the siblings; re-derives nothing.</b> The page setup is <see cref="PageSetupResolver"/>'s,
/// the rectangles are <see cref="PrintRegions"/>', the grid is <see cref="SheetGridBuilder"/>'s, and
/// each is called exactly as its own contract asks. What this type adds is the order §6 puts them in
/// and the three things §6 decides for itself: where the strips and bands fall, in which order the
/// pages come out, and where each page's block sits.
/// </para>
/// <para>
/// <b>The grid is built per area, over the area and the title band it repeats.</b> §6.1: "Titles are
/// taken from the sheet even when the print area excludes them", so an area at rows 10–40 with
/// titles at rows 1–2 needs rows 1–2 measured. The grid range is therefore the area widened to the
/// first title row or column, and only when a page of the area can repeat them at all
/// (<see cref="PaginationAxis"/>'s rule) — a title band the area ends inside costs nothing extra.
/// </para>
/// <para>
/// <b>W3003 and W3004 are raised once per column and once per row of the sheet</b> (§6.6: "not per
/// page"), and once per <em>sheet</em> rather than per area: two areas that both contain the same
/// oversized column report it once, because the fact reported is a property of the column. The
/// dedup is a set of indices per axis kept for the sheet, and the location is the column or row
/// over the first area it was met in — the shape <see cref="SheetGridBuilder"/> gives its own
/// per-column entries. Each carries an <c>F-LAY-pagination</c> occurrence at
/// <see cref="FeatureStatus.Approximated"/>, because a clipped column is content lost (FS-09 §3).
/// </para>
/// <para>
/// <b>Fit mode paginates at the scale §5 left on the record.</b> §5.3 steps 2–7 are a sibling's
/// (<c>F-LAY-fit</c>), and <see cref="ResolvedPageSetup"/>'s invariant is that
/// <see cref="ResolvedPageSetup.ScalePercent"/> is final iff <see cref="ResolvedPageSetup.FitToWidth"/>
/// is <see langword="null"/>. Until that sibling narrows the scale, a fit-mode sheet paginates at the
/// 100 the resolver leaves — with manual breaks ignored, which is §6.2's rule and this type's to
/// obey, and without <c>W3005</c>, which is §5.3 step 3's row and that sibling's to raise beside the
/// search that makes it true. The seam is one integer, and the counters the search needs are
/// <see cref="PaginationAxis.Count"/>.
/// </para>
/// <para>
/// <b>What bounds the work (G1 criterion 3).</b> Per area: one grid over the area plus the title
/// band (§2's own cost, bounded by FS-01 §4.2's addressable sheet); one pass per axis to cut bands
/// (<see cref="PaginationAxis"/>); one pass over the <c>brk</c> elements per axis
/// (<see cref="ManualBreaks"/>); and one page record per strip × band, which is at most the area's
/// column count times its row count and in practice the area's extent over the budget on each axis.
/// <b>The page count is capped by FS-12 §5's <c>RENDLIO_MAX_PAGES</c> row</b> (W8113, exit 4), a
/// workbook total: <see cref="PageBudget"/> is charged with each area's <c>strips × bands</c> the
/// moment both axes are cut and before <c>Emit</c> allocates a page, so an explicit print area over
/// the whole addressable sheet — tens of millions of pages, FS-12 §2 T17 — costs its grid and its
/// two axis passes, linear in the area's extent, and nothing more. The charge sits before the area's
/// <c>F-LAY-pagination</c> occurrence as well: a refused area is one §6 never paginated, and the
/// report must not say otherwise.
/// </para>
/// <para>
/// <b>That linear cost is capped too</b>, by FS-12 §5's <c>RENDLIO_MAX_GRID_ENTRIES</c> row (W8114,
/// exit 4): <see cref="GridBudget"/> is charged with the rows and columns of every area's grid range
/// — known the moment §4 has decided the rectangles and §6.1 the titles — before the sheet's first
/// grid is built, and with the whole sheet's sum at once, because <see cref="SheetPages"/> holds
/// every area's grid of the sheet together. So a <c>_xlnm.Print_Area</c> union of full-height areas
/// that stays under the page cap by hiding every row (FS-12 §2 T18: one page per member, a million
/// <see cref="RowMetric"/>s per member) allocates nothing at all — not the first member's grid, and
/// not the report's million hidden-row entries behind it.
/// </para>
/// </remarks>
internal static class SheetPaginator
{
    /// <summary>The detail beside an <c>F-LAY-pagination</c> occurrence for a clipped column (§6.3 step 4, W3003).</summary>
    internal const string ColumnClippedDetail =
        "A column wider than the printable width was given a strip of its own and is drawn clipped at "
        + "the page edge; content past the edge is not printed.";

    /// <summary>The detail beside an <c>F-LAY-pagination</c> occurrence for a clipped row (§6.3 step 4, W3004).</summary>
    internal const string RowClippedDetail =
        "A row taller than the printable height was given a band of its own and is drawn clipped at "
        + "the page edge; content past the edge is not printed.";

    /// <summary>Paginates one sheet (FS-03 §4–§6).</summary>
    /// <param name="sheet">The sheet, as FS-10's selection handed it over.</param>
    /// <param name="definedNames">The workbook's defined names, for §4.1's area and §6.1's titles.</param>
    /// <param name="styles">The workbook's style table, for §4.2(b).</param>
    /// <param name="facets">§4.2(d)'s conditional-formatting seam for this sheet.</param>
    /// <param name="normalFace">The Normal style's resolved font, for §2.1 (see <see cref="SheetGridBuilder.Build"/>).</param>
    /// <param name="normalSizePt">The Normal font record's size, in points.</param>
    /// <param name="report">The accumulator, written to at each decision.</param>
    /// <param name="pageBudget">
    /// FS-12 §5's page budget for the run (<c>RENDLIO_MAX_PAGES</c>), charged with each area's page
    /// count before that area's pages are built. One instance per workbook, because the cap is a
    /// workbook total — <see cref="LayoutEngine"/> creates it once per <see cref="ILayoutEngine.Layout"/>.
    /// </param>
    /// <param name="gridBudget">
    /// FS-12 §5's grid budget for the run (<c>RENDLIO_MAX_GRID_ENTRIES</c>), charged with the rows and
    /// columns of every area's grid before the sheet's first grid is built. One instance per workbook,
    /// on the same terms.
    /// </param>
    /// <returns>The sheet's pages, or a result with no areas for a sheet that prints nothing.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitException">
    /// The print areas' grids pass FS-12 §5's grid cap — W8114, thrown before any grid of this sheet
    /// exists — or the workbook's page count passes its page cap — W8113, thrown before any page of the
    /// breaching area exists. Both <c>resource-limit</c>, exit 4.
    /// </exception>
    internal static SheetPages Paginate(
        Sheet sheet,
        IReadOnlyList<DefinedName> definedNames,
        StyleTable styles,
        IConditionalFormatFacets facets,
        ResolvedFont normalFace,
        double normalSizePt,
        ReportBuilder report,
        PageBudget pageBudget,
        GridBudget gridBudget)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(definedNames);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(facets);
        ArgumentNullException.ThrowIfNull(normalFace);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(pageBudget);
        ArgumentNullException.ThrowIfNull(gridBudget);

        // §4.3 at M1: a chartsheet (or a dialog or macro sheet, out of contract) contributes zero
        // pages and no entry of this module's — PrintRegions says whose the flag is. Its page setup
        // is not resolved either: §5's occurrences would describe pages that do not exist.
        if (sheet.Kind != SheetKind.Worksheet)
        {
            return new SheetPages(sheet, null, SheetPrintRegions.None, PrintTitles.None, []);
        }

        ResolvedPageSetup setup = PageSetupResolver.Resolve(sheet, report);
        SheetPrintRegions regions = PrintRegions.For(sheet, definedNames, styles, facets, report);
        if (!regions.Printed)
        {
            return new SheetPages(sheet, setup, regions, PrintTitles.None, []);
        }

        // §6.1 is resolved only for a sheet that prints: ignoring titles is a pagination decision,
        // and a sheet with no pages has made none.
        var titles = PrintTitles.Resolve(sheet, definedNames, report);

        // FS-12 §5's grid cap, charged for the whole sheet before its first grid is built. Every
        // area's grid range is known here — §4 decided the rectangles, §6.1 the titles — and the sum
        // is the quantity that matters, because SheetPages holds every area's grid of this sheet at
        // once. A union of full-height areas under zeroHeight (FS-12 §2 T18) is one page per member
        // and a million row records per member: the page cap below sees the former, this sees the
        // latter, before the first of those records exists. Summed in long — 2 500 such members are
        // 2.6 × 10⁹ entries, past what an int holds.
        long gridEntries = 0;
        foreach (CellRange area in regions.Areas)
        {
            gridEntries += GridBudget.Entries(GridRange(area, titles));
        }

        gridBudget.Commit(gridEntries);

        // §5.3 step 3: manual breaks are ignored in fit mode. FitToWidth is non-null exactly in fit
        // mode (ResolvedPageSetup's invariant), so this is the flag and nothing is re-read from the
        // carrier.
        bool fitMode = setup.FitToWidth is not null;
        IReadOnlyList<PageBreak> rowBreaks = fitMode ? [] : sheet.Print?.RowBreaks ?? [];
        IReadOnlyList<PageBreak> columnBreaks = fitMode ? [] : sheet.Print?.ColumnBreaks ?? [];

        double printableWidth = PageGeometry.PrintableWidthPt(setup);
        double printableHeight = PageGeometry.PrintableHeightPt(setup);
        var reportedColumns = new HashSet<int>();
        var reportedRows = new HashSet<int>();
        var sheetLocation = ReportLocation.ForSheet(sheet.Name);

        List<AreaPages> areas = new(regions.Areas.Count);
        for (int index = 0; index < regions.Areas.Count; index++)
        {
            CellRange area = regions.Areas[index];
            SheetGrid grid = SheetGridBuilder.Build(sheet, GridRange(area, titles), normalFace, normalSizePt, report);

            var columns = PaginationAxis.Columns(grid, area, titles.Columns);
            var rows = PaginationAxis.Rows(grid, area, titles.Rows);

            SortedSet<int> columnBreaksAfter = ManualBreaks.After(columnBreaks, new PageBand(area.From.Col1, area.To.Col1));
            SortedSet<int> rowBreaksAfter = ManualBreaks.After(rowBreaks, new PageBand(area.From.Row1, area.To.Row1));
            foreach (int column in columnBreaksAfter)
            {
                report.Add(Features.F_LAY_Breaks, FeatureStatus.Rendered, ColumnAt(sheet.Name, area, column));
            }

            foreach (int row in rowBreaksAfter)
            {
                report.Add(Features.F_LAY_Breaks, FeatureStatus.Rendered, RowAt(sheet.Name, area, row));
            }

            IReadOnlyList<PageBand> strips = columns.Split(
                printableWidth,
                setup.ScalePercent,
                columnBreaksAfter,
                (column, width) => Oversize(
                    report,
                    reportedColumns,
                    column,
                    width,
                    LayoutWarnings.ColumnExceedsPrintableWidth,
                    ColumnClippedDetail,
                    ColumnAt(sheet.Name, area, column),
                    Letters(column)));
            IReadOnlyList<PageBand> bands = rows.Split(
                printableHeight,
                setup.ScalePercent,
                rowBreaksAfter,
                (row, height) => Oversize(
                    report,
                    reportedRows,
                    row,
                    height,
                    LayoutWarnings.RowExceedsPrintableHeight,
                    RowClippedDetail,
                    RowAt(sheet.Name, area, row),
                    row.ToString(CultureInfo.InvariantCulture)));

            // FS-12 §5's page cap, charged here and not per emitted page: the count is known the
            // moment both axes are cut, and charging it before Emit is what keeps a breaching area
            // from allocating the pages it is refused for. Nothing of the area is recorded past this
            // point either — a `rendered` F-LAY-pagination occurrence for pages that never existed
            // would be the report claiming work the run did not do.
            long pageCount = PageBudget.Pages(strips.Count, bands.Count);
            pageBudget.Commit(pageCount);

            report.Add(Features.F_LAY_Pagination, FeatureStatus.Rendered, ReportLocation.ForCell(sheet.Name, Describe(area)));
            areas.Add(new AreaPages(
                index,
                area,
                grid,
                columns,
                rows,
                strips,
                bands,
                Emit(index, setup, columns, rows, strips, bands, (int)pageCount)));
        }

        // §6.4 and §6.5 are decided per sheet: the order is the sheet's attribute, and centering is
        // recorded only where the sheet asked for it — a sheet anchored top-left has made no
        // centering decision to record.
        report.Add(Features.F_LAY_PageOrder, FeatureStatus.Rendered, sheetLocation);
        if (setup.HCenter || setup.VCenter)
        {
            report.Add(Features.F_LAY_Centering, FeatureStatus.Rendered, sheetLocation);
        }

        return new SheetPages(sheet, setup, regions, titles, areas);
    }

    /// <summary>
    /// The rectangle the area's grid is built over: the area, widened to the first title row and
    /// column when a page of the area can repeat them (§6.1: titles are taken from the sheet even
    /// when the print area excludes them).
    /// </summary>
    private static CellRange GridRange(CellRange area, PrintTitles titles)
    {
        int firstRow = area.From.Row1;
        if (titles.Rows is { } rows && rows.Last < area.To.Row1)
        {
            firstRow = Math.Min(firstRow, rows.First);
        }

        int firstColumn = area.From.Col1;
        if (titles.Columns is { } columns && columns.Last < area.To.Col1)
        {
            firstColumn = Math.Min(firstColumn, columns.First);
        }

        return new CellRange(new CellRef(firstRow, firstColumn), area.To);
    }

    /// <summary>§6.4: the cross product of strips and bands in the sheet's page order, each page placed by §6.5.</summary>
    /// <remarks>
    /// <paramref name="pageCount"/> is <c>strips × bands</c> as the caller already charged it against
    /// FS-12 §5's budget, so it is at most <see cref="ResourceLimits.MaxPages"/> and fits an
    /// <see cref="int"/>; the product is not recomputed here, where the unchecked <see cref="int"/>
    /// multiply of two axis counts could wrap on the sheet the budget exists to refuse.
    /// </remarks>
    private static List<PagePlacement> Emit(
        int areaIndex,
        ResolvedPageSetup setup,
        PaginationAxis columns,
        PaginationAxis rows,
        IReadOnlyList<PageBand> strips,
        IReadOnlyList<PageBand> bands,
        int pageCount)
    {
        // The block extents once per strip and per band rather than once per page: a page's block
        // is one strip's width and one band's height, and there are strips × bands pages.
        double[] stripWidths = new double[strips.Count];
        for (int j = 0; j < strips.Count; j++)
        {
            stripWidths[j] = columns.Extent(strips[j]);
        }

        double[] bandHeights = new double[bands.Count];
        for (int i = 0; i < bands.Count; i++)
        {
            bandHeights[i] = rows.Extent(bands[i]);
        }

        List<PagePlacement> pages = new(pageCount);
        if (setup.Order == PageOrder.DownThenOver)
        {
            // "for j in colStrips: for i in rowBands: emit(i,j)"
            for (int j = 0; j < strips.Count; j++)
            {
                for (int i = 0; i < bands.Count; i++)
                {
                    pages.Add(Page(areaIndex, setup, columns, rows, strips, bands, stripWidths, bandHeights, i, j));
                }
            }
        }
        else
        {
            // "for i in rowBands: for j in colStrips: emit(i,j)"
            for (int i = 0; i < bands.Count; i++)
            {
                for (int j = 0; j < strips.Count; j++)
                {
                    pages.Add(Page(areaIndex, setup, columns, rows, strips, bands, stripWidths, bandHeights, i, j));
                }
            }
        }

        return pages;
    }

    /// <summary>One page: the §6.3 slice with its two title flags, placed by §6.5.</summary>
    private static PagePlacement Page(
        int areaIndex,
        ResolvedPageSetup setup,
        PaginationAxis columns,
        PaginationAxis rows,
        IReadOnlyList<PageBand> strips,
        IReadOnlyList<PageBand> bands,
        double[] stripWidths,
        double[] bandHeights,
        int i,
        int j)
    {
        PageBand strip = strips[j];
        PageBand band = bands[i];
        bool titleRows = rows.RepeatsTitles(band.First);
        bool titleCols = columns.RepeatsTitles(strip.First);

        var slice = new PageSlice(
            areaIndex,
            RowBand: i,
            ColStrip: j,
            R1: band.First,
            R2: band.Last,
            C1: strip.First,
            C2: strip.Last,
            titleRows,
            titleCols);

        return PageGeometry.Place(
            slice,
            setup,
            (titleCols ? columns.TitleExtent : 0.0) + stripWidths[j],
            (titleRows ? rows.TitleExtent : 0.0) + bandHeights[i]);
    }

    /// <summary>
    /// §6.3 step 4's report: the warning and the occurrence, once per column or row of the sheet
    /// (§6.6), whatever the page count.
    /// </summary>
    private static void Oversize(
        ReportBuilder report,
        HashSet<int> reported,
        int index,
        double extent,
        string code,
        string detail,
        ReportLocation location,
        string label)
    {
        if (!reported.Add(index))
        {
            return;
        }

        report.Warn(code, LayoutWarnings.Severity(code), [label, Points(extent)], location);
        report.Add(Features.F_LAY_Pagination, FeatureStatus.Approximated, location, detail);
    }

    /// <summary>A point value as W3003/W3004's <c>{pt}</c> hole prints it: invariant, no trailing zeros.</summary>
    private static string Points(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>A column's letters — W3003's <c>{col}</c>.</summary>
    private static string Letters(int column)
    {
        string a1 = new CellRef(1, column).ToA1();
        return a1[..^1];
    }

    /// <summary>A whole column of the area as a location — <c>C1:C40</c>; the shape <see cref="SheetGridBuilder"/> uses.</summary>
    private static ReportLocation ColumnAt(string sheet, CellRange area, int column) =>
        ReportLocation.ForCell(
            sheet,
            new CellRef(area.From.Row1, column).ToA1() + ":" + new CellRef(area.To.Row1, column).ToA1());

    /// <summary>A whole row of the area as a location — <c>A10:F10</c>.</summary>
    private static ReportLocation RowAt(string sheet, CellRange area, int row) =>
        ReportLocation.ForCell(
            sheet,
            new CellRef(row, area.From.Col1).ToA1() + ":" + new CellRef(row, area.To.Col1).ToA1());

    /// <summary>A rectangle as FS-09 §2's <c>ref</c> — <c>B7</c> for one cell, <c>A1:C30</c> otherwise.</summary>
    private static string Describe(CellRange range) => range.From == range.To
        ? range.From.ToA1()
        : range.From.ToA1() + ":" + range.To.ToA1();
}
