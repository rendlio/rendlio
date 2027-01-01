using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.5's scatter family through <see cref="ChartRenderer.Plan"/> directly: the statuses the
/// report carries, the readings FS-05 <c>OPEN-39</c> records, and the bounds a hostile cache meets.
/// </summary>
public sealed partial class ChartRendererTests
{
    private const uint ScatterX = 3;

    private const uint ScatterY = 4;

    /// <summary>A scatter chart draws, and every construct it carries is <c>rendered</c>.</summary>
    [Fact]
    public void A_scatter_chart_is_planned_and_reports_each_construct_at_the_status_it_was_drawn_at()
    {
        ChartPlan plan = Plan(ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [1, 2, 3], [4, 5, 6], Symbol("square")))])).ShouldNotBeNull();
        plan.OpCount.ShouldBeGreaterThan(0);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);

        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal)).ShouldBeEmpty();

        // Two value axes are the plot's own pair: §12's secondary-axis proxy counts axis elements,
        // and two is not more than two.
        report.Features.Any(static entry => entry.Id == Features.F_CHT_SecondaryAxis).ShouldBeFalse();
    }

    /// <summary>FS-05 OPEN-39(f): the pair's first <c>c:axId</c> is the horizontal axis, the second the vertical.</summary>
    [Fact]
    public void The_first_axis_of_the_pair_is_x_and_the_second_is_y()
    {
        ChartSeries point = ScatterSeriesOf(0, [2], [8], Symbol("square"));
        IReadOnlyList<ChartAxis> axes = [ValueAxisOf(ScatterX, ScatterY, min: 0, max: 10), ValueAxisOf(ScatterY, ScatterX, min: 0, max: 100)];

        (double X, double Y) normal = SingleMarkerCentre(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, point)], axes));
        (double X, double Y) swapped = SingleMarkerCentre(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, point) with { AxisIds = [ScatterY, ScatterX] }], axes));

        // In the file's order x = 2 is on the 0 … 10 axis, a fifth of the way across, and y = 8 on
        // the 0 … 100 one, near the bottom. Reversed, the 0 … 100 axis is horizontal and the
        // 0 … 10 one vertical: the same point sits near the left and four fifths of the way up.
        normal.X.ShouldBeGreaterThan(swapped.X);
        normal.Y.ShouldBeGreaterThan(swapped.Y);
    }

    /// <summary>
    /// FS-05 OPEN-39(g): a scatter whose horizontal axis is a category axis takes the ordinals, and
    /// the axis and the family both say so.
    /// </summary>
    [Fact]
    public void A_category_x_axis_places_the_points_at_the_ordinals_and_reports_the_reading()
    {
        ChartSpace chart = ScatterChart(
            [ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [500, 100, 300], [1, 2, 3], Symbol("square")))],
            [CategoryAxisOf(ScatterX, ScatterY, AxisKind.Category), ValueAxisOf(ScatterY, ScatterX)]);

        ChartPlan plan = Plan(chart).ShouldNotBeNull();
        CompatibilityReport report = Report();

        FeatureEntry scatter = report.Features.Single(static entry => entry.Id == Features.F_CHT_Scatter);
        scatter.Status.ShouldBe(FeatureStatus.Approximated);
        scatter.Detail.ShouldNotBeNull().ShouldContain("placed at 1, 2, 3");
        Status(report, Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Approximated);

        // The numeric cache is not read: three points at x = 1, 2, 3, evenly spaced and in order.
        List<double> xs = [.. MarkerCentres(plan).Select(static centre => centre.X)];
        xs.Count.ShouldBe(3);
        (xs[1] - xs[0]).ShouldBe(xs[2] - xs[1], 0.001);
        xs[1].ShouldBeGreaterThan(xs[0]);
    }

    /// <summary>The same reading for a date axis, and §5.2's M1S W4017 beside it.</summary>
    [Fact]
    public void A_date_x_axis_takes_the_ordinals_and_raises_W4017()
    {
        Plan(ScatterChart(
            [ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [45000, 45001], [1, 2], null))],
            [CategoryAxisOf(ScatterX, ScatterY, AxisKind.Date), ValueAxisOf(ScatterY, ScatterX)])).ShouldNotBeNull();

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.DateAxisTreatedAsCategory).ShouldBe(1);
        Status(report, Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Approximated);
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>§3.5's string <c>c:xVal</c>: ordinals and W4009, once per series that asks.</summary>
    [Fact]
    public void A_string_x_cache_and_a_missing_one_each_raise_W4009_once()
    {
        ChartSeries text = ScatterSeriesOf(0, null, [1, 2, 3], null) with
        {
            XValues = new DataRef(true, false, false, 3, null, [new CachePoint(0, null, "a", null), new CachePoint(1, null, "b", null), new CachePoint(2, null, "c", null)]),
        };
        ChartSeries missing = ScatterSeriesOf(1, null, [3, 2, 1], null);

        Plan(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, text, missing)])).ShouldNotBeNull();

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.CategoriesCoercedToOrdinals).ShouldBe(2);
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// §3.5: <c>c:scatterStyle</c> decides nothing — under every one of its values, an unknown one and none
    /// at all, a series draws its line and its markers, and nothing is reported.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(ScatterStyle.Marker)]
    [InlineData(ScatterStyle.Line)]
    [InlineData(ScatterStyle.LineMarker)]
    [InlineData(ScatterStyle.Smooth)]
    [InlineData(ScatterStyle.SmoothMarker)]
    [InlineData(ScatterStyle.None)]
    [InlineData(ScatterStyle.Unknown)]
    public void The_scatter_style_is_not_read(ScatterStyle? style)
    {
        ChartPlan plan = Plan(ScatterChart([ScatterPlotOf(style, ScatterSeriesOf(0, [1, 2, 3], [3, 1, 2], null))])).ShouldNotBeNull();

        SeriesPolylines(plan).ShouldHaveSingleItem().Path.Count.ShouldBe(3);
        MarkerCentres(plan).Count.ShouldBe(3, "the series states none, so §8's cycle at index 0");
        Status(Report(), Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§3.5: a symbol of <c>none</c> is what leaves a series its line alone.</summary>
    [Fact]
    public void A_series_whose_symbol_is_none_draws_its_line_alone()
    {
        ChartPlan plan = Plan(ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [1, 2, 3], [3, 1, 2], Symbol("none")))])).ShouldNotBeNull();

        SeriesPolylines(plan).ShouldHaveSingleItem();
        MarkerCentres(plan).ShouldBeEmpty();
    }

    /// <summary>§3.5: a series that switches its line off with <c>a:noFill</c> draws markers alone.</summary>
    [Fact]
    public void A_series_whose_line_is_switched_off_draws_markers_alone()
    {
        ChartSeries series = ScatterSeriesOf(0, [1, 2, 3], [3, 1, 2], Symbol("diamond")) with
        {
            Line = new LineStyle(null, 2.0, NoLine: true, UnappliedTransforms: false, SubstitutedSystemColor: false),
        };

        ChartPlan plan = Plan(ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, series)])).ShouldNotBeNull();

        SeriesPolylines(plan).ShouldBeEmpty();
        MarkerCentres(plan).Count.ShouldBe(3);
        Status(Report(), Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>FS-05 OPEN-33 and OPEN-34: error bars and a trendline are not drawn, and the scatter row says so.</summary>
    [Fact]
    public void Error_bars_and_trendlines_are_reported_on_the_scatter_row()
    {
        ChartSeries series = ScatterSeriesOf(0, [1, 2], [2, 1], null) with { Decorations = ["errBars", "errBars", "trendline"] };

        Plan(ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, series)])).ShouldNotBeNull();

        CompatibilityReport report = Report();
        FeatureEntry scatter = report.Features.Single(static entry => entry.Id == Features.F_CHT_Scatter);
        scatter.Status.ShouldBe(FeatureStatus.Approximated);
        scatter.Detail.ShouldNotBeNull().ShouldContain("error bars (c:errBars)");

        // FS-05's table has no code for either, and none is invented.
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    /// <summary>§6's <c>span</c>: the plotted neighbours are joined across a blank point.</summary>
    [Fact]
    public void Span_joins_the_neighbours_across_a_blank_point()
    {
        ChartSpace gap = ScatterChart([ScatterPlotOf(ScatterStyle.Line, ScatterSeriesOf(0, [1, 2, 3, 4], [1, null, 3, 4], null))]);

        SeriesPolylines(Plan(gap).ShouldNotBeNull()).Select(static op => op.Path.Count).ShouldBe([2], "gap: idx 0 is a run of one and draws no segment");
        SeriesPolylines(Plan(gap with { DispBlanksAs = DisplayBlanks.Span }).ShouldNotBeNull())
            .Select(static op => op.Path.Count)
            .ShouldBe([3], "span: one run through the three plotted points");
    }

    /// <summary>
    /// §6's <c>zero</c> puts 0 in the place of a blank y and of a blank x, and a point with neither stands at the
    /// corner (measured). Points next to each other that stand there are one: nothing in the file pays for each of them.
    /// </summary>
    [Fact]
    public void Zero_substitutes_a_blank_x_and_a_blank_y()
    {
        ChartSeries series = ScatterSeriesOf(0, [1010, 1020, null, 1040, null, null, null, 1050, null, null], [1030, null, 1030, 1040, null, null, null, 1050, null, null], null);
        ChartSpace chart = ScatterChart([ScatterPlotOf(ScatterStyle.Line, series)]) with { DispBlanksAs = DisplayBlanks.Zero };

        IReadOnlyList<IrOp> ops = Paint(chart);
        IrStrokePathOp line = Polylines(ops, Accent1).ShouldHaveSingleItem();

        line.Path.Count.ShouldBe(7);
        double left = line.Path[2].Args[0];
        double foot = line.Path[1].Args[1];
        line.Path[4].Args[0].ShouldBe(left, "the three with neither, as one");
        line.Path[4].Args[1].ShouldBe(foot);
        line.Path[6].Args[0].ShouldBe(left, "and the two at the end");
        line.Path[6].Args[1].ShouldBe(foot);
        left.ShouldBe(PlotRect(ops).X, 0.001, "the x axis begins at 0");
        line.Path[0].Args[0].ShouldBeGreaterThan(left + 100.0);
        line.Path[2].Args[1].ShouldBeLessThan(foot - 50.0, "a point without an x keeps its y");
    }

    /// <summary>
    /// FS-05 OPEN-39(l): over an ordinal x, §6's <c>zero</c> substitutes every blank below the
    /// declared count — written as a stretch's two ends, its markers thinned to the plot's width.
    /// </summary>
    [Fact]
    public void Zero_over_a_declared_count_costs_the_cache_and_the_plot_width_and_no_more()
    {
        // Two hundred million points declared, three cached, no c:xVal: ordinal x.
        ChartSeries series = ScatterSeriesOf(0, null, [], Symbol("square")) with
        {
            YValues = new DataRef(true, true, false, 200_000_000, null, [new CachePoint(0, 5, null, null), new CachePoint(1_000, 7, null, null), new CachePoint(199_999_999, 2, null, null)]),
        };
        ChartSpace chart = ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, series)]) with { DispBlanksAs = DisplayBlanks.Zero };

        ChartPlan plan = Plan(chart).ShouldNotBeNull();

        // One polyline: the three cached points and the two ends of each stretch of zeros.
        IrStrokePathOp line = SeriesPolylines(plan).ShouldHaveSingleItem();
        line.Path.Count.ShouldBeLessThanOrEqualTo(9);

        // The markers are bounded by the frame, not by the count: two closer than a point are one.
        MarkerCentres(plan).Count.ShouldBeLessThan(1_000);

        FeatureEntry markers = Report().Features.Single(static entry => entry.Id == Features.F_CHT_Markers);
        markers.Status.ShouldBe(FeatureStatus.Approximated);
        markers.Detail.ShouldNotBeNull().ShouldContain("every n-th ordinal");
    }

    /// <summary>
    /// FS-05 OPEN-39(l) on an axis so long that the ordinals of a point's width are more than a whole number
    /// holds: the chart is drawn, on .NET 8 too, where such a number turns negative when it is cast.
    /// </summary>
    /// <param name="statedMax">The end the x axis states, or null where the values set it.</param>
    /// <param name="farX">An x of the second series, which has x values.</param>
    [Theory]
    [InlineData(1e30, 3.0)]
    [InlineData(null, 1e30)]
    public async Task Zero_over_an_ordinal_x_is_drawn_on_an_axis_of_any_length(double? statedMax, double farX)
    {
        ChartSeries blanks = ScatterSeriesOf(0, null, [1, null, 3, null, 5], Symbol("square"));
        ChartSeries far = ScatterSeriesOf(1, [1, 2, farX], [1, 2, 3], Symbol("square"));
        ChartAxis[] axes = [ValueAxisOf(ScatterX, ScatterY, max: statedMax), ValueAxisOf(ScatterY, ScatterX)];
        ChartSpace chart = ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, blanks, far)], axes) with { DispBlanksAs = DisplayBlanks.Zero };

        // On a thread of its own and with a limit: a walk that never ends is a failure here, not a hung run.
        ChartPlan? plan = await Task.Factory
            .StartNew(() => Plan(chart), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
            .WaitAsync(TimeSpan.FromSeconds(20));

        // The three points of the first series and the three of the second. The two zeros between them are
        // less than a point from the first marker, so they draw none, and the report says so.
        MarkerCentres(plan.ShouldNotBeNull()).Count.ShouldBe(6);
        FeatureEntry markers = Report().Features.Single(static entry => entry.Id == Features.F_CHT_Markers);
        markers.Status.ShouldBe(FeatureStatus.Approximated);
        markers.Detail.ShouldNotBeNull().ShouldContain("every n-th ordinal");
    }

    /// <summary>FS-05 OPEN-39(j): a value far outside an explicit scale is held, and the hold is reported.</summary>
    [Fact]
    public void A_value_far_outside_an_explicit_scale_is_held_and_reported()
    {
        ChartSpace chart = ScatterChart(
            [ScatterPlotOf(ScatterStyle.Line, ScatterSeriesOf(0, [1, 2, 3], [5, 1e300, 5], null))],
            [ValueAxisOf(ScatterX, ScatterY, min: 0, max: 10), ValueAxisOf(ScatterY, ScatterX, min: 0, max: 10)]);

        IrStrokePathOp line = SeriesPolylines(Plan(chart).ShouldNotBeNull()).ShouldHaveSingleItem();
        line.Path.SelectMany(static segment => segment.Args).ShouldAllBe(static value => double.IsFinite(value));

        FeatureEntry scatter = Report().Features.Single(static entry => entry.Id == Features.F_CHT_Scatter);
        scatter.Status.ShouldBe(FeatureStatus.Approximated);
        scatter.Detail.ShouldNotBeNull().ShouldContain("within a millionth of the plot");
    }

    /// <summary>
    /// §5: the horizontal axis crosses the vertical at its zero — interior when zero is inside the scale —
    /// and its labels, <c>nextTo</c>, go with it.
    /// </summary>
    [Fact]
    public void The_horizontal_axis_line_crosses_at_the_vertical_scales_zero()
    {
        ChartPlan plan = Plan(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [1, 2, 3], [-5, 5, 2], null))])).ShouldNotBeNull();
        IReadOnlyList<IrOp> ops = Ops(plan);
        IrRect plot = PlotRect(ops);

        // −5 … 5 snaps to −6 … 6, so y(0) is the plot's middle — and the axis line is drawn there,
        // across the whole plot, in §7's axis colour.
        double middle = plot.Y + (plot.H / 2.0);
        ops.OfType<IrLineOp>()
            .Count(op => Math.Abs(op.Y1 - middle) < 0.001 && Math.Abs(op.Y2 - middle) < 0.001
                && Math.Abs(op.X1 - plot.X) < 0.001 && Math.Abs(op.X2 - (plot.X + plot.W)) < 0.001)
            .ShouldBe(1);

        // The labels are just under the interior line, not below the plot.
        // (The horizontal axis runs 0 … 3.5 at 0.5 and the vertical −6 … 6 at 2, so these three are
        // the horizontal axis's alone.)
        List<IrTextOp> horizontal = [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode is "0.5" or "1" or "3")];
        horizontal.Count.ShouldBe(3);
        horizontal.ShouldAllBe(op => op.YBaselinePt > middle && op.YBaselinePt < middle + 25.0);
    }

    /// <summary>§4.4: a deleted axis draws no line and no labels, keeps no band and keeps its scale.</summary>
    [Fact]
    public void A_deleted_vertical_axis_drops_its_band_and_keeps_its_scale()
    {
        IReadOnlyList<ChartAxis> axes = [ValueAxisOf(ScatterX, ScatterY), ValueAxisOf(ScatterY, ScatterX, min: -100, max: 50, deleted: true)];
        ChartPlan plan = Plan(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [1], [-25], Symbol("square")))], axes)).ShouldNotBeNull();
        IReadOnlyList<IrOp> ops = Ops(plan);
        IrRect plot = PlotRect(ops);

        // No band: the plot starts at §4 step 1's 11 pt inset and half of the first label under it.
        IrTextOp zero = ops.OfType<IrTextOp>().First(static op => op.Unicode == "0");
        plot.X.ShouldBe(21.0 + (zero.Glyphs.Sum(static glyph => glyph.AdvPt) / 2.0), 0.001);

        // The explicit −100 … 50 still maps the point: −25 sits half-way up.
        (double _, double y) = MarkerCentres(plan).ShouldHaveSingleItem();
        y.ShouldBe(plot.Y + (plot.H / 2.0), 0.001);
    }

    /// <summary>FS-05 OPEN-39(h): one family per chart — a bar plot on the scatter's pair is reported, not drawn.</summary>
    [Fact]
    public void A_bar_plot_on_the_scatter_plots_pair_is_reported_and_not_drawn()
    {
        ChartPlot bars = ColumnPlot() with { AxisIds = [ScatterX, ScatterY] };
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [1, 2], [3, 4], null));

        ChartPlan plan = Plan(ScatterChart([scatter, bars])).ShouldNotBeNull();
        plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000))
            .OfType<IrFillRectOp>()
            .Count(static op => op.Rect.W > 5.0 && op.Rgba != Rgba.White.Value)
            .ShouldBe(0, "no bar is drawn");

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
        FeatureEntry column = report.Features.Single(static entry => entry.Id == Features.F_CHT_ColumnClustered);
        column.Status.ShouldBe(FeatureStatus.Unsupported);
        column.Detail.ShouldNotBeNull().ShouldContain("this one is not drawn");

        // Not W4002: the family is supported, and the omission is the pairing's.
        report.Warnings.Any(static warning => warning.Code == ChartWarnings.ChartTypeNotSupported).ShouldBeFalse();
    }

    /// <summary>§3.5: a scatter on the bars' own pair stands among the categories, x = 1 in the middle of the first slot.</summary>
    [Fact]
    public void A_scatter_plot_on_the_bar_plots_pair_stands_among_the_categories()
    {
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(2, [1, 2.5], [3, 4], Symbol("square"))) with { AxisIds = [1, 2] };

        ChartPlan plan = Plan(Chart(ColumnPlot(), Axes()) with { PlotArea = new PlotArea(null, [ColumnPlot(), scatter], Axes(), null, null) }).ShouldNotBeNull();

        IrRect rect = PlotRect(plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300)));
        double slot = rect.W / 3.0;
        MarkerCentres(plan).Select(static centre => centre.X).ShouldBe([rect.X + (0.5 * slot), rect.X + (2.0 * slot)], 0.001);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>Two scatter plots on one pair are both drawn, each axis scaled over the two.</summary>
    [Fact]
    public void A_second_scatter_plot_on_the_same_pair_is_drawn_beside_the_first()
    {
        ChartPlot first = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [1, 2], [3, 4], Symbol("square")));
        ChartPlot second = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(1, [5, 6], [7, 8], Symbol("square")));

        ChartPlan plan = Plan(ScatterChart([first, second])).ShouldNotBeNull();

        MarkerCentres(plan).Count.ShouldBe(4);
        Status(Report(), Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §3.6: a series that says nothing of <c>c:smooth</c> is straight in a workbook Excel 2007 saved last and
    /// a curve in any other; one that states 0 is straight in both.
    /// </summary>
    [Theory]
    [InlineData(false, "MCC")]
    [InlineData(true, "MLL")]
    public void A_series_that_states_no_smooth_depends_on_who_wrote_the_part(bool excel2007, string drawn)
    {
        ChartPlot plot = ScatterPlotOf(
            ScatterStyle.LineMarker,
            ScatterSeriesOf(0, [1, 2, 3], [3, 4, 1], null) with { Smooth = null },
            ScatterSeriesOf(1, [1, 2, 3], [4, 3, 5], null));
        ChartPlan plan = Plan(ScatterChart([plot]) with { LastEditedByExcel2007 = excel2007 }).ShouldNotBeNull();

        SeriesPolylines(plan).Select(static op => string.Concat(op.Path.Select(static seg => seg.Cmd))).ShouldBe([drawn, "MLL"]);
    }

    /// <summary>§12: a scatter that is left out, here on the axes of horizontal bars, has a curve by its series and not by its style.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(null, true)]
    public void A_scatter_that_is_left_out_names_a_curve_by_its_series_and_not_by_its_style(bool? smooth, bool named)
    {
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar };
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.SmoothMarker, ScatterSeriesOf(2, [1, 2], [3, 4], null) with { Smooth = smooth }) with { AxisIds = [1, 2] };
        Plan(Chart(bars, Axes()) with { PlotArea = new PlotArea(null, [bars, scatter], Axes(), null, null) }).ShouldNotBeNull();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Unsupported);
        report.Features.Any(static entry => entry.Id == Features.F_CHT_Smooth).ShouldBe(named);
    }

    /// <summary>§4.8: a series goes by its own <c>c:dLbls</c>, and by its plot's where it has none, in a plot that is left out too.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_scatter_that_is_left_out_names_labels_by_its_series_own_word(bool own, bool named)
    {
        var on = new DataLabels(
            Deleted: false,
            ShowLegendKey: false,
            ShowValue: true,
            ShowCategoryName: false,
            ShowSeriesName: false,
            ShowPercent: false,
            ShowBubbleSize: false,
            Position: null,
            Separator: null,
            NumberFormat: null,
            TxPr: null);
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar };
        DataLabels? word = own ? on with { ShowValue = false } : null;
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(2, [1, 2], [3, 4], null) with { Labels = word }) with { AxisIds = [1, 2], Labels = on };
        Plan(Chart(bars, Axes()) with { PlotArea = new PlotArea(null, [bars, scatter], Axes(), null, null) }).ShouldNotBeNull();

        Report().Features.Any(static entry => entry.Id == Features.F_CHT_DataLabels).ShouldBe(named);
    }

    /// <summary>§3.6: a series' own <c>c:smooth</c> is a curve whatever the style, and is <c>rendered</c>.</summary>
    [Fact]
    public void A_smooth_series_is_a_curve_under_a_straight_style()
    {
        ChartPlot flagged = ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [1, 2, 3], [3, 4, 1], null) with { Smooth = true }, ScatterSeriesOf(1, [1, 2, 3], [4, 3, 5], null));
        ChartPlan plan = Plan(ScatterChart([flagged])).ShouldNotBeNull();

        List<IrStrokePathOp> lines = [.. SeriesPolylines(plan)];
        string.Concat(lines[0].Path.Select(static seg => seg.Cmd)).ShouldBe("MCC");
        string.Concat(lines[1].Path.Select(static seg => seg.Cmd)).ShouldBe("MLL");

        CompatibilityReport report = Report();
        report.Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.SmoothRenderedStraight);
        Status(report, Features.F_CHT_Smooth).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §8's unknown name → circle + W4014, raised once where the name is stated; FS-05 OPEN-39(k): a
    /// <c>c:size</c> outside <c>ST_MarkerSize</c> is read as absent.
    /// </summary>
    [Fact]
    public void An_unknown_symbol_is_a_circle_with_W4014_and_an_impossible_size_is_the_default()
    {
        ChartSeries series = ScatterSeriesOf(0, [1, 2], [3, 4], new Marker("picture", 100, null, null));

        ChartPlan plan = Plan(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, series)])).ShouldNotBeNull();

        List<IrFillPathOp> circles = [.. Ops(plan).OfType<IrFillPathOp>().Where(static op => op.Path.Count == 6)];
        circles.Count.ShouldBe(2);
        foreach (IrFillPathOp circle in circles)
        {
            (circle.Path[0].Args[0] - circle.Path[2].Args[4]).ShouldBe(5.0, 0.001, "§8's default size");
        }

        CompatibilityReport report = Report();
        report.Warnings.Single(static warning => warning.Code == ChartWarnings.UnknownMarkerSymbol).Message.ShouldContain("'picture'");
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>A point's own marker overrides the series' field by field.</summary>
    [Fact]
    public void A_points_own_marker_overrides_the_series_field_by_field()
    {
        ChartSeries series = ScatterSeriesOf(0, [1, 2, 3], [3, 4, 5], new Marker("square", 9, null, null)) with
        {
            Points = [new DataPoint(1, null, null, new Marker(null, 4, null, null), null)],
        };

        List<(double W, double H)> sizes =
        [
            .. Ops(Plan(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, series)])).ShouldNotBeNull())
                .OfType<IrFillPathOp>()
                .Select(static op => (Math.Round(op.Path[1].Args[0] - op.Path[0].Args[0], 4), Math.Round(op.Path[2].Args[1] - op.Path[1].Args[1], 4))),
        ];

        // idx 1 keeps the series' square and takes its own size; the others are the series' 9.
        sizes.ShouldBe([(9.0, 9.0), (4.0, 4.0), (9.0, 9.0)]);
    }

    /// <summary>
    /// §7: one scatter series whose colours vary takes the cycle point by point, and its legend lists the
    /// points by their x.
    /// </summary>
    [Fact]
    public void Varied_colours_on_one_scatter_series_run_the_cycle_over_its_points()
    {
        ChartSeries series = ScatterSeriesOf(0, [1, 2.5, 4], [3, 4, 5], null);
        ChartSpace chart = ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, series) with { VaryColors = true }]) with { Legend = RightLegend() };

        IReadOnlyList<IrOp> ops = Ops(Plan(chart).ShouldNotBeNull());

        double right = PlotRect(ops).X + PlotRect(ops).W;
        ops.OfType<IrStrokePathOp>().Where(op => op.WidthPt == 2.25 && op.Path[0].Args[0] < right).Select(static op => op.Rgba)
            .ShouldBe([Accent2, Accent3]);
        string[] listed = [.. ops.OfType<IrTextOp>().Where(op => op.XPt > right).Select(static op => op.Unicode)];
        listed.ShouldBe(["1", "2.5", "4"]);
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§2: a series with no y cache is a no-data series — W4001, nothing plotted, its slot kept.</summary>
    [Fact]
    public void A_series_with_no_y_cache_is_no_data()
    {
        ChartSeries empty = ScatterSeriesOf(1, [1, 2], [], null) with { YValues = new DataRef(false, true, false, null, null, []) };

        ChartPlan plan = Plan(ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [1, 2], [3, 4], null), empty)])).ShouldNotBeNull();

        CompatibilityReport report = Report();
        report.Warnings.Single(static warning => warning.Code == ChartWarnings.SeriesHasNoCache).Message.ShouldStartWith("Series 2 ");
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
        SeriesPolylines(plan).ShouldHaveSingleItem("only the cached series plots");
    }

    /// <summary>A frame with no room for a plot draws its frame and reports what it did not draw.</summary>
    [Fact]
    public void A_frame_with_no_room_for_the_plot_reports_the_scatter_and_its_markers_approximated()
    {
        ChartPlan? plan = ChartRenderer.Plan(
            ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [1, 2], [3, 4], Symbol("square")))]),
            new IrRect(0.0, 0.0, 14.0, 14.0),
            Context(),
            ReportLocation.ForObject("Sheet1", "Chart 1"));

        plan.ShouldNotBeNull();
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Scatter).ShouldBe(FeatureStatus.Approximated);
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Approximated);
    }

    private static IReadOnlyList<IrOp> Ops(ChartPlan plan) =>
        plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));

    /// <summary>The plot rectangle: what §4 step 6 fills, after the chart area.</summary>
    private static IrRect PlotRect(IReadOnlyList<IrOp> ops) =>
        ops.OfType<IrFillRectOp>().First(static op => op.Rect.W != 360.0 || op.Rect.H != 240.0).Rect;

    /// <summary>The series polylines — §3.5's 2.25 pt strokes — in paint order.</summary>
    private static List<IrStrokePathOp> SeriesPolylines(ChartPlan plan) =>
        [.. Ops(plan).OfType<IrStrokePathOp>().Where(static op => op.WidthPt == 2.25)];

    /// <summary>The centres of the filled markers inside the plot, in paint order.</summary>
    private static List<(double X, double Y)> MarkerCentres(ChartPlan plan)
    {
        IReadOnlyList<IrOp> ops = Ops(plan);
        IrRect plot = PlotRect(ops);
        return
        [
            .. ops.OfType<IrFillPathOp>()
                .Select(static op => Box(op.Path))
                .Where(box => box.CentreX >= plot.X - 10.0 && box.CentreX <= plot.X + plot.W + 0.5)
                .Select(static box => (box.CentreX, box.CentreY)),
        ];
    }

    private (double X, double Y) SingleMarkerCentre(ChartSpace chart) =>
        MarkerCentres(Plan(chart).ShouldNotBeNull()).ShouldHaveSingleItem();

    private static (double CentreX, double CentreY) Box(IReadOnlyList<IrPathSeg> path)
    {
        double[] xs = [.. path.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 0))];
        double[] ys = [.. path.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 1))];
        return ((xs.Min() + xs.Max()) / 2.0, (ys.Min() + ys.Max()) / 2.0);
    }

    private static Marker Symbol(string symbol) => new(symbol, null, null, null);

    private static ChartSpace ScatterChart(IReadOnlyList<ChartPlot> plots, IReadOnlyList<ChartAxis>? axes = null) => new(
        "xl/charts/chart1.xml",
        AreaFill: null,
        AreaLine: null,
        TxPr: null,
        Title: null,
        AutoTitleDeleted: true,
        new PlotArea(Layout: null, plots, axes ?? [ValueAxisOf(ScatterX, ScatterY), ValueAxisOf(ScatterY, ScatterX)], Fill: null, Line: null),
        Legend: null,
        DispBlanksAs: null,
        HasStylePart: false,
        RoundedCorners: false);

    private static ChartPlot ScatterPlotOf(ScatterStyle? style, params ChartSeries[] series) => new(
        "scatterChart",
        BarDir: null,
        Grouping: null,
        VaryColors: false,
        GapWidth: null,
        Overlap: null,
        ScatterStyle: style,
        FirstSliceAng: null,
        ShowMarker: null,
        Labels: null,
        series,
        [ScatterX, ScatterY],
        Decorations: [],
        Smooth: null);

    /// <summary>A scatter series: x from a numeric cache (or none for <see langword="null"/>), y likewise; nulls are sparse gaps.</summary>
    private static ChartSeries ScatterSeriesOf(int index, double?[]? x, double?[] y, Marker? marker) => new(
        index,
        index,
        Name: null,
        Fill: null,
        Line: null,
        marker,
        Points: [],
        Labels: null,
        Categories: null,
        Values: null,
        XValues: x is null ? null : NumericCache(x),
        YValues: NumericCache(y),
        Smooth: false,
        Explosion: null,
        Decorations: []);

    private static DataRef NumericCache(double?[] values) => new(
        true,
        true,
        false,
        values.Length,
        null,
        [.. values.Select(static (value, at) => (value, at)).Where(static pair => pair.value is not null).Select(static pair => new CachePoint(pair.at, pair.value, null, null))]);

    private static ChartAxis ValueAxisOf(uint id, uint cross, double? min = null, double? max = null, bool deleted = false) => new(
        AxisKind.Value,
        id,
        cross,
        AxisPosition.Left,
        deleted,
        new AxisScaling(min, max, null, false),
        MajorGridlines: false,
        MinorGridlines: false,
        Title: null,
        NumberFormat: null,
        TickMark.Outside,
        TickMark.None,
        TickLabelPosition.NextTo,
        CrossBetween.MidCat,
        MajorUnit: null,
        MinorUnit: null,
        TickLabelSkip: null,
        TickMarkSkip: null,
        Line: null,
        TxPr: null);

    private static ChartAxis CategoryAxisOf(uint id, uint cross, AxisKind kind) => ValueAxisOf(id, cross) with { Kind = kind };
}
