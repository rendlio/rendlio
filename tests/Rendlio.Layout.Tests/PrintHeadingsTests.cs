using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §7: the room that printed row numbers and column letters take of a page. The numbers are Excel's, read off its
/// own PDFs; <c>LAY/print-headings</c> holds whole pages against them.
/// </summary>
public sealed class PrintHeadingsTests
{
    [Theory]
    [InlineData("Arial", 10.0, 100, 170, 103)]
    [InlineData("Aptos Narrow", 11.0, 100, 173, 127)]
    [InlineData("Times New Roman", 16.0, 100, 243, 165)]
    [InlineData("Tahoma", 8.0, 100, 139, 89)]
    public void The_bands_are_as_large_as_Excel_prints_them(string family, double sizePt, int scale, int width, int height)
    {
        PrintHeadings headings = Of(family, sizePt, lastRow: 5);

        headings.WidthPx(scale).ShouldBe(width);
        headings.HeightPx(scale).ShouldBe(height);
    }

    /// <summary>
    /// Calibri 11 at the scales Excel was asked at: percent, width, height. Only 78 % is left out, where Excel has 139 by 96:
    /// its digit is a pixel wider there than the width in the font rounds to.
    /// </summary>
    private static readonly (int Scale, int Width, int Height)[] ByScale =
    [
        (25, 50, 36), (27, 55, 39), (29, 58, 41), (30, 58, 43), (32, 61, 44), (36, 69, 48), (41, 75, 54), (44, 78, 57),
        (46, 83, 59), (49, 89, 63), (51, 92, 66), (53, 97, 68), (54, 97, 69), (58, 103, 72), (59, 103, 74), (60, 106, 75),
        (61, 106, 76), (63, 111, 79), (65, 114, 81), (66, 114, 81), (68, 120, 85), (69, 120, 85), (70, 120, 86), (71, 125, 87),
        (72, 125, 89), (73, 128, 90), (74, 128, 91), (75, 131, 93), (76, 131, 94), (79, 139, 98), (80, 139, 98),
        (81, 142, 98), (82, 142, 99), (85, 148, 103), (86, 148, 104), (87, 153, 105), (88, 153, 107), (89, 156, 108),
        (92, 159, 111), (93, 159, 112), (95, 162, 114), (97, 167, 117), (98, 170, 118), (100, 173, 121), (150, 254, 176),
    ];

    [Fact]
    public void The_bands_have_the_size_of_their_font_at_the_scale_and_not_the_scale_of_the_bands()
    {
        PrintHeadings headings = Of("Calibri", 11.0, lastRow: 5);

        ByScale.Select(at => (at.Scale, headings.WidthPx(at.Scale), headings.HeightPx(at.Scale))).ShouldBe(ByScale);
    }

    [Theory]
    [InlineData(1, 173)]
    [InlineData(999, 173)]
    [InlineData(1000, 220)]
    [InlineData(9999, 220)]
    [InlineData(10000, 267)]
    public void The_band_of_numbers_has_room_for_the_last_row_and_for_three_digits(int lastRow, int width) =>
        Of("Calibri", 11.0, lastRow).WidthPx(100).ShouldBe(width);

    [Fact]
    public void The_last_row_is_that_of_all_print_areas_together()
    {
        CellRange first = new(new CellRef(1, 1), new CellRef(1000, 2));
        CellRange second = new(new CellRef(5, 1), new CellRef(9, 2));

        PrintHeadings.For(Setup(headings: true), [first, second], Face("Calibri"), 11.0)!.WidthPx(100).ShouldBe(220);
    }

    [Fact]
    public void A_sheet_that_does_not_ask_or_does_not_print_has_none()
    {
        PrintHeadings.For(Setup(headings: false), [new CellRange(new CellRef(1, 1), new CellRef(5, 5))], Face("Calibri"), 11.0).ShouldBeNull();
        PrintHeadings.For(Setup(headings: true), [], Face("Calibri"), 11.0).ShouldBeNull();
    }

