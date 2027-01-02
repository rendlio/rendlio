using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8 against Excel's own pages: where the text of a cell stands, in pixels of the printer. The numbers were read off
/// pages Excel 16.0.20625 exported from the workbooks of <c>tools/oracle-probe/fs03-cell-text.py</c>.
/// </summary>
public sealed class CellTextOnPaperTests
{
    private const double Px = PrintedGrid.PrinterPixelPt;

    /// <summary>What two readings of the same place may differ by: Excel's own positions are whole pixels.</summary>
    private const double Pixel = 1.01;

    /// <summary>The columns of the probe, 658 pixels wide.</summary>
    private const double FourteenChars = 14.0;

    private static readonly CellAlignment Plain = CellAlignment.Default;

    [Theory]
    [InlineData("Calibri", 11, 100, 16, 280, 537)]
    [InlineData("Calibri", 24, 100, 30, 218, 398)]
    [InlineData("Arial", 10, 100, 16, 280, 536)]
    [InlineData("Times New Roman", 12, 100, 17, 272, 519)]
    [InlineData("Calibri", 11, 60, 11, 170, 321)]
    [InlineData("Arial", 10, 60, 11, 169, 320)]
    [InlineData("Calibri", 24, 60, 20, 132, 237)]
    public void A_word_begins_where_Excel_begins_it(string family, double size, int scale, int left, int centred, int right)
    {
        Start(HorizontalAlignment.Left).ShouldBe(left, Pixel);
        Start(HorizontalAlignment.Center).ShouldBe(centred, Pixel);
        Start(HorizontalAlignment.Right).ShouldBe(right, Pixel);

        double Start(HorizontalAlignment horizontal) =>
            Print(scale, FourteenChars, 60, new Spec("A1", "Hn", Plain with { Horizontal = horizontal }, Font(family, size))).Words[0].LeftPx;
    }

    [Theory]
    [InlineData("Calibri", 11, 100, 16, 278, 541)]
    [InlineData("Calibri", 24, 100, 30, 216, 402)]
    [InlineData("Times New Roman", 12, 100, 17, 270, 523)]
    [InlineData("Calibri", 11, 60, 11, 168, 325)]
    [InlineData("Calibri", 24, 60, 20, 130, 241)]
    public void In_a_cell_that_wraps_it_ends_four_pixels_nearer_to_the_right_edge(
        string family, double size, int scale, int left, int centred, int right)
    {
        Start(HorizontalAlignment.Left).ShouldBe(left, Pixel);
        Start(HorizontalAlignment.Center).ShouldBe(centred, Pixel);
        Start(HorizontalAlignment.Right).ShouldBe(right, Pixel);

        double Start(HorizontalAlignment horizontal) =>
            Print(scale, FourteenChars, 60, new Spec("A1", "Hn\nHn", Plain with { Horizontal = horizontal, WrapText = true }, Font(family, size)))
                .Words[0].LeftPx;
    }

    [Theory]
    [InlineData(100, 79)]
    [InlineData(60, 74)]
    public void An_indent_is_63_pixels_of_the_page_at_every_scale(int scale, int left) =>
        Print(scale, FourteenChars, 60, new Spec("A1", "Hn", Plain with { Horizontal = HorizontalAlignment.Left, Indent = 1 }))
            .Words[0].LeftPx.ShouldBe(left, Pixel);

    [Theory]
    [InlineData("Calibri", 11, 100, 33.1)]
    [InlineData("Calibri", 24, 100, 66.3)]
    [InlineData("Arial", 10, 100, 32.6)]
    [InlineData("Times New Roman", 12, 100, 32.9)]
    [InlineData("Calibri", 11, 60, 17.7)]
    [InlineData("Calibri", 24, 60, 38.2)]
    public void A_text_at_the_foot_of_its_row_stands_as_high_as_in_Excel(string family, double size, int scale, double foot)
    {
        Printed page = Print(scale, FourteenChars, 60, new Spec("A1", "Hn", Font: Font(family, size)));

        ((RowPx(60) * scale / 100.0) - page.Words[0].BaselinePx).ShouldBe(foot, 1.5);
    }

    [Fact]
    public void All_texts_of_one_line_at_the_foot_of_a_row_share_one_baseline()
    {
        Printed page = Print(
            100,
            FourteenChars,
            60,
            new Spec("A1", "small"),
            new Spec("B1", "large", Font: Font("Calibri", 24)),
            new Spec("C1", "upper", Plain with { Vertical = VerticalAlignment.Top }));

        page.Word("small").BaselinePx.ShouldBe(page.Word("large").BaselinePx, 1e-6);
        page.Word("upper").BaselinePx.ShouldBeLessThan(page.Word("small").BaselinePx);
    }

    [Fact]
    public void One_large_word_makes_its_own_line_higher_and_no_other()
    {
        RichRun[] runs = [new("Large ", Run(size: 24)), new("and small words that go on over a good many lines of this cell", null)];
        CellAlignment wraps = Plain with { Vertical = VerticalAlignment.Top, WrapText = true };

        double[] lines = [.. Print(100, FourteenChars, 200, new Spec("A1", runs, wraps)).Words.Select(static word => word.BaselinePx).Distinct()];

        // 58 pixels are below the baseline of a line of Calibri 24, 92 above that of Calibri 11, whose lines are 121 apart.
        lines.Length.ShouldBeGreaterThan(3);
        (lines[1] - lines[0]).ShouldBe(150, 1.5);
        (lines[2] - lines[1]).ShouldBe(121, 1e-6);
        (lines[3] - lines[2]).ShouldBe(121, 1e-6);

        // And the row that finds its own height is higher by what that one line is.
        double withLarge = NextRow([new RichRun("Large", Run(size: 24)), new RichRun("\none\ntwo\nthree", null)]);
        double without = NextRow([new RichRun("Large", null), new RichRun("\none\ntwo\nthree", null)]);
        ExcelFont calibri = ExcelFonts.Of(GridFonts.Font("Calibri", "Carlito"));
        (withLarge - without).ShouldBe((calibri.Line(24).HeightPx - calibri.Line(11).HeightPx) * 121.0 / 34.0, Pixel);

        double NextRow(RichRun[] text) =>
            Print(100, FourteenChars, null, new Spec("A1", text, wraps), new Spec("A2", "next")).Word("next").BaselinePx;
    }

    [Fact]
    public void A_row_too_low_for_its_lines_shows_the_first_of_them()
    {
        Printed page = Print(100, FourteenChars, 20, new Spec("A1", "one\ntwo\nthree\nfour", Plain with { WrapText = true }));

        page.Words.Select(static word => word.Text).ShouldBe(["one", "two"]);
    }

