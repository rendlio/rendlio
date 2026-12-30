using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §7 on what an <c>a:ln</c> states: how wide an outline is that does not say so, dashes, and the lines
/// and texts that are drawn plainer than the file asks and are named for it.
/// </summary>
public sealed partial class ChartRendererTests
{
    private static readonly Rgba Red = Rgba.FromRgb(255, 0, 0);

    private static LineStyle RedLine(double? width = null) => new(Red, width, false, false, false);

    private static List<IrStrokePathOp> RedStrokes(IReadOnlyList<IrOp> ops) =>
        [.. ops.OfType<IrStrokePathOp>().Where(static op => op.Rgba == Red.Value)];

    private static string Pattern(IReadOnlyList<double>? dash) =>
        string.Join(' ', (dash ?? []).Select(static length => length.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    // ----------------------------------------------------------- the width ---

    /// <summary>
    /// §7: an outline that states a colour and no width is 0.75 pt round bars, areas, slices, one point, their
    /// legend samples, and the boxes of the plot, the title and the legend — whatever the theme's lines are. A
    /// series' line, a gridline, an axis and the chart's border go by the theme (measured).
    /// </summary>
    [Fact]
    public void An_outline_without_a_width_is_three_quarters_of_a_point()
    {
        // The Office theme of 2023: a first line of 1 pt.
        ResolvedTheme theme = ChartDefaults.ExcelTheme;
        IReadOnlyList<IrOp> In(ChartSpace chart)
        {
            using var one = new ChartRendererTests();
            return ChartRenderer.Plan(chart, new IrRect(10, 20, 360, 240), one.Context() with { Theme = theme }, ReportLocation.ForObject("S", "C"))
                .ShouldNotBeNull()
                .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));
        }

        ChartSeries series = Series(0, "one", [10.0, 20.0]) with { Line = RedLine() };
        ChartSpace bars = Chart(ColumnPlot() with { Series = [series] }, Axes()) with { Legend = RightLegend() };
        RedStrokes(In(bars)).Select(static op => op.WidthPt).ShouldBe([0.75, 0.75, 0.75], "two bars and the sample");

        ChartSpace area = Chart(AreaPlot(series), Axes());
        RedStrokes(In(area)).ShouldHaveSingleItem().WidthPt.ShouldBe(0.75);

        RedStrokes(In(Chart(PiePlot(PieSeries(0, "share", [1.0, 2.0]) with { Line = RedLine() })))).Select(static op => op.WidthPt).ShouldBe([0.75, 0.75]);

        ChartSeries point = Series(0, "one", [10.0, 20.0]) with { Points = [new DataPoint(1, null, RedLine(), null, null)] };
        RedStrokes(In(Chart(ColumnPlot() with { Series = [point] }, Axes()))).ShouldHaveSingleItem().WidthPt.ShouldBe(0.75);

        ChartSpace boxes = Chart(ColumnPlot(), Axes());
        boxes = boxes with
        {
            PlotArea = boxes.PlotArea with { Line = RedLine() },
            Title = StyledTitle("boxed") with { Line = RedLine() },
            Legend = RightLegend() with { Line = RedLine() },
        };
        RedStrokes(In(boxes)).Select(static op => op.WidthPt).ShouldBe([0.75, 0.75, 0.75]);

        ChartSpace themed = Chart(
            LinePlot(Line(0, "line", [10.0, 20.0], NoMarker()) with { Line = RedLine() }),
            [Axes()[0] with { Line = RedLine() }, Axes()[1] with { MajorGridlineLine = RedLine() }]) with
        {
            AreaLine = RedLine(),
        };
        IReadOnlyList<IrOp> ops = In(themed);
        RedStrokes(ops).Select(static op => op.WidthPt).ShouldBe([1.0, 3.0], "the chart's border, and three of them for a series");
        ops.OfType<IrLineOp>().Where(static op => op.Rgba == Red.Value).ShouldAllBe(static op => op.WidthPt == 1.0);
    }

    /// <summary>§7: an <c>a:ln</c> with a width and no fill is no outline, and on a line series it is the width (measured).</summary>
    [Fact]
    public void A_width_without_a_colour_is_no_outline()
    {
        LineStyle bare = new(null, 3.0, false, false, false) { FillUnstated = true };
        ChartSpace chart = Chart(ColumnPlot() with { Series = [Series(0, "one", [10.0, 20.0]) with { Line = bare }] }, Axes());
        chart = chart with { PlotArea = chart.PlotArea with { Line = bare }, Legend = RightLegend() with { Line = bare } };

        Paint(chart).OfType<IrStrokePathOp>().ShouldHaveSingleItem("the chart's own border");

        using var line = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = line.Paint(Chart(LinePlot(Line(0, "line", [10.0, 20.0], NoMarker()) with { Line = bare }), Axes()));
        Polylines(ops, Accent1).ShouldHaveSingleItem().WidthPt.ShouldBe(3.0);
    }

