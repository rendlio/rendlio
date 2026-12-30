using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/manual-breaks</c> — FS-03 §6.2 over one committed workbook: a manual row
/// break honoured after row 10, a cached break ignored, a break at the area's edge and one outside
/// it both no-ops, a manual column break, and a break naming a hidden row still honoured positionally.
/// </summary>
public sealed class ManualBreaksFixtureTests
{
    private const string Fixture = PaginationFixtures.ManualBreaks;

    [Fact]
    public void The_manual_break_after_row_10_ends_page_one_at_row_10()
    {
        // The fixture table's row: "brk id=10 → last row of page 1 is row 10". Forty default rows
        // would be one band of 580.8 pt; the break is the only thing that cuts them.
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Breaks").Areas.ShouldHaveSingleItem();

        area.RowBands.ShouldBe([new PageBand(1, 10), new PageBand(11, 40)]);
        area.Pages[0].Slice.R2.ShouldBe(10);
        area.Pages[1].Slice.R1.ShouldBe(11);
    }

    [Fact]
    public void The_cached_break_at_row_20_and_the_two_no_op_breaks_cut_nothing()
    {
        // "non-manual brk ignored"; and §6.2's "Breaks at or outside the print range edges are
        // no-ops" for id=40 (the area's last row) and id=60 (past it). All three are in the file.
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(Fixture);
        PrintSettings print = parse.Workbook.Sheets[0].Print.ShouldNotBeNull();

        print.RowBreaks.Select(static brk => (brk.Id, brk.Manual == true))
            .ShouldBe([(10, true), (20, false), (40, true), (60, true)]);

        AreaPages area = LayoutEngineRun.Paginate(parse, "Breaks").Areas[0];
        area.RowBands.Count.ShouldBe(2);
        area.RowBands.ShouldNotContain(new PageBand(11, 20));
    }

    [Fact]
    public void The_manual_column_break_after_column_C_makes_two_strips_of_six_columns_that_fit_one()
    {
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Breaks").Areas[0];

        area.ColStrips.ShouldBe([new PageBand(1, 3), new PageBand(4, 6)]);
        area.Columns.Extent(new PageBand(1, 6)).ShouldBe(312.48, tolerance: 1e-9);
        (312.48 <= PaginationFixtures.PrintableWidthPt).ShouldBeTrue();
    }

    [Fact]
    public void A_break_naming_a_hidden_row_is_still_honoured_positionally()
    {
        // §6.2: "A break referencing a hidden row/col is still honored positionally". Row 10 is
        // hidden — in the grid at zero height — and the band still ends there.
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Breaks").Areas[0];

        area.Grid.Rows.Single(static row => row.Index == 10).Hidden.ShouldBeTrue();
        area.Rows.Extent(new PageBand(1, 10)).ShouldBe(130.68, tolerance: 1e-9);
        area.Pages[0].BlockHeightPt.ShouldBe(130.68, tolerance: 1e-9);
    }

    [Fact]
    public void Four_pages_come_out_down_then_over()
    {
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Breaks").Areas[0];

        area.Pages.Select(static page => (page.Slice.R1, page.Slice.R2, page.Slice.C1, page.Slice.C2))
            .ShouldBe([(1, 10, 1, 3), (11, 40, 1, 3), (1, 10, 4, 6), (11, 40, 4, 6)]);
    }

    [Fact]
    public void The_engine_records_the_two_honoured_breaks_at_their_row_and_column_and_nothing_for_the_others()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.ShouldHaveSingleItem().ShouldBe(new SheetPageMap(0, "Breaks", Printed: true, PageCount: 4));
        run.Result.Ir.Pages.Count.ShouldBe(4);

        FeatureEntry breaks = run.Feature(Features.F_LAY_Breaks, FeatureStatus.Rendered);
        breaks.Count.ShouldBe(2);
        breaks.Locations.ShouldBe(
        [
            ReportLocation.ForCell("Breaks", "A10:F10"),
            ReportLocation.ForCell("Breaks", "C1:C40"),
        ]);
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }
}