    /// <summary>
    /// A text of six lines in rows that somebody made lower and higher; the lines are Excel's
    /// (LAY/printed-pages, input-low.xlsx, sheet "lines").
    /// </summary>
    [Theory]
    [InlineData(6.0, 1)]
    [InlineData(10.0, 1)]
    [InlineData(14.0, 1)]
    [InlineData(20.0, 2)]
    [InlineData(25.0, 2)]
    [InlineData(30.0, 3)]
    [InlineData(37.0, 3)]
    [InlineData(45.0, 4)]
    [InlineData(52.0, 4)]
    [InlineData(60.0, 5)]
    [InlineData(75.0, 6)]
    [InlineData(100.0, 6)]
    public void A_cell_shows_the_lines_that_begin_in_it(double height, int lines) =>
        Print(100, FourteenChars, height, new Spec("A1", "one\ntwo\nthree\nfour\nfive\nsix", Plain with { WrapText = true }))
            .Words.Count.ShouldBe(lines);

    /// <summary>A row of 29.25 pt is about two lines high: whether a third one begins in it goes by the page's own pixels.</summary>
    [Theory]
    [InlineData(77, 3)]
    [InlineData(63, 3)]
    [InlineData(50, 2)]
    [InlineData(40, 3)]
    public void On_a_scaled_page_the_lines_are_counted_in_its_pixels(int scale, int lines) =>
        Print(scale, 10.0, 29.25, new Spec("A1", "one\ntwo\nthree\nfour", Plain with { WrapText = true })).Words.Count.ShouldBe(lines);

    [Fact]
    public void A_raised_run_stands_above_the_baseline_of_an_unraised_one()
    {
        // Excel's is 83 pixels above the foot of the row, 46 of them the raise.
        RichRun[] raised = [new("Hn", Run(raised: VertAlignKind.Superscript))];

        (RowPx(24) - Print(100, FourteenChars, 24, new Spec("A1", raised)).Words[0].BaselinePx).ShouldBe(82.5, 1.5);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(50)]
    public void A_text_that_does_not_fit_is_cut_four_pixels_inside_its_cell_at_every_scale(int scale)
    {
        Printed page = Print(scale, 6, 30, new Spec("A1", "much too long for six"), new Spec("B1", "x"));

        IrRect clip = page.Clips.ShouldHaveSingleItem();
        ((clip.X - AlignmentRun.BodyLeftPt) / Px).ShouldBe(4, 1e-6);
        ((clip.Y - AlignmentRun.BodyTopPt) / Px).ShouldBe(4, 1e-6);
        (clip.W / Px).ShouldBe((OnPaper.Column(6) / Px * scale / 100.0) - 8, Pixel);
        (clip.H / Px).ShouldBe((RowPx(30) * scale / 100.0) - 8, Pixel);
    }

    [Theory]
    [InlineData(14.52, true)]
    [InlineData(18.0, false)]
    public void One_line_is_cut_where_its_row_is_too_low_for_it(double height, bool cut) =>
        Print(100, FourteenChars, height, new Spec("A1", "Hn")).Clips.Count.ShouldBe(cut ? 1 : 0);

    [Theory]
    [InlineData("Indiv", 182)]
    [InlineData("applicant", 344)]
    public void A_word_is_as_wide_as_its_letters_rounded_one_by_one(string word, int width) =>
        Print(100, 20, null, new Spec("A1", word)).Words[0].WidthPx.ShouldBe(width, 0.05);

    [Fact]
    public void A_face_much_wider_than_the_named_font_keeps_its_own_advances()
    {
        // Another face stands in for Arial Narrow. At the named font's advances its letters would stand in one another.
        double drawn = Print(100, 40, null, new Spec("A1", "Individuals", Font: Font("Arial Narrow", 10))).Words[0].WidthPx;
        ExcelFont named = ExcelFonts.Of(GridFonts.Font("Arial Narrow", "Carlito"));
        double narrow = "Individuals".Sum(character => named.PrintedAdvancePx(character, 10) ?? 0);

        drawn.ShouldBeGreaterThan(narrow * 1.1);
    }

