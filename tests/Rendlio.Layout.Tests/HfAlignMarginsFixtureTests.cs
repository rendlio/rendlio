using Rendlio.Ir;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/hf-align-margins</c> — FS-03 §11.4 and its OPEN-6 discovery over one
/// committed workbook: asymmetric margins (0.3″ left, 1.5″ right) on two otherwise identical sheets,
/// one with <c>alignWithMargins="1"</c> and one with <c>"0"</c>.
/// </summary>
/// <remarks>
/// The targeted assertions pin what ships today — the provisional "treated the same" reading with its
/// W3009 — and the fixture's README records the rig task that decides whether it stays. When OPEN-6
/// closes, the <c>NotAligned</c> expectations below are what moves.
/// </remarks>
public sealed class HfAlignMarginsFixtureTests
{
    private const string Fixture = HeaderFooterFixtures.AlignMargins;

    /// <summary>A4's width in points, FS-03 §5.1: 210 mm at 72/25.4.</summary>
    private const double A4WidthPt = 210.0 * 72.0 / 25.4;

    private const double A4HeightPt = 297.0 * 72.0 / 25.4;

    private const double LeftPt = HeaderFooterFixtures.AlignMarginsLeftIn * 72.0;

    private const double RightPt = HeaderFooterFixtures.AlignMarginsRightIn * 72.0;

    private static readonly FontMetrics Carlito = FontMeasurement.ReadMetrics(LayoutEngineRun.NormalFace);

    [Fact]
    public void The_three_sections_sit_on_the_asymmetric_span()
    {
        // §11.4: span [leftMargin, pageW − rightMargin] = [21.6, 487.28]; left at its start, center
        // on its midpoint, right at its end — in the header and again in the footer.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IrTextOp[] ops = Text(run.Result.Ir.Pages[0]);
        double spanEnd = A4WidthPt - RightPt;

        ops.Select(static op => op.Unicode).ShouldBe(["Left", "Center", "Right", "Left", "Center", "Right"]);
        ops[0].XPt.ShouldBe(LeftPt, tolerance: 1e-9);
        ops[1].XPt.ShouldBe(((LeftPt + spanEnd) / 2.0) - (Advance("Center") / 2.0), tolerance: 1e-9);
        (ops[2].XPt + Advance("Right")).ShouldBe(spanEnd, tolerance: 1e-9);

        // §5.4: header top at 0.3″ stacking down, footer bottom at pageH − 0.3″ stacking up.
        double ascent = Carlito.Ascent * LayoutEngineRun.NormalSizePt;
        ops[0].YBaselinePt.ShouldBe(21.6 + ascent, tolerance: 1e-9);
        ops[3].YBaselinePt.ShouldBe(A4HeightPt - 21.6 - Carlito.LineHeightPt(LayoutEngineRun.NormalSizePt) + ascent, tolerance: 1e-9);
    }

    [Fact]
    public void alignWithMargins_false_is_placed_the_same_provisionally_and_says_so()
    {
        // §11.4: "alignWithMargins=0: provisionally treated the same, W3009 info — exact semantics is
        // OPEN-6". The two pages' runs are at the same coordinates; the second sheet alone carries
        // the warning and the approximated occurrence.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        Text(run.Result.Ir.Pages[1]).Select(static op => (op.Unicode, op.XPt, op.YBaselinePt))
            .ShouldBe(Text(run.Result.Ir.Pages[0]).Select(static op => (op.Unicode, op.XPt, op.YBaselinePt)));

        ReportWarning warning = run.Warning(LayoutWarnings.AlignWithMarginsTreatedAsTrue);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("alignWithMargins=false treated as true (OPEN-6)");
        warning.Location.ShouldBe(ReportLocation.ForSheet("NotAligned"));
        run.LayoutWarnings.ShouldHaveSingleItem();

        FeatureEntry approximated = run.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated);
        approximated.Count.ShouldBe(1);
        approximated.Locations.ShouldBe([ReportLocation.ForSheet("NotAligned")]);
        approximated.Detail.ShouldBe(HeaderFooterComposer.AlignWithMarginsDetail);
        run.Feature(Features.F_LAY_Hf, FeatureStatus.Rendered).Count.ShouldBe(2);
    }

    [Fact]
    public void The_README_carries_the_OPEN_6_rig_task_and_the_workbook_states_both_attribute_values()
    {
        // The discovery half of the fixture table's row: "asymmetric margins; measure Excel's header
        // x-extent". The task lives in the README, and the bytes really do state the attribute both
        // ways — read off the parts, not the parse, so the claim is about the file.
        string readme = File.ReadAllText(RepoPaths.FixtureFile(Fixture, "README.md"));
        readme.ShouldContain("OPEN-6");
        readme.ShouldContain("alignWithMargins");

        LayoutFixtureRun.Part(Fixture, "xl/worksheets/sheet1.xml").ShouldContain("alignWithMargins=\"1\"");
        LayoutFixtureRun.Part(Fixture, "xl/worksheets/sheet2.xml").ShouldContain("alignWithMargins=\"0\"");
        LayoutFixtureRun.Part(Fixture, "xl/worksheets/sheet1.xml").ShouldContain("left=\"0.3\" right=\"1.5\"");
    }

    /// <summary>The page's layer-8 text ops, in paint order — the band outside §12's body clip.</summary>
    private static IrTextOp[] Text(IrPage page) => [.. page.OutsideTheBodyClip().OfType<IrTextOp>()];

    private static double Advance(string text)
    {
        using var stage = TextStage.Create();
        return stage.Shaper.Shape(
            [new StyledRun(text, LayoutEngineRun.NormalFace.Requested, LayoutEngineRun.NormalSizePt, 0xFF)],
            ReportLocation.ForSheet("S")).AdvancePt;
    }
}
