using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.2 to §8.6 for one cell at a time: text that is turned, stacked, stretched to both edges or repeated, beside
/// cells that are empty, merged or hidden.
/// </summary>
/// <remarks>
/// What Excel does in each of these cases was read off its own PDFs. The places of its letters are held by
/// <see cref="TurnedTextFixtureTests"/> and <see cref="TurnedFrameTests"/>; these tests hold the rules around them.
/// </remarks>
public sealed class TurnedAndSpreadCellTests
{
    private const double HeightPt = 60.0;

    private const string Sentence = "The quick brown fox jumps over the lazy dog and runs back to the mill";

    /// <summary>Hebrew, whose words Excel does not move apart.</summary>
    private const string Hebrew = "שלום לכל האורחים בבית היום ומחר גם";

    [Theory]
    [InlineData("Zürich", null, 45, false)]
    [InlineData("Київ", null, 45, true)]
    [InlineData("Київ", 161, 45, true)]
    [InlineData("Київ", 204, 45, false)]
    [InlineData("Αθήνα", 161, 135, false)]
    [InlineData("Αθήνα", 238, 135, true)]
    [InlineData("Київ", null, 90, false)]
    [InlineData("Київ", null, 0, false)]

    // Letters that Windows sets by rules of their own are turned as a whole; of the East Asian sets nothing is known.
    [InlineData(Hebrew, null, 45, false)]
    [InlineData("東京", 128, 45, false)]
    public void Slanted_letters_outside_the_code_page_of_their_font_are_reported(string text, int? charset, int rotation, bool reported)
    {
        Laid laid = Lay([TestSheets.Text("A1", text)], Turned(rotation), font: FontRecord.Default with { Charset = charset });

        Details(laid, Features.F_LAY_Rotation).ShouldBe(reported ? [CellContentLayout.LevelLettersDetail] : []);
    }

    [Theory]
    [InlineData("ไทย", true)]
    [InlineData("हिन्दी", true)]
    [InlineData("عربي", true)]
    [InlineData("ខ្មែរ", true)]
    [InlineData("ﻻ", true)]
    [InlineData("a א b", true)]
    [InlineData("Zürich Αθήνα Київ", false)]
    [InlineData("東京 서울", false)]
    public void The_scripts_whose_words_are_not_moved_apart_are_known(string text, bool complex) => ComplexScript.IsIn(text).ShouldBe(complex);

    [Theory]
    [InlineData("東京", true)]
    [InlineData("No. 番", true)]
    [InlineData("\u3000", true)]
    [InlineData("ひらがな", true)]
    [InlineData("ｶﾅ", true)]
    [InlineData("ＡＢ", true)]
    [InlineData("서울", true)]
    [InlineData("\u9FFF", true)]
    [InlineData("\uD7FF", true)]
    [InlineData("㎡", true)]
    [InlineData("Zürich Αθήνα Київ", false)]
    [InlineData("○ ① → ★ “a” …", false)]
    [InlineData("￥", false)]
    [InlineData("\u3400", false)]
    [InlineData("\u2F00", false)]
    [InlineData("\uA000", false)]
    [InlineData("\uD840\uDC00", false)]
    [InlineData("\u309F\u30FF\u312D\u318F\u31F0\u32FF\u33FF\uFE49\uFF5F\u115A", false)]
    public void The_letters_that_turn_the_columns_of_a_stack_round_are_known(string text, bool turns) => EastAsian.IsIn(text).ShouldBe(turns);

    [Theory]
    [InlineData(90)]
    [InlineData(45)]
    public void Turned_lines_in_fonts_of_different_heights_are_reported(int rotation)
    {
        CellFormat format = Turned(rotation, wrap: true);

        Details(Lay([Rich(("aa\n", null), ("bb", 11.0))], format), Features.F_LAY_Rotation).ShouldBeEmpty();
        Details(Lay([Rich(("aa\n", null), ("bb", 20.0))], format), Features.F_LAY_Rotation).ShouldBe([CellContentLayout.UnevenLinesDetail]);
        Details(Lay([Rich(("aa", null), ("bb", 20.0))], format), Features.F_LAY_Rotation).ShouldBeEmpty("one line has no distance to another");
    }

    [Theory]
    [InlineData(90)]
    [InlineData(45)]
    public void Turned_lines_stand_as_the_highest_of_their_letters_needs_wherever_it_is(int rotation)
    {
        CellFormat format = Turned(rotation, HorizontalAlignment.Left);
        IrRect last = Ink(Lay([Rich(("HH", null), ("HH", 20.0))], format));
        IrRect first = Ink(Lay([Rich(("HH", 20.0), ("HH", null))], format));
        IrRect small = Ink(Lay([Rich(("HH", null), ("HH", null))], format));

        (last.X + last.W).ShouldBe(first.X + first.W, tolerance: rotation == 90 ? 0.01 : 4.0);
        (small.X + small.W).ShouldBeLessThan(first.X + first.W - 3.0);
    }

    [Theory]
    [InlineData(90, true)]
    [InlineData(180, true)]
    [InlineData(45, false)]
    [InlineData(0, false)]
    public void A_text_at_a_right_angle_that_is_centred_across_columns_is_reported(int rotation, bool reported) =>
        Details(Lay([TestSheets.Text("A1", "Heading")], Turned(rotation, HorizontalAlignment.CenterContinuous)), Features.F_LAY_Rotation)
            .ShouldBe(reported ? [CellContentLayout.TurnedAcrossDetail] : []);

    [Fact]
    public void A_text_at_a_slant_ends_where_a_merged_range_begins_to_its_right()
    {
        Cell[] cells = [TestSheets.Text("A1", Sentence)];
        CellFormat format = Turned(30);

        // Three columns of 40 pt, and 60 pt of height let the text go 104 pt to the side.
        Ink(Lay(cells, format, [40.0, 40.0, 40.0, 40.0])).W.ShouldBeGreaterThan(90.0);
        Lay(cells, format, [40.0, 40.0, 40.0, 40.0]).Content.Clip.ShouldNotBeNull().W.ShouldBeGreaterThan(90.0);
        IrRect cut = Lay(cells, format, [40.0, 40.0, 40.0, 40.0], merges: [Range("C1", "D1")]).Content.Clip.ShouldNotBeNull();
        (cut.X + cut.W).ShouldBe(80.0, tolerance: 1e-9);
    }

    [Fact]
    public void A_turned_text_in_a_merged_range_ends_with_it()
    {
        // On both sides: this one ends at the right of its cell and would begin far to the left of it.
        Laid laid = Lay(
            [TestSheets.Text("A1", Sentence)], Turned(30, HorizontalAlignment.Right), [40.0, 40.0, 40.0], merges: [Range("A1", "B1")]);

        laid.Content.Clip.ShouldBe(new IrRect(0.0, 0.0, 80.0, HeightPt));
    }

    [Fact]
    public void Several_lines_at_a_right_angle_end_with_their_cell_and_one_line_does_not()
    {
        // A column narrower than a line is high.
        double[] widths = [9.0, 40.0];
        Lay([TestSheets.Text("A1", "Heading of it all")], Turned(90, wrap: true), widths).Content.Clip.ShouldBe(new IrRect(0.0, 0.0, 9.0, HeightPt));

        Laid one = Lay([TestSheets.Text("A1", "Heading")], Turned(90), widths);
        (one.Content.Clip is not IrRect clip || clip.W > 20.0).ShouldBeTrue();
    }

    [Fact]
    public void Turned_lines_that_are_spread_over_a_column_too_narrow_for_them_keep_their_distance()
    {
        // Rising they begin where they would, and falling the first one stands at the right: the rest leaves the column.
        CellFormat rising = Turned(90, HorizontalAlignment.Distributed);
        CellFormat falling = Turned(180, HorizontalAlignment.Distributed);
        CellFormat plain = Turned(90, HorizontalAlignment.Left, wrap: true);
        Cell[] cells = [TestSheets.Text("A1", "HHHHHHHH HHHHHHHH")];
        double pitch = Lines(Lay(cells, plain, [60.0]))[1] - Lines(Lay(cells, plain, [60.0]))[0];

        double[] narrow = Lines(Lay(cells, rising, [24.0]));
        (narrow[1] - narrow[0]).ShouldBe(pitch, tolerance: 1e-6);
        narrow[0].ShouldBe(Lines(Lay(cells, plain, [24.0]))[0], tolerance: 1e-6);
        double[] wide = Lines(Lay(cells, rising, [60.0]));
        (wide[1] - wide[0]).ShouldBeGreaterThan(pitch + 10.0);
        double[] fallen = Lines(Lay(cells, falling, [24.0]));
        (fallen[1] - fallen[0]).ShouldBe(-pitch, tolerance: 1e-6);
        fallen[0].ShouldBe(Lines(Lay(cells, Turned(180, HorizontalAlignment.Right, wrap: true), [24.0]))[0], tolerance: 1e-6);

        static double[] Lines(Laid laid) =>
            [.. CellOps.Paths(laid.Content).Select(static path => CellOps.Bounds(path.Path)).Select(static ink => Math.Round(ink.X, 6)).Distinct()];
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(45)]
    [InlineData(165)]
    public void Hashes_of_a_turned_number_stand_in_the_middle_of_their_row(int rotation)
    {
        // Whatever the cell says: the number itself would stand where its alignment puts it.
        IrRect[] inks =
        [
            .. new[] { VerticalAlignment.Bottom, VerticalAlignment.Top, VerticalAlignment.Center }.Select(vertical => Ink(Lay(
                [Number("A1", 123456789012)],
                Turned(rotation) with { Alignment = Turned(rotation).Alignment with { Vertical = vertical } },
                heightPt: 30.0))),
        ];

        inks[1].ShouldBe(inks[0]);
        inks[2].ShouldBe(inks[0]);
        (inks[0].Y + (inks[0].H / 2.0)).ShouldBe(15.0, tolerance: 2.0);
    }