    [Fact]
    public void The_letters_that_are_drawn_for_a_font_of_the_table_fit_the_columns_it_makes()
    {
        // Narrow digits make narrow columns, and the wide letters of another face are cut in them: 1,379.76 reads 379.76.
        // So a font belongs in the table only where the letters that are drawn can stand as close as its own.
        List<string> wider = [];
        foreach (string family in ExcelFonts.Families)
        {
            foreach ((bool bold, bool italic) in ((bool, bool)[])[(false, false), (true, false), (false, true), (true, true)])
            {
                FontRecord font = Font(family, 10) with { Bold = bold, Italic = italic };
                double drawn = Print(100, 40, null, new Spec("A1", "Individuals", Font: font)).Words[0].WidthPx;
                ExcelFont named = ExcelFonts.Of(new FontKey(family, bold, italic));

                // The bundled fonts have no widths in the table: they are drawn themselves.
                if (!named.Advances.IsEmpty && drawn > 1.05 * "Individuals".Sum(character => named.PrintedAdvancePx(character, 10)!.Value))
                {
                    wider.Add($"{family}{(bold ? ", bold" : string.Empty)}{(italic ? ", italic" : string.Empty)}");
                }
            }
        }

        // Known from before, and short of a few letters at the end of a long text.
        wider.Order(StringComparer.Ordinal).ShouldBe(["ARIAL NARROW", "ARIAL NARROW, italic", "GARAMOND, italic"]);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void Letters_of_a_narrower_face_stand_too_near_to_each_other_to_be_read_one_by_one(HorizontalAlignment horizontal)
    {
        // Verdana is drawn in Carlito, whose letters would stand 0.12 of their size apart. A PDF reader takes a tenth for a blank.
        const string Whole = "Number and names per member";
        FontRecord font = Font("Verdana", 10);
        CellAlignment alignment = Plain with { Horizontal = horizontal };
        ExcelFont drawn = ExcelFonts.Of(GridFonts.Font("Calibri", "Carlito"));
        ExcelFont named = ExcelFonts.Of(GridFonts.Font("Verdana", "Carlito"));

        Word one = Print(100, 60, 20, new Spec("A1", Whole, alignment, font)).Words.ShouldHaveSingleItem();
        for (int letter = 0; letter < Whole.Length - 1; letter++)
        {
            if (Whole[letter] != ' ' && Whole[letter + 1] != ' ')
            {
                Gap(one, letter).ShouldBeLessThan(0.095, one.Text[..(letter + 1)]);
            }
        }

        // The line takes the room it takes in Excel. What its first word lacks stands behind it, on both sides of it or before it.
        double excel = Whole.Sum(character => named.PrintedAdvancePx(character, 10) ?? 0);
        double lacks = Whole[..6].Sum(character =>
            (named.PrintedAdvancePx(character, 10) ?? 0) - (((drawn.DesignAdvance(character) / 2048.0) + 0.09) * 10 / Px));
        double free = (OnPaper.Column(60) / Px) - excel;
        double begins = horizontal switch
        {
            HorizontalAlignment.Left => 18.0,
            HorizontalAlignment.Center => (free / 2.0) + 4.0 + (lacks / 2.0),
            _ => free - 18.0 + lacks,
        };
        lacks.ShouldBeGreaterThan(8.0);
        one.LeftPx.ShouldBe(begins, 2.0);
        if (horizontal == HorizontalAlignment.Right)
        {
            Gap(one, Whole.Length - 1).ShouldBeLessThan(0.095);
        }

        double Gap(Word word, int letter) =>
            (word.Glyphs[letter].AdvPt / word.SizePt) - (drawn.DesignAdvance(Whole[letter]) / 2048.0);
    }

    [Fact]
    public void A_word_in_two_formats_stays_one_word()
    {
        // What it lacks of Excel's width stands before the whole word and not between its two halves.
        RichRun[] runs = [new("num", Run(size: 10)), new("mun", Run(size: 10, underline: UnderlineKind.Single))];
        CellAlignment right = Plain with { Horizontal = HorizontalAlignment.Right };
        ExcelFont drawn = ExcelFonts.Of(GridFonts.Font("Calibri", "Carlito"));

        IReadOnlyList<Word> halves = Print(100, 30, 20, new Spec("A1", runs, right, Font("Verdana", 10))).Words;

        halves.Select(static half => half.Text).ShouldBe(["num", "mun"]);
        halves[1].LeftPx.ShouldBe(halves[0].RightPx, 1e-6);
        ((halves[0].Glyphs[^1].AdvPt / halves[0].SizePt) - (drawn.DesignAdvance('m') / 2048.0)).ShouldBeLessThan(0.095);
        halves[1].RightPx.ShouldBe((OnPaper.Column(30) / Px) - 18.0, Pixel);
    }

    [Theory]
    [InlineData("Individualsofthe01/01/2011NATIONALITY", 58, "Indiv", "Indi")]
    [InlineData("Individualsofthe01/01/2011NATIONALITY", 64, "Indivi", "Indiv")]
    [InlineData("ofthe01/01/2011NATIONALITYapplicant", 76, "ofthe", "ofthe0")]
    [InlineData("applicantREGISTEREDmmWiljtIndividual", 58, "appli", "appl")]
    public void A_wrapped_text_is_divided_at_the_size_it_is_printed_in(string text, int columnPx, string full, string small)
    {
        Line(100).ShouldBe(full);
        Line(66).ShouldBe(small);

        string Line(int scale) =>
            Print(scale, columnPx / 13.0, 300, new Spec("A1", text, Plain with { WrapText = true, Vertical = VerticalAlignment.Top })).Words[0].Text;
    }

    [Theory]
    [InlineData("mmm/mmmmm", "mmm/m")]
    [InlineData("mmmm​mmmm", "mmmm​m")]
    [InlineData("mmmm­mmmm", "mmmm-m")]
    [InlineData("mmmm,mmmm", "mmmm,m")]
    [InlineData("mmmm-mmmm", "mmmm-")]
    [InlineData("mmmm mmmm", "mmmm")]
    public void A_line_ends_behind_a_space_and_behind_a_hyphen_alone(string text, string first) =>
        Print(100, 118 / 13.0, 60, new Spec("A1", text, Plain with { WrapText = true })).Words[0].Text.TrimEnd().ShouldBe(first);

    [Fact]
    public void A_line_feed_in_a_cell_that_does_not_wrap_takes_room_and_prints_nothing()
    {
        CellAlignment right = Plain with { Horizontal = HorizontalAlignment.Right };
        Printed plain = Print(100, FourteenChars, 30, new Spec("A1", "onetwo", right));
        Printed fed = Print(100, FourteenChars, 30, new Spec("A1", "one\ntwo", right));

        // 47 pixels are the advance of the character Calibri does not have.
        (plain.Words[0].RightPx - fed.Word("two").RightPx).ShouldBe(47, Pixel);
        fed.Word("one").RightPx.ShouldBe(fed.Word("two").LeftPx, 0.5);
        fed.Word("one").BaselinePx.ShouldBe(fed.Word("two").BaselinePx, 1e-6);
        fed.Entry(Features.F_TXT_Shaping, CellContentLayout.TabDetail).ShouldBeNull();
    }

    [Fact]
    public void A_tab_moves_nothing_and_the_report_says_what_Excel_prints_for_it()
    {
        Printed page = Print(100, FourteenChars, 30, new Spec("A1", "one\ttwo"));

        page.Word("one").RightPx.ShouldBe(page.Word("two").LeftPx, 0.5);
        page.Entry(Features.F_TXT_Shaping, CellContentLayout.TabDetail).ShouldNotBeNull().Status.ShouldBe(FeatureStatus.Approximated);
    }

    [Theory]
    [InlineData(0, 1.5, "", 0)]
    [InlineData(0, 2, "0", 11)]
    [InlineData(1234.567, 1.5, "", 0)]
    [InlineData(1234.567, 2, "#", 18)]
    [InlineData(1234.567, 3, "##", 19)]
    [InlineData(1234.567, 5, "1235", 11)]
    [InlineData(1234.567, 7, "1234.6", 11)]
    [InlineData(-1234.567, 2, "0", 11)]
    [InlineData(-1234.567, 5, "####", 20)]
    [InlineData(1.0 / 3, 4, "0.3", 11)]
    [InlineData(-1.0 / 3, 4, "0", 11)]
    [InlineData(1e20, 5, "####", 20)]
    [InlineData(1e20, 6, "1E+20", 11)]
    public void A_number_under_the_text_format_is_shortened_and_then_hashed(double value, double width, string shown, int left) =>
        ShouldShow(Print(60, width, 20, new Spec("A1", value, Code: "@")), shown, left);

    [Theory]
    [InlineData(1.0 / 3, 1.5, "", 0)]
    [InlineData(1.0 / 3, 1.69140625, "0", 17)]
    [InlineData(1.0 / 3, 3, "0", 78)]
    [InlineData(-1.0 / 3, 1.69140625, "#", 21)]
    [InlineData(-1.0 / 3, 2.23046875, "-0", 14)]
    [InlineData(5, 1.5, "", 0)]
    [InlineData(5, 2.23046875, "5", 42)]
    [InlineData(12, 2.23046875, "#", 33)]
    [InlineData(12, 3, "12", 31)]
    [InlineData(1234567.891, 1.5, "", 0)]
    [InlineData(1234567.891, 3, "##", 29)]
    public void The_result_of_a_formula_is_not_printed_where_no_digit_has_room(double value, double width, string shown, int left)
    {
        ShouldShow(Print(100, width, 22, new Spec("A1", value, Formula: true)), shown, left);
        Print(100, width, 22, new Spec("A1", value, Plain with { WrapText = true }, Formula: true)).Text.ShouldBe(shown);
    }

    [Theory]
    [InlineData(5, "5")]
    [InlineData(1.0 / 3, "0")]
    [InlineData(-1.0 / 3, "#")]
    [InlineData(1234567.891, "#")]
    public void A_number_that_was_typed_in_shows_one_sign_in_the_middle_of_the_narrowest_column(double value, string shown)
    {
        // Excel's page: the middle of the sign stands four pixels right of that of the column, in columns of 0.3 characters and more.
        Printed page = Print(100, 0.5, 22, new Spec("A1", value));

        page.Text.ShouldBe(shown);
        ((page.Words[0].LeftPx + page.Words[0].RightPx) / 2.0).ShouldBe((OnPaper.Column(0.5) / 2.0 / Px) + 4.0, 2.0);
    }

    [Theory]
    [InlineData(7, "######", 21)]
    [InlineData(10, "#########", 23)]
    [InlineData(11, "1234.567", 74)]
    public void With_an_indent_it_is_hashed_at_once(double width, string shown, int left) =>
        ShouldShow(
            Print(60, width, 20, new Spec("A1", 1234.567, Plain with { Horizontal = HorizontalAlignment.Left, Indent = 1 }, Code: "@")), shown, left);

    [Theory]
    [InlineData(1234.567, 6, 1, "1235", 79)]
    [InlineData(1234.567, 6.75, 1, "######", 25)]
    [InlineData(1234.567, 7.5, 1, "1234.6", 79)]
    [InlineData(1234.567, 8.25, 1, "#######", 36)]
    [InlineData(1234.567, 9.75, 1, "1234.567", 79)]
    [InlineData(-0.5, 4.5, 1, "###", 40)]
    [InlineData(-0.5, 5.25, 1, "-0.5", 79)]
    [InlineData(1234567890123, 9, 1, "########", 31)]
    [InlineData(1234567890123, 10.5, 1, "1.235E+12", 79)]
    [InlineData(1234.567, 10.5, -2, "##########", 20)]
    [InlineData(1234.567, 11.25, -2, "1234.567", 34)]
    [InlineData(-0.5, 5.25, -2, "####", 35)]
    [InlineData(1.0 / 3, 1.45, 1, "#", 15)]
    [InlineData(1.0 / 3, 2.8, -2, "##", 23)]
    [InlineData(1234.567, 1.45, -2, "#", 15)]
    public void A_number_beside_an_indent_is_shortened_as_without_it_and_has_to_fit_with_it(
        double value, double width, int indent, string shown, int left)
    {
        // Below zero the indent is on the right.
        CellAlignment indented = Plain with
        {
            Horizontal = indent > 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            Indent = Math.Abs(indent),
        };

        ShouldShow(Print(100, width, 20, new Spec("A1", value, indented)), shown, left);
    }

    [Fact]
    public void A_number_shortened_to_the_characters_its_column_holds_has_to_fit_it_in_its_own_face()
    {
        // Five characters have room, but an E and a plus in bold Arial are wider than a digit.
        FontRecord bold = Font("Arial", 11) with { Bold = true };

        ShouldShow(Print(100, 6.1, 22, new Spec("A1", 1234567890123, Font: bold)), "#####", 19);
        Print(100, 7.4, 22, new Spec("A1", 1234567890123, Font: bold)).Text.ShouldBe("1E+12");
    }

    [Theory]
    [InlineData(2026, "0", 3.7, "2026", 171)]
    [InlineData(1234.567, null, 3, "1234.567", 39)]
    [InlineData(1234.567, null, 5.3, "1234.567", 201)]
    [InlineData(45000, "yyyy-mm-dd", 3.7, "2023-03-15", 49)]
    [InlineData(45000, "yyyy-mm-dd", 5.3, "2023-03-15", 161)]
    [InlineData(1234567.891, "#,##0.00", 3.7, "1,234,567.89", 19)]
    [InlineData(1234567890123, null, 3.7, "1.2346E+12", 43)]
    public void A_number_centred_across_columns_has_the_room_of_all_of_them(double value, string? code, double width, string shown, int left)
    {
        CellAlignment across = Plain with { Horizontal = HorizontalAlignment.CenterContinuous };

        ShouldShow(
            Print(100, width, 20, new Spec("A1", value, across, Code: code), new Spec("B1", null, across), new Spec("C1", null, across)),
            shown,
            left);
    }

    /// <summary>
    /// As many hashes as all the columns have room for, in the middle of the first one. Those of a number end with it, and what
    /// is not a number runs over on both sides (LAY/center-across, sheet "Numbers").
    /// </summary>
    /// <param name="code">What makes a number or a date of the value.</param>
    /// <param name="runsOver">Whether the line behind the first column gives way to the hashes.</param>
    [Theory]
    [InlineData("#,##0.00", false)]
    [InlineData("dddd, d mmmm yyyy", true)]
    public void A_value_wider_than_all_the_columns_it_is_centred_across_is_hashed_in_the_first_of_them(string code, bool runsOver)
    {
        CellAlignment across = Plain with { Horizontal = HorizontalAlignment.CenterContinuous };
        BorderRecord right = BorderRecord.None with { Right = new BorderEdge(BorderStyle.Thin, Color: null) };

        Printed page = Print(
            100, 1.6, 20, new Spec("B1", 45000, across, Code: code, Border: right), new Spec("C1", null, across, Border: right), new Spec("D1", null, across), new Spec("F2", "x"));

        double column = OnPaper.Column(1.6);
        Word hashes = page.Words.Single(static word => word.Text[0] == '#');
        hashes.Text.ShouldBe("####");
        ((hashes.LeftPx + hashes.RightPx) / 2.0).ShouldBe((column * 1.5 / Px) + 4.0, 2.0);
        (page.Clips.Count > 0 && page.Clips[0].W < column).ShouldBe(!runsOver);
        page.HasVerticalLineAt(2.0 * column).ShouldBe(!runsOver);
        page.HasVerticalLineAt(3.0 * column).ShouldBeTrue("the hashes end before the end of the second column");
    }

    [Theory]
    [InlineData(0, new[] { 9 }, new[] { 30 })]
    [InlineData(1, new[] { 6, 3 }, new[] { 99, 168 })]
    [InlineData(2, new[] { 4, 4, 1 }, new[] { 145, 145, 214 })]
    public void Hashes_in_a_cell_that_wraps_stand_in_lines_beside_an_indent(int indent, int[] counts, int[] lefts)
    {
        CellAlignment wrapped = Plain with { Horizontal = HorizontalAlignment.Right, WrapText = true, Indent = indent };

        IReadOnlyList<Word> lines = Print(100, 10, 60, new Spec("A1", 1234567890123, wrapped, Code: "0")).Words;

        lines.Select(static line => line.Text).ShouldBe(counts.Select(static count => new string('#', count)));
        for (int line = 0; line < lefts.Length; line++)
        {
            lines[line].LeftPx.ShouldBe(lefts[line], Pixel);
        }
    }

    [Theory]
    [InlineData("-", 30)]
    [InlineData("=", 18)]
    public void A_repeated_text_is_repeated_as_often_as_in_Excel(string text, int copies)
    {
        CellAlignment repeated = Plain with { Horizontal = HorizontalAlignment.Fill };

        // The digits of the two fonts are equally wide, the signs of this one are not Calibri's.
        Print(100, 18.5, 20, new Spec("A1", text, repeated, Font("Aptos Narrow", 11))).Text
            .ShouldBe(string.Concat(Enumerable.Repeat(text, copies)));
    }

    [Theory]
    [InlineData(4, "[>5]0;[<3]0", 3, "##", 28)]
    [InlineData(4, "[>5]0;[<3]0", 4, "###", 29)]
    [InlineData(1234567.5, "_-0_-", 2, "", 0)]
    [InlineData(1234567.5, "_-0_-", 3, "#", 74)]
    [InlineData(1234567.5, "_-0_-", 4, "##", 75)]
    [InlineData(1234567.5, "_-0_-", 6, "####", 76)]
    public void The_place_of_a_skip_has_no_hash(double value, string code, double width, string shown, int left) =>
        ShouldShow(Print(100, width, 30, new Spec("A1", value, Code: code)), shown, left);

    [Fact]
    public void In_a_cell_that_wraps_every_hash_is_there() =>
        Print(100, 4, 30, new Spec("A1", 1234567.5, Plain with { WrapText = true }, Code: "_-0_-")).Text.ShouldBe("###");

    [Theory]
    [InlineData(1.5, "", 0)]
    [InlineData(1.7, "#", 21)]
    [InlineData(3, "##", 28)]
    [InlineData(4, "###", 29)]
    [InlineData(6, "TRUE", 45)]
    public void A_truth_value_is_hashed_and_not_cut(double width, string shown, int left) =>
        ShouldShow(Print(100, width, 30, new Spec("A1", true)), shown, left);

    [Fact]
    public void A_text_its_format_makes_longer_than_255_characters_prints_as_hashes()
    {
        string text = new('w', 253);
        Printed page = Print(100, 40, 20, new Spec("A1", text, Code: "@\" kg\""), new Spec("A2", text, Code: "@"));

        page.Words[0].Text.ShouldMatch("^#+$");
        page.Words[1].Text.ShouldStartWith("ww");
    }

    [Fact]
    public void An_indent_and_a_number_too_wide_for_the_rest_make_hashes_and_lose_no_digit()
    {
        // The column holds seven digits, and with an indent of two it does not.
        CellAlignment indented = Plain with { Horizontal = HorizontalAlignment.Right, Indent = 2 };

        Print(100, 9, 20, new Spec("A1", 1234567, Code: "0")).Text.ShouldBe("1234567");
        Print(100, 9, 20, new Spec("A1", 1234567, indented, Code: "0")).Text.ShouldMatch("^#+$");
        Print(100, 9, 20, new Spec("A1", 1234, indented, Code: "0")).Text.ShouldBe("1234");
    }

    [Fact]
    public void An_accounting_underline_runs_from_margin_to_margin_and_belongs_to_the_cell()
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };

