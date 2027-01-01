using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6 and §9.2 where the page itself decides: a text at a slant that stands beside the page, and the gridlines under a
/// cell that leans.
/// </summary>
/// <remarks>What Excel does was read off its own PDFs; the places of its letters are held by <see cref="TurnedTextFixtureTests"/>.</remarks>
public sealed class TurnedTextPageWalkTests
{
    private const double HighRowPt = 60.0;

    private const int Slanted = 1;
    private const int Leaning = 2;
    private const int Stretched = 3;
    private const int Divided = 4;

    /// <summary>A text of column A at a slant, which is longer than the column is wide.</summary>
    /// <param name="angle">Its angle.</param>
    /// <param name="column">The column it stands in.</param>
    /// <param name="first">The first column of the print area.</param>
    /// <param name="last">The last one.</param>
    /// <param name="runsIn">Whether it leans that way.</param>
    [Theory]
    [InlineData(45, "A", "B", "D", true)]
    [InlineData(135, "D", "A", "C", true)]
    [InlineData(45, "D", "A", "C", false)]
    public void A_text_at_a_slant_outside_the_print_area_runs_into_it(int angle, string column, string first, string last, bool runsIn)
    {
        Sheet sheet = Of([RowOfHeight(1, HighRowPt, TestSheets.Text(column + "1", "A heading at a slant", Slanted)), PlainRow(2, TestSheets.Text("B2", "x"))]);

        Shows(Pages(sheet, angle, first, last).ShouldHaveSingleItem()).ShouldBe(runsIn);
        Shows(Pages(sheet, 0, first, last).ShouldHaveSingleItem()).ShouldBeFalse("upright, it is no outline");
    }

    [Fact]
    public void Each_sheet_has_its_own_texts_beside_its_pages()
    {
        IReadOnlyList<IrPage> pages = Pages([With("x", 0), With("A heading at a slant", 1), With("x", 2)], 45, "B", "D");

        pages.Select(Shows).ShouldBe([false, true, false]);

        static Sheet With(string text, int index) => Of(
            [RowOfHeight(1, HighRowPt, TestSheets.Text("A1", text, Slanted)), PlainRow(2, TestSheets.Text("B2", "x"))],
            name: $"Sheet{index + 1}",
            index: index);
    }

    [Fact]
    public void A_text_at_a_slant_goes_on_where_the_page_before_it_ended()
    {
        Sheet sheet = Of([RowOfHeight(1, HighRowPt, TestSheets.Text("A1", "A heading at a slant", Slanted), TestSheets.Text("B1", "x"))]);
        IReadOnlyList<IrPage> pages = Pages(sheet with { Print = Printed(gridlines: false, new PageBreak(1, 0, CellRef.MaxRow - 1, Manual: true)) }, 45);

        pages.Count.ShouldBe(2);
        pages.ShouldAllBe(static page => Shows(page));
    }

