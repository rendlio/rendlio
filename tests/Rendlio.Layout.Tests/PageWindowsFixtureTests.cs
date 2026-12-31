using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/page-windows</c>: the fills, the borders and the gridlines a page repeats, ends with and leaves
/// out under a text are those of Excel's own PDF export (FS-03 §7, §9.3 and §12 line 3).
/// </summary>
/// <remarks>
/// Both pages are asked for the colour that is on top, at points along every rectangle of either: what Excel shows there
/// has to be on our page, and what we show on Excel's. <see cref="PrintedGridFixtureTests"/> holds the exact places.
/// </remarks>
public sealed class PageWindowsFixtureTests
{
    private const string Directory = "spec/fixtures/LAY/page-windows";

    /// <summary>How far apart the same colour may stand, in printer pixels of 0.12 pt: less than one line's width.</summary>
    private const int Near = 6;

    private static readonly Lazy<ILookup<string, IrPage>> Ours = new(Lay);

    private static readonly Lazy<ILookup<string, Painted[]>> Excel = new(Read);

    [Theory]
    [InlineData("EndRow")]
    [InlineData("EndColumn")]
    [InlineData("EndArea")]
    [InlineData("StartArea")]
    [InlineData("EndTitleRow")]
    [InlineData("EndTitleColumn")]
    [InlineData("GridColumn")]
    [InlineData("GridRow")]
    [InlineData("Areas")]
    [InlineData("Band")]
    [InlineData("TextOver")]
    [InlineData("TurnedNoBorder")]
    [InlineData("TurnedTitleBare")]
    [InlineData("TurnedTitles")]
    [InlineData("TurnedArea")]
    [InlineData("TurnedSeam")]
    [InlineData("TurnedHiddenColumn")]
    [InlineData("TurnedHiddenRow")]
    [InlineData("SlantBefore")]
    [InlineData("SlantAfter")]
    [InlineData("SlantAfterTall")]
    public void Every_page_shows_the_fills_and_the_lines_that_Excels_shows(string sheet)
    {
        Painted[][] excel = [.. Excel.Value[sheet]];
        Painted[][] ours = [.. Ours.Value[sheet].Select(PaintedOf)];

        ours.Length.ShouldBe(excel.Length);
        for (int page = 0; page < excel.Length; page++)
        {
            Missing(excel[page], ours[page]).ShouldBeEmpty($"{sheet}, page {page + 1}: on Excel's page and not on ours");
            Missing(ours[page], excel[page]).ShouldBeEmpty($"{sheet}, page {page + 1}: on our page and not on Excel's");
        }
    }

    [Fact]
    public void Every_sheet_of_the_workbook_is_asked()
    {
        Ours.Value.Select(static pages => pages.Key).ShouldBe(Excel.Value.Select(static pages => pages.Key));
        Ours.Value.Count.ShouldBe(21);
    }

    /// <summary>One rectangle of a page, in printer pixels, and its colour as <c>RRGGBB</c>.</summary>
    private readonly record struct Painted(double X, double Y, double Width, double Height, string Color)
    {
        internal bool Covers(double x, double y) =>
            X <= x && x < X + Width && Y <= y && y < Y + Height;
    }

    /// <summary>The places where one page shows one of its rectangles and the other has that colour nowhere near.</summary>
    private static List<string> Missing(Painted[] page, Painted[] other)
    {
        List<string> missing = [];
        for (int at = 0; at < page.Length; at++)
        {
            Painted rect = page[at];
            foreach (double y in Points(rect.Y, rect.Height))
            {
                foreach (double x in Points(rect.X, rect.Width))
                {
                    if (!Array.Exists(page[(at + 1)..], later => later.Covers(x, y)) && !Shows(other, rect.Color, x, y))
                    {
                        missing.Add(string.Create(CultureInfo.InvariantCulture, $"{rect.Color} at {x:F0}, {y:F0}"));
                    }
                }
            }
        }

        return missing;
    }

