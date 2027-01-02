using System.Globalization;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>FS-03 §2.1's font table and the rules that fill its gaps, against readings from Excel.</summary>
public sealed class ExcelFontsTests
{
    [Theory]

    // Digit on the display and on the printer, an empty row on the display and on the printer, and how much of the
    // display's row is below the baseline.
    [InlineData("Calibri", 11.0, 13, 47, 34, 121, 7)]
    [InlineData("Arial", 10.0, 13, 46, 29, 103, 5)]
    [InlineData("Times New Roman", 12.0, 14, 50, 36, 126, 7)]
    [InlineData("Verdana", 10.0, 15, 53, 29, 108, 5)]

    // Stands higher than its em with half of its leading, and has that twice.
    [InlineData("Yu Gothic", 11.0, 14, 51, 43, 154, 12)]

    // What Microsoft's own templates and themes are written in. Gill Sans MT states its heights for every size by itself.
    [InlineData("Gill Sans MT", 11.0, 13, 46, 37, 138, 9)]
    [InlineData("Franklin Gothic Book", 11.0, 15, 54, 35, 124, 8)]
    [InlineData("Franklin Gothic Demi", 11.0, 15, 54, 35, 124, 8)]
    [InlineData("Tw Cen MT", 11.0, 14, 51, 33, 113, 6)]
    [InlineData("Posterama", 9.0, 14, 50, 29, 101, 6)]
    [InlineData("Avenir Next LT Pro", 11.0, 15, 53, 34, 120, 7)]
    [InlineData("Univers", 11.0, 14, 51, 34, 122, 7)]
    [InlineData("Century Schoolbook", 11.0, 14, 51, 33, 119, 6)]
    [InlineData("Seaford", 11.0, 14, 49, 33, 123, 6)]
    [InlineData("Neue Haas Grotesk Text Pro", 11.0, 17, 61, 33, 121, 6)]
    [InlineData("Arial Nova", 11.0, 14, 51, 33, 119, 6)]
    [InlineData("Arial Nova Light", 11.0, 14, 51, 33, 119, 6)]
    public void The_grid_of_a_font_is_the_one_Excel_makes(
        string family, double sizePt, int digitPx, int printedDigitPx, int linePx, int printedLinePx, int descentPx) =>
        PrintedGrid.For(GridFonts.Font(family, "Carlito"), sizePt)
            .ShouldBe(new PrintedGrid(digitPx, printedDigitPx, linePx, printedLinePx) { DisplayDescentPx = descentPx });

    [Theory]

    // On a page of 66 %, 11 pt are 7.25 pt and not 7.26; 11 pt at 90 % are 9.9 pt whichever way the product is rounded.
    [InlineData(11.0 * 0.66, 60)]
    [InlineData(7.26, 60)]
    [InlineData(7.3, 61)]
    [InlineData(11.0 * 0.9, 83)]
    [InlineData(0.01, 1)]
    public void A_size_counts_in_twentieths_of_a_point(double sizePt, int printedPx) =>
        ExcelFont.EmPx(sizePt, PrintedGrid.PrinterDpi).ShouldBe(printedPx);

    [Fact]
    public void The_table_is_keyed_on_the_family_the_file_names_and_not_on_the_face_that_is_drawn()
    {
        ExcelFont calibri = ExcelFonts.Of(GridFonts.Font("Calibri", "Carlito"));

        ExcelFonts.Of(GridFonts.Font("Calibri", "Liberation Sans")).ShouldBeSameAs(calibri);
        ExcelFonts.Of(new FontKey(" calibri ", Bold: false, Italic: false)).ShouldBeSameAs(calibri);
    }

    [Fact]
    public void A_family_Windows_does_not_know_is_Arial()
    {
        // Measured with a made-up name: Excel's columns and rows are Arial's.
        ExcelFont arial = ExcelFonts.Of(new FontKey("Arial", Bold: false, Italic: false));

        ExcelFonts.Of(new FontKey("No Such Family", Bold: false, Italic: false)).ShouldBeSameAs(arial);
        ExcelFonts.Of(GridFonts.Font("No Such Family", "Carlito")).ShouldBeSameAs(arial);
    }

