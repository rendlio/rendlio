using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/printed-grid</c>: every column and row edge of every page stands on the printer pixel it
/// stands on in Excel's own PDF export (FS-03 §2, §3, §6.3, §6.5 and §7).
/// </summary>
public sealed class PrintedGridFixtureTests
{
    private const string Directory = "spec/fixtures/LAY/printed-grid";

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData("input-arial-10.xlsx")]
    [InlineData("input-arial-11.xlsx")]
    [InlineData("input-aptos-11.xlsx")]
    [InlineData("input-times-new-roman-12.xlsx")]
    public void Every_edge_stands_on_Excels_pixel(string workbook)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
        JsonElement excel = answers.RootElement.GetProperty("workbooks").GetProperty(workbook);

        LayoutResult ours = Lay(File.ReadAllBytes(RepoPaths.File($"{Directory}/{workbook}")));

        ours.PageMaps.Select(static map => (map.SheetName, map.PageCount)).ShouldBe(
            excel.GetProperty("sheets").EnumerateObject().Select(static sheet => (sheet.Name, sheet.Value.GetInt32())));

        int page = 0;
        foreach (JsonElement expected in excel.GetProperty("pages").EnumerateArray())
        {
            string where = $"{workbook}, page {page + 1}";
            IrLineOp[] lines = [.. ours.Ir.Pages[page++].Ops.OfType<IrLineOp>()];
            IrLineOp[] thin = [.. lines.Where(static line => line.WidthPt == LayoutConstants.GridlineWidthPt)];

            Edges(thin.Where(static line => line.Y1 == line.Y2).Select(static line => line.Y1))
                .ShouldBe(Pixels(expected, "rows"), where);

            // Where text runs over a vertical line Excel leaves it out and this engine does not.
            int[] columns = Edges(thin.Where(static line => line.X1 == line.X2).Select(static line => line.X1));
            int[] drawn = Pixels(expected, "columns");
            drawn.Except(columns).ShouldBeEmpty(where);
            (columns[0], columns[^1]).ShouldBe((drawn[0], drawn[^1]), where);

            // The heavier outline: four strokes on the outermost edges, closed at the corners.
            IrLineOp[] outline = [.. lines.Where(static line => line.WidthPt == LayoutConstants.BlockOutlineWidthPt)];
            outline.Length.ShouldBe(4, where);
            (Pixel(outline[0].X1), Pixel(outline[2].Y1)).ShouldBe(
                (Pixels(expected, "outline")[0], Pixels(expected, "outline")[1]), where);
        }

        page.ShouldBe(ours.Ir.Pages.Count);
    }

    /// <summary>Lays a workbook out over its own grid font, resolved as a conversion resolves it.</summary>
    private static LayoutResult Lay(byte[] container)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, container, text) with
        {
            NormalFace = text.Fonts.Resolve(NormalFont.KeyOf(parse.Styles), ReportLocation.ForSheet("Columns")),
            NormalSizePt = NormalFont.SizePtOf(parse.Styles),
        };

        return new LayoutEngine(inputs).Layout(parse.Workbook, LayoutEngineRun.Options, report);
    }

    private static int[] Edges(IEnumerable<double> points) => [.. points.Select(Pixel).Distinct().Order()];

    private static int Pixel(double pt) => (int)Math.Round(pt / PrintedGrid.PrinterPixelPt);

    private static int[] Pixels(JsonElement page, string name) =>
        [.. page.GetProperty(name).EnumerateArray().Select(static pixel => pixel.GetInt32())];
}