    [Theory]
    [InlineData(45, true, 2)]
    [InlineData(45, false, 1)]
    [InlineData(90, true, 1)]
    public void Hashes_at_a_slant_in_a_cell_that_wraps_take_a_second_line(int rotation, bool wrap, int lines) =>
        Lay([Number("A1", 123456789012)], Turned(rotation, wrap: wrap), heightPt: 24.0).Content.LineCount.ShouldBe(lines);

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    public void A_number_at_a_right_angle_is_not_divided_in_a_cell_that_wraps(int rotation)
    {
        for (double heightPt = 12.0; heightPt < 60.0; heightPt += 3.0)
        {
            Lay([Number("A1", 1234567)], Turned(rotation, wrap: true), heightPt: heightPt).Content.LineCount.ShouldBe(1, $"a row of {heightPt} pt");
        }
    }

    [Theory]
    [InlineData(90, HorizontalAlignment.Justify, VerticalAlignment.Bottom)]
    [InlineData(90, HorizontalAlignment.Distributed, VerticalAlignment.Bottom)]
    [InlineData(180, HorizontalAlignment.General, VerticalAlignment.Justify)]
    [InlineData(45, HorizontalAlignment.General, VerticalAlignment.Distributed)]
    public void Justified_and_distributed_a_turned_text_is_divided_like_one_that_wraps(int rotation, HorizontalAlignment horizontal, VerticalAlignment vertical)
    {
        CellFormat format = Turned(rotation, horizontal);
        format = format with { Alignment = format.Alignment with { Vertical = vertical } };

        Lay([TestSheets.Text("A1", "Comments")], format, [60.0], heightPt: 24.0).Content.LineCount.ShouldBeGreaterThan(1);
        Lay([TestSheets.Text("A1", "Comments")], format, [60.0], heightPt: 100.0).Content.LineCount.ShouldBe(1);
    }

    /// <summary>FS-03 §8.6: a row in which Excel prints a slanted heading on two lines, and the next higher one, in which it has one.</summary>
    [Theory]
    [InlineData(45, "Region", "Calibri", 11.0, 284, 288)]
    [InlineData(45, "Total amount", "Calibri", 11.0, 459, 462)]
    [InlineData(135, "Total amount", "Calibri", 11.0, 459, 462)]
    [InlineData(45, "Region", "Calibri", 14.0, 359, 363)]
    [InlineData(45, "Total amount", "Calibri", 14.0, 580, 583)]
    [InlineData(30, "Region", "Calibri", 11.0, 245, 249)]
    [InlineData(30, "Total amount", "Calibri", 11.0, 370, 373)]
    [InlineData(60, "Region", "Calibri", 11.0, 302, 306)]
    [InlineData(60, "Total amount", "Calibri", 14.0, 655, 658)]
    [InlineData(45, "Region", "Arial", 10.0, 274, 277)]
    [InlineData(135, "Region", "Arial", 10.0, 274, 277)]
    [InlineData(30, "Total amount", "Times New Roman", 12.0, 391, 395)]
    [InlineData(60, "Total amount", "Times New Roman", 12.0, 548, 551)]
    public void A_slanted_heading_stands_on_one_line_from_the_row_on_in_which_Excel_prints_it_so(
        int rotation, string heading, string font, double sizePt, int twoLinesPx, int oneLinePx)
    {
        // Rows one pixel of the display apart, as they are printed at 600 to the inch (2027-01-01, build 16.0.20625).
        Lines(twoLinesPx).ShouldBeGreaterThan(1);
        Lines(oneLinePx).ShouldBe(1);

        int Lines(int heightPx) => Lay(
            [TestSheets.Text("A1", heading)],
            Turned(rotation, wrap: true),
            heightPt: heightPx * PrintedGrid.PrinterPixelPt,
            font: FontRecord.Default with { Name = font, SizePt = sizePt }).Content.LineCount;
    }

    [Theory]
    [InlineData(HorizontalAlignment.Fill, 45, true)]
    [InlineData(HorizontalAlignment.Fill, 0, true)]
    [InlineData(HorizontalAlignment.Left, 45, false)]
    public void An_indent_that_a_repeated_text_leaves_out_is_reported(HorizontalAlignment horizontal, int rotation, bool reported)
    {
        CellFormat format = Turned(rotation, horizontal);
        Laid laid = Lay([TestSheets.Text("A1", "ab")], format with { Alignment = format.Alignment with { Indent = 2 } });

        Entries(laid, Features.F_LAY_Indent).Any(static entry => entry.Status != FeatureStatus.Rendered).ShouldBe(reported);
    }

    [Fact]
    public void A_column_of_a_stack_without_a_letter_keeps_its_place()
    {
        double[] apart = Axes("a\n\nb");
        double[] beside = Axes("a\nb");

        (apart[1] - apart[0]).ShouldBe(2.0 * (beside[1] - beside[0]), tolerance: 0.01);

        static double[] Axes(string text) =>
        [
            .. Lay([TestSheets.Text("A1", text)], Turned(CellAlignment.StackedRotation, HorizontalAlignment.Left, wrap: true)).Ops
                .Select(static op => op.XPt + (op.Glyphs.Sum(static glyph => glyph.AdvPt) / 2.0)),
        ];
    }

    /// <summary>What Excel prints of a stacked number in Calibri 11 (FS-03 §8.1), a bar between two columns.</summary>
    /// <param name="value">The number.</param>
    /// <param name="heightPt">The height of its row.</param>
    /// <param name="wrap">Whether the cell wraps.</param>
    /// <param name="shown">Its letters.</param>
    [Theory]
    [InlineData(1234567.89, 60.0, false, "1234567.89")]
    [InlineData(1234567.89, 45.0, false, "1234568")]
    [InlineData(1234567.89, 30.0, false, "1E+06")]
    [InlineData(0.123456789, 52.0, false, "0.123457")]
    [InlineData(0.123456789, 27.0, false, "0.12")]
    [InlineData(-1234.5678, 42.0, false, "-1234.6")]
    [InlineData(-1234.5678, 39.0, false, "-1235")]
    [InlineData(0.00001234, 36.0, false, "1E-05")]
    [InlineData(0.00001234, 30.0, false, "0")]
    [InlineData(123456789012.0, 30.0, false, "1E+11")]
    [InlineData(2024.0, 15.0, false, "2024")]
    [InlineData(2024.0, 8.0, false, "#")]
    [InlineData(7.0, 8.0, false, "7")]
    [InlineData(1234567.89, 56.0, true, "123|456|7.9")]
    [InlineData(1234567.89, 42.0, true, "1E|+0|6")]
    [InlineData(2024.0, 48.0, true, "202|4")]
    public void A_stacked_number_is_as_short_as_in_Excel(double value, double heightPt, bool wrap, string shown)
    {
        CellFormat format = Turned(CellAlignment.StackedRotation, HorizontalAlignment.Left, wrap);
        Laid laid = Lay([Number("A1", value)], format, heightPt: heightPt);

        Columns(laid).ShouldBe(shown);
        Details(laid, Features.F_LAY_Stacked).ShouldBeEmpty();
    }

    [Fact]
    public void A_stacked_number_stays_whole_in_a_format_of_its_own_and_where_its_cell_shrinks()
    {
        CellFormat format = Turned(CellAlignment.StackedRotation);
        CellFormat grouped = format with { NumberFormatId = 4 };

        Columns(Lay([Number("A1", 1234.5)], grouped, heightPt: 40.0)).ShouldBe("1,234.50");
        Columns(Lay([Number("A1", 1234.5)], Wrapped(grouped), heightPt: 60.0)).ShouldBe("1,23|4.50");
        Columns(Lay([Number("A1", 1234567.89)], Fitted(format), heightPt: 40.0)).ShouldBe("1234567.89");
    }

