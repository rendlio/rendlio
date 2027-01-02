using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §3.2 step 3 for what is turned or stacked and wraps: in a row that stores a height without fixing it, as Excel saves each
/// row it has fitted itself, the cell is laid out in that height before it asks for one.
/// </summary>
/// <remarks>
/// The heights are Excel's (16.0.20625, 1 January 2027), read off its PDFs: Calibri 11 in columns of 12 characters. Every sheet has
/// another row that stores 40 points, unless the test says otherwise.
/// </remarks>
public sealed class StoredRowHeightTests
{
    private const int Stacked = CellAlignment.StackedRotation;

    /// <summary>The format of a level cell, which wraps.</summary>
    private const int Level = 0;

    /// <summary>The <c>cellXfs</c> of the sheets: the angles, and again with a format that leaves room for a sign, and in 24 points.</summary>
    private static readonly int[] Angles = [Level, 90, 45, 135, Stacked, 180];

    /// <summary>A text at a right angle and a stacked one are divided in the height their row stores.</summary>
    /// <param name="angle">The cell's <c>@textRotation</c>.</param>
    /// <param name="text">What it holds.</param>
    /// <param name="storedPt">The height the row stores, or 0 for none.</param>
    /// <param name="heightPt">The height Excel prints it at.</param>
    [Theory]
    [InlineData(90, "abcdef", 20.0, 15.5)]
    [InlineData(90, "abcdef", 30.0, 26.2)]
    [InlineData(90, "abcdef", 45.0, 35.3)]
    [InlineData(90, "a long heading", 20.0, 24.0)]
    [InlineData(90, "a long heading", 30.0, 29.8)]
    [InlineData(90, "a long heading", 60.0, 40.8)]
    [InlineData(90, "a long heading", 75.0, 70.5)]
    [InlineData(90, "a long heading", 0.0, 70.5)]
    [InlineData(90, "ab\ncdef", 20.0, 15.5)]
    [InlineData(90, "ab\ncdef", 45.0, 24.0)]
    [InlineData(90, "a\nb\nc\nd\ne\nf\ng\nh", 60.0, 14.3)]
    [InlineData(Stacked, "abcdef", 20.0, 29.8)]
    [InlineData(Stacked, "abcdef", 45.0, 44.2)]
    [InlineData(Stacked, "abcdef", 60.0, 58.8)]
    [InlineData(Stacked, "abcdef", 90.0, 88.0)]
    [InlineData(Stacked, "abcdef", 260.0, 88.0)]
    [InlineData(Stacked, "abcdef", 0.0, 88.0)]
    [InlineData(Stacked, "ab cd ef", 60.0, 29.8)]
    [InlineData(Stacked, "ab cd ef", 75.0, 73.2)]
    public void A_text_that_wraps_is_divided_in_the_height_its_row_stores(int angle, string text, double storedPt, double heightPt) =>
        Height(storedPt, Cell(text, angle)).ShouldBe(heightPt, 0.8);

    /// <summary>In a column too narrow for one line the stored height alone divides a text.</summary>
    /// <param name="angle">The cell's <c>@textRotation</c>.</param>
    /// <param name="storedPt">The height the row stores, or 0 for none.</param>
    /// <param name="heightPt">The height Excel prints it at.</param>
    [Theory]
    [InlineData(90, 0.0, 35.3)]
    [InlineData(90, 20.0, 15.7)]
    [InlineData(90, 60.0, 35.3)]
    [InlineData(Stacked, 0.0, 87.8)]
    [InlineData(Stacked, 20.0, 15.3)]
    [InlineData(Stacked, 60.0, 58.8)]
    public void A_column_without_room_for_a_line_sets_no_bound(int angle, double storedPt, double heightPt) =>
        Height(Rows(storedPt, Cell("abcdef", angle)), widthChars: 2.0).ShouldBe(heightPt, 0.8);

