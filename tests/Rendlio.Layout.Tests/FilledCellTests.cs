using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-02 §17 and FS-03 §8.1: how often a format repeats its fill character, and where the display stands with what the
/// copies leave free. The numbers are Excel's own, out of its PDF (16.0.20625, 31 December 2026).
/// </summary>
public sealed class FilledCellTests
{
    private const int Code = 164;

    /// <summary>One printer pixel: Excel's PDF gives its places in hundredths of a point, ours are whole pixels.</summary>
    private const double Tolerance = 0.13;

    /// <summary>The widths of the three columns, in characters.</summary>
    private static readonly double[] Widths = [10.0, 11.57, 14.57];

    /// <summary>
    /// Code; value; alignment; and for every column how many characters are drawn (<c>8#</c>: eight hashes), where the first
    /// stands, and where what follows the fill begins, from the left margin of a text and in points.
    /// </summary>
    private const string Excel = """
        "$"*-0; 1234; General; 12 0.00 30.00; 14 0.00 38.64; 20 0.00 55.56
        "$"*-0; 1234; Left; 12 0.00 30.00; 14 0.00 38.64; 20 0.00 55.56
        "$"*-0; 1234; Center; 12 0.84 30.00; 14 1.80 38.64; 20 0.24 55.56
        "$"*-0; 1234; Right; 12 0.84 30.00; 14 2.76 38.64; 20 -0.48 55.56
        "$"*-0; 1234; Fill; 12 0.00 29.18; 14 0.00 35.90; 20 0.00 56.07
        "$"*-0; 1234; CenterContinuous; 12 0.84 30.00; 14 1.80 38.64; 20 0.24 55.56
        "$"*-0; 1234; Left 1; 10 7.56 30.00; 12 7.56 38.64; 17 7.56 55.56
        "$"*-0; 1234; Right 1; 10 0.00 22.44; 12 1.92 31.08; 17 2.04 48.00
        "$"*-0; 1234; General shrink; 5 0.00 30.00; 5 0.00 38.64; 5 0.00 55.56
        "$"*-0; 1234; Right shrink; 5 24.36 30.00; 5 33.00 38.64; 5 49.92 55.56
        "$"*-0; 1234; General wrap; 12 0.00 29.18; 14 0.00 35.90; 20 0.00 56.07
        "$"*-0; 1234; Center wrap; 12 0.60 29.78; 14 1.56 37.46; 20 0.00 56.07
        "$"*-0; 1234; Right wrap; 12 1.32 30.50; 14 3.24 39.14; 20 0.00 56.07
        _-"$"* #,##0.00_-; 1234; General; 9 3.36 9.84; 9 3.36 18.48; 9 3.36 35.40
        _-"$"* #,##0.00_-; 1234; Left; 9 3.36 9.84; 9 3.36 18.48; 9 3.36 35.40
        _-"$"* #,##0.00_-; 1234; Center; 9 4.20 9.84; 9 4.80 18.48; 9 4.44 35.40
        _-"$"* #,##0.00_-; 1234; Right; 9 4.20 9.84; 9 5.28 18.48; 9 4.56 35.40
        _-"$"* #,##0.00_-; 1234; Fill; 9 2.50 10.64; 9 2.50 18.22; 9 2.50 35.81
        _-"$"* #,##0.00_-; 1234; CenterContinuous; 9 4.20 9.84; 9 4.80 18.48; 9 4.44 35.40
        _-"$"* #,##0.00_-; 1234; Left 1; 8#; 9 10.92 18.48; 9 10.92 35.40
        _-"$"* #,##0.00_-; 1234; Right 1; 8#; 9 5.28 18.48; 9 4.56 35.40
        _(* \(#,##0.00\); 1234; Right 1; 8#; 10 15.12 18.47; 10 32.07 35.42
        _("$"* \(#,##0.00\); 1234; Right 1; 8#; 10#; 11 3.75 35.42
        _(*-0; 1234; Right 1; 9 5.66 30.02; 12 4.20 38.64; 17 4.35 55.59
        "$"_(*-0; 1234; Right 1; 9 0.00 30.02; 11 1.92 38.64; 16 2.07 55.59
        "$"*-_(0; 1234; Right 1; 9 0.00 30.02; 11 1.92 38.64; 16 2.07 55.59
        "$"*-0_)"k"; 1234; Right 1; 8 1.68 21.62; 11 0.24 30.24; 16 0.36 47.19
        _-"$"* #,##0.00_-; 1234; General shrink; 9 3.36 9.84; 9 3.36 18.48; 9 3.36 35.40
        _-"$"* #,##0.00_-; 1234; Right shrink; 9 4.20 9.84; 9 12.84 18.48; 9 29.76 35.40
        _-"$"* #,##0.00_-; 1234; General wrap; 9 2.50 10.64; 9 2.50 18.22; 9 2.50 35.81
        _-"$"* #,##0.00_-; 1234; Center wrap; 9 3.94 12.08; 9 4.54 20.26; 9 4.18 37.49
        _-"$"* #,##0.00_-; 1234; Right wrap; 9 5.50 13.64; 9 6.58 22.30; 9 5.86 39.17
        @*.; Item; General; 15 0.00; 18 0.00; 24 0.00
        @*.; Item; Left; 15 0.00; 18 0.00; 24 0.00
        @*.; Item; Center; 15 1.08; 18 1.32; 24 1.44
        @*.; Item; Right; 15 1.32; 18 1.68; 24 2.04
        @*.; Item; Fill; 15 0.00; 18 0.00; 24 0.00
        @*.; Item; CenterContinuous; 15 1.08; 18 1.32; 24 1.44
        @*.; Item; Left 1; 12 7.56; 16 7.56; 22 7.56
        @*.; Item; Right 1; 12 2.04; 16 -0.36; 22 0.00
        @*.; Item; General shrink; 4 0.00; 4 0.00; 4 0.00
        @*.; Item; Right shrink; 4 31.68; 4 40.32; 4 57.24
        @*.; Item; General wrap; 15 0.00; 18 0.00; 24 0.00
        @*.; Item; Center wrap; 15 0.84; 18 1.08; 24 1.20
        @*.; Item; Right wrap; 15 1.80; 18 2.16; 24 2.52
        *W0; 1234; General; 7 0.00 30.00; 7 0.00 38.64; 9 0.00 55.56
        *W0; 1234; Left; 7 0.00 30.00; 7 0.00 38.64; 9 0.00 55.56
        *W0; 1234; Center; 7 0.72 30.00; 7 5.04 38.64; 9 3.60 55.56
        *W0; 1234; Right; 7 0.48 30.00; 7 9.12 38.64; 9 6.36 55.56
        *W0; 1234; Fill; 7 0.00 29.51; 7 0.00 29.51; 9 0.00 49.16
        *W0; 1234; CenterContinuous; 7 0.72 30.00; 7 5.04 38.64; 9 3.60 55.56
        *W0; 1234; Left 1; 6 7.56 30.00; 7 7.56 38.64; 8 7.56 55.56
        *W0; 1234; Right 1; 6 2.76 22.44; 7 1.56 31.08; 8 8.64 48.00
        *W0; 1234; General shrink; 4 0.00; 4 0.00; 4 0.00
        *W0; 1234; Right shrink; 4 30.00; 4 38.64; 4 55.56
        *W0; 1234; General wrap; 7 0.00 29.51; 7 0.00 29.51; 9 0.00 49.16
        *W0; 1234; Center wrap; 7 0.48 29.99; 7 4.80 34.31; 9 3.36 52.52
        *W0; 1234; Right wrap; 7 0.96 30.47; 7 9.60 39.11; 9 6.84 56.00
        """;

