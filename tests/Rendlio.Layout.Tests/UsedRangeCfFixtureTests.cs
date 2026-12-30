using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/used-range-cf</c> — FS-03 §4.2 over one committed workbook: what a
/// conditional-formatting rule paints on an empty cell does not move the end of the printed block.
/// </summary>
/// <remarks>
/// Parsed and not declared: the fixture is driven through the real FS-01 front (<see cref="CfRun"/>),
/// because its subject is a <c>conditionalFormatting</c> block and a <c>dxfs</c> table.
/// </remarks>
public sealed class UsedRangeCfFixtureTests
{
    [Fact]
    public void A_rule_that_fills_an_empty_cell_does_not_have_it_printed()
    {
        CfRunResult run = CfRun.Of(LayoutFixtures.UsedRangeCf);

        // The rule does match and does claim the fill: it is the cell that does not count.
        run.ClaimedBy("E6").ShouldBe([(CfFacet.Fill, 1), (CfFacet.FillPattern, 1), (CfFacet.FillPatternColor, 1)]);
        run.ClaimedBy("G8").ShouldBe([(CfFacet.FontBold, 2)]);

        ReportBuilder report = LayoutReport.Builder();
        SheetPrintRegions regions = PrintRegions.For(run.Sheet, [], run.Styles, NoDrawingFacets.Instance, report);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldHaveSingleItem().ShouldBe(LayoutFixtures.UsedRangeCfExpected);

        LayoutReport.Seal(report)
            .Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered)
            .ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForCell(LayoutFixtures.CfUsedSheetName, "A1:C3")]);
    }
}