    /// <summary>
    /// Where the line feeds of a heading make more lines than its column holds, the column is no bound either: the heading asks for
    /// the longest of its lines, divided in the stored height. Only where no row stores one does it ask for as little as it can.
    /// </summary>
    /// <param name="angle">The cell's <c>@textRotation</c>.</param>
    /// <param name="text">What it holds.</param>
    /// <param name="heightsPt">Excel's heights in a column of 5 for a row that stores none, 30, 60 and 120 points, and of a sheet without any.</param>
    [Theory]
    [InlineData(90, "Quantity\nordered", new[] { 44.8, 29.9, 44.8, 44.8, 14.5 })]
    [InlineData(180, "Qty\nordered\nper box", new[] { 41.4, 29.9, 41.4, 41.4, 14.5 })]
    [InlineData(90, "First quarter\nof the year 2026", new[] { 79.4, 29.4, 54.2, 79.5, 14.5 })]
    [InlineData(180, "No.\n\nof items", new[] { 41.8, 29.9, 41.8, 41.8, 14.5 })]
    [InlineData(Stacked, "Quantity\nordered", new[] { 117.0, 29.9, 58.9, 117.0, 15.4 })]
    [InlineData(Stacked, "First quarter\nof the year 2026", new[] { 233.2, 29.9, 58.9, 102.5, 15.4 })]
    public void A_heading_with_more_lines_than_its_column_holds_keeps_its_row(int angle, string text, double[] heightsPt)
    {
        ArgumentNullException.ThrowIfNull(heightsPt);
        double[] stored = [0.0, 30.0, 60.0, 120.0];

        for (int row = 0; row < stored.Length; row++)
        {
            Height(Rows(stored[row], Cell(text, angle)), widthChars: 5.0).ShouldBe(heightsPt[row], 1.0, $"stored {stored[row]}");
        }

        Height([PlainRow(1, Cell(text, angle)), PlainRow(2, TestSheets.Text("A2", "x"))], widthChars: 5.0).ShouldBe(heightsPt[^1], 1.0);
    }

    /// <summary>
    /// The longer a line at a right angle, the more Excel adds to it: the row that holds it whole is higher by that, and one that is
    /// a pixel lower divides it.
    /// </summary>
    /// <param name="text">What the cell holds.</param>
    /// <param name="wholePx">The lowest stored height that leaves it on one line, in pixels of the display.</param>
    /// <param name="wholePt">The height Excel prints that row at.</param>
    /// <param name="dividedPt">The height it prints the row at that is stored a pixel lower.</param>
    [Theory]
    [InlineData("Delivered goods", 184, 78.5, 48.3)]
    [InlineData("Delivered goods and services", 322, 137.5, 98.5)]
    [InlineData("Delivered goods and services of the second", 477, 203.7, 168.3)]
    [InlineData("Delivered goods and services of the second half of the year", 649, 277.2, 254.5)]
    public void A_long_line_at_a_right_angle_needs_more_than_its_length(string text, int wholePx, double wholePt, double dividedPt)
    {
        Height(Rows(wholePx * DisplayPixelPt, Cell(text, 90)), widthChars: 9.0).ShouldBe(wholePt, 0.8);
        Height(Rows((wholePx - 1) * DisplayPixelPt, Cell(text, 90)), widthChars: 9.0).ShouldBe(dividedPt, 0.8);
        Height(Rows(0.0, Cell(text, 90)), widthChars: 2.0).ShouldBe(wholePt, 0.8);
    }

