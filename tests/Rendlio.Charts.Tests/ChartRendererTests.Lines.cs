using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.2's line family through <see cref="ChartRenderer.Plan"/>: the statuses it reports, and
/// the geometry its plan carries before any page transform.
/// </summary>
/// <remarks>
/// <para>
/// The fixtures (<c>CHT/line-markers-gaps</c>, <c>CHT/series-color-cycle</c>) hold the end-to-end
/// numbers against a whole conversion; these rows hold the arms a fixture would need a workbook per
/// case for — every §6 blank rule on one series, every documented deviation's entry, the combo's
/// draw order. The vertex arithmetic is read off the plan's own clip rectangle rather than off a
/// rectangle computed here, so a row asserts §3.2's formula and not this file's copy of §4.
/// </para>
/// <para>
/// The accents are the six <see cref="Theme"/> states, as packed sRGBA: §7's <c>k = j mod 6</c>.
/// </para>
/// </remarks>
public sealed partial class ChartRendererTests
{
    private const uint Accent1 = 0x4472C4FFu;
    private const uint Accent2 = 0xED7D31FFu;
    private const uint Accent3 = 0xA5A5A5FFu;

    /// <summary>A line chart draws, and every construct it carries is <c>rendered</c>.</summary>
    [Fact]
    public void A_line_chart_reports_each_construct_at_the_status_it_was_drawn_at()
    {
        ChartPlan plan = Plan(Chart(LinePlot(Line(0, "first", [10.0, 20.0, 30.0], Circle())), Axes()))
            .ShouldNotBeNull();
        plan.OpCount.ShouldBeGreaterThan(0);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Rendered);

        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();

