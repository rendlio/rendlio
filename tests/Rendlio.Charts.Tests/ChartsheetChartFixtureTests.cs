using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <c>spec/fixtures/CHT/chartsheet-chart</c> — a chart whose only route is a chartsheet's drawing:
/// detected by FS-05 §12 through FS-01 §2.1's chartsheet relationship, and drawn on the page FS-03
/// §4.3 gives the chartsheet, at the rectangles the fixture's <c>README.md</c> computes by hand.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the detection half is here.</b> Every other CHT workbook anchors its charts in a
/// worksheet's drawing, so FS-05's suite never walked
/// <c>xl/chartsheets/sheet1.xml.rels → xl/drawings/drawing1.xml → xl/charts/chart1.xml</c> — the
/// route the part graph did not follow until FS-01 §2.1 gained its <c>chartsheet</c> row (RE-1941,
/// RE-1163). The first Fact is the charts front's own witness that the route is walked.
/// </para>
/// <para>
/// <b>The geometry half reads the golden's conversion</b>, as <see cref="ChartRenderFixtureTests"/>
/// does: <see cref="ChartConversionRun"/> composes FS-05's painter, so what is asserted is where a
/// whole conversion put the chart, not what the renderer would do if asked.
/// </para>
/// </remarks>
public sealed class ChartsheetChartFixtureTests
{
    private const string Fixture = ChartRenderFixtures.ChartsheetChart;

    private const string ChartPart = "xl/charts/chart1.xml";

    private const string ChartsheetName = "Chart";

    private const string FrameName = "Chart 1";

    /// <summary>FS-03 §5.4's body of landscape Letter at the Normal preset — 50.4 pt left and right, 54 top and bottom.</summary>
    private static readonly IrRect Body = new(50.4, 54.0, 691.2, 504.0);

    /// <summary>§4.3's frame: the body's corner plus <c>xdr:pos</c> (0, 0), at the anchor's 648 × 432 pt.</summary>
    private static readonly IrRect ChartArea = new(50.4, 54.0, 648.0, 432.0);

    /// <summary>The ids §12 keys on in <c>CHT/column-clustered-basic</c>'s chart, which this one is.</summary>
    private static readonly string[] ChartIds =
    [
        Features.F_CHT_AxisCategory,
        Features.F_CHT_AxisNumfmt,
        Features.F_CHT_AxisValue,
        Features.F_CHT_ColumnClustered,
        Features.F_CHT_Gridlines,
        Features.F_CHT_Legend,
        Features.F_CHT_SeriesColors,
        Features.F_CHT_Title,
    ];

    [Fact]
    public void The_chart_part_is_reached_through_the_chartsheet_and_detected()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, "input.xlsx");

        // The whole route, one hop at a time: workbook → chartsheet → drawing → chart.
        run.Graph.OfRole(PartRole.Chartsheet).ShouldHaveSingleItem().Part.ShouldNotBeNull()
            .Name.ShouldBe("xl/chartsheets/sheet1.xml");
        run.Graph.OfRole(PartRole.Drawing).ShouldHaveSingleItem().Source
            .ShouldBe("xl/chartsheets/sheet1.xml");
        GraphPart chart = run.Graph.OfRole(PartRole.Chart).ShouldHaveSingleItem();
        chart.Source.ShouldBe("xl/drawings/drawing1.xml");
        chart.Part.ShouldNotBeNull().Name.ShouldBe(ChartPart);

        // §12's stage over it, exactly as over a worksheet's chart: one W4021 naming the part and
        // its plot, and every construct the part carries, unsupported because this stage draws
        // nothing.
        run.Warning(ChartWarnings.ChartNotRendered).Message
            .ShouldBe("Chart 'xl/charts/chart1.xml' (barChart) not rendered.");
        run.ChartFeatureIds.ShouldBe(ChartIds.Order(StringComparer.Ordinal));
        foreach (string id in ChartIds)
        {
            run.Feature(id).Status.ShouldBe(FeatureStatus.Unsupported, id);
        }
    }

    [Fact]
    public void The_data_sheet_prints_first_and_the_chartsheet_on_its_own_landscape_page()
    {
        ChartConversion run = ChartConversionRun.Convert(Fixture);

        run.Document.Pages.Select(static page => (page.WidthPt, page.HeightPt))
            .ShouldBe([(612.0, 792.0), (792.0, 612.0)]);

        // The chart is the chartsheet's alone: the data sheet's page carries no chart-area border.
        run.Page(0).OfType<IrStrokePathOp>()
            .ShouldNotContain(static op => op.Rgba == ChartFixtureExpectations.FrameBorder.Value);

        run.Report.Sheets.Select(static sheet => (sheet.Name, sheet.Printed, sheet.Pages))
            .ShouldBe([("Data", true, (int?)1), (ChartsheetName, true, (int?)1)]);
    }

    [Fact]
    public void The_chart_area_is_the_body_corner_plus_the_position_at_the_anchors_own_size()
    {
        IReadOnlyList<IrOp> page = ChartConversionRun.Convert(Fixture).Page(1);

        // The page's body clip, and the chartsheet's own clip around what the painter drew.
        page.OfType<IrClipRectOp>().Take(2).Select(static op => op.Rect).ShouldBe([Body, Body]);

        // The chart's own outline is the page's first path, and it runs round exactly the frame.
        IReadOnlyList<IrPathSeg> outline = page.OfType<IrFillPathOp>().First().Path;
        double[] xs = [.. outline.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 0))];
        double[] ys = [.. outline.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 1))];
        (xs.Min(), ys.Min(), xs.Max(), ys.Max()).ShouldBe((ChartArea.X, ChartArea.Y, ChartArea.X + ChartArea.W, ChartArea.Y + ChartArea.H));
    }

    [Fact]
    public void The_report_locates_the_frame_on_the_chartsheet_with_no_cell()
    {
        ChartConversion run = ChartConversionRun.Convert(Fixture);

        // A frame on a chartsheet has no anchor cell, so its location is the sheet and the frame, without a ref.
        var frame = ReportLocation.ForObject(ChartsheetName, FrameName);
        run.All(ChartWarnings.TurnedTextOutlined).ShouldHaveSingleItem().Location.ShouldBe(frame);

        // A convert report lists deviations only, and this page has none.
        run.Report.Features.ShouldBeEmpty();
    }
}