    /// <summary>A long date or amount at a right angle prints in the row that is made for it, and not as hashes.</summary>
    /// <param name="value">The number.</param>
    /// <param name="code">Its format.</param>
    /// <param name="sizePt">The size of its font, Calibri.</param>
    [Theory]
    [InlineData(43723.0, "d mmmm yyyy", 12.0)]
    [InlineData(1234567.89, "$#,##0.00", 12.0)]
    [InlineData(1234567890.12, "#,##0.00", 11.0)]
    public void A_long_number_at_a_right_angle_fits_the_row_made_for_it(double value, string code, double sizePt)
    {
        FontRecord calibri = FontRecord.Default with { Name = "Calibri", SizePt = 11.0 };
        StyleTable styles = Styles(
            [Xf(), Turned(90), Turned(180)],
            fonts: [calibri, calibri with { SizePt = sizePt }],
            numberFormats: new Dictionary<int, string> { [200] = code });
        using var stage = TextStage.Create();
        Row cells = PlainRow(1, Number("A1", value, 1), Number("B1", value, 2));

        Shapes(cells).ShouldBe(Shapes(cells with { HeightPt = 200.0, CustomHeight = true }));

        static CellFormat Turned(int angle) =>
            Xf(numberFormatId: 200, fontId: 1) with { Alignment = CellAlignment.Default with { TextRotation = angle, WrapText = true } };

        // How many points the outlines have: the same letters have as many wherever they stand.
        int[] Shapes(Row first)
        {
            Sheet sheet = Of(
                [first, PlainRow(2, TestSheets.Text("A2", "x")) with { HeightPt = 40.0 }],
                columns: [new ColumnSpan(1, 2, 12.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
                format: SheetFormat.Unspecified with { DefaultRowHeightPt = DefaultPt });
            var workbook = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);
            return
            [
                .. new LayoutEngine(Inputs(styles, stage)).Layout(workbook, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages))
                    .Ir.Pages.ShouldHaveSingleItem().Ops.OfType<IrFillPathOp>().Select(static op => op.Path.Count),
            ];
        }
    }

    /// <summary>
    /// What has room at a slant stands whole and the row fits it. What has none asks for nothing, and the row stays as high as it is
    /// stored.
    /// </summary>
    /// <param name="angle">The cell's <c>@textRotation</c>.</param>
    /// <param name="text">What it holds; a number where it is one.</param>
    /// <param name="storedPt">The height the row stores, or 0 for none.</param>
    /// <param name="heightPt">The height Excel prints it at.</param>
    [Theory]
    [InlineData(135, "abcdef", 0.0, 14.5)]
    [InlineData(135, "abcdef", 20.0, 19.5)]
    [InlineData(135, "abcdef", 30.0, 29.6)]
    [InlineData(135, "abcdef", 45.0, 34.8)]
    [InlineData(135, "abcdef", 260.0, 34.8)]
    [InlineData(135, "a long heading", 45.0, 44.5)]
    [InlineData(135, "a long heading", 200.0, 60.0)]
    [InlineData(135, "1234567", 0.0, 14.3)]
    [InlineData(135, "1234567", 30.0, 29.8)]
    [InlineData(45, " ", 60.0, 59.5)]
    [InlineData(45, "", 60.0, 59.5)]
    [InlineData(45, "x", 60.0, 16.5)]
    public void What_wraps_at_a_slant_is_whole_or_leaves_its_row_as_it_is(int angle, string text, double storedPt, double heightPt) =>
        Height(storedPt, Cell(text, angle)).ShouldBe(heightPt, 0.8);

    /// <summary>
    /// A number with room at a slant is no row of hashes in the height that Excel saved for it. The room its format leaves for a
    /// sign counts, as a blank.
    /// </summary>
    /// <param name="storedPt">The height the row stores.</param>
    /// <param name="heightPt">The height Excel prints it at.</param>
    [Theory]
    [InlineData(20.0, 19.5)]
    [InlineData(60.0, 33.7)]
    [InlineData(0.0, 14.3)]
    [InlineData(3.0, 14.3)]
    public void A_number_with_room_at_a_slant_asks_for_all_of_itself(double storedPt, double heightPt) =>
        Height(storedPt, Number("A1", 12.0, Angles.Length + Array.IndexOf(Angles, 45))).ShouldBe(heightPt, 0.8);

    /// <summary>
    /// At a slant a number makes its row two pixels of the display higher than the same signs as a text or a date. The blanks at
    /// the end of a value count for nothing, and an italic one needs room for its last letter.
    /// </summary>
    /// <param name="value">The value; a number where it is one.</param>
    /// <param name="code">Its number format.</param>
    /// <param name="angle">The cell's <c>@textRotation</c>.</param>
    /// <param name="italic">Whether its font is italic.</param>
    /// <param name="heightPx">The height of the row in Excel, in pixels of the display.</param>
    [Theory]
    [InlineData("2019", "0", 45, false, 70)]
    [InlineData("2019", "0", 30, false, 62)]
    [InlineData("43586", "yyyy", 45, false, 68)]
    [InlineData("'2019", "@", 45, false, 68)]
    [InlineData("1234", "0_)", 75, false, 70)]
    [InlineData("1234", "0_)", 120, false, 62)]
    [InlineData("'1234 ", "@", 75, false, 68)]
    [InlineData("12", "_(* #,##0.00_)", 75, false, 83)]
    [InlineData("2019", "0", 75, true, 75)]
    [InlineData("'Region", "@", 30, true, 72)]
    [InlineData("'Total amount", "@", 90, true, 162)]
    [InlineData("'Total amount", "@", 180, true, 162)]
    public void A_slanted_value_makes_its_row_as_high_as_in_Excel(string value, string code, int angle, bool italic, int heightPx) =>
        Height(value, code, angle, italic, wraps: true).ShouldBe(heightPx * DisplayPixelPt, 1.6 * DisplayPixelPt);