    /// <summary>
    /// Stacked text stands in the middle of the columns it is centred across, and a number there is as long as they are wide.
    /// </summary>
    [Fact]
    public void A_stacked_text_is_centred_across_its_columns()
    {
        CellFormat format = Turned(CellAlignment.StackedRotation, HorizontalAlignment.CenterContinuous);
        Cell beside = TestSheets.Text("B1", "x");
        Laid alone = Lay([TestSheets.Text("A1", "ab"), beside], format, widthsPt: [40.0, 60.0]);
        Laid across = Lay([TestSheets.Text("A1", "ab")], format, widthsPt: [40.0, 60.0]);

        (Axis(across.Ops[0]) - Axis(alone.Ops[0])).ShouldBe(30.0, tolerance: 0.01);
        across.Content.AcrossTo.ShouldBe(2);
        across.Content.Clip.ShouldBeNull();
        Details(across, Features.F_LAY_Stacked).ShouldBeEmpty();

        Columns(Lay([Number("A1", 1234567.89), beside], format, widthsPt: [32.0, 60.0], heightPt: 160.0)).ShouldBe("1E+06");
        Columns(Lay([Number("A1", 1234567.89)], format, widthsPt: [32.0, 60.0], heightPt: 160.0)).ShouldBe("1234567.89");
    }

    [Theory]
    [InlineData("Total", 40.0, true, true)]
    [InlineData("Total", 80.0, true, false)]
    [InlineData("one\ntwo", 160.0, true, true)]
    [InlineData("one\ntwo", 160.0, false, true)]
    [InlineData("Grand total", 180.0, true, true)]
    [InlineData("Grand total", 180.0, false, false)]
    public void What_Excel_prints_over_each_other_or_further_to_the_left_is_reported(string text, double heightPt, bool run, bool reported)
    {
        Cell[] cells = run ? [TestSheets.Text("A1", text)] : [TestSheets.Text("A1", text), TestSheets.Text("B1", "x")];
        Laid laid = Lay(cells, Turned(CellAlignment.StackedRotation, HorizontalAlignment.CenterContinuous), heightPt: heightPt);

        Details(laid, Features.F_LAY_Stacked).ShouldBe(reported ? [CellContentLayout.StackedAcrossDetail] : []);
    }

    /// <summary>
    /// At a right angle Excel sets a text that does not wrap as though it ended before its first line feed, and what follows
    /// goes on over the edge of the row, which cuts it (FS-03 §8.6). At a slant all of it counts.
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    /// <param name="vertical">Its vertical alignment.</param>
    /// <param name="same">Whether the text begins where the first of its words does alone.</param>
    [Theory]
    [InlineData(90, VerticalAlignment.Bottom, true)]
    [InlineData(90, VerticalAlignment.Center, true)]
    [InlineData(90, VerticalAlignment.Top, true)]
    [InlineData(180, VerticalAlignment.Bottom, true)]
    [InlineData(180, VerticalAlignment.Center, true)]
    [InlineData(45, VerticalAlignment.Top, false)]
    [InlineData(135, VerticalAlignment.Bottom, false)]
    public void A_line_feed_ends_what_counts_of_a_text_at_a_right_angle(int rotation, VerticalAlignment vertical, bool same)
    {
        CellFormat format = Turned(rotation);
        format = format with { Alignment = format.Alignment with { Vertical = vertical } };
        Laid word = Lay([TestSheets.Text("A1", "one")], format);
        Laid text = Lay([TestSheets.Text("A1", "one\nand many letters after it")], format, paintLimit: new IrRect(-200.0, -200.0, 600.0, 500.0));

        double moved = rotation > 90 ? Ink(text).Y - Ink(word).Y : Ink(text).Y + Ink(text).H - Ink(word).Y - Ink(word).H;
        (Math.Abs(moved) < 1.0).ShouldBe(same);
        if (same)
        {
            // What follows is drawn behind it, and the row cuts what stands outside.
            Ink(text).H.ShouldBeGreaterThan(Ink(word).H + 20.0);
            text.Content.Clip.ShouldNotBeNull().H.ShouldBe(HeightPt, tolerance: 0.01);
        }
    }

    [Fact]
    public void The_line_feed_may_stand_in_any_part_of_a_text_of_several_formats()
    {
        Laid parts = Lay([Rich(("on", 11.0), ("e\nand", 11.0), (" more", 11.0))], Turned(180));
        Laid whole = Lay([TestSheets.Text("A1", "one\nand more")], Turned(180));

        Ink(parts).Y.ShouldBe(Ink(whole).Y, tolerance: 0.01);
        parts.Content.Clip.ShouldBe(whole.Content.Clip);
    }

    [Theory]
    [InlineData("Cambria", false, false, 45, true)]
    [InlineData("cambria", false, false, 135, true)]
    [InlineData("Cambria", true, false, 45, false)]
    [InlineData("Cambria", false, true, 45, false)]
    [InlineData("Cambria", false, false, 90, false)]
    [InlineData("Calibri", false, false, 45, false)]
    public void Slanted_letters_that_Excel_prints_lower_are_reported(string family, bool bold, bool italic, int rotation, bool reported)
    {
        Laid laid = Lay([TestSheets.Text("A1", "Hen")], Turned(rotation), font: FontRecord.Default with { Name = family, Bold = bold, Italic = italic });

        Details(laid, Features.F_LAY_Rotation).ShouldBe(reported ? [CellContentLayout.LowLettersDetail] : []);
    }

