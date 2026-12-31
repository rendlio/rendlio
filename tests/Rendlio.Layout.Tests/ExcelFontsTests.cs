using System.Globalization;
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

    // The first baseline of a header in Excel's PDF, off the band's edge and in printer pixels (FS-03 §11.4).
    [InlineData("Calibri", 11.0, 88)]
    [InlineData("Arial", 8.0, 62)]
    [InlineData("Arial", 12.0, 93)]
    [InlineData("Arial", 20.0, 155)]
    [InlineData("Times New Roman", 8.0, 63)]
    [InlineData("Times New Roman", 12.0, 94)]
    [InlineData("Times New Roman", 20.0, 157)]
    public void A_printed_line_reaches_above_its_baseline_as_in_Excel_to_two_pixels(string family, double sizePt, int excelPx) =>
        ExcelFonts.Of(new FontKey(family, Bold: false, Italic: false)).PrintedAscentPx(sizePt).ShouldBeInRange(excelPx - 2, excelPx + 2);

    [Fact]
    public void Letters_are_counted_in_whole_pixels_and_in_the_fonts_own_where_it_brings_them()
    {
        ExcelFont calibri = ExcelFonts.Of(new FontKey("Calibri", Bold: false, Italic: false));
        ExcelFont arial = ExcelFonts.Of(new FontKey("Arial", Bold: false, Italic: false));

        // "cell" in Calibri 11: 11 + 13 + 6 + 6 of the display's pixels, where the design widths are 35.9.
        "cell".Sum(letter => calibri.AdvancePx(letter, 11.0)!.Value).ShouldBe(36);

        // Arial 10's own width table has an m of 18 pixels where rounding says 19.
        arial.AdvancePx('m', 10.0).ShouldBe(18);

        calibri.AdvancePx('é', 11.0).ShouldBeNull("the table holds the characters up to U+007E");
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

    [Theory]

    // Column in display pixels, and what is left of it for text: without the padding, and without one pixel
    // more for every four characters it holds, at least two.
    [InlineData(78, 67)]
    [InlineData(156, 145)]
    [InlineData(202, 190)]
    [InlineData(276, 262)]
    [InlineData(650, 629)]
    [InlineData(4, 1)]
    public void The_width_a_text_is_fitted_in_shrinks_with_the_characters_a_column_holds(int columnPx, int expected)
    {
        var grid = new PrintedGrid(DisplayDigitPx: 13, PrintedDigitPx: 13, DisplayLinePx: 34, PrintedLinePx: 34);

        grid.FittingWidthPx(columnPx * PrintedGrid.PrinterPixelPt).ShouldBe(expected);
    }

    [Fact]
    public void A_size_that_is_no_size_is_refused()
    {
        ResolvedFont font = GridFonts.Font("Calibri", "Carlito");

        Should.Throw<ArgumentNullException>(() => PrintedGrid.For(null!, 11.0));
        Should.Throw<ArgumentOutOfRangeException>(() => PrintedGrid.For(font, 0.0));
        Should.Throw<ArgumentOutOfRangeException>(() => PrintedGrid.For(font, double.NaN));
    }
}