    /// <summary>
    /// At a right angle an italic text needs room for its overhang, four pixels here, at either end, whether its cell wraps or
    /// not. Its letters are a little narrower here than in Excel.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="heightPx">The height of the row in Excel, in pixels of the display.</param>
    [Theory]
    [InlineData("'Region", 92)]
    [InlineData("'Total amount", 162)]
    public void An_italic_text_at_a_right_angle_needs_room_at_both_ends(string value, int heightPx) =>
        Height(value, "@", 90, italic: true, wraps: false).ShouldBe(heightPx * DisplayPixelPt, 3.0 * DisplayPixelPt);

    /// <summary>
    /// At a right angle the row makes room for the indent too: once, and twice where the value stands in the middle of its cell.
    /// A text asks for it only where it stays on one line.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="horizontal">Its alignment.</param>
    /// <param name="indent">Its indent.</param>
    /// <param name="wraps">Whether its cell wraps.</param>
    /// <param name="heightPt">The height Excel prints the row at.</param>
    [Theory]
    [InlineData("123456", HorizontalAlignment.Left, 1, false, 45.75)]
    [InlineData("123456", HorizontalAlignment.Left, 1, true, 45.5)]
    [InlineData("123456", HorizontalAlignment.General, 2, false, 53.25)]
    [InlineData("123456", HorizontalAlignment.Center, 3, false, 84.5)]
    [InlineData("123456", HorizontalAlignment.Distributed, 1, false, 53.25)]
    [InlineData("123456", HorizontalAlignment.Justify, 1, false, 45.75)]
    [InlineData("123456", HorizontalAlignment.CenterContinuous, 1, false, 45.5)]
    [InlineData("123456", HorizontalAlignment.Fill, 1, false, 45.5)]
    [InlineData("TRUE", HorizontalAlignment.Left, 2, false, 44.5)]
    [InlineData("TRUE", HorizontalAlignment.General, 2, false, 59.75)]
    [InlineData("#N/A", HorizontalAlignment.General, 2, false, 59.0)]
    [InlineData("'Region", HorizontalAlignment.General, 2, false, 51.0)]
    [InlineData("'Region", HorizontalAlignment.Center, 1, false, 51.25)]
    [InlineData("'Region", HorizontalAlignment.Left, 1, true, 35.75)]
    [InlineData("'Region", HorizontalAlignment.Distributed, 1, false, 35.75)]
    public void At_a_right_angle_an_indent_makes_the_row_higher(string value, HorizontalAlignment horizontal, int indent, bool wraps, double heightPt)
    {
        foreach (int angle in new[] { 90, 180 })
        {
            CellAlignment alignment = CellAlignment.Default with { TextRotation = angle, Horizontal = horizontal, Indent = indent, WrapText = wraps };

            Height(value, "0", alignment, Calibri, Calibri).ShouldBe(heightPt, 0.7);
        }
    }

