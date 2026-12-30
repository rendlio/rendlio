using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.4's area family driven through <see cref="ChartRenderer.Plan"/> directly: the statuses
/// and codes an area plot's decisions owe, and the polygons it paints.
/// </summary>
/// <remarks>
/// The geometry of an ordinary area chart is <c>ChartRenderFixtureTests.Areas.cs</c>', over a whole
/// conversion. What is here is every arm a fixture would need its own workbook for: the stacked
/// grouping, the fills §7 approximates, the no-data series, the combos §1 draws and omits, the
/// silences FS-05 <c>OPEN-37</c> records, and the polygons §3.4's rule draws nothing for.
/// </remarks>
public sealed partial class ChartRendererTests
{
    /// <summary>The theme's accent1 — §7's colour for the part's first series.</summary>
    private static readonly Rgba ThemeAccent1 = Rgba.FromRgb(0x44, 0x72, 0xC4);

    /// <summary>The theme's accent2 — §7's colour for the part's second series.</summary>
    private static readonly Rgba ThemeAccent2 = Rgba.FromRgb(0xED, 0x7D, 0x31);

    /// <summary>An area chart draws, and every construct it carries is <c>rendered</c>.</summary>
    [Fact]
    public void An_area_chart_reports_each_construct_at_the_status_it_was_drawn_at()
    {
        ChartPlan plan = Plan(Chart(AreaPlot(Sparse(0, "first", [10.0, 20.0, 30.0])), Axes())).ShouldNotBeNull();

        Polygons(plan).ShouldHaveSingleItem();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    /// <summary>§3.4's stacked arm: the frame draws, the series do not, W4003 says so.</summary>
    [Theory]
    [InlineData(Grouping.Stacked, "stacked")]
    [InlineData(Grouping.PercentStacked, "percentStacked")]
    public void A_stacked_area_plot_draws_its_frame_and_reports_its_series_unsupported(
        Grouping grouping,
        string token)
    {
        ChartPlan plan = Plan(Chart(
            AreaPlot(Sparse(0, "first", [10.0, 20.0, 30.0])) with { Grouping = grouping },
            Axes())).ShouldNotBeNull();

        Polygons(plan).ShouldBeEmpty("a stacked area's series are not drawn at this milestone");
        Paint(plan).OfType<IrFillRectOp>().ShouldNotBeEmpty("its frame is");

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.GroupingNotSupported, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldBe($"Grouping '{token}' not supported; series not rendered");
        Status(report, Features.F_CHT_Stacked).ShouldBe(FeatureStatus.Unsupported);
        report.Features.Any(static entry => string.Equals(entry.Id, Features.F_CHT_Area, StringComparison.Ordinal))
            .ShouldBeFalse("§12 gives a stacked area plot the stacked row and not the area one");
    }

    /// <summary>§7: a gradient fill is drawn as its first stop and reported with W4015.</summary>
    [Fact]
    public void A_gradient_area_fill_is_its_first_stop_and_W4015()
    {
        var stop = Rgba.FromRgb(0x12, 0x34, 0x56);
        ChartSeries series = Sparse(0, "first", [10.0, 20.0, 30.0]) with
        {
            Fill = new FillStyle(FillKind.Gradient, null, stop, false, false),
        };

        ChartPlan plan = Plan(Chart(AreaPlot(series), Axes())).ShouldNotBeNull();

        Polygons(plan).ShouldHaveSingleItem().Rgba.ShouldBe(stop.Value);
        CompatibilityReport report = Report();
        report.Warnings.Count(static warning =>
            string.Equals(warning.Code, ChartWarnings.FillApproximatedAsSolid, StringComparison.Ordinal))
            .ShouldBe(1);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// A solid fill whose colour carries a transform FS-01 §6.7 does not apply is drawn without it,
    /// and the occurrence says so.
    /// </summary>
    [Fact]
    public void An_area_fill_colour_with_an_unapplied_transform_is_reported()
    {
        ChartSeries series = Sparse(0, "first", [10.0, 20.0, 30.0]) with
        {
            Fill = new FillStyle(FillKind.Solid, ThemeAccent2, null, UnappliedTransforms: true, false),
        };

        Polygons(Plan(Chart(AreaPlot(series), Axes())).ShouldNotBeNull())
            .ShouldHaveSingleItem()
            .Rgba.ShouldBe(ThemeAccent2.Value);

        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>§2: a series with no cache plots nothing, keeps its colour slot, and raises W4001.</summary>
    [Fact]
    public void A_no_cache_area_series_plots_nothing_and_keeps_its_colour_slot()
    {
        ChartSeries none = Sparse(0, "forecast", [10.0]) with { Values = null };
        ChartPlan plan = Plan(Chart(
            AreaPlot(none, Sparse(1, "second", [10.0, 20.0, 30.0])),
            Axes())).ShouldNotBeNull();

        Polygons(plan).ShouldHaveSingleItem().Rgba.ShouldBe(ThemeAccent2.Value, "the second series keeps the second slot");

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.SeriesHasNoCache, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldContain("forecast");
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>§1: an M6 child beside an area plot is omitted with W4002 and F-CHT-other.</summary>
    [Fact]
    public void An_m6_child_beside_an_area_one_is_omitted_with_W4002_and_the_other_row()
    {
        ChartPlot bubble = AreaPlot(Sparse(1, "bubbles", [1.0, 2.0])) with { Element = "bubbleChart", Grouping = null };
        ChartPlan plan = Plan(Combo(Axes(), AreaPlot(Sparse(0, "first", [10.0, 20.0, 30.0])), bubble)).ShouldNotBeNull();

        Polygons(plan).ShouldHaveSingleItem();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.ChartTypeNotSupported, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldBe("Chart type bubbleChart not supported; plot omitted");
        Status(report, Features.F_CHT_Other).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §1: an omitted plot's own constructs are reported with it — a line plot's markers and labels
    /// on a second axis pair, beside the area this plan draws, do not vanish with the part's §12
    /// sentence. The line family draws, so it is the pair that leaves this line out: §5.1's
    /// secondary group.
    /// </summary>
    [Fact]
    public void An_omitted_line_plots_markers_and_labels_are_reported_unsupported()
    {
        ChartSeries marked = Sparse(1, "demand", [5.0, 6.0, 7.0]) with
        {
            Marker = new Marker("circle", null, null, null),
            Labels = new DataLabels(false, null, true, null, null, null, null, null, null, null, null),
        };

        IReadOnlyList<ChartAxis> axes =
        [
            .. Axes(),
            Axes()[0] with { Id = 3, CrossAxisId = 4, Deleted = true },
            Axes()[1] with { Id = 4, CrossAxisId = 3, MajorGridlines = false },
        ];

        ChartPlot line = AreaPlot(marked) with { Element = "lineChart", AxisIds = [3, 4] };
        Plan(Combo(axes, AreaPlot(Sparse(0, "capacity", [10.0, 20.0, 30.0])), line)).ShouldNotBeNull();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §1: a clustered column plot and an area plot on one pair both draw, in document order, and
    /// §7's index runs across the two (FS-05 <c>OPEN-35</c>(c)).
    /// </summary>
    [Fact]
    public void A_column_and_an_area_plot_on_one_pair_both_draw_in_document_order()
    {
        ChartPlot columns = ColumnPlot() with { Series = [Series(0, "bars", [10.0, 20.0, 30.0])] };
        ChartPlan plan = Plan(Combo(Axes(), columns, AreaPlot(Sparse(1, "area", [5.0, 25.0, 15.0])))).ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = Paint(plan);
        List<int> bars =
        [
            .. ops.Select(static (op, at) => (op, at))
                .Where(pair => pair.op is IrFillRectOp { Rgba: var rgba } rect && rgba == ThemeAccent1.Value && rect.Rect.W > 5.0)
                .Select(static pair => pair.at),
        ];
        int area = ops.Select(static (op, at) => (op, at)).Single(static pair => pair.op is IrFillPathOp).at;

        bars.Count.ShouldBe(3);
        ((IrFillPathOp)ops[area]).Rgba.ShouldBe(ThemeAccent2.Value, "the area is the part's second series");
        bars.ShouldAllBe(at => at < area, "the bar plot comes first in document order and is painted first");

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    /// <summary>An area plot on a <c>barDir="bar"</c> pair is not drawn and says so — OPEN-37(g).</summary>
    [Fact]
    public void An_area_plot_on_a_horizontal_bar_pair_is_reported_rather_than_drawn()
    {
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar };
        ChartPlan plan = Plan(Combo(Axes(), bars, AreaPlot(Sparse(2, "area", [5.0, 25.0, 15.0])))).ShouldNotBeNull();

        Polygons(plan).ShouldBeEmpty();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_BarClustered).ShouldBe(FeatureStatus.Rendered);
        FeatureEntry area = report.Features.Single(static entry =>
            string.Equals(entry.Id, Features.F_CHT_Area, StringComparison.Ordinal));
        area.Status.ShouldBe(FeatureStatus.Unsupported);
        area.Detail.ShouldNotBeNull().ShouldContain("OPEN-37");
    }

    /// <summary>An area plot on a second axis pair is §5.1's secondary group: W4019, not drawn.</summary>
    [Fact]
    public void An_area_plot_on_a_second_axis_pair_is_W4019s_and_not_drawn()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            .. Axes(),
            Axes()[0] with { Id = 3, CrossAxisId = 4, Deleted = true },
            Axes()[1] with { Id = 4, CrossAxisId = 3, MajorGridlines = false },
        ];

        ChartPlot area = AreaPlot(Sparse(2, "area", [5.0, 25.0, 15.0])) with { AxisIds = [3, 4] };
        ChartPlan plan = Plan(Combo(axes, ColumnPlot(), area)).ShouldNotBeNull();

        Polygons(plan).ShouldBeEmpty();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.SecondaryAxisSeriesNotRendered, StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Area).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§3.4: an area series' own outline goes round its whole polygon, down to the axis and along it.</summary>
    [Fact]
    public void An_explicit_outline_goes_round_the_whole_area()
    {
        ChartSeries series = Sparse(0, "first", [10.0, 20.0, 30.0]) with
        {
            Line = new LineStyle(ThemeAccent2, 1.5, NoLine: false, false, false),
        };

        ChartPlan plan = Plan(Chart(AreaPlot(series), Axes())).ShouldNotBeNull();

        IrStrokePathOp outline = Paint(plan).OfType<IrStrokePathOp>().Where(op => op.Rgba == ThemeAccent2.Value).ToList().ShouldHaveSingleItem();
        outline.WidthPt.ShouldBe(1.5);
        outline.Path.SelectMany(static segment => segment.Args)
            .ShouldBe(Polygons(plan).ShouldHaveSingleItem().Path.SelectMany(static segment => segment.Args));
        Status(Report(), Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>An <c>a:ln</c> carrying <c>a:noFill</c> agrees with §3.4's default and owes nothing.</summary>
    [Fact]
    public void A_no_fill_outline_on_an_area_series_is_the_default_and_owes_nothing()
    {
        ChartSeries series = Sparse(0, "first", [10.0, 20.0, 30.0]) with
        {
            Line = new LineStyle(null, 2.0, NoLine: true, false, false),
        };

        Plan(Chart(AreaPlot(series), Axes())).ShouldNotBeNull();

        Status(Report(), Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// OPEN-37(i): an area series whose fill is <c>a:noFill</c> paints nothing — no polygon over the
    /// series before it and no square in the legend, its entry's text where the square would have
    /// put it — and nothing is reported, because what the file states is what is drawn.
    /// </summary>
    [Fact]
    public void A_no_fill_area_series_paints_no_polygon_and_no_legend_square()
    {
        // Above the first series at every point, so a polygon for it would cover the first one whole.
        ChartSeries hollow = Sparse(1, "hollow", [30.0, 40.0, 35.0]) with
        {
            Fill = new FillStyle(FillKind.None, null, null, false, false),
        };

        ChartSpace chart = Chart(AreaPlot(Sparse(0, "first", [10.0, 20.0, 30.0]), hollow), Axes()) with
        {
            Legend = RightLegend(),
        };

        IReadOnlyList<IrOp> ops = Paint(Plan(chart).ShouldNotBeNull());

        ops.OfType<IrFillPathOp>().ShouldHaveSingleItem("the first series' polygon, and nothing over it")
            .Rgba.ShouldBe(ThemeAccent1.Value);
        ops.OfType<IrFillRectOp>().Count(static op => op.Rgba == ThemeAccent2.Value)
            .ShouldBe(0, "no legend square in the colour slot the second series holds");

        // Both entries are drawn, one under the other, each text its gap after a 5.5 pt square's place.
        IrFillRectOp square = ops.OfType<IrFillRectOp>()
            .Where(static op => op.Rgba == ThemeAccent1.Value && Math.Abs(op.Rect.W - 5.5) < 1e-9)
            .ToList()
            .ShouldHaveSingleItem("the first series' square");
        Text(ops, "first").XPt.ShouldBe(square.Rect.X + 5.5 + 2.5, 1e-9);
        Text(ops, "hollow").XPt.ShouldBe(Text(ops, "first").XPt, 1e-9);
        Text(ops, "hollow").YBaselinePt.ShouldBeGreaterThan(Text(ops, "first").YBaselinePt);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    /// <summary>
    /// OPEN-37(i) on §3.1's bars, which share §7's fill: a bar series whose fill is <c>a:noFill</c>
    /// paints no bar and no legend square, and its explicit <c>a:ln</c> still draws each bar's edge
    /// where the bar would have been.
    /// </summary>
    [Fact]
    public void A_no_fill_bar_series_paints_no_bar_and_keeps_its_explicit_outline()
    {
        var edge = Rgba.FromRgb(0x20, 0x40, 0x60);
        ChartSeries hollow = Series(0, "hollow", [10.0, 20.0, 30.0]) with
        {
            Fill = new FillStyle(FillKind.None, null, null, false, false),
            Line = new LineStyle(edge, 1.0, NoLine: false, false, false),
        };

        ChartSpace HollowFirst(ChartSeries first) =>
            Chart(ColumnPlot() with { Series = [first, Series(1, "second", [15.0, 5.0, 25.0])] }, Axes()) with
            {
                Legend = RightLegend(),
            };

        IReadOnlyList<IrOp> ops = Paint(Plan(HollowFirst(hollow)).ShouldNotBeNull());

        ops.OfType<IrFillRectOp>().Count(static op => op.Rgba == ThemeAccent1.Value)
            .ShouldBe(0, "no bar and no legend square in the first series' slot colour");
        ops.OfType<IrFillRectOp>().Count(static op => op.Rgba == ThemeAccent2.Value)
            .ShouldBe(4, "the second series' three bars and its square are untouched");

        List<IrStrokePathOp> edges = [.. ops.OfType<IrStrokePathOp>().Where(op => op.Rgba == edge.Value)];
        edges.Count.ShouldBe(4, "§3.1: the explicit outline is honoured on every bar, and on the legend's square");

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();

        // The edges sit exactly where the filled series puts its bars.
        List<IrRect> filled =
        [
            .. Paint(Plan(HollowFirst(hollow with { Fill = null })).ShouldNotBeNull())
                .OfType<IrFillRectOp>()
                .Where(static op => op.Rgba == ThemeAccent1.Value && op.Rect.W > 6.0)
                .Select(static op => op.Rect),
        ];

        filled.Count.ShouldBe(3);
        for (int at = 0; at < 3; at++)
        {
            edges[at].Path[0].Args[0].ShouldBe(filled[at].X, 1e-9, $"bar {at}'s left edge");
            edges[at].Path[0].Args[1].ShouldBe(filled[at].Y, 1e-9, $"bar {at}'s top edge");
            edges[at].Path[2].Args[0].ShouldBe(filled[at].X + filled[at].W, 1e-9, $"bar {at}'s right edge");
            edges[at].Path[2].Args[1].ShouldBe(filled[at].Y + filled[at].H, 1e-9, $"bar {at}'s bottom edge");
        }
    }

    /// <summary>OPEN-37(f): a point's own fill on an area series is not drawn, and is reported.</summary>
    [Fact]
    public void A_data_point_fill_on_an_area_series_is_reported()
    {
        ChartSeries series = Sparse(0, "first", [10.0, 20.0, 30.0]) with
        {
            Points = [new DataPoint(1, new FillStyle(FillKind.Solid, ThemeAccent2, null, false, false), null, null, null)],
        };

        Polygons(Plan(Chart(AreaPlot(series), Axes())).ShouldNotBeNull())
            .ShouldHaveSingleItem()
            .Rgba.ShouldBe(ThemeAccent1.Value, "the series is drawn in its own colour throughout");

        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>§7: an area has one colour whatever <c>c:varyColors</c> says, in Excel too, and nothing is reported.</summary>
    [Fact]
    public void Vary_colors_changes_nothing_on_an_area_plot()
    {
        ChartPlot plot = AreaPlot(Sparse(0, "first", [10.0, 20.0, 30.0])) with { VaryColors = true };

        Polygons(Plan(Chart(plot, Axes())).ShouldNotBeNull()).ShouldHaveSingleItem().Rgba.ShouldBe(ThemeAccent1.Value);

        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// An area plot's drop lines are not drawn and the area row says so — FS-05 <c>OPEN-35</c>(l),
    /// whose reading holds for every plot that is not a stock plot — while the series still is.
    /// </summary>
    [Fact]
    public void An_area_plots_drop_lines_are_reported_on_the_area_row()
    {
        ChartPlot plot = AreaPlot(Sparse(0, "dropped", [10.0, 20.0, 30.0])) with { Decorations = ["dropLines"] };

        Polygons(Plan(Chart(plot, Axes())).ShouldNotBeNull()).ShouldHaveSingleItem("the series itself is drawn");

        CompatibilityReport report = Report();
        FeatureEntry area = report.Features.Single(static entry =>
            string.Equals(entry.Id, Features.F_CHT_Area, StringComparison.Ordinal));
        area.Status.ShouldBe(FeatureStatus.Approximated);
        area.Detail.ShouldNotBeNull().ShouldContain("drop lines");
        area.Detail.ShouldContain("OPEN-35");
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty("FS-00 §15 rule 2: no code is invented for a construct FS-05's table has no row for");
    }

    /// <summary>
    /// §3.4's polygon rule draws nothing for a run of one point or a run along the baseline, and no
    /// op is emitted for either; a series with nothing else plots nothing at all.
    /// </summary>
    [Fact]
    public void A_run_that_encloses_no_area_emits_no_op()
    {
        // Points 0 and 2 are each a run of one (a blank either side); 4 and 5 are a run lying on the
        // zero baseline; 7 and 8 are the one run with an area.
        ChartSeries series = Sparse(0, "first", [12.0, null, 8.0, null, 0.0, 0.0, null, 4.0, 6.0]);

        IrFillPathOp polygon = Polygons(Plan(Chart(AreaPlot(series), Axes())).ShouldNotBeNull())
            .ShouldHaveSingleItem("only the run of 4 and 6 encloses an area");
        polygon.Path.Count.ShouldBe(5);

        Status(Report(), Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered, "§3.4 applied is not a deviation");
    }

    /// <summary>§6's <c>zero</c>: a blank becomes 0, so a series with blanks is one polygon.</summary>
    [Fact]
    public void Blanks_as_zero_make_one_polygon_through_the_baseline()
    {
        ChartSpace chart = Chart(AreaPlot(Sparse(0, "first", [12.0, null, 8.0, null, null, 6.0])), Axes()) with
        {
            DispBlanksAs = DisplayBlanks.Zero,
        };

        IrFillPathOp polygon = Polygons(Plan(chart).ShouldNotBeNull()).ShouldHaveSingleItem();

        // The two corners, the three cached points, the lone blank as one vertex at 0, and the run
        // of two blanks as its two ends — six points in all — then Z.
        polygon.Path.Count.ShouldBe(2 + 6 + 1);
        double baseline = polygon.Path[0].Args[1];
        polygon.Path[2].Args[1].ShouldBe(baseline, "the substituted zero at slot 1 lies on the baseline");
    }

    /// <summary>§6: <c>span</c> is a line and scatter rule, and an area treats it as <c>gap</c>.</summary>
    [Fact]
    public void Blanks_as_span_are_a_gap_for_an_area()
    {
        ChartSpace chart = Chart(AreaPlot(Sparse(0, "first", [12.0, 9.0, null, 8.0, 6.0])), Axes()) with
        {
            DispBlanksAs = DisplayBlanks.Span,
        };

        Polygons(Plan(chart).ShouldNotBeNull()).Count.ShouldBe(2, "the blank splits the series");
    }

    /// <summary>
    /// OPEN-37(d): a value far outside an explicit axis is held a million plot heights away rather
    /// than placed off the page or at no number at all, and the occurrence says so.
    /// </summary>
    [Fact]
    public void A_vertex_far_outside_the_axis_is_held_and_reported()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0],
            Axes()[1] with { Scaling = new AxisScaling(0.0, 10.0, null, false) },
        ];

        IrFillPathOp polygon = Polygons(Plan(Chart(AreaPlot(Sparse(0, "first", [5.0, 1e308, 5.0])), axes)).ShouldNotBeNull())
            .ShouldHaveSingleItem();

        polygon.Path.SelectMany(static segment => segment.Args).ShouldAllBe(static arg => double.IsFinite(arg));

        FeatureEntry area = Report().Features.Single(static entry =>
            string.Equals(entry.Id, Features.F_CHT_Area, StringComparison.Ordinal));
        area.Status.ShouldBe(FeatureStatus.Approximated);
        area.Detail.ShouldNotBeNull().ShouldContain("OPEN-37");
    }

    /// <summary>
    /// §3's preamble: <c>c:orientation val="maxMin"</c> on the category axis reverses it, and the
    /// first category's point and its label move to the right-hand end together.
    /// </summary>
    [Fact]
    public void A_reversed_category_axis_mirrors_the_area_and_its_labels()
    {
        IReadOnlyList<ChartAxis> reversed =
        [
            Axes()[0] with { Scaling = new AxisScaling(null, null, null, MaxMin: true) },
            Axes()[1],
        ];

        ChartSeries series = Sparse(0, "first", [10.0, 20.0, 30.0]);
        IReadOnlyList<IrOp> forward = Paint(Plan(Chart(AreaPlot(series), Axes())).ShouldNotBeNull());
        IReadOnlyList<IrOp> mirrored = Paint(Plan(Chart(AreaPlot(series), reversed)).ShouldNotBeNull());

        IrFillPathOp before = forward.OfType<IrFillPathOp>().Single();
        IrFillPathOp after = mirrored.OfType<IrFillPathOp>().Single();

        // The value axis goes to the right with the first category, so the plot moves; the first
        // point's place from the right edge is what it was from the left.
        IrRect was = PlotRect(forward);
        IrRect now = PlotRect(mirrored);
        now.X.ShouldBeLessThan(was.X);
        (now.X + now.W - after.Path[1].Args[0]).ShouldBe(before.Path[1].Args[0] - was.X, 1e-9);
        (now.X + now.W - after.Path[3].Args[0]).ShouldBe(before.Path[3].Args[0] - was.X, 1e-9);
        after.Path[1].Args[1].ShouldBe(before.Path[1].Args[1], 1e-9, "the values do not move");

        // And the labels go with them: cat0 is now under the right-hand point.
        double label = mirrored.OfType<IrTextOp>().Single(static op => op.Unicode == "cat0").XPt;
        label.ShouldBeGreaterThan(mirrored.OfType<IrTextOp>().Single(static op => op.Unicode == "cat2").XPt);
    }

    /// <summary>
    /// §3's preamble applies to §3.1's bars too: a reversed category axis puts the first category's
    /// bars at the right, mirrored.
    /// </summary>
    [Fact]
    public void A_reversed_category_axis_mirrors_the_column_bars()
    {
        IReadOnlyList<ChartAxis> reversed =
        [
            Axes()[0] with { Scaling = new AxisScaling(null, null, null, MaxMin: true) },
            Axes()[1],
        ];

        ChartPlot plot = ColumnPlot() with { Series = [Series(0, "only", [10.0, 20.0, 30.0])] };
        List<IrRect> forward = Bars(Paint(Plan(Chart(plot, Axes())).ShouldNotBeNull()));
        List<IrRect> mirrored = Bars(Paint(Plan(Chart(plot, reversed)).ShouldNotBeNull()));

        forward.Count.ShouldBe(3);
        mirrored.Count.ShouldBe(3);

        // Painted in point order: the first category's bar is the leftmost forward and the
        // rightmost reversed, as far from the plot's edge, and with the same height.
        IrRect was = PlotRect(Paint(Plan(Chart(plot, Axes())).ShouldNotBeNull()));
        IrRect now = PlotRect(Paint(Plan(Chart(plot, reversed)).ShouldNotBeNull()));
        (now.X + now.W - mirrored[0].X - mirrored[0].W).ShouldBe(forward[0].X - was.X, 1e-9);
        mirrored[0].H.ShouldBe(forward[0].H, 1e-9);

        static List<IrRect> Bars(IReadOnlyList<IrOp> ops) =>
        [
            .. ops.OfType<IrFillRectOp>()
                .Where(static op => op.Rgba == ThemeAccent1.Value && op.Rect.W > 5.0)
                .Select(static op => op.Rect),
        ];
    }

    /// <summary>
    /// §3's preamble on §3.2's line, which shares the slots: a reversed category axis puts the first
    /// category's vertex and its marker at the right-hand slot centre, and moves no value.
    /// </summary>
    [Fact]
    public void A_reversed_category_axis_mirrors_the_line_and_its_markers()
    {
        IReadOnlyList<ChartAxis> reversed =
        [
            Axes()[0] with { Scaling = new AxisScaling(null, null, null, MaxMin: true) },
            Axes()[1],
        ];

        ChartPlot plot = LinePlot(Line(0, "first", [10.0, 20.0, 30.0], Circle()));
        IReadOnlyList<IrOp> forward = Paint(Chart(plot, Axes()));
        IReadOnlyList<IrOp> mirrored = Paint(Chart(plot, reversed));

        IrStrokePathOp before = Polylines(forward, Accent1).ShouldHaveSingleItem();
        IrStrokePathOp after = Polylines(mirrored, Accent1).ShouldHaveSingleItem();

        // x_0 = P.left + (0 + 0.5)·S, read from the right-hand end of the reversed axis.
        IrRect clip = PlotRect(mirrored);
        double slot = clip.W / 3.0;
        after.Path[0].Args[0].ShouldBe(clip.X + clip.W - (0.5 * slot), 1e-9, "the first category's vertex");
        (after.Path[2].Args[0] - clip.X).ShouldBe(before.Path[0].Args[0] - PlotRect(forward).X, 1e-9, "the last category takes the first's place");
        after.Path[0].Args[1].ShouldBe(before.Path[0].Args[1], 1e-9, "the values do not move");

        // §8's markers are drawn in slot order, so the first circle is the first category's.
        List<IrFillPathOp> markers = Circles(mirrored, Accent1);
        markers.Count.ShouldBe(3);
        CircleCentreX(markers[0]).ShouldBe(after.Path[0].Args[0], 1e-9, "the marker goes with its vertex");
    }

    /// <summary>
    /// §3's preamble on a <c>barDir="bar"</c> plot, whose slots run bottom→top: reversed, they run
    /// top→bottom — the first category's bars at the top, mirrored, and inside the slot the second
    /// series below the first rather than above it.
    /// </summary>
    [Fact]
    public void A_reversed_category_axis_puts_a_horizontal_bar_plots_first_category_at_the_top()
    {
        IReadOnlyList<ChartAxis> reversed =
        [
            Axes()[0] with { Scaling = new AxisScaling(null, null, null, MaxMin: true) },
            Axes()[1],
        ];

        ChartPlot plot = ColumnPlot() with { BarDir = BarDirection.Bar };
        IReadOnlyList<IrOp> forward = Paint(Plan(Chart(plot, Axes())).ShouldNotBeNull());
        IReadOnlyList<IrOp> mirrored = Paint(Plan(Chart(plot, reversed)).ShouldNotBeNull());

        List<IrRect> before = Bars(forward, ThemeAccent1);
        List<IrRect> after = Bars(mirrored, ThemeAccent1);
        before.Count.ShouldBe(3);
        after.Count.ShouldBe(3);

        // Painted in point order: the first category's bar is the lowest on the page forward and the
        // highest reversed.
        before[0].Y.ShouldBe(before.Max(static rect => rect.Y), "unreversed, the first category is at the bottom");
        after[0].Y.ShouldBe(after.Min(static rect => rect.Y), "reversed, it is at the top");

        // As far from the plot's top as it was from its bottom, and the same length.
        IrRect was = PlotRect(forward);
        IrRect now = PlotRect(mirrored);
        (after[0].Y - now.Y).ShouldBe(was.Y + was.H - before[0].Y - before[0].H, 1e-9);
        after[0].W.ShouldBe(before[0].W, 1e-9);

        // Inside the slot the series order mirrors with it.
        Bars(forward, ThemeAccent2)[0].Y.ShouldBeLessThan(before[0].Y, "forward, the second series sits above the first");
        Bars(mirrored, ThemeAccent2)[0].Y.ShouldBeGreaterThan(after[0].Y, "reversed, below it");

        static List<IrRect> Bars(IReadOnlyList<IrOp> ops, Rgba color) =>
        [
            .. ops.OfType<IrFillRectOp>()
                .Where(op => op.Rgba == color.Value)
                .Select(static op => op.Rect),
        ];
    }

    /// <summary>§4 step 6 with §7's arm: a pattern-filled plot area is its foreground and W4015.</summary>
    [Fact]
    public void A_pattern_plot_area_fill_is_its_foreground_and_W4015()
    {
        var foreground = Rgba.FromRgb(0x20, 0x40, 0x60);
        ChartSpace chart = Chart(AreaPlot(Sparse(0, "first", [10.0, 20.0, 30.0])), Axes());
        chart = chart with
        {
            PlotArea = chart.PlotArea with { Fill = new FillStyle(FillKind.Pattern, null, foreground, false, false) },
        };

        Paint(Plan(chart).ShouldNotBeNull()).OfType<IrFillRectOp>()
            .Count(op => op.Rgba == foreground.Value)
            .ShouldBe(1, "the plot area is filled with the pattern's foreground");

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning =>
            string.Equals(warning.Code, ChartWarnings.FillApproximatedAsSolid, StringComparison.Ordinal))
            .ShouldBe(1);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>The plan's ops at the identity transform.</summary>
    private static IReadOnlyList<IrOp> Paint(ChartPlan plan) =>
        plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));

    /// <summary>Every polygon a plan paints.</summary>
    private static List<IrFillPathOp> Polygons(ChartPlan plan) => [.. Paint(plan).OfType<IrFillPathOp>()];

    /// <summary>One standard-grouping area plot on the helpers' axis pair.</summary>
    /// <summary>
    /// §3.4: an area alone runs from edge to edge where the value axis does not say how it crosses, and stands in
    /// the middle of the slots beside a line, and wherever the axis says <c>between</c> (measured).
    /// </summary>
    [Fact]
    public void An_area_alone_runs_from_edge_to_edge_unless_the_axis_says_otherwise()
    {
        (double From, double To, IrRect Plot) Reach(CrossBetween? stated, params ChartPlot[] beside)
        {
            using var one = new ChartRendererTests();
            ChartPlot area = AreaPlot(Sparse(0, "area", [10.0, 20.0, 30.0]));
            ChartSpace chart = Chart(area, [Axes()[0], Axes()[1] with { CrossBetween = stated }]);
            IReadOnlyList<IrOp> ops = one.Paint(chart with { PlotArea = chart.PlotArea with { Plots = [area, .. beside] } });
            double[] across = [.. ops.OfType<IrFillPathOp>().First(static op => op.Rgba == Accent1).Path.Where(static seg => seg.Args.Length > 0).Select(static seg => seg.Args[0])];
            return (across.Min(), across.Max(), PlotRect(ops));
        }

        (double from, double to, IrRect plot) = Reach(null);
        (from, to).ShouldBe((plot.X, plot.X + plot.W));

        foreach ((double From, double To, IrRect Plot) inside in new[] { Reach(CrossBetween.Between), Reach(null, LinePlot(Line(1, "line", [5.0, 6.0, 7.0]))) })
        {
            inside.From.ShouldBe(inside.Plot.X + (inside.Plot.W / 6.0), 0.001);
            inside.To.ShouldBe(inside.Plot.X + (5.0 * inside.Plot.W / 6.0), 0.001);
        }
    }

    private static ChartPlot AreaPlot(params ChartSeries[] series) => new(
        "areaChart",
        BarDir: null,
        Grouping.Standard,
        VaryColors: false,
        GapWidth: null,
        Overlap: null,
        ScatterStyle: null,
        FirstSliceAng: null,
        ShowMarker: null,
        Labels: null,
        series,
        [1, 2],
        Decorations: [],
        Smooth: null);

    /// <summary>A chart whose plot area holds several chart-type children on the given axes.</summary>
    private static ChartSpace Combo(IReadOnlyList<ChartAxis> axes, params ChartPlot[] plots)
    {
        ChartSpace chart = Chart(plots[0], axes);
        return chart with { PlotArea = chart.PlotArea with { Plots = plots } };
    }

    /// <summary>One series whose <see langword="null"/> values are points the cache does not state.</summary>
    private static ChartSeries Sparse(int index, string name, IReadOnlyList<double?> values) =>
        Series(index, name, [.. values.Select(static value => value ?? 0.0)]) with
        {
            Values = new DataRef(
                true,
                true,
                false,
                values.Count,
                null,
                [
                    .. values.Select(static (value, at) => (value, at))
                        .Where(static pair => pair.value is not null)
                        .Select(static pair => new CachePoint(pair.at, pair.value, null, null)),
                ]),
        };
}
