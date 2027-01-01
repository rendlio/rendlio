using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8 for all alignments a cell can state, across and down, level, turned and stacked, each of them with each other.
/// </summary>
/// <remarks>
/// Where the letters stand is held by the tests of each rule. These hold what is true of every one of them: where there is
/// room no letter is missing and none leaves its cell, and a cell without room, or without anything to show, still makes a page
/// that can be drawn.
/// </remarks>
public sealed class EveryAlignmentTests
{
    private const double RoomPt = 300.0;

    private const string Hebrew = "שלום לכל האורחים";

    private const string Japanese = "数量 合計";

    private const string Feeds = "Quantity\nordered in May";

    private static readonly HorizontalAlignment[] Horizontals = Enum.GetValues<HorizontalAlignment>();

    private static readonly VerticalAlignment[] Verticals = Enum.GetValues<VerticalAlignment>();

    /// <summary>A cell of 300 points either way, which has room for each of the texts in every direction.</summary>
    /// <param name="rotation">The angle the cell states.</param>
    /// <remarks>
    /// A line feed is asked only where it divides the text: without that Excel too prints what follows it beyond the cell, at a
    /// right angle and under stacked letters.
    /// </remarks>
    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(89)]
    [InlineData(90)]
    [InlineData(135)]
    [InlineData(179)]
    [InlineData(180)]
    [InlineData(CellAlignment.StackedRotation)]
    public void Where_there_is_room_no_letter_is_missing_and_none_leaves_its_cell(int rotation)
    {
        List<CellAlignment> alignments =
        [
            .. from horizontal in Horizontals
               from vertical in Verticals
               from way in Enumerable.Range(0, 4)
               select CellAlignment.Default with
               {
                   TextRotation = rotation,
                   Horizontal = horizontal,
                   Vertical = vertical,
                   WrapText = way % 2 == 1,
                   Indent = way / 2 * 2,
               },
        ];
        StyleTable styles = Styles([.. alignments.Select(static alignment => Xf() with { Alignment = alignment })]);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var stage = TextStage.Create(report);
        var pass = new CellContentLayout(
            stage.Shaper,
            new CellFonts(styles, stage.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
            new CellDisplayFormatter(styles, CultureSpec.EnUs, DateSystem.Date1900, report),
            styles,
            report);

        string[] texts = ["Quantity ordered", Feeds, Hebrew, Japanese, "  two  blanks  "];
        List<string> wrong = [];
        foreach (string text in texts)
        {
            // How many letters there are, or pieces of their outlines, is the same in every alignment.
            int letters = Letters(Lay(text, CellAlignment.Default with { TextRotation = rotation, WrapText = true }));
            letters.ShouldBeGreaterThan(0);
            foreach (CellAlignment alignment in alignments)
            {
                bool repeated = alignment.Horizontal == HorizontalAlignment.Fill;
                if (text == Feeds && (repeated || !alignment.WrapText))
                {
                    continue;
                }

                CellContent content = Lay(text, alignment);
                int drawn = Letters(content);
                if (drawn == 0 || (repeated ? drawn % letters : drawn - letters) != 0 || content.Clip is not null || !IsInside(content))
                {
                    wrong.Add($"'{text}', {alignment}: {drawn} of {letters}");
                }
            }
        }

        wrong.ShouldBeEmpty();

        CellContent Lay(string text, CellAlignment alignment)
        {
            Cell cell = TestSheets.Text("A1", text);
            Sheet sheet = Of([PlainRow(1, cell)]);
            return pass.Layout(new CellSite(
                sheet,
                sheet.Rows[0],
                cell,
                Xf() with { Alignment = alignment },
                RoomPt,
                RoomPt,
                FirstColumn: 1,
                LastColumn: 1,
                new SheetGrid(
                    [new ColMetric(1, RoomPt, Hidden: false)],
                    [new RowMetric(1, RoomPt, Hidden: false, AutoGrown: false)],
                    DefaultColWidthPt: RoomPt,
                    RoomPt,
                    MdwPx: 7),
                MergeIndex.Empty,
                ErrorDisplay.Displayed)).ShouldNotBeNull();
        }
    }

    /// <summary>
    /// A sheet of 1,270 cells of all alignments, angles and kinds of values, in rows of 1 to 409 points and columns of next to
    /// nothing to 30 characters, with borders, merged ranges, hidden rows and columns, and titles on every page.
    /// </summary>
    [Fact]
    public void Every_alignment_at_every_angle_makes_pages_and_the_same_ones_in_another_culture()
    {
        byte[] english = Pages("en-US");

        // One that writes 1234,5, dates with points and another i.
        Pages("tr-TR").SequenceEqual(english).ShouldBeTrue("tr-TR");
    }

    private static byte[] Pages(string culture)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            using var stage = TextStage.Create();
            (Sheet sheet, StyleTable styles) = Everything();
            DocumentIr ir = new LayoutEngine(new LayoutInputs(
                styles,
                LayoutEngineRun.NormalFace,
                LayoutEngineRun.NormalSizePt,
                stage.Fonts,
                stage.Shaper,
                ResourceLimits.Defaults,
                CfReferenceDate.DeterministicReferenceDate,
                LayoutEngineRun.EngineVersion,
                new string('0', 64))).Layout(
                    new WorkbookModel(DateSystem.Date1900, [sheet], [Titles], DocProps: null, WorkbookDetections.None),
                    LayoutEngineRun.Options,
                    new ReportBuilder(LayoutEngineRun.Messages)).Ir;

            ir.Pages.Count.ShouldBeGreaterThan(1);
            foreach (IrPage page in ir.Pages)
            {
                // Each clip that is opened is closed again, and none before it was opened.
                int open = 0;
                foreach (IrOp op in page.Ops)
                {
                    open += op is IrSaveOp ? 1 : op is IrRestoreOp ? -1 : 0;
                    open.ShouldBeGreaterThanOrEqualTo(0);
                }

                open.ShouldBe(0);
            }

            // A number that is not finite cannot be written.
            return IrJson.WriteUtf8(ir);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static DefinedName Titles => new(
        DefinedName.PrintTitles,
        0,
        "Sheet1!$A:$A,Sheet1!$1:$1",
        [
            new NameArea("Sheet1", NameAreaKind.ColumnRange, Range("A1", "A1048576")),
            new NameArea("Sheet1", NameAreaKind.RowRange, Range("A1", "XFD1")),
        ]);

    private static (Sheet Sheet, StyleTable Styles) Everything()
    {
        const int Columns = 23;
        const int Rows = 60;
        int[] angles = [0, 1, 45, 89, 90, 91, 135, 179, 180, CellAlignment.StackedRotation];
        int[] codes = [0, 0, 14, 44, 200, 9];
        double[] heights = [20.0, 0.75, 60.0, 15.0, 120.0, 3.0, 409.5];
        double[] widths = [2.0, 9.0, 0.1, 30.0, 4.0];
        ModelValue[] values =
        [
            Text(Feeds),
            new ModelValue.Number(-1234567.891),
            Text(string.Empty),
            new ModelValue.Boolean(true),
            Text("\n"),
            new ModelValue.Error(CellError.NA),
            Text("   "),
            Text(Hebrew),
            ModelValue.Blank.Instance,
            Text(Japanese),
            Text("\U0001F469‍\U0001F469‍\U0001F467 é \t x-y-z"),
        ];

        List<CellFormat> formats = [Xf()];
        formats.AddRange(
            from horizontal in Horizontals
            from vertical in Verticals
            from angle in angles
            from way in Enumerable.Range(0, 3)
            select Xf(borderId: (angle + way) % 2, numberFormatId: codes[(angle + (int)horizontal + way) % codes.Length]) with
            {
                Alignment = CellAlignment.Default with
                {
                    TextRotation = angle,
                    Horizontal = horizontal,
                    Vertical = vertical,
                    WrapText = way == 1,
                    ShrinkToFit = way == 2,
                    Indent = (angle + way) % 4,
                },
            });

        // A step that has no divisor in common with their number: each format comes once before one comes again.
        IEnumerable<Row> rows = Enumerable.Range(1, Rows).Select(row =>
        {
            Cell[] cells =
            [
                .. from column in Enumerable.Range(1, Columns)
                   let at = ((row - 1) * Columns) + column
                   where at % 13 != 0
                   select new Cell(new CellRef(row, column), values[at % values.Length], 1 + (at * 31 % (formats.Count - 1)), Formula: null),
            ];
            return row % 11 == 10 ? HiddenRow(row, cells)
                : row % 5 == 4 ? PlainRow(row, cells)
                : RowOfHeight(row, heights[row % heights.Length], cells);
        });
        var edge = new BorderEdge(BorderStyle.Double, Rgba.Black);
        Sheet sheet = Of(
            [.. rows],
            merges: [Range("C5", "E7"), Range("H20", "H24"), Range("B30", "W30")],
            columns:
            [
                .. Enumerable.Range(1, Columns).Select(column =>
                    column == 6 ? HiddenColumns(6, 6) : ColumnsOfWidth(column, column, widths[column % widths.Length])),
            ]) with
        {
            Print = new PrintSettings(
                FitToPage: null,
                PageSetupRun.EmptyPageSetup with { Scale = 55 },
                new PrintOptions(null, null, Gridlines: true, Headings: null),
                PageMargins: null,
                HeaderFooter: null,
                RowBreaks: [],
                ColumnBreaks: []),
        };
        return (sheet, Styles(
            formats,
            borders: [BorderRecord.None, BorderRecord.None with { Left = edge, Right = edge, Top = edge, Bottom = edge }],
            numberFormats: new Dictionary<int, string> { [200] = "_(* #,##0.00_);_(* \\(#,##0.00\\);_(* \"-\"??_);_(@_)" }));

        static ModelValue Text(string text) => new ModelValue.Text(RichText.Plain(text));
    }

    // The letters of a level or a stacked text, or the pieces of the outlines of a turned one.
    private static int Letters(CellContent content) =>
        content.Ops.OfType<IrTextOp>().Sum(static op => op.Unicode.Count(static unit => !char.IsWhiteSpace(unit)))
            + content.Ops.OfType<IrFillPathOp>().Sum(static op => op.Path.Count(static segment => segment.Cmd == 'M'));

    private static bool IsInside(CellContent content)
    {
        if (content.Ink is IrRect ink)
        {
            return ink.X >= 0.0 && ink.Y >= 0.0 && ink.X + ink.W <= RoomPt && ink.Y + ink.H <= RoomPt;
        }

        // The blanks a line ends in hang over its edge.
        return content.Ops.OfType<IrTextOp>().All(static op => op.XPt >= 0.0
            && op.XPt + op.Glyphs.Take(op.Unicode.TrimEnd().Length).Sum(static glyph => glyph.AdvPt) <= RoomPt
            && op.YBaselinePt - (0.5 * op.SizePt) >= 0.0
            && op.YBaselinePt <= RoomPt);
    }
}