    /// <summary>A step is three blanks of the workbook's own font in whole pixels of the display, whatever the font of the cell.</summary>
    /// <param name="family">The workbook's font.</param>
    /// <param name="sizePt">Its size.</param>
    /// <param name="indent">The indent of 2019 in Arial 8 at a right angle.</param>
    /// <param name="heightPt">The height Excel prints the row at.</param>
    [Theory]
    [InlineData("Arial", 10.0, 1, 30.25)]
    [InlineData("Arial", 10.0, 10, 100.25)]
    [InlineData("Times New Roman", 12.0, 0, 22.25)]
    [InlineData("Times New Roman", 12.0, 1, 31.0)]
    [InlineData("Times New Roman", 12.0, 10, 111.5)]
    [InlineData("Verdana", 10.0, 1, 34.25)]
    [InlineData("Verdana", 10.0, 10, 131.75)]
    [InlineData("Calibri", 16.0, 1, 33.0)]
    [InlineData("Calibri", 16.0, 10, 125.75)]
    public void A_step_of_the_indent_goes_by_the_font_of_the_workbook(string family, double sizePt, int indent, double heightPt)
    {
        CellAlignment alignment = CellAlignment.Default with { TextRotation = 90, Horizontal = HorizontalAlignment.Left, Indent = indent };

        Height("2019", "0", alignment, Calibri with { Name = "Arial", SizePt = 8.0 }, Calibri with { Name = family, SizePt = sizePt }).ShouldBe(heightPt, 0.7);
    }

    /// <summary>At a slant the row stays as high as without an indent.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData("123456")]
    [InlineData("'Region")]
    public void At_a_slant_an_indent_leaves_the_height_of_the_row(string value)
    {
        CellAlignment alignment = CellAlignment.Default with { TextRotation = 45, Horizontal = HorizontalAlignment.Left };

        Height(value, "0", alignment with { Indent = 4 }, Calibri, Calibri).ShouldBe(Height(value, "0", alignment, Calibri, Calibri));
    }

    /// <summary>At a right angle each value with an indent is whole in the row that it makes itself.</summary>
    [Fact]
    public void A_value_with_an_indent_prints_whole_at_a_right_angle()
    {
        List<CellFormat> formats =
        [
            .. from horizontal in Enum.GetValues<HorizontalAlignment>()
               where horizontal != HorizontalAlignment.Fill
               from way in Enumerable.Range(0, 8)
               select Xf(numberFormatId: 200) with
               {
                   Alignment = CellAlignment.Default with
                   {
                       TextRotation = way % 2 == 0 ? 90 : 180,
                       Horizontal = horizontal,
                       Vertical = way < 4 ? VerticalAlignment.Bottom : VerticalAlignment.Distributed,
                       Indent = way / 2 % 2 == 0 ? 1 : 4,
                       WrapText = way / 2 % 2 == 0,
                   },
               },
        ];
        StyleTable styles = Styles([.. formats.Prepend(Xf())], fonts: [Calibri], numberFormats: new Dictionary<int, string> { [200] = "mmm yyyy" });
        string[] values = ["46023", "TRUE", "#N/A"];

        // Hashes have other outlines than the letters in their place.
        Outlines(heightPt: null).ShouldBe(Outlines(heightPt: 200.0));

        int Outlines(double? heightPt)
        {
            Row[] rows =
            [
                .. Enumerable.Range(0, formats.Count * values.Length).Select(at =>
                    PlainRow(at + 1, CellOf($"A{at + 1}", values[at % values.Length], 1 + (at / values.Length))) with
                    {
                        HeightPt = heightPt,
                        CustomHeight = heightPt is not null,
                    }),
            ];
            using var stage = TextStage.Create();
            return new LayoutEngine(Inputs(styles, stage)).Layout(
                new WorkbookModel(DateSystem.Date1900, [Of(rows)], DefinedNames: [], DocProps: null, WorkbookDetections.None),
                LayoutEngineRun.Options,
                new ReportBuilder(LayoutEngineRun.Messages)).Ir.Pages.Sum(static page => page.Ops.OfType<IrFillPathOp>().Sum(static path => path.Path.Count));
        }
    }

