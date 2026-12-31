using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/printed-pages</c>: every sheet has the pages it has in Excel's own PDF export, and every page
/// ends on Excel's printer pixel (FS-03 §3.2, §4, §5.3 and §6).
/// </summary>
public sealed class PrintedPagesFixtureTests
{
    private const string Directory = "spec/fixtures/LAY/printed-pages";

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData("input-wide.xlsx")]
    [InlineData("input-fitted.xlsx")]
    [InlineData("input-titles.xlsx")]
    [InlineData("input-edge.xlsx")]
    [InlineData("input-low.xlsx")]
    [InlineData("input-formula.xlsx")]
    public void Every_sheet_has_Excels_pages_and_every_page_Excels_cells(string workbook)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
        JsonElement excel = answers.RootElement.GetProperty("workbooks").GetProperty(workbook);

        LayoutResult ours = PrintedGridFixtureTests.Lay(File.ReadAllBytes(RepoPaths.File($"{Directory}/{workbook}")));

        int page = 0;
        List<string> wrong = [];
        foreach ((SheetPageMap map, JsonProperty sheet) in ours.PageMaps.Zip(excel.EnumerateObject()))
        {
            map.SheetName.ShouldBe(sheet.Name);
            string[] expected = [.. sheet.Value.EnumerateArray().Select(static edges => string.Join(' ', edges.EnumerateArray().Select(static edge => edge.GetInt32())))];
            string[] printed = [.. ours.Ir.Pages.Skip(page).Take(map.PageCount).Select(Edges)];
            page += map.PageCount;
            if (!printed.SequenceEqual(expected))
            {
                wrong.Add($"{sheet.Name}: Excel [{string.Join("; ", expected)}], ours [{string.Join("; ", printed)}]");
            }
        }

        wrong.ShouldBeEmpty();
        ours.PageMaps.Count.ShouldBe(excel.EnumerateObject().Count());
    }

    /// <summary>The last gridline across and down that stands on the paper, in printer pixels.</summary>
    private static string Edges(IrPage page)
    {
        IrLineOp[] thin = [.. page.Ops.OfType<IrLineOp>().Where(static line => line.WidthPt == LayoutConstants.GridlineWidthPt)];
        return Last(thin.Where(static line => line.X1 == line.X2).Select(static line => line.X1), page.WidthPt)
            + " " + Last(thin.Where(static line => line.Y1 == line.Y2).Select(static line => line.Y1), page.HeightPt);
    }

    private static int Last(IEnumerable<double> points, double paper) =>
        (int)Math.Round(points.Where(point => point <= paper).DefaultIfEmpty().Max() / PrintedGrid.PrinterPixelPt);
}