        // §12's row is "c:symbol not none, or a series c:marker with no c:symbol": a line with no
        // c:marker anywhere carries no F-CHT-markers entry at all.
        Plan(Chart(LinePlot(Line(0, "plain", [10.0, 20.0, 30.0])), Axes())).ShouldNotBeNull();
        Report().Features.Count(static entry =>
            string.Equals(entry.Id, Features.F_CHT_Markers, StringComparison.Ordinal))
            .ShouldBe(1, "still the first chart's entry, and no second one");
    }

    /// <summary>
    /// §3.2: <c>x_i = P.left + (i + 0.5)·S</c>, and <c>y(v)</c> on §5's scale — read off the plan.
    /// </summary>
    [Fact]
    public void Section_3_2_puts_each_vertex_at_its_slot_centre_and_its_value()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(Line(0, "first", [10.0, 20.0, 30.0])), Axes()));
        IrRect plot = SeriesClip(ops);

        IrStrokePathOp line = Polylines(ops, Accent1).ShouldHaveSingleItem();
        line.WidthPt.ShouldBe(2.25, "§3.2's polyline is 2.25 pt");
        line.Path.Select(static seg => seg.Cmd).ShouldBe(['M', 'L', 'L']);

        // §5 over 10…30: include-zero gives 0, the pad 1.5 takes 30 to 31.5, rough 3.15 gives a unit
        // of 5 and the snap 0…35 — so y(v) = bottom − v/35 · H.
        double slot = plot.W / 3.0;
        for (int i = 0; i < 3; i++)
        {
            line.Path[i].Args[0].ShouldBe(plot.X + ((i + 0.5) * slot), 1e-9, $"x of vertex {i}");
            line.Path[i].Args[1].ShouldBe(
                plot.Y + plot.H - ((10.0 * (i + 1)) / 35.0 * plot.H),
                1e-9,
                $"y of vertex {i}");
        }
    }

    /// <summary>§6's <c>gap</c>: a blank breaks the line, and a run of one point draws only its marker.</summary>
    [Fact]
    public void Gap_breaks_the_polyline_into_runs_and_a_lone_point_keeps_its_marker()
    {
        // Runs: [0,1], [3], [5,6]. Slot 3 is alone between two blanks.
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(Line(0, "gappy", [5.0, 7.0, null, 4.0, null, 6.0, 8.0], Circle())),
            Axes()));

        List<IrStrokePathOp> runs = Polylines(ops, Accent1);
        runs.Count.ShouldBe(2, "two runs of two points; the lone point draws no segment");
        runs.ShouldAllBe(static run => run.Path.Count == 2);

        // Every numeric point carries its marker — five of them, the lone one included.
        Circles(ops, Accent1).Count.ShouldBe(5);

        Report().Features.ShouldNotContain(static entry =>
            string.Equals(entry.Id, Features.F_CHT_Line, StringComparison.Ordinal)
            && entry.Status != FeatureStatus.Rendered);
    }

    /// <summary>§6's <c>span</c>: a straight segment joins the numeric neighbours across a blank.</summary>
    [Fact]
    public void Span_joins_the_numeric_neighbours_across_a_blank()
    {
        ChartSpace chart = Chart(LinePlot(Line(0, "spanned", [5.0, null, 4.0, null, 6.0], Circle())), Axes());
        IReadOnlyList<IrOp> ops = Paint(chart with { DispBlanksAs = DisplayBlanks.Span });

        IrStrokePathOp line = Polylines(ops, Accent1).ShouldHaveSingleItem();
        line.Path.Count.ShouldBe(3, "one vertex per numeric point, none for a blank");

        IrRect plot = SeriesClip(ops);
        double slot = plot.W / 5.0;
        line.Path[1].Args[0].ShouldBe(plot.X + (2.5 * slot), 1e-9, "the second vertex is slot 2's");

        Circles(ops, Accent1).Count.ShouldBe(3, "a blank under span draws no marker");
    }

    /// <summary>
    /// §6's <c>zero</c>: 0 is substituted, the line is one run through <c>y(0)</c>, and the
    /// substituted point draws its marker.
    /// </summary>
    [Fact]
    public void Zero_runs_the_line_through_the_axis_at_each_blank()
    {
        ChartSpace chart = Chart(LinePlot(Line(0, "zeroed", [5.0, null, 4.0], Circle())), Axes());
        IReadOnlyList<IrOp> ops = Paint(chart with { DispBlanksAs = DisplayBlanks.Zero });

        IrRect plot = SeriesClip(ops);
        IrStrokePathOp line = Polylines(ops, Accent1).ShouldHaveSingleItem();
        line.Path.Count.ShouldBe(3);

        // The axis is §5 over {5, 4, 0}: 0…6 at unit 1 (pad 0.25 → 5.25), so y(0) is the plot's
        // bottom edge.
        line.Path[1].Args[1].ShouldBe(plot.Y + plot.H, 1e-9, "the blank is a zero");
        Circles(ops, Accent1).Count.ShouldBe(3, "the substituted zero is a point and draws a marker");
    }

    /// <summary>
    /// §6's <c>zero</c> over a stretch of blanks writes the stretch's two ends and nothing between —
    /// collinear vertices a stroke draws identically — so a declared count costs no vertices.
    /// </summary>
    [Fact]
    public void Zero_over_a_declared_count_writes_the_two_ends_of_each_stretch_of_blanks()
    {
        ChartSeries sparse = Line(0, "declared", [3.0, 4.0]) with
        {
            Values = new DataRef(
                true,
                true,
                false,
                500_000,
                null,
                [new CachePoint(0, 3.0, null, null), new CachePoint(250_000, 4.0, null, null)]),
        };

        ChartSpace chart = Chart(LinePlot(sparse with { Marker = Circle() }), Axes());
        ChartPlan plan = Plan(chart with { DispBlanksAs = DisplayBlanks.Zero }).ShouldNotBeNull();

        // Points at 0 and 250 000, blanks between and after: M, the stretch's two ends, the point,
        // and the trailing stretch's two ends.
        IReadOnlyList<IrOp> ops = plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));
        Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Count.ShouldBe(6);

        // And the substituted zeros' markers are thinned to the axis's points of length rather than
        // drawn half a million times — reported, because the file asked for every one.
        plan.OpCount.ShouldBeLessThan(5000);
        FeatureEntry markers = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Markers, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        markers.Status.ShouldBe(FeatureStatus.Approximated);
        markers.Detail.ShouldNotBeNull();
        markers.Detail.ShouldContain("every n-th slot");
    }

    /// <summary>§3.2's M1S smooth arm: straight segments, W4004, <c>F-CHT-smooth</c> approximated.</summary>
    [Fact]
    public void A_smoothed_series_is_drawn_straight_with_W4004()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(Line(0, "smooth", [10.0, 30.0, 20.0]) with { Smooth = true }),
            Axes()));

        Polylines(ops, Accent1).ShouldHaveSingleItem().Path
            .ShouldAllBe(static seg => seg.Cmd == 'M' || seg.Cmd == 'L');

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.SmoothRenderedStraight, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Severity.ShouldBe(WarningSeverity.Info);
        Status(report, Features.F_CHT_Smooth).ShouldBe(FeatureStatus.Approximated);
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// The plot's own <c>c:smooth</c> — <c>CT_LineChart</c>'s, not a series' — is §3.2's M1S arm too:
    /// straight segments, one W4004 for the plot, and the entry naming what is open (FS-05 OPEN-35).
    /// </summary>
    [Fact]
    public void A_plot_level_smooth_flag_is_drawn_straight_with_one_W4004()
    {
        ChartPlot plot = LinePlot(Line(0, "first", [10.0, 30.0, 20.0]), Line(1, "second", [5.0, 15.0, 25.0]));
        IReadOnlyList<IrOp> ops = Paint(Chart(plot with { Smooth = true }, Axes()));

        Polylines(ops, Accent1).ShouldHaveSingleItem().Path
            .ShouldAllBe(static seg => seg.Cmd == 'M' || seg.Cmd == 'L');
        Polylines(ops, Accent2).ShouldHaveSingleItem().Path
            .ShouldAllBe(static seg => seg.Cmd == 'M' || seg.Cmd == 'L');

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning =>
            string.Equals(warning.Code, ChartWarnings.SmoothRenderedStraight, StringComparison.Ordinal))
            .ShouldBe(1, "once for the plot that asked, not once per series");

        FeatureEntry smooth = report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Smooth, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        smooth.Status.ShouldBe(FeatureStatus.Approximated);
        smooth.Detail.ShouldNotBeNull();
        smooth.Detail.ShouldContain("OPEN-35");

        // A stacked plot's flag rides on series that are not drawn at all: unsupported, and no
        // W4004, whose sentence is about segments that were drawn.
        using var stacked = new ChartRendererTests();
        stacked.Plan(Chart(
            LinePlot(Line(0, "stacked", [10.0, 20.0])) with { Smooth = true, Grouping = Grouping.Stacked },
            Axes())).ShouldNotBeNull();
        CompatibilityReport stackedReport = stacked.Report();
        Status(stackedReport, Features.F_CHT_Smooth).ShouldBe(FeatureStatus.Unsupported);
        stackedReport.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, ChartWarnings.SmoothRenderedStraight, StringComparison.Ordinal));
    }

    /// <summary>§8: <c>auto</c> and a symbol-less <c>c:marker</c> take the per-series cycle.</summary>
    [Fact]
    public void Auto_and_a_symbol_less_marker_take_section_8s_cycle_by_series_index()
    {
        // Series 0 is auto (diamond), series 1 states a c:marker with no c:symbol (square).
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(
                Line(0, "auto", [10.0, 20.0], new Marker("auto", null, null, null)),
                Line(1, "bare", [15.0, 25.0], new Marker(null, null, null, null))),
            Axes()));

        List<IrFillPathOp> first = Markers(ops, Accent1);
        first.Count.ShouldBe(2);
        first.ShouldAllBe(static op => IsDiamond(op.Path), "§8's cycle starts with a diamond");

        List<IrFillPathOp> second = Markers(ops, Accent2);
        second.Count.ShouldBe(2);
        second.ShouldAllBe(static op => IsSquare(op.Path), "and series 2's is a square");

        Status(Report(), Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§8's unknown arm: a circle, W4014 naming the token, and the entry that says so.</summary>
    [Fact]
    public void A_symbol_section_8_does_not_list_is_a_circle_and_W4014()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(Line(0, "pictured", [10.0, 20.0], new Marker("picture", null, null, null))),
            Axes()));

        Circles(ops, Accent1).Count.ShouldBe(2);

        CompatibilityReport report = Report();
        ReportWarning warning = report.Warnings
            .Where(static warning => string.Equals(warning.Code, ChartWarnings.UnknownMarkerSymbol, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        warning.Message.ShouldBe("Unknown marker symbol 'picture'; circle used");
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// The show-markers flag with no <c>c:marker</c> on the series: §3.2 draws none, and the entry
    /// says the flag asked for some (FS-05 OPEN-35).
    /// </summary>
    [Fact]
    public void The_show_markers_flag_alone_draws_no_marker_and_says_so()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(Line(0, "flagged", [10.0, 20.0])) with { ShowMarker = true },
            Axes()));

        Markers(ops, Accent1).ShouldBeEmpty("§3.2: none unless the series' element is present");

        FeatureEntry markers = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Markers, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        markers.Status.ShouldBe(FeatureStatus.Approximated);
        markers.Detail.ShouldNotBeNull();
        markers.Detail.ShouldContain("OPEN-35");
    }

    /// <summary>A point's own <c>c:marker</c> overrides the series' for that point alone.</summary>
    [Fact]
    public void A_data_point_marker_overrides_the_series_marker_at_its_own_point()
    {
        ChartSeries series = Line(0, "overridden", [10.0, 20.0, 30.0], Circle()) with
        {
            Points = [new DataPoint(1, null, null, new Marker("square", 9, null, null), null)],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()));

        List<IrFillPathOp> markers = Markers(ops, Accent1);
        markers.Count.ShouldBe(3);
        markers.Count(static op => IsSquare(op.Path)).ShouldBe(1);
        markers.Count(static op => op.Path.Count(static seg => seg.Cmd == 'C') == 4).ShouldBe(2);

        IrFillPathOp square = markers.Single(static op => IsSquare(op.Path));
        (square.Path[1].Args[0] - square.Path[0].Args[0]).ShouldBe(9.0, 1e-9, "its own c:size");
    }

    /// <summary>
    /// A point's own line styling is not drawn — which segment it styles is unstated — and the entry
    /// says so; restating the series' own stroke is not a deviation.
    /// </summary>
    [Fact]
    public void A_data_point_that_restyles_the_line_is_reported_and_one_that_restates_it_is_not()
    {
        var red = new LineStyle(Rgba.FromRgb(255, 0, 0), null, false, false, false);
        ChartSeries series = Line(0, "restyled", [10.0, 20.0, 30.0]) with
        {
            Points = [new DataPoint(2, null, red, null, null)],
        };

        Plan(Chart(LinePlot(series), Axes())).ShouldNotBeNull();
        FeatureEntry line = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Line, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        line.Status.ShouldBe(FeatureStatus.Approximated);
        line.Detail.ShouldNotBeNull();
        line.Detail.ShouldContain("c:dPt");

        // The same point restating accent1 at 2.25 pt: nothing the series does not already draw.
        using var same = new ChartRendererTests();
        var restated = new LineStyle(Rgba.FromRgb(0x44, 0x72, 0xC4), 2.25, false, false, false);
        same.Plan(Chart(LinePlot(series with { Points = [new DataPoint(2, null, restated, null, null)] }), Axes()))
            .ShouldNotBeNull();
        Status(same.Report(), Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// The series' own <c>a:ln</c>: its colour and width are the line's, and <c>a:noFill</c> draws
    /// the markers alone.
    /// </summary>
    [Fact]
    public void The_series_own_line_properties_are_honoured_and_no_fill_draws_markers_alone()
    {
        var green = Rgba.FromRgb(0, 128, 0);
        IReadOnlyList<IrOp> styled = Paint(Chart(
            LinePlot(Line(0, "styled", [10.0, 20.0], Circle()) with
            {
                Line = new LineStyle(green, 4.5, false, false, false),
            }),
            Axes()));

        IrStrokePathOp line = Polylines(styled, green.Value).ShouldHaveSingleItem();
        line.WidthPt.ShouldBe(4.5);
        Circles(styled, green.Value).Count.ShouldBe(2, "§7: the marker fill is the line colour");

        using var bare = new ChartRendererTests();
        IReadOnlyList<IrOp> markersOnly = bare.Paint(Chart(
            LinePlot(Line(0, "markers only", [10.0, 20.0], Circle()) with
            {
                Line = new LineStyle(null, null, true, false, false),
            }),
            Axes()));

        Polylines(markersOnly, Accent1).ShouldBeEmpty("a:noFill states that nothing is stroked");
        Circles(markersOnly, Accent1).Count.ShouldBe(2);
    }

    /// <summary>
    /// §1's combo: bars first and the line over them, on one pair of axes, with §7's index running
    /// on across the two plots.
    /// </summary>
    [Fact]
    public void A_bar_and_line_combo_draws_the_bars_then_the_line_on_the_shared_axes()
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [ColumnPlot(), LinePlot(Line(2, "target", [12.0, 18.0, 22.0], Circle()))],
                Axes(),
                Fill: null,
                Line: null),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        // The two bar series are accents 1 and 2; the line is the third c:ser of the plot area and
        // takes accent 3 rather than restarting the cycle (FS-05 OPEN-35).
        int lastBar = LastIndex(ops, static op => op is IrFillRectOp rect && rect.Rgba is Accent1 or Accent2);
        int line = LastIndex(ops, static op => op is IrStrokePathOp path && path.Rgba == Accent3);
        lastBar.ShouldBeGreaterThan(0);
        line.ShouldBeGreaterThan(lastBar, "§1: document order, so the line paints over the bars");

        // One clip around both: §4 step 7 wraps the series geometry, and the line is series geometry.
        ops.OfType<IrClipRectOp>().Count().ShouldBe(1);

        // The line's vertices sit at the bars' slot centres: three slots across the same plot.
        IrRect plot = SeriesClip(ops);
        Polylines(ops, Accent3).ShouldHaveSingleItem().Path[0].Args[0]
            .ShouldBe(plot.X + (plot.W / 6.0), 1e-9);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty("a combo on one pair of axes is drawn whole");
    }

    /// <summary>A line plot on a second axis pair is §5.1's, and §5.1 is M4: W4019, not drawn.</summary>
    [Fact]
    public void A_line_plot_on_a_second_axis_pair_is_not_drawn_and_W4019_says_so()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            .. Axes(),
            Axes()[0] with { Id = 3, CrossAxisId = 4, Deleted = true },
            Axes()[1] with { Id = 4, CrossAxisId = 3, MajorGridlines = false },
        ];

        ChartSpace chart = Chart(ColumnPlot(), axes) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [ColumnPlot(), LinePlot(Line(2, "secondary", [500.0, 800.0, 650.0])) with { AxisIds = [3, 4] }],
                axes,
                Fill: null,
                Line: null),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        Polylines(ops, Accent3).ShouldBeEmpty();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.SecondaryAxisSeriesNotRendered, StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A line plot sharing a horizontal bar plot's axes is not drawn, and the entry says why.
    /// </summary>
    [Fact]
    public void A_line_plot_on_a_horizontal_bar_plots_axes_is_reported_rather_than_drawn()
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [ColumnPlot() with { BarDir = BarDirection.Bar }, LinePlot(Line(2, "across", [12.0, 18.0, 22.0]))],
                Axes(),
                Fill: null,
                Line: null),
        };

        Polylines(Paint(chart), Accent3).ShouldBeEmpty();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_BarClustered).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A plot the plan leaves out takes the §12 constructs inside it along — markers, smooth, labels,
    /// explosion — each <c>unsupported</c> with the omission's own detail, rather than letting them
    /// vanish with the §12 sentence the drawn chart retired.
    /// </summary>
    [Fact]
    public void A_plot_left_out_of_the_plan_reports_the_constructs_inside_it_unsupported()
    {
        // A line plot with markers and a smoothed series, bound to a second axis pair.
        IReadOnlyList<ChartAxis> axes =
        [
            .. Axes(),
            Axes()[0] with { Id = 3, CrossAxisId = 4, Deleted = true },
            Axes()[1] with { Id = 4, CrossAxisId = 3, MajorGridlines = false },
        ];

        ChartSeries smoothed = Line(2, "secondary", [500.0, 800.0, 650.0], Circle()) with { Smooth = true };
        ChartPlot secondary = LinePlot(smoothed) with { AxisIds = [3, 4] };
        Plan(Chart(ColumnPlot(), axes) with
        {
            PlotArea = new PlotArea(Layout: null, [ColumnPlot(), secondary], axes, Fill: null, Line: null),
        }).ShouldNotBeNull();

        CompatibilityReport report = Report();
        foreach (string id in new[] { Features.F_CHT_Line, Features.F_CHT_Markers, Features.F_CHT_Smooth })
        {
            FeatureEntry entry = report.Features
                .Where(candidate => string.Equals(candidate.Id, id, StringComparison.Ordinal))
                .ToList()
                .ShouldHaveSingleItem(id);
            entry.Status.ShouldBe(FeatureStatus.Unsupported, id);
            entry.Detail.ShouldNotBeNull(id);
            entry.Detail.ShouldContain("second c:axId pair", Case.Sensitive, id);
        }

        report.Warnings.ShouldNotContain(
            static warning => string.Equals(warning.Code, ChartWarnings.SmoothRenderedStraight, StringComparison.Ordinal),
            "nothing was drawn straight: W4019 is the omitted plot's sentence");

        // An unsupported family beside the bars: its explosion and its labels are reported with it,
        // and neither W4007 nor W4013 is raised — both are sentences about a drawing.
        using var pie = new ChartRendererTests();
        ChartPlot exploded = ColumnPlot() with
        {
            Element = "pieChart",
            BarDir = null,
            Grouping = null,
            AxisIds = [],
            Labels = new DataLabels(
                Deleted: false,
                ShowLegendKey: null,
                ShowValue: true,
                ShowCategoryName: null,
                ShowSeriesName: null,
                ShowPercent: null,
                ShowBubbleSize: null,
                Position: null,
                Separator: null,
                NumberFormat: null,
                TxPr: null),
            Series = [Series(0, "slices", [1.0, 2.0, 3.0]) with { Explosion = 25 }],
        };
        pie.Plan(Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(Layout: null, [ColumnPlot(), exploded], Axes(), Fill: null, Line: null),
        }).ShouldNotBeNull();

        CompatibilityReport pieReport = pie.Report();
        Status(pieReport, Features.F_CHT_Pie).ShouldBe(FeatureStatus.Unsupported);
        Status(pieReport, Features.F_CHT_PieExplosion).ShouldBe(FeatureStatus.Unsupported);
        Status(pieReport, Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Unsupported);
        pieReport.Warnings.Select(static warning => warning.Code)
            .ShouldNotContain(ChartWarnings.PieExplosionIgnored);
        pieReport.Warnings.Select(static warning => warning.Code)
            .ShouldNotContain(ChartWarnings.DataLabelsNotRendered);
    }

    /// <summary>§3.2's stacked arm: the frame draws, the series do not, W4003 says so.</summary>
    [Fact]
    public void A_stacked_line_plot_draws_its_frame_and_reports_its_series_unsupported()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(Line(0, "stacked", [10.0, 20.0], Circle())) with { Grouping = Grouping.PercentStacked },
            Axes()));

        Polylines(ops, Accent1).ShouldBeEmpty();
        Markers(ops, Accent1).ShouldBeEmpty();
        ops.OfType<IrTextOp>().ShouldNotBeEmpty("the axes are still labelled");

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.GroupingNotSupported, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldBe("Grouping 'percentStacked' not supported; series not rendered");
        Status(report, Features.F_CHT_Stacked).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Unsupported);
        report.Features.Any(static entry =>
            string.Equals(entry.Id, Features.F_CHT_Line, StringComparison.Ordinal))
            .ShouldBeFalse("a stacked line plot is §12's stacked row, not its line row");
    }

    /// <summary>
    /// Error bars and trendlines are not drawn, carry no warning code, and are reported on the
    /// series' family id (FS-05 OPEN-33, OPEN-34).
    /// </summary>
    [Theory]
    [InlineData("errBars", "OPEN-33")]
    [InlineData("trendline", "OPEN-34")]
    public void Error_bars_and_trendlines_are_reported_on_the_series_family_and_raise_no_code(
        string element,
        string row)
    {
        Plan(Chart(LinePlot(Line(0, "decorated", [10.0, 20.0]) with { Decorations = [element] }), Axes()))
            .ShouldNotBeNull();

        CompatibilityReport report = Report();
        FeatureEntry line = report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Line, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        line.Status.ShouldBe(FeatureStatus.Approximated);
        line.Detail.ShouldNotBeNull();
        line.Detail.ShouldContain(row);

        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty("FS-00 §15 rule 2: no code is invented for a shape FS-05's table has no row for");

        // And on a bar series, the bar family's id.
        using var bars = new ChartRendererTests();
        bars.Plan(Chart(
            ColumnPlot() with { Series = [Series(0, "bars", [10.0, 20.0]) with { Decorations = [element] }] },
            Axes())).ShouldNotBeNull();
        Status(bars.Report(), Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// The reader-to-renderer seam, once: error bars read out of a part's markup — not set on the
    /// model by hand — reach the line row as OPEN-33's entry, the series drawn and no code raised.
    /// </summary>
    [Fact]
    public void Error_bars_read_from_markup_reach_the_line_row_as_the_open_33_entry()
    {
        ChartSpace chart = ChartRun.Model($"""
            <c:chartSpace xmlns:c="{ChartParts.ChartNamespace}"><c:chart>
            <c:autoTitleDeleted val="1"/>
            <c:plotArea><c:layout/>
            <c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>
            <c:ser><c:idx val="0"/><c:order val="0"/>
            <c:errBars><c:errBarType val="both"/><c:errValType val="fixedVal"/><c:val val="1"/></c:errBars>
            <c:val><c:numRef><c:numCache><c:ptCount val="3"/><c:pt idx="0"><c:v>10</c:v></c:pt><c:pt idx="1"><c:v>20</c:v></c:pt><c:pt idx="2"><c:v>15</c:v></c:pt></c:numCache></c:numRef></c:val>
            </c:ser>
            <c:axId val="1"/><c:axId val="2"/></c:lineChart>
            <c:catAx><c:axId val="1"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:crossAx val="2"/></c:catAx>
            <c:valAx><c:axId val="2"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="l"/><c:crossAx val="1"/></c:valAx>
            </c:plotArea></c:chart></c:chartSpace>
            """).ShouldNotBeNull();

        Polylines(Paint(chart), Accent1).ShouldHaveSingleItem("the series itself is drawn");

        CompatibilityReport report = Report();
        FeatureEntry line = report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Line, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        line.Status.ShouldBe(FeatureStatus.Approximated);
        line.Detail.ShouldNotBeNull();
        line.Detail.ShouldContain("OPEN-33");

        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty("FS-00 §15 rule 2: no code is invented for a construct FS-05's table has no row for");
    }

    /// <summary>A plot's drop lines are not drawn, and the plot's family id says so.</summary>
    [Fact]
    public void A_line_plots_drop_lines_are_reported_on_the_line_row()
    {
        Plan(Chart(LinePlot(Line(0, "dropped", [10.0, 20.0])) with { Decorations = ["dropLines"] }, Axes()))
            .ShouldNotBeNull();

        Status(Report(), Features.F_CHT_Line).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>A no-cache line series keeps its legend entry and plots nothing (§2, W4001).</summary>
    [Fact]
    public void A_no_cache_line_series_keeps_its_legend_sample_and_plots_nothing()
    {
        ChartSpace chart = Chart(
            LinePlot(
                Line(0, "measured", [10.0, 20.0], Circle()),
                Line(1, "forecast", [0.0], Circle()) with { Values = null }),
            Axes()) with
        {
            Legend = new ChartLegend(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        // The no-data series' only ink is its legend sample: one 19.20 pt line and one marker.
        IrStrokePathOp sample = Polylines(ops, Accent2).ShouldHaveSingleItem();
        (sample.Path[1].Args[0] - sample.Path[0].Args[0]).ShouldBe(19.20, 1e-9);
        Circles(ops, Accent2).Count.ShouldBe(1);

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.SeriesHasNoCache, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldContain("forecast");
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>§9's line sample: 19.20 pt at the series' width and colour, the marker centred on it.</summary>
    [Fact]
    public void The_legend_sample_is_a_line_with_the_series_marker_centred_on_it()
    {
        ChartSpace chart = Chart(LinePlot(Line(0, "only", [10.0, 20.0], Circle())), Axes()) with
        {
            Legend = new ChartLegend(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        IrRect plot = SeriesClip(ops);

        // The sample is the one accent1 stroke right of the plot.
        IrStrokePathOp sample = Polylines(ops, Accent1)
            .Where(op => op.Path[0].Args[0] > plot.X + plot.W)
            .ToList()
            .ShouldHaveSingleItem();
        sample.WidthPt.ShouldBe(2.25);
        sample.Path[0].Args[1].ShouldBe(sample.Path[1].Args[1], "horizontal");
        double length = sample.Path[1].Args[0] - sample.Path[0].Args[0];
        length.ShouldBe(19.20, 1e-9);

        IrFillPathOp marker = Circles(ops, Accent1)
            .Where(op => op.Path[0].Args[0] > plot.X + plot.W)
            .ToList()
            .ShouldHaveSingleItem();
        double centre = (marker.Path[0].Args[0] + marker.Path[2].Args[4]) / 2.0;
        centre.ShouldBe(sample.Path[0].Args[0] + (length / 2.0), 1e-9, "§9: centred on the line");

        // And the text starts 2.15 pt after the sample, not after a 4.94 pt square.
        IrTextOp text = ops.OfType<IrTextOp>().Single(static op => op.Unicode == "only");
        text.XPt.ShouldBe(sample.Path[1].Args[0] + 2.15, 1e-9);
    }

    /// <summary>
    /// A value millions of plot heights off an explicit axis is held there — finite, bounded — and
    /// the entry says so (FS-05 OPEN-35).
    /// </summary>
    [Fact]
    public void A_vertex_far_outside_an_explicit_axis_is_held_and_reported()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0],
            Axes()[1] with { Scaling = new AxisScaling(0.0, 10.0, null, false) },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(Line(0, "wild", [5.0, 1e300, 5.0])), axes));
        IrStrokePathOp line = Polylines(ops, Accent1).ShouldHaveSingleItem();
        line.Path.SelectMany(static seg => seg.Args).ShouldAllBe(static arg => double.IsFinite(arg) && Math.Abs(arg) < 1e12);

        FeatureEntry entry = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Line, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("million plot heights");
    }

    /// <summary>A <c>c:size</c> outside <c>ST_MarkerSize</c> is read as absent: §8's 5 pt.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    [InlineData(500)]
    public void A_marker_size_outside_its_type_takes_section_8s_default(int size)
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(Line(0, "sized", [10.0, 20.0], new Marker("square", size, null, null))),
            Axes()));

        Markers(ops, Accent1).ShouldAllBe(static op =>
            Math.Abs(op.Path[1].Args[0] - op.Path[0].Args[0] - 5.0) < 1e-9);
    }

    /// <summary>
    /// §7's varyColors arm on a single-series line plot is not drawn, and the entry says so
    /// (FS-05 OPEN-35).
    /// </summary>
    [Fact]
    public void Vary_colors_on_a_single_series_line_is_reported()
    {
        Plan(Chart(LinePlot(Line(0, "varied", [10.0, 20.0])) with { VaryColors = true }, Axes()))
            .ShouldNotBeNull();

        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    // ------------------------------------------------------------------ helpers ---

    private IReadOnlyList<IrOp> Paint(ChartSpace chart) =>
        Plan(chart)
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));

    /// <summary>§4 step 7's series clip — the plot rectangle the plan drew its series inside.</summary>
    private static IrRect SeriesClip(IReadOnlyList<IrOp> ops) =>
        ops.OfType<IrClipRectOp>().ToList().ShouldHaveSingleItem("one clip around the series").Rect;

    /// <summary>Every M/L-only stroke in one colour: the polylines, and any legend sample.</summary>
    private static List<IrStrokePathOp> Polylines(IReadOnlyList<IrOp> ops, uint rgba) =>
    [
        .. ops.OfType<IrStrokePathOp>()
            .Where(op => op.Rgba == rgba && op.Path.All(static seg => seg.Cmd is 'M' or 'L')),
    ];

    /// <summary>Every filled marker in one colour.</summary>
    private static List<IrFillPathOp> Markers(IReadOnlyList<IrOp> ops, uint rgba) =>
        [.. ops.OfType<IrFillPathOp>().Where(op => op.Rgba == rgba)];

    /// <summary>Every filled §8 circle in one colour — four cubic segments.</summary>
    private static List<IrFillPathOp> Circles(IReadOnlyList<IrOp> ops, uint rgba) =>
        [.. Markers(ops, rgba).Where(static op => op.Path.Count(static seg => seg.Cmd == 'C') == 4)];

    private static bool IsSquare(IReadOnlyList<IrPathSeg> path) =>
        path.Count == 5
        && path[0].Args[1] == path[1].Args[1]
        && path[1].Args[0] == path[2].Args[0];

    private static bool IsDiamond(IReadOnlyList<IrPathSeg> path) =>
        path.Count == 5
        && path[0].Args[0] == path[2].Args[0]
        && path[1].Args[1] == path[3].Args[1];

    private static int LastIndex(IReadOnlyList<IrOp> ops, Func<IrOp, bool> match)
    {
        for (int index = ops.Count - 1; index >= 0; index--)
        {
            if (match(ops[index]))
            {
                return index;
            }
        }

        return -1;
    }

    private static Marker Circle() => new("circle", 5, null, null);

    private static ChartPlot LinePlot(params ChartSeries[] series) => new(
        "lineChart",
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

    /// <summary>One line series; a <see langword="null"/> value is a point the cache does not state.</summary>
    private static ChartSeries Line(int index, string name, IReadOnlyList<double?> values, Marker? marker = null) =>
        Series(index, name, [.. values.Select(static value => value ?? 0.0)]) with
        {
            Marker = marker,
            Values = new DataRef(
                true,
                true,
                false,
                values.Count,
                null,
                [
                    .. values
                        .Select(static (value, at) => (value, at))
                        .Where(static pair => pair.value is not null)
                        .Select(static pair => new CachePoint(pair.at, pair.value, null, null)),
                ]),
        };
}
