using System.Globalization;
using System.Text;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.1: which numbers fit their column and what stands in the cell when one does not. The columns of
/// <c>spec/fixtures/LAY/number-room</c> stand a few pixels before and behind the edge, and Excel's own print of
/// it says which is which.
/// </summary>
public sealed class NumberRoomTests
{
    private const string Directory = "spec/fixtures/LAY/number-room";

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void Every_cell_shows_what_Excel_prints(string culture)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
            JsonProperty[] sheets = [.. answers.RootElement.GetProperty("sheets").EnumerateObject()];

            LayoutEngineRunResult run = LayoutEngineRun.Layout("LAY/number-room");

            run.Result.Ir.Pages.Count.ShouldBe(sheets.Length);
            for (int page = 0; page < sheets.Length; page++)
            {
                string[] excel = [.. sheets[page].Value.EnumerateArray()
                    .Select(static row => string.Join('|', row.EnumerateArray().Select(static cell => cell.GetString())))];
                string[] ours = Cells(run.Result.Ir.Pages[page], excel.Length, excel[0].Count(static c => c == '|') + 1);

                // A number in a merged range stands over an inner edge: which side a digit falls on says nothing.
                bool merged = sheets[page].NameEquals("Merged");
                ours.Select(row => merged ? row.Replace("|", string.Empty, StringComparison.Ordinal) : row)
                    .ShouldBe(excel.Select(row => merged ? row.Replace("|", string.Empty, StringComparison.Ordinal) : row), sheets[page].Name);
            }

