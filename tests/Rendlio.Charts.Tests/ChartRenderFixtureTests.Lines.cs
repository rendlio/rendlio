using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §11's line F1–F7 and the shared S-rows over the two line render fixtures,
/// <c>CHT/line-markers-gaps</c> and <c>CHT/series-color-cycle</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The arithmetic starts from the document's own series clip.</b> §4 step 7 wraps every series in
/// one clip to <c>rect_plot</c>, so the rectangle each expectation below is computed from is the one
/// the conversion drew into; the formulas — §3.2's <c>x_i = P.left + (i + 0.5)·S</c>, §3's
/// <c>y(v)</c>, §6's runs, §8's shapes — are this file's, and each fixture's README works the same
/// numbers by hand.
/// </para>
/// <para>
/// <b>One conversion per fixture, shared.</b> Each is a whole PARSE → LAYOUT run, and the eighteen
/// colour rows would otherwise be eighteen of them. The conversion is deterministic (S8), so sharing
/// it changes what is measured not at all.
/// </para>
/// </remarks>
public sealed partial class ChartRenderFixtureTests
{
    private static readonly Lazy<ChartConversion> LineRun =
        new(static () => ChartConversionRun.Convert(ChartRenderFixtures.LineMarkersGaps));

    private static readonly Lazy<ChartConversion> CycleRun =
        new(static () => ChartConversionRun.Convert(ChartRenderFixtures.SeriesColorCycle));

    /// <summary>§8's <c>auto</c> cycle, by series index — the symbol-less arm both fixtures use.</summary>
    private static readonly string[] AutoCycle = ["diamond", "square", "triangle", "x", "star", "circle", "plus", "dot"];

    /// <summary>The line fixture's three pages, one per §6 rule, in workbook order.</summary>
    public static TheoryData<int, string> BlankRules => new()
    {
        { 0, "gap" },
        { 1, "zero" },
        { 2, "span" },
    };

    /// <summary>The colour cycle's eighteen series, 0-based.</summary>
    public static TheoryData<int> CycleSeries => [.. Enumerable.Range(0, 18)];

    // ------------------------------------------------- CHT/line-markers-gaps ---

    /// <summary>
    /// §11 line F1, F2, F5 and F6: every polyline is §6's run of the page's rule, each vertex at its
    /// slot centre and its value, stroked 2.25 pt in the series' colour.
    /// </summary>
    [Theory]
    [MemberData(nameof(BlankRules))]
    public void F1_F2_F5_F6_every_vertex_is_at_its_slot_centre_and_value_in_its_rules_runs(int page, string rule)
    {
        (IrRect plot, List<IrOp> body) = SeriesBody(LineRun.Value.Page(page));
        IReadOnlyList<IReadOnlyList<double?>> values = ChartFixtureExpectations.LineValues;

        for (int series = 0; series < values.Count; series++)
        {
            List<IrStrokePathOp> drawn =
            [
                .. Polylines(body).Where(op => op.Rgba == Accents[series].Value),
            ];

            List<IReadOnlyList<(int Slot, double Value)>> runs = ExpectedRuns(values[series], rule);
            drawn.Count.ShouldBe(runs.Count, $"{rule}: series {series}'s runs");

            for (int run = 0; run < runs.Count; run++)
            {
                IrStrokePathOp polyline = drawn[run];
                polyline.WidthPt.ShouldBe(ChartFixtureExpectations.SeriesLineWidthPt, $"§3.2's width, series {series}");
                polyline.Path.Select(static seg => seg.Cmd)
                    .ShouldBe(['M', .. Enumerable.Repeat('L', runs[run].Count - 1)], $"{rule}: series {series} run {run}");

                for (int vertex = 0; vertex < runs[run].Count; vertex++)
                {
                    (int slot, double value) = runs[run][vertex];
                    polyline.Path[vertex].Args[0].ShouldBe(SlotCentre(plot, slot, 6), 0.001, $"{rule}: x of series {series} slot {slot}");
                    polyline.Path[vertex].Args[1].ShouldBe(ValueY(plot, value), 0.001, $"{rule}: y of series {series} slot {slot}");
                }
            }
        }
    }