    /// <summary>
    /// At a slant a value is on one line in the row that it makes itself, also where its cell wraps: such a row may be a little
    /// lower here than in Excel, and its last digit has no line of its own for that.
    /// </summary>
    /// <param name="value">What the cell holds, at 45 degrees in a row that stores 200 points.</param>
    /// <param name="code">Its number format.</param>
    /// <param name="sizePt">The size of its font, Calibri.</param>
    [Theory]
    [InlineData("43586", "mmm-yy", 12.0)]
    [InlineData("43586", "mmm-yy", 16.0)]
    [InlineData("2019", "0", 13.0)]
    [InlineData("1234.5", "#,##0.00", 13.0)]
    [InlineData("TRUE", "0", 16.0)]
    public void A_value_that_wraps_stands_on_one_line_in_the_row_it_makes(string value, string code, double sizePt)
    {
        Turned(wraps: true).ShouldBe(Turned(wraps: false));

        string Turned(bool wraps) => Drawn(
            [CellOf("A1", value, 1)],
            [CellAlignment.Default with { TextRotation = 45, WrapText = wraps }],
            code,
            sizePt,
            static row => row with { HeightPt = 200.0 });
    }

    /// <summary>A row that was fitted to something else divides hashes and a merged range as one whose height the file fixes.</summary>
    /// <param name="rotation">How <c>2019</c> is turned.</param>
    /// <param name="sizePt">The size of its font, Calibri.</param>
    /// <param name="beside">What stands beside it and does not wrap, and whether the first is merged with the cell between them.</param>
    [Theory]
    [InlineData(75, 11.0, null)]
    [InlineData(45, 13.0, "2019")]
    public void What_a_row_was_not_made_for_is_divided_in_it_as_in_a_fixed_one(int rotation, double sizePt, string? beside)
    {
        Cell value = CellOf("A1", "2019", 1);
        Cell[] cells = beside is null ? [value] : [value, CellOf("C1", beside, 2)];
        CellRange[]? merges = beside is null ? null : [Range("A1", "B1")];
        CellAlignment turned = CellAlignment.Default with { TextRotation = rotation };

        string fitted = In(static row => row with { HeightPt = 12.0 });

        // In pixels of the display. A row of any other height puts it in another place.
        fitted.ShouldNotBeEmpty();
        Enumerable.Range(28, 60).Count(px => In(row => row with { HeightPt = px * 3.0 / 7.0, CustomHeight = true }) == fitted).ShouldBe(1);

        string In(Func<Row, Row> row) => Drawn(cells, [turned with { WrapText = true }, turned], "0", sizePt, row, merges);
    }

    /// <summary>Everything turned on the page of one row, place by place.</summary>
    private static string Drawn(
        Cell[] cells,
        CellAlignment[] alignments,
        string code,
        double sizePt,
        Func<Row, Row> row,
        CellRange[]? merges = null)
    {
        StyleTable styles = Styles(
            [Xf(), .. alignments.Select(alignment => Xf(numberFormatId: 200, fontId: 1) with { Alignment = alignment })],
            fonts: [Calibri, Calibri with { SizePt = sizePt }],
            numberFormats: new Dictionary<int, string> { [200] = code });
        using var stage = TextStage.Create();
        IReadOnlyList<IrOp> ops = new LayoutEngine(Inputs(styles, stage)).Layout(
            new WorkbookModel(
                DateSystem.Date1900,
                [Of([row(PlainRow(1, cells)), PlainRow(2, TestSheets.Text("A2", "x")) with { HeightPt = 40.0 }], merges)],
                DefinedNames: [],
                DocProps: null,
                WorkbookDetections.None),
            LayoutEngineRun.Options,
            new ReportBuilder(LayoutEngineRun.Messages)).Ir.Pages.ShouldHaveSingleItem().Ops;
        return string.Join(' ', ops.OfType<IrFillPathOp>().SelectMany(static op => op.Path).SelectMany(static part => part.Args)
            .Select(static at => at.ToString("F2", CultureInfo.InvariantCulture)));
    }

    private static FontRecord Calibri => FontRecord.Default with { Name = "Calibri", SizePt = 11.0 };

    private static double Height(string value, string code, int angle, bool italic, bool wraps) =>
        Height(value, code, CellAlignment.Default with { TextRotation = angle, WrapText = wraps }, Calibri with { Italic = italic }, Calibri);

    private static double Height(string value, string code, CellAlignment alignment, FontRecord font, FontRecord workbook)
    {
        StyleTable styles = Styles(
            [Xf(), Xf(numberFormatId: 200, fontId: 1) with { Alignment = alignment }],
            fonts: [workbook, font],
            numberFormats: new Dictionary<int, string> { [200] = code });

        return Height(Rows(100.0, CellOf("A1", value, 1)), styles, widthChars: 40.0);
    }