    [Fact]
    public void A_family_the_run_really_has_is_measured_from_its_own_file()
    {
        // The bytes are Carlito's, which is Calibri to the unit: under a name the table does not have, the
        // file has to give what the table says of Calibri.
        ResolvedFont own = GridFonts.Font("A Face Of Its Own", "A Face Of Its Own");

        PrintedGrid.For(own, 11.0).ShouldBe(PrintedGrid.For(GridFonts.Font("Calibri", "Carlito"), 11.0));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    public void The_table_reads_the_same_under_any_culture(string culture)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            ExcelFonts.TryGet(new FontKey("CALIBRI", Bold: true, Italic: true), out ExcelFont? font).ShouldBeTrue();
            font!.Line(11.0).ShouldBe(new ExcelLine(34, 7));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Every_family_of_the_table_has_letter_widths_and_a_line_at_every_size()
    {
        ExcelFonts.Families.Count().ShouldBeGreaterThan(50);
        foreach (string family in ExcelFonts.Families)
        {
            ExcelFonts.TryGet(new FontKey(family, Bold: false, Italic: false), out ExcelFont? font).ShouldBeTrue(family);
            foreach (double sizePt in (double[])[1.0, 7.5, 8.0, 11.0, 26.0, 409.0])
            {
                font!.DigitPx(sizePt).ShouldBeGreaterThan(0, family);
                font.Line(sizePt).HeightPx.ShouldBeGreaterThan(font.Line(sizePt).DescentPx, family);
                font.PrintedLinePx(sizePt).ShouldBeGreaterThan(0, family);
            }
        }
    }

    [Theory]

    // The first baseline of a header in Excel's PDF, off the band's edge and in printer pixels (FS-03 §11.4). That of a cell
    // stands four pixels lower: the last two are read off texts at the top of their cells, in a font with a leading.
    [InlineData("Calibri", 11.0, 88)]
    [InlineData("Arial", 8.0, 62)]
    [InlineData("Arial", 12.0, 93)]
    [InlineData("Arial", 20.0, 155)]
    [InlineData("Times New Roman", 8.0, 63)]
    [InlineData("Times New Roman", 12.0, 94)]
    [InlineData("Times New Roman", 20.0, 157)]
    [InlineData("Yu Gothic", 8.0, 76)]
    [InlineData("Yu Gothic", 11.0, 105)]
    public void A_printed_line_reaches_above_its_baseline_as_in_Excel(string family, double sizePt, int excelPx) =>
        ExcelFonts.Of(new FontKey(family, Bold: false, Italic: false)).PrintedAscentPx(sizePt).ShouldBe(excelPx);

    [Theory]

    // The height of an empty row, or the step from line to line of a text of three, in Excel's PDF. The design values of
    // Gill Sans MT make 85 of the first.
    [InlineData("Gill Sans MT", 8.0, 105)]
    [InlineData("Gill Sans MT", 12.0, 150)]
    [InlineData("Gill Sans MT", 16.0, 197)]
    [InlineData("Franklin Gothic Book", 16.0, 176)]
    [InlineData("MS Gothic", 11.0, 102)]
    [InlineData("Yu Gothic", 16.0, 219)]

    // A font states its heights up to an em of 254 pixels, which is 30 pt here. From there on the design holds: a line of
    // Gill Sans MT is lower in 31 pt than in 30, and one of Posterama a seventh higher.
    [InlineData("Gill Sans MT", 30.0, 364)]
    [InlineData("Gill Sans MT", 31.0, 307)]
    [InlineData("Gill Sans MT", 72.0, 704)]
    [InlineData("Posterama", 30.0, 316)]
    [InlineData("Posterama", 31.0, 362)]
    public void A_printed_line_is_as_high_as_in_Excel(string family, double sizePt, int excelPx) =>
        ExcelFonts.Of(new FontKey(family, Bold: false, Italic: false)).PrintedLinePx(sizePt).ShouldBe(excelPx);

    [Fact]
    public void Letters_are_counted_in_whole_pixels_and_in_the_fonts_own_where_it_brings_them()
    {
        ExcelFont calibri = ExcelFonts.Of(new FontKey("Calibri", Bold: false, Italic: false));
        ExcelFont arial = ExcelFonts.Of(new FontKey("Arial", Bold: false, Italic: false));

        // "cell" in Calibri 11: 11 + 13 + 6 + 6 of the display's pixels, where the design widths are 35.9.
        "cell".Sum(letter => calibri.AdvancePx(letter, 11.0)!.Value).ShouldBe(36);

        // Arial 10's own width table has an m of 18 pixels where rounding says 19.
        arial.AdvancePx('m', 10.0).ShouldBe(18);

        calibri.AdvancePx('\u0007', 11.0).ShouldBeNull();
    }

    [Theory]

    // Printer pixels from the first letter of the text to the end of its last, in Excel's own PDF.
    [InlineData("Times New Roman", "", 8.0, "Advertisement", 392)]
    [InlineData("Times New Roman", "", 9.0, "Advertisement", 439)]
    [InlineData("Times New Roman", "", 6.0, "Advertisement", 289)]
    [InlineData("Times New Roman", "", 8.0, "(;~|)", 111)]
    [InlineData("Times New Roman", "b", 7.2, "Advertisement", 374)]
    [InlineData("Arial", "", 6.0, "Advertisement", 320)]
    [InlineData("Arial", "b", 8.0, "Advertisement", 461)]
    [InlineData("Verdana", "", 10.0, "Advertisement", 607)]
    [InlineData("Calibri", "", 11.0, "Advertisement", 554)]

    // A family without a bold face: Windows thickens the letters, and each is a pixel wider.
    [InlineData("Microsoft Sans Serif", "b", 8.0, "Advertisement", 441)]
    [InlineData("Calibri Light", "b", 11.0, "Advertisement", 551)]
    public void A_text_is_as_wide_on_the_printer_as_Excel_prints_it(string family, string style, double sizePt, string text, int excelPx)
    {
        ExcelFont font = ExcelFonts.Of(new FontKey(family, Bold: style == "b", Italic: false));

        text.Sum(letter => font.PrintedAdvancePx(letter, sizePt)!.Value).ShouldBe(excelPx);
    }

    [Theory]

    // The step from digit to digit in Excel's own PDF, on pages of 79, 45 and 25 %.
    [InlineData("Times New Roman", "", 9.48, 40)]
    [InlineData("Times New Roman", "", 3.0, 12)]
    [InlineData("Arial", "", 4.5, 21)]
    [InlineData("Microsoft Sans Serif", "b", 7.9, 38)]
    [InlineData("Microsoft Sans Serif", "b", 2.5, 13)]

    // Three bolds that Windows makes, as the columns of a workbook with that first font have them.
    [InlineData("Dotum", "b", 10.0, 49)]
    [InlineData("Gulim", "b", 9.0, 44)]
    [InlineData("Batang", "b", 12.0, 60)]
    public void A_digit_is_as_wide_on_the_printer_as_Excel_prints_it(string family, string style, double sizePt, int excelPx) =>
        ExcelFonts.Of(new FontKey(family, Bold: style == "b", Italic: false)).PrintedDigitPx(sizePt).ShouldBe(excelPx);

    [Theory]

    // What Windows' GetCharWidth32 gives for the ten digits at 11 pt: the 0 of Corbel has 47 pixels, upright and bold, and
    // others have more, the 4 upright and the 6 in bold.
    [InlineData(false, 47, '4', 48)]
    [InlineData(true, 47, '6', 51)]
    public void The_widest_digit_need_not_be_the_zero(bool bold, int zeroPx, char widest, int widestPx)
    {
        ExcelFont corbel = ExcelFonts.Of(new FontKey("Corbel", bold, Italic: false));

        corbel.PrintedAdvancePx('0', 11.0).ShouldBe(zeroPx);
        corbel.PrintedAdvancePx(widest, 11.0).ShouldBe(widestPx);
        corbel.PrintedDigitPx(11.0).ShouldBe(widestPx);
    }

    [Theory]

    // An em of 254 pixels is the last with widths of the font's own; from 255 on the design width is rounded. Both as
    // Windows' GetCharWidth32 gives them for this font.
    [InlineData(30.48, 71)]
    [InlineData(30.6, 75)]
    public void The_widths_of_the_font_itself_hold_up_to_the_last_em_of_the_table(double sizePt, int windowsPx) =>
        ExcelFonts.Of(new FontKey("Century Gothic", Bold: false, Italic: false)).PrintedAdvancePx('!', sizePt).ShouldBe(windowsPx);

    [Fact]
    public void Every_face_of_the_table_has_printed_widths_near_its_design_at_every_size()
    {
        // The farthest is the ~ of Microsoft Sans Serif, 10 pixels off at an em of 40.
        foreach (string family in ExcelFonts.Families)
        {
            foreach ((bool bold, bool italic) in (ReadOnlySpan<(bool, bool)>)[(false, false), (true, false), (false, true), (true, true)])
            {
                ExcelFont font = ExcelFonts.Of(new FontKey(family, bold, italic));
                foreach (double sizePt in (double[])[0.5, 1.0, 3.0, 6.0, 8.0, 11.0, 24.0, 30.4, 30.6, 409.0])
                {
                    int em = ExcelFont.EmPx(sizePt, PrintedGrid.PrinterDpi);
                    for (int letter = ' '; letter < ' ' + font.Advances.Length; letter++)
                    {
                        double design = font.Advances[letter - ' '] * em / 2048.0;
                        Math.Abs(font.PrintedAdvancePx(letter, sizePt)!.Value - design)
                            .ShouldBeLessThan(11.0, $"{family} {(char)letter} at {sizePt} pt");
                    }
                }
            }
        }
    }

    [Fact]
    public void A_character_beside_ASCII_is_as_wide_as_in_the_font_the_cell_names()
    {
        ExcelFont narrow = Regular("Aptos Narrow");

        // Aptos Narrow's own en dash has 852 units of the em's 2048, and its stand-in's has 1020.
        narrow.AdvancePx('–', 11.0).ShouldBe(11);
        narrow.PrintedAdvancePx('–', 11.0).ShouldBe(38);

        // An accented letter is as wide as its own letter, in the widths that a font brings for a size too.
        ExcelFont arial = Regular("Arial");
        arial.AdvancePx('é', 10.0).ShouldBe(arial.AdvancePx('e', 10.0));
        arial.PrintedAdvancePx('é', 10.0).ShouldBe(arial.PrintedAdvancePx('e', 10.0));

        // What the font does not have is another font's.
        narrow.AdvancePx('漢', 11.0).ShouldBeNull();
        Regular("Arial").AdvancePx('\u0378', 11.0).ShouldBeNull("no font has it");
    }

    [Theory]

    // The widest digits of the sheet's font and of the cell's, the width of a text, and the narrowest column that Excel
    // sets it in one line in when it fits the row: display pixels, each found column by column.
    [InlineData(7, 7, 48, 55)]
    [InlineData(7, 13, 362, 383)]
    [InlineData(7, 26, 180, 201)]
    [InlineData(7, 43, 294, 327)]
    [InlineData(10, 33, 576, 609)]
    [InlineData(13, 7, 48, 55)]
    [InlineData(13, 10, 169, 179)]
    [InlineData(13, 13, 362, 377)]
    [InlineData(13, 17, 286, 302)]
    [InlineData(13, 33, 576, 606)]
    [InlineData(17, 14, 385, 399)]
    [InlineData(17, 43, 747, 780)]
    public void A_text_has_one_line_from_the_column_on_from_which_Excel_gives_it_one(int digitPx, int cellDigitPx, int textPx, int columnPx)
    {
        PrintedGrid grid = Square(digitPx);

        grid.FittingWidthPx(columnPx, cellDigitPx, indentPx: 0).ShouldBeGreaterThanOrEqualTo(textPx);
        grid.FittingWidthPx(columnPx - 1, cellDigitPx, indentPx: 0).ShouldBeLessThan(textPx);

        // An indent takes as much as a padding does.
        grid.FittingWidthPx(columnPx + 18, cellDigitPx, indentPx: 18).ShouldBe(
            grid.FittingWidthPx(columnPx, cellDigitPx, indentPx: 0));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(0)]
    public void A_column_narrower_than_its_padding_has_a_pixel_for_its_text(int columnPx) =>
        Square(13).FittingWidthPx(columnPx, cellDigitPx: 13, indentPx: 40).ShouldBe(1);

    [Theory]

    // The height of a row in Excel, in display pixels, that holds one cell of this font and size: plain, raised, lowered,
    // with one accounting underline and with two.
    [InlineData("Calibri", 8.0, 25, 28, 27, 28, 28)]
    [InlineData("Calibri", 11.0, 34, 38, 40, 40, 37)]
    [InlineData("Calibri", 20.0, 61, 69, 69, 70, 70)]
    [InlineData("Arial", 8.0, 24, 28, 28, 27, 27)]
    [InlineData("Arial", 11.0, 33, 36, 39, 39, 36)]
    [InlineData("Arial", 20.0, 58, 66, 70, 67, 64)]
    [InlineData("Arial", 36.0, 106, 125, 126, 124, 118)]
    [InlineData("Times New Roman", 11.0, 33, 38, 39, 36, 36)]
    [InlineData("Times New Roman", 36.0, 107, 124, 127, 119, 122)]
    [InlineData("Courier New", 11.0, 34, 40, 40, 39, 39)]
    [InlineData("Aptos Narrow", 11.0, 34, 38, 40, 37, 37)]
    [InlineData("Aptos Narrow", 36.0, 110, 124, 124, 116, 116)]
    [InlineData("Verdana", 20.0, 59, 66, 69, 68, 65)]
    [InlineData("Comic Sans MS", 11.0, 39, 43, 39, 45, 45)]
    [InlineData("Comic Sans MS", 36.0, 127, 139, 127, 148, 145)]
    public void A_line_makes_room_for_what_is_raised_lowered_or_underlined_as_Excel_does(
        string family, double sizePt, int plain, int raised, int lowered, int once, int twice)
    {
        ExcelFont font = Regular(family);

        Height(VertAlignKind.Baseline, UnderlineKind.None).ShouldBe(plain);
        Height(VertAlignKind.Superscript, UnderlineKind.None).ShouldBe(raised);
        Height(VertAlignKind.Subscript, UnderlineKind.None).ShouldBe(lowered);
        Height(VertAlignKind.Baseline, UnderlineKind.SingleAccounting).ShouldBe(once);
        Height(VertAlignKind.Baseline, UnderlineKind.DoubleAccounting).ShouldBe(twice);

        // No other underline needs any, and that of lowered text no more than that of other text.
        Height(VertAlignKind.Baseline, UnderlineKind.Single).ShouldBe(plain);
        Height(VertAlignKind.Baseline, UnderlineKind.Double).ShouldBe(plain);
        Height(VertAlignKind.Subscript, UnderlineKind.SingleAccounting).ShouldBe(once);

        int Height(VertAlignKind raise, UnderlineKind underline) => font.Line(sizePt, raise, underline).HeightPx;
    }

    [Fact]
    public void What_marked_text_adds_stands_above_the_baseline_or_below_it()
    {
        ExcelFont calibri = Regular("Calibri");
        ExcelLine plain = calibri.Line(11.0);

        calibri.Line(11.0, VertAlignKind.Superscript, UnderlineKind.None).DescentPx.ShouldBe(plain.DescentPx);
        calibri.Line(11.0, VertAlignKind.Subscript, UnderlineKind.None).DescentPx.ShouldBe(plain.DescentPx + 3, "half of six");
        calibri.Line(11.0, VertAlignKind.Baseline, UnderlineKind.SingleAccounting).DescentPx.ShouldBe(plain.DescentPx + 6);

        // Raised text with such a line stands higher than without one.
        ExcelLine both = calibri.Line(11.0, VertAlignKind.Superscript, UnderlineKind.SingleAccounting);
        both.DescentPx.ShouldBe(plain.DescentPx + 6);
        both.HeightPx.ShouldBe(51, "Excel's height");
    }

    [Theory]

    // Where the accounting underline lies in Excel's own PDF, in printer pixels below the baseline: the upper and the
    // lower edge of one line, and the same of both of two.
    [InlineData("Calibri", 11.0, 25, 31, 25, 31, 37, 43)]
    [InlineData("Calibri", 24.0, 54, 67, 54, 67, 80, 93)]
    [InlineData("Arial", 8.0, 15, 20, 15, 18, 21, 24)]
    [InlineData("Arial", 11.0, 20, 27, 20, 25, 30, 35)]
    [InlineData("Arial", 36.0, 64, 86, 64, 80, 96, 112)]
    [InlineData("Times New Roman", 12.0, 24, 29, 24, 30, 36, 42)]
    [InlineData("Aptos Narrow", 11.0, 25, 27, 25, 27, 29, 31)]
    [InlineData("Aptos Narrow", 36.0, 82, 89, 82, 89, 96, 103)]
    [InlineData("Segoe UI", 11.0, 24, 29, 24, 29, 34, 39)]
    [InlineData("Courier New", 11.0, 25, 29, 25, 29, 38, 42)]
    [InlineData("Courier New", 36.0, 90, 102, 90, 102, 131, 143)]
    public void An_accounting_underline_lies_on_the_printed_page_where_Excel_draws_it(
        string family, double sizePt, int top, int foot, int firstTop, int firstFoot, int secondTop, int secondFoot)
    {
        ExcelFont font = Regular(family);

        AccountingRule one = font.PrintedRule(sizePt, UnderlineKind.SingleAccounting);
        one.TopPx.ShouldBeInRange(top - 1, top + 1);
        one.HeightPx.ShouldBe(foot - top);

        AccountingRule two = font.PrintedRule(sizePt, UnderlineKind.DoubleAccounting);
        two.TopPx.ShouldBe(one.TopPx);
        two.HeightPx.ShouldBe(firstFoot - firstTop);
        two.StepPx.ShouldBeInRange(secondTop - firstTop - 1, secondTop - firstTop);
        (secondFoot - secondTop).ShouldBe(firstFoot - firstTop, "both are as high in Excel");

        font.PrintedUnderlinePx(sizePt, UnderlineKind.SingleAccounting).ShouldBe(one.RoomPx);
        font.PrintedUnderlinePx(sizePt, UnderlineKind.Double).ShouldBe(0);
    }

    [Fact]
    public void A_line_of_two_texts_reaches_as_high_as_the_one_and_as_deep_as_the_other()
    {
        var high = new ExcelLine(HeightPx: 38, DescentPx: 7);
        var deep = new ExcelLine(HeightPx: 40, DescentPx: 13);

        high.With(deep).ShouldBe(new ExcelLine(31 + 13, 13));
        deep.With(high).ShouldBe(high.With(deep));
        high.With(default).ShouldBe(high);
    }

    [Fact]
    public void A_size_that_is_no_size_is_refused()
    {
        ResolvedFont font = GridFonts.Font("Calibri", "Carlito");

        Should.Throw<ArgumentNullException>(() => PrintedGrid.For(null!, 11.0));
        Should.Throw<ArgumentOutOfRangeException>(() => PrintedGrid.For(font, 0.0));
        Should.Throw<ArgumentOutOfRangeException>(() => PrintedGrid.For(font, double.NaN));
    }

    private static ExcelFont Regular(string family) => ExcelFonts.Of(new FontKey(family, Bold: false, Italic: false));

    /// <summary>A display and a printer with one pixel size, so that a width in printer pixels says its display pixels.</summary>
    private static PrintedGrid Square(int digitPx) => new(digitPx, digitPx, DisplayLinePx: 34, PrintedLinePx: 34);
}
