using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/marked-lines</c>: how high a line with raised, lowered or underlined text makes its row, at which
/// width a text is divided (FS-03 §3.2), and where the accounting underline of a cell lies (§8.3), as Excel prints them.
/// </summary>
public sealed class MarkedLinesTests
{
    private const string Directory = "spec/fixtures/LAY/marked-lines";

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData("input-small.xlsx")]
    public void Every_row_is_as_high_as_in_Excel(string workbook)
    {
        JsonElement excel = Excel(workbook);
        LayoutResult ours = Lay(workbook);

        ours.PageMaps.Select(static map => (map.SheetName, map.PageCount)).ShouldBe(
            excel.GetProperty("sheets").EnumerateObject().Select(static sheet => (sheet.Name, sheet.Value.GetInt32())));

        int page = 0;
        foreach (JsonElement expected in excel.GetProperty("pages").EnumerateArray())
        {
            ours.Ir.Pages[page++].Ops.OfType<IrLineOp>()
                .Where(static line => line.WidthPt == LayoutConstants.GridlineWidthPt && line.Y1 == line.Y2)
                .Select(static line => Pixel(line.Y1)).Distinct().Order()
                .ShouldBe(expected.GetProperty("rows").EnumerateArray().Select(static pixel => pixel.GetInt32()), $"{workbook}, page {page}");
        }
    }

    [Fact]
    public void Every_accounting_underline_lies_where_Excel_draws_it_and_no_cell_has_one_more()
    {
        JsonElement excel = Excel("input.xlsx");
        LayoutResult ours = Lay("input.xlsx");

        for (int page = 0; page < excel.GetProperty("sheets").GetProperty("Places").GetInt32(); page++)
        {
            JsonElement expected = excel.GetProperty("pages")[page];
            int[][] lines = Lines(expected);
            int[][] drawn = Drawn(ours, page);

            drawn.Length.ShouldBe(lines.Length);
            foreach ((int[] here, int[] there) in drawn.Zip(lines))
            {
                string where = $"page {page + 1}, the line at {there[1]}";
                here[0].ShouldBeInRange(there[0] - 1, there[0] + 1, where);
                here[2].ShouldBeInRange(there[2] - 1, there[2] + 1, where);
                here[1].ShouldBeInRange(there[1] - 2, there[1] + 2, where);
                (here[3] - here[1]).ShouldBeInRange(there[3] - there[1] - 1, there[3] - there[1] + 1, where);
            }

            int[] baselines = Baselines(expected);
            int[] text = Baselines(ours, page);

            text.Length.ShouldBe(baselines.Length);
            text.Zip(baselines).ShouldAllBe(static pair => Math.Abs(pair.First - pair.Second) <= 2);
        }
    }

    [Fact]
    public void Under_a_statement_every_line_begins_and_ends_where_Excel_draws_it()
    {
        JsonElement expected = Excel("input-statement.xlsx").GetProperty("pages")[0];
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        LayoutResult ours = PrintedGridFixtureTests.Lay(Bytes("input-statement.xlsx"), report);
        ours.Ir.Pages.ShouldHaveSingleItem();
        int[][] lines = Lines(expected);
        int[][] drawn = Drawn(ours, page: 0);

        // The heading that is longer than the two columns it is centred across is cut at their edge yet, and its line begins
        // there (OPEN-73): the report says so, and nothing of the other 69.
        string?[] called = [.. LayoutReport.Seal(report).Features.Where(static entry => entry.Status != FeatureStatus.Rendered).SelectMany(static entry => entry.Locations).Select(static at => at.Ref)];
        called.ShouldBeSubsetOf(["C11"]);

        drawn.Length.ShouldBe(lines.Length);
        List<int[]> left = [.. drawn];
        foreach (int[] there in lines)
        {
            string where = $"the line from {there[0]} to {there[2]} at {there[1]}";
            if (called.Length > 0 && there[1] == HeadingLine)
            {
                continue;
            }

            int[] here = left.Find(box => Math.Abs(box[1] - there[1]) <= 2 && Math.Abs(box[0] - there[0]) <= 2).ShouldNotBeNull(where);
            _ = left.Remove(here);
            here[2].ShouldBeInRange(there[2] - 2, there[2] + 2, where);
            (here[3] - here[1]).ShouldBeInRange(there[3] - there[1] - 1, there[3] - there[1] + 1, where);
            here[4].ShouldBe(there[4], $"the colour of {where}");
        }

        (int X, int Y)[] texts = [.. expected.GetProperty("texts").EnumerateArray().Select(static at => (at[0].GetInt32(), at[1].GetInt32()))];
        (int X, int Y)[] written = [.. ours.Ir.Pages[0].Ops.OfType<IrTextOp>().Select(static op => (Pixel(op.XPt + Blanks(op)), Pixel(op.YBaselinePt)))];
        texts.ShouldAllBe(there => written.Any(here => Math.Abs(here.X - there.X) <= 3 && Math.Abs(here.Y - there.Y) <= 2));
        texts.Count(there => !written.Any(here => Math.Abs(here.X - there.X) <= 3 && Math.Abs(here.Y - there.Y) <= 1)).ShouldBeLessThanOrEqualTo(6);
    }

    [Fact]
    public void An_accounting_underline_has_the_colour_of_the_cells_font()
    {
        IrFillRectOp[] coloured = [.. Lay("input.xlsx").Ir.Pages[0].Ops.OfType<IrFillRectOp>().Where(static op => op.Rgba == 0xC00000FFu)];

        coloured.ShouldHaveSingleItem().Rect.W.ShouldBeGreaterThan(OwnUnderlinePt);
    }

    [Fact]
    public void Nothing_of_it_is_called_approximated_but_a_double_line_under_distributed_lines()
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        _ = PrintedGridFixtureTests.Lay(Bytes("input-small.xlsx"), report);
        _ = PrintedGridFixtureTests.Lay(Bytes("input.xlsx"), report);

        // Excel leaves that line out in a row of this height and draws one in a higher row (OPEN-73).
        FeatureEntry[] other =
        [
            .. LayoutReport.Seal(report).Features.Where(static entry =>
                entry.Status != FeatureStatus.Rendered
                && (entry.Id == Features.F_TXT_Underline || entry.Id == Features.F_LAY_RowAuto || entry.Id == Features.F_TXT_Vertalign)),
        ];
        other.ShouldHaveSingleItem().Id.ShouldBe(Features.F_TXT_Underline);
        other[0].Count.ShouldBe(1);
    }

    /// <summary>The underline of a run of two letters is shorter, and every line of a cell in this fixture is longer.</summary>
    private const double OwnUnderlinePt = 18.0;

    /// <summary>The y of the line under the statement's overlong heading, C11, in Excel's print.</summary>
    private const int HeadingLine = 2313;

    private static int[][] Lines(JsonElement page) =>
        [.. page.GetProperty("lines").EnumerateArray().Select(static box => box.EnumerateArray().Select(static side => side.GetInt32()).ToArray())];

    /// <summary>Every line of a cell on a page as the answers have it: left, top, right, foot, colour.</summary>
    private static int[][] Drawn(LayoutResult ours, int page) =>
    [
        .. ours.Ir.Pages[page].Ops.OfType<IrFillRectOp>()
            .Where(static op => op.Rect.W > OwnUnderlinePt && op.Rect.H < 2.0)
            .Select(static op => (int[])[Pixel(op.Rect.X), Pixel(op.Rect.Y), Pixel(op.Rect.X + op.Rect.W), Pixel(op.Rect.Y + op.Rect.H), (int)(op.Rgba >> 8)])
            .OrderBy(static box => box[1]),
    ];

    private static int[] Baselines(JsonElement page) =>
        [.. page.GetProperty("baselines").EnumerateArray().Select(static pixel => pixel.GetInt32())];

    private static int[] Baselines(LayoutResult ours, int page) =>
        [.. ours.Ir.Pages[page].Ops.OfType<IrTextOp>().Select(static op => Pixel(op.YBaselinePt)).Distinct().Order()];

    /// <summary>How far into a text its first letter stands: a letter of these is one glyph.</summary>
    private static double Blanks(IrTextOp op) =>
        op.Glyphs.Take(op.Unicode.Length - op.Unicode.TrimStart().Length).Sum(static glyph => glyph.AdvPt);

    private static LayoutResult Lay(string workbook) => PrintedGridFixtureTests.Lay(Bytes(workbook));

    private static byte[] Bytes(string workbook) => File.ReadAllBytes(RepoPaths.File($"{Directory}/{workbook}"));

    private static JsonElement Excel(string workbook)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
        return answers.RootElement.GetProperty("workbooks").GetProperty(workbook).Clone();
    }

    private static int Pixel(double pt) => (int)Math.Round(pt / PrintedGrid.PrinterPixelPt);
}
