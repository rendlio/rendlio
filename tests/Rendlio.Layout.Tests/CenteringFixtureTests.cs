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

    private const double BlockWidth = 3 * PaginationFixtures.TwentyCharsPt;

    private const double BlockHeight = 10 * PaginationFixtures.DefaultRowHeightPt;

    [Fact]
    public void A_horizontally_centered_block_is_offset_by_half_of_what_the_body_has_to_spare()
    {
        // The fixture table's row: "hCentered block x-offset = (printableW − blockW)/2".
        PagePlacement page = Page("HCentered");

        page.BlockWidthPt.ShouldBe(BlockWidth, tolerance: 1e-9);
        page.BlockHeightPt.ShouldBe(BlockHeight, tolerance: 1e-9);
        page.OriginXPt.ShouldBe(50.4 + ((PaginationFixtures.PrintableWidthPt - BlockWidth) / 2.0), tolerance: 1e-9);
        page.OriginYPt.ShouldBe(54.0);
    }

    [Fact]
    public void A_vertically_centered_block_is_offset_the_same_way_along_y()
    {
        PagePlacement page = Page("VCentered");

        page.OriginXPt.ShouldBe(50.4);
        page.OriginYPt.ShouldBe(54.0 + ((PaginationFixtures.PrintableHeightPt - BlockHeight) / 2.0), tolerance: 1e-9);
    }

    [Fact]
    public void Both_flags_move_both_coordinates_and_neither_leaves_the_block_at_the_margins()
    {
        PagePlacement both = Page("Both");
        PagePlacement neither = Page("Neither");

        both.OriginXPt.ShouldBe(50.4 + ((PaginationFixtures.PrintableWidthPt - BlockWidth) / 2.0), tolerance: 1e-9);
        both.OriginYPt.ShouldBe(54.0 + ((PaginationFixtures.PrintableHeightPt - BlockHeight) / 2.0), tolerance: 1e-9);
        neither.OriginXPt.ShouldBe(50.4);
        neither.OriginYPt.ShouldBe(54.0);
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
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_layer_one_pages_are_identical_so_the_golden_cannot_yet_see_the_offset()
    {
        // Said outright rather than left to be discovered: §12's layer 1 and the body clip do not
        // move with the block, so the four pages serialize alike and the offset lives in the
        // placements above until a content layer lands. The README records the same.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Result.Ir.Pages.Count.ShouldBe(4);
        string[] pages = [.. run.Result.Ir.Pages.Select(page => IrJson.Write(new DocumentIr(IrJson.IrVersion, run.Result.Ir.Meta, [], [], [page])))];
        pages.Distinct(StringComparer.Ordinal).ShouldHaveSingleItem();
    }

    private static PagePlacement Page(string sheet) =>
        LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), sheet).Pages.ShouldHaveSingleItem();
}