    // -------------------------------------------------------------- dashes ---

    /// <summary>
    /// §7: a dash pattern is in line widths. A chart's line has round ends unless it says <c>cap="flat"</c>, and
    /// they come off the dash and out of the gap; the outline of a shape, an axis and a gridline have none.
    /// </summary>
    [Fact]
    public void A_dashed_line_is_drawn_dashed()
    {
        LineStyle dash = RedLine(2.0) with { Dash = [4.0, 3.0], PresetDash = true };
        ChartSpace Of(LineStyle style) => Chart(LinePlot(Line(0, "line", [10.0, 20.0], NoMarker()) with { Line = style }), Axes()) with { Legend = RightLegend() };

        List<IrStrokePathOp> round = RedStrokes(Paint(Of(dash)));
        round.Count.ShouldBe(2, "the line and its sample");
        round.ShouldAllBe(static op => op.Cap == IrLineCap.Round && op.Join == IrLineJoin.Round);
        round.ShouldAllBe(static op => Pattern(op.Dash) == "6 8");

        using var flat = new ChartRendererTests();
        List<IrStrokePathOp> butt = RedStrokes(flat.Paint(Of(dash with { FlatCap = true })));
        butt.ShouldAllBe(static op => op.Cap == IrLineCap.Butt && Pattern(op.Dash) == "8 6");

        // A legend's line is at most 4 pt wide, and its dashes go by that.
        using var wide = new ChartRendererTests();
        RedStrokes(wide.Paint(Of(dash with { WidthPt = 6.0 })))[1].Dash.ShouldBe([12.0, 16.0]);

        using var shapes = new ChartRendererTests();
        ChartSpace chart = Chart(
            ColumnPlot() with { Series = [Series(0, "one", [10.0, 20.0]) with { Line = dash }] },
            [Axes()[0] with { Line = dash }, Axes()[1] with { MajorGridlineLine = dash }]) with
        {
            AreaLine = dash,
        };
        IReadOnlyList<IrOp> ops = shapes.Paint(chart);
        RedStrokes(ops).Count.ShouldBe(3, "the border and two bars");
        RedStrokes(ops).ShouldAllBe(static op => op.Cap == IrLineCap.Butt && Pattern(op.Dash) == "8 6");
        List<IrLineOp> lines = [.. ops.OfType<IrLineOp>().Where(static op => op.Rgba == Red.Value)];
        lines.Count.ShouldBeGreaterThan(5);
        lines.ShouldAllBe(static op => Pattern(op.Dash) == "8 6");

        // A marker's edge, too; and a line of no width has no pattern.
        using var marked = new ChartRendererTests();
        var square = new Marker("square", 9, null, dash with { WidthPt = 1.0 });
        RedStrokes(marked.Paint(Chart(LinePlot(Line(0, "line", [10.0, 20.0], square)), Axes()))).ShouldAllBe(static op => Pattern(op.Dash) == "4 3");
        using var hair = new ChartRendererTests();
        RedStrokes(hair.Paint(Of(dash with { WidthPt = 0.0 }))).ShouldAllBe(static op => op.Dash == null);
    }