    /// <summary>
    /// A list as a program writes it, without a height for any row: its headings are turned, and the last of them wraps. Another
    /// heading has made the row high enough for it, so it stands on one line or two and reaches to column K: across an A4 page
    /// there is room for it, and along one Excel prints a second page.
    /// </summary>
    /// <param name="orientation">How the page lies.</param>
    /// <param name="pages">How many pages Excel prints (measured 2027-01-01, build 16.0.20625).</param>
    [Theory]
    [InlineData("landscape", 1)]
    [InlineData("portrait", 2)]
    public void The_last_heading_of_a_list_makes_no_page_on_which_nothing_stands(string orientation, int pages)
    {
        string[] headings = ["Name of the person", "Monday morning shift"];
        Cell[] cells =
        [
            .. Enumerable.Range(1, 8).Select(column =>
                new Cell(new CellRef(1, column), new CellValue.Text(RichText.Plain(headings[column % 2])), Slanted, Formula: null)),
            TestSheets.Text("I1", "Remarks of the foreman", Divided),
        ];

        Sheet sheet = Of([PlainRow(1, cells), PlainRow(2, TestSheets.Text("I2", "x"))]) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { PaperSize = 9, Orientation = orientation }),
        };

        Pages(sheet, 45).Count.ShouldBe(pages);
    }

    /// <summary>Between the foot of a leaning cell and the tops of its sides no gridline stands, whatever the cells hold.</summary>
    /// <param name="format">The format of B1.</param>
    /// <param name="missing">How many of the vertical gridlines of the row are gone.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(Slanted, 0)]
    [InlineData(Leaning, 3)]
    public void No_gridline_stands_under_a_leaning_cell(int format, int missing)
    {
        // At 30 degrees the sides of B1 lean 104 points to the right, over the two columns beside it.
        Sheet sheet = Of([RowOfHeight(1, HighRowPt, TestSheets.Text("B1", "x", format)), PlainRow(2, TestSheets.Text("G2", "x"))]) with
        {
            Print = Printed(gridlines: true),
        };

        IrPage page = Pages(sheet, 30, "A", "G").ShouldHaveSingleItem();
        double foot = page.Ops.OfType<IrLineOp>().Where(static line => line.Y1 == line.Y2).Select(static line => line.Y1).Order().Distinct().ElementAt(1);
        double[] upright =
        [
            .. page.Ops.OfType<IrLineOp>()
                .Where(line => line.X1 == line.X2 && line.WidthPt == LayoutConstants.GridlineWidthPt && Math.Min(line.Y1, line.Y2) < foot - 1.0)
                .Select(static line => line.X1)
                .Distinct(),
        ];

        upright.Length.ShouldBe(8 - missing);
    }

    /// <summary>
    /// After a cell with Hebrew or Arabic letters Excel counts the spaces that a justified line was divided at as a part of it:
    /// its last word ends one space, as wide as the others, before the edge.
    /// </summary>
    /// <param name="before">What stands in the cell above.</param>
    /// <param name="alignment">How the lines are stretched.</param>
    /// <param name="shortPt">How far before the edge Excel ends the three stretched lines.</param>
    [Theory]
    [InlineData("Good day to all", HorizontalAlignment.Justify, new[] { 0.0, 0.0, 0.0 })]
    [InlineData("Годовой отчёт", HorizontalAlignment.Justify, new[] { 0.0, 0.0, 0.0 })]
    [InlineData("שלום לכל האורחים", HorizontalAlignment.Justify, new[] { 3.36, 2.88, 2.64 })]
    [InlineData("دەفتەر", HorizontalAlignment.Justify, new[] { 3.36, 2.88, 2.64 })]
    [InlineData("שלום לכל האורחים", HorizontalAlignment.Distributed, new[] { 3.36, 2.88, 2.64, 0.0 })]
    public void Behind_a_right_to_left_text_a_stretched_line_counts_the_spaces_at_its_end(
        string before, HorizontalAlignment alignment, double[] shortPt)
    {
        ArgumentNullException.ThrowIfNull(shortPt);
        const string Sentence = "The quick brown fox jumps over the lazy dog and then runs back to the mill where nobody had seen it before, so "
            + "that all the words of this line have to be set again and again until the line is full.";
        Sheet sheet = Of(
            [
                RowOfHeight(1, HighRowPt, TestSheets.Text("A1", Sentence, Stretched)),
                PlainRow(2, TestSheets.Text("A2", before)),
                RowOfHeight(3, HighRowPt, TestSheets.Text("A3", Sentence, Stretched)),
            ],
            columns: [ColumnsOfWidth(1, 1, 50.0)]);

        double[][] ends = [.. Pages(sheet, 0, horizontal: alignment).ShouldHaveSingleItem().Ops.OfType<IrTextOp>()
            .GroupBy(static op => op.YBaselinePt)
            .OrderBy(static line => line.Key)
            .Select(static line => line.Select(static op => op.XPt + op.Glyphs.SkipLast(op.Unicode.Length - op.Unicode.TrimEnd().Length).Sum(static glyph => glyph.AdvPt)).ToArray())];

        // Four lines, the text between them, and four lines.
        ends.Length.ShouldBe(9);
        for (int line = 0; line < shortPt.Length; line++)
        {
            (ends[line].Max() - ends[5 + line].Max()).ShouldBe(shortPt[line], 0.15, $"line {line + 1}");
        }
    }

    /// <summary>Whether the page shows letters at a slant: they are drawn as outlines.</summary>
    private static bool Shows(IrPage page) => page.Ops.OfType<IrFillPathOp>().Any();

    private static PrintSettings Printed(bool gridlines, params PageBreak[] columnBreaks) => new(
        FitToPage: null,
        PageSetupRun.EmptyPageSetup,
        new PrintOptions(null, null, Gridlines: gridlines, Headings: null),
        PageMargins: null,
        HeaderFooter: null,
        RowBreaks: [],
        ColumnBreaks: columnBreaks);

    private static IReadOnlyList<IrPage> Pages(
        Sheet sheet, int angle, string? first = null, string? last = null, HorizontalAlignment horizontal = HorizontalAlignment.Justify) =>
        Pages([sheet], angle, first, last, horizontal);

    private static IReadOnlyList<IrPage> Pages(
        IReadOnlyList<Sheet> sheets, int angle, string? first = null, string? last = null, HorizontalAlignment horizontal = HorizontalAlignment.Justify)
    {
        CellAlignment turned = CellAlignment.Default with { TextRotation = angle };
        var thin = new BorderEdge(BorderStyle.Thin, Rgba.Black);
        StyleTable styles = Styles(
            [
                Xf(),
                Xf() with { Alignment = turned },
                Xf(borderId: 1) with { Alignment = turned },
                Xf() with { Alignment = CellAlignment.Default with { Horizontal = horizontal, Vertical = VerticalAlignment.Top, WrapText = true } },
                Xf() with { Alignment = turned with { WrapText = true } },
            ],
            borders: [BorderRecord.None, BorderRecord.None with { Left = thin, Right = thin }]);
        DefinedName[] names = first is null
            ? []
            :
            [
                .. sheets.Select(sheet => new DefinedName(
                    DefinedName.PrintArea,
                    sheet.Index,
                    $"{sheet.Name}!${first}$1:${last}$2",
                    [new NameArea(sheet.Name, NameAreaKind.Rectangle, Range(first + "1", last + "2"))])),
            ];
        using var text = TextStage.Create();
        return new LayoutEngine(Inputs(text, styles)).Layout(
            new WorkbookModel(DateSystem.Date1900, sheets, names, DocProps: null, WorkbookDetections.None),
            LayoutEngineRun.Options,
            new ReportBuilder(LayoutEngineRun.Messages)).Ir.Pages;
    }

    private static LayoutInputs Inputs(TextStage text, StyleTable styles) => new(
        styles,
        LayoutEngineRun.NormalFace,
        LayoutEngineRun.NormalSizePt,
        text.Fonts,
        text.Shaper,
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        LayoutEngineRun.EngineVersion,
        new string('0', 64));
}
