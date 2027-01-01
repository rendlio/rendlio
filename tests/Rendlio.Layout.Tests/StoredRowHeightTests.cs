using System.Globalization;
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
    private static readonly int[] Angles = [Level, 90, 45, 135, Stacked];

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
    [InlineData("short one", 135, LongText, 90, new[] { 123.4, 41.2, 44.7, 80.5, 123.4 })]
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
        using var stage = TextStage.Create();
        LayoutInputs inputs = new(
            styles,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            stage.Fonts,
            stage.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));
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
}
