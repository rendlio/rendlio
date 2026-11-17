using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/pagination-basic</c> — FS-03 §6.3 over one committed workbook: the strip
/// closes before the column that would overflow it, and a hidden column inside the strip adds nothing.
/// </summary>
public sealed class PaginationBasicFixtureTests
{
    private const string Fixture = PaginationFixtures.PaginationBasic;

    [Fact]
    public void The_break_falls_before_the_overflowing_column()
    {
        // The fixture table's row: "break falls before overflowing column". A–E is 435 pt and F would
        // make it 543.75 against a 494.48 pt body, so the strip closes before F, never splitting it.
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Strips").Areas.ShouldHaveSingleItem();

        area.ColStrips.ShouldBe([new PageBand(1, 5), new PageBand(6, 7)]);
        area.RowBands.ShouldBe([new PageBand(1, 30)]);
        area.Columns.Extent(new PageBand(1, 5)).ShouldBe(435.0, tolerance: 1e-9);
        area.Columns.Extent(new PageBand(1, 6)).ShouldBe(543.75, tolerance: 1e-9);
        (435.0 <= PaginationFixtures.PrintableWidthPt).ShouldBeTrue();
        (543.75 > PaginationFixtures.PrintableWidthPt).ShouldBeTrue();
    }

    [Fact]
    public void The_hidden_column_is_inside_the_first_strip_at_zero_width()
    {
        // "hidden cols contribute 0": D is hidden, stays in the strip's range (C1..C2 = 1..5), and the
        // strip's width is the four visible columns'.
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Strips").Areas[0];

        ColMetric hidden = area.Grid.Cols.Single(static column => column.Index == 4);
        hidden.Hidden.ShouldBeTrue();
        hidden.WidthPt.ShouldBe(0.0);
        area.Pages[0].Slice.C2.ShouldBe(5);
        area.Pages[0].BlockWidthPt.ShouldBe(4 * PaginationFixtures.TwentyCharsPt, tolerance: 1e-9);
    }

    [Fact]
    public void The_engine_emits_two_pages_and_no_warning()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.ShouldHaveSingleItem().ShouldBe(new SheetPageMap(0, "Strips", Printed: true, PageCount: 2));
        run.Result.Ir.Pages.Count.ShouldBe(2);
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
        run.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).Locations
            .ShouldBe([ReportLocation.ForCell("Strips", "A1:G30")]);
        run.Feature(Features.F_LAY_ColHidden, FeatureStatus.Rendered).Locations
            .ShouldBe([ReportLocation.ForCell("Strips", "D1:D30")]);
    }
}