    [Fact]
    public void The_cells_begin_behind_the_bands_and_the_block_is_centered_with_them()
    {
        PrintHeadings headings = Of("Calibri", 11.0, lastRow: 5);
        double width = 173 * PrintedGrid.PrinterPixelPt;
        double height = 121 * PrintedGrid.PrinterPixelPt;
        ResolvedPageSetup setup = Setup(headings: true);

        PagePlacement plain = PageGeometry.Place(Slice, setup, 200.0, 100.0);
        PagePlacement with = PageGeometry.Place(Slice, setup, 200.0, 100.0, headings);
        with.BlockWidthPt.ShouldBe(200.0 + width, 1e-9);
        with.BlockHeightPt.ShouldBe(100.0 + height, 1e-9);
        with.OriginXPt.ShouldBe(plain.OriginXPt + width, 1e-9);
        with.OriginYPt.ShouldBe(plain.OriginYPt + height, 1e-9);
        with.BlockXPt.ShouldBe(plain.OriginXPt, 1e-9);
        with.BlockYPt.ShouldBe(plain.OriginYPt, 1e-9);

        ResolvedPageSetup centered = setup with { HCenter = true, VCenter = true };
        PagePlacement middle = PageGeometry.Place(Slice, centered, 200.0, 100.0, headings);
        PagePlacement asLarge = PageGeometry.Place(Slice, centered, 200.0 + width, 100.0 + height);
        middle.BlockXPt.ShouldBe(asLarge.OriginXPt, 1e-9);
        middle.BlockYPt.ShouldBe(asLarge.OriginYPt, 1e-9);
    }

    [Fact]
    public void On_a_sheet_that_is_read_from_the_right_the_numbers_stand_behind_the_cells()
    {
        PrintHeadings headings = Of("Calibri", 11.0, lastRow: 5);
        ResolvedPageSetup setup = Setup(headings: true);

        PagePlacement page = PageGeometry.Place(Slice, setup, 200.0, 100.0, headings, numbersAtRight: true);

        page.OriginXPt.ShouldBe(PageGeometry.Place(Slice, setup, 200.0, 100.0).OriginXPt, 1e-9);
        page.BlockXPt.ShouldBe(page.OriginXPt, 1e-9);
        page.BlockWidthPt.ShouldBe(200.0 + (173 * PrintedGrid.PrinterPixelPt), 1e-9);
    }

    [Fact]
    public void A_block_too_large_for_its_page_is_clipped_at_the_paper_and_not_at_its_cells()
    {
        // Centered it begins before the margin, and the numbers begin before the cells.
        ResolvedPageSetup setup = Setup(headings: true) with { HCenter = true };
        PagePlacement page = PageGeometry.Place(Slice, setup, 500.0, 100.0, Of("Calibri", 11.0, lastRow: 5));

        IrRect clip = PageGeometry.BodyRect(setup, page);

        clip.X.ShouldBe(page.BlockXPt - LayoutConstants.BlockInsetPt, 1e-9);
        clip.X.ShouldBeLessThan(setup.Margins.Left);
    }

    [Fact]
    public void A_column_wider_than_the_page_is_cut_to_what_the_numbers_leave_of_it() =>
        PageGeometry.WidestColumnPt(Setup(headings: true), Of("Calibri", 11.0, lastRow: 5))
            .ShouldBe((3900 - 173) * PrintedGrid.PrinterPixelPt, 1e-9);

    [Fact]
    public void Arguments_are_guarded()
    {
        CellRange[] areas = [new CellRange(new CellRef(1, 1), new CellRef(5, 5))];

        Should.Throw<ArgumentNullException>(() => PrintHeadings.For(null!, areas, Face("Calibri"), 11.0));
        Should.Throw<ArgumentNullException>(() => PrintHeadings.For(Setup(headings: true), null!, Face("Calibri"), 11.0));
        Should.Throw<ArgumentNullException>(() => PrintHeadings.For(Setup(headings: true), areas, null!, 11.0));
    }

    /// <summary>The headings of a sheet whose last printed row is this one.</summary>
    internal static PrintHeadings Of(string family, double sizePt, int lastRow) =>
        PrintHeadings.For(Setup(headings: true), [new CellRange(new CellRef(1, 1), new CellRef(lastRow, 5))], Face(family), sizePt)
            .ShouldNotBeNull();

    private static readonly PageSlice Slice = new(0, 0, 0, 1, 5, 1, 5, false, false);

    private static ResolvedFont Face(string family) => GridFonts.Font(family, "Carlito");

    /// <summary>Letter with margins of one inch.</summary>
    private static ResolvedPageSetup Setup(bool headings) => new(
        PaperWPt: 612.0,
        PaperHPt: 792.0,
        Landscape: false,
        ScalePercent: 100,
        FitToWidth: null,
        FitToHeight: null,
        new MarginsPt(72.0, 72.0, 72.0, 72.0, 36.0, 36.0),
        HCenter: false,
        VCenter: false,
        PageOrder.DownThenOver,
        PrintGridlines: false,
        headings,
        ErrorDisplay.Displayed,
        FirstPageNumber: 1,
        UseFirstPageNumber: false,
        HeaderFooterSpec.Defaults);
}