    /// <summary>The middle of a short side, and a point every 40 pixels of a long one, clear of its ends.</summary>
    private static IEnumerable<double> Points(double start, double length)
    {
        if (length <= 4 * Near)
        {
            yield return start + (length / 2.0);
            yield break;
        }

        for (double at = start + (2 * Near); at < start + length - Near; at += 40.0)
        {
            yield return at;
        }
    }

    private static bool Shows(Painted[] page, string color, double x, double y)
    {
        Painted[] close = Array.FindAll(page, rect =>
            rect.X <= x + Near + 1 && rect.X + rect.Width >= x - Near - 1
            && rect.Y <= y + Near + 1 && rect.Y + rect.Height >= y - Near - 1);
        for (int down = -Near; down <= Near; down++)
        {
            for (int across = -Near; across <= Near; across++)
            {
                double px = Math.Floor(x) + across + 0.5;
                double py = Math.Floor(y) + down + 0.5;
                if (Array.FindLast(close, rect => rect.Covers(px, py)).Color == color)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static ILookup<string, Painted[]> Read()
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
        return answers.RootElement.GetProperty("pages").EnumerateArray()
            .Select(static page => (
                Sheet: page.GetProperty("sheet").GetString()!,
                Painted: page.GetProperty("painted").EnumerateArray()
                    .Select(static rect => new Painted(
                        rect[0].GetInt32(), rect[1].GetInt32(), rect[2].GetInt32(), rect[3].GetInt32(), rect[4].GetString()!))
                    .ToArray()))
            .ToLookup(static page => page.Sheet, static page => page.Painted);
    }

    /// <summary>The fills and the lines of a page of ours, without the white one under everything.</summary>
    private static Painted[] PaintedOf(IrPage page) =>
        [.. page.Ops.Skip(1).Select(static op => op switch
        {
            IrFillRectOp fill => At(fill.Rect.X, fill.Rect.Y, fill.Rect.W, fill.Rect.H, fill.Rgba),
            IrLineOp line when line.Y1 == line.Y2 => At(
                Math.Min(line.X1, line.X2), line.Y1 - (line.WidthPt / 2.0), Math.Abs(line.X2 - line.X1), line.WidthPt, line.Rgba),
            IrLineOp line => At(
                line.X1 - (line.WidthPt / 2.0), Math.Min(line.Y1, line.Y2), line.WidthPt, Math.Abs(line.Y2 - line.Y1), line.Rgba),
            _ => default,
        }).Where(static rect => rect.Color is not null)];

    private static Painted At(double x, double y, double width, double height, uint rgba) => new(
        x / PrintedGrid.PrinterPixelPt,
        y / PrintedGrid.PrinterPixelPt,
        width / PrintedGrid.PrinterPixelPt,
        height / PrintedGrid.PrinterPixelPt,
        (rgba >> 8).ToString("X6", CultureInfo.InvariantCulture));

    /// <summary>Lays the workbook out over its own grid font, resolved as a conversion resolves it.</summary>
    private static ILookup<string, IrPage> Lay()
    {
        byte[] container = File.ReadAllBytes(RepoPaths.File($"{Directory}/input.xlsx"));
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, container, text) with
        {
            NormalFace = text.Fonts.Resolve(NormalFont.KeyOf(parse.Styles), ReportLocation.ForSheet("EndRow")),
            NormalSizePt = NormalFont.SizePtOf(parse.Styles),
        };

        LayoutResult result = new LayoutEngine(inputs).Layout(parse.Workbook, LayoutEngineRun.Options, report);
        int at = 0;
        return result.PageMaps
            .SelectMany(map => Enumerable.Range(0, map.PageCount).Select(_ => (map.SheetName, Page: result.Ir.Pages[at++])))
            .ToLookup(static page => page.SheetName, static page => page.Page);
    }
}
