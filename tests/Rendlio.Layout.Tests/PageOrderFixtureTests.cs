using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/page-order</c> — FS-03 §6.4 over one committed workbook: the same 2 × 2 grid
/// on two sheets, emitted down-then-over on one and over-then-down on the other.
/// </summary>
public sealed class PageOrderFixtureTests
{
    private const string Fixture = PaginationFixtures.PageOrder;

    [Fact]
    public void Both_sheets_cut_the_same_two_strips_and_two_bands()
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(Fixture);

        foreach (string sheet in (string[])["DownThenOver", "OverThenDown"])
        {
            AreaPages area = LayoutEngineRun.Paginate(parse, sheet).Areas.ShouldHaveSingleItem();
            area.ColStrips.ShouldBe([new PageBand(1, 4), new PageBand(5, 8)], sheet);
            area.RowBands.ShouldBe([new PageBand(1, 48), new PageBand(49, 60)], sheet);
        }
    }

    [Fact]
    public void The_default_order_walks_the_first_strip_top_to_bottom_before_the_second()
    {
        // §6.4: "downThenOver: for j in colStrips: for i in rowBands: emit(i,j)".
        SheetPages pages = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "DownThenOver");

        pages.Setup!.Order.ShouldBe(PageOrder.DownThenOver);
        pages.Pages.Select(static page => (page.Slice.RowBand, page.Slice.ColStrip)).ShouldBe([(0, 0), (1, 0), (0, 1), (1, 1)]);
    }

    [Fact]
    public void Over_then_down_walks_the_first_band_left_to_right_before_the_second()
    {
        // §6.4: "overThenDown: for i in rowBands: for j in colStrips: emit(i,j)".
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(Fixture);
        SheetPages pages = LayoutEngineRun.Paginate(parse, "OverThenDown");

        parse.Workbook.Sheets[1].Print!.PageSetup!.PageOrder.ShouldBe("overThenDown");
        pages.Setup!.Order.ShouldBe(PageOrder.OverThenDown);
        pages.Pages.Select(static page => (page.Slice.RowBand, page.Slice.ColStrip)).ShouldBe([(0, 0), (0, 1), (1, 0), (1, 1)]);
    }

    [Fact]
    public void The_two_sequences_are_the_same_four_slices_in_a_different_order()
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(Fixture);

        IEnumerable<(int, int, int, int)> down = LayoutEngineRun.Paginate(parse, "DownThenOver").Pages
            .Select(static page => (page.Slice.R1, page.Slice.R2, page.Slice.C1, page.Slice.C2));
        IEnumerable<(int, int, int, int)> over = LayoutEngineRun.Paginate(parse, "OverThenDown").Pages
            .Select(static page => (page.Slice.R1, page.Slice.R2, page.Slice.C1, page.Slice.C2));

        down.Order().ShouldBe(over.Order());
        down.ShouldNotBe(over);
    }

    [Fact]
    public void The_engine_emits_eight_pages_four_per_sheet_and_records_the_order_once_per_sheet()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.ShouldBe(
        [
            new SheetPageMap(0, "DownThenOver", Printed: true, PageCount: 4),
            new SheetPageMap(1, "OverThenDown", Printed: true, PageCount: 4),
        ]);
        run.Result.Ir.Pages.Count.ShouldBe(8);
        run.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered).Locations
            .ShouldBe([ReportLocation.ForSheet("DownThenOver"), ReportLocation.ForSheet("OverThenDown")]);
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }
}
