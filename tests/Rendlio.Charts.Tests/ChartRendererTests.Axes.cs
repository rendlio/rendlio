using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §4 step 4 and §5 on hand-built charts: which side of the plot an axis's labels and title are on,
/// what they take there, how labels that do not fit are set, and the marks.
/// </summary>
/// <remarks>
/// Every number is transcribed from §4.9's table, not read from <c>ChartDefaults</c>. The frame is
/// (10, 20) 360 × 240 and the text 10 pt of the bundled face, whose line is 12.207 pt.
/// </remarks>
public sealed partial class ChartRendererTests
{
    private const double FrameLeft = 10.0;
    private const double FrameRight = 370.0;
    private const double FrameBottom = 260.0;
    private const double Line10 = 12.207;

    /// <summary>From an axis under the plot to its labels: two thirds of the ascent, which is 9.5215 pt.</summary>
    private const double UnderGap = 6.3477;

    /// <summary>From an axis beside the plot to its labels: half a line and a third of the ascent.</summary>
    private const double SideGap = 9.2773;

    /// <summary>What category labels of one line keep free under the plot: 6.5 pt to the edge, their line, and their gap.</summary>
    private const double UnderBand = 6.5 + Line10 + UnderGap;

    /// <summary>What they keep free over it, where they stand a little further off: 7.4512 pt.</summary>
    private const double OverGap = 7.4512;

    /// <summary>From the edge of what is left for a plot to its top where a value axis stands beside it: 5 pt and half a line of the top label.</summary>
    private const double EndLabelInset = 5.0 + (Line10 / 2.0);

    private static readonly double[] Mixed = [10.0, -20.0, 30.0];

    // ------------------------------------------------- where the labels are ---