    /// <summary>Which texts Excel shrinks in a row of 40 pt, by its own print (FS-03 §8.7).</summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    /// <param name="widthPt">The width of its column.</param>
    /// <param name="text">What it holds.</param>
    /// <param name="shrunk">Whether Excel prints it smaller.</param>
    [Theory]
    [InlineData(90, 39.5, "Totals x", false)]
    [InlineData(90, 39.5, "Totals xx", true)]
    [InlineData(90, 11.2, "Totals x", false)]
    [InlineData(180, 39.5, "Totals xx", true)]
    [InlineData(45, 79.0, "Totals x", false)]
    [InlineData(45, 79.0, "Totals xx", true)]
    [InlineData(45, 17.0, "i", false)]
    [InlineData(45, 17.0, "Tot", true)]
    [InlineData(20, 39.5, "Totals", false)]
    [InlineData(20, 39.5, "Totals x", true)]
    [InlineData(20, 79.0, "Totals xxxx", false)]
    [InlineData(20, 79.0, "Quarterly result", true)]
    [InlineData(CellAlignment.StackedRotation, 39.5, "i", false)]
    [InlineData(CellAlignment.StackedRotation, 39.5, "Tot", true)]
    public void A_turned_text_that_Excel_shrinks_is_reported(int rotation, double widthPt, string text, bool shrunk)
    {
        CellFormat format = Turned(rotation);
        Laid Of(CellFormat own) => Lay([TestSheets.Text("A1", text)], own, widthsPt: [widthPt, 60.0], heightPt: 40.0);

        Details(Of(Fitted(format)), Features.F_LAY_Shrink).ShouldBe(shrunk ? [CellContentLayout.TurnedShrinkDetail] : []);
        Details(Of(format), Features.F_LAY_Shrink).ShouldBeEmpty();
        Details(Of(Wrapped(Fitted(format))), Features.F_LAY_Shrink).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1234567.89, true)]
    [InlineData(12.0, false)]
    public void A_turned_number_that_is_shortened_where_Excel_shrinks_it_is_reported(double number, bool shrunk)
    {
        Laid laid = Lay([Number("A1", number)], Fitted(Turned(90)), heightPt: 40.0);

        Details(laid, Features.F_LAY_Shrink).ShouldBe(shrunk ? [CellContentLayout.TurnedShrinkDetail] : []);
    }

    [Fact]
    public void Words_of_a_script_with_rules_of_its_own_are_not_moved_apart()
    {
        // Justified such a text is set at the left like any other that wraps, upright and along its turned lines.
        CellFormat left = Upright(HorizontalAlignment.Left, wrap: true);
        CellFormat justified = Upright(HorizontalAlignment.Justify);
        Letters(Lay([TestSheets.Text("A1", Hebrew)], justified)).ShouldBe(Letters(Lay([TestSheets.Text("A1", Hebrew)], left)));
        Letters(Lay([TestSheets.Text("A1", Sentence)], justified)).ShouldNotBe(Letters(Lay([TestSheets.Text("A1", Sentence)], left)));

        CellFormat turned = Turned(90, HorizontalAlignment.Left, wrap: true);
        CellFormat along = turned with { Alignment = turned.Alignment with { Vertical = VerticalAlignment.Justify } };
        CellFormat foot = turned with { Alignment = turned.Alignment with { Vertical = VerticalAlignment.Bottom } };
        Height(Hebrew, along).ShouldBe(Height(Hebrew, foot), tolerance: 1e-9);
        Height(Sentence, along).ShouldBeGreaterThan(Height(Sentence, foot) + 2.0);

        static double Height(string text, CellFormat format) => Ink(Lay([TestSheets.Text("A1", text)], format)).H;
        static string Letters(Laid laid) => string.Join(' ', laid.Ops.SelectMany(static op => op.Glyphs).Select(static glyph => Math.Round(glyph.AdvPt, 4)));
    }

    /// <summary>Distributed along the letters such a text is not centred: it stands where it begins, and so it does when it is stacked.</summary>
    /// <param name="rotation">How the text stands.</param>
    /// <param name="text">The text.</param>
    /// <param name="like">The alignment that sets it at the same place.</param>
    [Theory]
    [InlineData(90, "שלום", VerticalAlignment.Bottom)]
    [InlineData(180, "שלום", VerticalAlignment.Top)]
    [InlineData(CellAlignment.StackedRotation, "שלום", VerticalAlignment.Top)]
    [InlineData(90, "Name", VerticalAlignment.Center)]
    [InlineData(180, "Name", VerticalAlignment.Center)]
    [InlineData(CellAlignment.StackedRotation, "Name", VerticalAlignment.Center)]
    public void One_word_distributed_along_the_letters_stands_in_the_middle_or_where_it_begins(int rotation, string text, VerticalAlignment like)
    {
        Top(VerticalAlignment.Distributed).ShouldBe(Top(like), tolerance: 1e-6);

        double Top(VerticalAlignment vertical)
        {
            CellFormat format = Turned(rotation, HorizontalAlignment.Left, wrap: true);
            Laid laid = Lay([TestSheets.Text("A1", text)], format with { Alignment = format.Alignment with { Vertical = vertical } }, heightPt: 120.0);
            return rotation == CellAlignment.StackedRotation ? laid.Ops.Min(static op => op.YBaselinePt) : Ink(laid).Y;
        }
    }

    /// <summary>The room that a format leaves for a sign is as wide as the sign on one level line, and a blank everywhere else (FS-03 §8.1).</summary>
    /// <param name="rotation">How the value stands.</param>
    /// <param name="horizontal">Its alignment.</param>
    /// <param name="vertical">Its vertical alignment.</param>
    /// <param name="wrap">Whether the cell wraps.</param>
    /// <param name="blank">Whether it is a blank there.</param>
    [Theory]
    [InlineData(0, HorizontalAlignment.Left, VerticalAlignment.Bottom, false, false)]
    [InlineData(0, HorizontalAlignment.Right, VerticalAlignment.Bottom, false, false)]
    [InlineData(0, HorizontalAlignment.Left, VerticalAlignment.Bottom, true, true)]
    [InlineData(0, HorizontalAlignment.Justify, VerticalAlignment.Bottom, false, true)]
    [InlineData(0, HorizontalAlignment.Left, VerticalAlignment.Distributed, false, true)]
    [InlineData(0, HorizontalAlignment.Fill, VerticalAlignment.Bottom, false, true)]
    [InlineData(45, HorizontalAlignment.Left, VerticalAlignment.Bottom, false, true)]
    [InlineData(90, HorizontalAlignment.Left, VerticalAlignment.Bottom, false, true)]
    [InlineData(CellAlignment.StackedRotation, HorizontalAlignment.Left, VerticalAlignment.Bottom, false, true)]
    public void The_room_for_a_sign_is_a_blank_but_on_one_level_line(
        int rotation, HorizontalAlignment horizontal, VerticalAlignment vertical, bool wrap, bool blank)
    {
        CellFormat format = Turned(rotation, horizontal, wrap) with { NumberFormatId = 200 };
        format = format with { Alignment = format.Alignment with { Vertical = vertical } };

        string skipped = Drawn("\"i\"_W\"l\"");

        (skipped == Drawn("\"i l\"")).ShouldBe(blank);
        (skipped == Drawn("\"il\"")).ShouldBeFalse();

        string Drawn(string code) => string.Join(' ', Lay([Number("A1", 7)], format, heightPt: 120.0, code: code).Content.Ops.SelectMany(Places));

        static IEnumerable<string> Places(IrOp op) => op switch
        {
            IrTextOp text => text.Glyphs
                .Select((glyph, at) => (glyph.Gid, X: text.XPt + text.Glyphs.Take(at).Sum(static before => before.AdvPt), Blank: text.Unicode[at] == ' '))
                .Where(static letter => !letter.Blank)
                .Select(letter => FormattableString.Invariant($"{letter.Gid}@{letter.X:0.000},{text.YBaselinePt:0.000}")),
            IrFillPathOp path => path.Path.Where(static segment => segment.Args.Length > 0)
                .Select(static segment => FormattableString.Invariant($"{segment.Args[0]:0.000},{segment.Args[1]:0.000}")),
            _ => [],
        };
    }

    /// <summary>In a cell that wraps the copies of a <c>*</c> are letters of the text, and what they leave over stands behind it (FS-03 §8.5).</summary>
    /// <param name="horizontal">The alignment of the cell.</param>
    /// <param name="code">Its number format.</param>
    /// <param name="text">What the line is, a run of hyphens as one.</param>
    /// <param name="left">Whether it begins at the left edge.</param>
    [Theory]
    [InlineData(HorizontalAlignment.General, "0*-", "7-", true)]
    [InlineData(HorizontalAlignment.Left, "0*-", "7-", true)]
    [InlineData(HorizontalAlignment.Right, "0*-", "7-", false)]
    [InlineData(HorizontalAlignment.Right, "*-0", "-7", false)]
    [InlineData(HorizontalAlignment.Center, "0*-", "7-", false)]
    public void In_a_cell_that_wraps_the_copies_of_a_character_are_letters_of_the_text(
        HorizontalAlignment horizontal, string code, string text, bool left)
    {
        CellFormat format = Upright(horizontal, wrap: true) with { NumberFormatId = 200 };
        Laid laid = Lay([Number("A1", 7)], format, [63.0], code: code);
        IrTextOp line = laid.Ops.ShouldHaveSingleItem();
        double hyphen = Lay([TestSheets.Text("A1", "-")], Upright(HorizontalAlignment.Left)).Ops.ShouldHaveSingleItem().Glyphs.ShouldHaveSingleItem().AdvPt;
        double edge = Lay([TestSheets.Text("A1", "7")], Upright(HorizontalAlignment.Left, wrap: true), [63.0]).Ops.ShouldHaveSingleItem().XPt;

        System.Text.RegularExpressions.Regex.Replace(line.Unicode, "-+", "-").ShouldBe(text);
        double end = line.XPt + line.Glyphs.Sum(static glyph => glyph.AdvPt);
        (63.0 - edge - end).ShouldBeLessThan(hyphen + 1.0, "as many as there is room for");
        (Math.Abs(line.XPt - edge) < 1e-6).ShouldBe(left);
        Details(laid, Features.F_NUM_FillSkip).ShouldBeEmpty();
    }

    /// <summary>The room for the copies is less by the indent, once under justify and twice under distributed (FS-03 §8.1).</summary>
    [Fact]
    public void Under_justify_an_indent_takes_half_the_copies_that_it_takes_under_distributed()
    {
        int whole = Hyphens(HorizontalAlignment.Justify, 0);

        Hyphens(HorizontalAlignment.Distributed, 0).ShouldBe(whole);
        int justified = whole - Hyphens(HorizontalAlignment.Justify, 3);
        int distributed = whole - Hyphens(HorizontalAlignment.Distributed, 3);
        justified.ShouldBeGreaterThan(4);
        distributed.ShouldBeInRange((2 * justified) - 1, (2 * justified) + 1);

        static int Hyphens(HorizontalAlignment horizontal, int indent)
        {
            CellFormat format = Upright(horizontal) with { NumberFormatId = 200 };
            format = format with { Alignment = format.Alignment with { Indent = indent } };
            return Lay([Number("A1", 7)], format, [120.0], code: "0*-").Ops.Sum(static op => op.Unicode.Count(static letter => letter == '-'));
        }
    }

    /// <summary>Whether a number has room is asked with the skip as wide as it is drawn (FS-03 §8.1).</summary>
    /// <param name="horizontal">The alignment of the cell.</param>
    /// <param name="hashes">Whether hashes stand in it.</param>
    [Theory]
    [InlineData(HorizontalAlignment.Left, true)]
    [InlineData(HorizontalAlignment.Distributed, false)]
    [InlineData(HorizontalAlignment.Fill, false)]
    public void A_number_has_room_where_its_skip_is_only_a_blank(HorizontalAlignment horizontal, bool hashes)
    {
        Laid laid = Lay([Number("A1", 7)], Upright(horizontal) with { NumberFormatId = 200 }, [22.0], code: "\"il\"_W0");

        laid.Ops.Any(static op => op.Unicode.Contains('#', StringComparison.Ordinal)).ShouldBe(hashes);
    }

    /// <summary>The <c>#</c> that is left out for a leading skip is left out on one level line only (FS-03 §8.1).</summary>
    /// <param name="horizontal">The alignment of the cell.</param>
    /// <param name="wrap">Whether the cell wraps.</param>
    /// <param name="left">Whether one is left out.</param>
    [Theory]
    [InlineData(HorizontalAlignment.Left, false, true)]
    [InlineData(HorizontalAlignment.Left, true, false)]
    [InlineData(HorizontalAlignment.Distributed, false, false)]
    [InlineData(HorizontalAlignment.Fill, false, false)]
    public void The_hash_for_a_leading_skip_is_left_out_on_one_level_line(HorizontalAlignment horizontal, bool wrap, bool left)
    {
        Hashes("_(0").ShouldBe(Hashes("0") - (left ? 1 : 0));

        int Hashes(string code) =>
            Lay([Number("A1", 12345678)], Upright(horizontal, wrap) with { NumberFormatId = 200 }, [40.0], code: code)
                .Ops.Sum(static op => op.Unicode.Count(static letter => letter == '#'));
    }

    [Fact]
    public void Blanks_side_by_side_are_one_gap_of_a_column_that_is_spread_over_the_height()
    {
        double[] top = Places(VerticalAlignment.Top);
        double[] spread = Places(VerticalAlignment.Distributed);

        // "ab  c d" is two gaps, and both are wider by the same.
        double[] moved = [.. spread.Zip(top, static (after, before) => after - before)];
        moved[1].ShouldBe(moved[0], 0.01);
        moved[2].ShouldBeGreaterThan(moved[1] + 10.0);
        (moved[3] - moved[2]).ShouldBe(moved[2] - moved[1], 0.01);

        static double[] Places(VerticalAlignment vertical)
        {
            CellFormat format = Turned(CellAlignment.StackedRotation, HorizontalAlignment.Left, wrap: true);
            return
            [
                .. Lay([TestSheets.Text("A1", "ab  c d")], format with { Alignment = format.Alignment with { Vertical = vertical } }, heightPt: 200.0).Ops
                    .Where(static op => op.Unicode != " ")
                    .Select(static op => op.YBaselinePt),
            ];
        }
    }

    /// <summary>An indent takes room from the letters of a stack, twice where the text stands at neither edge (FS-03 §8.4).</summary>
    /// <param name="vertical">The vertical alignment of the cell.</param>
    /// <param name="times">How often the indent counts.</param>
    [Theory]
    [InlineData(VerticalAlignment.Top, 1)]
    [InlineData(VerticalAlignment.Bottom, 1)]
    [InlineData(VerticalAlignment.Center, 2)]
    [InlineData(VerticalAlignment.Justify, 2)]
    [InlineData(VerticalAlignment.Distributed, 2)]
    public void An_indent_takes_room_from_the_letters_of_a_stack_that_wraps(VerticalAlignment vertical, int times)
    {
        const double IndentPt = 7.56;
        double[] heights = [.. Enumerable.Range(0, 30).Select(static step => 60.0 + (2.0 * step))];

        int[] indented = [.. heights.Select(height => Letters(height, 1))];

        indented.ShouldBe([.. heights.Select(height => Letters(height - (times * IndentPt), 0))]);
        indented.ShouldNotBe([.. heights.Select(height => Letters(height - ((3 - times) * IndentPt), 0))]);

        int Letters(double heightPt, int indent)
        {
            CellFormat format = Turned(CellAlignment.StackedRotation, HorizontalAlignment.Left, wrap: true);
            format = format with { Alignment = format.Alignment with { Vertical = vertical, Indent = indent } };
            return Lay([TestSheets.Text("A1", "abcdefghijklmn")], format, heightPt: heightPt).Content.LineCount;
        }
    }

    [Fact]
    public void In_a_cell_that_wraps_and_shrinks_its_text_no_character_is_repeated()
    {
        CellFormat format = Upright(HorizontalAlignment.General, wrap: true) with { NumberFormatId = 200 };
        format = format with { Alignment = format.Alignment with { ShrinkToFit = true } };

        Lay([Number("A1", 7)], format, code: "0*-").Ops.ShouldHaveSingleItem().Unicode.ShouldBe("7");
    }

    [Fact]
    public void A_line_feed_in_a_repeated_text_costs_room_and_moves_no_copy()
    {
        CellFormat fill = Upright(HorizontalAlignment.Fill);
        double[] widths = [200.0];
        double[] plain = Starts("onetwo");
        double[] feeds = Starts("one\ntwo");

        feeds.Length.ShouldBeLessThan(plain.Length);
        feeds.ShouldBe(plain[..feeds.Length], tolerance: 0.25, "but for the pair of letters at the line feed");

        double[] Starts(string text) =>
            [.. Lay([TestSheets.Text("A1", text)], fill, widths).Ops.Where(static op => op.Unicode[0] == 'o').Select(static op => op.XPt)];
    }

    /// <summary>A repeated text has one line, and an alignment that spreads lines over the height sets it at the foot (FS-03 §8.3).</summary>
    /// <param name="rotation">How it stands.</param>
    /// <param name="vertical">Its vertical alignment.</param>
    [Theory]
    [InlineData(0, VerticalAlignment.Justify)]
    [InlineData(0, VerticalAlignment.Distributed)]
    [InlineData(90, VerticalAlignment.Distributed)]
    [InlineData(CellAlignment.StackedRotation, VerticalAlignment.Distributed)]
    public void A_repeated_text_stands_at_the_foot_of_a_cell_that_spreads_its_lines(int rotation, VerticalAlignment vertical)
    {
        Foot(vertical).ShouldBe(Foot(VerticalAlignment.Bottom), tolerance: 1e-6);
        Foot(VerticalAlignment.Center).ShouldBeLessThan(Foot(VerticalAlignment.Bottom) - 5.0);

        double Foot(VerticalAlignment own)
        {
            CellFormat format = Turned(rotation, HorizontalAlignment.Fill);
            Laid laid = Lay([TestSheets.Text("A1", "ab")], format with { Alignment = format.Alignment with { Vertical = own } }, heightPt: 120.0);
            return rotation == 90 ? Ink(laid).Y + Ink(laid).H : laid.Ops.Max(static op => op.YBaselinePt);
        }
    }

    /// <summary>East Asian text in a stack is read from the right, column by column, and the cell cuts what stands outside it (FS-03 §8.6).</summary>
    /// <param name="text">A text of two columns, line by line.</param>
    /// <param name="horizontal">The alignment of the cell.</param>
    /// <param name="columns">The columns on the page, from the left.</param>
    /// <param name="outside">Whether one of them stands at the left of the cell.</param>
    [Theory]
    [InlineData("ab\ncd", HorizontalAlignment.Left, "ab|cd", false)]
    [InlineData("東a\ncd", HorizontalAlignment.Left, "cd|東a", false)]
    [InlineData("東a\ncd", HorizontalAlignment.Justify, "cd|東a", false)]
    [InlineData("東a\ncd", HorizontalAlignment.Distributed, "cd|東a", true)]
    public void East_Asian_columns_stand_from_right_to_left(string text, HorizontalAlignment horizontal, string columns, bool outside)
    {
        Laid laid = Lay([TestSheets.Text("A1", text)], Turned(CellAlignment.StackedRotation, horizontal, wrap: true), heightPt: 120.0);

        Columns(laid).ShouldBe(columns);
        (laid.Ops.Min(static op => op.XPt) < 0.0).ShouldBe(outside);
        if (outside)
        {
            IrRect clip = laid.Content.Clip.ShouldNotBeNull();
            clip.X.ShouldBe(0.0);
            clip.W.ShouldBe(60.0);
        }
    }

    [Theory]
    [InlineData("0*-", true)]
    [InlineData("_(* #,##0.00_)", true)]
    [InlineData("#,##0.00_)", false)]
    public void A_character_that_fills_a_stack_is_reported(string code, bool reported)
    {
        CellFormat format = Turned(CellAlignment.StackedRotation) with { NumberFormatId = 200 };
        Laid laid = Lay([Number("A1", 12)], format, heightPt: 120.0, code: code);

        Details(laid, Features.F_NUM_FillSkip).ShouldBe(reported ? [CellContentLayout.StackedFillDetail] : []);
        laid.Ops.Count.ShouldBeLessThan(12, "it goes along the letters, not across the column");
    }

    [Theory]
    [InlineData(HorizontalAlignment.Justify)]
    [InlineData(HorizontalAlignment.Distributed)]
    public void A_number_that_the_indent_of_a_stretched_cell_leaves_too_little_room_is_divided(HorizontalAlignment horizontal)
    {
        // It has room in the column and none beside the indent, which is taken from both sides.
        CellFormat format = Upright(horizontal);
        Laid plain = Lay([Number("A1", 1234567)], format, [50.0]);
        Laid indented = Lay([Number("A1", 1234567)], format with { Alignment = format.Alignment with { Indent = 1 } }, [50.0]);

        plain.Content.LineCount.ShouldBe(1);
        indented.Content.LineCount.ShouldBeGreaterThan(1);
        string.Concat(indented.Ops.Select(static op => op.Unicode)).ShouldBe("1234567");
    }

    [Theory]
    [InlineData(UnderlineKind.Single, true)]
    [InlineData(UnderlineKind.SingleAccounting, false)]
    public void Under_a_line_that_is_stretched_each_word_has_a_rule_of_its_own(UnderlineKind underline, bool words)
    {
        FontRecord font = FontRecord.Default with { Underline = underline };
        Laid laid = Lay([TestSheets.Text("A1", "one two six ten elevenandmoreofit")], Upright(HorizontalAlignment.Justify), [90.0], font: font);

        laid.Content.LineCount.ShouldBe(2);
        double first = laid.Content.Ops.OfType<IrFillRectOp>().Min(static rule => rule.Rect.Y);
        laid.Content.Ops.OfType<IrFillRectOp>().Count(rule => rule.Rect.Y < first + 1.0).ShouldBe(words ? 4 : 1);
        laid.Content.Ops.OfType<IrTextOp>().ShouldNotBeEmpty();
    }

    [Fact]
    public void A_repeated_text_is_not_shrunk()
    {
        CellFormat format = Upright(HorizontalAlignment.Fill);
        Laid laid = Lay([TestSheets.Text("A1", Sentence)], format with { Alignment = format.Alignment with { ShrinkToFit = true } }, [40.0]);

        laid.Ops.ShouldAllBe(static op => op.SizePt == LayoutEngineRun.NormalSizePt);
        laid.Content.Clip.ShouldNotBeNull().W.ShouldBeLessThanOrEqualTo(40.0);
        Entries(laid, Features.F_LAY_Shrink).ShouldBeEmpty();
    }

    [Fact]
    public void A_repeated_text_goes_over_the_empty_cells_that_are_repeated_too()
    {
        CellFormat fill = Upright(HorizontalAlignment.Fill);
        double[] widths = [40.0, 40.0, 0.0, 40.0, 40.0];
        Cell a = TestSheets.Text("A1", "ab");
        int alone = Lay([a], fill, widths).Ops.Count;

        // Up to D, over the hidden C, which the file need not state. E has none of it.
        Laid run = Lay([a, Blank("B1", 0), Blank("D1", 0)], fill, widths);
        run.Ops.Count.ShouldBeInRange(alone * 3, (alone * 3) + 2);
        CellReach reach = run.Content.Reach.ShouldNotBeNull("the lines under it go");
        reach.FromPt.ShouldBe(0.0);
        reach.ToPt.ShouldBeInRange(80.0, 120.0);

        // A value and a merged range end it.
        Lay([a, TestSheets.Text("B1", "x", 0), Blank("D1", 0)], fill, widths).Ops.Count.ShouldBe(alone);
        Lay([a, Blank("B1", 0), Blank("C1", 0), Blank("D1", 0)], fill, widths, merges: [Range("B1", "B2")]).Ops.Count.ShouldBe(alone);
    }

    [Fact]
    public void Copies_behind_the_edge_of_the_page_are_not_drawn()
    {
        // Forty cells and a page that shows the first two of them.
        double[] widths = [.. Enumerable.Repeat(40.0, 40)];
        Cell[] cells = [TestSheets.Text("A1", "ab"), .. Enumerable.Range(2, 39).Select(static column => Blank(new CellRef(1, column).ToA1(), 0))];
        CellFormat fill = Upright(HorizontalAlignment.Fill);

        Lay(cells, fill, widths).Ops.Max(static op => op.XPt).ShouldBeGreaterThan(1500.0);
        Lay(cells, fill, widths, paintLimit: new IrRect(0.0, 0.0, 80.0, HeightPt)).Ops.Max(static op => op.XPt).ShouldBeLessThan(80.0);
    }

    [Fact]
    public void A_page_in_the_middle_of_a_merged_range_sets_only_the_copies_it_shows()
    {
        // One hyphen over thousands of columns stands on hundreds of pages: each has to begin with its own first copy.
        double[] widths = [.. Enumerable.Repeat(40.0, 40)];
        CellRange[] merged = [Range("A1", "AN1")];
        CellFormat fill = Upright(HorizontalAlignment.Fill);
        Cell[] cells = [TestSheets.Text("A1", "ab")];
        double[] all = [.. Lay(cells, fill, widths, merges: merged).Ops.Select(static op => op.XPt)];

        double[] shown = [.. Lay(cells, fill, widths, merges: merged, paintLimit: new IrRect(800.0, 0.0, 80.0, HeightPt)).Ops.Select(static op => op.XPt)];

        double step = all[1] - all[0];
        shown.ShouldBe(all.Where(x => x + step > 800.0 && x < 880.0), tolerance: 1e-6);
    }

    [Fact]
    public void At_a_slant_a_repeated_text_has_a_copy_for_each_cell_that_shows()
    {
        CellFormat fill = Turned(20, HorizontalAlignment.Fill);
        double[] widths = [40.0, 40.0, 0.0, 40.0];
        Cell a = TestSheets.Text("A1", "HI ");
        double one = Ink(Lay([a], fill, widths)).W;

        // Three cells show of A to D: three copies, each as long as the text with its space.
        double three = Ink(Lay([a, Blank("B1", 0), Blank("C1", 0), Blank("D1", 0)], fill, widths)).W;
        double two = Ink(Lay([a, Blank("B1", 0)], fill, widths)).W;
        (three - two).ShouldBe(two - one, tolerance: 0.05);

        // A merged range is repeated in by itself.
        Ink(Lay([a, Blank("B1", 0)], fill, widths, merges: [Range("A1", "A2")])).W.ShouldBe(one, tolerance: 1e-9);
    }

    /// <summary>
    /// A number is filled as far as it has room before it becomes hashes, and a slanted text as far as its row is high. The indent
    /// counts. Counted in Excel's prints, in Calibri 11.
    /// </summary>
    /// <param name="shown">A number, or a text.</param>
    /// <param name="rotation">How the value stands.</param>
    /// <param name="heightPt">The height of the row.</param>
    /// <param name="indent">Its indent.</param>
    /// <param name="copies">How many copies of a full stop follow it.</param>
    [Theory]
    [InlineData("7", 90, 74.52, 0, 23)]
    [InlineData("7", 90, 74.52, 2, 18)]
    [InlineData("7", 60, 74.52, 0, 26)]
    [InlineData("7", 45, 74.52, 0, 30)]
    [InlineData("7", 45, 74.52, 2, 25)]
    [InlineData("7", 20, 74.52, 0, 62)]
    [InlineData("7", 135, 29.88, 0, 8)]
    [InlineData("7", 135, 29.88, 2, 2)]
    [InlineData("abc", 90, 74.52, 0, 20)]
    [InlineData("abc", 60, 74.52, 0, 21)]
    [InlineData("abc", 20, 74.52, 0, 21)]
    [InlineData("abc", 45, 29.88, 0, 5)]
    public void A_turned_value_is_filled_as_far_as_in_Excel(string shown, int rotation, double heightPt, int indent, int copies)
    {
        CellFormat format = Turned(rotation, HorizontalAlignment.Left);
        format = format with { Alignment = format.Alignment with { Indent = indent } };
        bool number = char.IsAsciiDigit(shown[0]);
        Cell cell = number ? Number("A1", 7) : TestSheets.Text("A1", shown);

        Laid filled = Lay([cell], format with { NumberFormatId = 200 }, heightPt: heightPt, font: CalibriEleven, code: number ? "0*." : "@*.");

        PointsOf(filled).ShouldBe(PointsOf(Typed(copies)));
        PointsOf(filled).ShouldNotBe(PointsOf(Typed(copies - 1)));

        Laid Typed(int count) => Lay([TestSheets.Text("A1", shown + new string('.', count))], format, heightPt: heightPt, font: CalibriEleven);
    }

    /// <summary>What has the room of a number and not that of a line that is divided goes on in a second one.</summary>
    /// <param name="value">The number.</param>
    /// <param name="code">Its format.</param>
    /// <param name="rotation">How it stands.</param>
    /// <param name="heightPt">The height of the row.</param>
    /// <param name="merged">Whether the cell is merged with the one beside it.</param>
    /// <param name="lines">The lines Excel prints.</param>
    [Theory]
    [InlineData(2019, "0", 45, 27.0, false, 2)]
    [InlineData(2019, "0", 45, 30.0, false, 1)]
    [InlineData(43466, "mmm-yy", 45, 33.0, false, 2)]
    [InlineData(7, "0*.", 45, 74.52, false, 2)]
    [InlineData(7, "0*.", 90, 74.52, false, 1)]
    [InlineData(123456, "0", 45, 37.39, true, 1)]
    [InlineData(123456, "0", 45, 36.96, true, 2)]
    [InlineData(2019, "0", 90, 14.52, true, 2)]
    [InlineData(2019, "0", 90, 14.52, false, 1)]
    public void A_number_at_the_end_of_its_room_is_divided_like_a_text(
        double value, string code, int rotation, double heightPt, bool merged, int lines)
    {
        CellRange[]? merges = merged ? [Range("A1", "B1")] : null;

        Lay([Number("A1", value)], Turned(rotation, wrap: true) with { NumberFormatId = 200 }, heightPt: heightPt, merges: merges, font: CalibriEleven, code: code)
            .Content.LineCount.ShouldBe(lines);
    }

    /// <summary>
    /// An italic text that is divided leaves room for the overhang of its last letter: random letters, of which each line of Excel
    /// holds as many as have room. In an upright face the last, short line would not be there.
    /// </summary>
    /// <param name="rotation">How the text stands.</param>
    /// <param name="heightPt">The height of the row on paper.</param>
    /// <param name="lines">The lines Excel prints in Calibri 11, one after the other.</param>
    [Theory]
    [InlineData(30, 74.52, "8soR3O6B2yuiYJg7iHSHZr yHGGOfU4tUNlfxtQFtpWf hi8xghYRAmzxR2sELpkM8 G2CpEjgTpeBFAd48Kz7Wx wTNyU0rRTf6B2b4W8q5 G9GZnzGwpy4l1KbC4Pxf4 eL85b4qi8xt0hZzFUcE5IzP 1eo")]
    [InlineData(165, 46.8, "jqQqBM qucNwH WzcCm4 Pc154nn l0JnNFG WZBzHO fT9YCa m2tZegJ wc")]
    [InlineData(180, 46.8, "xcKlMA5 KMpnLhI ICKatJlgp jhLEzfE8 plAe1ePj Dyre8kK cZE4Tx7 nJb")]
    public void An_italic_text_is_divided_into_as_many_lines_as_in_Excel(int rotation, double heightPt, string lines)
    {
        string text = lines.Replace(" ", string.Empty, StringComparison.Ordinal);

        Lines(italic: true).ShouldBe(lines.Split(' ').Length);
        Lines(italic: false).ShouldBeLessThan(lines.Split(' ').Length);

        int Lines(bool italic) => Lay(
            [TestSheets.Text("A1", text)], Turned(rotation, wrap: true), [200.0], heightPt, font: CalibriEleven with { Italic = italic }).Content.LineCount;
    }

    /// <summary>
    /// A turned number that has no room beside its indent prints as hashes, whether the indent moves it or not. They are as many as
    /// stand in the row without it.
    /// </summary>
    /// <param name="rotation">How the number stands.</param>
    /// <param name="horizontal">Its alignment.</param>
    /// <param name="indent">Its indent.</param>
    /// <param name="wholeFromPt">The lowest of Excel's rows, a pixel of the display apart, in which 123456 is whole.</param>
    [Theory]
    [InlineData(45, HorizontalAlignment.Left, 1, 39.75)]
    [InlineData(90, HorizontalAlignment.Left, 1, 44.91)]
    [InlineData(150, HorizontalAlignment.General, 1, 43.2)]
    [InlineData(90, HorizontalAlignment.Right, 2, 52.56)]
    [InlineData(45, HorizontalAlignment.Center, 1, 39.75)]
    public void A_turned_number_needs_room_for_its_indent_too(int rotation, HorizontalAlignment horizontal, int indent, double wholeFromPt)
    {
        CellFormat format = Turned(rotation, horizontal) with { NumberFormatId = 200 };
        format = format with { Alignment = format.Alignment with { Indent = indent } };

        Points(wholeFromPt, "0").ShouldBe(Points(200.0, "0"));
        Points(wholeFromPt - 0.5, "0").ShouldBe(Points(200.0, "\"" + new string('#', indent + 6) + "\""));

        int Points(double heightPt, string code) => PointsOf(Lay([Number("A1", 123456)], format, heightPt: heightPt, font: CalibriEleven, code: code));
    }

    /// <summary>
    /// Centred across columns a turned number has the room of these columns, and is whole or hashes by them: the height of its row
    /// has no part in it.
    /// </summary>
    /// <param name="rotation">How the number stands.</param>
    /// <param name="columnPt">How wide each of its two columns is.</param>
    /// <param name="indent">Its indent.</param>
    /// <param name="shown">What Excel prints of 123456.</param>
    [Theory]
    [InlineData(45, 60.0, 0, "123456")]
    [InlineData(90, 60.0, 1, "123456")]
    [InlineData(150, 60.0, 1, "123456")]
    [InlineData(45, 17.04, 0, "123456")]
    [InlineData(45, 17.04, 1, "######")]
    [InlineData(45, 11.28, 0, "####")]
    [InlineData(90, 11.28, 0, "###")]
    [InlineData(180, 11.28, 1, "###")]
    public void A_turned_number_centred_across_columns_has_the_room_of_these_columns(int rotation, double columnPt, int indent, string shown)
    {
        CellFormat format = Turned(rotation, HorizontalAlignment.CenterContinuous) with { NumberFormatId = 200 };
        format = format with { Alignment = format.Alignment with { Indent = indent } };

        foreach (double heightPt in new[] { 10.0, 35.0, 200.0 })
        {
            Points(heightPt, columnPt, "0").ShouldBe(Points(heightPt, 200.0, $"\"{shown}\""));
        }

        int Points(double heightPt, double widthPt, string code) => PointsOf(
            Lay([Number("A1", 123456), Blank("B1", null)], format, [widthPt, widthPt], heightPt, font: CalibriEleven, code: code));
    }

    /// <summary>In a merged range it has the room of the rows all the same.</summary>
    [Fact]
    public void A_turned_number_centred_across_a_merged_range_has_the_room_of_its_rows()
    {
        CellFormat format = Turned(45, HorizontalAlignment.CenterContinuous) with { NumberFormatId = 200 };

        Points("0").ShouldBe(Points("\"##\""));

        int Points(string code) => PointsOf(
            Lay([Number("A1", 123456), Blank("B1", null)], format, heightPt: 20.0, merges: [Range("A1", "B1")], font: CalibriEleven, code: code));
    }

    /// <summary>
    /// The copies of a fill leave room for the indent where it moves nothing too, and for two under distributed; centred across
    /// columns they go by these, also those of a text.
    /// </summary>
    /// <param name="horizontal">The alignment of 7 under <c>0*.</c>, in a row of 47 points and a column of 22.</param>
    /// <param name="rotation">How it stands.</param>
    /// <param name="indent">Its indent.</param>
    /// <param name="copies">The full stops Excel prints.</param>
    [Theory]
    [InlineData(HorizontalAlignment.Left, 90, 2, 8)]
    [InlineData(HorizontalAlignment.Center, 90, 2, 8)]
    [InlineData(HorizontalAlignment.Distributed, 90, 2, 2)]
    [InlineData(HorizontalAlignment.CenterContinuous, 45, 0, 6)]
    [InlineData(HorizontalAlignment.CenterContinuous, 90, 0, 4)]
    [InlineData(HorizontalAlignment.CenterContinuous, 45, 1, 3)]
    [InlineData(HorizontalAlignment.CenterContinuous, 90, 1, 2)]
    public void The_copies_of_a_turned_fill_leave_room_for_the_indent(HorizontalAlignment horizontal, int rotation, int indent, int copies)
    {
        CellFormat format = Turned(rotation, horizontal) with { NumberFormatId = 200 };
        format = format with { Alignment = format.Alignment with { Indent = indent } };
        int expected = PointsOf(Lay([TestSheets.Text("A1", "7" + new string('.', copies))], format, [22.56], heightPt: 47.0, font: CalibriEleven, code: "0"));

        PointsOf(Lay([Number("A1", 7)], format, [22.56], heightPt: 47.0, font: CalibriEleven, code: "0*.")).ShouldBe(expected);
        if (horizontal == HorizontalAlignment.CenterContinuous)
        {
            PointsOf(Lay([TestSheets.Text("A1", "7")], format, [22.56], heightPt: 47.0, font: CalibriEleven, code: "@*.")).ShouldBe(expected);
        }
    }

    /// <summary>
    /// What is centred across columns at a right angle goes on over the rows beside its own, whatever it is but hashes. Only a row
    /// that is too low for the same line upright, on the baseline of the row, cuts it.
    /// </summary>
    /// <param name="sizePt">The size of its font, Calibri.</param>
    /// <param name="baselinePt">How high the baseline of the row is: of an empty one, and beside a cell in 20 points.</param>
    /// <param name="cutPt">The highest row in which Excel cuts it, in rows a pixel of the display apart.</param>
    /// <param name="wholePt">The next one.</param>
    /// <param name="scale">The scale of the page.</param>
    [Theory]
    [InlineData(8.0, 4.02, 12.0, 12.36)]
    [InlineData(11.0, 4.02, 15.0, 15.36)]
    [InlineData(16.0, 4.02, 19.68, 20.04)]
    [InlineData(20.0, 4.02, 23.52, 23.88)]
    [InlineData(11.0, 6.95, 17.88, 18.36)]
    [InlineData(11.0, 4.02, 14.6, 15.0, 0.6)]
    public void A_line_centred_across_columns_is_cut_only_by_a_row_too_low_for_it_upright(
        double sizePt, double baselinePt, double cutPt, double wholePt, double scale = 1.0)
    {
        foreach (int rotation in new[] { 90, 180 })
        {
            CellFormat format = Turned(rotation, HorizontalAlignment.CenterContinuous) with { NumberFormatId = 200 };
            foreach ((Cell cell, string code) in new[] { (Number("A1", 1234567890), "0"), (Number("A1", 7), "0*."), (TestSheets.Text("A1", "abcdefghijk"), "0") })
            {
                Across(cell, code, cutPt, 200.0).Content.Clip.ShouldNotBeNull().H.ShouldBe(cutPt);
                Laid whole = Across(cell, code, wholePt, 200.0);
                whole.Content.Clip.ShouldBeNull();
                Ink(whole).H.ShouldBeGreaterThan(2.0 * wholePt);
            }

            Across(Number("A1", 123456789012), "0", wholePt, 40.0).Content.Clip.ShouldNotBeNull().H.ShouldBe(wholePt);

            Laid Across(Cell cell, string code, double heightPt, double widthPt) =>
                Lay([cell], format, [widthPt], heightPt, font: CalibriEleven with { SizePt = sizePt }, code: code, baselinePt: baselinePt, scale: scale);
        }
    }

    [Fact]
    public void A_centred_text_at_a_slant_takes_the_lines_away_as_far_as_it_would_reach_from_either_edge()
    {
        double[] widths = [40.0, 40.0, 40.0, 40.0, 40.0];
        CellReach centred = Reach(HorizontalAlignment.Center);
        CellReach left = Reach(HorizontalAlignment.Left);
        double beyond = left.ToPt - left.FromPt - 40.0;

        beyond.ShouldBeGreaterThan(20.0);
        (centred.ToPt - centred.FromPt).ShouldBe(left.ToPt - left.FromPt + beyond, tolerance: 1e-6);

        CellReach Reach(HorizontalAlignment horizontal) =>
            Lay([TestSheets.Text("C1", "A longer heading")], Turned(30, horizontal), widths).Content.Reach.ShouldNotBeNull();
    }

    [Fact]
    public void Of_a_slanted_text_only_the_letters_near_the_page_are_drawn()
    {
        // A text may have 32,767 letters and stand beside a hundred pages, of which each shows a few.
        var page = new IrRect(0.0, 0.0, 60.0, HeightPt);
        Cell cell = TestSheets.Text("A1", string.Concat(Enumerable.Repeat(Sentence, 12)));

        List<IrPathSeg> whole = Path(Lay([cell], Turned(45)));
        List<IrPathSeg> shown = Path(Lay([cell], Turned(45), paintLimit: page));

        shown.Count.ShouldBeLessThan(whole.Count / 5);
        List<string> near = [.. whole.Where(OnThePage).Select(Written)];
        near.Count.ShouldBeGreaterThan(50);
        near.ShouldBe(shown.Where(OnThePage).Select(Written));

        static List<IrPathSeg> Path(Laid laid) => [.. laid.Content.Ops.OfType<IrFillPathOp>().ShouldHaveSingleItem().Path];
        static string Written(IrPathSeg segment) => segment.Cmd + string.Join(' ', segment.Args);
        bool OnThePage(IrPathSeg segment) => segment.Args is [.., double x, double y] && x >= page.X && x <= page.X + page.W && y >= 0.0 && y <= HeightPt;
    }

    // The letters of a stack from top to bottom, a bar between two columns.
    private static string Columns(Laid laid) => string.Join('|', laid.Ops
        .GroupBy(static op => Math.Round(Axis(op), 3))
        .OrderBy(static column => column.Key)
        .Select(static column => string.Concat(column.OrderBy(static op => op.YBaselinePt).Select(static op => op.Unicode))));

    private static double Axis(IrTextOp letter) => letter.XPt + (letter.Glyphs.Sum(static glyph => glyph.AdvPt) / 2.0);

    private static CellFormat Wrapped(CellFormat format) => format with { Alignment = format.Alignment with { WrapText = true } };

    private static CellFormat Fitted(CellFormat format) => format with { Alignment = format.Alignment with { ShrinkToFit = true } };

    private static FontRecord CalibriEleven => FontRecord.Default with { Name = "Calibri", SizePt = 11.0 };

    /// <summary>How many points the outlines of a value have: the same letters have as many wherever they stand.</summary>
    private static int PointsOf(Laid laid) => CellOps.Paths(laid.Content).Sum(static path => path.Path.Count);

    private static CellFormat Upright(HorizontalAlignment horizontal, bool wrap = false) => Turned(0, horizontal, wrap);

    private static CellFormat Turned(int rotation, HorizontalAlignment horizontal = HorizontalAlignment.General, bool wrap = false) =>
        Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation, Horizontal = horizontal, WrapText = wrap } };

    private static Cell Rich(params (string Text, double? SizePt)[] runs) => TestSheets.Text("A1", string.Empty) with
    {
        Value = new Rendlio.Model.CellValue.Text(new RichText(
            [.. runs.Select(static run => new RichRun(run.Text, new RunProperties(null, run.SizePt, null, null, null, null, null, null, null)))])),
    };

    private static IrRect Ink(Laid laid) => laid.Content.Ink.ShouldNotBeNull();

    private static List<FeatureEntry> Entries(Laid laid, string id) => [.. laid.Report.Features.Where(entry => entry.Id == id)];

    /// <summary>What the report says of a feature beyond that it was drawn.</summary>
    private static List<string?> Details(Laid laid, string id) =>
        [.. Entries(laid, id).Where(static entry => entry.Status != FeatureStatus.Rendered).Select(static entry => entry.Detail)];

    /// <summary>Lays out the first cell of a row whose cells all have one format.</summary>
    /// <param name="cells">The cells of row 1, from left to right.</param>
    /// <param name="format">Their format.</param>
    /// <param name="widthsPt">The columns from A on, a hidden one 0 wide; two of 60 pt when left out.</param>
    /// <param name="heightPt">The height of the row.</param>
    /// <param name="merges">The merged ranges. The cell has the width of its own.</param>
    /// <param name="font">The font of the cells.</param>
    /// <param name="paintLimit">What the page shows, from the corner of the cell.</param>
    /// <param name="code">The number format 200, for a format that names it.</param>
    /// <param name="baselinePt">How high the baseline of the row is, where not the font of the cell says so.</param>
    /// <param name="scale">The scale of the page.</param>
    /// <returns>What the pass made of it, and its report.</returns>
    private static Laid Lay(
        Cell[] cells,
        CellFormat format,
        double[]? widthsPt = null,
        double heightPt = HeightPt,
        CellRange[]? merges = null,
        FontRecord? font = null,
        IrRect? paintLimit = null,
        string? code = null,
        double? baselinePt = null,
        double scale = 1.0)
    {
        widthsPt ??= [60.0, 60.0];
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        StyleTable styles = Styles(
            [format],
            fonts: font is null ? null : [font],
            numberFormats: code is null ? null : new Dictionary<int, string> { [200] = code });
        var fonts = new CellFonts(styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);
        var pass = new CellContentLayout(
            text.Shaper, fonts, new CellDisplayFormatter(styles, CultureSpec.EnUs, DateSystem.Date1900, report), styles, report);
        Sheet sheet = Of([PlainRow(1, cells)], merges);
        var index = new MergeIndex(sheet.Merges);
        Cell cell = cells[0];
        CellRange? own = index.Covering(1, cell.Ref.Col1);
        CellContent content = pass.Layout(new CellSite(
            sheet,
            sheet.Rows[0],
            cell,
            format,
            widthsPt[(cell.Ref.Col1 - 1)..(own?.To.Col1 ?? cell.Ref.Col1)].Sum(),
            heightPt,
            FirstColumn: 1,
            LastColumn: widthsPt.Length,
            new SheetGrid(
                [.. widthsPt.Select(static (width, at) => new ColMetric(at + 1, width, Hidden: width == 0.0))],
                [new RowMetric(1, heightPt, Hidden: false, AutoGrown: false)],
                DefaultColWidthPt: 60.0,
                heightPt,
                MdwPx: 7)
            {
                BaselineOf = baselinePt is double stated ? _ => stated : null,
            },
            index,
            ErrorDisplay.Displayed,
            own,
            paintLimit,
            Scale: scale)).ShouldNotBeNull();

        return new Laid(content, LayoutReport.Seal(report));
    }

    private sealed record Laid(CellContent Content, CompatibilityReport Report)
    {
        internal IReadOnlyList<IrTextOp> Ops => CellOps.Text(Content);
    }
}
