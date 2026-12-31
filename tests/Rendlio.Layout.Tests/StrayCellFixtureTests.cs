using System.Text.Json;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/stray-cell</c>: one stray cell in the last row or column of a sheet, and how many pages Excel
/// prints of it with a print area, without one, and where the area is all rows, all columns or the whole sheet
/// (FS-03 §4.1 and §4.2).
/// </summary>
public sealed class StrayCellFixtureTests
{
    private const string Directory = "spec/fixtures/LAY/stray-cell";

    [Fact]
    public void Every_sheet_has_the_pages_that_Excel_prints_of_it()
    {
        LayoutResult ours = Lay("input.xlsx", new ReportBuilder(LayoutEngineRun.Messages));

        ours.PageMaps.Select(static map => (map.SheetName, map.PageCount)).ShouldBe(Excel("input.xlsx"));
        ours.PageMaps.Count.ShouldBe(8);
    }

    [Theory]
    [InlineData("input-last-row.xlsx", "A1:E1048576")]
    [InlineData("input-one-row-short.xlsx", "A1:E1048575")]
    public void Twenty_thousand_pages_are_refused_with_Excels_own_count_and_the_range_that_asks_for_them(
        string workbook, string range)
    {
        (string sheet, int pages) = Excel(workbook).ShouldHaveSingleItem();
        pages.ShouldBe(20_972);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Lay(workbook, new ReportBuilder(LayoutEngineRun.Messages)));

        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Message.ShouldBe($"W8113: Pagination reached {pages} pages; limit is 10000 (RENDLIO_MAX_PAGES)");
        refusal.Fault.Location.ShouldBe(ReportLocation.ForCell(sheet, range));
    }

    /// <summary>Excel's answer: the pages of each sheet of a workbook, in its order.</summary>
    private static List<(string Sheet, int Pages)> Excel(string workbook)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
        return
        [
            .. answers.RootElement.GetProperty("workbooks").GetProperty(workbook).EnumerateObject()
                .Select(static sheet => (sheet.Name, sheet.Value.GetInt32())),
        ];
    }

    private static LayoutResult Lay(string workbook, ReportBuilder report)
    {
        byte[] container = File.ReadAllBytes(RepoPaths.File($"{Directory}/{workbook}"));
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        using var text = TextStage.Create(report);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, container, text) with
        {
            NormalFace = text.Fonts.Resolve(NormalFont.KeyOf(parse.Styles), ReportLocation.ForSheet("Area")),
            NormalSizePt = NormalFont.SizePtOf(parse.Styles),
        };

        return new LayoutEngine(inputs).Layout(parse.Workbook, LayoutEngineRun.Options, report);
    }
}
