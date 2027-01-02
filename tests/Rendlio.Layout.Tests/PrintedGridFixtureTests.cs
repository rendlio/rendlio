using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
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
    public void Every_edge_stands_on_Excels_pixel(string workbook) => EveryEdgeStandsOnExcelsPixel(Directory, workbook, out _);

    /// <summary>Holds the pages and the gridlines of a workbook against the answers beside it.</summary>
    /// <param name="directory">The fixture, with Excel's answers in <c>excel.json</c>.</param>
    /// <param name="workbook">The file's name.</param>
    /// <param name="excel">What Excel said of it.</param>
    /// <returns>Our pages.</returns>
    internal static LayoutResult EveryEdgeStandsOnExcelsPixel(string directory, string workbook, out JsonElement excel)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{directory}/excel.json")));
        excel = answers.RootElement.GetProperty("workbooks").GetProperty(workbook).Clone();

        LayoutResult ours = Lay(File.ReadAllBytes(RepoPaths.File($"{directory}/{workbook}")));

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

            // Without the ones that a text runs over in every row of the page: Excel leaves them out.
            Edges(thin.Where(static line => line.X1 == line.X2).Select(static line => line.X1))
                .ShouldBe(Pixels(expected, "columns"), where);

            // The heavier outline: four strokes on the outermost edges, closed at the corners.
            IrLineOp[] outline = [.. lines.Where(static line => line.WidthPt == LayoutConstants.BlockOutlineWidthPt)];
            outline.Length.ShouldBe(4, where);
            (Pixel(outline[0].X1), Pixel(outline[2].Y1)).ShouldBe(
                (Pixels(expected, "outline")[0], Pixels(expected, "outline")[1]), where);
        }

        page.ShouldBe(ours.Ir.Pages.Count);
        return ours;
    }

    /// <summary>Lays a workbook out over its own grid font, resolved as a conversion resolves it.</summary>
    /// <param name="container">The workbook.</param>
    /// <param name="into">Where to report, for a test that reads it.</param>
    /// <param name="change">What to change in the first sheet before it is laid out.</param>
    internal static LayoutResult Lay(byte[] container, ReportBuilder? into = null, Func<Sheet, Sheet>? change = null)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        ReportBuilder report = into ?? new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, container, text) with
        {
            NormalFace = text.Fonts.Resolve(NormalFont.KeyOf(parse.Styles), ReportLocation.ForSheet("Columns")),
            NormalSizePt = NormalFont.SizePtOf(parse.Styles),
        };

        WorkbookModel workbook = Intake(container);
        if (change is not null)
        {
            workbook = workbook with { Sheets = [change(workbook.Sheets[0]), .. workbook.Sheets.Skip(1)] };
        }

        return new LayoutEngine(inputs).Layout(workbook, LayoutEngineRun.Options, report);
    }

    /// <summary>The workbook as the engine reads it, with the print areas that are formulas worked out.</summary>
    private static WorkbookModel Intake(byte[] container)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);
        return WorkbookIntakeReader.ReadWithoutReport(package, governor).Workbook;
    }

    private static int[] Edges(IEnumerable<double> points) => [.. points.Select(Pixel).Distinct().Order()];

    private static int Pixel(double pt) => (int)Math.Round(pt / PrintedGrid.PrinterPixelPt);

    private static int[] Pixels(JsonElement page, string name) =>
        [.. page.GetProperty(name).EnumerateArray().Select(static pixel => pixel.GetInt32())];
}
