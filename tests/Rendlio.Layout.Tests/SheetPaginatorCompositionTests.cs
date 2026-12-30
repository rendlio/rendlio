using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §6 with its parts composed on one sheet: titles on both axes across several strips and
/// bands, a title band the area holds in its middle or starts inside, a sheet with every row or
/// every column hidden, a scale other than 100, the second emission order over several ranges, many
/// ranges, and both oversize warnings at once — each a composition the single-rule tests in
/// <c>SheetPaginatorTests</c> could pass while the whole was wrong.
/// </summary>
/// <remarks>
/// Every sheet here states <c>defaultRowHeight="15"</c>, the way the seven committed fixtures do, so a
/// default row is exactly 15 pt and every boundary below is §6.1's and §6.3's arithmetic over Letter
/// portrait's 511.2 × 684 pt body with the Normal margins (§5.1, §5.4).
/// </remarks>
public sealed class SheetPaginatorCompositionTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>Letter portrait with the Normal margins: what a sheet stating nothing resolves to.</summary>
    private const double BodyWidth = 612.0 - 100.8;

    private const double BodyHeight = 792.0 - 108.0;

    private static ResolvedFont Face => GridFonts.Font(requested: "Calibri", used: "Carlito");

    [Fact]
    public void Title_rows_and_title_columns_together_flag_and_size_each_of_nine_pages_by_its_strip_and_band()
    {
        // Columns A–H at 108.75 pt with A the title column; a hundred rows with 1–2 the title rows.
        // Strip 1 starts at A, inside the titles: A–D (435 ≤ 511.2). Strip 2 starts at E, pays
        // 108.75 and has 402.45 left: E–G (326.25; H would make 435). Strip 3: H. Band 1 starts at
        // row 1, inside the titles: 45 rows (675 ≤ 684). Band 2 pays 30 and has 654 left: 43 rows
        // (645; a 44th would make 660), rows 46–88. Band 3: rows 89–100. Nine pages, of which only
        // the first strip and the first band repeat nothing (§6.1), and each page's block is its
        // repeated titles plus its slice (§6.5).
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Sheet15([PlainRow(1, TestSheets.Text("A1", "t")), PlainRow(100, TestSheets.Text("H100", "x"))]) with
        {
            Columns = [Wide(1, 8)],
            Print = PageSetupRun.Print() with
            {
                PrintOptions = new PrintOptions(HorizontalCentered: true, VerticalCentered: true, Gridlines: null, Headings: null),
            },
        };

        SheetPages pages = Paginate(sheet, [PrintArea("A1", "H100"), Titles(rows: (1, 2), columns: (1, 1))], builder);
        AreaPages area = pages.Areas.ShouldHaveSingleItem();

        area.ColStrips.ShouldBe([new PageBand(1, 4), new PageBand(5, 7), new PageBand(8, 8)]);
        area.RowBands.ShouldBe([new PageBand(1, 47), new PageBand(48, 92), new PageBand(93, 100)]);
        area.Columns.TitleExtent.ShouldBe(OnPaper.TwentyCharsPt);
        area.Rows.TitleExtent.ShouldBe(29.04, tolerance: 1e-9);

        // downThenOver: strip 0's three bands, then strip 1's, then strip 2's — and the flags follow
        // the strip and the band independently.
        area.Pages.Select(static page => (page.Slice.ColStrip, page.Slice.RowBand))
            .ShouldBe([(0, 0), (0, 1), (0, 2), (1, 0), (1, 1), (1, 2), (2, 0), (2, 1), (2, 2)]);
        area.Pages.Select(static page => (page.Slice.TitleCols, page.Slice.TitleRows))
            .ShouldBe([(false, false), (false, true), (false, true), (true, false), (true, true), (true, true), (true, false), (true, true), (true, true)]);

        // Widths per strip: four columns, one and three, one and one. Heights per band: 47 rows, 2 + 45, 2 + 8.
        area.Pages.Select(static page => page.BlockWidthPt)
            .ShouldBe([467.04, 467.04, 467.04, 467.04, 467.04, 467.04, 233.52, 233.52, 233.52], tolerance: 1e-9);
        area.Pages.Select(static page => page.BlockHeightPt)
            .ShouldBe([682.44, 682.44, 145.2, 682.44, 682.44, 145.2, 682.44, 682.44, 145.2], tolerance: 1e-9);

        // §6.5 centres the block WITH its titles: the last page's block is 233.52 × 145.2.
        PagePlacement last = area.Pages[8];
        last.OriginXPt.ShouldBe(50.4 + ((BodyWidth - 233.52) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        last.OriginYPt.ShouldBe(54.0 + ((BodyHeight - 145.2) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_Titles, FeatureStatus.Rendered)!.Count.ShouldBe(2);
        report.Feature(Features.F_LAY_Centering, FeatureStatus.Rendered)!.Count.ShouldBe(1);
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Title_rows_in_the_middle_of_the_area_are_body_on_the_page_that_holds_them_and_repeat_after_it()
    {
        // Rows 20–21 are the titles inside an area of rows 1–100 in one default column. Band 1
        // starts at row 1 and naturally holds them: no repeat, no deduction, 47 rows. Band 2 starts
        // at 48 > 21: repeats them, pays 29.04, holds 45. The grid is not widened, because the titles
        // are inside the area already — and rows 20–21 are counted once in band 1's block.
        Sheet sheet = Sheet15([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(100, TestSheets.Text("A100", "x"))]);

        SheetPages pages = Paginate(sheet, [PrintArea("A1", "A100"), Titles(rows: (20, 21))], LayoutReport.Builder());
        AreaPages area = pages.Areas.ShouldHaveSingleItem();

        area.Grid.Rows[0].Index.ShouldBe(1);
        area.Rows.LastTitleIndex.ShouldBe(21);
        area.Rows.TitleExtent.ShouldBe(29.04);
        area.RowBands.ShouldBe([new PageBand(1, 47), new PageBand(48, 92), new PageBand(93, 100)]);
        area.Pages.Select(static page => page.Slice.TitleRows).ShouldBe([false, true, true]);
        area.Pages.Select(static page => page.BlockHeightPt).ShouldBe([682.44, 682.44, 145.2], tolerance: 1e-9);
    }

    [Fact]
    public void An_area_that_starts_inside_the_title_band_repeats_the_whole_band_from_the_sheet_on_its_later_pages()
    {
        // Titles are rows 1–5 (72.6 pt); the area is rows 3–200. Band 1 starts at row 3, inside the
        // titles, so it repeats nothing and pays nothing: 47 rows, 3–49. Band 2 starts at 50 > 5 and
        // repeats all five title rows — rows 1 and 2 included, which the area excludes and §6.1 takes
        // from the sheet anyway — so it pays 72.6, has 610.56 left and holds 42 rows
        // (609.84). Then 92–133, 134–175 and the last 25 rows.
        Sheet sheet = Sheet15([PlainRow(1, TestSheets.Text("A1", "t")), PlainRow(200, TestSheets.Text("A200", "x"))]);

        SheetPages pages = Paginate(sheet, [PrintArea("A3", "A200"), Titles(rows: (1, 5))], LayoutReport.Builder());
        AreaPages area = pages.Areas.ShouldHaveSingleItem();

        area.Area.ShouldBe(Range("A3", "A200"));
        area.Grid.Rows[0].Index.ShouldBe(1);
        area.Rows.First.ShouldBe(3);
        area.Rows.LastTitleIndex.ShouldBe(5);
        area.Rows.TitleExtent.ShouldBe(72.6);
        area.RowBands.ShouldBe(
            [new PageBand(3, 49), new PageBand(50, 91), new PageBand(92, 133), new PageBand(134, 175), new PageBand(176, 200)]);
        area.Pages.Select(static page => page.Slice.TitleRows).ShouldBe([false, true, true, true, true]);
        area.Pages[0].BlockHeightPt.ShouldBe(682.44, tolerance: 1e-9);
        area.Pages[1].BlockHeightPt.ShouldBe(72.6 + 609.84, tolerance: 1e-9);
        area.Pages[4].BlockHeightPt.ShouldBe(72.6 + (25 * OnPaper.LinePt), tolerance: 1e-9);
    }

    [Fact]
    public void A_zeroHeight_sheet_paginates_to_one_page_of_zero_height_and_terminates()
    {
        // sheetFormatPr/@zeroHeight: every row without an entry of its own is hidden (§3.1, §3.3).
        // Two thousand such rows are one band of zero extent — the walk never closes on budget —
        // and §6.4 emits the one page. No W3004, because nothing exceeds anything. FS-03 OPEN-25 is
        // the row that records the zero-extent page as the verbatim reading.
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Of() with
        {
            Format = new SheetFormat(DefaultRowHeightPt: 15.0, CustomHeight: false, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: true),
        };

        SheetPages pages = Paginate(sheet, [PrintArea("A1", "C2000")], builder);
        AreaPages area = pages.Areas.ShouldHaveSingleItem();

        area.RowBands.ShouldBe([new PageBand(1, 2000)]);
        area.ColStrips.ShouldBe([new PageBand(1, 3)]);
        PagePlacement page = area.Pages.ShouldHaveSingleItem();
        page.BlockHeightPt.ShouldBe(0.0);
        page.BlockWidthPt.ShouldBe(3 * OnPaper.DefaultColumnPt, tolerance: 1e-9);
        pages.Map.ShouldBe(new SheetPageMap(0, "Sheet1", Printed: true, PageCount: 1));

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Warnings.ShouldBeEmpty();
        report.Feature(Features.F_LAY_RowHidden, FeatureStatus.Rendered)!.Count.ShouldBe(2000);
        RepoPaths.Text(Fs03).ShouldContain("| OPEN-25 |");
    }

    [Fact]
    public void A_print_area_over_hidden_columns_only_is_one_strip_of_zero_width_and_one_page_which_is_OPEN_25()
    {
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Sheet15([PlainRow(1, TestSheets.Text("A1", "x"))]) with
        {
            Columns = [new ColumnSpan(1, 3, PaginationFixtures.TwentyChars, Hidden: true, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
        };

        SheetPages pages = Paginate(sheet, [PrintArea("A1", "C10")], builder);
        AreaPages area = pages.Areas.ShouldHaveSingleItem();

        area.ColStrips.ShouldBe([new PageBand(1, 3)]);
        PagePlacement page = area.Pages.ShouldHaveSingleItem();
        page.BlockWidthPt.ShouldBe(0.0);
        page.BlockHeightPt.ShouldBe(10 * OnPaper.LinePt, tolerance: 1e-9);
        LayoutReport.Seal(builder).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_budget_is_inflated_by_the_scale_and_the_block_is_shrunk_by_it()
    {
        // Eight 116.76 pt columns are 934.08 pt. At 100 % they are two strips of Letter's 510.36 pt;
        // at 50 % the budget is 1020.72 and they are one strip whose block is 467.52 pt on the page,
        // eight columns of 487 printer pixels;
        // at 200 % the budget is 255.18 and each strip holds two.
        Sheet sheet = Sheet15([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(10, TestSheets.Text("H10", "x"))]) with { Columns = [Wide(1, 8)] };

        AreaPages full = Paginate(sheet, [], LayoutReport.Builder()).Areas[0];
        AreaPages half = Paginate(sheet with { Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = 50 }) }, [], LayoutReport.Builder()).Areas[0];
        AreaPages twice = Paginate(sheet with { Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = 200 }) }, [], LayoutReport.Builder()).Areas[0];

        full.ColStrips.Count.ShouldBe(2);

        half.ColStrips.ShouldBe([new PageBand(1, 8)]);
        PagePlacement page = half.Pages.ShouldHaveSingleItem();
        page.ScaleFactor.ShouldBe(0.5);
        page.BlockWidthPt.ShouldBe(467.52, tolerance: 1e-9);
        page.BlockHeightPt.ShouldBe(10 * OnPaper.At(OnPaper.LinePt, 50), tolerance: 1e-9);

        twice.ColStrips.ShouldBe([new PageBand(1, 2), new PageBand(3, 4), new PageBand(5, 6), new PageBand(7, 8)]);
        twice.Pages[0].ScaleFactor.ShouldBe(2.0);
        twice.Pages[0].BlockWidthPt.ShouldBe(467.04, tolerance: 1e-9);
    }

    [Fact]
    public void Over_then_down_is_applied_inside_each_range_and_the_ranges_stay_in_the_names_order()
    {
        // Range 1 is two strips by two bands; range 2 is one page. §6.4: overThenDown walks band 1
        // across both strips, then band 2 — and every page of range 1 comes before range 2's.
        Sheet sheet = Sheet15([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(60, TestSheets.Text("H60", "x"))]) with
        {
            Columns = [Wide(1, 8)],
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { PageOrder = "overThenDown" }),
        };

        SheetPages pages = Paginate(sheet, [PrintAreas(("A1", "H60"), ("A1", "B2"))], LayoutReport.Builder());

        pages.Areas.Count.ShouldBe(2);
        pages.Pages.Select(static page => (page.Slice.AreaIndex, page.Slice.RowBand, page.Slice.ColStrip))
            .ShouldBe([(0, 0, 0), (0, 0, 1), (0, 1, 0), (0, 1, 1), (1, 0, 0)]);
        pages.PageCount.ShouldBe(5);
    }

    [Fact]
    public void Forty_ranges_are_forty_areas_in_the_names_order_each_with_its_own_page()
    {
        // One grid, one pass per axis and one page per strip × band PER RANGE: the cost is the sum
        // over the ranges, and the indices ascend in the order the name listed them (§6.4).
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Sheet15([PlainRow(1, TestSheets.Text("A1", "x"))]);
        (string From, string To)[] cells = [.. Enumerable.Range(1, 40).Select(static row => ($"A{row}", $"A{row}"))];

        SheetPages pages = Paginate(sheet, [PrintAreas(cells)], builder);

        pages.Areas.Select(static area => area.AreaIndex).ShouldBe(Enumerable.Range(0, 40));
        pages.Pages.Select(static page => page.Slice.AreaIndex).ShouldBe(Enumerable.Range(0, 40));
        pages.PageCount.ShouldBe(40);
        LayoutReport.Seal(builder).Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered)!.Count.ShouldBe(40);
    }

    [Fact]
    public void An_oversized_column_and_an_oversized_row_are_each_warned_once_across_two_ranges_and_every_band()
    {
        // At 200 % the budgets are 255.18 × 341.58 pt. Column B is 859.44 pt and row 1 398.52 pt — the
        // tallest a row can be is §3.1's 409.5, so the scale is what puts it over — and both ranges
        // hold both; a hundred rows make six bands in the first range and four in the second. §6.6:
        // once per column and once per row — not per page, and not per range.
        ReportBuilder builder = LayoutReport.Builder();
        Sheet sheet = Sheet15([Tall(1, 400.0, TestSheets.Text("A1", "x")), PlainRow(100, TestSheets.Text("C100", "x"))]) with
        {
            Columns = [new ColumnSpan(2, 2, PaginationFixtures.OversizeChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = 200 }),
        };

        SheetPages pages = Paginate(sheet, [PrintAreas(("A1", "C100"), ("B1", "B50"))], builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        pages.Areas[0].ColStrips.ShouldBe([new PageBand(1, 1), new PageBand(2, 2), new PageBand(3, 3)]);
        pages.Areas[0].RowBands.ShouldBe(
            [new PageBand(1, 1), new PageBand(2, 24), new PageBand(25, 47), new PageBand(48, 70), new PageBand(71, 93), new PageBand(94, 100)]);
        pages.Areas[1].RowBands.ShouldBe([new PageBand(1, 1), new PageBand(2, 24), new PageBand(25, 47), new PageBand(48, 50)]);
        pages.Pages.Count(static page => page.Slice.C1 == 2).ShouldBe(10);

        report.Warnings.Count.ShouldBe(2);
        report.Warnings(LayoutWarnings.ColumnExceedsPrintableWidth).ShouldHaveSingleItem().Message
            .ShouldBe("Column B (859.44 pt) exceeds printable width; clipped");
        report.Warnings(LayoutWarnings.RowExceedsPrintableHeight).ShouldHaveSingleItem().Message
            .ShouldBe("Row 1 (398.52 pt) exceeds printable height; clipped");
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Approximated)!.Count.ShouldBe(2);
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered)!.Count.ShouldBe(2);
    }

    [Fact]
    public void The_documents_page_count_is_the_sum_of_the_page_maps_across_sheets_and_ranges()
    {
        WorkbookModel model = new(
            DateSystem.Date1900,
            [
                Sheet15([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(60, TestSheets.Text("H60", "x"))], name: "Grid", index: 0) with { Columns = [Wide(1, 8)] },
                Sheet15([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Cell", index: 1),
            ],
            DefinedNames: [PrintAreas("Grid", 0, ("A1", "H60"), ("A1", "B2"))],
            DocProps: null,
            WorkbookDetections.None);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        var inputs = new LayoutInputs(
            Styles([Xf()]),
            Face,
            11.0,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            "0.0.0",
            new string('0', 64));

        LayoutResult result = new LayoutEngine(inputs).Layout(model, LayoutEngineRun.Options, report);

        result.PageMaps.ShouldBe([new SheetPageMap(0, "Grid", Printed: true, PageCount: 5), new SheetPageMap(1, "Cell", Printed: true, PageCount: 1)]);
        result.Ir.Pages.Count.ShouldBe(6);
        result.Ir.Pages.Count.ShouldBe(result.PageMaps.Sum(static map => map.PageCount));
    }

    private static SheetPages Paginate(Sheet sheet, IReadOnlyList<DefinedName> names, ReportBuilder report) =>
        SheetPaginator.Paginate(sheet, names, Styles([Xf()]), Face, 11.0, report, LayoutReport.Budget(), LayoutReport.Grids(), NoAutoHeightCells.Instance);

    /// <summary>A worksheet stating <c>defaultRowHeight="15"</c>, so every default row is exactly 15 pt.</summary>
    private static Sheet Sheet15(IReadOnlyList<Row> rows, string name = "Sheet1", int index = 0) =>
        Of(rows, name: name, index: index) with
        {
            Format = new SheetFormat(DefaultRowHeightPt: 15.0, CustomHeight: false, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: false),
        };

    /// <summary>Columns <paramref name="min"/>..<paramref name="max"/> at 20 characters: 108.75 pt each.</summary>
    private static ColumnSpan Wide(int min, int max) =>
        new(min, max, PaginationFixtures.TwentyChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0);

    private static Row Tall(int index1, double heightPt, params Cell[] cells) =>
        new(index1, heightPt, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, cells);

    private static DefinedName PrintArea(string from, string to) => PrintAreas((from, to));

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over one or more rectangles of <c>Sheet1</c>, in the order given.</summary>
    private static DefinedName PrintAreas(params (string From, string To)[] ranges) => PrintAreas("Sheet1", 0, ranges);

    private static DefinedName PrintAreas(string sheet, int localSheetId, params (string From, string To)[] ranges) => new(
        DefinedName.PrintArea,
        localSheetId,
        string.Join(',', ranges.Select(range => sheet + "!" + Absolute(range.From) + ":" + Absolute(range.To))),
        [.. ranges.Select(range => new NameArea(sheet, NameAreaKind.Rectangle, Range(range.From, range.To)))]);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Titles</c> for <c>Sheet1</c>, as FS-01 §4.6 would parse it.</summary>
    private static DefinedName Titles((int First, int Last)? rows = null, (int First, int Last)? columns = null)
    {
        List<string> texts = [];
        List<NameArea> areas = [];
        if (rows is { } rowBand)
        {
            texts.Add($"Sheet1!${rowBand.First}:${rowBand.Last}");
            areas.Add(new NameArea(
                "Sheet1",
                NameAreaKind.RowRange,
                new CellRange(new CellRef(rowBand.First, 1), new CellRef(rowBand.Last, CellRef.MaxColumn))));
        }

        if (columns is { } columnBand)
        {
            texts.Add("Sheet1!$" + Letters(columnBand.First) + ":$" + Letters(columnBand.Last));
            areas.Add(new NameArea(
                "Sheet1",
                NameAreaKind.ColumnRange,
                new CellRange(new CellRef(1, columnBand.First), new CellRef(CellRef.MaxRow, columnBand.Last))));
        }

        return new DefinedName(DefinedName.PrintTitles, LocalSheetId: 0, string.Join(',', texts), areas);
    }

    /// <summary>An address as a defined name spells it: <c>A1</c> becomes <c>$A$1</c>.</summary>
    private static string Absolute(string a1)
    {
        int digits = 0;
        while (digits < a1.Length && char.IsAsciiLetterUpper(a1[digits]))
        {
            digits++;
        }

        return "$" + a1[..digits] + "$" + a1[digits..];
    }

    private static string Letters(int column) => new CellRef(1, column).ToA1()[..^1];
}
