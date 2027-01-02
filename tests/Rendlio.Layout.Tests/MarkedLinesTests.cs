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
            int[][] lines = [.. expected.GetProperty("lines").EnumerateArray().Select(static box => box.EnumerateArray().Select(static side => side.GetInt32()).ToArray())];
            int[][] drawn =
            [
                .. ours.Ir.Pages[page].Ops.OfType<IrFillRectOp>()
                    .Where(static op => op.Rect.W > OwnUnderlinePt && op.Rect.H < 2.0)
                    .Select(static op => (int[])[Pixel(op.Rect.X), Pixel(op.Rect.Y), Pixel(op.Rect.X + op.Rect.W), Pixel(op.Rect.Y + op.Rect.H)])
                    .OrderBy(static box => box[1]),
            ];

            drawn.Length.ShouldBe(lines.Length);
            foreach ((int[] here, int[] there) in drawn.Zip(lines))
            {
                string where = $"page {page + 1}, the line at {there[1]}";
                here[0].ShouldBeInRange(there[0] - 1, there[0] + 1, where);
                here[2].ShouldBeInRange(there[2] - 1, there[2] + 1, where);
                here[1].ShouldBeInRange(there[1] - 2, there[1] + 2, where);
                (here[3] - here[1]).ShouldBeInRange(there[3] - there[1] - 1, there[3] - there[1] + 1, where);
            }

            int[] baselines = [.. expected.GetProperty("baselines").EnumerateArray().Select(static pixel => pixel.GetInt32())];
            int[] text = [.. ours.Ir.Pages[page].Ops.OfType<IrTextOp>().Select(static op => Pixel(op.YBaselinePt)).Distinct().Order()];

            text.Length.ShouldBe(baselines.Length);
            text.Zip(baselines).ShouldAllBe(static pair => Math.Abs(pair.First - pair.Second) <= 4);
        }
    }

    [Fact]
    public void An_accounting_underline_has_the_colour_of_the_cells_font()
    {
        IrFillRectOp[] coloured = [.. Lay("input.xlsx").Ir.Pages[0].Ops.OfType<IrFillRectOp>().Where(static op => op.Rgba == 0xC00000FFu)];

        coloured.ShouldHaveSingleItem().Rect.W.ShouldBeGreaterThan(OwnUnderlinePt);
    }

    [Fact]
    public void Nothing_of_it_is_called_approximated()
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        _ = PrintedGridFixtureTests.Lay(Bytes("input-small.xlsx"), report);
        _ = PrintedGridFixtureTests.Lay(Bytes("input.xlsx"), report);

        FeatureEntry[] other =
        [
            .. LayoutReport.Seal(report).Features.Where(static entry =>
                entry.Status != FeatureStatus.Rendered
                && (entry.Id == Features.F_TXT_Underline || entry.Id == Features.F_LAY_RowAuto || entry.Id == Features.F_TXT_Vertalign)),
        ];
        other.ShouldBeEmpty();
    }

    /// <summary>The underline of a run of two letters is shorter, and every line of a cell in this fixture is longer.</summary>
    private const double OwnUnderlinePt = 18.0;

    private static LayoutResult Lay(string workbook) => PrintedGridFixtureTests.Lay(Bytes(workbook));

    private static byte[] Bytes(string workbook) => File.ReadAllBytes(RepoPaths.File($"{Directory}/{workbook}"));

    private static JsonElement Excel(string workbook)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
        return answers.RootElement.GetProperty("workbooks").GetProperty(workbook).Clone();
    }

    private static int Pixel(double pt) => (int)Math.Round(pt / PrintedGrid.PrinterPixelPt);
}
