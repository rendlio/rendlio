using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.3 driven through <see cref="ChartRenderer.Plan"/> directly: the statuses a pie's
/// decisions write, which only an accumulator the renderer was handed can show, and the arms
/// <c>CHT/pie-firstsliceang</c> does not reach.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>A pie draws, and every construct it carries is <c>rendered</c>.</summary>
    [Fact]
    public void A_pie_reports_each_construct_at_the_status_it_was_drawn_at()
    {
        ChartPlan plan = Plan(Chart(PiePlot(PieSeries(0, "share", [30.0, 20.0, 50.0])))).ShouldNotBeNull();
        plan.OpCount.ShouldBeGreaterThan(0);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Pie).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);

        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();

        // A pie has no axes and this one declares none, so no axis id is claimed for it.
        report.Features.Select(static entry => entry.Id).ShouldNotContain(Features.F_CHT_AxisValue);
        report.Features.Select(static entry => entry.Id).ShouldNotContain(Features.F_CHT_AxisCategory);
    }

    /// <summary>
    /// §4 step 7 for a pie: the wedges inside a clip to the plot rectangle, one per positive point,
    /// each §3.3's path — centre, arc start, cubics, close.
    /// </summary>
    [Fact]
    public void A_pie_draws_one_wedge_per_point_inside_a_clip_to_the_plot()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(PieSeries(0, "share", [30.0, 20.0, 50.0]))));

        int save = ops.Select(static (op, at) => (op, at)).First(static pair => pair.op is IrSaveOp).at;
        ops[save + 1].ShouldBeOfType<IrClipRectOp>();

        List<IrFillPathOp> wedges = [.. ops.OfType<IrFillPathOp>()];
        wedges.Count.ShouldBe(3);
        foreach (IrFillPathOp wedge in wedges)
        {
            wedge.Path[0].Cmd.ShouldBe('M');
            wedge.Path[1].Cmd.ShouldBe('L');
            wedge.Path[^1].Cmd.ShouldBe('Z');
            wedge.FillRule.ShouldBe(IrFillRule.Nonzero);
        }

        // §7's per-point cycle: points 0, 1, 2 take accents 1, 2, 3.
        wedges.Select(static wedge => wedge.Rgba).ShouldBe([0x4472C4FFu, 0xED7D31FFu, 0xA5A5A5FFu]);
    }

    /// <summary>§3.3: "First c:ser only; extra series → W4006, skipped" — and the count is in the sentence.</summary>
    [Fact]
    public void Every_series_after_the_first_is_skipped_and_W4006_counts_them()
    {
        ChartPlot plot = PiePlot(
            PieSeries(0, "first", [10.0, 30.0]),
            PieSeries(1, "second", [5.0, 5.0, 5.0]),
            PieSeries(2, "third", [1.0]));

        Paint(Chart(plot)).OfType<IrFillPathOp>().Count().ShouldBe(2, "the first series' two points");

        Report().Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.PieExtraSeriesSkipped, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldBe("Pie chart has 2 extra series; only the first rendered");
    }

    /// <summary>
    /// §3.3: a zero and a non-numeric point draw nothing, keep their colour slots and raise W4008
    /// each; a negative one plots at its magnitude and raises nothing.
    /// </summary>
    [Fact]
    public void A_zero_and_a_non_numeric_point_keep_their_slots_and_a_negative_plots_at_its_magnitude()
    {
        ChartSeries series = PieSeries(0, "net", [30.0, 0.0, 0.0, -20.0, 50.0]) with
        {
            Values = new DataRef(
                true,
                true,
                false,
                5,
                null,
                [
                    new CachePoint(0, 30.0, null, null),
                    new CachePoint(1, 0.0, null, null),
                    new CachePoint(2, null, null, null),
                    new CachePoint(3, -20.0, null, null),
                    new CachePoint(4, 50.0, null, null),
                ]),
        };

        List<IrFillPathOp> wedges = [.. Paint(Chart(PiePlot(series))).OfType<IrFillPathOp>()];

        // Three wedges, coloured by their POINT: 0, 3 and 4 take accents 1, 4 and 5.
        wedges.Select(static wedge => wedge.Rgba).ShouldBe([0x4472C4FFu, 0xFFC000FFu, 0x5B9BD5FFu]);

        // −20 is |−20| of 100: a fifth of the turn, 72°, from 108° to 180°.
        SweepOf(wedges[1]).ShouldBe(72.0, 0.001);

        Report().Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.PieValueSkipped, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Pie value at idx 1 zero or non-numeric; slice skipped",
                "Pie value at idx 2 zero or non-numeric; slice skipped",
            ]);
    }

    /// <summary>
    /// W4008 is raised for the points the cache states, and a slot no point names is §6's blank,
    /// which draws nothing and says nothing — so a declared count nothing pays for is not that many
    /// warnings.
    /// </summary>
    [Theory]
    [InlineData(DisplayBlanks.Gap)]
    [InlineData(DisplayBlanks.Zero)]
    public void A_blank_slot_raises_no_W4008_under_either_blank_rule(DisplayBlanks blanks)
    {
        ChartSeries series = PieSeries(0, "sparse", [10.0]) with
        {
            Values = new DataRef(
                true,
                true,
                false,
                1_000_000,
                null,
                [new CachePoint(0, 10.0, null, null), new CachePoint(999_999, 30.0, null, null)]),
        };

        Paint(Chart(PiePlot(series)) with { DispBlanksAs = blanks }).OfType<IrFillPathOp>().Count().ShouldBe(2);

        Report().Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.PieValueSkipped, StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    /// <summary>
    /// §2's clamped-count arm on a pie: a cache that declares more points than a <c>c:numRef</c>
    /// range can address is laid out to the clamp, a point stated past it draws nothing, and
    /// <c>F-CHT-pie</c> carries FS-05 <c>OPEN-32</c>(n)'s detail.
    /// </summary>
    [Fact]
    public void A_point_count_past_what_a_range_can_address_is_clamped_and_reported()
    {
        // The fourth point sits at 1 048 576 — the first slot past a worksheet column's height.
        ChartSeries series = PieSeries(0, "declared", [10.0, 20.0, 30.0]) with
        {
            Values = new DataRef(
                true,
                true,
                false,
                200_000_000,
                null,
                [
                    new CachePoint(0, 10.0, null, null),
                    new CachePoint(1, 20.0, null, null),
                    new CachePoint(2, 30.0, null, null),
                    new CachePoint(1_048_576, 40.0, null, null),
                ]),
        };

        Paint(Chart(PiePlot(series))).OfType<IrFillPathOp>().Count().ShouldBe(3, "the three points inside the clamp");

        FeatureEntry pie = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Pie, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        pie.Status.ShouldBe(FeatureStatus.Approximated);
        pie.Detail.ShouldNotBeNull();
        pie.Detail.ShouldContain("more points than a range of a worksheet can hold");
    }

    /// <summary>
    /// §3.3's explosion, from either element that can ask for it. The series' own moves every slice out
    /// along its middle, a point's own that slice alone; both are <c>rendered</c>.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_series_explosion_moves_every_slice_and_a_points_own_moves_that_one(bool onSeries)
    {
        ChartSeries series = PieSeries(0, "share", [30.0, 20.0, 50.0]);
        series = onSeries
            ? series with { Explosion = 25 }
            : series with { Points = [new DataPoint(1, Fill: null, Line: null, Marker: null, Explosion: 25)] };

        List<IrFillPathOp> wedges = [.. Paint(Chart(PiePlot(series))).OfType<IrFillPathOp>()];
        wedges.Select(static wedge => wedge.Path[0].Args).Distinct(new ArgsComparer()).Count()
            .ShouldBe(onSeries ? 3 : 2);

        CompatibilityReport report = Report();
        report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal));
        Status(report, Features.F_CHT_PieExplosion).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A pie with no point to draw paints its frame and says the pie was not drawn — FS-05
    /// <c>OPEN-38</c>(b).
    /// </summary>
    [Fact]
    public void A_pie_with_no_point_to_draw_is_planned_empty_and_reported()
    {
        ChartPlan plan = Plan(Chart(PiePlot(PieSeries(0, "nothing", [0.0, 0.0])))).ShouldNotBeNull();

        plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300))
            .OfType<IrFillPathOp>()
            .ShouldBeEmpty();

        FeatureEntry pie = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Pie, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        pie.Status.ShouldBe(FeatureStatus.Approximated);
        pie.Detail.ShouldNotBeNull();
        pie.Detail.ShouldContain("no slice to draw");
    }

    /// <summary>
    /// A <c>c:pieChart</c> with no <c>c:ser</c> at all is a pie of no slice too: §4 step 1 paints
    /// the chart area, the plot is left empty, and <c>F-CHT-pie</c> says so — FS-05
    /// <c>OPEN-38</c>(b).
    /// </summary>
    [Fact]
    public void A_pie_with_no_series_paints_its_frame_and_is_reported()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot()));

        ops.OfType<IrFillPathOp>().ShouldBeEmpty();
        ops.OfType<IrStrokePathOp>()
            .Count(static op => op.Rgba == ChartFixtureExpectations.FrameBorder.Value)
            .ShouldBe(1, "the chart area's border is §4 step 1's, and it is drawn");

        FeatureEntry pie = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Pie, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        pie.Status.ShouldBe(FeatureStatus.Approximated);
        pie.Detail.ShouldNotBeNull();
        pie.Detail.ShouldContain("no slice to draw");
    }

    /// <summary>
    /// §11's S7 on a pie: a first series with no value cache raises W4001 and draws nothing,
    /// <c>F-CHT-series-colors</c> is <c>approximated</c>, and the legend still lists the categories
    /// the series' own cache names — FS-05 <c>OPEN-38</c>(b).
    /// </summary>
    [Fact]
    public void A_first_series_with_no_cache_raises_W4001_and_draws_no_slice()
    {
        ChartSeries series = PieSeries(0, "forecast", [10.0, 20.0, 30.0]) with { Values = null };

        ChartSpace chart = Chart(PiePlot(series)) with
        {
            Legend = new ChartLegend(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        ops.OfType<IrFillPathOp>().ShouldBeEmpty();
        ops.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["cat0", "cat1", "cat2"]);

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.SeriesHasNoCache, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldBe("Series 1 has no cached values; rendered as no-data");
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
        Status(report, Features.F_CHT_Pie).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>A frame whose plot leaves §3.3's radius no room draws no slice, and says so.</summary>
    [Fact]
    public void A_frame_too_small_for_the_radius_draws_no_slice_and_reports_it()
    {
        // 22 × 22: §4 step 1's 11 pt on every side leave nothing.
        ChartRenderer.Plan(
            Chart(PiePlot(PieSeries(0, "share", [1.0, 2.0]))),
            new IrRect(10.0, 20.0, 22.0, 22.0),
            Context(),
            ReportLocation.ForObject("Sheet1", "Chart 1"))
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300))
            .OfType<IrFillPathOp>()
            .ShouldBeEmpty();

        Status(Report(), Features.F_CHT_Pie).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// <c>c:varyColors val="0"</c>: every slice takes the series' colour, a point's own
    /// <c>c:dPt</c> still overriding — FS-05 <c>OPEN-38</c>(d).
    /// </summary>
    [Fact]
    public void Colours_that_do_not_vary_take_the_series_colour_and_a_point_override_still_applies()
    {
        ChartSeries series = PieSeries(0, "share", [30.0, 20.0, 50.0]) with
        {
            Points = [new DataPoint(2, Solid(0x00B050), Line: null, Marker: null, Explosion: null)],
        };

        Paint(Chart(PiePlot(series) with { VaryColors = false }))
            .OfType<IrFillPathOp>()
            .Select(static wedge => wedge.Rgba)
            .ShouldBe([0x4472C4FFu, 0x4472C4FFu, 0x00B050FFu]);
    }

    /// <summary>
    /// §3.3: a fill on the series colours every slice that has no <c>c:dPt</c> fill of its own, although the
    /// pie varies its colours (measured) — and nothing is reported.
    /// </summary>
    [Fact]
    public void A_series_fill_colours_every_slice_without_a_fill_of_its_own()
    {
        ChartSeries series = PieSeries(0, "share", [30.0, 20.0, 50.0]) with
        {
            Fill = Solid(0x112233),
            Points = [new DataPoint(1, Solid(0xAA0000), null, null, null)],
        };

        Paint(Chart(PiePlot(series)))
            .OfType<IrFillPathOp>()
            .Select(static wedge => wedge.Rgba)
            .ShouldBe([0x112233FFu, 0xAA0000FFu, 0x112233FFu]);

        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A point whose <c>c:dPt</c> says <c>a:noFill</c> fills nothing, and its legend square is left
    /// empty — FS-05 <c>OPEN-38</c>(g).
    /// </summary>
    [Fact]
    public void A_point_with_no_fill_draws_no_wedge_fill_and_an_empty_legend_square()
    {
        ChartSeries series = PieSeries(0, "gauge", [50.0, 50.0]) with
        {
            Points = [new DataPoint(1, new FillStyle(FillKind.None, null, null, false, false), null, null, null)],
        };

        ChartSpace chart = Chart(PiePlot(series)) with
        {
            Legend = new ChartLegend(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);
        ops.OfType<IrFillPathOp>().Select(static wedge => wedge.Rgba).ShouldBe([0x4472C4FFu]);

        // Two legend entries, one square: the hidden point's entry keeps its text and has no swatch.
        ops.OfType<IrFillRectOp>()
            .Count(static op => Math.Abs(op.Rect.W - 5.5) < 0.001 && Math.Abs(op.Rect.H - 5.5) < 0.001)
            .ShouldBe(1);
        ops.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldContain("cat1");
    }

    /// <summary>
    /// A <c>c:dPt</c> gradient that could not be read is §7.1's one colour, with W4015 — on a point exactly as on a
    /// series.
    /// </summary>
    [Fact]
    public void A_point_gradient_that_could_not_be_read_is_one_colour_with_W4015()
    {
        ChartSeries series = PieSeries(0, "share", [30.0, 20.0]) with
        {
            Points =
            [
                new DataPoint(
                    0,
                    new FillStyle(FillKind.Gradient, null, Rgba.FromRgb(0x12, 0x34, 0x56), false, false),
                    null,
                    null,
                    null),
            ],
        };

        Paint(Chart(PiePlot(series))).OfType<IrFillPathOp>().First().Rgba.ShouldBe(0x123456FFu);

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.FillApproximatedAsSolid, StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// An explicit <c>a:ln</c> strokes each wedge — a point's over its series' — with a round join;
    /// a slice that is the whole pie strokes its circle alone, so no radius is drawn on a pie that
    /// has no edge — FS-05 <c>OPEN-38</c>(f).
    /// </summary>
    [Fact]
    public void An_explicit_outline_strokes_each_wedge_and_a_whole_pie_strokes_only_its_circle()
    {
        var white = new LineStyle(Rgba.White, 1.5, NoLine: false, false, false);
        var red = new LineStyle(Rgba.FromRgb(0xFF, 0, 0), 3.0, NoLine: false, false, false);

        ChartSeries two = PieSeries(0, "share", [30.0, 70.0]) with
        {
            Line = white,
            Points = [new DataPoint(1, Fill: null, red, Marker: null, Explosion: null)],
        };

        List<IrStrokePathOp> strokes =
        [
            .. Paint(Chart(PiePlot(two))).OfType<IrStrokePathOp>()
                .Where(static op => op.Rgba != ChartFixtureExpectations.FrameBorder.Value),
        ];

        strokes.Select(static op => (op.Rgba, op.WidthPt)).ShouldBe([(0xFFFFFFFFu, 1.5), (0xFF0000FFu, 3.0)]);
        strokes.ShouldAllBe(static op => op.Join == IrLineJoin.Round);
        strokes.ShouldAllBe(static op => op.Path[1].Cmd == 'L', "a wedge's outline runs through the centre");

        ChartSeries one = PieSeries(0, "whole", [42.0]) with { Line = white };
        IrStrokePathOp circle = Paint(Chart(PiePlot(one))).OfType<IrStrokePathOp>()
            .Where(static op => op.Rgba == 0xFFFFFFFFu)
            .ToList()
            .ShouldHaveSingleItem();

        circle.Path.Select(static segment => segment.Cmd).ShouldBe(['M', 'C', 'C', 'C', 'C', 'Z']);
    }

    /// <summary>An outline the file switches off with <c>a:noFill</c> strokes nothing.</summary>
    [Fact]
    public void An_outline_with_no_fill_strokes_nothing()
    {
        ChartSeries series = PieSeries(0, "share", [30.0, 70.0]) with
        {
            Line = new LineStyle(null, null, NoLine: true, false, false),
        };

        Paint(Chart(PiePlot(series))).OfType<IrStrokePathOp>()
            .Where(static op => op.Rgba != ChartFixtureExpectations.FrameBorder.Value)
            .ShouldBeEmpty();
    }

    /// <summary>
    /// An axis a pie's plot area declares is not drawn, and every construct on it is reported
    /// <c>unsupported</c> rather than passed over — FS-05 <c>OPEN-38</c>(k).
    /// </summary>
    [Fact]
    public void An_axis_in_a_pies_plot_area_is_reported_unsupported()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { Title = AxisTitleOf("quarter") },
            Axes()[1],
        ];

        Plan(Chart(PiePlot(PieSeries(0, "share", [30.0, 70.0])), axes)).ShouldNotBeNull();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Gridlines).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Title).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Pie).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A <c>c:dateAx</c> in a pie's plot area is reported under its own id, not as a category axis
    /// — FS-05 <c>OPEN-38</c>(k).
    /// </summary>
    [Fact]
    public void A_date_axis_in_a_pies_plot_area_is_reported_under_its_own_id()
    {
        IReadOnlyList<ChartAxis> axes = [Axes()[0] with { Kind = AxisKind.Date }, Axes()[1]];

        Plan(Chart(PiePlot(PieSeries(0, "share", [30.0, 70.0])), axes)).ShouldNotBeNull();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Unsupported);
        report.Features.Select(static entry => entry.Id).ShouldNotContain(Features.F_CHT_AxisCategory);
    }

    /// <summary>
    /// §4.5's manual plot-area layout on a pie: the plot is the stated fraction of the frame, the pie the
    /// largest circle in it, and nothing is reported.
    /// </summary>
    [Fact]
    public void A_manual_plot_area_layout_places_the_pie()
    {
        ChartSpace automatic = Chart(PiePlot(PieSeries(0, "share", [30.0, 20.0, 50.0])));
        ChartSpace manual = automatic with
        {
            PlotArea = automatic.PlotArea with
            {
                Layout = new ManualLayout(LayoutTarget.Inner, 0.25, 0.125, 0.5, 0.375, LayoutMode.Edge, LayoutMode.Edge, null, null),
            },
        };

        // The frame is (10, 20) 360 × 240: the plot is (100, 50) 180 × 90, its middle (190, 95).
        IrFillPathOp wedge = Paint(manual).OfType<IrFillPathOp>().First();
        wedge.Path[0].Args.ShouldBe([190.0, 95.0], 1e-9);
        wedge.Path[1].Args.ShouldBe([190.0, 50.0], 1e-9);

        CompatibilityReport report = Report();
        report.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, ChartWarnings.ManualLayoutIgnored, StringComparison.Ordinal));
        Status(report, Features.F_CHT_ManualLayout).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §1's combo rule keeps its bar-first answer: a pie beside a bar plot is omitted with W4002 and
    /// its own id, and the bars draw — FS-05 <c>OPEN-38</c>(h).
    /// </summary>
    [Fact]
    public void A_pie_beside_a_bar_plot_is_omitted_with_W4002_and_the_bars_draw()
    {
        var chart = new ChartSpace(
            "xl/charts/chart1.xml",
            AreaFill: null,
            AreaLine: null,
            TxPr: null,
            Title: null,
            AutoTitleDeleted: true,
            new PlotArea(
                Layout: null,
                [PiePlot(PieSeries(0, "share", [30.0, 70.0])), ColumnPlot()],
                Axes(),
                Fill: null,
                Line: null),
            Legend: null,
            DispBlanksAs: null,
            HasStylePart: false,
            RoundedCorners: false);

        Plan(chart).ShouldNotBeNull();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.ChartTypeNotSupported, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldContain("pieChart");
        Status(report, Features.F_CHT_Pie).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A pie's legend lists a category per point, and a declared count nothing pays for costs what
    /// the frame can place rather than what the file declares — with W4012 counting what was drawn
    /// — FS-05 <c>OPEN-38</c>(j).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the instrument is allocation, not the plan.</b> §9's two arms place what fits and drop
    /// the rest whatever they are handed, so the plan stays small with the bound and without it —
    /// 86 ops with it and 60 without, the column then being as wide as a label it never draws —
    /// and W4012 fires either way. What the bound saves comes before that: a label formatted,
    /// measured and wrapped for every category the file declares. Measured with the bound taken
    /// out, one plan of this chart allocated 50 MB at ten thousand categories and 6.7 GB at a
    /// million, the second in about twenty seconds; with it, 3.5 MB at both, in about 10 ms.
    /// </para>
    /// <para>
    /// The two counts are compared with each other rather than with a budget, so a cheaper or a
    /// dearer legend entry moves both sides alike: what is pinned is that the cost does not grow
    /// with the declared count. <see cref="GC.GetAllocatedBytesForCurrentThread"/> is exact and per
    /// thread, so the box's load cannot move it, and the first plan is a warm-up, so loading the
    /// fonts is charged to neither side.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_declared_category_count_is_bounded_by_what_the_legend_can_place()
    {
        ChartSpace tenThousand = DeclaredPie(10_000);
        Plan(tenThousand).ShouldNotBeNull();

        long fewer = AllocatedBy(tenThousand);
        long more = AllocatedBy(DeclaredPie(1_000_000));

        more.ShouldBeLessThan(
            2 * fewer,
            $"a hundred times the declared categories allocated {more} bytes against {fewer}");

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning =>
            string.Equals(warning.Code, ChartWarnings.LegendEntriesClipped, StringComparison.Ordinal))
            .ShouldBe(3, "one per plan");
        Status(report, Features.F_CHT_Legend).ShouldBe(FeatureStatus.Approximated);

        // Three stated values under a declared count, with a legend, and no category cache — so
        // every label past the third is §2's "1".."n" fallback.
        static ChartSpace DeclaredPie(int declared)
        {
            ChartSeries series = PieSeries(0, "declared", [10.0, 20.0, 30.0]) with
            {
                Categories = null,
                Values = new DataRef(
                    true,
                    true,
                    false,
                    declared,
                    null,
                    [.. Enumerable.Range(0, 3).Select(at => new CachePoint(at, at + 10.0, null, null))]),
            };

            return Chart(PiePlot(series)) with
            {
                Legend = new ChartLegend(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
            };
        }

        long AllocatedBy(ChartSpace chart)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Plan(chart).ShouldNotBeNull();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    /// <summary>
    /// A numeric category is listed through its own format, a skip of a character's width and a section's colour too.
    /// </summary>
    [Theory]
    [InlineData("0.0_);[Red](0.0)")]
    [InlineData("0.0;(0.0)")]
    public void A_numeric_category_is_listed_through_its_format(string formatCode)
    {
        ChartSeries series = PieSeries(0, "share", [30.0, 70.0]) with
        {
            Categories = new DataRef(
                true,
                true,
                false,
                2,
                formatCode,
                [new CachePoint(0, 1.5, null, null), new CachePoint(1, -2.5, null, null)]),
        };

        ChartSpace chart = Chart(PiePlot(series)) with
        {
            Legend = new ChartLegend(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
        };

        Paint(chart).OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["1.5", "(2.5)"]);
        Status(Report(), Features.F_CHT_Legend).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// Two magnitudes whose sum is not a finite number still divide the turn by their ratio —
    /// FS-05 <c>OPEN-38</c>(l).
    /// </summary>
    [Fact]
    public void Magnitudes_whose_sum_overflows_still_divide_the_turn_by_their_ratio()
    {
        List<IrFillPathOp> wedges =
            [.. Paint(Chart(PiePlot(PieSeries(0, "huge", [1e308, -1e308])))).OfType<IrFillPathOp>()];

        wedges.Count.ShouldBe(2);
        SweepOf(wedges[0]).ShouldBe(180.0, 0.001);
        SweepOf(wedges[1]).ShouldBe(180.0, 0.001);
    }

    /// <summary>
    /// A point's own explosion replaces its series', nothing included: in a pie that is pulled apart a slice of 0 stays at
    /// the centre, and the radius is the one the series' explosion leaves.
    /// </summary>
    [Fact]
    public void A_slice_of_no_explosion_stays_in_a_pie_that_is_pulled_apart()
    {
        ChartSeries series = PieSeries(0, "share", [50.0, 50.0]) with { Explosion = 25 };
        IReadOnlyList<IrPathSeg> all = Paint(Chart(PiePlot(series))).OfType<IrFillPathOp>().First().Path;

        using var kept = new ChartRendererTests();
        IrFillPathOp[] slices =
            [.. kept.Paint(Chart(PiePlot(series with { Points = [new DataPoint(0, Fill: null, Line: null, Marker: null, Explosion: 0)] }))).OfType<IrFillPathOp>()];

        // The two slices are the right and the left half: each goes out level, a quarter of the radius.
        double radius = all[0].Args[1] - all[1].Args[1];
        (all[0].Args[0] - slices[0].Path[0].Args[0]).ShouldBe(0.25 * radius, 0.001);
        (slices[0].Path[0].Args[0] - slices[1].Path[0].Args[0]).ShouldBe(0.25 * radius, 0.001);
        (slices[0].Path[0].Args[1] - slices[0].Path[1].Args[1]).ShouldBe(radius, 0.001);
    }

    /// <summary>Labels round a pie take nothing from one whose plot area has a layout of its own.</summary>
    [Fact]
    public void A_pie_laid_out_by_the_file_keeps_its_size_with_labels()
    {
        double Radius(DataLabels? labels)
        {
            using var one = new ChartRendererTests();
            ChartSpace chart = Chart(PiePlot(PieSeries(0, "share", [30.0, 20.0, 50.0]) with { Labels = labels }));
            return RadiusOf(one.Paint(chart with
            {
                PlotArea = chart.PlotArea with
                {
                    Layout = new ManualLayout(LayoutTarget.Inner, 0.2, 0.2, 0.6, 0.6, LayoutMode.Edge, LayoutMode.Edge, null, null),
                },
            }));
        }

        Radius(Values with { Position = "outEnd" }).ShouldBe(Radius(null), 1e-9);
    }

    /// <summary>One slice beside slices of zero is the whole circle, and its edge has no line from the centre.</summary>
    [Fact]
    public void One_slice_beside_zeros_is_a_whole_circle()
    {
        LineStyle edge = new(Rgba.Black, 1.0, NoLine: false, UnappliedTransforms: false, SubstitutedSystemColor: false);
        IReadOnlyList<IrPathSeg> Edge(params double[] values)
        {
            using var one = new ChartRendererTests();
            return one.Paint(Chart(PiePlot(PieSeries(0, "share", values) with { Line = edge }))).OfType<IrStrokePathOp>().Single(static op => op.Rgba == Rgba.Black.Value).Path;
        }

        Edge(0.0, 40.0, 0.0).Select(static seg => seg.Cmd).ShouldBe(Edge(40.0).Select(static seg => seg.Cmd));
    }

    /// <summary>
    /// A slice that is pulled out by hand leaves the plot, and is cut where the chart ends and not before: the pie keeps its
    /// size for it (measured).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_slice_pulled_out_by_hand_is_drawn_to_the_charts_edge(bool ring)
    {
        ChartSeries series = PieSeries(0, "only", [10.0, 10.0]) with { Points = [new DataPoint(0, Fill: null, Line: null, Marker: null, Explosion: 30)] };

        IReadOnlyList<IrOp> ops = Paint(Chart(ring ? Doughnut(50, series) : PiePlot(series)));

        ops.OfType<IrClipRectOp>().ShouldHaveSingleItem().Rect.ShouldBe(new IrRect(10.0, 20.0, 360.0, 240.0));
        double right = ops.OfType<IrFillPathOp>().SelectMany(static op => op.Path).SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 0)).Max();
        right.ShouldBe(RoundX + (1.3 * RoundRadius), 0.1);
    }

    /// <summary>A pie series in a chart, nothing else on it.</summary>
    private static ChartPlot PiePlot(params ChartSeries[] series) => new(
        "pieChart",
        BarDir: null,
        Grouping: null,
        VaryColors: true,
        GapWidth: null,
        Overlap: null,
        ScatterStyle: null,
        FirstSliceAng: null,
        ShowMarker: null,
        Labels: null,
        series,
        AxisIds: [],
        Decorations: [],
        Smooth: null);

    /// <summary>A pie series: the bar suite's series, renamed for what it is here.</summary>
    private static ChartSeries PieSeries(int index, string name, IReadOnlyList<double> values) =>
        Series(index, name, values);

    /// <summary>An <c>a:solidFill</c> of one sRGB colour.</summary>
    private static FillStyle Solid(int rgb) => new(
        FillKind.Solid,
        Rgba.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb),
        null,
        false,
        false);

    /// <summary>A wedge's sweep, in degrees, from its path: the sum of its segments' turns.</summary>
    private static double SweepOf(IrFillPathOp wedge)
    {
        double[] centre = wedge.Path[0].Args;
        double at = Angle(centre, wedge.Path[1].Args);
        double sweep = 0.0;
        for (int segment = 2; segment < wedge.Path.Count - 1; segment++)
        {
            double next = Angle(centre, wedge.Path[segment].Args[4..6]);
            double step = next - at;
            sweep += step <= 0.0 ? step + 360.0 : step;
            at = next;
        }

        return sweep;

        static double Angle(double[] centre, double[] point)
        {
            double degrees = Math.Atan2(point[0] - centre[0], centre[1] - point[1]) * 180.0 / Math.PI;
            return degrees < 0.0 ? degrees + 360.0 : degrees;
        }
    }

    /// <summary>Two coordinate pairs, compared by value.</summary>
    private sealed class ArgsComparer : IEqualityComparer<double[]>
    {
        public bool Equals(double[]? x, double[]? y) =>
            x is not null && y is not null && x.SequenceEqual(y);

        public int GetHashCode(double[] obj) => obj.Length == 0 ? 0 : obj[0].GetHashCode();
    }
}