        Printed cell = Print(100, FourteenChars, 30, new Spec("A1", "Hn", Font: underlined));
        IrRect rule = cell.Rules.ShouldHaveSingleItem();
        ((rule.X - AlignmentRun.BodyLeftPt) / Px).ShouldBe(16, Pixel);
        ((rule.X + rule.W - AlignmentRun.BodyLeftPt) / Px).ShouldBe(658 - 16 + 6, Pixel);
        cell.Entry(Features.F_TXT_Underline, CellContentLayout.AccountingUnderlineDetail).ShouldBeNull("it is where Excel has it");

        // Without a fill in its format, a number's runs under its digits alone.
        Printed number = Print(100, FourteenChars, 30, new Spec("A1", 12, Font: underlined, Code: "0"));
        IrRect digits = number.Rules.ShouldHaveSingleItem();
        ((digits.X - AlignmentRun.BodyLeftPt) / Px).ShouldBe(number.Words[0].LeftPx, Pixel);
        (digits.W / Px).ShouldBe(number.Words[0].WidthPx, Pixel);

        // A run that asks for one gets nothing.
        RichRun[] run = [new("Hn", Run(underline: UnderlineKind.SingleAccounting))];
        Print(100, FourteenChars, 30, new Spec("A1", run)).Rules.ShouldBeEmpty();
    }

    /// <summary>Under the hashes of a number Excel draws no such line. Those of a date or a time keep theirs, from margin to margin.</summary>
    [Theory]
    [InlineData(45000.0, "yyyy-mm-dd", true)]
    [InlineData(1.5, "[h]:mm:ss", true)]
    [InlineData(123456789.0, "0.00", false)]
    [InlineData(1234567.0, "\"$\"#,##0.00", false)]
    [InlineData(123456789.0, "_-* #,##0.00_-;-* #,##0.00_-;_-* \"-\"??_-;_-@_-", false)]
    public void Under_hashes_only_a_date_or_a_time_has_its_accounting_underline(double value, string code, bool kept)
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };
        CellAlignment[] alignments =
        [
            Plain,
            Plain with { Horizontal = HorizontalAlignment.Center },
            Plain with { Horizontal = HorizontalAlignment.Left, Indent = 1 },
            Plain with { WrapText = true },
        ];

        foreach (CellAlignment alignment in alignments)
        {
            Printed cell = Print(100, 6, 24, new Spec("A1", value, alignment, underlined, code));

            cell.Text.ShouldMatch("^#+$", $"{alignment}");
            cell.Rules.Count.ShouldBe(kept ? 1 : 0, $"{alignment}");
            foreach (IrRect rule in cell.Rules)
            {
                ((rule.X - AlignmentRun.BodyLeftPt) / Px).ShouldBe(15.5, 2 * Pixel, $"{alignment}");
                ((rule.X + rule.W - AlignmentRun.BodyLeftPt) / Px).ShouldBe(272.7, 2 * Pixel, $"{alignment}");
            }
        }
    }

    /// <summary>
    /// Three columns of 564 pixels over which a value is repeated: a text has its accounting underline under its own column, a
    /// number under all of its copies but what stands behind the last digit.
    /// </summary>
    [Theory]
    [InlineData("fits", "General", 15.5, 554.7)]
    [InlineData("a text longer than its column", "General", 15.5, 554.7)]
    [InlineData(1234.5, "General", 15.5, 1563.8)]
    [InlineData(1234.5, "#,##0.00_)", 15.5, 1390.7)]
    [InlineData(-1234.5, "#,##0.00_);\\(#,##0.00\\)", 43.5, 1523.7)]
    [InlineData(1234.5, "#,##0.00\\ \"EUR\"", 15.5, 1349.8)]
    public void Under_a_repeated_value_an_accounting_underline_begins_and_ends_where_Excel_draws_it(object value, string code, double left, double right)
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };
        CellAlignment repeated = Plain with { Horizontal = HorizontalAlignment.Fill };

        IrRect rule = Print(
            100,
            12,
            24,
            new Spec("A1", value, repeated, underlined, code),
            new Spec("B1", null, repeated, underlined, code),
            new Spec("C1", null, repeated, underlined, code)).Rules.ShouldHaveSingleItem();

        ((rule.X - AlignmentRun.BodyLeftPt) / Px).ShouldBe(left, 2 * Pixel);
        ((rule.X + rule.W - AlignmentRun.BodyLeftPt) / Px).ShouldBe(right, 2 * Pixel);
    }

    /// <summary>
    /// A repeated number whose own format fills the cell has its accounting underline under every copy too: it begins at 36.5
    /// pixels as in Excel, and ends under the last of three columns of 564 pixels, where Excel ends it 1,546 pixels from the left.
    /// </summary>
    [Fact]
    public void Under_a_repeated_number_that_fills_its_cell_an_accounting_underline_reaches_the_last_column()
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };
        CellAlignment repeated = Plain with { Horizontal = HorizontalAlignment.Fill };
        const string code = "_(* #,##0.00_);_(* \\(#,##0.00\\);_(* \"-\"??_);_(@_)";

        IrRect rule = Print(
            100,
            12,
            24,
            new Spec("A1", 1234.5, repeated, underlined, code),
            new Spec("B1", null, repeated, underlined, code),
            new Spec("C1", null, repeated, underlined, code)).Rules.ShouldHaveSingleItem();

        ((rule.X - AlignmentRun.BodyLeftPt) / Px).ShouldBe(36.5, 2 * Pixel);
        ((rule.X + rule.W - AlignmentRun.BodyLeftPt) / Px).ShouldBeInRange(2 * 564, 3 * 564);
    }

    /// <summary>A colour that the number format gives goes to the letters and to the accounting underline below them, turned text too.</summary>
    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(45)]
    [InlineData(135)]
    public void The_accounting_underline_of_a_turned_number_has_the_colour_of_its_format(int rotation)
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };
        CellAlignment turned = Plain with { TextRotation = rotation };

        Outlines(-1234.5).ShouldBe([0xFF0000FFu, 0xFF0000FFu], "the letters and the line");
        Outlines(1234.5).ShouldBe([0x000000FFu, 0x000000FFu], "the format colours negative numbers alone");

        IEnumerable<uint> Outlines(double value) =>
            Print(100, 12, 66, new Spec("A1", value, turned, underlined, "#,##0.00;[Red]-#,##0.00")).Outlines.Select(static op => op.Rgba);
    }

    [Theory]
    [InlineData(VertAlignKind.Superscript)]
    [InlineData(VertAlignKind.Subscript)]
    public void Raised_and_lowered_text_with_an_accounting_underline_is_reported(VertAlignKind raised)
    {
        FontRecord marked = FontRecord.Default with { Underline = UnderlineKind.DoubleAccounting, VertAlign = raised };

        Printed cell = Print(100, FourteenChars, 30, new Spec("A1", "Hn", Font: marked));

        cell.Rules.Count.ShouldBe(2);
        cell.Entry(Features.F_TXT_Underline, CellContentLayout.AccountingUnderlineDetail).ShouldNotBeNull().Status.ShouldBe(FeatureStatus.Approximated);
        Print(100, FourteenChars, 30, new Spec("A1", "Hn", Font: marked with { Underline = UnderlineKind.Single }))
            .Entry(Features.F_TXT_Underline, CellContentLayout.AccountingUnderlineDetail).ShouldBeNull();
    }

    [Theory]
    [InlineData("B1", "a heading longer than its column", HorizontalAlignment.CenterContinuous, "General")]
    [InlineData("B1", "tbnoeldnbtr", HorizontalAlignment.CenterContinuous, "General")]
    [InlineData("A1", "a heading longer than its column", HorizontalAlignment.CenterContinuous, "General")]
    [InlineData("B1", "short", HorizontalAlignment.CenterContinuous, "General")]
    [InlineData("B1", "a text longer than its column", HorizontalAlignment.Fill, "General")]
    [InlineData("B1", "ab", HorizontalAlignment.Fill, "General")]
    [InlineData("B1", 5.0, HorizontalAlignment.Fill, "0\" kg\"")]
    [InlineData("B1", 5.0, HorizontalAlignment.Fill, "0")]
    public void An_accounting_underline_that_lies_as_in_Excel_is_not_reported(
        string cell, object value, HorizontalAlignment horizontal, string code)
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };

        Print(100, 10, 30, new Spec(cell, value, Plain with { Horizontal = horizontal }, underlined, Code: code))
            .Entry(Features.F_TXT_Underline, CellContentLayout.AccountingUnderlineDetail).ShouldBeNull();
    }

    [Theory]
    [InlineData(UnderlineKind.DoubleAccounting, true)]
    [InlineData(UnderlineKind.SingleAccounting, false)]
    public void Under_lines_that_are_spread_over_the_height_only_a_double_accounting_underline_is_reported(UnderlineKind kind, bool reported)
    {
        // Excel draws no single one there either, and of a double one a line at the foot of the cell.
        Printed cell = Print(
            100, FourteenChars, 72, new Spec("A1", "ab", Plain with { Vertical = VerticalAlignment.Distributed }, FontRecord.Default with { Underline = kind }));

        cell.Rules.ShouldBeEmpty();
        (cell.Entry(Features.F_TXT_Underline, CellContentLayout.AccountingUnderlineDetail) is not null).ShouldBe(reported);
    }

    [Theory]
    [InlineData(1234.5, "General", HorizontalAlignment.General)]
    [InlineData(1234.5, "General", HorizontalAlignment.Left)]
    [InlineData(-5.0, "0.00", HorizontalAlignment.Center)]
    public void In_a_cell_that_wraps_a_number_has_its_accounting_underline_where_it_would_stand_otherwise(
        double value, string code, HorizontalAlignment horizontal)
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };
        IrRect one = Of(wraps: false), other = Of(wraps: true);

        other.X.ShouldBe(one.X, Px / 2.0);
        other.W.ShouldBe(one.W, Px / 2.0);

        IrRect Of(bool wraps) =>
            Print(100, FourteenChars, 30, new Spec("A1", value, Plain with { Horizontal = horizontal, WrapText = wraps }, underlined, Code: code)).Rules.ShouldHaveSingleItem();
    }

    [Fact]
    public void In_a_cell_that_shrinks_an_accounting_underline_ends_with_the_last_digit()
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };

        Printed page = Print(100, 8, 30, new Spec("A1", 123456789.25, Plain with { ShrinkToFit = true }, underlined, Code: "#,##0.00_W"));

        IrRect rule = page.Rules.ShouldHaveSingleItem();
        ((rule.X + rule.W - AlignmentRun.BodyLeftPt) / Px).ShouldBe(page.Words[0].RightPx, 2 * Pixel);
    }

    [Fact]
    public void A_cell_has_one_accounting_underline_whatever_its_runs_ask_for()
    {
        // Each of these has the one line of its cell in Excel too, and a run's own underline is drawn besides.
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };
        IrRect plain = Print(100, FourteenChars, 30, new Spec("A1", "Hn", Font: underlined)).Rules.ShouldHaveSingleItem();

        Lines(0, new("H", Run()), new("n", Run())).ShouldBe([plain]);
        Lines(0, new("H", Run(underline: UnderlineKind.SingleAccounting)), new("n", Run(underline: UnderlineKind.SingleAccounting)))
            .ShouldBe([plain]);
        Lines(1, new RichRun("Hn", Run(underline: UnderlineKind.Single))).ShouldBe([plain]);
        Lines(2, new("H", Run(underline: UnderlineKind.Double)), new("n", Run())).ShouldBe([plain]);

        IEnumerable<IrRect> Lines(int others, params RichRun[] runs)
        {
            Printed page = Print(100, FourteenChars, 30, new Spec("A1", runs, Font: underlined));
            page.Rules.Count.ShouldBe(others + 1);
            return page.Rules.Where(rule => Math.Abs(rule.W - plain.W) < 0.01);
        }
    }

    [Theory]
    [InlineData("a text that runs over the next two", false, false)]
    [InlineData("short", false, true)]
    [InlineData("a text that wraps in its own column", true, true)]
    public void A_border_is_not_drawn_through_a_text_that_runs_over_it(string text, bool wraps, bool drawn)
    {
        var line = new BorderEdge(BorderStyle.Thin, Color: null);
        Printed page = Print(
            100, 8, 60, new Spec("A1", text, Plain with { WrapText = wraps }, Border: BorderRecord.None with { Right = line, Bottom = line }));

        page.HasVerticalLineAt(OnPaper.Column(8)).ShouldBe(drawn);
        page.Lines.Any(static op => Math.Abs(op.Y1 - op.Y2) < 0.01).ShouldBeTrue("the border below the text stays");
    }

    [Fact]
    public void A_border_is_left_out_from_four_pixels_before_a_text_that_runs_over_arrives_at_it()
    {
        // Excel's pages: with 0.57 pt between the end of the text and the edge the line is there, with 0.45 pt it is not.
        BorderRecord right = BorderRecord.None with { Right = new BorderEdge(BorderStyle.Thin, Color: null) };
        HashSet<bool> seen = [];
        for (int points = 0; points < 15; points++)
        {
            string text = new string('i', 34 - points) + new string('.', points);
            Printed page = Print(100, 8, 30, new Spec("A1", text), new Spec("B1", null, Border: right), new Spec("C2", "x"));
            double free = (2.0 * OnPaper.Column(8) / Px) - page.Words[0].RightPx;

            page.HasVerticalLineAt(2.0 * OnPaper.Column(8)).ShouldBe(free > 3.9, $"{free} pixels");
            if (Math.Abs(free - 4.0) < 3.0)
            {
                seen.Add(free > 3.9);
            }
        }

        seen.Count.ShouldBe(2, "both sides of the rule were asked close to it");
    }

    /// <summary>An accounting underline belongs to all the columns a text is centred across (Excel, 1 to 3 columns of 7).</summary>
    /// <param name="value">What is underlined.</param>
    /// <param name="code">Its format.</param>
    /// <param name="fromPt">Where Excel's line begins, from the left edge of the first column.</param>
    /// <param name="toPt">Where it ends before the right edge of the last.</param>
    [Theory]
    [InlineData("Total", null, 1.7, 1.4)]
    [InlineData(1234.5, "_(* #,##0.00_)", 5.0, 4.8)]
    public void An_accounting_underline_runs_under_all_the_columns_a_text_is_centred_across(object value, string? code, double fromPt, double toPt)
    {
        CellAlignment across = Plain with { Horizontal = HorizontalAlignment.CenterContinuous };
        FontRecord underlined = Font("Arial", 10) with { Underline = UnderlineKind.SingleAccounting };

        IrRect rule = Print(
            100, 7, 20, new Spec("A1", value, across, underlined, code), new Spec("B1", null, across), new Spec("C1", null, across)).Rules.ShouldHaveSingleItem();

        (rule.X - AlignmentRun.BodyLeftPt).ShouldBe(fromPt, 0.4);
        (AlignmentRun.BodyLeftPt + (3.0 * OnPaper.Column(7)) - rule.X - rule.W).ShouldBe(toPt, 0.4);
    }

    [Fact]
    public void A_border_is_not_drawn_through_a_text_centred_across_its_columns()
    {
        CellAlignment across = Plain with { Horizontal = HorizontalAlignment.CenterContinuous };
        BorderRecord right = BorderRecord.None with { Right = new BorderEdge(BorderStyle.Thin, Color: null) };

        Print(100, 8, 30, new Spec("A1", "a title over two", across, Border: right), new Spec("B1", null, across))
            .HasVerticalLineAt(OnPaper.Column(8)).ShouldBeFalse();
        Print(100, 8, 30, new Spec("A1", "short", Border: right), new Spec("B1", null))
            .HasVerticalLineAt(OnPaper.Column(8)).ShouldBeTrue();
    }

    private static void ShouldShow(Printed page, string shown, int left)
    {
        page.Text.ShouldBe(shown);
        if (shown.Length > 0)
        {
            page.Words[0].LeftPx.ShouldBe(left, Pixel);
        }
    }

    private static double RowPx(double heightPt) => OnPaper.Row(heightPt) / Px;

    private static FontRecord Font(string family, double size) => FontRecord.Default with { Name = family, SizePt = size, Scheme = null };

    private static RunProperties Run(double? size = null, VertAlignKind? raised = null, UnderlineKind? underline = null) =>
        new(null, size, null, null, underline, null, raised, null, null);

    /// <summary>Prints some cells of one sheet whose first six columns are equally wide.</summary>
    private static Printed Print(int scale, double widthChars, double? heightPt, params Spec[] specs)
    {
        Dictionary<int, string> codes = [];
        List<CellFormat> formats = [CellFormat.Default];
        List<FontRecord> fonts = [FontRecord.Default];
        List<BorderRecord> borders = [BorderRecord.None];
        SortedDictionary<int, List<Cell>> rows = [];
        foreach (Spec spec in specs)
        {
            int code = 0;
            if (spec.Code is string stated)
            {
                code = 200 + codes.Count;
                codes[code] = stated;
            }

            fonts.Add(spec.Font ?? FontRecord.Default);
            borders.Add(spec.Border ?? BorderRecord.None);
            formats.Add(CellFormat.Default with
            {
                FontId = fonts.Count - 1,
                BorderId = borders.Count - 1,
                NumberFormatId = code,
                Alignment = spec.Alignment ?? Plain,
            });

            CellRef at = TestSheets.Ref(spec.At);
            if (!rows.TryGetValue(at.Row1, out List<Cell>? row))
            {
                rows[at.Row1] = row = [];
            }

            CellValue value = spec.Value switch
            {
                string plain => new CellValue.Text(RichText.Plain(plain)),
                RichRun[] runs => new CellValue.Text(new RichText([.. runs])),
                bool truth => new CellValue.Boolean(truth),
                null => CellValue.Blank.Instance,
                object number => new CellValue.Number(Convert.ToDouble(number, CultureInfo.InvariantCulture)),
            };
            row.Add(new Cell(at, value, formats.Count - 1, spec.Formula ? new CellFormula(FormulaKind.Normal, HasCachedValue: true, Text: "1") : null));
        }

        Sheet sheet = TestSheets.Of(
            [
                .. rows.Select(row => heightPt is double height
                    ? TestSheets.RowOfHeight(row.Key, height, [.. row.Value])
                    : TestSheets.PlainRow(row.Key, [.. row.Value])),
            ],
            columns: [TestSheets.ColumnsOfWidth(1, 6, widthChars)]) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = scale }),
        };
        var styles = new StyleTable(
            formats,
            namedFormats: [CellFormat.Default],
            namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
            codes,
            fonts,
            fills: [Fill.None],
            borders,
            differentialFormats: [],
            tableStyleCount: 0,
            IndexedPalette.Default);

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        var inputs = new LayoutInputs(
            styles,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));
        LayoutResult result = new LayoutEngine(inputs).Layout(
            new WorkbookModel(DateSystem.Date1900, [sheet], DefinedNames: [], DocProps: null, WorkbookDetections.None),
            LayoutEngineRun.Options,
            report);
        return new Printed(result.Ir.Pages[0].Ops, LayoutReport.Seal(report));
    }

    /// <summary>One cell: a text, rich runs, a number, a truth value or nothing, and what its format states.</summary>
    private sealed record Spec(
        string At,
        object? Value,
        CellAlignment? Alignment = null,
        FontRecord? Font = null,
        string? Code = null,
        BorderRecord? Border = null,
        bool Formula = false);

    /// <summary>One text op, in pixels from the corner of the printed block.</summary>
    private sealed record Word(string Text, double LeftPx, double RightPx, double BaselinePx, double SizePt, IReadOnlyList<IrGlyph> Glyphs)
    {
        internal double WidthPx => RightPx - LeftPx;
    }

    private sealed class Printed(IReadOnlyList<IrOp> ops, CompatibilityReport report)
    {
        internal IReadOnlyList<Word> Words { get; } =
        [
            .. ops.OfType<IrTextOp>().Where(static op => !string.IsNullOrWhiteSpace(op.Unicode)).Select(static op => new Word(
                op.Unicode,
                (op.XPt - AlignmentRun.BodyLeftPt) / Px,
                (op.XPt + op.Glyphs.Sum(static glyph => glyph.AdvPt) - AlignmentRun.BodyLeftPt) / Px,
                (op.YBaselinePt - AlignmentRun.BodyTopPt) / Px,
                op.SizePt,
                op.Glyphs)),
        ];

        internal string Text => string.Concat(Words.Select(static word => word.Text));

        /// <summary>The clips of the cells: the first of a page is its own.</summary>
        internal IReadOnlyList<IrRect> Clips { get; } = [.. ops.OfType<IrClipRectOp>().Skip(1).Select(static op => op.Rect)];

        internal IReadOnlyList<IrLineOp> Lines { get; } = [.. ops.OfType<IrLineOp>()];

        /// <summary>The letters of turned text and the rules below them.</summary>
        internal IReadOnlyList<IrFillPathOp> Outlines { get; } = [.. ops.OfType<IrFillPathOp>()];

        /// <summary>The filled rules under a text; the first filled rectangle of a page is its paper.</summary>
        internal IReadOnlyList<IrRect> Rules { get; } = [.. ops.OfType<IrFillRectOp>().Skip(1).Select(static op => op.Rect)];

        internal Word Word(string text) =>
            Words.Where(word => string.Equals(word.Text.Trim(), text, StringComparison.Ordinal)).ToList().ShouldHaveSingleItem();

        internal bool HasVerticalLineAt(double xPt) => Lines.Any(op =>
            Math.Abs(op.X1 - op.X2) < 0.01 && Math.Abs(op.X1 - AlignmentRun.BodyLeftPt - xPt) < 0.5);

        internal FeatureEntry? Entry(string feature, string detail) => report.Features.SingleOrDefault(entry =>
            string.Equals(entry.Id, feature, StringComparison.Ordinal) && string.Equals(entry.Detail, detail, StringComparison.Ordinal));
    }
}
