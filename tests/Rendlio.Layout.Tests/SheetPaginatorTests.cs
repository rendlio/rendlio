using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §6 composed over §4 and §5 for one sheet: the pages an area becomes, their order, their
/// titles, and what the pass reports — over sheets built by hand so each case turns on one rule.
/// </summary>
public sealed class SheetPaginatorTests
{
    /// <summary>Letter portrait with the Normal margins, which is what a sheet stating nothing resolves to: 511.2 × 684 pt of body.</summary>
    private const double LetterBodyWidth = 612.0 - 100.8;

    private static ResolvedFont Face => GridFonts.Font(requested: "Calibri", used: "Carlito");

    [Fact]
    public void A_chartsheet_with_no_chart_frame_resolves_its_setup_and_prints_no_page()
    {
        // FS-03 §4.3 and OPEN-64: a chartsheet whose drawing holds no chart frame — a package desktop
        // Excel refuses — prints no page. Its setup still resolves, as a worksheet's does whether or
        // not it prints, and with no pageSetup element it is landscape (§5.2's measured chartsheet
        // arm). §5.3 has no input on a chartsheet, so no F-LAY-scale is recorded; the one
        // F-LAY-chartsheet occurrence is `unsupported`, located on the sheet.
        ReportBuilder builder = LayoutReport.Builder();

        SheetPages pages = Paginate(Of(kind: SheetKind.Chartsheet, name: "Chart"), [], builder);

        pages.Setup.ShouldNotBeNull().Landscape.ShouldBeTrue();
        pages.Chartsheet.ShouldBeNull();
        pages.Areas.ShouldBeEmpty();
        pages.PageCount.ShouldBe(0);
        pages.Map.ShouldBe(new SheetPageMap(0, "Chart", Printed: false, PageCount: 0));

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForSheet("Chart")]);
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Rendered).ShouldBeNull();
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Scale);
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_worksheet_with_nothing_to_print_resolves_its_setup_and_stops_at_W3021()
    {
        ReportBuilder builder = LayoutReport.Builder();

        SheetPages pages = Paginate(Of([PlainRow(3, Blank("C3", 0))]), [], builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        pages.Setup.ShouldNotBeNull();
        pages.Areas.ShouldBeEmpty();
        pages.Map.Printed.ShouldBeFalse();
        pages.Map.PageCount.ShouldBe(0);
        report.Warnings.Select(static warning => warning.Code).ShouldBe([LayoutWarnings.SheetHasNoPrintableContent]);

        // §6 decided nothing: no titles, no order, no centering, no pagination entry.
        foreach (string id in (string[])[Features.F_LAY_Titles, Features.F_LAY_PageOrder, Features.F_LAY_Centering, Features.F_LAY_Pagination, Features.F_LAY_Breaks])
        {
            report.Features.ShouldNotContain(entry => entry.Id == id, id);
        }
    }

    [Fact]
    public void A_whole_column_area_that_intersects_away_reaches_section_6_as_a_printing_source_with_no_rectangles()
    {
        // §4.1's whole-axis rule produces a state §6 could not previously be handed: a
        // region whose Source is PrintArea and whose Areas are empty. Before the rule, an explicit
        // area always yielded at least one rectangle — SheetPrintRegions.Printed's own remarks argue
        // from "every rectangle covers at least one cell" — so `Source == PrintArea` implied pages.
        // PrintRegionsTests owns what §4.1 decides here; this owns that §6 survives being told it,
        // which is the half a direct PrintRegions call cannot see.
        ReportBuilder builder = LayoutReport.Builder();
        DefinedName[] names =
        [
            new(
                DefinedName.PrintArea,
                0,
                "Sheet1!$A:$H",
                [new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 8)))]),
        ];

        var grids = new GridBudget(long.MaxValue);
        SheetPages pages = SheetPaginator.Paginate(
            Of(),
            names,
            Styles([Xf()]),
            Face,
            11.0,
            builder,
            LayoutReport.Budget(),
            grids,
            NoAutoHeightCells.Instance);

        pages.Setup.ShouldNotBeNull();
        pages.Areas.ShouldBeEmpty();
        pages.PageCount.ShouldBe(0);
        pages.Map.ShouldBe(new SheetPageMap(0, "Sheet1", Printed: false, PageCount: 0));

        // The new state itself, named: §4 says it decided under §4.1 and still left nothing to
        // paginate. An implementation that fell back to §4.2 instead would answer UsedRange here.
        pages.Regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        pages.Regions.Areas.ShouldBeEmpty();
        pages.Regions.Printed.ShouldBeFalse();

        // Not one grid entry charged: §6 returns before the sheet's grid sum is committed, so the
        // 1 048 576-row rectangle the clip removed is never paid for either.
        grids.Committed.ShouldBe(0);

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Warnings.Select(static warning => warning.Code).ShouldBe([LayoutWarnings.SheetHasNoPrintableContent]);
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForSheet("Sheet1")]);

        // §6 decided nothing, exactly as it does for §4.2's own empty answer above.
        foreach (string id in (string[])[Features.F_LAY_Titles, Features.F_LAY_PageOrder, Features.F_LAY_Centering, Features.F_LAY_Pagination, Features.F_LAY_Breaks])
        {
            report.Features.ShouldNotContain(entry => entry.Id == id, id);
        }
    }

    [Fact]
    public void The_same_bare_sheet_under_a_rectangle_still_pages_out_blank()
    {
        // The control for the case above, and §4.1's "not trimmed" bullet at the same time: the
        // sheet is identical and only the reference's SHAPE differs, so the zero pages above are
        // the whole-axis rule's doing and not the bare sheet's. A rectangle names its own rows, so
        // they are the producer's words and print — blank.
        ReportBuilder builder = LayoutReport.Builder();
        DefinedName[] names =
        [
            new(DefinedName.PrintArea, 0, "Sheet1!$A$1:$F$40", [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "F40"))]),
        ];

        SheetPages pages = Paginate(Of(), names, builder);

        pages.Map.Printed.ShouldBeTrue();
        pages.PageCount.ShouldBeGreaterThan(0);
        pages.Regions.Areas.ShouldBe([Range("A1", "F40")]);
        LayoutReport.Seal(builder).Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldBeEmpty();
    }

    [Fact]
    public void One_default_cell_is_one_page_of_one_strip_and_one_band()
    {
        ReportBuilder builder = LayoutReport.Builder();

        SheetPages pages = Paginate(Of([PlainRow(1, TestSheets.Text("A1", "x"))]), [], builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        AreaPages area = pages.Areas.ShouldHaveSingleItem();
        area.AreaIndex.ShouldBe(0);
        area.Area.ShouldBe(Range("A1", "A1"));
        area.ColStrips.ShouldBe([new PageBand(1, 1)]);
        area.RowBands.ShouldBe([new PageBand(1, 1)]);
        PagePlacement page = area.Pages.ShouldHaveSingleItem();
        page.Slice.ShouldBe(new PageSlice(0, 0, 0, 1, 1, 1, 1, false, false));
        page.BlockWidthPt.ShouldBe(OnPaper.DefaultColumnPt);
        page.BlockHeightPt.ShouldBe(OnPaper.LinePt, tolerance: 1e-9);
        page.OriginXPt.ShouldBe(50.4 + OnPaper.InsetPt);
        page.OriginYPt.ShouldBe(54.0 + OnPaper.InsetPt);
        pages.Map.ShouldBe(new SheetPageMap(0, "Sheet1", Printed: true, PageCount: 1));

        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForCell("Sheet1", "A1")]);
        report.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered)!.Count.ShouldBe(1);
        report.Features.ShouldNotContain(entry => entry.Id == Features.F_LAY_Centering);
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Pages_of_the_first_range_all_precede_the_pages_of_the_second_in_the_order_the_name_lists_them()
    {
        // §6.4: "Multiple print-area ranges: all pages of range 1 (in the sheet's page order), then
        // range 2". The right-hand block is listed first, as LAY/print-area-multi does.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]) with { Columns = [Wide(1, 20)] };
        DefinedName area = new(
            DefinedName.PrintArea,
            LocalSheetId: 0,
            "Sheet1!$K$1:$T$2,Sheet1!$A$1:$J$100",
            [
                new NameArea("Sheet1", NameAreaKind.Rectangle, Range("K1", "T2")),
                new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "J100")),
            ]);

        SheetPages pages = Paginate(sheet, [area], LayoutReport.Builder());

        pages.Areas.Select(static entry => entry.AreaIndex).ShouldBe([0, 1]);
        pages.Areas[0].Area.ShouldBe(Range("K1", "T2"));
        pages.Areas[1].Area.ShouldBe(Range("A1", "J100"));

        // Ten 108.75 pt columns are three strips (4 + 3 + 3 against 511.2); two rows one band; a
        // hundred rows are three bands (45 × 15 = 675 ≤ 684).
        pages.Areas[0].Pages.Count.ShouldBe(3);
        pages.Areas[1].Pages.Count.ShouldBe(9);
        pages.PageCount.ShouldBe(12);
        pages.Pages.Select(static page => page.Slice.AreaIndex).ShouldBe([0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1]);
    }

    [Fact]
    public void DownThenOver_walks_a_strip_top_to_bottom_before_the_next_strip_and_OverThenDown_the_transpose()
    {
        // §6.4 verbatim: two strips of two bands each.
        Sheet grid = Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(60, TestSheets.Text("H60", "x"))]) with { Columns = [Wide(1, 8)] };

        SheetPages down = Paginate(grid, [], LayoutReport.Builder());
        SheetPages over = Paginate(
            grid with { Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { PageOrder = "overThenDown" }) },
            [],
            LayoutReport.Builder());

        down.Areas[0].ColStrips.Count.ShouldBe(2);
        down.Areas[0].RowBands.Count.ShouldBe(2);
        down.Pages.Select(static page => (page.Slice.RowBand, page.Slice.ColStrip)).ShouldBe([(0, 0), (1, 0), (0, 1), (1, 1)]);
        over.Pages.Select(static page => (page.Slice.RowBand, page.Slice.ColStrip)).ShouldBe([(0, 0), (0, 1), (1, 0), (1, 1)]);

        // The same set of slices in a different sequence — which is why the slice carries its indices.
        down.Pages.Select(static page => page.Slice).Order(SliceComparer.Instance)
            .ShouldBe(over.Pages.Select(static page => page.Slice).Order(SliceComparer.Instance));
    }

    [Fact]
    public void A_column_wider_than_the_page_on_three_bands_is_named_once()
    {
        // §6.6: "the warning (W3003/W3004) is emitted once per column/row, not per page". Column B
        // is 859.44 pt against 510.36; a hundred rows are three bands, so B is on three pages.
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"), TestSheets.Text("C1", "x")), PlainRow(100, TestSheets.Text("C100", "x"))]) with
        {
            Columns = [Span(1, 1, PaginationFixtures.TenChars), Span(2, 2, PaginationFixtures.OversizeChars), Span(3, 3, PaginationFixtures.TenChars)],
        };

        SheetPages pages = Paginate(sheet, [], builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        pages.Areas[0].ColStrips.ShouldBe([new PageBand(1, 1), new PageBand(2, 2), new PageBand(3, 3)]);
        pages.Areas[0].RowBands.Count.ShouldBe(3);
        pages.Pages.Count(static page => page.Slice.C1 == 2).ShouldBe(3);

        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LayoutWarnings.ColumnExceedsPrintableWidth);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Column B (859.44 pt) does not fit on its page; the part past the edge is not printed (matches Excel)");
        warning.Location.ShouldBe(ReportLocation.ForCell("Sheet1", "B1:B100"));

        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Approximated).ShouldBeNull();
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered)!.Count.ShouldBe(1);
    }

    [Fact]
    public void The_same_wide_column_inside_two_areas_is_still_named_once_per_sheet()
    {
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]) with { Columns = [Span(2, 2, PaginationFixtures.OversizeChars)] };
        DefinedName areas = new(
            DefinedName.PrintArea,
            LocalSheetId: 0,
            "Sheet1!$A$1:$C$5,Sheet1!$B$10:$B$12",
            [
                new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "C5")),
                new NameArea("Sheet1", NameAreaKind.Rectangle, Range("B10", "B12")),
            ]);

        Paginate(sheet, [areas], builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        report.Warnings.Count(static warning => warning.Code == LayoutWarnings.ColumnExceedsPrintableWidth).ShouldBe(1);
    }

    [Fact]
    public void An_oversized_row_is_W3004_with_the_row_number_and_the_row_location()
    {
        // A stated 400 pt against Letter's 683.16 at 400 %, whose budget is 170.79.
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Of([Tall(1, 400.0, TestSheets.Text("A1", "x")), PlainRow(2, TestSheets.Text("B2", "x"))]) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = 400 }),
        };

        SheetPages pages = Paginate(sheet, [], builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        pages.Areas[0].RowBands.ShouldBe([new PageBand(1, 1), new PageBand(2, 2)]);
        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LayoutWarnings.RowExceedsPrintableHeight);
        warning.Message.ShouldBe(
            "Row 1 (398.52 pt) does not fit on its page; the part past the edge is not printed (matches Excel)");
        warning.Location.ShouldBe(ReportLocation.ForCell("Sheet1", "A1:B1"));
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Fact]
    public void A_manual_break_is_recorded_at_its_row_and_ignored_in_fit_mode()
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(20, TestSheets.Text("C20", "x"))]);
        PrintSettings breaks = PageSetupRun.Print() with { RowBreaks = [new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: true)] };

        ReportBuilder honoured = LayoutReport.Builder();
        SheetPages pages = Paginate(sheet with { Print = breaks }, [], honoured);
        pages.Areas[0].RowBands.ShouldBe([new PageBand(1, 10), new PageBand(11, 20)]);
        FeatureEntry entry = LayoutReport.Seal(honoured).Feature(Features.F_LAY_Breaks, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "A10:C10")]);

        // §5.3 step 3 / §6.2: "Ignored entirely in fit mode". The scale stays at the resolver's 100,
        // so the one band is the whole area.
        ReportBuilder fit = LayoutReport.Builder();
        SheetPages fitted = Paginate(sheet with { Print = breaks with { FitToPage = true } }, [], fit);
        fitted.Areas[0].RowBands.ShouldBe([new PageBand(1, 20)]);
        LayoutReport.Seal(fit).Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Breaks);
    }

    /// <summary>§6.7: the page ends behind the first item and its rows, and the report names the row as it does for a break.</summary>
    [Fact]
    public void A_page_that_a_pivot_table_ends_is_recorded_at_its_row()
    {
        Sheet sheet = Of([.. Enumerable.Range(1, 8).Select(static row => PlainRow(row, TestSheets.Text("A" + row, "x"), TestSheets.Text("C" + row, "x")))]) with
        {
            PivotTables = [PivotTitlesTests.TwoItems(breaksPages: true)],
        };
        ReportBuilder report = LayoutReport.Builder();

        Paginate(sheet, [], report).Areas[0].RowBands.ShouldBe([new PageBand(1, 4), new PageBand(5, 8)]);

        LayoutReport.Seal(report).Feature(Features.F_LAY_Breaks, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "A4:C4")]);
    }

    [Fact]
    public void Title_rows_the_print_area_excludes_are_measured_from_the_sheet_and_repeated_on_every_page()
    {
        // §6.1: "Titles are taken from the sheet even when the print area excludes them". Rows 1–2
        // are titles (30 pt each); the area is rows 10–100, so every band starts after row 2 and
        // repeats them, and every band pays 59.76 of its 683.16 (Letter portrait).
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Of([Tall(1, 30.0, TestSheets.Text("A1", "t")), Tall(2, 30.0, TestSheets.Text("A2", "t")), PlainRow(10, TestSheets.Text("A10", "x"))]);
        DefinedName[] names =
        [
            new(DefinedName.PrintArea, 0, "Sheet1!$A$10:$C$100", [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A10", "C100"))]),
            new(DefinedName.PrintTitles, 0, "Sheet1!$1:$2", [new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(2, CellRef.MaxColumn)))]),
        ];

        SheetPages pages = Paginate(sheet, names, builder);

        AreaPages area = pages.Areas.ShouldHaveSingleItem();
        area.Grid.Rows[0].Index.ShouldBe(1);
        area.Rows.TitleExtent.ShouldBe(59.76);
        area.Rows.LastTitleIndex.ShouldBe(2);

        // (683.16 − 59.76) / 14.52 = 42.9 → 42 rows per band: 10–51, 52–93, 94–100.
        area.RowBands.ShouldBe([new PageBand(10, 51), new PageBand(52, 93), new PageBand(94, 100)]);
        area.Pages.ShouldAllBe(static page => page.Slice.TitleRows);
        area.Pages[0].BlockHeightPt.ShouldBe(59.76 + (42 * OnPaper.LinePt), tolerance: 1e-9);
        LayoutReport.Seal(builder).Feature(Features.F_LAY_Titles, FeatureStatus.Rendered)!.Count.ShouldBe(1);
    }

    [Fact]
    public void Centering_is_recorded_only_where_the_sheet_asks_for_it()
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]);

        ReportBuilder centered = LayoutReport.Builder();
        SheetPages pages = Paginate(
            sheet with { Print = PageSetupRun.Print() with { PrintOptions = new PrintOptions(HorizontalCentered: true, null, null, null) } },
            [],
            centered);
        pages.Areas[0].Pages[0].OriginXPt.ShouldBe(50.4 + ((LetterBodyWidth - OnPaper.DefaultColumnPt) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        LayoutReport.Seal(centered).Feature(Features.F_LAY_Centering, FeatureStatus.Rendered)!.Count.ShouldBe(1);

        ReportBuilder anchored = LayoutReport.Builder();
        Paginate(sheet, [], anchored);
        LayoutReport.Seal(anchored).Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Centering);
    }

    [Fact]
    public void Two_runs_over_the_same_sheet_produce_the_same_pages_and_the_same_report()
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(120, TestSheets.Text("J120", "x"))]) with { Columns = [Wide(1, 10)] };

        ReportBuilder first = LayoutReport.Builder();
        ReportBuilder second = LayoutReport.Builder();
        SheetPages one = Paginate(sheet, [], first);
        SheetPages two = Paginate(sheet, [], second);

        one.Pages.Select(static page => (page.Slice, page.OriginXPt, page.OriginYPt, page.BlockWidthPt, page.BlockHeightPt))
            .ShouldBe(two.Pages.Select(static page => (page.Slice, page.OriginXPt, page.OriginYPt, page.BlockWidthPt, page.BlockHeightPt)));
        LayoutReport.Seal(first).Features.Select(static entry => (entry.Id, entry.Status, entry.Count))
            .ShouldBe(LayoutReport.Seal(second).Features.Select(static entry => (entry.Id, entry.Status, entry.Count)));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Sheet sheet = Of();
        Should.Throw<ArgumentNullException>(() => SheetPaginator.Paginate(null!, [], Styles([Xf()]), Face, 11.0, LayoutReport.Builder(), LayoutReport.Budget(), LayoutReport.Grids(), NoAutoHeightCells.Instance));
        Should.Throw<ArgumentNullException>(() => SheetPaginator.Paginate(sheet, null!, Styles([Xf()]), Face, 11.0, LayoutReport.Builder(), LayoutReport.Budget(), LayoutReport.Grids(), NoAutoHeightCells.Instance));
        Should.Throw<ArgumentNullException>(() => SheetPaginator.Paginate(sheet, [], null!, Face, 11.0, LayoutReport.Builder(), LayoutReport.Budget(), LayoutReport.Grids(), NoAutoHeightCells.Instance));
        Should.Throw<ArgumentNullException>(() => SheetPaginator.Paginate(sheet, [], Styles([Xf()]), null!, 11.0, LayoutReport.Builder(), LayoutReport.Budget(), LayoutReport.Grids(), NoAutoHeightCells.Instance));
        Should.Throw<ArgumentNullException>(() => SheetPaginator.Paginate(sheet, [], Styles([Xf()]), Face, 11.0, null!, LayoutReport.Budget(), LayoutReport.Grids(), NoAutoHeightCells.Instance));
        Should.Throw<ArgumentNullException>(() => SheetPaginator.Paginate(sheet, [], Styles([Xf()]), Face, 11.0, LayoutReport.Builder(), null!, LayoutReport.Grids(), NoAutoHeightCells.Instance));
        Should.Throw<ArgumentNullException>(() => SheetPaginator.Paginate(sheet, [], Styles([Xf()]), Face, 11.0, LayoutReport.Builder(), LayoutReport.Budget(), null!, NoAutoHeightCells.Instance));
        Should.Throw<ArgumentNullException>(() => SheetPaginator.Paginate(sheet, [], Styles([Xf()]), Face, 11.0, LayoutReport.Builder(), LayoutReport.Budget(), LayoutReport.Grids(), null!));
    }

    private static SheetPages Paginate(Sheet sheet, IReadOnlyList<DefinedName> names, ReportBuilder report) =>
        SheetPaginator.Paginate(sheet, names, Styles([Xf()]), Face, 11.0, report, LayoutReport.Budget(), LayoutReport.Grids(), NoAutoHeightCells.Instance);

    /// <summary>Columns <paramref name="min"/>..<paramref name="max"/> at 20 characters: 108.75 pt each.</summary>
    private static ColumnSpan Wide(int min, int max) => Span(min, max, PaginationFixtures.TwentyChars);

    private static ColumnSpan Span(int min, int max, double widthChars) =>
        new(min, max, widthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0);

    private static Row Tall(int index1, double heightPt, params Cell[] cells) =>
        new(index1, heightPt, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, cells);

    private sealed class SliceComparer : IComparer<PageSlice>
    {
        internal static SliceComparer Instance { get; } = new();

        public int Compare(PageSlice? x, PageSlice? y) =>
            (x!.RowBand, x.ColStrip).CompareTo((y!.RowBand, y.ColStrip));
    }
}
