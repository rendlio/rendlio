using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §7: for which row the printed row numbers keep room. Excel does not ask which row prints last: it takes the last
/// row of the print area as the file states it, a million for whole columns, and without one the last row that the sheet
/// states, be it empty or hidden.
/// </summary>
/// <remarks>
/// Every number was read off a page of Excel 16.0.20625 on 31 December 2026: Letter, margins of one inch, Calibri 11. The
/// band is as wide as the distance from its left line to the first cell, in printer pixels: 173 for three digits, and 47
/// more for each further one.
/// </remarks>
public sealed class PrintHeadingsRowsTests
{
    private const int ThreeDigits = 173;
    private const int FourDigits = 220;
    private const int FiveDigits = 267;
    private const int SevenDigits = 361;

    [Fact]
    public void Beside_a_print_area_of_whole_columns_there_is_room_for_the_last_row_of_the_sheet()
    {
        Sheet sheet = Sixty(columns: 3);

        NumbersPx(sheet, Area("A1", "C60")).ShouldBe(ThreeDigits);
        NumbersPx(sheet, Columns(1, 3)).ShouldBe(SevenDigits);
        NumbersPx(sheet, Columns(1, 3, new NameArea("Sheet1", NameAreaKind.Rectangle, Range("E1", "F20")))).ShouldBe(SevenDigits);
    }

    /// <summary>
    /// Eight columns, the first of 12 characters: 3,602 pixels, and the page has 3,893. Beside a band for three digits they
    /// are one page wide and beside one for seven they are two, so <c>$A:$H</c> is four pages in Excel and <c>$A$1:$H$60</c>
    /// two.
    /// </summary>
    [Fact]
    public void The_room_for_the_row_numbers_of_whole_columns_can_cost_a_page()
    {
        Sheet sheet = Sixty(columns: 8) with { Columns = [ColumnsOfWidth(1, 1, 12.0)] };

        Paginate(sheet, Area("A1", "H60")).Pages.Count().ShouldBe(2);
        Paginate(sheet, Columns(1, 8)).Pages.Count().ShouldBe(4);
    }

    [Fact]
    public void A_sheet_of_whole_columns_that_is_fitted_to_a_page_shrinks_for_its_row_numbers()
    {
        Sheet sheet = Sixty(columns: 10);
        PageSetup onePageWide = PageSetupRun.EmptyPageSetup with { PaperSize = 1, FitToWidth = 1, FitToHeight = 0 };

        Paginate(Asking(sheet, onePageWide), Area("A1", "J60")).Setup!.ScalePercent.ShouldBe(86);

        // The letters of Excel's page are 9 pt high, and its band is 294 pixels wide: that is 82 %.
        Paginate(Asking(sheet, onePageWide), Columns(1, 10)).Setup!.ScalePercent.ShouldBe(82);
    }

    [Theory]
    [InlineData(999, ThreeDigits)]
    [InlineData(1005, FourDigits)]
    [InlineData(10000, FiveDigits)]
    public void Without_a_print_area_there_is_room_for_the_last_row_that_the_sheet_states(int last, int excel)
    {
        Row[] printed = [.. Enumerable.Range(1, 20).Select(Filled)];

        NumbersPx(Of([.. printed, PlainRow(last)])).ShouldBe(excel, "a row without a cell");
        NumbersPx(Of([.. printed, HiddenRow(last, Number($"A{last}", 1))])).ShouldBe(excel, "a hidden row");
        NumbersPx(Of([.. printed, PlainRow(last, Blank($"B{last}", null))])).ShouldBe(excel, "an empty cell");
    }

    /// <summary>What a drawing covers prints with it, but its rows are none that the sheet states.</summary>
    [Fact]
    public void A_drawing_takes_no_room_for_its_rows()
    {
        Sheet sheet = Sixty(columns: 3) with
        {
            Drawings = [AnchoredFrames.At(new IrRect(10.0, 14_600.0, 50.0, 50.0))],
        };

        SheetPages pages = Paginate(sheet);

        pages.Regions.Areas.ShouldHaveSingleItem().To.Row1.ShouldBeGreaterThan(1000);
        PixelsOf(pages).ShouldBe(ThreeDigits);
    }

