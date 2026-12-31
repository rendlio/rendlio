using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/oversize-column</c> — FS-03 §6.3 step 4 and §6.6 over one committed workbook:
/// a column of 859.44 pt on A4 portrait gets a strip of its own, prints as wide as the page, and is named once in
/// the report although it is on two pages.
/// </summary>
public sealed class OversizeColumnFixtureTests
{
    private const string Fixture = PaginationFixtures.OversizeColumn;

    [Fact]
    public void The_wide_column_gets_a_strip_of_its_own_between_two_narrow_ones()
    {
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Wide").Areas.ShouldHaveSingleItem();

        area.Area.ShouldBe(TestSheets.Range("A1", "C100"));
        area.Grid.Cols.Single(static column => column.Index == 2).WidthPt.ShouldBe(PaginationFixtures.WidestColumnPt, 1e-9);
        (PaginationFixtures.OversizeWidthPt > PaginationFixtures.PrintableWidthPt).ShouldBeTrue();
        area.ColStrips.ShouldBe([new PageBand(1, 1), new PageBand(2, 2), new PageBand(3, 3)]);
        area.RowBands.ShouldBe([new PageBand(1, 50), new PageBand(51, 100)]);
    }

    [Fact]
    public void The_column_is_on_two_pages_and_W3003_is_raised_once()
    {
        // §6.6: "the warning (W3003/W3004) is emitted once per column/row, not per page".
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        AreaPages area = LayoutEngineRun.Paginate(run.Parse, "Wide").Areas[0];
        area.Pages.Count(static page => page.Slice.C1 == 2).ShouldBe(2);
        area.Pages.Count.ShouldBe(6);

        ReportWarning warning = run.WarningsBeyondMetricSubstitution.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LayoutWarnings.ColumnExceedsPrintableWidth);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Column B (859.44 pt) is wider than the page; what does not fit on its page is not printed (matches Excel)");
        warning.Location.ShouldBe(ReportLocation.ForCell("Wide", "B1:B100"));
    }

    [Fact]
    public void Excel_prints_the_column_the_same_way_and_so_nothing_is_approximated()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Report.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_LAY_Pagination && entry.Status == FeatureStatus.Approximated);
        run.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).Locations
            .ShouldBe([ReportLocation.ForCell("Wide", "A1:D100")]);
        run.Report.Result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_column_prints_exactly_as_wide_as_the_page()
    {
        // §6.6: the block is the printable width, from the one margin to the other, whatever the file states.
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Wide").Areas[0];

        foreach (PagePlacement page in area.Pages.Where(static page => page.Slice.C1 == 2))
        {
            page.BlockWidthPt.ShouldBe(PaginationFixtures.WidestColumnPt, 1e-9);
            page.OriginXPt.ShouldBe(50.4 + OnPaper.InsetPt);
        }
    }

    [Fact]
    public void Six_pages_come_out_strip_by_strip()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.ShouldHaveSingleItem().ShouldBe(new SheetPageMap(0, "Wide", Printed: true, PageCount: 6));
        run.Result.Ir.Pages.Count.ShouldBe(6);

        AreaPages area = LayoutEngineRun.Paginate(run.Parse, "Wide").Areas[0];
        area.Pages.Select(static page => (page.Slice.ColStrip, page.Slice.RowBand))
            .ShouldBe([(0, 0), (0, 1), (1, 0), (1, 1), (2, 0), (2, 1)]);
    }
}
