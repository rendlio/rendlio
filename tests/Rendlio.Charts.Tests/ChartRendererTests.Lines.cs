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
        IrRect plot = PlotRect(ops);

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

        IrRect plot = PlotRect(ops);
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

        IrRect plot = PlotRect(ops);
        IrStrokePathOp line = Polylines(ops, Accent1).ShouldHaveSingleItem();
        line.Path.Count.ShouldBe(3);

        // The axis is §5 over {5, 4, 0}: 0…6 at unit 1 (pad 0.25 → 5.25), so y(0) is the plot's
        // bottom edge.
        line.Path[1].Args[1].ShouldBe(plot.Y + plot.H, 1e-9, "the blank is a zero");
        Circles(ops, Accent1).Count.ShouldBe(3, "the substituted zero is a point and draws a marker");
    }

    /// <summary>
    /// §6's last sentence on the line family, read out of a part's markup: an error cached value is a
    /// blank point, so every blank rule treats a <c>#N/A</c> or a <c>#DIV/0!</c> as it treats a point
    /// the cache does not state — <c>gap</c> breaks the line at it, <c>zero</c> plots it at 0 and
    /// <c>span</c> joins its numeric neighbours across it.
    /// </summary>
    /// <remarks>
    /// The rows above build their blanks as absent <c>c:pt</c> elements. An error value is the other
    /// absence §6 names: the point is there with its index and its value is not a number, so a reading
    /// that turned it into one — a zero, say — would leave every one of those rows green.
    /// </remarks>
    /// <param name="rule">The chart's <c>c:dispBlanksAs</c>.</param>
    [Theory]
    [InlineData("gap")]
    [InlineData("zero")]
    [InlineData("span")]
    public void An_error_cached_value_is_a_blank_point_under_each_blank_rule(string rule)
    {
        // Slots 0…5 hold 5, 7, #N/A, 4, 9, #DIV/0!.
        ChartSpace chart = ChartRun.Model($"""
            <c:chartSpace xmlns:c="{ChartParts.ChartNamespace}"><c:chart>
            <c:autoTitleDeleted val="1"/>
            <c:plotArea><c:layout/>
            <c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>
            <c:ser><c:idx val="0"/><c:order val="0"/>
            <c:marker><c:symbol val="circle"/><c:size val="5"/></c:marker>
            <c:val><c:numRef><c:numCache><c:ptCount val="6"/><c:pt idx="0"><c:v>5</c:v></c:pt><c:pt idx="1"><c:v>7</c:v></c:pt><c:pt idx="2"><c:v>#N/A</c:v></c:pt><c:pt idx="3"><c:v>4</c:v></c:pt><c:pt idx="4"><c:v>9</c:v></c:pt><c:pt idx="5"><c:v>#DIV/0!</c:v></c:pt></c:numCache></c:numRef></c:val><c:smooth val="0"/>
            </c:ser>
            <c:axId val="1"/><c:axId val="2"/></c:lineChart>
            <c:catAx><c:axId val="1"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:crossAx val="2"/></c:catAx>
            <c:valAx><c:axId val="2"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="l"/><c:crossAx val="1"/></c:valAx>
            </c:plotArea><c:plotVisOnly val="1"/><c:dispBlanksAs val="{rule}"/></c:chart></c:chartSpace>
            """).ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = Paint(chart);
        IrRect plot = PlotRect(ops);
        double slot = plot.W / 6.0;
        List<IrStrokePathOp> runs = Polylines(ops, Accent1);

        switch (rule)
        {
            case "gap":
                runs.Select(static run => run.Path.Count).ShouldBe([2, 2], "slots 0–1 and 3–4: each error ends a run");
                Circles(ops, Accent1).Count.ShouldBe(4, "an error value is no point to mark");
                break;

            case "zero":
                IrStrokePathOp zeroed = runs.ShouldHaveSingleItem();
                zeroed.Path.Count.ShouldBe(6, "each error is a vertex at 0");

                // §5 over 0…9 starts the axis at 0, so y(0) is the plot's bottom edge.
                zeroed.Path[2].Args[1].ShouldBe(plot.Y + plot.H, 1e-9, "#N/A is plotted at 0");
                zeroed.Path[5].Args[1].ShouldBe(plot.Y + plot.H, 1e-9, "#DIV/0! is plotted at 0");
                Circles(ops, Accent1).Count.ShouldBe(6, "a substituted zero takes the marker any point takes");
                break;

            default:
                rule.ShouldBe("span");
                IrStrokePathOp spanned = runs.ShouldHaveSingleItem();
                int[] numeric = [0, 1, 3, 4];
                spanned.Path.Count.ShouldBe(numeric.Length, "one vertex per numeric point, none for an error");
                for (int at = 0; at < numeric.Length; at++)
                {
                    spanned.Path[at].Args[0].ShouldBe(
                        plot.X + ((numeric[at] + 0.5) * slot),
                        1e-9,
                        $"vertex {at} is slot {numeric[at]}'s");
                }

                Circles(ops, Accent1).Count.ShouldBe(4, "an error value under span draws no marker");
                break;
        }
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

    /// <summary>§3.6: a series' <c>c:smooth</c> is one cubic a segment, through every point, and is <c>rendered</c>.</summary>
    [Fact]
    public void A_smoothed_series_is_one_curve_through_its_points()
    {
        ChartSeries series = Line(0, "smooth", [10.0, 30.0, 20.0], NoMarker());
        IReadOnlyList<IrOp> straight = Paint(Chart(LinePlot(series), Axes()));

        using var curved = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = curved.Paint(Chart(LinePlot(series with { Smooth = true }), Axes()));

        IrStrokePathOp line = ops.OfType<IrStrokePathOp>().Where(static op => op.Rgba == Accent1).ToList().ShouldHaveSingleItem();
        string.Concat(line.Path.Select(static seg => seg.Cmd)).ShouldBe("MCC");

        // The curve passes through the straight line's own vertices.
        IrStrokePathOp plain = Polylines(straight, Accent1).ShouldHaveSingleItem();
        for (int at = 0; at < 3; at++)
        {
            line.Path[at].Args[^2..].ShouldBe(plain.Path[at].Args, 1e-9);
        }

        CompatibilityReport report = curved.Report();
        report.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, ChartWarnings.SmoothRenderedStraight, StringComparison.Ordinal));
        Status(report, Features.F_CHT_Smooth).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// The plot's own <c>c:smooth</c> — <c>CT_LineChart</c>'s, not a series' — curves every series that
    /// states none; on a stacked plot, whose series are not drawn, it is <c>unsupported</c>.
    /// </summary>
    [Fact]
    public void A_plot_level_smooth_flag_curves_every_series()
    {
        ChartPlot plot = LinePlot(
            Line(0, "first", [10.0, 30.0, 20.0], NoMarker()) with { Smooth = null },
            Line(1, "second", [5.0, 15.0, 25.0], NoMarker()) with { Smooth = null });
        IReadOnlyList<IrOp> ops = Paint(Chart(plot with { Smooth = true }, Axes()));

        foreach (uint accent in new[] { Accent1, Accent2 })
        {
            string.Concat(ops.OfType<IrStrokePathOp>().Single(op => op.Rgba == accent).Path.Select(static seg => seg.Cmd))
                .ShouldBe("MCC");
        }

        Status(Report(), Features.F_CHT_Smooth).ShouldBe(FeatureStatus.Rendered);

        using var stacked = new ChartRendererTests();
        stacked.Plan(Chart(
            LinePlot(Line(0, "stacked", [10.0, 20.0]) with { Smooth = null }) with { Smooth = true, Grouping = Grouping.Stacked },
            Axes())).ShouldNotBeNull();
        Status(stacked.Report(), Features.F_CHT_Smooth).ShouldBe(FeatureStatus.Unsupported);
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
    /// §3.2: a line with no <c>c:marker</c> of its own has §8's cycle, whatever the plot's show-markers flag says —
    /// at twice the line's width and three points, in whole ones: 7 pt on a line of 2.25, 15 on one of 6.
    /// </summary>
    [Theory]
    [InlineData(null, null, 7.0)]
    [InlineData(true, 1.5, 6.0)]
    [InlineData(false, 6.0, 15.0)]
    public void A_line_has_markers_unless_it_says_that_it_has_none(bool? flag, double? width, double size)
    {
        ChartSeries series = Line(0, "unmarked", [10.0, 20.0]) with { Line = new LineStyle(null, width, false, false, false) };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series) with { ShowMarker = flag }, Axes()));

        List<IrFillPathOp> diamonds = Markers(ops, Accent1);
        diamonds.Count.ShouldBe(2, "one a point");
        diamonds.ShouldAllBe(op => IsDiamond(op.Path) && Math.Abs(op.Path[1].Args[0] - op.Path[3].Args[0] - size) < 1e-9);
        Status(Report(), Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);

        using var none = new ChartRendererTests();
        Markers(none.Paint(Chart(LinePlot(series with { Marker = NoMarker() }) with { ShowMarker = flag }, Axes())), Accent1).ShouldBeEmpty();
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
    /// §7: a point's own <c>a:ln</c> restyles the one segment that leads to it from the point before, and
    /// nothing else — and is drawn, so nothing is reported.
    /// </summary>
    [Fact]
    public void A_points_own_line_is_the_segment_that_leads_to_it()
    {
        var red = Rgba.FromRgb(255, 0, 0);
        ChartSeries series = Line(0, "restyled", [10.0, 20.0, 30.0, 15.0]) with
        {
            Points = [new DataPoint(2, null, new LineStyle(red, 3.0, false, false, false), null, null)],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()));

        IrStrokePathOp own = Polylines(ops, red.Value).ShouldHaveSingleItem();
        own.WidthPt.ShouldBe(3.0);
        own.Path.Count.ShouldBe(2);
        List<IrStrokePathOp> rest = Polylines(ops, Accent1);
        rest.Count.ShouldBe(2, "the stretches before it and after it");
        own.Path[0].Args.ShouldBe(rest[0].Path[^1].Args, "from the point before");
        own.Path[1].Args.ShouldBe(rest[1].Path[0].Args, "to the point it names");
        Status(Report(), Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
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
        Circles(styled, Accent1).Count.ShouldBe(2, "§7: the markers keep the cycle's colour");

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

        // The axes are between them, so each has its clip: §4 step 7 wraps the bars, and then the line.
        ops.OfType<IrClipRectOp>().Select(static op => op.Rect).ShouldBe([PlotRect(ops), PlotRect(ops)]);
        int axis = LastIndex(ops, static op => op is IrLineOp);
        axis.ShouldBeGreaterThan(lastBar);
        axis.ShouldBeLessThan(line);

        // The line's vertices sit at the bars' slot centres: three slots across the same plot.
        IrRect plot = PlotRect(ops);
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

        // And on an area series, the area family's: the row named, no code, and the polygon drawn.
        using var areas = new ChartRendererTests();
        Polygons(areas.Plan(Chart(
            AreaPlot(Sparse(0, "area", [10.0, 20.0]) with { Decorations = [element] }),
            Axes())).ShouldNotBeNull()).ShouldHaveSingleItem("the series itself is drawn");

        CompatibilityReport areaReport = areas.Report();
        FeatureEntry area = areaReport.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Area, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        area.Status.ShouldBe(FeatureStatus.Approximated);
        area.Detail.ShouldNotBeNull();
        area.Detail.ShouldContain(row);
        areaReport.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();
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
            <c:val><c:numRef><c:numCache><c:ptCount val="3"/><c:pt idx="0"><c:v>10</c:v></c:pt><c:pt idx="1"><c:v>20</c:v></c:pt><c:pt idx="2"><c:v>15</c:v></c:pt></c:numCache></c:numRef></c:val><c:smooth val="0"/>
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
        IrRect plot = PlotRect(ops);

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

        // And the text starts 2.1 pt after the sample, not after a square.
        IrTextOp text = ops.OfType<IrTextOp>().Single(static op => op.Unicode == "only");
        text.XPt.ShouldBe(sample.Path[1].Args[0] + 2.1, 1e-9);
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

    /// <summary>A <c>c:size</c> outside <c>ST_MarkerSize</c> is read as absent: the 5 pt of a marker that states none.</summary>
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
    /// §7 and §9: one series whose colours vary takes the cycle point by point — the segment that leads to a
    /// point, its marker and its symbol — and the legend lists the points by their categories.
    /// </summary>
    [Fact]
    public void Varied_colours_on_one_line_run_the_cycle_over_its_points()
    {
        ChartPlot plot = LinePlot(Line(0, "varied", [10.0, 20.0, 30.0], new Marker(null, null, null, null))) with { VaryColors = true };
        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { Legend = RightLegend() });
        double plotRight = PlotRect(ops).X + PlotRect(ops).W;

        List<uint> segments = [.. ops.OfType<IrStrokePathOp>().Where(op => op.WidthPt == 2.25 && op.Path[0].Args[0] < plotRight).Select(static op => op.Rgba)];
        segments.ShouldBe([Accent2, Accent3], "the first point has no segment to it");
        Markers(ops, Accent1).Count.ShouldBe(2, "a marker on the plot and one in the legend");
        IsDiamond(Markers(ops, Accent1)[0].Path).ShouldBeTrue("§8's cycle begins at the first point");
        IsSquare(Markers(ops, Accent2)[0].Path).ShouldBeTrue("and goes on at the second");

        string[] listed = [.. ops.OfType<IrTextOp>().Where(op => op.XPt > plotRight).Select(static op => op.Unicode)];
        listed.ShouldBe(["cat0", "cat1", "cat2"]);
        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
    }

    // ------------------------------------------------------ §7's marker paint ---

    /// <summary>
    /// §7: "marker fill = line colour unless <c>c:marker/c:spPr</c> overrides". A marker's own solid
    /// fill paints every marker of the series, its legend sample's included, and leaves the line in
    /// the series' colour.
    /// </summary>
    [Fact]
    public void A_markers_own_solid_fill_paints_the_markers_and_leaves_the_line_in_the_series_colour()
    {
        var red = Rgba.FromRgb(255, 0, 0);
        ChartSpace chart = Chart(
            LinePlot(Line(0, "painted", [10.0, 20.0, 30.0], new Marker("circle", 5, Solid(red), null))),
            Axes()) with
        {
            Legend = RightLegend(),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        double plotRight = PlotRect(ops).X + PlotRect(ops).W;

        Polylines(ops, Accent1).Where(op => op.Path[0].Args[0] < plotRight)
            .ToList()
            .ShouldHaveSingleItem("the override is the marker's, so the line keeps §7's cycle colour");

        List<IrFillPathOp> circles = Circles(ops, red.Value);
        circles.Count(op => op.Path[0].Args[0] < plotRight).ShouldBe(3, "one marker per point");
        circles.Count(op => op.Path[0].Args[0] > plotRight).ShouldBe(1, "§9: the series' own marker on its sample");
        Markers(ops, Accent1).ShouldBeEmpty("no marker anywhere takes the line colour the fill overrode");

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty("a solid fill is drawn as stated");
    }

    /// <summary>
    /// §7: a point's marker is recoloured by the point's own <c>c:marker</c>. An <c>a:solidFill</c> in the
    /// <c>c:dPt</c>'s own <c>c:spPr</c> fills nothing a line has, and Excel draws the marker as it was.
    /// </summary>
    [Fact]
    public void A_points_own_marker_is_recoloured_and_a_fill_beside_it_is_nobodys()
    {
        var green = Rgba.FromRgb(0, 128, 0);
        ChartSeries series = Line(0, "one green point", [10.0, 20.0, 30.0], Circle()) with
        {
            Points = [new DataPoint(1, null, null, new Marker(null, null, Solid(green), null), null)],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()));
        IrRect plot = PlotRect(ops);
        double slot = plot.W / 3.0;

        Polylines(ops, Accent1).ShouldHaveSingleItem("one run, in the series' colour").Path.Count.ShouldBe(3);
        CircleCentreX(Circles(ops, green.Value).ShouldHaveSingleItem("the point's own marker"))
            .ShouldBe(plot.X + (1.5 * slot), 1e-9, "at slot 1, the point the c:dPt names");
        Circles(ops, Accent1).Select(CircleCentreX)
            .ShouldBe([plot.X + (0.5 * slot), plot.X + (2.5 * slot)], 1e-9, "slots 0 and 2 keep the series' colour");
        Status(Report(), Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);

        using var filled = new ChartRendererTests();
        ops = filled.Paint(Chart(LinePlot(series with { Points = [new DataPoint(1, Solid(green), null, null, null)] }), Axes()));
        Circles(ops, green.Value).ShouldBeEmpty();
        Circles(ops, Accent1).Count.ShouldBe(3);
    }

    /// <summary>
    /// A marker's own <c>c:spPr</c> is its paint — FS-05 OPEN-35(d): <c>a:noFill</c> leaves a filled
    /// shape hollow, its <c>a:ln</c> is stroked over the shape at the line's own width or §8's 0.75 pt
    /// pen, and a stroked shape is drawn with that pen in place of the fill colour.
    /// </summary>
    [Fact]
    public void A_markers_own_no_fill_and_outline_are_the_paint_it_is_drawn_with()
    {
        // A hollow square with a red 1.5 pt outline: no fill at all, the outline alone.
        var red = Rgba.FromRgb(255, 0, 0);
        var none = new FillStyle(FillKind.None, null, null, false, false);
        IReadOnlyList<IrOp> hollow = Paint(Chart(
            LinePlot(Line(0, "hollow", [10.0, 20.0], new Marker("square", 5, none, new LineStyle(red, 1.5, false, false, false)))),
            Axes()));

        Markers(hollow, Accent1).ShouldBeEmpty("a:noFill: nothing is filled");
        List<IrStrokePathOp> outlines = [.. hollow.OfType<IrStrokePathOp>().Where(op => op.Rgba == red.Value)];
        outlines.Count.ShouldBe(2);
        outlines.ShouldAllBe(static op => op.WidthPt == 1.5 && IsSquare(op.Path));
        Polylines(hollow, Accent1).ShouldHaveSingleItem("the line is unaffected").WidthPt.ShouldBe(2.25);

        // A filled circle whose outline states a colour and no width: the fill is still §7's line
        // colour, and each outline is stroked straight after its own fill at §8's pen.
        using var ringed = new ChartRendererTests();
        var blue = Rgba.FromRgb(0, 0, 255);
        IReadOnlyList<IrOp> rings = ringed.Paint(Chart(
            LinePlot(Line(0, "ringed", [10.0, 20.0], new Marker("circle", 5, null, new LineStyle(blue, null, false, false, false)))),
            Axes()));

        Circles(rings, Accent1).Count.ShouldBe(2);
        for (int at = 0; at < rings.Count; at++)
        {
            if (rings[at] is IrFillPathOp { Rgba: Accent1 } fill)
            {
                IrStrokePathOp ring = rings[at + 1].ShouldBeOfType<IrStrokePathOp>("the outline follows its fill");
                ring.Rgba.ShouldBe(blue.Value);
                ring.WidthPt.ShouldBe(0.75, "§8's pen, since the a:ln states no width");
                ring.Path.Select(static seg => seg.Cmd).ShouldBe(fill.Path.Select(static seg => seg.Cmd));
                ring.Path.SelectMany(static seg => seg.Args)
                    .ShouldBe(fill.Path.SelectMany(static seg => seg.Args), "the outline is the shape's own path");
            }
        }

        // A stroked shape takes the outline's colour and width as its pen.
        using var crossed = new ChartRendererTests();
        var green = Rgba.FromRgb(0, 128, 0);
        IReadOnlyList<IrOp> xs = crossed.Paint(Chart(
            LinePlot(Line(0, "crossed", [10.0, 20.0], new Marker("x", 5, null, new LineStyle(green, 2.0, false, false, false)))),
            Axes()));

        List<IrStrokePathOp> pens = [.. xs.OfType<IrStrokePathOp>().Where(op => op.Rgba == green.Value)];
        pens.Count.ShouldBe(2);
        pens.ShouldAllBe(static op => op.WidthPt == 2.0 && op.Path.Count == 4);

        // And an outline the file switches off draws none: the circles are filled and nothing else.
        using var plain = new ChartRendererTests();
        IReadOnlyList<IrOp> filled = plain.Paint(Chart(
            LinePlot(Line(0, "plain", [10.0, 20.0], new Marker("circle", 5, null, new LineStyle(red, 3.0, true, false, false)))),
            Axes()));

        Circles(filled, Accent1).Count.ShouldBe(2);
        filled.OfType<IrStrokePathOp>().ShouldNotContain(op => op.Rgba == red.Value);
    }

    /// <summary>
    /// §7's W4015 arm for a marker's own fill and for a point's: a gradient is drawn as its first
    /// stop and a pattern as its foreground, each raising W4015 where it is stated, and each edged in the
    /// series' colour.
    /// </summary>
    [Fact]
    public void A_marker_gradient_or_a_point_pattern_is_drawn_as_a_solid_with_W4015()
    {
        var orange = Rgba.FromRgb(0xFF, 0x80, 0x00);
        var purple = Rgba.FromRgb(0x70, 0x30, 0xA0);
        ChartSeries series = Line(
            0,
            "graded",
            [10.0, 20.0, 30.0],
            new Marker("square", 5, new FillStyle(FillKind.Gradient, null, orange, false, false), null)) with
        {
            Points = [new DataPoint(2, null, null, new Marker(null, null, new FillStyle(FillKind.Pattern, null, purple, false, false), null), null)],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()));

        Markers(ops, orange.Value).Count.ShouldBe(2, "the series' gradient, as its first stop");
        IsSquare(Markers(ops, purple.Value).ShouldHaveSingleItem("the point's pattern, as its foreground").Path)
            .ShouldBeTrue("the symbol is still the series'");
        ops.OfType<IrStrokePathOp>().Count(static op => op.Rgba == Accent1 && op.Path.Count == 5).ShouldBe(3, "every marker's edge is the series' colour");

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning =>
            string.Equals(warning.Code, ChartWarnings.FillApproximatedAsSolid, StringComparison.Ordinal))
            .ShouldBe(2, "one where each fill is stated");
        FeatureEntry colours = report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_SeriesColors, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        colours.Status.ShouldBe(FeatureStatus.Approximated);
        colours.Detail.ShouldNotBeNull();
        colours.Detail.ShouldContain("first stop or foreground");
    }

    /// <summary>
    /// A point's own <c>c:marker</c> overrides the series' symbol in both directions: <c>none</c>
    /// leaves that point bare under a series that marks every point, and a stated symbol marks that
    /// point alone under a series whose symbol is <c>none</c>.
    /// </summary>
    [Fact]
    public void A_data_point_symbol_overrides_the_series_symbol_in_both_directions()
    {
        ChartSeries bareOne = Line(0, "one bare point", [10.0, 20.0, 30.0], Circle()) with
        {
            Points = [new DataPoint(1, null, null, new Marker("none", null, null, null), null)],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(bareOne), Axes()));
        IrRect plot = PlotRect(ops);
        double slot = plot.W / 3.0;

        Polylines(ops, Accent1).ShouldHaveSingleItem("the line runs through the bare point").Path.Count.ShouldBe(3);
        Circles(ops, Accent1).Select(CircleCentreX)
            .ShouldBe([plot.X + (0.5 * slot), plot.X + (2.5 * slot)], 1e-9);

        using var lone = new ChartRendererTests();
        ChartSeries markedOne = Line(0, "one marked point", [10.0, 20.0, 30.0], new Marker("none", null, null, null)) with
        {
            Points = [new DataPoint(2, null, null, new Marker("square", null, null, null), null)],
        };

        IReadOnlyList<IrOp> one = lone.Paint(Chart(LinePlot(markedOne), Axes()));
        IrRect onePlot = PlotRect(one);
        IrFillPathOp square = Markers(one, Accent1).ShouldHaveSingleItem("only the point that states a symbol");
        IsSquare(square.Path).ShouldBeTrue();
        ((square.Path[0].Args[0] + square.Path[1].Args[0]) / 2.0).ShouldBe(onePlot.X + (2.5 * onePlot.W / 3.0), 1e-9);
        (square.Path[1].Args[0] - square.Path[0].Args[0]).ShouldBe(5.0, 1e-9, "§8's default size: neither marker states one");
        Status(lone.Report(), Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§8's unknown arm on a point's own <c>c:marker</c>: that point is a circle, with W4014.</summary>
    [Fact]
    public void A_data_point_symbol_section_8_does_not_list_is_a_circle_and_W4014()
    {
        ChartSeries series = Line(0, "squares", [10.0, 20.0, 30.0], new Marker("square", 5, null, null)) with
        {
            Points = [new DataPoint(0, null, null, new Marker("hexagon", null, null, null), null)],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()));

        List<IrFillPathOp> markers = Markers(ops, Accent1);
        markers.Count.ShouldBe(3);
        markers.Count(static op => op.Path.Count(static seg => seg.Cmd == 'C') == 4).ShouldBe(1, "the unknown name is a circle");
        markers.Count(static op => IsSquare(op.Path)).ShouldBe(2, "the other points keep the series' square");

        CompatibilityReport report = Report();
        report.Warnings
            .Where(static warning => string.Equals(warning.Code, ChartWarnings.UnknownMarkerSymbol, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem()
            .Message.ShouldBe("Unknown marker symbol 'hexagon'; circle used");
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// §7: a line's colour is its <c>a:ln</c>'s and no marker's: those keep the cycle's colour beside a line of
    /// any other. An <c>a:solidFill</c> beside that <c>a:ln</c> colours neither (measured).
    /// </summary>
    [Fact]
    public void A_line_series_takes_its_colour_from_its_line_and_never_from_a_fill()
    {
        var purple = Rgba.FromRgb(0x70, 0x30, 0xA0);
        IReadOnlyList<IrOp> filled = Paint(Chart(
            LinePlot(Line(0, "filled", [10.0, 20.0], Circle()) with
            {
                Fill = Solid(purple),
                Line = new LineStyle(null, 4.0, false, false, false),
            }),
            Axes()));

        Polylines(filled, Accent1).ShouldHaveSingleItem().WidthPt.ShouldBe(4.0, "the a:ln's own width");
        Circles(filled, Accent1).Count.ShouldBe(2, "in the cycle's colour");
        Markers(filled, purple.Value).ShouldBeEmpty();

        using var stroked = new ChartRendererTests();
        var red = Rgba.FromRgb(255, 0, 0);
        IReadOnlyList<IrOp> both = stroked.Paint(Chart(
            LinePlot(Line(0, "both", [10.0, 20.0], Circle()) with
            {
                Fill = Solid(purple),
                Line = new LineStyle(red, null, false, false, false),
            }),
            Axes()));

        Polylines(both, red.Value).ShouldHaveSingleItem().WidthPt.ShouldBe(2.25);
        Circles(both, red.Value).ShouldBeEmpty();
        Circles(both, Accent1).Count.ShouldBe(2, "blue markers on a red line");
    }

    /// <summary>
    /// A width outside <c>a:ln</c>'s type — negative, not a number, infinite — is read as absent
    /// wherever a line takes one: §3.2's polyline, a marker's outline, and §3.1's bar outline. The
    /// IR validator refuses a negative width outright.
    /// </summary>
    [Theory]
    [InlineData(-3.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_line_width_outside_its_type_is_read_as_absent_wherever_a_line_takes_one(double width)
    {
        var red = Rgba.FromRgb(255, 0, 0);
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(Line(0, "odd", [10.0, 20.0], new Marker("x", 5, null, new LineStyle(red, width, false, false, false))) with
            {
                Line = new LineStyle(null, width, false, false, false),
            }),
            Axes()));

        Polylines(ops, Accent1).ShouldHaveSingleItem().WidthPt.ShouldBe(2.25, "§3.2's own width");
        List<IrStrokePathOp> pens = [.. ops.OfType<IrStrokePathOp>().Where(op => op.Rgba == red.Value)];
        pens.Count.ShouldBe(2);
        pens.ShouldAllBe(static op => op.WidthPt == 0.75, "§8's own pen");

        using var bars = new ChartRendererTests();
        IReadOnlyList<IrOp> outlined = bars.Paint(Chart(
            ColumnPlot() with
            {
                Series = [Series(0, "outlined", [10.0, 20.0]) with { Line = new LineStyle(red, width, false, false, false) }],
            },
            Axes()));

        List<IrStrokePathOp> outlines = [.. outlined.OfType<IrStrokePathOp>().Where(op => op.Rgba == red.Value)];
        outlines.Count.ShouldBe(2, "one outline per bar");
        outlines.ShouldAllBe(static op => op.WidthPt == 0.75);
    }

    // ------------------------------------------------- selection and order ---

    /// <summary>
    /// A drawable plot naming another <c>c:axId</c> pair is a second axis group however few axis
    /// elements the part declares: W4019, and the plot is reported rather than drawn.
    /// </summary>
    [Fact]
    public void A_plot_naming_another_pair_raises_W4019_though_the_part_declares_two_axes()
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [ColumnPlot(), LinePlot(Line(2, "elsewhere", [12.0, 18.0, 22.0])) with { AxisIds = [3, 4] }],
                Axes(),
                Fill: null,
                Line: null),
        };

        chart.PlotArea.Axes.Count.ShouldBe(2, "the arm under test is not §12's more-than-two-axes proxy");
        Polylines(Paint(chart), Accent3).ShouldBeEmpty();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.SecondaryAxisSeriesNotRendered, StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Unsupported);
        FeatureEntry line = report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Line, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        line.Status.ShouldBe(FeatureStatus.Unsupported);
        line.Detail.ShouldNotBeNull();
        line.Detail.ShouldContain("second c:axId pair");
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// Two line plots on one pair are both drawn, the second naming the pair in the other order —
    /// §1 binds a plot to the pair, not to the order its two <c>c:axId</c> children come in.
    /// </summary>
    [Fact]
    public void Two_line_plots_on_one_pair_are_both_drawn_whichever_order_they_name_it_in()
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [
                    LinePlot(Line(0, "first", [10.0, 20.0, 30.0])),
                    LinePlot(Line(1, "second", [15.0, 5.0, 25.0])) with { AxisIds = [2, 1] },
                ],
                Axes(),
                Fill: null,
                Line: null),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        Polylines(ops, Accent1).ShouldHaveSingleItem();
        Polylines(ops, Accent2).ShouldHaveSingleItem("§7's j runs on into the second plot (FS-05 OPEN-35)");
        ops.OfType<IrClipRectOp>().Select(static op => op.Rect).ShouldBe([PlotRect(ops), PlotRect(ops)], "a clip around each line, for its markers are not clipped");

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty("one pair, so no second axis group");
    }

    /// <summary>
    /// §4 step 7: a line is painted over the bars it shares its axes with, wherever the file writes it —
    /// Excel paints bars, then the axes, then lines — and §7's index follows the file.
    /// </summary>
    [Fact]
    public void A_line_plot_written_before_a_bar_plot_is_painted_over_the_bars_too()
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [
                    LinePlot(Line(0, "first", [12.0, 18.0, 22.0])),
                    ColumnPlot() with { Series = [Series(1, "a", [10.0, 20.0, 30.0]), Series(2, "b", [15.0, 5.0, 25.0])] },
                ],
                Axes(),
                Fill: null,
                Line: null),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        int line = LastIndex(ops, static op => op is IrStrokePathOp { Rgba: Accent1 });
        int lastBar = LastIndex(ops, static op => op is IrFillRectOp { Rgba: Accent2 or Accent3 });
        lastBar.ShouldBeGreaterThanOrEqualTo(0, "the bars are drawn");
        line.ShouldBeGreaterThan(lastBar);
        ops.OfType<IrFillRectOp>().ShouldNotContain(static op => op.Rgba == Accent1, "no bar takes the line's accent");

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §4 step 7's paint order inside one line plot: each series' polyline, then that series'
    /// markers, and the series in document order — so a later line paints over earlier markers.
    /// </summary>
    [Fact]
    public void Each_series_paints_its_polyline_then_its_markers_in_document_order()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(
            LinePlot(
                Line(0, "first", [10.0, 20.0], Circle()),
                Line(1, "second", [15.0, 25.0], Circle())),
            Axes()));

        List<string> order =
        [
            .. ops.Select(static op => op switch
                {
                    IrStrokePathOp { Rgba: Accent1, WidthPt: 2.25 } => "line 1",
                    IrFillPathOp { Rgba: Accent1 } => "marker 1",
                    IrStrokePathOp { Rgba: Accent2, WidthPt: 2.25 } => "line 2",
                    IrFillPathOp { Rgba: Accent2 } => "marker 2",
                    _ => null,
                })
                .OfType<string>(),
        ];

        order.ShouldBe(["line 1", "marker 1", "marker 1", "line 2", "marker 2", "marker 2"]);
    }

    /// <summary>
    /// A cache that lists its points out of <c>idx</c> order is drawn in slot order — one run, not
    /// three runs of one — read out of markup through the reader.
    /// </summary>
    [Fact]
    public void A_cache_listing_its_points_out_of_idx_order_is_drawn_in_slot_order()
    {
        ChartSpace chart = ChartRun.Model($"""
            <c:chartSpace xmlns:c="{ChartParts.ChartNamespace}"><c:chart>
            <c:autoTitleDeleted val="1"/>
            <c:plotArea><c:layout/>
            <c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>
            <c:ser><c:idx val="0"/><c:order val="0"/>
            <c:val><c:numRef><c:numCache><c:ptCount val="3"/><c:pt idx="2"><c:v>15</c:v></c:pt><c:pt idx="0"><c:v>10</c:v></c:pt><c:pt idx="1"><c:v>20</c:v></c:pt></c:numCache></c:numRef></c:val><c:smooth val="0"/>
            </c:ser>
            <c:axId val="1"/><c:axId val="2"/></c:lineChart>
            <c:catAx><c:axId val="1"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:crossAx val="2"/></c:catAx>
            <c:valAx><c:axId val="2"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="l"/><c:crossAx val="1"/></c:valAx>
            </c:plotArea></c:chart></c:chartSpace>
            """).ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = Paint(chart);
        IrRect plot = PlotRect(ops);
        double slot = plot.W / 3.0;

        IrStrokePathOp line = Polylines(ops, Accent1).ShouldHaveSingleItem("the three slots are consecutive: one run");
        line.Path.Select(static seg => seg.Cmd).ShouldBe(['M', 'L', 'L']);
        line.Path.Select(static seg => seg.Args[0])
            .ShouldBe([plot.X + (0.5 * slot), plot.X + (1.5 * slot), plot.X + (2.5 * slot)], 1e-9);

        // §5 over 10…20: include-zero gives 0, the pad takes 20 to 21, the unit is 5 and the snap
        // 0…25 — so the vertices read 10, 20, 15 in slot order, not in the cache's order.
        double Y(double value) => plot.Y + plot.H - (value / 25.0 * plot.H);
        line.Path.Select(static seg => seg.Args[1]).ShouldBe([Y(10.0), Y(20.0), Y(15.0)], 1e-9);
    }

    /// <summary>
    /// §5.2's M1S arm under a line: a <c>c:dateAx</c> on the drawn pair is a category axis — the
    /// points at §3.2's slot centres — with W4017.
    /// </summary>
    [Fact]
    public void A_line_on_a_date_axis_is_drawn_at_its_slot_centres_with_W4017()
    {
        IReadOnlyList<ChartAxis> axes = [Axes()[0] with { Kind = AxisKind.Date }, Axes()[1]];
        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(Line(0, "dated", [10.0, 20.0, 30.0])), axes));
        IrRect plot = PlotRect(ops);
        double slot = plot.W / 3.0;

        Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Select(static seg => seg.Args[0])
            .ShouldBe([plot.X + (0.5 * slot), plot.X + (1.5 * slot), plot.X + (2.5 * slot)], 1e-9);

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.DateAxisTreatedAsCategory, StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        Status(report, Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Approximated);
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
    }

    // ------------------------------------------------- stacked and no room ---

    /// <summary>
    /// A series' own <c>c:smooth</c> in a stacked plot rides on a series that is not drawn:
    /// <c>unsupported</c>, and no W4004, whose sentence is about segments that were drawn.
    /// </summary>
    [Fact]
    public void A_smoothed_series_in_a_stacked_line_plot_is_unsupported_and_raises_no_W4004()
    {
        Plan(Chart(
            LinePlot(Line(0, "stacked", [10.0, 20.0]) with { Smooth = true }) with { Grouping = Grouping.Stacked },
            Axes())).ShouldNotBeNull();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Smooth).ShouldBe(FeatureStatus.Unsupported);
        report.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, ChartWarnings.SmoothRenderedStraight, StringComparison.Ordinal));
    }

    /// <summary>
    /// A stacked plot left out beside a drawn line is reported on §12's stacked row — "<c>c:grouping</c>
    /// stacked or percentStacked on a bar, line or area plot" — and not on its family's.
    /// </summary>
    /// <remarks>
    /// The area family draws, so a stacked area on the line's own pair is planned as §3.4's stacked
    /// arm plans it — its frame shares the line's axes and W4003 says its series are not drawn —
    /// rather than omitted with W4002 as a family no plan drew; the row it lands on is the same.
    /// </remarks>
    [Fact]
    public void A_stacked_plot_left_out_beside_a_drawn_line_is_reported_on_the_stacked_row()
    {
        ChartPlot area = ColumnPlot() with
        {
            Element = "areaChart",
            BarDir = null,
            Grouping = Grouping.Stacked,
            Series = [Series(1, "area", [5.0, 6.0, 7.0])],
        };

        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(Layout: null, [LinePlot(Line(0, "drawn", [10.0, 20.0, 30.0])), area], Axes(), Fill: null, Line: null),
        };

        Polylines(Paint(chart), Accent1).ShouldHaveSingleItem();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.GroupingNotSupported, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldBe("Grouping 'stacked' not supported; series not rendered");
        report.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, ChartWarnings.ChartTypeNotSupported, StringComparison.Ordinal));
        Status(report, Features.F_CHT_Stacked).ShouldBe(FeatureStatus.Unsupported);
        report.Features.ShouldNotContain(
            static entry => string.Equals(entry.Id, Features.F_CHT_Area, StringComparison.Ordinal),
            "§12 gives a stacked area the stacked row, not the area row");
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A line chart whose frame leaves no plot rectangle reports its line and its markers — which
    /// were claimed drawn before the rectangle was known — at <c>approximated</c>.
    /// </summary>
    [Fact]
    public void A_line_chart_with_no_room_for_a_plot_reports_its_line_and_markers_approximated()
    {
        // 12 × 12 pt: §4 step 1's 6 pt inset alone takes the whole of it.
        ChartRenderer.Plan(
            Chart(LinePlot(Line(0, "squeezed", [10.0, 20.0], Circle())), Axes()),
            new IrRect(10.0, 20.0, 12.0, 12.0),
            Context(),
            ReportLocation.ForObject("Sheet1", "Chart 1"))
            .ShouldNotBeNull();

        CompatibilityReport report = Report();
        foreach (string id in new[] { Features.F_CHT_Line, Features.F_CHT_Markers })
        {
            FeatureEntry entry = report.Features
                .Where(candidate => string.Equals(candidate.Id, id, StringComparison.Ordinal))
                .ToList()
                .ShouldHaveSingleItem(id);
            entry.Status.ShouldBe(FeatureStatus.Approximated, id);
            entry.Detail.ShouldNotBeNull(id);
            entry.Detail.ShouldContain("no rectangle for the plot", Case.Sensitive, id);
        }
    }

    // ----------------------------------------------------------- §9's samples ---

    /// <summary>
    /// §9: every sample of a legend is as wide as its widest. Beside a line a bar's is a box of the line's
    /// 19.20 pt, and all the texts start at one place (measured).
    /// </summary>
    [Fact]
    public void Every_sample_of_a_combos_legend_is_as_wide_as_its_lines()
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [ColumnPlot(), LinePlot(Line(2, "target", [12.0, 18.0, 22.0], Circle()))],
                Axes(),
                Fill: null,
                Line: null),
            Legend = RightLegend(),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        double plotRight = PlotRect(ops).X + PlotRect(ops).W;

        List<IrFillRectOp> boxes =
            [.. ops.OfType<IrFillRectOp>().Where(op => op.Rect.X > plotRight && op.Rgba is Accent1 or Accent2)];
        boxes.Count.ShouldBe(2, "one box per bar series");
        boxes.ShouldAllBe(static op => Math.Abs(op.Rect.W - 19.20) < 1e-9 && Math.Abs(op.Rect.H - 5.5) < 1e-9);

        IrStrokePathOp sample = Polylines(ops, Accent3).Where(op => op.Path[0].Args[0] > plotRight)
            .ToList()
            .ShouldHaveSingleItem("the line series' sample");
        (sample.Path[1].Args[0] - sample.Path[0].Args[0]).ShouldBe(19.20, 1e-9);
        CircleCentreX(Circles(ops, Accent3).Where(op => op.Path[0].Args[0] > plotRight).ToList().ShouldHaveSingleItem())
            .ShouldBe(sample.Path[0].Args[0] + 9.60, 1e-9, "§9: the series marker centred on its line");

        // One column: every sample starts at one x, and each text after its own sample.
        double left = boxes[0].Rect.X;
        boxes[1].Rect.X.ShouldBe(left, 1e-9);
        sample.Path[0].Args[0].ShouldBe(left, 1e-9);
        Text(ops, "first").XPt.ShouldBe(left + 19.20 + 2.1, 1e-9);
        Text(ops, "second").XPt.ShouldBe(left + 19.20 + 2.1, 1e-9);
        Text(ops, "target").XPt.ShouldBe(left + 19.20 + 2.1, 1e-9);

        // §9's document order, top down.
        Text(ops, "first").YBaselinePt.ShouldBeLessThan(Text(ops, "second").YBaselinePt);
        Text(ops, "second").YBaselinePt.ShouldBeLessThan(Text(ops, "target").YBaselinePt);
    }

    /// <summary>
    /// §9's line sample is the series' own look, whatever of it there is — FS-05 OPEN-35(j): a
    /// series with no marker shows its line alone, and one whose <c>a:ln</c> is <c>a:noFill</c> its
    /// marker alone, in the middle of the place the other's line has (measured).
    /// </summary>
    [Fact]
    public void A_legend_sample_draws_only_what_its_series_draws()
    {
        ChartSpace chart = Chart(
            LinePlot(
                Line(0, "plain", [10.0, 20.0], NoMarker()),
                Line(1, "dots", [15.0, 25.0], Circle()) with { Line = new LineStyle(null, null, true, false, false) }),
            Axes()) with
        {
            Legend = RightLegend(),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        double plotRight = PlotRect(ops).X + PlotRect(ops).W;

        IrStrokePathOp line = Polylines(ops, Accent1).Where(op => op.Path[0].Args[0] > plotRight)
            .ToList()
            .ShouldHaveSingleItem("the marker-less series' sample is its line");
        Markers(ops, Accent1).ShouldBeEmpty("and no marker anywhere");

        Polylines(ops, Accent2).ShouldBeEmpty("a:noFill: no line in the plot and none in the legend");
        IrFillPathOp dot = Circles(ops, Accent2).Where(op => op.Path[0].Args[0] > plotRight)
            .ToList()
            .ShouldHaveSingleItem("the line-less series' sample is its marker");

        CircleCentreX(dot).ShouldBe(line.Path[0].Args[0] + 9.60, 1e-9);
        Text(ops, "dots").XPt.ShouldBe(line.Path[0].Args[0] + 21.3, 1e-9);
    }

    // ------------------------------------------------------------------ helpers ---

    private IReadOnlyList<IrOp> Paint(ChartSpace chart) =>
        Plan(chart)
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));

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

    private static int FirstIndex(IReadOnlyList<IrOp> ops, Func<IrOp, bool> match)
    {
        for (int index = 0; index < ops.Count; index++)
        {
            if (match(ops[index]))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>A §8 circle's centre x: midway between its 3 o'clock start and its 9 o'clock point.</summary>
    private static double CircleCentreX(IrFillPathOp circle) =>
        (circle.Path[0].Args[0] + circle.Path[2].Args[4]) / 2.0;

    /// <summary>The one text run carrying exactly <paramref name="unicode"/>.</summary>
    private static IrTextOp Text(IReadOnlyList<IrOp> ops, string unicode) =>
        ops.OfType<IrTextOp>()
            .Where(op => string.Equals(op.Unicode, unicode, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem(unicode);

    private static FillStyle Solid(Rgba color) => new(FillKind.Solid, color, null, false, false);

    private static ChartLegend RightLegend() =>
        new(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null);

    private static Marker Circle() => new("circle", 5, null, null);

    private static Marker NoMarker() => new("none", null, null, null);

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
