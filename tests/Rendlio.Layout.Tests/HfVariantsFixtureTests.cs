using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/hf-variants</c> — FS-03 §11.3 over one committed three-sheet workbook: the
/// first-page pair, odd and even by the <b>logical</b> number, a counter restarted at 10 that puts a
/// sheet's first page on the even header, and a plain sheet continuing from wherever the counter is.
/// </summary>
public sealed class HfVariantsFixtureTests
{
    private const string Fixture = HeaderFooterFixtures.Variants;

    [Fact]
    public void The_job_is_seven_pages_across_three_sheets()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.Select(static map => (map.SheetName, map.PageCount))
            .ShouldBe([("Variants", 3), ("Restart", 2), ("Continue", 2)]);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Each_page_selects_its_pair_by_first_page_then_by_logical_parity()
    {
        // The fixture table's row: "differentFirst + differentOddEven selection by logical page
        // parity". Page 1 of the first sheet takes the first header and — its firstFooter being
        // absent — no footer; the restarted sheet's first page is logical 10 and takes the even
        // header; the last sheet's plain header continues at 12 and prints the physical seven.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Result.Ir.Pages.Select(Texts).ShouldBe(
        [
            ["First 1"],
            ["Even 2", "even foot 2"],
            ["Odd 3", "odd foot 3"],
            ["Even 10"],
            ["Odd 11"],
            ["Plain 12 of 7"],
            ["Plain 13 of 7"],
        ]);
    }

    [Fact]
    public void The_variant_feature_is_recorded_on_the_two_sheets_that_set_an_attribute()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        FeatureEntry variants = run.Feature(Features.F_LAY_HfVariants, FeatureStatus.Rendered);
        variants.Count.ShouldBe(2);
        variants.Locations.ShouldBe([ReportLocation.ForSheet("Restart"), ReportLocation.ForSheet("Variants")]);

        FeatureEntry hf = run.Feature(Features.F_LAY_Hf, FeatureStatus.Rendered);
        hf.Count.ShouldBe(3);
        run.LayoutWarnings.ShouldBeEmpty();
    }

    /// <summary>The page's layer-8 text, in paint order — the band outside §12's body clip.</summary>
    private static string[] Texts(IrPage page) =>
        [.. page.OutsideTheBodyClip().OfType<IrTextOp>().Select(static op => op.Unicode)];
}
