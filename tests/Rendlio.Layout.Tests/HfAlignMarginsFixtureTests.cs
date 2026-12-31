using Rendlio.Ir;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/hf-align-margins</c> — FS-03 §11.4 over one committed workbook: asymmetric
/// margins (0.3″ left, 1.5″ right) on two otherwise identical sheets, one with
/// <c>alignWithMargins="1"</c> and one with <c>"0"</c>. Excel's own page beside it is
/// <see cref="HeaderFooterExcelFixtureTests"/>.
/// </summary>
public sealed class HfAlignMarginsFixtureTests
{
    private const string Fixture = HeaderFooterFixtures.AlignMargins;

    /// <summary>A4's width in points, FS-03 §5.1: 210 mm at 72/25.4.</summary>
    private const double A4WidthPt = 210.0 * 72.0 / 25.4;

    private const double A4HeightPt = 297.0 * 72.0 / 25.4;

    private const double LeftPt = HeaderFooterFixtures.AlignMarginsLeftIn * 72.0;

    private const double RightPt = HeaderFooterFixtures.AlignMarginsRightIn * 72.0;

    /// <summary>One printer pixel, and the eight a section of one line in one style stands off its edges.</summary>
    private const double Px = 0.12;
    private const double Inset = 8 * Px;

    [Fact]
    public void The_three_sections_sit_on_the_asymmetric_span()
    {
        // §11.4: span [leftMargin, pageW − rightMargin] = [21.6, 487.28]; left at its start, center
        // on its midpoint, right at its end — in the header and again in the footer.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IrTextOp[] ops = Text(run.Result.Ir.Pages[0]);
        Across(ops, LeftPt, A4WidthPt - RightPt);

        // §5.4: header top at 0.3″ stacking down, footer bottom at pageH − 0.3″ stacking up. A line of
        // Calibri 11 is 121 printer pixels high, 88 of them above the baseline.
        ops[0].YBaselinePt.ShouldBe(21.6 + Inset + (88 * Px), tolerance: 1e-9);
        ops[3].YBaselinePt.ShouldBe(A4HeightPt - 21.6 - Inset - ((121 - 88) * Px), tolerance: 1e-9);
    }

    [Fact]
    public void alignWithMargins_false_stands_three_quarters_of_an_inch_from_both_edges_of_the_paper()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IrTextOp[] ops = Text(run.Result.Ir.Pages[1]);

        Across(ops, 54.0, A4WidthPt - 54.0);
        ops.Select(static op => op.YBaselinePt)
            .ShouldBe(Text(run.Result.Ir.Pages[0]).Select(static op => op.YBaselinePt));

        run.LayoutWarnings.ShouldBeEmpty();
        run.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Hf && entry.Status != FeatureStatus.Rendered);
        run.Feature(Features.F_LAY_Hf, FeatureStatus.Rendered).Count.ShouldBe(2);
    }

    [Fact]
    public void The_workbook_states_both_attribute_values()
    {
        LayoutFixtureRun.Part(Fixture, "xl/worksheets/sheet1.xml").ShouldContain("alignWithMargins=\"1\"");
        LayoutFixtureRun.Part(Fixture, "xl/worksheets/sheet2.xml").ShouldContain("alignWithMargins=\"0\"");
        LayoutFixtureRun.Part(Fixture, "xl/worksheets/sheet1.xml").ShouldContain("left=\"0.3\" right=\"1.5\"");
    }

    /// <summary>The three sections of the header, and the three of the footer, on one span.</summary>
    private static void Across(IrTextOp[] ops, double start, double end)
    {
        ops.Select(static op => op.Unicode).ShouldBe(["Left", "Center", "Right", "Left", "Center", "Right"]);
        foreach (int band in (int[])[0, 3])
        {
            ops[band].XPt.ShouldBe(start + Inset, tolerance: 1e-9);
            ops[band + 1].XPt.ShouldBe(((start + end) / 2.0) - (Advance("Center") / 2.0) - (3 * Px), tolerance: 1e-9);
            (ops[band + 2].XPt + Advance("Right")).ShouldBe(end - Inset, tolerance: 1e-9);
        }
    }

    /// <summary>The texts of the page's header and footer, in paint order — what stands outside §12's body clip.</summary>
    private static IrTextOp[] Text(IrPage page) => [.. page.OutsideTheBodyClip().OfType<IrTextOp>()];

    private static double Advance(string text)
    {
        using var stage = TextStage.Create();
        return stage.Shaper.Shape(
            [new StyledRun(text, LayoutEngineRun.NormalFace.Requested, LayoutEngineRun.NormalSizePt, 0xFF)],
            ReportLocation.ForSheet("S")).AdvancePt;
    }
}