    [Fact]
    public void A_print_area_says_its_rows_whatever_the_sheet_states_behind_it()
    {
        Sheet sheet = Of([.. Enumerable.Range(1, 20).Select(Filled), PlainRow(1005, Number("B1005", 5))]);

        NumbersPx(sheet, Area("A1", "C20")).ShouldBe(ThreeDigits);
        NumbersPx(sheet, Area("A981", "C1000")).ShouldBe(FourDigits);
    }

    [Fact]
    public void Of_several_print_areas_the_one_that_ends_last_says_the_rows()
    {
        Sheet sheet = Of([.. Enumerable.Range(1, 20).Select(Filled), PlainRow(1000, Number("B1000", 5))]);
        NameArea near = new("Sheet1", NameAreaKind.Rectangle, Range("A1", "C20"));
        NameArea far = new("Sheet1", NameAreaKind.Rectangle, Range("A981", "C1000"));

        NumbersPx(sheet, Named(near, far)).ShouldBe(FourDigits);
        NumbersPx(sheet, Named(far, near)).ShouldBe(FourDigits);
    }

    /// <summary>
    /// The whole sheet as a print area ends where the content does, but it is an area that the file states: the band has room
    /// for seven digits, and the blank page at the end is printed (Excel 16.0.20625, the three ways to write it).
    /// </summary>
    [Theory]
    [InlineData(NameAreaKind.ColumnRange)]
    [InlineData(NameAreaKind.RowRange)]
    [InlineData(NameAreaKind.Rectangle)]
    public void The_whole_sheet_is_a_print_area_that_the_file_states(NameAreaKind kind)
    {
        DefinedName whole = Named(new NameArea("Sheet1", kind, new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, CellRef.MaxColumn))));

        // Two pages down and two across, and nothing on the fourth.
        Sheet blankAtTheEnd = Of([PlainRow(1, Number("A1", 1), Number("L1", 3)), PlainRow(80, Number("A80", 2))]);

        NumbersPx(Sixty(columns: 3), whole).ShouldBe(SevenDigits);
        Paginate(blankAtTheEnd).Pages.Count().ShouldBe(3);
        Paginate(blankAtTheEnd, whole).Pages.Count().ShouldBe(4);
    }

    private static Sheet Sixty(int columns) => Of(
    [
        PlainRow(1, [.. Enumerable.Range(1, columns).Select(static column => Number(new CellRef(1, column).ToA1(), column))]),
        .. Enumerable.Range(2, 59).Select(Filled),
    ]);

    private static Row Filled(int row) => PlainRow(row, Number($"A{row}", row));

    private static int NumbersPx(Sheet sheet, DefinedName? area = null) => PixelsOf(Paginate(sheet, area));

    private static int PixelsOf(SheetPages pages) =>
        (int)Math.Round(pages.Pages.First().NumbersWidthPt / PrintedGrid.PrinterPixelPt);

    private static SheetPages Paginate(Sheet sheet, DefinedName? area = null) => SheetPaginator.Paginate(
        sheet.Print is null ? Asking(sheet, PageSetupRun.EmptyPageSetup with { PaperSize = 1 }) : sheet,
        area is null ? [] : [area],
        Styles([Xf()]),
        GridFonts.Font(requested: "Calibri", used: "Carlito"),
        11.0,
        LayoutReport.Builder(),
        LayoutReport.Budget(),
        LayoutReport.Grids(),
        NoAutoHeightCells.Instance);

    private static Sheet Asking(Sheet sheet, PageSetup setup) => sheet with
    {
        Print = PageSetupRun.Print(setup, fitToPage: setup.FitToWidth is not null) with
        {
            PrintOptions = PageSetupRun.EmptyPrintOptions with { Headings = true },
            PageMargins = new PageMargins(Left: 1.0, Right: 1.0, Top: 1.0, Bottom: 1.0, Header: 0.3, Footer: 0.3),
        },
    };

    private static DefinedName Area(string from, string to) =>
        Named(new NameArea("Sheet1", NameAreaKind.Rectangle, Range(from, to)));

    private static DefinedName Columns(int first, int last, params NameArea[] others) =>
        Named([new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, first), new CellRef(CellRef.MaxRow, last))), .. others]);

    private static DefinedName Named(params NameArea[] areas) => new(DefinedName.PrintArea, LocalSheetId: 0, "Sheet1!area", areas);
}