            // Excel does the same, so there is nothing to report.
            run.Report.Features.ShouldNotContain(static feature => feature.Id == Features.F_NUM_HashFill);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("LAY/hash-hinting-budget")]
    [InlineData("CHT/date-axis")]
    public void A_column_Excel_fitted_to_its_dates_shows_them(string fixture)
    {
        string[] drawn = [.. LayoutEngineRun.Layout(fixture).Result.Ir.Pages
            .SelectMany(static page => page.Ops).OfType<IrTextOp>().Select(static op => op.Unicode)];

        drawn.Count(static text => text.StartsWith("20", StringComparison.Ordinal) && text.Length == 10).ShouldBeGreaterThanOrEqualTo(18);
        drawn.ShouldNotContain(static text => text.Contains('#', StringComparison.Ordinal));
    }

    /// <summary>What Excel prints for 1234567 in Calibri 11, turned either way, in rows of these heights.</summary>
    /// <param name="heightPx">The height of the row in printer pixels.</param>
    /// <param name="at30">At 30 degrees: how many hashes, 0 for the number itself, 9 for a shorter form of it.</param>
    /// <param name="at45">The same at 45 degrees.</param>
    /// <param name="at60">The same at 60 degrees.</param>
    /// <param name="at90">The same at 90 degrees.</param>
    [Theory]
    [InlineData(99, 1, 1, 1, 1)]
    [InlineData(112, 1, 1, 1, 1)]
    [InlineData(124, 1, 1, 1, 2)]
    [InlineData(137, 1, 1, 1, 2)]
    [InlineData(149, 1, 1, 2, 2)]
    [InlineData(162, 2, 2, 2, 2)]
    [InlineData(174, 3, 2, 2, 3)]
    [InlineData(186, 3, 3, 3, 3)]
    [InlineData(199, 4, 3, 3, 3)]
    [InlineData(211, 4, 3, 3, 3)]
    [InlineData(224, 9, 4, 4, 4)]
    [InlineData(249, 9, 5, 4, 4)]
    [InlineData(261, 9, 9, 9, 9)]
    [InlineData(274, 0, 9, 9, 9)]
    [InlineData(311, 0, 9, 9, 9)]
    [InlineData(323, 0, 0, 9, 9)]
    [InlineData(336, 0, 0, 9, 9)]
    [InlineData(348, 0, 0, 0, 9)]
    [InlineData(361, 0, 0, 0, 0)]
    public void A_turned_number_needs_the_height_Excel_wants_for_it(int heightPx, int at30, int at45, int at60, int at90)
    {
        const double Pixel = 72.0 / 600.0;
        ExcelFont font = ExcelFonts.Of(new FontKey("Calibri", Bold: false, Italic: false));
        IReadOnlyList<OutSegment> number = [new OutText("1234567")];

        foreach ((int degrees, int excel) in ((int, int)[])[(30, at30), (45, at45), (60, at60), (90, at90)])
        {
            foreach (int turned in (int[])[degrees, -degrees])
            {
                var room = NumberRoom.OfTurned(font, italic: false, 11.0, heightPx * Pixel, turned, scale: 1.0);

                room.Holds(number, indentPt: 0.0, NoAdvance).ShouldBe(excel == 0, $"{turned} degrees");
                if (excel is > 0 and < 9)
                {
                    room.Hashes(number, atLeastOne: true, NoAdvance).ShouldBe([new OutText(new string('#', excel))], $"{turned} degrees");
                }
            }
        }
    }

    /// <summary>The count of the hashes Excel prints for a number under another code than <c>General</c>.</summary>
    /// <param name="degrees">The angle.</param>
    /// <param name="rowHeightPt">The height of the row.</param>
    /// <param name="count">The count.</param>
    [Theory]
    [InlineData(80, 15, 2)]
    [InlineData(80, 21.857, 3)]
    [InlineData(80, 30, 5)]
    [InlineData(80, 37.714, 6)]
    [InlineData(-90, 37.714, 6)]
    [InlineData(10, 15, 0)]
    public void A_row_too_low_for_a_turned_number_holds_as_many_hashes_as_Excel_prints(int degrees, double rowHeightPt, int count)
    {
        ExcelFont font = ExcelFonts.Of(new FontKey("Calibri", Bold: false, Italic: false));
        IReadOnlyList<OutSegment> hashes = NumberRoom.OfTurned(font, italic: false, 11.0, rowHeightPt, degrees, scale: 1.0)
            .Hashes([new OutText("1234.57")], atLeastOne: false, NoAdvance);

        hashes.ShouldBe(count == 0 ? [] : [new OutText(new string('#', count))]);
    }

    [Theory]

    // Seven digits of the font and the margin the column has to leave, in printer pixels: Excel's own edges.
    [InlineData("Calibri", 11.0, "", 7 * 47, 28)]
    [InlineData("Arial", 10.0, "", 7 * 46, 28)]
    [InlineData("Times New Roman", 12.0, "", 7 * 50, 30)]
    [InlineData("Calibri", 9.0, "", 7 * 38, 24)]
    [InlineData("Verdana", 10.0, "", 7 * 53, 32)]
    [InlineData("Calibri", 14.0, "b", 7 * 59, 34)]
    [InlineData("Calibri", 20.0, "", 7 * 85, 48)]

    // An italic number needs room for its overhang.
    [InlineData("Calibri", 11.0, "i", 7 * 47, 28 + 17)]
    [InlineData("Times New Roman", 12.0, "bi", 7 * 50, 30 + 18)]
    [InlineData("Calibri", 16.0, "i", 7 * 67, 38 + 25)]
    public void The_margin_follows_the_cells_own_font(string family, double sizePt, string slope, int textPx, int marginPx)
    {
        IReadOnlyList<OutSegment> number = [new OutText("1234567")];
        bool italic = slope.EndsWith('i');
        NumberRoom Room(int px) => NumberRoom.Of(
            ExcelFonts.Of(new FontKey(family, slope.StartsWith('b'), italic)), italic, sizePt, px * PrintedGrid.PrinterPixelPt, scale: 1.0);

        Room(textPx + marginPx).Holds(number, 0.0, NoAdvance).ShouldBeTrue();
        Room(textPx + marginPx - 1).Holds(number, 0.0, NoAdvance).ShouldBeFalse();

        // An indent is part of what has to fit; the hashes that take the number's place do not know it.
        Room(textPx + marginPx).Holds(number, PrintedGrid.PrinterPixelPt, NoAdvance).ShouldBeFalse();
    }

    [Theory]

    // The narrowest column, in printer pixels, that shows the number on a page of this scale; one pixel less is ####.
    [InlineData("Times New Roman", 12.0, "", 0.45, "1234567", 177)]
    [InlineData("Times New Roman", 12.0, "", 0.25, "1234567", 94)]
    [InlineData("Times New Roman", 12.0, "", 0.25, "1234567m", 114)]
    [InlineData("Arial", 10.0, "", 0.25, "1234567m", 110)]
    [InlineData("Georgia", 9.0, "", 0.45, "1234567m", 172)]
    [InlineData("Microsoft Sans Serif", 10.0, "b", 0.25, "1234567", 103)]
    [InlineData("Microsoft Sans Serif", 10.0, "b", 0.25, "1234567m", 121)]
    public void A_number_on_a_scaled_page_fits_the_column_it_fits_in_Excel(
        string family, double sizePt, string style, double scale, string number, int narrowestPx)
    {
        NumberRoom Room(int px) => NumberRoom.Of(
            ExcelFonts.Of(new FontKey(family, Bold: style == "b", Italic: false)), italic: false, sizePt, px * PrintedGrid.PrinterPixelPt / scale, scale);

        Room(narrowestPx).Holds([new OutText(number)], 0.0, NoAdvance).ShouldBeTrue();
        Room(narrowestPx - 1).Holds([new OutText(number)], 0.0, NoAdvance).ShouldBeFalse();
    }

    [Fact]
    public void A_character_the_table_does_not_hold_counts_as_wide_as_it_is_drawn()
    {
        var room = NumberRoom.Of(
            ExcelFonts.Of(new FontKey("Calibri", Bold: false, Italic: false)),
            italic: false,
            11.0,
            (94 + 50 + 28) * PrintedGrid.PrinterPixelPt,
            scale: 1.0);

        room.Holds([new OutText("12漢")], 0.0, static _ => 6.0).ShouldBeTrue();
        room.Holds([new OutText("12漢")], 0.0, static _ => 6.12).ShouldBeFalse();

        // The euro sign of Calibri is in the table: 47 pixels.
        room.Holds([new OutText("12€")], 0.0, NoAdvance).ShouldBeTrue();
    }

    [Fact]
    public void A_number_that_begins_with_a_skip_leaves_the_first_hash_out()
    {
        var room = NumberRoom.Of(
            ExcelFonts.Of(new FontKey("Calibri", Bold: false, Italic: false)), italic: false, 11.0, 40.0, scale: 1.0);

        // 333 pixels less 28 hold six hashes of 46.
        room.Hashes([new OutText("1234567")], atLeastOne: false, NoAdvance).ShouldBe([new OutText("######")]);
        room.Hashes([new OutSkip('('), new OutText("1,234.56")], atLeastOne: false, NoAdvance)
            .ShouldBe([new OutSkip('#'), new OutText("#####")]);
    }

    private static double NoAdvance(Rune character) =>
        throw new InvalidOperationException($"The table holds {character}.");

    /// <summary>The page's characters by the cell they stand in, a row to a string.</summary>
    private static string[] Cells(IrPage page, int rows, int columns)
    {
        IrLineOp[] grid = [.. page.Ops.OfType<IrLineOp>().Where(static line => line.WidthPt == LayoutConstants.GridlineWidthPt)];
        double[] lefts = [.. grid.Where(static line => line.X1 == line.X2).Select(static line => line.X1).Distinct().Order()];
        double[] tops = [.. grid.Where(static line => line.Y1 == line.Y2).Select(static line => line.Y1).Distinct().Order()];

        string[,] cells = new string[rows, columns];
        foreach (IrTextOp op in page.Ops.OfType<IrTextOp>())
        {
            double x = op.XPt;
            foreach ((char character, IrGlyph glyph) in op.Unicode.Zip(op.Glyphs))
            {
                int column = lefts.Count(edge => edge <= x + (glyph.AdvPt / 2) - LayoutConstants.BlockInsetPt) - 1;
                int row = tops.Count(edge => edge <= op.YBaselinePt) - 1;
                cells[row, column] += character == ' ' ? string.Empty : character;
                x += glyph.AdvPt;
            }
        }

        return [.. Enumerable.Range(0, rows).Select(row =>
            string.Join('|', Enumerable.Range(0, columns).Select(column => cells[row, column])))];
    }
}