    /// <summary>
    /// §6's <c>gap</c> on the south series: two points alone between blanks draw no segment, and
    /// keep their markers — §8's markers are per numeric point.
    /// </summary>
    [Fact]
    public void F2_a_point_alone_between_blanks_draws_its_marker_and_no_segment()
    {
        (IrRect plot, List<IrOp> body) = SeriesBody(LineRun.Value.Page(0));

        // South is 8, _, 10, _, 9, 11: its only segment joins slots 4 and 5.
        IrStrokePathOp segment = Polylines(body).Where(op => op.Rgba == Accents[1].Value).ToList().ShouldHaveSingleItem();
        segment.Path[0].Args[0].ShouldBe(SlotCentre(plot, 4, 6), 0.001);

        List<(double X, double Y)> centres = [.. Markers(body, Accents[1].Value).Select(static op => Centre(op))];
        centres.Select(static centre => centre.X).ShouldBe(
            [SlotCentre(plot, 0, 6), SlotCentre(plot, 2, 6), SlotCentre(plot, 4, 6), SlotCentre(plot, 5, 6)],
            0.001);
    }

    /// <summary>
    /// §11 line F3: each point's marker is §8's symbol at its size, centred on the vertex, filled or
    /// stroked in the series' colour — the series' own <c>c:marker</c>, a point's <c>c:dPt</c>
    /// override, and §8's cycle for a <c>c:marker</c> naming no symbol.
    /// </summary>
    [Theory]
    [MemberData(nameof(BlankRules))]
    public void F3_each_marker_is_section_8s_symbol_at_its_size_on_its_vertex(int page, string rule)
    {
        (IrRect plot, List<IrOp> body) = SeriesBody(LineRun.Value.Page(page));
        IReadOnlyList<IReadOnlyList<double?>> values = ChartFixtureExpectations.LineValues;

        for (int series = 0; series < values.Count; series++)
        {
            // Under `zero` every blank is a point of value 0 and takes the marker any point takes.
            List<(int Slot, double Value)> points =
            [
                .. values[series]
                    .Select(static (value, slot) => (slot, value))
                    .Where(point => point.value is not null || string.Equals(rule, "zero", StringComparison.Ordinal))
                    .Select(static point => (point.slot, point.value ?? 0.0)),
            ];

            List<IrOp> markers = Markers(body, Accents[series].Value);
            markers.Count.ShouldBe(points.Count, $"{rule}: one marker per point of series {series}");

            for (int at = 0; at < points.Count; at++)
            {
                (int slot, double value) = points[at];
                (double x, double y) = Centre(markers[at]);
                x.ShouldBe(SlotCentre(plot, slot, 6), 0.001, $"{rule}: series {series} slot {slot}");
                y.ShouldBe(ValueY(plot, value), 0.001, $"{rule}: series {series} slot {slot}");

                // North states circles at size 5 and overrides its last point to a diamond at 8;
                // south's c:marker names no symbol, so §8's cycle gives series 2 a square; east's x
                // is one of the four stroked shapes, at §8's 0.75 pt pen.
                (string shape, double size) = (series, slot) switch
                {
                    (0, 5) => ("diamond", 8.0),
                    (0, _) => ("circle", 5.0),
                    (1, _) => (AutoCycle[1], 5.0),
                    _ => ("x", 5.0),
                };

                Shape(markers[at]).ShouldBe(shape, $"{rule}: series {series} slot {slot}");
                Extent(markers[at]).ShouldBe(size, 0.001, $"{rule}: series {series} slot {slot}");
                if (markers[at] is IrStrokePathOp stroked)
                {
                    stroked.WidthPt.ShouldBe(0.75, "§8's pen");
                }
            }
        }
    }

