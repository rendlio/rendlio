using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/oversize-column</c> — FS-03 §6.3 step 4 and §6.6 over one committed workbook:
/// an 800.25 pt column on A4 portrait gets a strip of its own, is clipped, and is warned about once
/// although it appears on three pages.
/// </summary>
public sealed class OversizeColumnFixtureTests
{
    private const string Fixture = PaginationFixtures.OversizeColumn;

    [Fact]
    public void The_wide_column_gets_a_strip_of_its_own_between_two_narrow_ones()
    {
        // The fixture table's row: "800-pt column on A4 portrait → own strip + W3003, clipped".
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Wide").Areas.ShouldHaveSingleItem();

        area.Area.ShouldBe(TestSheets.Range("A1", "C100"));
        area.Grid.Cols.Single(static column => column.Index == 2).WidthPt.ShouldBe(PaginationFixtures.OversizeWidthPt);
        (PaginationFixtures.OversizeWidthPt > PaginationFixtures.PrintableWidthPt).ShouldBeTrue();
        area.ColStrips.ShouldBe([new PageBand(1, 1), new PageBand(2, 2), new PageBand(3, 3)]);
        area.RowBands.ShouldBe([new PageBand(1, 48), new PageBand(49, 96), new PageBand(97, 100)]);
    }

    [Fact]
    public void The_column_is_on_three_pages_and_W3003_is_raised_once()
    {
        // §6.6: "the warning (W3003/W3004) is emitted once per column/row, not per page".
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        AreaPages area = LayoutEngineRun.Paginate(run.Parse, "Wide").Areas[0];
        area.Pages.Count(static page => page.Slice.C1 == 2).ShouldBe(3);
        area.Pages.Count.ShouldBe(9);

        ReportWarning warning = run.WarningsBeyondMetricSubstitution.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LayoutWarnings.ColumnExceedsPrintableWidth);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Column B (800.25 pt) exceeds printable width; clipped");
        warning.Location.ShouldBe(ReportLocation.ForCell("Wide", "B1:B100"));
    }

    [Fact]
    public void The_clip_is_reported_as_an_approximation_once_and_the_pagination_itself_as_rendered()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        FeatureEntry approximated = run.Feature(Features.F_LAY_Pagination, FeatureStatus.Approximated);
        approximated.Count.ShouldBe(1);
        approximated.Detail.ShouldBe(SheetPaginator.ColumnClippedDetail);
        approximated.Locations.ShouldBe([ReportLocation.ForCell("Wide", "B1:B100")]);

        run.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).Locations
            .ShouldBe([ReportLocation.ForCell("Wide", "A1:C100")]);
        run.Report.Result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void The_oversized_strips_block_is_anchored_at_the_margin_and_wider_than_the_body()
    {
        // §6.6: clipped at the page edge — the block starts at the left margin and the body clip
        // (§12's clipRect) is what cuts it; §6.5 has nothing to center here (FS-03 OPEN-27).
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Wide").Areas[0];

        foreach (PagePlacement page in area.Pages.Where(static page => page.Slice.C1 == 2))
        {
            page.BlockWidthPt.ShouldBe(PaginationFixtures.OversizeWidthPt);
            page.OriginXPt.ShouldBe(50.4);
        }
    }

    [Fact]
    public void Nine_pages_come_out_strip_by_strip()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.ShouldHaveSingleItem().ShouldBe(new SheetPageMap(0, "Wide", Printed: true, PageCount: 9));
        run.Result.Ir.Pages.Count.ShouldBe(9);

        AreaPages area = LayoutEngineRun.Paginate(run.Parse, "Wide").Areas[0];
        area.Pages.Select(static page => (page.Slice.ColStrip, page.Slice.RowBand))
            .ShouldBe([(0, 0), (0, 1), (0, 2), (1, 0), (1, 1), (1, 2), (2, 0), (2, 1), (2, 2)]);
    }
}