    /// <summary>
    /// §5: <c>c:tickLblPos="low"</c> puts the labels beside the plot at the low end of the other axis, with the
    /// same room as an axis standing there has — the usual setting of a chart with negative values.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Low_labels_have_their_room_beside_the_plot_when_the_axis_crosses_inside_it(bool backwards)
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { TickLabelPosition = TickLabelPosition.Low },
            Axes()[1] with { Scaling = new AxisScaling(null, null, null, backwards) },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(OneSeries(Mixed), axes));

        IrRect plot = PlotRect(ops);
        double label = Text(ops, "cat0").YBaselinePt;
        if (backwards)
        {
            // The low end of a value axis that runs backwards is on top.
            label.ShouldBeLessThan(plot.Y);
            plot.Y.ShouldBe(FrameTop + UnderBand, 0.001);
        }
        else
        {
            label.ShouldBeGreaterThan(plot.Y + plot.H);
            (plot.Y + plot.H).ShouldBe(FrameBottom - UnderBand, 0.001);
        }

        CategoryLine(ops, plot).ShouldBeInRange(plot.Y + 10.0, plot.Y + plot.H - 10.0, "the axis itself stays at zero");
    }

    /// <summary>§5: <c>high</c> is the other end, and is drawn there.</summary>
    [Fact]
    public void High_labels_stand_at_the_other_end_of_the_plot()
    {
        IReadOnlyList<ChartAxis> axes = [Axes()[0] with { TickLabelPosition = TickLabelPosition.High }, Axes()[1]];

        IReadOnlyList<IrOp> ops = Paint(Chart(OneSeries(Mixed), axes));

        IrRect plot = PlotRect(ops);
        plot.Y.ShouldBe(FrameTop + UnderBand, 0.001);
        (plot.Y + plot.H).ShouldBe(FrameBottom - EndLabelInset, 0.001, "nothing is under the plot");

        // Over an axis the labels stand a little further off than under one, and take the same room.
        IrTextOp label = Text(ops, "cat0");
        (plot.Y - OverGap).ShouldBe(label.YBaselinePt + Descent(label), 0.001);
        Status(Report(), Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§5: the same on the value axis — <c>low</c> beside the first category, wherever the axis crosses.</summary>
    [Fact]
    public void A_value_axis_crossing_inside_the_plot_keeps_low_labels_at_its_edge()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0],
            Axes()[1] with { CrossesAt = 2.0, TickLabelPosition = TickLabelPosition.Low },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(OneSeries([10.0, 20.0, 30.0]), axes));

        IrRect plot = PlotRect(ops);
        List<IrTextOp> values = [.. ops.OfType<IrTextOp>().Where(static op => IsNumber(op.Unicode))];
        values.ShouldAllBe(op => op.XPt < plot.X);
        plot.X.ShouldBeGreaterThan(FrameLeft + 11.0);

        // The axis's own line is before the second category.
        ops.OfType<IrLineOp>().Single(static op => op.X1 == op.X2 && op.Y2 - op.Y1 > 100.0).X1.ShouldBe(plot.X + (plot.W / 3.0), 0.001);
    }

    /// <summary>
    /// §5: <c>c:crossesAt</c> on the value axis is the category it stands before, counted from one — and its
    /// labels go with it, into the plot, where they take no room.
    /// </summary>
    [Fact]
    public void A_value_axis_stands_before_the_category_it_crosses_at()
    {
        IReadOnlyList<ChartAxis> axes = [Axes()[0], Axes()[1] with { CrossesAt = 3.0 }];

        IReadOnlyList<IrOp> ops = Paint(Chart(OneSeries([10.0, 20.0, 30.0]), axes));

        IrRect plot = PlotRect(ops);
        plot.X.ShouldBe(FrameLeft + 11.0, 0.001);
        double at = plot.X + (2.0 * plot.W / 3.0);
        ops.OfType<IrLineOp>().Single(static op => op.X1 == op.X2 && op.Y2 - op.Y1 > 100.0).X1.ShouldBe(at, 0.001);
        IrTextOp zero = Text(ops, "0");
        (zero.XPt + Advance(zero)).ShouldBe(at - SideGap, 0.001);
    }

    /// <summary>
    /// §5 and §3.1: bars stand on the category axis, wherever it crosses — at a value, and at the top, where
    /// its labels then are and keep their room.
    /// </summary>
    [Fact]
    public void Bars_stand_on_the_axis_they_cross()
    {
        IReadOnlyList<IrOp> at = Paint(Chart(OneSeries([10.0, 20.0, 30.0]), [Axes()[0] with { CrossesAt = 20.0 }, Axes()[1]]));
        IrRect plot = PlotRect(at);
        double line = CategoryLine(at, plot);
        IrRect[] bars = Bars(at);
        bars.Length.ShouldBe(2, "a bar as high as the axis has no height");
        bars[0].Y.ShouldBe(line, 0.001, "the first hangs from it");
        (bars[1].Y + bars[1].H).ShouldBe(line, 0.001, "the third stands on it");

        using var top = new ChartRendererTests();
        IReadOnlyList<IrOp> max = top.Paint(Chart(OneSeries([10.0, 20.0, 30.0]), [Axes()[0] with { Crosses = AxisCrossing.Maximum }, Axes()[1]]));
        plot = PlotRect(max);
        plot.Y.ShouldBe(FrameTop + UnderBand, 0.001);
        Bars(max).ShouldAllBe(bar => Math.Abs(bar.Y - plot.Y) < 0.001);
        Text(max, "cat0").YBaselinePt.ShouldBeLessThan(plot.Y);

        using var bottom = new ChartRendererTests();
        IReadOnlyList<IrOp> min = bottom.Paint(Chart(OneSeries(Mixed), [Axes()[0] with { Crosses = AxisCrossing.Minimum }, Axes()[1]]));
        plot = PlotRect(min);
        Bars(min).ShouldAllBe(bar => Math.Abs(bar.Y + bar.H - (plot.Y + plot.H)) < 0.001, "all of them, the negative one too");
    }

    /// <summary>
    /// §5 step 1: an axis whose series have points and not one number is 0 … 1.2, as if one of them were 1; zeros alone
    /// are 0 … 1.
    /// </summary>
    [Theory]
    [InlineData(null, "1.2")]
    [InlineData(0.0, "1")]
    public void An_axis_of_blank_points_ends_past_one(double? value, string top)
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(Line(0, "blank", [value, value, value], NoMarker())), Axes()));

        ValueLabelsOf(ops)[^1].ShouldBe(top);
    }

    /// <summary>§3.1: a negative bar is hollow, or has the colour the file gives negative bars.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_negative_bar_is_hollow_or_has_its_own_colour(bool coloured)
    {
        var red = Rgba.FromRgb(200, 0, 0);
        ChartSeries series = Series(0, "only", [10.0, -20.0]) with { InvertIfNegative = true, InvertFill = coloured ? Solid(red) : null };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        Rects(ops, Accent1).ShouldHaveSingleItem();
        Rects(ops, red.Value).Length.ShouldBe(coloured ? 1 : 0);
        ops.OfType<IrStrokePathOp>().Count(static op => op.Path.Count == 5).ShouldBe(coloured ? 1 : 2, "the edge of the chart, and of the hollow bar");
    }

    /// <summary>§5: a scatter's two axes follow the same rules, each on the other's scale.</summary>
    [Fact]
    public void A_scatters_vertical_axis_takes_its_labels_and_their_room_to_where_it_crosses()
    {
        ChartPlot plot = ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [-10, 10, 20], [3, 4, 5], null));
        ChartSpace Crossing(AxisCrossing? crosses) => ScatterChart(
            [plot],
            [ValueAxisOf(ScatterX, ScatterY), ValueAxisOf(ScatterY, ScatterX) with { Crosses = crosses }]);

        IReadOnlyList<IrOp> inside = Paint(Crossing(null));
        PlotRect(inside).X.ShouldBeLessThan(FrameLeft + 20.0, "an axis at x = 0 inside the plot needs no room beside it");

        using var other = new ChartRendererTests();
        IReadOnlyList<IrOp> right = other.Paint(Crossing(AxisCrossing.Maximum));
        IrRect rect = PlotRect(right);
        Text(right, "6").XPt.ShouldBe(rect.X + rect.W + SideGap, 0.001);
        (rect.X + rect.W).ShouldBeLessThan(FrameRight - 11.0 - 5.0);

        using var least = new ChartRendererTests();
        IReadOnlyList<IrOp> left = least.Paint(Crossing(AxisCrossing.Minimum));
        rect = PlotRect(left);
        rect.X.ShouldBeGreaterThan(FrameLeft + 20.0, "at the low end, and not at zero");
        IrTextOp six = Text(left, "6");
        (six.XPt + Advance(six)).ShouldBe(rect.X - SideGap, 0.001);
    }

    // ------------------------------------------------------------ the title ---

    /// <summary>
    /// §4 step 4: an axis's title is on the axis's own side — over a plot whose categories run backwards — and
    /// between it and the plot there is less room where no labels stand.
    /// </summary>
    [Fact]
    public void An_axis_title_goes_where_its_axis_goes()
    {
        ChartPlot bars = OneSeries([10.0, 20.0, 30.0]) with { BarDir = BarDirection.Bar };
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { Scaling = new AxisScaling(null, null, null, MaxMin: true) },
            Axes()[1] with { Title = StyledTitle("units") },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(bars, axes));
        IrRect plot = PlotRect(ops);
        IrTextOp title = Text(ops, "units");
        title.YBaselinePt.ShouldBeLessThan(Text(ops, "0").YBaselinePt, "outside the labels");
        (title.YBaselinePt - Ascent(title)).ShouldBe(FrameTop + 12.6, 0.001);
        plot.Y.ShouldBe(FrameTop + UnderBand + Line10 + 9.05, 0.001);

        // The same axis with its labels at the other end: the title keeps its side, 3 pt off the plot.
        using var other = new ChartRendererTests();
        ops = other.Paint(Chart(bars, [axes[0], axes[1] with { TickLabelPosition = TickLabelPosition.High }]));
        PlotRect(ops).Y.ShouldBe(FrameTop + 11.0 + Line10 + 3.0, 0.001);
    }

    /// <summary>§4 step 4: a title laid over the plot keeps no room for itself.</summary>
    [Fact]
    public void An_overlaid_title_takes_no_room()
    {
        ChartTitle over = StyledTitle("over") with { Overlay = true };

        IReadOnlyList<IrOp> chart = Paint(Chart(ColumnPlot(), Axes()) with { Title = over });
        Text(chart, "over").ShouldNotBeNull();
        PlotRect(chart).Y.ShouldBe(FrameTop + EndLabelInset, 0.001);

        using var axis = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = axis.Paint(Chart(ColumnPlot(), [Axes()[0] with { Title = over }, Axes()[1]]));
        IrRect plot = PlotRect(ops);
        (plot.Y + plot.H).ShouldBe(FrameBottom - UnderBand, 0.001);
    }

    /// <summary>
    /// §4.5: a title's own layout is an offset from the chart's edge, or — in any mode but <c>edge</c> — from
    /// where the title would have been; its room stays where it was, and its box is drawn when it states one.
    /// </summary>
    [Fact]
    public void A_title_goes_where_its_own_layout_puts_it_and_its_box_goes_with_it()
    {
        var red = Rgba.FromRgb(200, 0, 0);
        ChartTitle title = StyledTitle("moved") with
        {
            Layout = new ManualLayout(null, 0.1, 0.5, null, null, LayoutMode.Edge, LayoutMode.Edge, null, null),
            Line = new LineStyle(red, 1.0, false, false, false),
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), Axes()) with { Title = title });
        IrTextOp text = Text(ops, "moved");
        text.XPt.ShouldBe(FrameLeft + 36.0 + 3.05, 0.001);
        (text.YBaselinePt - Ascent(text)).ShouldBe(FrameTop + 120.0 + 1.5, 0.001);
        PlotRect(ops).Y.ShouldBe(FrameTop + Line10 + 9.0 + EndLabelInset, 0.001, "the plot keeps the title's room free");

        double[] box = [.. ops.OfType<IrStrokePathOp>().Single(op => op.Rgba == red.Value).Path[0].Args];
        box.ShouldBe([FrameLeft + 36.0, FrameTop + 120.0], 0.001);

        using var other = new ChartRendererTests();
        ops = other.Paint(Chart(ColumnPlot(), Axes()) with { Title = title with { Layout = title.Layout! with { XMode = null, YMode = LayoutMode.Factor } } });
        text = Text(ops, "moved");
        (text.XPt + (Advance(text) / 2.0)).ShouldBe(FrameLeft + 180.0 + 36.0, 0.001);
        (text.YBaselinePt - Ascent(text)).ShouldBe(FrameTop + 7.35 + 120.0, 0.001);
    }

    /// <summary>
    /// §4.9: a title that states no size is 18 pt in a workbook Excel 2007 saved last or a part with a
    /// <c>c14:style</c>, and 10 pt in any other.
    /// </summary>
    [Theory]
    [InlineData(false, false, 10.0)]
    [InlineData(true, false, 18.0)]
    [InlineData(false, true, 18.0)]
    public void A_title_of_no_size_depends_on_who_wrote_the_part(bool excel2007, bool style2010, double sizePt)
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), Axes()) with
        {
            Title = StyledTitle("plain"),
            LastEditedByExcel2007 = excel2007,
            StatesStyle2010 = style2010,
        });

        Text(ops, "plain").SizePt.ShouldBe(sizePt);
    }

    // ------------------------------------------------- labels that do not fit ---

    /// <summary>
    /// §5: a category wider than its slot wraps at its words; one with a word wider than it turns by 45°; and a
    /// stated <c>c:tickLblSkip</c> keeps its count and takes the same steps with that many slots of room.
    /// </summary>
    [Theory]
    [InlineData("two words here", 3, null, "wrapped")]
    [InlineData("two words here", 3, 1, "wrapped")]
    [InlineData("indivisibleindivisible", 6, null, "turned")]
    [InlineData("indivisibleindivisible", 12, 2, "turned")]
    [InlineData("Region 1", 12, 2, "level")]
    public void Labels_that_do_not_fit_are_wrapped_or_turned(string label, int count, int? skip, string expected)
    {
        string[] labels = [.. Enumerable.Repeat(label, count)];
        ChartSeries series = Named(labels, [.. Enumerable.Repeat(10.0, count)]);
        double width = expected == "wrapped" ? 40.0 / 360.0 * count : 330.0 / 360.0;
        ChartSpace chart = WithPlotLayout(
            Chart(ColumnPlot() with { Series = [series] }, [Axes()[0] with { TickLabelSkip = skip }, Axes()[1]]),
            new ManualLayout(LayoutTarget.Inner, 0.07, 0.1, width, 0.5, LayoutMode.Edge, LayoutMode.Edge, null, null));

        IReadOnlyList<IrOp> ops = Paint(chart);

        string[] drawn = [.. ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => !IsNumber(text))];
        bool outlined = Report().Warnings.Any(static warning => warning.Code == ChartWarnings.TurnedTextOutlined);
        switch (expected)
        {
            case "wrapped":
                drawn.ShouldBe([.. Enumerable.Repeat(label.Split(' '), count).SelectMany(static lines => lines)]);
                outlined.ShouldBeFalse();
                break;
            case "turned":
                drawn.ShouldBeEmpty("turned text is drawn as outlines");
                outlined.ShouldBeTrue();
                break;
            default:
                drawn.Length.ShouldBe(count / 2, "every second one");
                outlined.ShouldBeFalse();
                break;
        }
    }

    /// <summary>
    /// §5: the 45° turn is taken as soon as the room takes a line set slantwise, and the band under the plot is
    /// the slanted label's height.
    /// </summary>
    [Fact]
    public void Slanted_labels_keep_free_what_they_are_high()
    {
        const string Label = "Department number";
        string[] labels = [.. Enumerable.Repeat(Label, 12)];
        ChartSeries series = Named(labels, [.. Enumerable.Repeat(10.0, 12)]);

        IrRect plot = PlotRect(Paint(Chart(ColumnPlot() with { Series = [series] }, Axes())));

        using var level = new ChartRendererTests();
        IrTextOp text = Text(level.Paint(Chart(ColumnPlot(), Axes()) with { Title = Unbold(Label) }), Label);
        double high = (Advance(text) + Line10) * Math.Sqrt(0.5);
        (plot.Y + plot.H).ShouldBe(FrameBottom - 6.5 - UnderGap - high, 0.01);
    }

    /// <summary>
    /// §5: words that fit their slots are wrapped over as many lines as they take — five here — and a label that
    /// is turned is cut, with an ellipsis nothing is kept free for, where it would take more than half of what
    /// the chart has for the plot and its labels together.
    /// </summary>
    [Fact]
    public void A_label_may_take_half_of_the_charts_height_and_no_more()
    {
        const string Words = "alpha beta gamma delta zeta theta";
        ChartSeries wrapped = Named([.. Enumerable.Repeat(Words, 8)], [.. Enumerable.Repeat(10.0, 8)]);
        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [wrapped] }, Axes()));
        ops.OfType<IrTextOp>().Count(static op => !IsNumber(op.Unicode)).ShouldBe(8 * 5, "five lines to a label");
        IrRect plot = PlotRect(ops);
        (plot.Y + plot.H).ShouldBe(FrameBottom - 6.5 - UnderGap - (5.0 * Line10), 0.001);

        // 218 pt from the title's room to the edge: 109 for a label at 45°, so 141.9 along its line.
        const string Long = "Payments received from customers in the northern region of the country";
        using var turned = new ChartRendererTests();
        ops = turned.Paint(Chart(ColumnPlot() with { Series = [Named([.. Enumerable.Repeat(Long, 12)], [.. Enumerable.Repeat(10.0, 12)])] }, Axes()));
        plot = PlotRect(ops);
        double taken = FrameBottom - 6.5 - UnderGap - (plot.Y + plot.H);
        taken.ShouldBeLessThan(109.0);
        using var level = new ChartRendererTests();
        IrTextOp kept = Text(level.Paint(Chart(ColumnPlot(), Axes()) with { Title = Unbold("Payments received from") }), "Payments received from");
        taken.ShouldBe((Advance(kept) + Line10) * Math.Sqrt(0.5), 0.01, "the words that fit, without the ellipsis");
    }

    /// <summary>
    /// §5: categories that would need more lines than that are turned, where Excel prints them over each other —
    /// and the report says so.
    /// </summary>
    [Fact]
    public void Categories_of_too_many_lines_are_turned_and_named()
    {
        const string Words = "alpha beta gamma delta epsilon zeta theta iota kappa lambda omicron sigma";
        ChartSeries series = Named([.. Enumerable.Repeat(Words, 9)], [.. Enumerable.Repeat(10.0, 9)]);

        Paint(Chart(ColumnPlot() with { Series = [series] }, Axes())).OfType<IrTextOp>().ShouldAllBe(static op => IsNumber(op.Unicode));

        FeatureEntry axis = Report().Features.Single(static entry => entry.Id == Features.F_CHT_AxisCategory);
        axis.Status.ShouldBe(FeatureStatus.Approximated);
        axis.Detail.ShouldNotBeNull().ShouldContain("turned");
    }

    /// <summary>§4.5: a layout whose numbers are no place on or about a chart is none, for the plot, the title and the legend.</summary>
    [Fact]
    public void A_layout_of_impossible_numbers_moves_nothing()
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with { Title = StyledTitle("still"), Legend = RightLegend() };
        IReadOnlyList<IrOp> plain = Paint(chart);
        var layout = new ManualLayout(LayoutTarget.Inner, -1e308, 1e300, 1e308, double.MaxValue, LayoutMode.Edge, LayoutMode.Edge, null, null);

        using var other = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = other.Paint(WithPlotLayout(chart, layout) with
        {
            Title = chart.Title! with { Layout = layout },
            Legend = chart.Legend! with { Layout = layout },
        });

        PlotRect(ops).ShouldBe(PlotRect(plain));
        Text(ops, "still").XPt.ShouldBe(Text(plain, "still").XPt, 0.001);
        Text(ops, "first").XPt.ShouldBe(Text(plain, "first").XPt, 0.001);
        other.Report().Warnings.ShouldContain(static warning => warning.Code == ChartWarnings.ManualLayoutIgnored);
    }

    /// <summary>
    /// §5: a category beside horizontal bars wraps at half of what the chart has beside the title and the
    /// legend, less half of the last value label, over as many lines as its slot takes — the lines centred on
    /// each other, the widest at the axis — and is cut with an ellipsis past them. The axis's title takes the half
    /// of its line from it, and not of the gaps about it (measured).
    /// </summary>
    [Fact]
    public void Long_labels_beside_bars_wrap_and_are_cut()
    {
        const string Label = "Payments received from customers in the northern region of the country";
        ChartPlot Of(int count) => ColumnPlot() with
        {
            BarDir = BarDirection.Bar,
            Series = [Named([.. Enumerable.Repeat(Label, count)], [.. Enumerable.Repeat(10.0, count)])],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(Of(2), Axes()));
        IrRect plot = PlotRect(ops);
        List<IrTextOp> lines = [.. ops.OfType<IrTextOp>().Where(static op => !IsNumber(op.Unicode))];
        string.Join(' ', lines.Take(lines.Count / 2).Select(static op => op.Unicode)).ShouldBe(Label, "every word is there");
        double last = Advance(Text(ops, "12"));
        double cap = (338.0 - (last / 2.0) - 2.0) / 2.0;
        lines.ShouldAllBe(op => Advance(op) <= cap);
        double widest = lines.Max(Advance);
        plot.X.ShouldBe(FrameLeft + 6.5 + widest + SideGap, 0.001);
        lines.ShouldAllBe(op => Math.Abs(op.XPt + (Advance(op) / 2.0) - (plot.X - SideGap - (widest / 2.0))) < 0.001);
        (lines[1].YBaselinePt - lines[0].YBaselinePt).ShouldBe(Line10, 0.001);

        using var many = new ChartRendererTests();
        ops = many.Paint(Chart(Of(14), Axes()));
        lines = [.. ops.OfType<IrTextOp>().Where(static op => !IsNumber(op.Unicode))];
        lines.Count.ShouldBe(14, "one line each");
        lines.ShouldAllBe(static op => op.Unicode == "Payments received from customers in…");

        // Letters without a break fill a line to within one of them.
        ChartPlot letters = Of(2) with { Series = [Named([new string('l', 400), "B"], [10.0, 10.0])] };
        double Widest(ChartTitle? title)
        {
            using var one = new ChartRendererTests();
            return one.Paint(Chart(letters, [Axes()[0] with { Title = title }, Axes()[1]]))
                .OfType<IrTextOp>().Where(static op => op.Unicode.StartsWith("ll", StringComparison.Ordinal)).Max(Advance);
        }

        const double Letter = 2.3;
        Widest(null).ShouldBeInRange(cap - Letter, cap);
        Widest(StyledTitle("Region")).ShouldBeInRange(cap - (Line10 / 2.0) - Letter, cap - (Line10 / 2.0));
    }

    /// <summary>
    /// §5: a line beside bars is half of what the chart has there, less 2 pt: a chart with room for a label of one
    /// word has it on one line, and one a point narrower breaks it.
    /// </summary>
    /// <remarks>
    /// Nothing but the category labels is beside or under these bars, so the chart's width is the two insets of
    /// 11 pt, the 2 pt, and twice the label.
    /// </remarks>
    [Fact]
    public void A_line_beside_bars_is_half_the_chart_less_two_points()
    {
        const string Label = "Donaudampfschifffahrt";
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named([Label, "B"], [10.0, 5.0])] };
        ChartSpace chart = Chart(bars, [Axes()[0], Axes()[1] with { TickLabelPosition = TickLabelPosition.None }]);
        double whole = 22.0 + 2.0 + (2.0 * Advance(Text(PaintIn(360.0, 240.0, chart), Label)));

        string[] Lines(double width)
        {
            using var one = new ChartRendererTests();
            return [.. one.PaintIn(width, 240.0, chart).OfType<IrTextOp>().Select(static op => op.Unicode)];
        }

        Lines(whole + 0.5).ShouldBe([Label, "B"]);
        Lines(whole - 0.5).ShouldBe([Label[..^1], Label[^1..], "B"]);
    }

    // ------------------------------------------------------------- the marks ---

    /// <summary>
    /// §5 step 7: an axis that leaves out every n-th label for want of room keeps the minor marks it had: five to
    /// the unit it was divided by, and none only where a label's own mark is.
    /// </summary>
    [Fact]
    public void An_axis_with_fewer_labels_keeps_its_minor_marks()
    {
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named(["A", "B"], [95_000_000.0, 47_500_000.0])] };
        IReadOnlyList<ChartAxis> axes = [Axes()[0], Axes()[1] with { MinorTickMark = TickMark.Outside }];

        IReadOnlyList<IrOp> ops = PaintIn(280.0, 120.0, Chart(bars, axes));

        // 0 to 100 million by 20, of which 0, 40 and 80 have a label: a minor mark is every 4 million.
        ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(IsNumber).ShouldBe(["0", "40000000", "80000000"]);
        IrRect plot = PlotOf(ops);
        double[] minor =
        [
            .. ops.OfType<IrLineOp>()
                .Where(static op => op.X1 == op.X2 && Math.Abs(op.Y2 - op.Y1 - 2.35) < 1e-9)
                .Select(op => (op.X1 - plot.X) / plot.W * 25.0),
        ];
        minor.ShouldBe([.. Enumerable.Range(1, 25).Where(static at => at % 10 != 0).Select(static at => (double)at)], 0.001);
    }

    /// <summary>§5: a major mark is 3.15 pt long and a minor one 2.35, on the side or the sides its token says.</summary>
    [Theory]
    [InlineData(TickMark.Outside, 3.15, 0.0)]
    [InlineData(TickMark.Inside, 0.0, 3.15)]
    [InlineData(TickMark.Cross, 3.15, 3.15)]
    public void A_mark_is_as_long_as_it_is_measured(TickMark mark, double outward, double inward)
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { MajorTickMark = TickMark.None },
            Axes()[1] with { MajorTickMark = mark, MinorTickMark = TickMark.Inside, Scaling = new AxisScaling(0.0, 30.0, null, false), MajorUnit = 10.0 },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), axes));
        IrRect plot = PlotRect(ops);
        List<IrLineOp> marks = [.. ops.OfType<IrLineOp>().Where(static op => op.Y1 == op.Y2 && Math.Abs(op.X2 - op.X1) < 10.0)];

        List<IrLineOp> major = [.. marks.Take(4)];
        major.ShouldAllBe(op => Math.Abs(op.X1 - (plot.X - outward)) < 1e-9 && Math.Abs(op.X2 - (plot.X + inward)) < 1e-9);

        // Five minor units in a major one, none where a major mark is.
        List<IrLineOp> minor = [.. marks.Skip(4)];
        minor.Count.ShouldBe(12);
        minor.ShouldAllBe(op => Math.Abs(op.X1 - plot.X) < 1e-9 && Math.Abs(op.X2 - (plot.X + 2.35)) < 1e-9);
        (major[0].Y1 - minor[0].Y1).ShouldBe(plot.H / 15.0, 0.001);
    }

    /// <summary>§5: an axis whose line is switched off has no marks either, and keeps its labels.</summary>
    [Fact]
    public void An_axis_without_a_line_has_no_marks()
    {
        var none = new LineStyle(null, null, NoLine: true, false, false);
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { Line = none, MajorTickMark = TickMark.Cross },
            Axes()[1] with { Line = none, MajorTickMark = TickMark.Outside, MinorTickMark = TickMark.Outside, MajorGridlines = false },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), axes));

        ops.OfType<IrLineOp>().ShouldBeEmpty();
        Text(ops, "cat0").ShouldNotBeNull();
    }

    /// <summary>
    /// §5: minor gridlines stand between the major ones, under them, in the theme's dk1 at half tint; a
    /// category's stand in the middle of its slot.
    /// </summary>
    [Fact]
    public void Minor_gridlines_are_drawn_under_the_major_ones()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { MinorGridlines = true },
            Axes()[1] with { MinorGridlines = true, MajorGridlines = true, Scaling = new AxisScaling(0.0, 30.0, null, false), MajorUnit = 10.0 },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), axes));
        IrRect plot = PlotRect(ops);
        uint grey = Rgba.FromRgb(188, 188, 188).Value;

        List<IrLineOp> minor = [.. ops.OfType<IrLineOp>().Where(op => op.Rgba == grey)];
        minor.Count(static op => op.Y1 == op.Y2).ShouldBe(12);
        minor.Where(static op => op.X1 == op.X2).Select(static op => op.X1)
            .ShouldBe([plot.X + (plot.W / 6.0), plot.X + (plot.W / 2.0), plot.X + (5.0 * plot.W / 6.0)], 0.001);
        int firstMajor = FirstIndex(ops, static op => op is IrLineOp { Rgba: 0x000000FFu } line && line.Y1 == line.Y2);
        FirstIndex(ops, op => op is IrLineOp line && line.Rgba == grey).ShouldBeLessThan(firstMajor);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Gridlines).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.MinorGridlinesNotRendered);
    }

    /// <summary>§5: a minor unit that puts more marks on the axis than it has points is not drawn, and W4011 says so once.</summary>
    [Fact]
    public void Minor_marks_too_dense_to_draw_are_reported()
    {
        IReadOnlyList<ChartAxis> axes = [Axes()[0], Axes()[1] with { MinorTickMark = TickMark.Outside, MinorGridlines = true, MinorUnit = 1e-6 }];

        Plan(Chart(ColumnPlot(), axes)).ShouldNotBeNull().OpCount.ShouldBeLessThan(200);

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.MinorGridlinesNotRendered).ShouldBe(1);
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Approximated);
    }

    // --------------------------------------------------- units, points, layout ---

    /// <summary>
    /// §5: <c>c:dispUnits</c> divides the labels, and its label stands turned beside the axis's upper end, in a
    /// band of its own between the axis's title and its labels.
    /// </summary>
    [Fact]
    public void Display_units_divide_the_labels_and_are_named_beside_the_axis()
    {
        ChartAxis value = Axes()[1] with { DisplayUnits = new DisplayUnits(1000.0, "Thousands", null) };
        ChartPlot plot = OneSeries([10_000.0, 20_000.0, 30_000.0]);

        IReadOnlyList<IrOp> plain = Paint(Chart(plot, [Axes()[0], value]));
        Text(plain, "35").ShouldNotBeNull();
        double left = PlotRect(plain).X;

        using var labelled = new ChartRendererTests();
        var units = new ChartTitle(null, false, null, null);
        IReadOnlyList<IrOp> ops = labelled.Paint(Chart(plot, [Axes()[0], value with { DisplayUnits = new DisplayUnits(1000.0, "Thousands", units) }]));
        PlotRect(ops).X.ShouldBe(left + Line10 + 9.05, 0.001);

        using var level = new ChartRendererTests();
        ChartPlot bars = plot with { BarDir = BarDirection.Bar };
        ops = level.Paint(Chart(bars, [Axes()[0], value with { DisplayUnits = new DisplayUnits(1000.0, "Thousands", units) }]));
        IrTextOp label = Text(ops, "Thousands");
        IrRect rect = PlotRect(ops);
        (label.XPt + Advance(label)).ShouldBe(rect.X + rect.W - 3.05, 0.001);
    }

    /// <summary>
    /// §5: <c>c:crossBetween="midCat"</c> puts the first and the last category on the plot's two edges — and a
    /// marker there is drawn whole, over the axis, while one of a point past the scale is not drawn.
    /// </summary>
    [Fact]
    public void Points_on_the_plots_edge_have_whole_markers()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0],
            Axes()[1] with { CrossBetween = CrossBetween.MidCat, Scaling = new AxisScaling(0.0, 20.0, null, false) },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(Line(0, "edge", [0.0, 10.0, 30.0, 20.0], Circle())), axes));
        IrRect plot = PlotRect(ops);

        List<IrFillPathOp> circles = Circles(ops, Accent1);
        circles.Select(CircleCentreX).ShouldBe([plot.X, plot.X + (plot.W / 3.0), plot.X + plot.W], 0.001, "30 is over the axis's 20");
        int marker = FirstIndex(ops, op => ReferenceEquals(op, circles[0]));
        ops.Take(marker).Count(static op => op is IrSaveOp).ShouldBe(ops.Take(marker).Count(static op => op is IrRestoreOp), "outside every clip");
        LastIndex(ops, static op => op is IrLineOp).ShouldBeLessThan(marker, "over the axes");
    }

    /// <summary>
    /// §4.5: an <c>outer</c> layout includes the labels — the topmost value label's upper half with them — and
    /// the categories are fitted to the stated plot's width, not to the automatic one.
    /// </summary>
    [Fact]
    public void A_stated_plot_rectangle_holds_its_labels()
    {
        ChartSpace chart = Chart(ColumnPlot() with { Series = [Named(["two words", "two words", "two words"], [1.0, 2.0, 3.0])] }, Axes());
        var layout = new ManualLayout(LayoutTarget.Outer, 0.1, 0.2, 0.4, 0.6, LayoutMode.Edge, LayoutMode.Edge, null, null);

        IReadOnlyList<IrOp> ops = Paint(WithPlotLayout(chart, layout));
        IrRect plot = PlotRect(ops);
        IrTextOp top = Text(ops, "3.5");
        plot.X.ShouldBe(FrameLeft + 36.0 + Advance(top) + SideGap, 0.001);
        plot.Y.ShouldBe(FrameTop + 48.0 + (Line10 / 2.0), 0.001);
        (plot.X + plot.W).ShouldBe(FrameLeft + 36.0 + 144.0, 0.001);
        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "two").ShouldBe(3, "wrapped to the slots of this plot");
        (plot.Y + plot.H).ShouldBe(FrameTop + 48.0 + 144.0 - (2.0 * Line10) - UnderGap, 0.001);

        // Any mode but `edge` counts from where a plot of that size would stand by itself: in the middle.
        using var moved = new ChartRendererTests();
        IrRect inner = PlotRect(moved.Paint(WithPlotLayout(chart, layout with { Target = LayoutTarget.Inner, XMode = null, YMode = LayoutMode.Factor, X = 0.1, Y = 0.0 })));
        inner.X.ShouldBe(FrameLeft + ((360.0 - 144.0) / 2.0) + 36.0, 0.001);
        inner.Y.ShouldBe(FrameTop + ((240.0 - 144.0) / 2.0), 0.001);

        // And a width whose mode is `edge` is where the right edge is.
        using var edges = new ChartRendererTests();
        inner = PlotRect(edges.Paint(WithPlotLayout(chart, layout with { Target = LayoutTarget.Inner, WMode = LayoutMode.Edge })));
        inner.W.ShouldBe(0.3 * 360.0, 0.001);
    }

    /// <summary>§4 step 6: the plot area is white where the file says nothing, and its own border goes over the gridlines.</summary>
    [Fact]
    public void The_plot_area_has_the_themes_background_and_the_border_it_states()
    {
        var navy = Rgba.FromRgb(0, 0, 128);
        ChartSpace chart = Chart(ColumnPlot(), [Axes()[0], Axes()[1] with { MajorGridlines = true }]);
        IReadOnlyList<IrOp> ops = Paint(chart with { PlotArea = chart.PlotArea with { Line = new LineStyle(navy, 1.5, false, false, false) } });

        ops.OfType<IrFillRectOp>().Skip(1).First().Rgba.ShouldBe(Rgba.White.Value);
        int border = LastIndex(ops, op => op is IrStrokePathOp stroke && stroke.Rgba == navy.Value);
        ((IrStrokePathOp)ops[border]).WidthPt.ShouldBe(1.5);
        ops.Take(border).OfType<IrLineOp>().ShouldNotBeEmpty("over the gridlines");
        ops.Skip(border).OfType<IrFillRectOp>().ShouldNotBeEmpty("under the bars");
    }

    /// <summary>§3.6: a curve counts with what it passes through: one that swings below zero takes the axis there.</summary>
    [Fact]
    public void A_curve_below_zero_takes_the_axis_with_it()
    {
        ChartSeries series = Line(0, "curve", [12.0, null, null, null, null, 14.0, 9.0]) with { Smooth = true };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()) with { DispBlanksAs = DisplayBlanks.Zero });

        Text(ops, "-2").ShouldNotBeNull();

        // And the stretch of blanks is flat between its second and its last but one.
        IrStrokePathOp curve = Polylines(ops, Accent1).Concat(ops.OfType<IrStrokePathOp>().Where(static op => op.Rgba == Accent1)).First();
        IrPathSeg flat = curve.Path[3];
        flat.Args.Where(static (_, at) => at % 2 == 1).Distinct().Count().ShouldBe(1);
    }

    // ------------------------------------------------------------- helpers ---

    private static ChartPlot OneSeries(double[] values) => ColumnPlot() with { Series = [Series(0, "only", values)] };

    private static ChartSeries Named(string[] labels, double[] values)
    {
        ChartSeries series = Series(0, "only", values);
        return series with
        {
            Categories = series.Categories! with { Points = [.. labels.Select(static (label, at) => new CachePoint(at, null, label, null))] },
        };
    }

    private static ChartSpace WithPlotLayout(ChartSpace chart, ManualLayout layout) =>
        chart with { PlotArea = chart.PlotArea with { Layout = layout } };

    private static ChartTitle StyledTitle(string text) =>
        new([new ChartTextRun(text, null) { HasParagraphDefaults = true }], Overlay: false, Layout: null, TxPr: null);

    private static ChartTitle Unbold(string text) => StyledTitle(text) with
    {
        Runs = [new ChartTextRun(text, new TextProps(null, 10.0, false, null, null, null, false, false)) { HasParagraphDefaults = true }],
    };

    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>The bundled face's ascent and line gap, above a baseline.</summary>
    private static double Ascent(IrTextOp op) => 0.95215 * op.SizePt;

    private static double Descent(IrTextOp op) => 0.26855 * op.SizePt;

    /// <summary>The y of the category axis: the last horizontal line across the plot, after the gridlines.</summary>
    private static double CategoryLine(IReadOnlyList<IrOp> ops, IrRect plot) =>
        ops.OfType<IrLineOp>().Last(op => op.Y1 == op.Y2 && Math.Abs(op.X2 - op.X1 - plot.W) < 0.001).Y1;

    private static IrRect[] Bars(IReadOnlyList<IrOp> ops) =>
        [.. ops.OfType<IrFillRectOp>().Where(static op => op.Rgba == Accent1).Select(static op => op.Rect)];
}
