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
/// §5's resolution, or <see langword="null"/> for a sheet §4.3 never lays out (a dialog or macro
/// sheet, which reaches pagination only out of contract).
/// </param>
/// <param name="Regions">§4's answer — which rectangles, or none. Always none for a chartsheet.</param>
/// <param name="Titles">§6.1's titles; <see cref="PrintTitles.None"/> where the sheet prints nothing.</param>
/// <param name="Areas">One entry per printed rectangle, in order; empty when the sheet prints nothing.</param>
/// <param name="Chartsheet">
/// §4.3's one page for a chartsheet that prints one, or <see langword="null"/> — for every worksheet,
/// and for a chartsheet whose drawing holds no chart frame (OPEN-64). A chartsheet's page is not an
/// area's: it has no grid, no slice of rows and columns and no §6 pagination, so it is carried beside
/// <paramref name="Areas"/> rather than as one of them. Optional and last, so every worksheet call site
/// is unchanged.
/// </param>
internal sealed record SheetPages(
    Sheet Sheet,
    ResolvedPageSetup? Setup,
    SheetPrintRegions Regions,
    PrintTitles Titles,
    IReadOnlyList<AreaPages> Areas,
    ChartsheetPage? Chartsheet = null)
{
    /// <summary>The notes on pages of their own behind the others (§16.1), or <see langword="null"/> without any.</summary>
    internal NoteList? Notes { get; init; }

    /// <summary>
    /// The pages of every area, in emission order — range 0's pages, then range 1's (§6.4) — or a
    /// chartsheet's one page. The pages of <see cref="Notes"/> show no cell and are not among them.
    /// </summary>
    internal IEnumerable<PagePlacement> Pages =>
        Chartsheet is { } chartsheet ? [chartsheet.Placement] : Areas.SelectMany(static area => area.Pages);

    /// <summary>How many pages the sheet contributed: summed across its areas (§6.4) and its notes, or §4.3's one.</summary>
    internal int PageCount => Chartsheet is not null ? 1 : Areas.Sum(static area => area.Pages.Count) + (Notes?.Pages.Count ?? 0);

    /// <summary>FS-03 §13's <see cref="SheetPageMap"/> for this sheet — FS-09's <c>sheets[]</c> row.</summary>
    internal SheetPageMap Map => new(Sheet.Index, Sheet.Name, Regions.Printed || Chartsheet is not null || Notes is not null, PageCount);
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
/// per-column entries. Both are information and no more: Excel prints such a column and such a row the
/// same way (§6.6).
/// </para>
/// <para>
/// <b>Fit mode narrows the scale here, between the two passes.</b>
/// <see cref="PageSetupResolver"/> implements §5.3 step 1 only and leaves
/// <see cref="ResolvedPageSetup.ScalePercent"/> at 100 with the two targets non-null; steps 2–7 are
/// <see cref="FitScale"/>'s, run by <c>Fit</c> on every area's axes at once, because all areas of a
/// sheet print at one scale. It is the last thing that
/// reads <see cref="ResolvedPageSetup.FitToWidth"/>: what it returns satisfies the record's
/// invariant — the scale is final — so §6.3's budgets, §6.5's placement and the <c>s/100</c> on
/// every <see cref="PagePlacement"/> are one code path for both branches of §5.3. Two entries are
/// step 2–7's own and are raised there rather than here: <c>W3005</c> for the breaks this type
/// drops, and <c>W3014</c> with <c>F-LAY-fit</c>.
/// </para>
/// <para>
/// <b>Only fit mode makes a second pass, and it pays the cap as it goes.</b> A fixed-scale sheet
/// runs one loop — grid, axes, breaks, split, charge, emit, per area — because its scale is settled
/// before §6 starts. Fit mode cannot: the smallest scale any area asks for holds for all of them, so
/// <c>Measure</c> has to build every area's grid before <c>Fit</c> can choose. FS-12 §5 requires a
/// breaching area to allocate "nothing beyond its grid and its two axis passes — linear in
/// <em>the area's</em> extent, not in the product", so that pass would reopen FS-12 §2 T17 for a
/// print-area union — K rectangles, K grids, one refusal already certain after the first — if it
/// charged nothing. It charges <see cref="FitScale.PageFloor"/> per area instead, which no scale in
/// the range can go below, and the loop below commits only the remainder.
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
    /// <summary>The detail beside an <c>F-LAY-fit</c> occurrence for a target §5.3 step 7 could not reach.</summary>
    internal const string FitUnreachableDetail =
        "The fit-to-page target is not reachable at 10 percent, the smallest scale there is; the sheet is printed at "
        + "10 percent on more pages than the file asked for.";

    /// <summary>The detail where the titles of a fitted sheet leave no room beside them (§5.3, OPEN-65).</summary>
    internal const string TitlesFillThePageDetail =
        "The repeated columns or rows are as large as the page or larger, and the sheet is fitted to two or more "
        + "pages: how far Excel shrinks such a sheet is not known, and it often prints smaller there.";

    /// <summary>Paginates one sheet (FS-03 §4–§6).</summary>
    /// <param name="sheet">The sheet, as FS-10's selection handed it over.</param>
    /// <param name="definedNames">The workbook's defined names, for §4.1's area and §6.1's titles.</param>
    /// <param name="styles">The workbook's style table, for §4.2(b).</param>
    /// <param name="normalFace">The Normal style's resolved font, for §2.1 (see <see cref="SheetGridBuilder.Build"/>).</param>
    /// <param name="normalSizePt">The Normal font record's size, in points.</param>
    /// <param name="report">The accumulator, written to at each decision.</param>
    /// <param name="pageBudget">
    /// FS-12 §5's page budget for the run (<c>RENDLIO_MAX_PAGES</c>), charged with each area's page
    /// count before that area's pages are built. One instance per workbook, because the cap is a
    /// workbook total — <see cref="LayoutEngine"/> creates it once per <see cref="ILayoutEngine.Layout"/>. The
    /// cells of those pages (<c>RENDLIO_MAX_CELLS</c>) are charged to it as well.
    /// </param>
    /// <param name="gridBudget">
    /// FS-12 §5's grid budget for the run (<c>RENDLIO_MAX_GRID_ENTRIES</c>), charged with the rows and
    /// columns of every area's grid before the sheet's first grid is built. One instance per workbook,
    /// on the same terms.
    /// </param>
    /// <param name="autoHeightCells">
    /// FS-03 §3.2's per-cell measurement (<see cref="AutoHeightCells"/>), applied to every grid this
    /// method builds before an axis is cut from it — so §5.3's fit search and §6.3's split are both
    /// charged the grown row heights. <see cref="NoAutoHeightCells.Instance"/> for a caller with no
    /// §8 pass to measure through, which grows nothing.
    /// </param>
    /// <param name="printRanges">
    /// FS-10 §2's <c>--range</c> for the whole run, already parsed. The entries naming
    /// <paramref name="sheet"/> replace its <c>_xlnm.Print_Area</c> (FS-03 §4.1); entries naming any
    /// other sheet are ignored here and applied when that sheet is paginated.
    /// <see langword="null"/> — the default — is a run that passed no <c>--range</c>, which is what
    /// every caller outside <see cref="LayoutEngine"/> is.
    /// </param>
    /// <param name="defaultPaper">
    /// FS-10 §2's <c>--default-paper</c>, for a sheet that names no paper (FS-03 §5.1).
    /// </param>
    /// <param name="reach">§4.2(f): how far the texts of the sheet run; <see langword="null"/> for a caller with no fonts.</param>
    /// <param name="noteText">§16.1: what divides the notes at the end into lines; <see langword="null"/> likewise.</param>
    /// <returns>The sheet's pages, or a result with no areas for a sheet that prints nothing.</returns>
    /// <exception cref="ArgumentNullException">Any non-optional reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitException">
    /// The print areas' grids pass FS-12 §5's grid cap — W8114, thrown before any grid of this sheet
    /// exists — or the workbook's page count passes its page cap — W8113, thrown before any page of the
    /// breaching area exists — or those pages have more cells than its cell cap allows — W8108, at the same
    /// moment. All <c>resource-limit</c>, exit 4.
    /// </exception>
    internal static SheetPages Paginate(
        Sheet sheet,
        IReadOnlyList<DefinedName> definedNames,
        StyleTable styles,
        ResolvedFont normalFace,
        double normalSizePt,
        ReportBuilder report,
        PageBudget pageBudget,
        GridBudget gridBudget,
        IAutoHeightCells autoHeightCells,
        IReadOnlyList<NameArea>? printRanges = null,
        DefaultPaper defaultPaper = DefaultPaper.Letter,
        ITextReach? reach = null,
        NoteText? noteText = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(definedNames);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(normalFace);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(pageBudget);
        ArgumentNullException.ThrowIfNull(gridBudget);
        ArgumentNullException.ThrowIfNull(autoHeightCells);

        // §4.3: a chartsheet is one page of its own, decided by Chartsheets — no print region, no grid,
        // no §6 pagination. Its page setup is resolved first and whatever becomes of the page, as a
        // worksheet's is resolved whether or not it prints (§5 owns the chartsheet arm of that
        // resolution: CT_CsPageSetup's attributes, and landscape where no pageSetup is stated). The
        // page is charged to FS-12 §5's page budget like any other, because the cap is a total of the
        // document's pages.
        if (sheet.Kind == SheetKind.Chartsheet)
        {
            ResolvedPageSetup chartSetup = PageSetupResolver.Resolve(sheet, report, defaultPaper);
            ChartsheetPage? page = Chartsheets.Decide(sheet, chartSetup, report);
            if (page is not null)
            {
                pageBudget.Commit(1);
            }

            return new SheetPages(sheet, chartSetup, SheetPrintRegions.None, PrintTitles.None, [], page);
        }

        // A dialog or macro sheet reaches this only out of contract — §4.3's default selection is
        // visible worksheets and chartsheets, and FS-01 §4.9 renders neither kind — and contributes
        // zero pages and no entry of this module's: FS-01 §4.9 owns its flag. Its page setup is not
        // resolved either: §5's occurrences would describe pages that do not exist.
        if (sheet.Kind != SheetKind.Worksheet)
        {
            return new SheetPages(sheet, null, SheetPrintRegions.None, PrintTitles.None, []);
        }

        ResolvedPageSetup setup = PageSetupResolver.Resolve(sheet, report, defaultPaper);

        // §3.2, bound to this sheet. It has to run on every grid this method makes — the fixed-scale
        // branch's and the measuring pass's — because §5.3's search and §6.3's split are both charged
        // row heights, and a grown row is taller than the one §3.1 handed over. §5.5's resolved @errors
        // reaches it because an error cell's display is what §8.5 divides. The print range asks it for the
        // rows whose last text reaches by their height, before there is any grid of an area: each row is
        // fitted once, whoever asks first.
        ErrorDisplay errors = setup.Errors;
        var heights = new Lazy<RowAutoHeight>(() => new RowAutoHeight(
            sheet, styles, autoHeightCells, errors, PrintedGrid.For(normalFace, normalSizePt), report));
        var corner = new Lazy<SheetGrid>(() => SheetGridBuilder.Build(
            sheet, new CellRange(new CellRef(1, 1), new CellRef(1, 1)), normalFace, normalSizePt, new ReportBuilder(report.Messages)));
        SheetPrintRegions regions = PrintRegions.For(
            sheet,
            definedNames,
            styles,

            // §4.2(e). Constructed unconditionally and cheap to construct: it measures nothing and
            // builds no metrics for a sheet that anchors no frame (DrawingAnchorBounds' own
            // remarks). The Normal face it closes over is the same one §2.1's MDW is taken from
            // below, which is what makes the rectangle a frame covers agree with the columns the
            // grid will then be built from.
            new DrawingAnchorBounds(normalFace, normalSizePt),
            report,
            printRanges,
            reach,
            PageGeometry.WidestColumnPt(setup),
            printsNotes: noteText is not null && PrintedNotes.AtEnd(sheet).Any(),
            fittedPt: row => heights.Value.HeightPt(row, corner.Value));
        if (!regions.Printed)
        {
            return new SheetPages(sheet, setup, regions, PrintTitles.None, []) { Notes = NotePages() };
        }

        // §7: the row numbers and column letters take their room on every page, so all of §5.3 and §6 is about the rest.
        var headings = PrintHeadings.For(setup, regions, normalFace, normalSizePt);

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

        // §5.3 step 3: in fit mode the manual breaks of an axis count only where that axis is left free, as in
        // "one page wide, as many tall as it takes". FitToWidth is non-null exactly in fit mode
        // (ResolvedPageSetup's invariant), so this is the flag and nothing is re-read from the carrier.
        bool fitMode = setup.FitToWidth is not null;
        IReadOnlyList<PageBreak> rowBreaks = IsFree(setup.FitToHeight) ? sheet.Print?.RowBreaks ?? [] : [];
        IReadOnlyList<PageBreak> columnBreaks = IsFree(setup.FitToWidth) ? sheet.Print?.ColumnBreaks ?? [] : [];

        // Made above, or here before the first grid is built.
        RowAutoHeight autoHeight = heights.Value;

        // §6.4: whether the pages behind the last one that holds something are left out. Not where the file asks for
        // the pages itself: by a print area, by print titles, or by a number of pages on both axes; nor where it asks for
        // its notes at the end, whether it has any or not (measured).
        bool trims = regions.Ends.Count > 0
            && titles is { Rows: null, Columns: null }
            && PrintedNotes.Mode(sheet) != NotePrinting.AtEnd
            && (IsFree(setup.FitToWidth) || IsFree(setup.FitToHeight));

        double printableWidth = PageGeometry.BudgetWidthPt(setup);
        double printableHeight = PageGeometry.BudgetHeightPt(setup);
        var reportedColumns = new HashSet<int>();
        var reportedRows = new HashSet<int>();
        var sheetLocation = ReportLocation.ForSheet(sheet.Name);

        // §5.3 steps 2–7, and only where the sheet is in fit mode. The search reads every area's
        // axes at once (all areas print at the smallest scale any of them asks for), so it needs a
        // measuring pass of its own that the fixed-scale branch — whose scale is already final — has
        // no reason to make: that branch drops straight into the loop below and paginates exactly as
        // it did before this section existed, one grid at a time, each charged as it is cut.
        SheetGrid[]? measured = null;
        PaginationAxis[]? measuredColumns = null;
        PaginationAxis[]? measuredRows = null;
        long[]? floors = null;
        if (fitMode)
        {
            (measured, measuredColumns, measuredRows, floors) = Measure(
                sheet, titles, regions, normalFace, normalSizePt, printableWidth, printableHeight, trims, headings, report, pageBudget, autoHeight);
            (FitTitles titleColumns, FitTitles titleRows) = CountedTitles(sheet, titles, setup, normalFace, normalSizePt, autoHeight, gridBudget, report);
            setup = Fit(
                sheet, setup, measuredColumns, measuredRows, printableWidth, printableHeight, headings, titleColumns, titleRows, report, sheetLocation);
        }

        int? numbersPx = headings?.WidthPx(setup.ScalePercent);
        int? lettersPx = headings?.HeightPx(setup.ScalePercent);

        List<AreaPages> areas = new(regions.Areas.Count);
        var beside = new Lazy<SheetColumnWidths>(() => new SheetColumnWidths(sheet, PrintedGrid.For(normalFace, normalSizePt)));
        Lazy<ExtentsBeside>? columnsBeside = null;
        var rowsBeside = new Lazy<ExtentsBeside>(() => ExtentsBeside.Rows(sheet, PrintedGrid.For(normalFace, normalSizePt), setup.ScalePercent));
        for (int index = 0; index < regions.Areas.Count; index++)
        {
            CellRange area = regions.Areas[index];

            // Built here for a fixed-scale sheet, and handed over by the measuring pass for a
            // fit-mode one — where rebuilding it would be the same grid from the same inputs.
            CellRange gridRange = GridRange(area, titles);
            SheetGrid fullSize = measured?[index]
                ?? autoHeight.Grow(
                    SheetGridBuilder.Build(sheet, gridRange, normalFace, normalSizePt, report),
                    gridRange);
            double widestColumn = PageGeometry.Beside(PageGeometry.PrintableWidthPt(setup), numbersPx) / (setup.ScalePercent / 100.0);
            SheetGrid placed = (fullSize with
            {
                WidthBeside = column => beside.Value.At(column).WidthPt,
                BaselineOf = row => autoHeight.BaselinePt(row, fullSize),
            }).AtScale(setup.ScalePercent, PageGeometry.WidestColumnPt(setup, headings));
            columnsBeside ??= new Lazy<ExtentsBeside>(() => ExtentsBeside.Columns(placed.WidthBeside!));
            SheetGrid grid = placed with
            {
                ColumnsBeside = (first, last) => columnsBeside.Value.SumPt(first, last),
                RowsBeside = (first, last) => rowsBeside.Value.SumPt(first, last),
                Shown = new ShownColumns(column => CellContentLayout.ColumnWidth(placed, column)),
            };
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

            // §6.6. The walk names every column and row that has a page of its own because it is too large for the
            // room there; beside repeated titles that is not yet larger than the page.
            double highestRow = PageGeometry.Beside(PageGeometry.PrintableHeightPt(setup), lettersPx) / (setup.ScalePercent / 100.0);
            IReadOnlyList<PageBand> strips = columns.Split(
                PageGeometry.Beside(printableWidth, numbersPx),
                setup.ScalePercent,
                columnBreaksAfter,
                (column, _) =>
                {
                    double width = PrintedGrid.AtScale(fullSize.Cols[column - fullSize.Cols[0].Index].WidthPt, setup.ScalePercent);
                    if (width > widestColumn + LayoutConstants.Eps && reportedColumns.Add(column))
                    {
                        Oversize(report, LayoutWarnings.ColumnExceedsPrintableWidth, Letters(column), width, ColumnAt(sheet.Name, area, column));
                    }
                });

            // §6.7: a pivot table ends its pages on a fitted sheet too, whatever the number of pages.
            IReadOnlyList<PageBand> bands = rows.Split(
                PageGeometry.Beside(printableHeight, lettersPx),
                setup.ScalePercent,
                rowBreaksAfter,
                (row, height) =>
                {
                    if (height > highestRow + LayoutConstants.Eps && reportedRows.Add(row))
                    {
                        Oversize(
                            report,
                            LayoutWarnings.RowExceedsPrintableHeight,
                            row.ToString(CultureInfo.InvariantCulture),
                            height,
                            RowAt(sheet.Name, area, row));
                    }
                },
                new PivotBreaks(sheet, area.To.Row1),
                row => report.Add(Features.F_LAY_Breaks, FeatureStatus.Rendered, RowAt(sheet.Name, area, row)));

            // FS-12 §5's page cap, charged here and not per emitted page: the count is known the
            // moment both axes are cut, and charging it before Emit is what keeps a breaching area
            // from allocating the pages it is refused for. A fit-mode sheet has already committed
            // this area's floor while measuring it, so there only the remainder is owed — never
            // negative, FitScale.PageFloor being a lower bound at every scale in the range. Nothing
            // of the area is recorded past this point either — a `rendered` F-LAY-pagination
            // occurrence for pages that never existed would be the report claiming work the run did
            // not do.
            var place = ReportLocation.ForCell(sheet.Name, Describe(area));
            long pageCount = trims
                ? 1 + LastPage(regions.Ends, columns, rows, strips, bands, setup.Order)
                : PageBudget.Pages(strips.Count, bands.Count);
            pageBudget.Commit(pageCount - (floors?[index] ?? 0L), place);

            // And the cells of those pages, on the same terms: a file can ask for few pages and for many
            // million cells on them (FS-12 §2 T9).
            pageBudget.CommitCells(PageBudget.Cells(columns.OnPages(strips), rows.OnPages(bands)), place);

            report.Add(Features.F_LAY_Pagination, FeatureStatus.Rendered, place);
            areas.Add(new AreaPages(
                index,
                area,
                grid,
                columns,
                rows,
                strips,
                bands,
                Emit(index, setup, columns, rows, strips, bands, (int)pageCount, headings, sheet.RightToLeft)));
        }

        // §6.4 and §6.5 are decided per sheet: the order is the sheet's attribute, and centering is
        // recorded only where the sheet asked for it — a sheet anchored top-left has made no
        // centering decision to record.
        report.Add(Features.F_LAY_PageOrder, FeatureStatus.Rendered, sheetLocation);
        if (setup.HCenter || setup.VCenter)
        {
            report.Add(Features.F_LAY_Centering, FeatureStatus.Rendered, sheetLocation);
        }

        return new SheetPages(sheet, setup, regions, titles, areas) { Notes = NotePages() };

        // §16.1: behind all pages of the sheet, at the scale those have.
        NoteList? NotePages() => noteText is null
            ? null
            : NoteList.Plan(sheet, setup, regions, noteText, styles.HasFontOfNewWorkbook, pageBudget);
    }

    /// <summary>
    /// §6.3 step 1 for every print area of a fit-mode sheet — the grids and axes §5.3's search needs
    /// before it can choose a scale — with each area charged against FS-12 §5's cap as it is measured.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="titles">§6.1's titles.</param>
    /// <param name="regions">§4's rectangles, in §4.1's order.</param>
    /// <param name="normalFace">The Normal style's resolved font (§2.1).</param>
    /// <param name="normalSizePt">The Normal font record's size, in points.</param>
    /// <param name="printableWidth">§5.4's printable width at scale 1, in points.</param>
    /// <param name="printableHeight">§5.4's printable height at scale 1, in points.</param>
    /// <param name="report">The accumulator.</param>
    /// <param name="pageBudget">FS-12 §5's page budget, charged one area at a time.</param>
    /// <param name="autoHeight">§3.2, applied to each grid before its axes are cut.</param>
    /// <param name="trims">Whether the last pages are left out where they hold nothing (§6.4): then one page is all that is certain.</param>
    /// <param name="headings">The printed row numbers and column letters, or <see langword="null"/>.</param>
    /// <returns>Each area's grid, its two axes, and the floor already committed for it.</returns>
    /// <exception cref="ResourceLimitException">
    /// The floors alone pass FS-12 §5's cap: W8113, exit 4, raised on the area that breached and
    /// before the next area's grid exists.
    /// </exception>
    /// <remarks>
    /// <b>The charge is what makes this pass safe to make at all.</b> FS-12 §5 requires a breaching
    /// area to allocate "nothing beyond its grid and its two axis passes — linear in <em>the area's</em>
    /// extent, not in the product", and a measuring pass that built every grid before the first
    /// <see cref="PageBudget.Commit"/> would make a union of K full-sheet rectangles (FS-12 §2 T17)
    /// cost K grids to reach a refusal that was certain after the first. The exact count is not
    /// available here — that is the whole reason the pass exists — but <see cref="FitScale.PageFloor"/>
    /// is, and it is enough to refuse T17 on area 0. The pagination loop commits the remainder.
    /// </remarks>
    private static (SheetGrid[] Grids, PaginationAxis[] Columns, PaginationAxis[] Rows, long[] Floors) Measure(
        Sheet sheet,
        PrintTitles titles,
        SheetPrintRegions regions,
        ResolvedFont normalFace,
        double normalSizePt,
        double printableWidth,
        double printableHeight,
        bool trims,
        PrintHeadings? headings,
        ReportBuilder report,
        PageBudget pageBudget,
        RowAutoHeight autoHeight)
    {
        var grids = new SheetGrid[regions.Areas.Count];
        var columns = new PaginationAxis[regions.Areas.Count];
        var rows = new PaginationAxis[regions.Areas.Count];
        long[] floors = new long[regions.Areas.Count];

        for (int index = 0; index < regions.Areas.Count; index++)
        {
            CellRange area = regions.Areas[index];
            CellRange gridRange = GridRange(area, titles);
            grids[index] = autoHeight.Grow(
                SheetGridBuilder.Build(sheet, gridRange, normalFace, normalSizePt, report),
                gridRange);
            columns[index] = PaginationAxis.Columns(grids[index], area, titles.Columns);
            rows[index] = PaginationAxis.Rows(grids[index], area, titles.Rows);

            floors[index] = trims ? 1L : FitScale.PageFloor(columns[index], printableWidth, rows[index], printableHeight, headings);
            pageBudget.Commit(floors[index], ReportLocation.ForCell(sheet.Name, Describe(area)));
        }

        return (grids, columns, rows, floors);
    }

    /// <summary>The titles of a fitted sheet, from the sheet itself: they count for the scale wherever they stand.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="titles">§6.1's titles.</param>
    /// <param name="setup">§5's resolution; an axis without a target asks for nothing.</param>
    /// <param name="normalFace">The Normal style's resolved font (§2.1).</param>
    /// <param name="normalSizePt">The Normal font record's size, in points.</param>
    /// <param name="autoHeight">§3.2, for the rows.</param>
    /// <param name="gridBudget">FS-12 §5's grid budget, charged with the rows that are measured here.</param>
    /// <param name="report">The accumulator, read for its messages: no title is recorded for having been measured.</param>
    /// <returns>The columns and the rows.</returns>
    private static (FitTitles Columns, FitTitles Rows) CountedTitles(
        Sheet sheet,
        PrintTitles titles,
        ResolvedPageSetup setup,
        ResolvedFont normalFace,
        double normalSizePt,
        RowAutoHeight autoHeight,
        GridBudget gridBudget,
        ReportBuilder report)
    {
        FitTitles columns = FitTitles.None;
        FitTitles rows = FitTitles.None;
        if (titles.Columns is { } across && !IsFree(setup.FitToWidth))
        {
            var widths = new SheetColumnWidths(sheet, PrintedGrid.For(normalFace, normalSizePt));
            columns = new FitTitles(across.Last, Enumerable.Range(across.First, across.Count).Select(column => (widths.At(column).WidthPt, 1L)));
        }

        if (titles.Rows is { } down && !IsFree(setup.FitToHeight))
        {
            // The rows behind the last one that the file lists are all alike: one of them stands for the rest.
            int listed = sheet.Rows.Count == 0 ? 0 : sheet.Rows[sheet.Rows.Count - 1].Index1;
            int last = Math.Min(down.Last, Math.Max(down.First, listed + 1));
            var range = new CellRange(new CellRef(down.First, 1), new CellRef(last, 1));
            gridBudget.Commit(GridBudget.Entries(range));
            SheetGrid grid = autoHeight.Grow(
                SheetGridBuilder.Build(sheet, range, normalFace, normalSizePt, new ReportBuilder(report.Messages)), range, records: false);
            rows = new FitTitles(down.Last, grid.Rows.Select(row => (row.HeightPt, row.Index == last ? 1L + down.Last - last : 1L)));
        }

        return (columns, rows);
    }

    /// <summary>
    /// FS-03 §5.3 steps 2–7 for one fit-mode sheet: the two report entries the steps owe, and the
    /// setup narrowed to the scale the search settled on.
    /// </summary>
    /// <param name="sheet">The sheet, for step 3's question — did the file state a manual break?</param>
    /// <param name="setup">§5's resolution, with <c>ScalePercent</c> still at the search's ceiling.</param>
    /// <param name="columns">Every area's column axis, in §4.1's order.</param>
    /// <param name="rows">Every area's row axis, parallel to <paramref name="columns"/>.</param>
    /// <param name="printableWidth">§5.4's printable width at scale 1, in points.</param>
    /// <param name="printableHeight">§5.4's printable height at scale 1, in points.</param>
    /// <param name="headings">The printed row numbers and column letters, or <see langword="null"/>.</param>
    /// <param name="titleColumns">The repeated columns, as the search counts them.</param>
    /// <param name="titleRows">The repeated rows, on the same terms.</param>
    /// <param name="report">The accumulator.</param>
    /// <param name="location">The sheet, which is the scope of both entries.</param>
    /// <returns>The same setup with <see cref="ResolvedPageSetup.ScalePercent"/> final.</returns>
    private static ResolvedPageSetup Fit(
        Sheet sheet,
        ResolvedPageSetup setup,
        IReadOnlyList<PaginationAxis> columns,
        IReadOnlyList<PaginationAxis> rows,
        double printableWidth,
        double printableHeight,
        PrintHeadings? headings,
        FitTitles titleColumns,
        FitTitles titleRows,
        ReportBuilder report,
        ReportLocation location)
    {
        // Step 3, "W3005 info if any existed": the breaks of an axis with a target were dropped from the
        // two lists the pagination loop reads, and this is the entry that says so, raised at that decision
        // (FS-00 §3 R2) and once for the sheet. "Manual page break" is §6.2's own term — @man="1",
        // never a cached auto-break — and position is not asked about, because no break of such an axis
        // is honoured wherever it sits, so there is no edge for one to be a no-op at.
        if (sheet.Print is { } print
            && ((!IsFree(setup.FitToHeight) && StatesAManualBreak(print.RowBreaks))
                || (!IsFree(setup.FitToWidth) && StatesAManualBreak(print.ColumnBreaks))))
        {
            report.Warn(
                LayoutWarnings.ManualBreaksIgnoredInFitMode,
                LayoutWarnings.Severity(LayoutWarnings.ManualBreaksIgnoredInFitMode),
                [],
                location);
        }

        // Steps 2 and 4–7. Both targets are non-null in fit mode, which is the branch this is on.
        FitScaleResult fit = FitScale.Resolve(
            columns,
            printableWidth,
            setup.FitToWidth!.Value,
            rows,
            printableHeight,
            setup.FitToHeight!.Value,
            headings,
            titleColumns,
            titleRows);

        if (fit is { TargetMet: true, TitlesFillThePage: true })
        {
            report.Add(Features.F_LAY_Fit, FeatureStatus.Approximated, location, TitlesFillThePageDetail);
        }
        else if (fit.TargetMet)
        {
            report.Add(Features.F_LAY_Fit, FeatureStatus.Rendered, location);
        }
        else
        {
            // Step 7. W3014's four holes are the two targets the file asked for and the two counts
            // the sheet is emitted with — which FitScale re-took at the scale it proceeds at, so
            // the message describes the document rather than a scale nobody printed.
            report.Warn(
                LayoutWarnings.FitTargetUnreachable,
                LayoutWarnings.Severity(LayoutWarnings.FitTargetUnreachable),
                [setup.FitToWidth.Value, setup.FitToHeight.Value, fit.ColStrips, fit.RowBands],
                location);

            // Approximated, not unsupported: the sheet is rendered whole, and what deviates is the
            // page count (FS-09 §3) — the reading §5.3 step 1's own clamp already takes for W3002.
            report.Add(Features.F_LAY_Fit, FeatureStatus.Approximated, location, FitUnreachableDetail);
        }

        return setup with { ScalePercent = fit.ScalePercent };
    }

    /// <summary>Whether §5.3 leaves an axis free: the sheet is not in fit mode, or states 0 pages for this axis.</summary>
    /// <param name="target">The axis' target, or <see langword="null"/> outside fit mode.</param>
    private static bool IsFree(int? target) => target is null or FitScale.Unconstrained;

    /// <summary>
    /// Whether one axis states a break that its fit target is what stops from being honoured — step 3's
    /// "if any existed".
    /// </summary>
    /// <remarks>
    /// <c>@man="1"</c> is §6.2's definition of manual, and a <c>brk</c> with no <c>@id</c> states no
    /// position, so the open row <see cref="ManualBreaks"/> records drops it whatever the mode:
    /// attributing that one to fit mode would name the wrong rule, so the two conditions here are
    /// exactly <see cref="ManualBreaks.After"/>'s first two. Position is deliberately <em>not</em> asked
    /// about, and that is the one difference: §6.2's "breaks at or outside the print range edges are
    /// no-ops" is a fact about one area's edges, while this is a per-sheet entry raised before any
    /// area is paginated.
    /// </remarks>
    private static bool StatesAManualBreak(IReadOnlyList<PageBreak> breaks) =>
        breaks.Any(static brk => brk is { Manual: true, Id: not null });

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

    /// <summary>§6.4: the last page, counted from 0 in the order they print, that anything stands on.</summary>
    /// <param name="ends">Where everything on the sheet ends.</param>
    /// <param name="columns">The area's column axis.</param>
    /// <param name="rows">Its row axis.</param>
    /// <param name="strips">The strips of the area.</param>
    /// <param name="bands">Its bands.</param>
    /// <param name="order">The page order.</param>
    /// <returns>The position; 0 where nothing prints at all.</returns>
    /// <remarks>
    /// Nothing reaches a later page than the one its last cell stands on, in either order. Only what ends exactly in
    /// the corner where four pages meet does not reach the fourth.
    /// </remarks>
    private static long LastPage(
        IReadOnlyList<RegionEnd> ends,
        PaginationAxis columns,
        PaginationAxis rows,
        IReadOnlyList<PageBand> strips,
        IReadOnlyList<PageBand> bands,
        PageOrder order)
    {
        long last = 0;
        foreach (RegionEnd end in ends)
        {
            int strip = PageOf(strips, end.Column);
            int band = PageOf(bands, end.Row);
            if (end.AtCorner && strip > 0 && band > 0 && Begins(columns, strips[strip], end.Column) && Begins(rows, bands[band], end.Row))
            {
                last = Math.Max(last, Math.Max(Position(strip - 1, band), Position(strip, band - 1)));
            }
            else
            {
                last = Math.Max(last, Position(strip, band));
            }
        }

        return last;

        long Position(int strip, int band) => order == PageOrder.DownThenOver
            ? ((long)strip * bands.Count) + band
            : ((long)band * strips.Count) + strip;
    }

    // The bands lie one behind the other from the area's first entry to its last.
    private static int PageOf(IReadOnlyList<PageBand> bands, int index)
    {
        int low = 0;
        int high = bands.Count - 1;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (bands[middle].Last < index)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Whether an entry is the first of its page that has any extent.</summary>
    private static bool Begins(PaginationAxis axis, PageBand band, int index) =>
        index <= band.First || axis.Extent(new PageBand(band.First, index - 1)) <= 0.0;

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
        int pageCount,
        PrintHeadings? headings,
        bool rightToLeft)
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
            for (int j = 0; j < strips.Count && pages.Count < pageCount; j++)
            {
                for (int i = 0; i < bands.Count && pages.Count < pageCount; i++)
                {
                    pages.Add(Page(areaIndex, setup, columns, rows, strips, bands, stripWidths, bandHeights, i, j, headings, rightToLeft));
                }
            }
        }
        else
        {
            // "for i in rowBands: for j in colStrips: emit(i,j)"
            for (int i = 0; i < bands.Count && pages.Count < pageCount; i++)
            {
                for (int j = 0; j < strips.Count && pages.Count < pageCount; j++)
                {
                    pages.Add(Page(areaIndex, setup, columns, rows, strips, bands, stripWidths, bandHeights, i, j, headings, rightToLeft));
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
        int j,
        PrintHeadings? headings,
        bool rightToLeft)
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
            (titleRows ? rows.TitleExtent : 0.0) + bandHeights[i],
            headings,
            rightToLeft);
    }

    /// <summary>§6.6: a column or a row larger than the page. Excel prints it the same way, so nothing is approximated.</summary>
    private static void Oversize(ReportBuilder report, string code, string label, double extentPt, ReportLocation location) =>
        report.Warn(code, LayoutWarnings.Severity(code), [label, Points(extentPt)], location);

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