    /// <summary>The rows of <see cref="Excel"/>.</summary>
    public static TheoryData<string> Rows() =>
        [.. Excel.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    [Theory]
    [MemberData(nameof(Rows))]
    public void A_filled_cell_stands_where_Excel_has_it(string row)
    {
        string[] parts = row.Split(';', StringSplitOptions.TrimEntries);
        string[] at = ["A1", "C1", "E1"];
        IrTextOp[] drawn = InColumns([.. at.Select(cell => Value(cell, parts[1]))], Aligned(parts[2]), parts[0]);
        IrTextOp[] margins = InColumns([.. at.Select(static cell => TestSheets.Text(cell, "x"))], CellAlignment.Default, "General");

        margins.Length.ShouldBe(Widths.Length);
        for (int column = 0; column < Widths.Length; column++)
        {
            double left = margins[column].XPt;
            double next = column + 1 < Widths.Length ? margins[column + 1].XPt - 3.0 : double.PositiveInfinity;
            (char Sign, double XPt)[] cell = [.. drawn.Where(op => op.XPt > left - 3.0 && op.XPt < next).SelectMany(Signs)];
            string signs = string.Concat(cell.Select(static sign => sign.Sign));
            string expected = parts[3 + column];
            string place = $"column {column}: {signs}";
            if (expected.EndsWith('#'))
            {
                signs.ShouldBe(new string('#', int.Parse(expected[..^1], CultureInfo.InvariantCulture)), place);
                continue;
            }

            double[] places = [.. expected.Split(' ').Select(static part => double.Parse(part, CultureInfo.InvariantCulture))];
            signs.Length.ShouldBe((int)places[0], place);
            cell[0].XPt.ShouldBe(left + places[1], Tolerance, place);
            if (places.Length > 2)
            {
                // Within one text the widths add up unrounded, a pixel or two apart from Excel's.
                cell.Last(static sign => sign.Sign == '1').XPt.ShouldBe(left + places[2], 2.0 * Tolerance, place);
            }
        }
    }

    [Theory]
    [InlineData("@_W@", "ab cd", 2.43, "a|b|cd|a|b|cd")]
    [InlineData("@_W@", "ab cd", 3.71, "ab|cd|ab|cd")]
    [InlineData("@_W_W_W@", "ab cd", 3.71, "ab|cd|ab|cd")]
    [InlineData("@_W@", "ab", 2.43, "a|b|a|b")]
    [InlineData("@_W@", "ab", 3.71, "ab|ab")]
    [InlineData("\"a b c d e f \"_W\"g h i j \"@", "ab", 3.71, "ab|cd|ef|gh|ij|ab")]
    [InlineData("\"a b c d e f \"_W\"g h i j \"@", "ab", 4.14, "ab|cd|ef|ghi|jab")]
    [InlineData("\"a b c d e f \"_W\"g h i j \"@", "ab", 4.57, "abc|def|ghi|jab")]
    [InlineData("\"a b c ab\"_W_W_W\"g h\"@", "ab", 2.86, "a|b|c|ab|g|ha|b")]
    [InlineData("\"a b c ab\"_W_W_W\"g h\"@", "ab", 3.71, "ab|c|ab|g|hab")]
    [InlineData("\"a b c ab\"_W_W_W\"g h\"@", "ab", 4.57, "abc|ab|g|hab")]
    public void In_a_cell_that_wraps_a_line_ends_at_a_skip_as_at_a_blank(string code, string text, double width, string lines)
    {
        // Out of Excel's PDF, set right as well as left; without the blanks.
        foreach (string alignment in new[] { "General wrap", "Right wrap" })
        {
            IEnumerable<IrTextOp> drawn = Pages(
                Of([PlainRow(1, Value("A1", text))], columns: [ColumnsOfWidth(1, 1, width)]), Aligned(alignment), code)
                .ShouldHaveSingleItem().Ops.OfType<IrTextOp>();

            string.Join('|', drawn.GroupBy(static op => op.YBaselinePt).OrderBy(static line => line.Key)
                .Select(static line => string.Concat(line.SelectMany(Signs).Select(static sign => sign.Sign)))).ShouldBe(lines, alignment);
        }
    }

    [Theory]
    [InlineData("@*.", "General", 9.71, "#########")]
    [InlineData("@*.", "General", 11.57, "AlongerAb...")]
    [InlineData("[Red]@*.", "Center", 9.71, "#########")]
    [InlineData("@*.", "Right", 9.71, "#########")]
    [InlineData("@*.", "CenterContinuous", 9.71, "#########")]
    [InlineData("@*.", "General wrap", 9.71, "#########")]
    [InlineData("@*.", "Justify", 9.71, "#########")]
    [InlineData("@*.", "Left 1", 9.71, "AlongerAb")]
    [InlineData("@*.", "Right 1", 9.71, "AlongerAb")]
    [InlineData("@*.", "Left 1 wrap", 9.71, "AlongerAb")]
    [InlineData("@*.", "General shrink", 9.71, "AlongerAb")]
    [InlineData("@*.", "General shrink", 0.75, "AlongerAb")]
    [InlineData("@*.", "Fill", 9.71, "AlongerAb")]
    [InlineData("_(* @_)", "General", 9.71, "########")]
    [InlineData("_(* @_)", "General", 11.57, "AlongerAb")]
    [InlineData("_(* @_)", "General wrap", 9.71, "#########")]
    [InlineData("_x*.@", "General", 9.71, "########")]
    [InlineData("\"x\"*.@\"k\"", "General", 11.57, "###########")]
    [InlineData("*.@", "General", 9.71, "AlongerAb")]
    [InlineData("* @_)", "General wrap", 9.71, "AlongerAb")]
    [InlineData("\"\"*.@", "Center", 9.71, "AlongerAb")]
    [InlineData("_(@_)", "General", 9.71, "AlongerAb")]
    public void A_text_with_something_before_a_fill_is_hashed_where_it_does_not_fit(string code, string alignment, double width, string drawn)
    {
        // Out of Excel's PDF, all of them. A text with the fill in front, or with an indent, is a text like any other.
        IReadOnlyList<IrPage> pages = Pages(
            Of([PlainRow(1, Value("A1", "A longer Ab"))], columns: [ColumnsOfWidth(1, 1, width)]), Aligned(alignment), code);

        string.Concat(pages.SelectMany(static page => page.Ops.OfType<IrTextOp>()).Select(static op => op.Unicode))
            .Replace(" ", string.Empty, StringComparison.Ordinal).ShouldBe(drawn);
    }

    [Theory]
    [InlineData(1, 2, 33.70)]
    [InlineData(2, 13, 71.04)]
    [InlineData(3, 24, 108.48)]
    public void Centred_across_columns_it_fills_all_of_them(int columns, int copies, double end)
    {
        // Out of Excel's PDF: how many dashes, and where the k ends that stands behind them, from where the 1 begins.
        CellAlignment across = CellAlignment.Default with { Horizontal = HorizontalAlignment.CenterContinuous };
        Cell[] run = [Value("A1", "1234"), Blank("B1", 1), Blank("C1", 1)];

        IrTextOp[] cell =
        [
            .. Pages(Of([PlainRow(1, run[..columns])], columns: [ColumnsOfWidth(1, 3, 6.71)]), across, "0*-\"k\"")
                .ShouldHaveSingleItem().Ops.OfType<IrTextOp>().OrderBy(static op => op.XPt),
        ];

        string.Concat(cell.Select(static op => op.Unicode)).ShouldBe("1234" + new string('-', copies) + "k");
        (cell[^1].XPt + cell[^1].Glyphs.Sum(static glyph => glyph.AdvPt) - cell[0].XPt).ShouldBe(end, Tolerance);
    }

    [Theory]
    [InlineData("\"$\"*-0", "General", 20, 33, "9.60 33.02", 75, 56.42)]
    [InlineData("\"$\"*-0", "General", 25, 35, "11.78 40.94", 80, 70.10)]
    [InlineData("\"$\"*-0", "General", 30, 33, "14.30 49.34", 75, 84.38)]
    [InlineData("\"$\"*-0", "General", 40, 36, "18.98 65.66", 82, 112.34)]
    [InlineData("\"$\"*-0", "General", 100, 36, "47.66 164.45", 81, 281.23)]
    [InlineData("\"$\"*-0.00_)", "Right 1", 20, 8, "29.66", 60, 53.06)]
    [InlineData("\"$\"*-0.00_)", "Right 1", 25, 10, "36.50", 66, 65.66)]
    [InlineData("\"$\"*-0.00_)", "Right 1", 30, 11, "44.18", 63, 79.22)]
    [InlineData("\"$\"*-0.00_)", "Right 1", 40, 14, "12.02 58.70", 71, 105.38)]
    [InlineData("\"$\"*-0.00_)", "Right 1", 100, 21, "30.26 147.05", 74, 263.81)]
    public void On_a_page_at_another_scale_it_has_the_copies_that_page_has_room_for(
        string code, string alignment, int scale, int copies, string numbers, int mergedCopies, double mergedNumber)
    {
        // Out of Excel's PDF: 1234 in the columns A (12.71) and B (20.71), and below it merged over A to C. The dashes of each
        // row, and where the numbers begin, in points of the paper from its margin. A has hashes where the scale is small.
        const double MarginPt = 50.4;
        Sheet sheet = Of(
            [PlainRow(1, Value("A1", "1234"), Value("B1", "1234")), PlainRow(3, Value("A3", "1234"))],
            merges: [Range("A3", "C3")],
            columns: [ColumnsOfWidth(1, 1, 12.71), ColumnsOfWidth(2, 3, 20.71)]) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = scale }),
        };

        (char Sign, double XPt)[][] rows =
        [
            .. Pages(sheet, Aligned(alignment), code).ShouldHaveSingleItem().Ops.OfType<IrTextOp>()
                .GroupBy(static op => op.YBaselinePt).OrderBy(static line => line.Key)
                .Select(static line => line.SelectMany(Signs).OrderBy(static sign => sign.XPt).ToArray()),
        ];

        rows.Length.ShouldBe(2);
        Dashes(rows[0]).ShouldBe(copies);
        Numbers(rows[0]).Length.ShouldBe(numbers.Split(' ').Length);
        foreach ((double ours, string excel) in Numbers(rows[0]).Zip(numbers.Split(' ')))
        {
            ours.ShouldBe(double.Parse(excel, CultureInfo.InvariantCulture), Tolerance);
        }

        Dashes(rows[1]).ShouldBe(mergedCopies);
        Numbers(rows[1]).ShouldHaveSingleItem().ShouldBe(mergedNumber, Tolerance);

        static int Dashes((char Sign, double XPt)[] row) => row.Count(static sign => sign.Sign == '-');
        static double[] Numbers((char Sign, double XPt)[] row) => [.. row.Where(static sign => sign.Sign == '1').Select(static sign => sign.XPt - MarginPt)];
    }

    [Theory]
    [InlineData("General", "##")]
    [InlineData("Right", "##")]
    [InlineData("Right wrap", "###")]
    [InlineData("Fill", "###")]
    [InlineData("Justify", "###")]
    public void The_place_of_a_skip_stays_empty_among_the_hashes_only_where_the_display_is_not_one_text(string alignment, string drawn)
    {
        // Out of Excel's PDF: the first of them is left out for the skip in front.
        IrTextOp[] cell =
        [
            .. Pages(
                Of([PlainRow(1, Value("A1", "12"))], columns: [ColumnsOfWidth(1, 1, 4.43)]), Aligned(alignment), "_W\"$\"* 0_W")
                .ShouldHaveSingleItem().Ops.OfType<IrTextOp>(),
        ];

        string.Concat(cell.Select(static op => op.Unicode)).ShouldBe(drawn);
    }

    [Fact]
    public void A_hashed_text_leaves_its_row_as_high_as_its_lines_would_make_it()
    {
        // In a cell that wraps: "A longer" and "Ab" in a column of 9.71 (measured).
        BaselineOf("@*.", "A longer Ab", 9.71).ShouldBe(BaselineOf("@", "A longer Ab", 9.71), 1e-9);

        // And no copy of a fill opens a line, however full it is (measured).
        foreach (double width in new[] { 3.71, 4.43, 5.14, 6.0, 6.86, 7.57, 8.43, 9.71, 12.14, 13.29 })
        {
            BaselineOf("_W@*._W", "Ab", width).ShouldBe(BaselineOf("@", "Ab", width), 1e-9, $"{width}");
        }

        static double BaselineOf(string code, string text, double width) =>
            Pages(
                Of([PlainRow(1, Value("A1", text)), PlainRow(2, TestSheets.Text("A2", "x"))], columns: [ColumnsOfWidth(1, 1, width)]),
                Aligned("General wrap"),
                code).ShouldHaveSingleItem().Ops.OfType<IrTextOp>().Single(static op => op.Unicode == "x").YBaselinePt;
    }

    [Theory]
    [InlineData("ab ", "@", "ab")]
    [InlineData("ab", "@_W", "ab")]
    [InlineData("ab", "@_W_W", "ab")]
    [InlineData("12", "0_W_W", "12")]
    [InlineData("12", "0\" \"", "12")]
    public void In_a_cell_that_wraps_the_blanks_at_the_end_hang_over_its_edge(string shown, string code, string plain)
    {
        // Behind the only line as behind any other, whether they are typed or stand for a skip (measured, on the right).
        foreach (string alignment in new[] { "Right wrap", "Center wrap" })
        {
            FirstSign(shown, code).ShouldBe(FirstSign(plain, "General"), 1e-9, alignment);

            double FirstSign(string text, string format) =>
                Pages(Of([PlainRow(1, Value("A1", text))], columns: [ColumnsOfWidth(1, 1, 9.71)]), Aligned(alignment), format)
                    .ShouldHaveSingleItem().Ops.OfType<IrTextOp>().SelectMany(Signs).Min(static sign => sign.XPt);
        }

        // In a cell that does not wrap they take their room (measured).
        Pages(Of([PlainRow(1, Value("A1", shown))], columns: [ColumnsOfWidth(1, 1, 9.71)]), Aligned("Right"), code)
            .ShouldHaveSingleItem().Ops.OfType<IrTextOp>().SelectMany(Signs).Min(static sign => sign.XPt)
            .ShouldBeLessThan(Pages(Of([PlainRow(1, Value("A1", plain))], columns: [ColumnsOfWidth(1, 1, 9.71)]), Aligned("Right"), "General")
                .ShouldHaveSingleItem().Ops.OfType<IrTextOp>().SelectMany(Signs).Min(static sign => sign.XPt) - 1.0);
    }

    [Fact]
    public void Under_General_a_filled_TRUE_stands_in_the_middle_and_a_number_on_the_left()
    {
        // Measured with `@*.`, the dots right behind it.
        Start(new Cell(Ref("A1"), new CellValue.Boolean(true), 1, Formula: null), HorizontalAlignment.General)
            .ShouldBe(Start(new Cell(Ref("A1"), new CellValue.Boolean(true), 1, Formula: null), HorizontalAlignment.Center), 1e-9);
        Start(Value("A1", "12"), HorizontalAlignment.General).ShouldBe(Start(Value("A1", "12"), HorizontalAlignment.Left), 1e-9);
        Start(Value("A1", "12"), HorizontalAlignment.Left).ShouldBeLessThan(Start(Value("A1", "12"), HorizontalAlignment.Center));

        static double Start(Cell cell, HorizontalAlignment horizontal) =>
            Pages(Of([PlainRow(1, cell)], columns: [ColumnsOfWidth(1, 1, 9.71)]), CellAlignment.Default with { Horizontal = horizontal }, "@*.")
                .ShouldHaveSingleItem().Ops.OfType<IrTextOp>().Min(static op => op.XPt);
    }

    [Fact]
    public void What_follows_a_fill_in_an_indented_text_that_is_too_long_is_reported()
    {
        // Excel prints the k at the end of the empty cells the text runs over.
        Entry("@*.\"k\"", "Left 1", 9.71).ShouldBe(CellContentLayout.IndentedFillDetail);
        Entry("@*.\"k\"", "Left 1", 30.0).ShouldBeNull();
        Entry("@*.", "Left 1", 9.71).ShouldBeNull();
        Entry("@*.\"k\"", "General", 9.71).ShouldBeNull();

        static string? Entry(string code, string alignment, double width)
        {
            var report = new ReportBuilder(LayoutEngineRun.Messages);
            _ = Pages(
                Of([PlainRow(1, Value("A1", "A longer Ab"))], columns: [ColumnsOfWidth(1, 1, width)]), Aligned(alignment), code, report: report);
            return LayoutReport.Seal(report).Features.SingleOrDefault(static entry => entry.Id == Features.F_NUM_FillSkip)?.Detail;
        }
    }

    [Theory]
    [InlineData("1234", "*-0", 251)]
    [InlineData("1234", "_)*-0_)", 249)]
    [InlineData("Chapter", "@*.", 248)]
    public void A_fill_ends_a_display_at_255_characters(string shown, string code, int copies)
    {
        // Over 100 columns there is room for more than 1,000. A skip counts as one, and what follows the fill stands at the
        // end of the range all the same (measured).
        IReadOnlyList<IrPage> pages = Pages(Merged("CV", Value("A1", shown)), CellAlignment.Default, code);

        pages[0].Ops.OfType<IrTextOp>().Max(static op => op.Unicode.Count(static sign => sign is '-' or '.')).ShouldBe(copies);
        if (code[0] != '@')
        {
            Seen(pages[^1]).ShouldEndWith("1234");
            Seen(pages[0]).ShouldNotContain('4');
        }
    }

    [Fact]
    public void Over_a_merged_whole_row_the_page_shows_the_beginning_of_the_fill_and_not_the_number_at_its_end()
    {
        // Excel prints one page, on which only the fill is to be seen.
        IrPage page = Pages(Merged("XFD", Value("A1", "1234")), CellAlignment.Default, "*-0").ShouldHaveSingleItem();

        Seen(page).ShouldNotBeEmpty();
        Seen(page).ShouldAllBe(static sign => sign == '-');
    }

    [Fact]
    public void A_number_in_a_range_merged_over_thousands_of_columns_costs_no_more_than_a_title()
    {
        // It was filled over all of its 95,000 points, and laid out like that again on every page.
        IReadOnlyList<IrPage> pages = Pages(Merged("BXX", Value("A1", "1234")), CellAlignment.Default, "*-0");

        pages.Count.ShouldBeGreaterThan(150);
        pages.ShouldAllBe(static page => page.Ops.OfType<IrTextOp>().Sum(static op => op.Glyphs.Count) <= 255);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("x")]
    [InlineData("a string that is longer")]
    public void A_cell_that_repeats_its_text_ends_after_1024_characters(string text)
    {
        // In the middle of a copy too (measured).
        IReadOnlyList<IrPage> pages = Pages(
            Merged("GR", Value("A1", text)), CellAlignment.Default with { Horizontal = HorizontalAlignment.Fill }, "General");

        string all = string.Concat(Enumerable.Repeat(text, (1024 / text.Length) + 1))[..1024];
        string.Concat(pages.Select(Seen)).ShouldBe(all);
        pages.Where(static page => Seen(page).Length == 0).ShouldNotBeEmpty();
        pages.Where(static page => Seen(page).Length == 0).ShouldAllBe(static page => !page.Ops.OfType<IrTextOp>().Any(), "nothing behind the end");
    }

    [Theory]
    [InlineData("7", "0*-", HorizontalAlignment.General, "7---")]
    [InlineData("7", "0*-", HorizontalAlignment.Left, "7---")]
    [InlineData("7", "_x*-0", HorizontalAlignment.General, "----")]
    [InlineData("Chapter", "@*.", HorizontalAlignment.General, "Chap")]
    [InlineData("7", "0*-", HorizontalAlignment.Fill, "")]
    [InlineData("7", "0", HorizontalAlignment.Left, "")]
    public void Far_behind_its_first_page_a_filled_display_begins_anew(string shown, string code, HorizontalAlignment horizontal, string start)
    {
        // On a page whose paper lies more than 65,536 printer pixels behind the beginning (measured).
        const double FarthestPt = 65536 * 0.12;
        IReadOnlyList<IrPage> pages = Pages(Merged("GR", Value("A1", shown)), CellAlignment.Default with { Horizontal = horizontal }, code);
        double pagePt = 200 * 48.0 / pages.Count;

        for (int page = 8; page < pages.Count - 1; page++)
        {
            string seen = Seen(pages[page]);
            string first = seen[..Math.Min(4, seen.Length)];
            if (page * pagePt > FarthestPt + (2.0 * pagePt))
            {
                first.ShouldBe(start, $"page {page + 1}");
            }
            else if (page * pagePt < FarthestPt - (2.0 * pagePt))
            {
                first.ShouldBeEmpty($"page {page + 1}");
            }
        }
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left, 0)]
    [InlineData(HorizontalAlignment.Center, 1)]
    [InlineData(HorizontalAlignment.Right, 2)]
    public void An_italic_one_leaves_room_for_the_overhang_of_its_last_letter(HorizontalAlignment horizontal, int halves)
    {
        // 17 printer pixels for Calibri 11, half of them in the middle; the number behind the fill leaves none (measured).
        // Both columns have room for as many copies.
        (double upright, double uprightEnd) = Place(FontRecord.Default);
        (double italic, double italicEnd) = Place(FontRecord.Default with { Italic = true });

        italicEnd.ShouldBe(uprightEnd, Tolerance);
        (upright - italic).ShouldBe(halves * 17 * 0.12 / 2.0, Tolerance);

        // Where the display would stand without a fill of its own: its edge, its middle or its other edge.
        (double Place, double End) Place(FontRecord font)
        {
            IrTextOp[] cell =
            [
                .. Pages(
                    Of([PlainRow(1, Value("A1", "1234"))], columns: [ColumnsOfWidth(1, 1, 14.0)]),
                    CellAlignment.Default with { Horizontal = horizontal },
                    "\"$\"*-0",
                    font).ShouldHaveSingleItem().Ops.OfType<IrTextOp>().OrderBy(static op => op.XPt),
            ];
            double widthPt = cell.Sum(static op => op.Glyphs.Sum(static glyph => glyph.AdvPt));
            return (
                cell[0].XPt + (widthPt * halves / 2.0),
                cell[^1].XPt + cell[^1].Glyphs.Sum(static glyph => glyph.AdvPt));
        }
    }

    private static CellAlignment Aligned(string text)
    {
        string[] words = text.Split(' ');
        return CellAlignment.Default with
        {
            Horizontal = Enum.Parse<HorizontalAlignment>(words[0]),
            Indent = words.Contains("1") ? 1 : 0,
            ShrinkToFit = words.Contains("shrink"),
            WrapText = words.Contains("wrap"),
        };
    }

    private static Cell Value(string at, string shown) =>
        double.TryParse(shown, CultureInfo.InvariantCulture, out double value) ? Number(at, value, style: 1) : TestSheets.Text(at, shown, style: 1);

    /// <summary>One cell, merged over the first row as far as a column.</summary>
    private static Sheet Merged(string lastColumn, Cell cell) => Of([PlainRow(1, cell)], merges: [Range("A1", lastColumn + "1")]);

    private static IrTextOp[] InColumns(Cell[] cells, CellAlignment alignment, string code) =>
    [
        .. Pages(
            Of([PlainRow(1, cells)], columns:
            [
                ColumnsOfWidth(1, 1, Widths[0]), ColumnsOfWidth(2, 2, 1.0),
                ColumnsOfWidth(3, 3, Widths[1]), ColumnsOfWidth(4, 4, 1.0),
                ColumnsOfWidth(5, 5, Widths[2]),
            ]),
            alignment,
            code).ShouldHaveSingleItem().Ops.OfType<IrTextOp>().OrderBy(static op => op.XPt),
    ];

    /// <summary>The characters of a page that begin inside the rectangle they are cut to, from left to right.</summary>
    private static string Seen(IrPage page)
    {
        List<(double At, char Sign)> seen = [];
        var outer = new Stack<IrRect?>();
        IrRect? clip = null;
        foreach (IrOp op in page.Ops)
        {
            switch (op)
            {
                case IrSaveOp:
                    outer.Push(clip);
                    break;

                case IrRestoreOp:
                    clip = outer.Pop();
                    break;

                case IrClipRectOp cut:
                    clip = cut.Rect;
                    break;

                case IrTextOp text:
                    double pen = text.XPt;
                    for (int at = 0; at < text.Glyphs.Count; at++)
                    {
                        if (clip is not IrRect inside || (pen > inside.X - 0.01 && pen < inside.X + inside.W - 0.01))
                        {
                            seen.Add((pen, text.Unicode[at]));
                        }

                        pen += text.Glyphs[at].AdvPt;
                    }

                    break;

                default:
                    break;
            }
        }

        return string.Concat(seen.OrderBy(static sign => sign.At).Select(static sign => sign.Sign));
    }

    /// <summary>What a text shows, blanks left out, each with the place it begins at.</summary>
    private static IEnumerable<(char Sign, double XPt)> Signs(IrTextOp text)
    {
        double pen = text.XPt;
        for (int at = 0; at < text.Glyphs.Count; at++)
        {
            if (text.Unicode[at] != ' ')
            {
                yield return (text.Unicode[at], pen);
            }

            pen += text.Glyphs[at].AdvPt;
        }
    }

    private static IReadOnlyList<IrPage> Pages(Sheet sheet, CellAlignment alignment, string code, FontRecord? font = null, ReportBuilder? report = null)
    {
        StyleTable styles = Styles(
            [Xf(), Xf(numberFormatId: Code) with { Alignment = alignment }],
            fonts: [font ?? FontRecord.Default],
            numberFormats: new Dictionary<int, string> { [Code] = code });
        report ??= new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        return new LayoutEngine(new LayoutInputs(
            styles,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64))).Layout(
            new WorkbookModel(DateSystem.Date1900, [sheet], DefinedNames: [], DocProps: null, WorkbookDetections.None),
            LayoutEngineRun.Options,
            report).Ir.Pages;
    }
}