    /// <summary>
    /// §9: one dashed line makes every sample of the legend 25.2 pt long, of the bars beside it too; a pattern the
    /// file spells out itself does not (measured).
    /// </summary>
    [Theory]
    [InlineData(true, 25.2, 28.05)]
    [InlineData(false, 19.2, 21.3)]
    public void A_dashed_line_lengthens_every_sample(bool preset, double sample, double text)
    {
        LineStyle dash = RedLine(2.0) with { Dash = [4.0, 3.0], PresetDash = preset };
        ChartSpace chart = Chart(ColumnPlot(), Axes());
        chart = chart with
        {
            PlotArea = chart.PlotArea with { Plots = [ColumnPlot(), LinePlot(Line(2, "target", [12.0, 18.0, 22.0], NoMarker()) with { Line = dash })] },
            Legend = RightLegend(),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        IrRect plot = PlotRect(ops);
        IrRect[] boxes = [.. ops.OfType<IrFillRectOp>().Select(static op => op.Rect).Where(rect => rect.X > plot.X + plot.W)];

        boxes.Length.ShouldBe(2);
        boxes.ShouldAllBe(box => Math.Abs(box.W - sample) < 1e-9);
        Text(ops, "target").XPt.ShouldBe(boxes[0].X + text, 1e-9);
        Text(ops, "first").XPt.ShouldBe(boxes[0].X + text, 1e-9);
    }

    // -------------------------------------------------------- what is named ---

    /// <summary>§7: a line of more than one stroke or colour, and a text with more than a face, are drawn plain and the report says so.</summary>
    [Fact]
    public void Lines_and_texts_drawn_plainer_than_stated_are_named()
    {
        ChartSpace chart = Chart(LinePlot(Line(0, "line", [10.0, 20.0]) with { Line = RedLine() with { Simplified = true } }), Axes());
        Paint(chart).ShouldNotBeEmpty();
        Detail(Report(), Features.F_CHT_SeriesColors).ShouldContain("double");

        var fancy = new TextProps(null, 10.0, null, null, null, null, false, false) { Decorated = true };
        using var texts = new ChartRendererTests();
        texts.Paint(Chart(ColumnPlot(), [Axes()[0] with { TxPr = fancy }, Axes()[1]]) with
        {
            Title = StyledTitle("plain") with { Runs = [new ChartTextRun("fancy", fancy) { HasParagraphDefaults = true }] },
            Legend = RightLegend() with { TxPr = fancy },
        });
        CompatibilityReport report = texts.Report();
        Detail(report, Features.F_CHT_Title).ShouldContain("underlined");
        Detail(report, Features.F_CHT_Legend).ShouldContain("underlined");
        Detail(report, Features.F_CHT_AxisCategory).ShouldContain("underlined");
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered);

        using var plain = new ChartRendererTests();
        plain.Paint(Chart(ColumnPlot(), Axes()) with
        {
            Title = StyledTitle("plain") with { Runs = [new ChartTextRun("plain", fancy with { Decorated = false }) { HasParagraphDefaults = true }] },
        });
        Status(plain.Report(), Features.F_CHT_Title).ShouldBe(FeatureStatus.Rendered, "Excel writes u=\"none\" on every title");
    }

    /// <summary>
    /// §10: a title states its turn. One that is not drawn — a chart's title at any, an axis's at another than its
    /// own — is W4010; the quarter turn Excel writes beside an upright axis is the one that is drawn.
    /// </summary>
    [Theory]
    [InlineData(-45.0, null, true)]
    [InlineData(0.0, -90.0, false)]
    [InlineData(null, 0.0, true)]
    [InlineData(null, double.NaN, true)]
    public void A_title_that_states_another_turn_is_named(double? chartTurn, double? axisTurn, bool named)
    {
        ChartSpace chart = Chart(ColumnPlot(), [Axes()[0], Axes()[1] with { Title = StyledTitle("axis") with { TurnDeg = axisTurn } }]) with
        {
            Title = StyledTitle("chart") with { TurnDeg = chartTurn },
        };

        Paint(chart).ShouldNotBeEmpty();

        CompatibilityReport report = Report();
        report.Warnings.Any(static warning => warning.Code == ChartWarnings.RotatedTextApproximated).ShouldBe(named);
        Status(report, Features.F_CHT_Title).ShouldBe(named ? FeatureStatus.Approximated : FeatureStatus.Rendered);
    }

    /// <summary>
    /// §4.8: labels asked for on one point alone, or taken from cells, are as missing as any other: W4013, and
    /// the entry; flags that are all 0 ask for nothing.
    /// </summary>
    [Fact]
    public void Labels_of_one_point_or_from_cells_are_named()
    {
        var off = new DataLabels(false, false, false, false, false, false, false, null, null, null, null);
        ChartSpace Of(DataLabels labels) => Chart(ColumnPlot() with { Series = [Series(0, "one", [10.0, 20.0]) with { Labels = labels }] }, Axes());

        foreach (DataLabels asked in new[] { off with { RequestedByPoint = true }, off with { ShowRange = true } })
        {
            using var one = new ChartRendererTests();
            one.Paint(Of(asked)).ShouldNotBeEmpty();
            CompatibilityReport report = one.Report();
            report.Warnings.ShouldContain(static warning => warning.Code == ChartWarnings.DataLabelsNotRendered);
            Status(report, Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Approximated);
        }

        Paint(Of(off)).ShouldNotBeEmpty();
        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.DataLabelsNotRendered);

        using var deleted = new ChartRendererTests();
        deleted.Paint(Of(off with { Deleted = true, ShowRange = true })).ShouldNotBeEmpty();
        deleted.Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.DataLabelsNotRendered);
    }

    private static string Detail(CompatibilityReport report, string id)
    {
        FeatureEntry entry = report.Features.Single(entry => entry.Id == id);
        entry.Status.ShouldBe(FeatureStatus.Approximated, id);
        return entry.Detail.ShouldNotBeNull();
    }
}