    /// <summary>
    /// §11 line F4: east's <c>c:smooth val="1"</c> is drawn with straight segments, and each of the
    /// three charts says so once with W4004.
    /// </summary>
    [Fact]
    public void F4_the_smoothed_series_is_drawn_straight_and_each_chart_raises_W4004()
    {
        ChartConversion run = LineRun.Value;

        for (int page = 0; page < 3; page++)
        {
            Polylines(SeriesBody(run.Page(page)).Body).Where(op => op.Rgba == Accents[2].Value)
                .ShouldHaveSingleItem()
                .Path.ShouldAllBe(static seg => seg.Cmd == 'M' || seg.Cmd == 'L');
        }

        run.All(ChartWarnings.SmoothRenderedStraight)
            .Select(static warning => warning.Location?.ObjectId)
            .ShouldBe(["Gap 1", "Zero 1", "Span 1"], ignoreOrder: true);
        run.All(ChartWarnings.SmoothRenderedStraight).ShouldAllBe(static warning => warning.Severity == WarningSeverity.Info);
        run.Feature(Features.F_CHT_Smooth).Status.ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// §11 line F7 and S4: the value axis starts at the forced zero of §5 step 3, though no value
    /// here is below 5, and runs to 25 by 5 — on all three pages, the zero page's substituted zeros
    /// included.
    /// </summary>
    [Theory]
    [MemberData(nameof(BlankRules))]
    public void F7_S4_the_value_axis_is_section_5s_zero_to_twenty_five_by_five(int page, string rule)
    {
        List<string> labels =
        [
            .. LineRun.Value.Page(page).OfType<IrTextOp>()
                .Where(static op => op.SizePt == ChartFixtureExpectations.TextSizePt)
                .Select(static op => op.Unicode)
                .Where(static text => ChartFixtureExpectations.LineValueLabels.Contains(text, StringComparer.Ordinal)),
        ];

        labels.ShouldBe(ChartFixtureExpectations.LineValueLabels, rule);
    }

    /// <summary>§11 S5: one gridline at each of the six ticks, evenly spaced across the plot.</summary>
    [Fact]
    public void S5_a_gridline_is_drawn_at_each_of_the_six_ticks()
    {
        (IrRect plot, _) = SeriesBody(LineRun.Value.Page(0));

        List<double> ticks =
        [
            .. LineRun.Value.Page(0).OfType<IrLineOp>()
                .Where(op => op.Rgba == ChartFixtureExpectations.Gridline.Value
                    && Math.Abs(op.Y1 - op.Y2) < 0.001
                    && Math.Abs(op.X2 - op.X1 - plot.W) < 0.001)
                .Select(static op => op.Y1)
                .Distinct()
                .Order(),
        ];

        ticks.ShouldBe([.. Enumerable.Range(0, 6).Select(tick => ValueY(plot, 25.0 - (5.0 * tick)))], 0.001);
    }

    /// <summary>
    /// §11 S3: the legend is §9's line-family sample — a 19.20 pt line at the series' width and
    /// colour with the series' own marker centred on it — one per series in document order, on the
    /// right.
    /// </summary>
    [Fact]
    public void S3_each_legend_sample_is_a_line_with_the_series_marker_centred_on_it()
    {
        IReadOnlyList<IrOp> ops = LineRun.Value.Page(0);
        (IrRect plot, _) = SeriesBody(ops);

        double previous = double.NegativeInfinity;
        for (int series = 0; series < 3; series++)
        {
            IrStrokePathOp sample = ops.OfType<IrStrokePathOp>()
                .Where(op => op.Rgba == Accents[series].Value
                    && op.Path.Count == 2
                    && op.Path[0].Args[0] > plot.X + plot.W)
                .ToList()
                .ShouldHaveSingleItem($"one legend line for series {series}");

            sample.WidthPt.ShouldBe(ChartFixtureExpectations.SeriesLineWidthPt);
            (sample.Path[1].Args[0] - sample.Path[0].Args[0]).ShouldBe(ChartFixtureExpectations.LegendLineSamplePt, 0.001);
            sample.Path[0].Args[1].ShouldBe(sample.Path[1].Args[1], "horizontal");
            sample.Path[0].Args[1].ShouldBeGreaterThan(previous, "document order, top down");
            previous = sample.Path[0].Args[1];

            // The series' OWN marker: north's sample is a circle although its last point is a
            // diamond, because the sample describes the series and the c:dPt describes one point.
            IrOp marker = ops.Where(op => op is IrFillPathOp or IrStrokePathOp { WidthPt: 0.75 })
                .Where(op => Colour(op) == Accents[series].Value && Centre(op).X > plot.X + plot.W)
                .ToList()
                .ShouldHaveSingleItem($"one legend marker for series {series}");
            Shape(marker).ShouldBe(series switch { 0 => "circle", 1 => AutoCycle[1], _ => "x" });
            Centre(marker).X.ShouldBe(sample.Path[0].Args[0] + (ChartFixtureExpectations.LegendLineSamplePt / 2.0), 0.001);
            Centre(marker).Y.ShouldBe(sample.Path[0].Args[1], 0.001);

            // §9's 2.15 pt sample → text gap, measured from the line's end and not from a square's.
            ops.OfType<IrTextOp>()
                .Where(op => string.Equals(op.Unicode, LineSeriesName(series), StringComparison.Ordinal) && op.XPt > plot.X + plot.W)
                .ToList()
                .ShouldHaveSingleItem()
                .XPt.ShouldBe(sample.Path[1].Args[0] + 2.15, 0.001);
        }
    }

    /// <summary>
    /// What the line fixture's report says: every construct it draws is <c>rendered</c>, so FS-09
    /// §6 leaves it out, and the smoothed series is the one sentence it owes.
    /// </summary>
    [Fact]
    public void The_line_fixtures_report_carries_the_smooth_flag_and_nothing_else_from_FS_05()
    {
        ChartConversion run = LineRun.Value;

        run.Report.Features
            .Where(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal))
            .Select(static entry => (entry.Id, entry.Status))
            .ShouldBe([(Features.F_CHT_Smooth, FeatureStatus.Approximated)]);

        run.Report.Warnings
            .Select(static warning => warning.Code)
            .Where(static code => code.StartsWith("W40", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([ChartWarnings.SmoothRenderedStraight]);
    }

    // ------------------------------------------------ CHT/series-color-cycle ---

    /// <summary>
    /// §11 S6 over §7's whole period: series <c>j</c> is drawn in the accent <c>k = j mod 6</c> at
    /// luminance arm <c>r = floor(j/6) mod 3</c> — six accents, six darker, six lighter — and its
    /// markers take the same colour.
    /// </summary>
    [Theory]
    [MemberData(nameof(CycleSeries))]
    public void S6_series_j_takes_section_7s_colour_for_j(int series)
    {
        (_, List<IrOp> body) = SeriesBody(CycleRun.Value.Page(0));
        uint expected = ChartFixtureExpectations.CycleColors[series].Value;

        List<IrStrokePathOp> polylines = [.. Polylines(body)];
        polylines.Count.ShouldBe(18, "one polyline per series, all in one run");
        polylines[series].Rgba.ShouldBe(expected, $"series {series + 1}'s line, in paint order");

        Markers(body, expected).Count.ShouldBe(4, $"series {series + 1}'s four markers, in its colour");
    }

    /// <summary>§11 F1 on the cycle: four slots, and series <c>j</c> plots <c>j, j+1, j+0.5, j+2</c>.</summary>
    [Fact]
    public void F1_the_cycles_vertices_are_at_their_slot_centres_and_values()
    {
        (IrRect plot, List<IrOp> body) = SeriesBody(CycleRun.Value.Page(0));
        List<IrStrokePathOp> polylines = [.. Polylines(body)];

        for (int series = 0; series < 18; series++)
        {
            double j = series + 1;
            double[] values = [j, j + 1.0, j + 0.5, j + 2.0];
            for (int slot = 0; slot < 4; slot++)
            {
                polylines[series].Path[slot].Args[0].ShouldBe(SlotCentre(plot, slot, 4), 0.001);
                polylines[series].Path[slot].Args[1].ShouldBe(ValueY(plot, values[slot]), 0.001);
            }
        }
    }

    /// <summary>
    /// §8's <c>auto</c> cycle has period 8 — a decision §8 states, since the rig authored eight
    /// series — so series 9 and 17 are diamonds again.
    /// </summary>
    [Fact]
    public void The_symbol_less_markers_take_section_8s_cycle_with_period_eight()
    {
        (_, List<IrOp> body) = SeriesBody(CycleRun.Value.Page(0));

        for (int series = 0; series < 18; series++)
        {
            List<IrOp> markers = Markers(body, ChartFixtureExpectations.CycleColors[series].Value);
            markers.Select(Shape).Distinct(StringComparer.Ordinal).ShouldHaveSingleItem()
                .ShouldBe(AutoCycle[series % 8], $"series {series + 1}");
        }
    }

    /// <summary>
    /// §9's overflow arm, measured: eight entries fill the ten-row frame's column, a second column
    /// fits under the 0.30 cap and a third does not, so sixteen entries are drawn and W4012 says the
    /// last two were clipped.
    /// </summary>
    [Fact]
    public void S3_W4012_the_legend_takes_a_second_column_and_clips_the_last_two_entries()
    {
        ChartConversion run = CycleRun.Value;
        IReadOnlyList<IrOp> ops = run.Page(0);
        (IrRect plot, _) = SeriesBody(ops);

        List<IrTextOp> entries =
        [
            .. ops.OfType<IrTextOp>()
                .Where(op => op.SizePt == ChartFixtureExpectations.TextSizePt && op.XPt > plot.X + plot.W),
        ];

        entries.Select(static op => op.Unicode)
            .ShouldBe([.. Enumerable.Range(1, ChartFixtureExpectations.CycleLegendEntriesDrawn).Select(static n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))]);

        // Two columns of eight, top down: the column's x is shared and steps once.
        List<double> columns = [.. entries.Select(static op => op.XPt).Distinct().Order()];
        columns.Count.ShouldBe(2);
        entries.Take(8).ShouldAllBe(op => Math.Abs(op.XPt - columns[0]) < 0.001);
        entries.Skip(8).ShouldAllBe(op => Math.Abs(op.XPt - columns[1]) < 0.001);
        for (int row = 1; row < 8; row++)
        {
            (entries[row].YBaselinePt - entries[row - 1].YBaselinePt).ShouldBe(16.875, 0.001, "§9's row pitch");
        }

        // §9's last row: the box's outer edge is 10 pt from the chart area's — measured off the
        // widest text of the LAST column. A reserve that counted the column no entry reached took
        // the cap's whole 82.8 pt rather than the two columns' 76.9462, and put that edge 5.8538 pt
        // further in.
        double chartRight = ChartArea(ops).Right;
        entries.Skip(8).Max(static op => op.XPt + op.Glyphs.Sum(static glyph => glyph.AdvPt))
            .ShouldBe(chartRight - 10.0, 0.001);

        ReportWarning clipped = run.All(ChartWarnings.LegendEntriesClipped).ShouldHaveSingleItem();
        clipped.Message.ShouldBe("Legend entries clipped after 16");
        clipped.Severity.ShouldBe(WarningSeverity.Info);
        run.Feature(Features.F_CHT_Legend).Status.ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>§11 S4 on the cycle: data 1…20, so §5 gives 0…25 by 5 here too.</summary>
    [Fact]
    public void S4_the_cycles_value_axis_is_zero_to_twenty_five_by_five()
    {
        (IrRect plot, _) = SeriesBody(CycleRun.Value.Page(0));

        CycleRun.Value.Page(0).OfType<IrTextOp>()
            .Where(op => op.SizePt == ChartFixtureExpectations.TextSizePt && op.XPt < plot.X)
            .Select(static op => op.Unicode)
            .ShouldBe(ChartFixtureExpectations.LineValueLabels);
    }

    // ------------------------------------------------------------------ helpers ---

    /// <summary>
    /// §4 step 7's series clip on one page: the rectangle, and the ops between its <c>clipRect</c>
    /// and the matching <c>restore</c> — the only clipped body on the page made of paths alone.
    /// </summary>
    private static (IrRect Plot, List<IrOp> Body) SeriesBody(IReadOnlyList<IrOp> page)
    {
        for (int at = 0; at + 1 < page.Count; at++)
        {
            if (page[at] is not IrSaveOp || page[at + 1] is not IrClipRectOp clip)
            {
                continue;
            }

            var body = new List<IrOp>();
            int depth = 1;
            for (int next = at + 2; next < page.Count; next++)
            {
                if (page[next] is IrSaveOp)
                {
                    depth++;
                }
                else if (page[next] is IrRestoreOp && --depth == 0)
                {
                    break;
                }

                body.Add(page[next]);
            }

            if (body.Count > 0 && body.All(static op => op is IrStrokePathOp or IrFillPathOp))
            {
                return (clip.Rect, body);
            }
        }

        throw new ShouldAssertException("No series clip on the page.");
    }

    /// <summary>The chart area's border rectangle on a page that carries one chart.</summary>
    private static (double Left, double Top, double Right, double Bottom) ChartArea(IReadOnlyList<IrOp> page)
    {
        IrStrokePathOp border = page.OfType<IrStrokePathOp>()
            .Where(static op => op.Rgba == ChartFixtureExpectations.FrameBorder.Value && op.Path.Count == 5 && op.Path[^1].Cmd == 'Z')
            .ToList()
            .ShouldHaveSingleItem("one chart-area border");
        return (border.Path[0].Args[0], border.Path[0].Args[1], border.Path[2].Args[0], border.Path[2].Args[1]);
    }

    /// <summary>§3.2's slot centre: <c>x_i = P.left + (i + 0.5)·S</c>, <c>S = W/n</c>.</summary>
    private static double SlotCentre(IrRect plot, int slot, int count) => plot.X + ((slot + 0.5) * plot.W / count);

    /// <summary>§3's <c>y(v)</c> on both fixtures' 0…25 axis.</summary>
    private static double ValueY(IrRect plot, double value) =>
        plot.Y + plot.H - (value / ChartFixtureExpectations.LineAxisMax * plot.H);

    /// <summary>§6's runs for one series under one rule — the README's run tables, as a function.</summary>
    /// <remarks>
    /// <c>zero</c> is one run over every slot. The renderer writes only the two ends of a stretch of
    /// blanks — the vertices between are collinear — and no stretch in this fixture is longer than
    /// one blank, so every slot is a vertex here.
    /// </remarks>
    private static List<IReadOnlyList<(int Slot, double Value)>> ExpectedRuns(
        IReadOnlyList<double?> values,
        string rule)
    {
        if (string.Equals(rule, "zero", StringComparison.Ordinal))
        {
            return [[.. values.Select(static (value, slot) => (slot, value ?? 0.0))]];
        }

        List<(int Slot, double Value)> numeric =
        [
            .. values.Select(static (value, slot) => (slot, value))
                .Where(static point => point.value is not null)
                .Select(static point => (point.slot, point.value!.Value)),
        ];

        if (string.Equals(rule, "span", StringComparison.Ordinal))
        {
            return numeric.Count >= 2 ? [numeric] : [];
        }

        var runs = new List<IReadOnlyList<(int Slot, double Value)>>();
        var current = new List<(int Slot, double Value)>();
        foreach ((int Slot, double Value) point in numeric)
        {
            if (current.Count > 0 && point.Slot != current[^1].Slot + 1)
            {
                if (current.Count >= 2)
                {
                    runs.Add(current);
                }

                current = [];
            }

            current.Add(point);
        }

        if (current.Count >= 2)
        {
            runs.Add(current);
        }

        return runs;
    }

    /// <summary>The series polylines in a body: the strokes at §3.2's 2.25 pt, in paint order.</summary>
    private static IEnumerable<IrStrokePathOp> Polylines(List<IrOp> body) =>
        body.OfType<IrStrokePathOp>()
            .Where(static op => Math.Abs(op.WidthPt - ChartFixtureExpectations.SeriesLineWidthPt) < 1e-9);

    /// <summary>The markers in one colour: every fill, and every stroke at §8's 0.75 pt pen.</summary>
    private static List<IrOp> Markers(List<IrOp> body, uint rgba) =>
    [
        .. body.Where(op => Colour(op) == rgba
            && (op is IrFillPathOp || op is IrStrokePathOp { WidthPt: 0.75 })),
    ];

    private static uint Colour(IrOp op) => op switch
    {
        IrFillPathOp fill => fill.Rgba,
        IrStrokePathOp stroke => stroke.Rgba,
        _ => 0u,
    };

    private static IReadOnlyList<IrPathSeg> PathOf(IrOp op) => op switch
    {
        IrFillPathOp fill => fill.Path,
        IrStrokePathOp stroke => stroke.Path,
        _ => [],
    };

    /// <summary>A marker's bounding box, over every point its path names.</summary>
    private static (double Left, double Top, double Right, double Bottom) Box(IrOp op)
    {
        List<double> xs = [];
        List<double> ys = [];
        foreach (IrPathSeg seg in PathOf(op))
        {
            for (int arg = 0; arg + 1 < seg.Args.Length; arg += 2)
            {
                xs.Add(seg.Args[arg]);
                ys.Add(seg.Args[arg + 1]);
            }
        }

        return (xs.Min(), ys.Min(), xs.Max(), ys.Max());
    }

    /// <summary>A marker's centre — its box's, which is what §8 centres on the point.</summary>
    private static (double X, double Y) Centre(IrOp op)
    {
        (double left, double top, double right, double bottom) = Box(op);
        return ((left + right) / 2.0, (top + bottom) / 2.0);
    }

    /// <summary>A marker's width — §8's side/diameter for every shape these fixtures draw.</summary>
    private static double Extent(IrOp op)
    {
        (double left, _, double right, _) = Box(op);
        return right - left;
    }

    /// <summary>Which of §8's constructions one marker op is, read off its path.</summary>
    private static string Shape(IrOp op)
    {
        IReadOnlyList<IrPathSeg> path = PathOf(op);
        if (op is IrFillPathOp)
        {
            if (path.Any(static seg => seg.Cmd == 'C'))
            {
                return "circle";
            }

            if (path.Count == 4)
            {
                return "triangle";
            }

            (double left, double top, double right, double bottom) = Box(op);
            bool axisAligned = path[0].Args[1] == path[1].Args[1];
            return !axisAligned ? "diamond" : bottom - top < (right - left) / 2.0 ? "dot" : "square";
        }

        return path.Count switch
        {
            6 => "star",
            2 => "dash",
            _ => path[0].Args[0] != path[1].Args[0] && path[0].Args[1] != path[1].Args[1] ? "x" : "plus",
        };
    }

    private static string LineSeriesName(int series) => series switch
    {
        0 => "north",
        1 => "south",
        _ => "east",
    };
}
