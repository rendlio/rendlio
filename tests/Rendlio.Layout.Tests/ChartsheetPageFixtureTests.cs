using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/chartsheet-page</c> — FS-03 §4.3's chartsheet page over committed bytes: read
/// by FS-01's chartsheet reader, laid out by the engine, and asserted against the rectangles its
/// <c>README.md</c> computes by hand.
/// </summary>
/// <remarks>
/// The observable is <see cref="FillClipChartPainter"/>, because this assembly composes no real chart
/// painter: it fills the frame's own rectangle through the page transform, so where §4.3 put the
/// frame is a <c>fillRect</c> on page 2 rather than an inference from a chart. The golden is the
/// painter-free run, and <see cref="LayGoldenTests"/> holds it.
/// </remarks>
public sealed class ChartsheetPageFixtureTests
{
    private const string Fixture = LayoutFixtures.ChartsheetPage;

    [Fact]
    public void The_workbook_prints_the_data_sheet_then_the_chartsheet()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Map(LayoutFixtures.ChartsheetDataSheetName).PageCount.ShouldBe(1);
        run.Map(LayoutFixtures.ChartsheetSheetName).ShouldBe(new SheetPageMap(1, LayoutFixtures.ChartsheetSheetName, Printed: true, PageCount: 1));
        run.Result.Ir.Pages.Count.ShouldBe(2);
    }

    [Fact]
    public void The_chartsheet_reads_its_own_setup_and_its_frame_off_the_package()
    {
        // FS-01's chartsheet reader: the three print elements CT_Chartsheet carries and the drawing its
        // drawing relationship reaches, so the parsed sheet is the one the generator declared.
        Sheet chart = LayoutFixtureRun.Read(Fixture).Workbook.Sheets[1];

        chart.Kind.ShouldBe(SheetKind.Chartsheet);
        chart.Print.ShouldNotBeNull().PageSetup.ShouldNotBeNull().Orientation.ShouldBe("landscape");
        chart.Print.PageMargins.ShouldBe(new PageMargins(0.5, 0.5, 0.75, 0.75, 0.3, 0.3));
        chart.Print.HeaderFooter.ShouldNotBeNull().OddFooter.ShouldBe("&CPage &P of &N");
        DrawingFrame frame = chart.Drawings.ShouldHaveSingleItem();
        frame.Kind.ShouldBe(DrawingFrameKind.GraphicFrame);
        frame.Graphic.ShouldBe(GraphicFrameContent.Chart);
        frame.Anchor.Kind.ShouldBe(DrawingAnchorKind.Absolute);
        frame.ChartPartName.ShouldBe("xl/charts/chart1.xml");
    }

    [Fact]
    public void The_chartsheet_page_is_its_own_landscape_Letter_page_with_its_own_body()
    {
        IrPage page = LayoutEngineRun.Layout(Fixture).Result.Ir.Pages[1];

        page.WidthPt.ShouldBe(792.0);
        page.HeightPt.ShouldBe(612.0);
        page.Ops[0].ShouldBe(new IrFillRectOp(new IrRect(0.0, 0.0, 792.0, 612.0), Rgba.White.Value));
        page.Ops[2].ShouldBeOfType<IrClipRectOp>().Rect.ShouldBe(LayoutFixtures.ChartsheetBody);
    }

    [Fact]
    public void The_frame_is_planned_once_at_its_anchor_and_painted_once_at_the_body_corner_plus_its_position()
    {
        // The README's arithmetic: the plan is asked over the anchor's own rectangle (36, 18, 576, 432)
        // and painted with the body's corner (36, 54) as the origin at scale 1, so the fill lands at
        // (72, 72, 576, 432) inside a clip that is the body.
        var painter = new FillClipChartPainter();
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        ChartFramePlanRequest request = painter.Requests.ShouldHaveSingleItem();
        request.Sheet.Name.ShouldBe(LayoutFixtures.ChartsheetSheetName);
        request.SheetRect.ShouldBe(new IrRect(36.0, 18.0, 576.0, 432.0));
        request.Location.ShouldBe(new ReportLocation(LayoutFixtures.ChartsheetSheetName, null, "Chart 1"));

        (_, FrameTransform transform, IrRect clip) = painter.Paints.ShouldHaveSingleItem();
        transform.ShouldBe(new FrameTransform(36.0, 54.0, 1.0));
        clip.ShouldBe(LayoutFixtures.ChartsheetBody);

        IrPage page = run.Result.Ir.Pages[1];
        page.Ops.OfType<IrFillRectOp>().Single(static op => op.Rgba == FillClipChartPainter.Rgba)
            .Rect.ShouldBe(LayoutFixtures.ChartsheetFrameOnPage);
        page.Ops.OfType<IrClipRectOp>().Select(static op => op.Rect)
            .ShouldBe([LayoutFixtures.ChartsheetBody, LayoutFixtures.ChartsheetBody]);
    }

    [Fact]
    public void The_header_and_footer_are_the_chartsheets_own_and_count_its_page()
    {
        // §11 over the chartsheet's own headerFooter: &A is its name, and &P/&N count it as the second
        // of the document's two pages.
        IrPage page = LayoutEngineRun.Layout(Fixture).Result.Ir.Pages[1];

        int restore = page.Ops.ToList().FindIndex(static op => op is IrRestoreOp);
        page.Ops.Skip(restore + 1).OfType<IrTextOp>().Select(static op => op.Unicode)
            .ShouldBe([LayoutFixtures.ChartsheetSheetName, "Page 2 of 2"]);
    }

    [Fact]
    public void The_report_records_the_page_once_and_no_scale()
    {
        CompatibilityReport report = LayoutEngineRun.Layout(Fixture).Report;

        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForSheet(LayoutFixtures.ChartsheetSheetName)]);
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Skipped).ShouldBeNull();
        report.Features
            .Where(static entry => entry.Id == Features.F_LAY_Scale)
            .SelectMany(static entry => entry.Locations)
            .ShouldNotContain(static location => location.Sheet == LayoutFixtures.ChartsheetSheetName);

        // Nothing about the chartsheet deviates, so nothing is warned about it. The run's one note is
        // FS-06 §3's Calibri → Carlito substitution, located on the data sheet's first cell.
        report.Warnings.ShouldNotContain(static warning => warning.Location != null
            && warning.Location.Sheet == LayoutFixtures.ChartsheetSheetName);
    }
}