    private static Cell CellOf(string at, string value, int style) => value switch
    {
        "TRUE" => Number(at, 1.0, style) with { Value = new Rendlio.Model.CellValue.Boolean(true) },
        "#N/A" => Number(at, 1.0, style) with { Value = new Rendlio.Model.CellValue.Error(CellError.NA) },
        ['\'', .. string text] => TestSheets.Text(at, text, style),
        _ => Number(at, double.Parse(value, CultureInfo.InvariantCulture), style),
    };

    /// <summary>A number that is only shown shorter has no room, and leaves the row as high as it is stored.</summary>
    [Fact]
    public void A_number_that_is_shown_shorter_has_no_room()
    {
        for (double storedPt = 20.0; storedPt <= 36.0; storedPt++)
        {
            Height(storedPt, Cell("1234567", 135)).ShouldBe(storedPt, 0.8);
        }
    }

    /// <summary>One letter of 24 points at a right angle asks for its own width, and not for a line of its font.</summary>
    [Fact]
    public void A_letter_at_a_right_angle_asks_for_its_width() =>
        Height(100.0, TestSheets.Text("A1", "x", (2 * Angles.Length) + Array.IndexOf(Angles, 90))).ShouldBe(17.5, 0.8);

    /// <summary>What the other cells of the row ask for is room as well, and a text at a right angle goes before one at a slant.</summary>
    /// <param name="first">The text of the first cell.</param>
    /// <param name="firstAngle">Its <c>@textRotation</c>.</param>
    /// <param name="second">The text of the second cell.</param>
    /// <param name="secondAngle">Its <c>@textRotation</c>.</param>
    /// <param name="heightsPt">Excel's heights of a row that stores none, 20, 45, 90 and 140 points.</param>
    [Theory]
    [InlineData(LongText, 45, "short one", Level, new[] { 14.5, 19.3, 44.7, 89.5, 96.7 })]
    [InlineData("short one", 45, LongText, Level, new[] { 43.5, 43.5, 44.2, 44.2, 44.1 })]
    [InlineData(LongText, 45, "short one", 90, new[] { 48.5, 19.5, 44.5, 89.5, 96.8 })]
    [InlineData("short one", 135, LongText, 90, new[] { 124.0, 41.2, 44.7, 80.5, 124.0 })]
    [InlineData("short one", 90, LongText, Level, new[] { 48.3, 43.5, 43.5, 48.5, 48.5 })]
    [InlineData("short one", Stacked, LongText, 45, new[] { 131.3, 44.2, 44.5, 89.5, 131.3 })]
    [InlineData("short one", 90, LongText, Stacked, new[] { 363.5, 116.8, 117.0, 116.8, 117.0 })]
    public void The_rest_of_the_row_gives_room_too(string first, int firstAngle, string second, int secondAngle, double[] heightsPt)
    {
        ArgumentNullException.ThrowIfNull(heightsPt);
        double[] stored = [0.0, 20.0, 45.0, 90.0, 140.0];

        for (int row = 0; row < stored.Length; row++)
        {
            Height(stored[row], Cell(first, firstAngle), Cell(second, secondAngle, "B1")).ShouldBe(heightsPt[row], 1.0, $"stored {stored[row]}");
        }
    }

    /// <summary>A sheet in which no row stores a height divides its turned texts into as many lines as their columns hold.</summary>
    /// <param name="angle">The cell's <c>@textRotation</c>.</param>
    /// <param name="text">What it holds.</param>
    /// <param name="heightPt">The height Excel prints the row at.</param>
    [Theory]
    [InlineData(Stacked, "abcdef", 29.8)]
    [InlineData(Stacked, "ab cd ef", 29.8)]
    [InlineData(Stacked, "a long heading", 58.8)]
    public void Without_another_stored_height_a_text_takes_all_its_columns(int angle, string text, double heightPt)
    {
        Cell cell = Cell(text, angle);
        Row other = PlainRow(3, TestSheets.Text("A3", "x"));

        Height([PlainRow(1, cell), other]).ShouldBe(heightPt, 0.8);
        Height([PlainRow(1, cell), other with { HeightPt = DefaultPt }]).ShouldBe(heightPt, 0.8, "the sheet's own height is no other");
        Height([PlainRow(1, cell) with { HeightPt = DefaultPt }, other]).ShouldBe(heightPt, 0.8);
    }

