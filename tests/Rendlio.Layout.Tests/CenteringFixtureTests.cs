using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/centering</c> — FS-03 §6.5 over one committed workbook: one 326.25 × 150 pt
/// block on four sheets, centered horizontally, vertically, both ways and neither.
/// </summary>
public sealed class CenteringFixtureTests
{
    private const string Fixture = PaginationFixtures.Centering;

    /// <summary>Where a block that is not centred begins.</summary>
    private const double Left = 50.4 + OnPaper.InsetPt;

    private const double Top = 54.0 + OnPaper.InsetPt;

    private const double BlockWidth = 3 * PaginationFixtures.TwentyCharsPt;

    private const double BlockHeight = 10 * OnPaper.LinePt;

    [Fact]
    public void A_horizontally_centered_block_is_offset_by_half_of_what_the_body_has_to_spare()
    {
        // The fixture table's row: "hCentered block x-offset = (printableW − blockW)/2".
        PagePlacement page = Page("HCentered");

        page.BlockWidthPt.ShouldBe(BlockWidth, tolerance: 1e-9);
        page.BlockHeightPt.ShouldBe(BlockHeight, tolerance: 1e-9);
        page.OriginXPt.ShouldBe(50.4 + ((PaginationFixtures.PrintableWidthPt - BlockWidth) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        page.OriginYPt.ShouldBe(Top);
    }

    [Fact]
    public void A_vertically_centered_block_is_offset_the_same_way_along_y()
    {
        PagePlacement page = Page("VCentered");

        page.OriginXPt.ShouldBe(Left);
        page.OriginYPt.ShouldBe(54.0 + ((PaginationFixtures.PrintableHeightPt - BlockHeight) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
    }

    [Fact]
    public void Both_flags_move_both_coordinates_and_neither_leaves_the_block_at_the_margins()
    {
        PagePlacement both = Page("Both");
        PagePlacement neither = Page("Neither");

        both.OriginXPt.ShouldBe(50.4 + ((PaginationFixtures.PrintableWidthPt - BlockWidth) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        both.OriginYPt.ShouldBe(54.0 + ((PaginationFixtures.PrintableHeightPt - BlockHeight) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        neither.OriginXPt.ShouldBe(Left);
        neither.OriginYPt.ShouldBe(Top);
    }

    [Fact]
    public void Centering_is_recorded_on_the_three_sheets_that_ask_for_it_and_not_on_the_fourth()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.Select(static map => (map.SheetName, map.PageCount)).ShouldBe(
            [("HCentered", 1), ("VCentered", 1), ("Both", 1), ("Neither", 1)]);

        FeatureEntry centering = run.Feature(Features.F_LAY_Centering, FeatureStatus.Rendered);
        centering.Count.ShouldBe(3);
        centering.Locations.ShouldBe(
        [
            ReportLocation.ForSheet("Both"),
            ReportLocation.ForSheet("HCentered"),
            ReportLocation.ForSheet("VCentered"),
        ]);
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }

    [Fact]
    public void The_content_layer_carries_the_offset_so_the_golden_now_sees_it()
    {
        // §12's layer 1 and the body clip do not move with the block, so up to FS-03 §8 the four
        // pages serialized alike and the offset lived only in the placements above — which is what
        // this test and the README used to record. Layer 6 is drawn at
        // `origin + scale × (cellOffset + local)` (§6.5, §5.3), so the same block on four sheets is
        // now four different pages, and the difference between any two is exactly the difference
        // between their placements. That is the offset reaching the IR rather than being asserted
        // one stage short of it.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Result.Ir.Pages.Count.ShouldBe(4);
        string[] pages = [.. run.Result.Ir.Pages.Select(page => IrJson.Write(new DocumentIr(IrJson.IrVersion, run.Result.Ir.Meta, [], [], [page])))];
        pages.Distinct(StringComparer.Ordinal).Count().ShouldBe(4);

        // Sheet order is the model's: HCentered, VCentered, Both, Neither (the page maps above).
        // Every sheet holds the same block, so the first glyph run of each page differs from
        // `Neither`'s by the placement offset and by nothing else.
        IrTextOp[] first = [.. run.Result.Ir.Pages.Select(static page => page.Ops.OfType<IrTextOp>().First())];
        IrTextOp neither = first[3];

        double dx = ((PaginationFixtures.PrintableWidthPt - BlockWidth) / 2.0) + OnPaper.CentredShiftPt - OnPaper.InsetPt;
        double dy = ((PaginationFixtures.PrintableHeightPt - BlockHeight) / 2.0) + OnPaper.CentredShiftPt - OnPaper.InsetPt;

        (first[0].XPt - neither.XPt).ShouldBe(dx, tolerance: 1e-9);
        (first[0].YBaselinePt - neither.YBaselinePt).ShouldBe(0.0, tolerance: 1e-9);
        (first[1].XPt - neither.XPt).ShouldBe(0.0, tolerance: 1e-9);
        (first[1].YBaselinePt - neither.YBaselinePt).ShouldBe(dy, tolerance: 1e-9);
        (first[2].XPt - neither.XPt).ShouldBe(dx, tolerance: 1e-9);
        (first[2].YBaselinePt - neither.YBaselinePt).ShouldBe(dy, tolerance: 1e-9);
    }

    private static PagePlacement Page(string sheet) =>
        LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), sheet).Pages.ShouldHaveSingleItem();
}
