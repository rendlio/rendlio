using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5.1: a chart with two pairs of axes — which is the first, what each is scaled by, where the second value
/// axis stands and in which order everything is painted.
/// </summary>
/// <remarks>The rules are measured on some fifty of Excel's own charts of two pairs.</remarks>
public sealed partial class ChartRendererTests
{
    /// <summary>
    /// A line on a pair of axes of its own is drawn over the bars, on its own scale, whose axis stands on the right;
    /// the two share the categories.
    /// </summary>
    [Fact]
    public void A_second_pair_of_axes_has_a_scale_of_its_own_on_the_right()
    {
        IReadOnlyList<IrOp> ops = Paint(TwoPairs(ColumnPlot(), LinePlot(Line(2, "line", [500.0, 800.0, 650.0], NoMarker())), SecondAxes()));

        // 5 … 30 on the left, 500 … 800 on the right: 0 … 35 by 5 and 0 … 900 by 100.
        IrRect plot = PlotRect(ops);
        LabelsBeside(ops, plot, right: false).ShouldBe(["0", "5", "10", "15", "20", "25", "30", "35"]);
        LabelsBeside(ops, plot, right: true).ShouldBe(["0", "100", "200", "300", "400", "500", "600", "700", "800", "900"]);
        Text(ops, "900").XPt.ShouldBe(plot.X + plot.W + SideGap, 0.001);

        IrStrokePathOp line = Polylines(ops, Accent3).ShouldHaveSingleItem();
        double slot = plot.W / 3.0;
        line.Path.Select(static seg => seg.Args[0]).ShouldBe([plot.X + (0.5 * slot), plot.X + (1.5 * slot), plot.X + (2.5 * slot)], 1e-9);
        line.Path.Select(seg => (plot.Y + plot.H - seg.Args[1]) / plot.H * 900.0).ShouldBe([500.0, 800.0, 650.0], 1e-6);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal));
    }

    /// <summary>
    /// The second pair is the one whose value axis crosses at the maximum, whichever is written first: its bars are
    /// painted over the first pair's, and its names come after theirs in the legend.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_pair_that_crosses_at_the_maximum_is_the_second_whatever_the_order(bool writtenFirst)
    {
        ChartPlot near = ColumnPlot() with { Series = [Series(0, "near", [10.0, 20.0, 30.0])] };
        ChartPlot far = ColumnPlot() with { Series = [Series(1, "far", [300.0, 200.0, 100.0])], AxisIds = [3, 4] };
        ChartSpace chart = TwoPairs(near, far, SecondAxes()) with { Legend = RightLegend() };
        if (writtenFirst)
        {
            chart = chart with { PlotArea = chart.PlotArea with { Plots = [far, near], Axes = [.. chart.PlotArea.Axes.Reverse()] } };
        }

        IReadOnlyList<IrOp> ops = Paint(chart);

        LastIndex(ops, static op => op is IrFillRectOp { Rgba: Accent1, Rect.W: > 10.0 })
            .ShouldBeLessThan(FirstIndex(ops, static op => op is IrFillRectOp { Rgba: Accent2, Rect.W: > 10.0 }));
        Text(ops, "near").YBaselinePt.ShouldBeLessThan(Text(ops, "far").YBaselinePt);
        Text(ops, "35").XPt.ShouldBeLessThan(PlotRect(ops).X, "the first pair's axis is on the left");
        Text(ops, "350").XPt.ShouldBeGreaterThan(PlotRect(ops).X + PlotRect(ops).W);
    }

    /// <summary>
    /// The families have an order of their own over both pairs — areas, bars, lines, scatters — in the paint and, with
    /// two pairs, in the legend.
    /// </summary>
    [Fact]
    public void An_area_on_the_second_pair_is_under_the_bars_of_the_first()
    {
        ChartSpace chart = TwoPairs(ColumnPlot(), AreaPlot(Sparse(2, "area", [500.0, 800.0, 650.0])), SecondAxes()) with { Legend = RightLegend() };

        IReadOnlyList<IrOp> ops = Paint(chart);

        FirstIndex(ops, static op => op is IrFillPathOp { Rgba: Accent3 })
            .ShouldBeLessThan(FirstIndex(ops, static op => op is IrFillRectOp { Rgba: Accent1, Rect.W: > 10.0 }));
        Text(ops, "area").YBaselinePt.ShouldBeLessThan(Text(ops, "first").YBaselinePt);
        Status(Report(), Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// Each of two category axes writes the categories in its own look: its own number format, its own size and turn,
    /// and the room that takes on its own side.
    /// </summary>
    [Fact]
    public void Two_category_axes_have_a_look_each()
    {
        DataRef numbers = new(true, true, false, 3, "0.0", [new CachePoint(0, 1.5, null, null), new CachePoint(1, 2.5, null, null), new CachePoint(2, 3.5, null, null)]);
        ChartPlot bars = ColumnPlot() with { Series = [Series(0, "bars", [10.0, 20.0, 30.0]) with { Categories = numbers }] };
        IReadOnlyList<ChartAxis> second =
        [
            SecondAxes()[0] with
            {
                Deleted = false,
                Crosses = AxisCrossing.Maximum,
                NumberFormat = new NumberFormat("0%", SourceLinked: false),
                TxPr = new TextProps(null, 14.0, null, null, null, null, false, false),
            },
            SecondAxes()[1],
        ];
        ChartSpace chart = TwoPairs(bars, LinePlot(Line(1, "line", [500.0, 800.0, 650.0], NoMarker())), second);
        chart = chart with
        {
            PlotArea = chart.PlotArea with { Axes = [Axes()[0] with { NumberFormat = new NumberFormat("0.00", SourceLinked: false) }, .. chart.PlotArea.Axes.Skip(1)] },
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        IrRect plot = PlotRect(ops);
        IrTextOp under = Text(ops, "2.50");
        IrTextOp over = Text(ops, "250%");
        under.YBaselinePt.ShouldBeGreaterThan(plot.Y + plot.H);
        over.YBaselinePt.ShouldBeLessThan(plot.Y);
        over.SizePt.ShouldBe(14.0);
        (plot.Y + plot.H).ShouldBe(FrameBottom - UnderBand, 0.001);
        plot.Y.ShouldBe(FrameTop + 6.5 + (1.4 * (Line10 + UnderGap)), 0.001);
    }

    /// <summary>Where one of the two value axes is deleted, both pairs are drawn on the other one, over the data of both.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_deleted_value_axis_leaves_both_pairs_on_the_other(bool first)
    {
        ChartPlot line = LinePlot(Line(2, "line", [50.0, 80.0, 65.0], NoMarker()));
        ChartSpace chart = TwoPairs(ColumnPlot(), line, SecondAxes());
        chart = chart with
        {
            PlotArea = chart.PlotArea with { Axes = [.. chart.PlotArea.Axes.Select(axis => axis.Id == (first ? 2U : 4U) ? axis with { Deleted = true } : axis)] },
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        // 5 … 80: 0 … 90 by 10, for the bars too.
        IrRect plot = PlotRect(ops);
        LabelsBeside(ops, plot, right: first)[^1].ShouldBe("90");
        LabelsBeside(ops, plot, right: !first).ShouldBeEmpty();
        Rects(ops, Accent1).Select(bar => bar.H / plot.H * 90.0).ShouldBe([10.0, 20.0, 30.0], 1e-6);
        Polylines(ops, Accent3).ShouldHaveSingleItem().Path.Select(seg => (plot.Y + plot.H - seg.Args[1]) / plot.H * 90.0)
            .ShouldBe([50.0, 80.0, 65.0], 1e-6);

        // The gridlines are the first axis's. Deleted, it keeps the unit its own 5 … 30 would have.
        ops.OfType<IrLineOp>().Count(op => op.Y1 == op.Y2 && Math.Abs(op.X2 - op.X1 - plot.W) < 0.001 && op.Y1 < plot.Y + plot.H - 0.01)
            .ShouldBe(first ? 18 : 9);
    }

    /// <summary>
    /// A second value axis that stands on the same side as the first is a point and a half beyond the first one's
    /// labels.
    /// </summary>
    [Fact]
    public void Two_value_axes_on_one_side_stand_beside_each_other()
    {
        IReadOnlyList<ChartAxis> axes = [SecondAxes()[0], SecondAxes()[1] with { Crosses = null }];

        IReadOnlyList<IrOp> ops = Paint(TwoPairs(ColumnPlot(), LinePlot(Line(2, "line", [500.0, 800.0, 650.0], NoMarker())), axes));

        IrTextOp widest = Text(ops, "35");
        IrRect plot = PlotRect(ops);
        double line = widest.XPt - 1.5;
        ops.OfType<IrLineOp>().ShouldContain(op => Math.Abs(op.X1 - line) < 0.001 && op.X1 == op.X2 && Math.Abs(op.Y2 - op.Y1 - plot.H) < 0.001);
        IrTextOp outer = Text(ops, "900");
        (outer.XPt + Advance(outer)).ShouldBe(line - SideGap, 0.001);
        plot.X.ShouldBe(FrameLeft + 6.5 + Advance(outer) + SideGap + 1.5 + Advance(widest) + SideGap, 0.001);
    }

    /// <summary>
    /// Bars on the ticks do not go: where the first pair says its categories stand on the marks and the second between
    /// them, the plot has half a slot more at its end.
    /// </summary>
    [Fact]
    public void A_second_pair_between_the_marks_adds_half_a_slot_at_the_end()
    {
        IReadOnlyList<ChartAxis> first = [Axes()[0], Axes()[1] with { CrossBetween = CrossBetween.MidCat }];
        ChartSpace chart = TwoPairs(LinePlot(Line(0, "a", [10.0, 20.0, 30.0], NoMarker())), LinePlot(Line(1, "b", [500.0, 800.0, 650.0], NoMarker())), SecondAxes());
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [.. first, .. SecondAxes()] } };

        IReadOnlyList<IrOp> ops = Paint(chart);

        IrRect plot = PlotRect(ops);
        double slot = plot.W / 2.5;
        foreach (uint accent in new[] { Accent1, Accent2 })
        {
            Polylines(ops, accent).ShouldHaveSingleItem().Path.Select(static seg => seg.Args[0])
                .ShouldBe([plot.X, plot.X + slot, plot.X + (2.0 * slot)], 1e-9);
        }
    }

    /// <summary>
    /// §3.5: a scatter on a second pair whose x axis is deleted stands among the first one's categories, 1 being the
    /// middle of the first slot; and the axis goes on, without names, for points past the last.
    /// </summary>
    [Fact]
    public void A_scatter_on_the_second_pair_stands_among_the_categories()
    {
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(2, [1, 2.5, 4], [300, 400, 350], Symbol("square")));
        IReadOnlyList<ChartAxis> axes = [ValueAxisOf(3, 4, deleted: true), ValueAxisOf(4, 3) with { Crosses = AxisCrossing.Maximum }];

        ChartPlan plan = Plan(TwoPairs(ColumnPlot(), scatter, axes)).ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));
        IrRect plot = PlotRect(ops);
        double slot = plot.W / 4.0;
        MarkerCentres(plan).Select(static centre => centre.X)
            .ShouldBe([plot.X + (0.5 * slot), plot.X + (2.0 * slot), plot.X + (3.5 * slot)], 0.001);
        ops.OfType<IrTextOp>().Count(static op => op.Unicode.StartsWith("cat", StringComparison.Ordinal)).ShouldBe(3);
        Text(ops, "450").XPt.ShouldBeGreaterThan(plot.X + plot.W);
        Status(Report(), Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Rendered);
        Status(Report(), Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§3.5: one whose x axis is shown stands on that, which is drawn too.</summary>
    [Fact]
    public void A_scatter_on_the_second_pair_with_an_x_axis_of_its_own_stands_on_it()
    {
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(2, [100, 200, 300], [3, 4, 5], Symbol("square")));
        IReadOnlyList<ChartAxis> axes = [ValueAxisOf(3, 4) with { Crosses = AxisCrossing.Maximum }, ValueAxisOf(4, 3) with { Crosses = AxisCrossing.Maximum }];

        ChartPlan plan = Plan(TwoPairs(ColumnPlot(), scatter, axes)).ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));
        IrRect plot = PlotRect(ops);
        Text(ops, "350").YBaselinePt.ShouldBeLessThan(plot.Y, "over the plot, where the second value axis ends");
        MarkerCentres(plan).Select(static centre => centre.X).ShouldBe([plot.X + (plot.W * 100.0 / 350.0), plot.X + (plot.W * 200.0 / 350.0), plot.X + (plot.W * 300.0 / 350.0)], 0.001);
    }

    /// <summary>Two scatters on two pairs of value axes: each on its own two scales, a deleted x axis on the first one's.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Two_scatters_have_two_pairs_of_value_axes(bool deleted)
    {
        ChartPlot first = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [1, 2, 4], [3, 4, 5], Symbol("square")));
        ChartPlot second = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(1, [2, 3, 4], [300, 400, 350], Symbol("square"))) with { AxisIds = [5, 6] };
        ChartSpace chart = ScatterChart(
            [first, second],
            [
                ValueAxisOf(ScatterX, ScatterY),
                ValueAxisOf(ScatterY, ScatterX),
                ValueAxisOf(5, 6, max: 40.0, deleted: deleted) with { Crosses = AxisCrossing.Maximum },
                ValueAxisOf(6, 5) with { Crosses = AxisCrossing.Maximum },
            ]);

        ChartPlan plan = Plan(chart).ShouldNotBeNull();

        IrRect plot = PlotRect(Ops(plan));
        double across = deleted ? 5.0 : 40.0;
        MarkerCentres(plan).Skip(3).Select(static centre => centre.X)
            .ShouldBe([plot.X + (plot.W * 2.0 / across), plot.X + (plot.W * 3.0 / across), plot.X + (plot.W * 4.0 / across)], 0.001);
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>A pair with categories goes before a scatter's pair of value axes, also where the file has the scatter first.</summary>
    [Fact]
    public void Columns_go_before_a_scatter_that_is_written_first()
    {
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(2, [1, 2.5, 4], [300, 400, 350], Symbol("square"))) with { AxisIds = [3, 4] };
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [scatter, ColumnPlot()],
                [ValueAxisOf(3, 4, deleted: true), ValueAxisOf(4, 3) with { Crosses = AxisCrossing.Maximum }, .. Axes()],
                Fill: null,
                Line: null),
        };

        ChartPlan plan = Plan(chart).ShouldNotBeNull();

        Rects(Ops(plan), Accent1).Length.ShouldBe(3);
        MarkerCentres(plan).Count.ShouldBe(3);
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.SecondaryAxisSeriesNotRendered);
    }

    /// <summary>A third pair, which Excel has not, is left out: the two others are drawn, and the report names the plot.</summary>
    [Fact]
    public void A_third_pair_of_axes_is_left_out_and_named()
    {
        ChartSpace chart = TwoPairs(ColumnPlot(), LinePlot(Line(2, "line", [500.0, 800.0, 650.0], NoMarker())), SecondAxes());
        chart = chart with
        {
            PlotArea = chart.PlotArea with
            {
                Plots = [.. chart.PlotArea.Plots, AreaPlot(Sparse(3, "area", [1.0, 2.0, 3.0])) with { AxisIds = [5, 6] }],
                Axes = [.. chart.PlotArea.Axes, SecondAxes()[0] with { Id = 5, CrossAxisId = 6 }, SecondAxes()[1] with { Id = 6, CrossAxisId = 5 }],
            },
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        Polylines(ops, Accent3).Count.ShouldBe(1);
        Rects(ops, Accent1).Length.ShouldBe(3);
        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.SecondaryAxisSeriesNotRendered).ShouldBe(1);
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Area).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>A scatter over horizontal bars runs the other way than they do: it is left out, and named.</summary>
    [Fact]
    public void A_scatter_over_horizontal_bars_is_left_out_and_named()
    {
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(2, [1, 2, 3], [300, 400, 350], Symbol("square")));
        IReadOnlyList<ChartAxis> axes = [ValueAxisOf(3, 4, deleted: true), ValueAxisOf(4, 3) with { Crosses = AxisCrossing.Maximum }];

        ChartPlan plan = Plan(TwoPairs(ColumnPlot() with { BarDir = BarDirection.Bar }, scatter, axes)).ShouldNotBeNull();

        Rects(Ops(plan), Accent1).Length.ShouldBe(3);
        MarkerCentres(plan).ShouldBeEmpty();
        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.SecondaryAxisSeriesNotRendered).ShouldBe(1);
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_BarClustered).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// Two plots may name the same category axis, each with a value axis of its own. It is one axis: one line, one row of
    /// names and the room of one. Each plot keeps its own scale, where both value axes are deleted too; where one is, both
    /// plots are on the other.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Two_plots_over_one_category_axis_have_it_once(bool firstDeleted, bool secondDeleted)
    {
        ChartPlot line = LinePlot(Line(2, "line", [500.0, 800.0, 650.0], NoMarker())) with { AxisIds = [1, 4] };
        ChartAxis[] axes =
        [
            Axes()[0],
            Axes()[1] with { Deleted = firstDeleted, MajorGridlines = false },
            SecondAxes()[1] with { CrossAxisId = 1, Deleted = secondDeleted },
        ];
        ChartSpace chart = Chart(ColumnPlot(), axes);

        IReadOnlyList<IrOp> ops = Paint(chart with { PlotArea = chart.PlotArea with { Plots = [ColumnPlot(), line] } });

        IrRect plot = PlotRect(ops);
        foreach (string name in (string[])["cat0", "cat1", "cat2"])
        {
            Text(ops, name).YBaselinePt.ShouldBeGreaterThan(plot.Y + plot.H);
        }

        (plot.Y + plot.H).ShouldBe(FrameBottom - UnderBand, 0.001);
        ops.OfType<IrLineOp>().Count(op => op.Y1 == op.Y2 && Math.Abs(op.X2 - op.X1 - plot.W) < 0.001).ShouldBe(1, "the axis's line");

        bool shared = firstDeleted != secondDeleted;
        double top = firstDeleted && !secondDeleted || secondDeleted && !firstDeleted ? 900.0 : 35.0;
        Rects(ops, Accent1).Select(bar => bar.H / plot.H * top).ShouldBe([10.0, 20.0, 30.0], 1e-6);
        Polylines(ops, Accent3).ShouldHaveSingleItem().Path.Select(seg => (plot.Y + plot.H - seg.Args[1]) / plot.H * 900.0)
            .ShouldBe([500.0, 800.0, 650.0], 1e-6);
        LabelsBeside(ops, plot, right: false).Length.ShouldBe(firstDeleted ? 0 : shared ? 10 : 8);
        LabelsBeside(ops, plot, right: true).Length.ShouldBe(secondDeleted ? 0 : 10);
    }

    /// <summary>A radar's two pairs can share their category axis too: its names stand round the plot once, with the room of one.</summary>
    [Fact]
    public void Two_radars_over_one_category_axis_have_its_names_once()
    {
        ChartPlot first = Radar(Line(0, "first", [10.0, 20.0, 30.0, 40.0]));
        ChartPlot second = Radar(Line(1, "second", [400.0, 100.0, 200.0, 300.0])) with { AxisIds = [1, 4] };

        IReadOnlyList<IrOp> ops = Paint(Chart(first, RadarAxes()) with
        {
            PlotArea = new PlotArea(Layout: null, [first, second], [.. RadarAxes(), SecondAxes()[1] with { CrossAxisId = 1 }], Fill: null, Line: null),
        });

        Words(ops).Count(static text => text.StartsWith("cat", StringComparison.Ordinal)).ShouldBe(4);
        Spokes(ops).ShouldAllBe(static spoke => Math.Abs(Length(spoke) - NamedRadius) < 0.001);
        Polylines(ops, Accent2).ShouldHaveSingleItem().Path.Select(static seg => Math.Round(Around(seg.Args), 3)).ShouldBe([0.0, 90.0, 180.0, 270.0, 0.0]);
    }

    /// <summary>With a category axis each, two plots whose value axes are both deleted are on one scale, which holds the data of both.</summary>
    [Fact]
    public void Two_pairs_without_a_value_axis_share_a_scale()
    {
        ChartSpace chart = TwoPairs(ColumnPlot(), LinePlot(Line(2, "line", [500.0, 800.0, 650.0], NoMarker())), [SecondAxes()[0], SecondAxes()[1] with { Deleted = true }]);
        chart = chart with
        {
            PlotArea = chart.PlotArea with { Axes = [.. chart.PlotArea.Axes.Select(static axis => axis.Id == 2U ? axis with { Deleted = true } : axis)] },
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        Rects(ops, Accent1).Select(bar => bar.H / PlotRect(ops).H * 900.0).ShouldBe([10.0, 20.0, 30.0], 1e-6);
    }

    /// <summary>A category axis and a value axis on the ids 3 and 4, as Excel writes a second pair.</summary>
    private static IReadOnlyList<ChartAxis> SecondAxes() =>
    [
        Axes()[0] with { Id = 3, CrossAxisId = 4, Deleted = true },
        Axes()[1] with { Id = 4, CrossAxisId = 3, MajorGridlines = false, Crosses = AxisCrossing.Maximum },
    ];

    private static ChartSpace TwoPairs(ChartPlot first, ChartPlot second, IReadOnlyList<ChartAxis> axes) => Chart(first, Axes()) with
    {
        PlotArea = new PlotArea(Layout: null, [first, second with { AxisIds = [3, 4] }], [.. Axes(), .. axes], Fill: null, Line: null),
    };

    /// <summary>The numbers on one side of the plot, from the bottom up.</summary>
    private static string[] LabelsBeside(IReadOnlyList<IrOp> ops, IrRect plot, bool right) =>
    [
        .. ops.OfType<IrTextOp>()
            .Where(op => Number(op.Unicode) is not null && (right ? op.XPt > plot.X + plot.W : op.XPt < plot.X))
            .OrderByDescending(static op => op.YBaselinePt)
            .Select(static op => op.Unicode),
    ];
}