    /// <summary>A stored height beyond Excel's highest row is the highest, here too.</summary>
    /// <param name="storedPt">What the file says.</param>
    [Theory]
    [InlineData(1e10)]
    [InlineData(1.7e308)]
    public void A_stored_height_out_of_all_bounds_is_the_highest_row(double storedPt) =>
        Height(storedPt, Cell(string.Join(' ', Enumerable.Repeat("words without an end", 90)), 45)).ShouldBe(408.0, 1.0);

    [Fact]
    public void A_stored_height_that_is_no_number_is_none() => Height(double.NaN, Cell("a long heading", 45)).ShouldBe(14.4, 0.8);

    private const string LongText = "a longer heading of words";

    private const double DefaultPt = 15.0;

    private const double DisplayPixelPt = 72.0 / PrintedGrid.DisplayDpi;

    private static Cell Cell(string text, int angle, string at = "A1")
    {
        int style = Array.IndexOf(Angles, angle);
        return double.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out double number)
            ? Number(at, number, style)
            : TestSheets.Text(at, text, style);
    }

    private static double Height(double storedPt, params Cell[] cells) => Height(Rows(storedPt, cells));

    private static Row[] Rows(double storedPt, params Cell[] cells) =>
        [PlainRow(1, cells) with { HeightPt = storedPt == 0.0 ? null : storedPt }, PlainRow(2, TestSheets.Text("A2", "x")) with { HeightPt = 40.0 }];

    private static double Height(IReadOnlyList<Row> rows, double widthChars = 12.0)
    {
        FontRecord calibri = FontRecord.Default with { Name = "Calibri", SizePt = 11.0 };
        StyleTable styles = Styles(
            [.. new[] { Xf(), Xf(numberFormatId: 200), Xf(fontId: 1) }.SelectMany(static format => Angles.Select(
                angle => format with { Alignment = CellAlignment.Default with { TextRotation = angle, WrapText = true } }))],
            fonts: [calibri, calibri with { SizePt = 24.0 }],
            numberFormats: new Dictionary<int, string> { [200] = "_(* #,##0.00_)" });
        return Height(rows, styles, widthChars);
    }

    private static double Height(IReadOnlyList<Row> rows, StyleTable styles, double widthChars)
    {
        using var stage = TextStage.Create();
        LayoutInputs inputs = Inputs(styles, stage);
        var printed = PrintedGrid.For(inputs.NormalFace, inputs.NormalSizePt);
        using var cells = new AutoHeightCells(inputs, LayoutEngineRun.Options.Culture, DateSystem.Date1900, new ReportBuilder(LayoutEngineRun.Messages));
        Sheet sheet = Of(
            rows,
            columns: [new ColumnSpan(1, 2, widthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            format: SheetFormat.Unspecified with { DefaultRowHeightPt = DefaultPt });
        var grid = new SheetGrid(
            [new ColMetric(1, 63.0, Hidden: false), new ColMetric(2, 63.0, Hidden: false)],
            [new RowMetric(1, 99.0, Hidden: false, AutoGrown: false)],
            DefaultColWidthPt: 48.0,
            DefaultRowHeightPt: DefaultPt,
            MdwPx: 7);
        return new RowAutoHeight(sheet, styles, cells, ErrorDisplay.Displayed, printed, LayoutReport.Builder())
            .Grow(grid, Range("A1", "B1")).Rows[0].HeightPt;
    }

    private static LayoutInputs Inputs(StyleTable styles, TextStage stage) => new(
        styles,
        GridFonts.Font(styles.Fonts[0].Name ?? "Calibri", "Carlito"),
        styles.Fonts[0].SizePt ?? LayoutEngineRun.NormalSizePt,
        stage.Fonts,
        stage.Shaper,
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        LayoutEngineRun.EngineVersion,
        new string('0', 64));
}
