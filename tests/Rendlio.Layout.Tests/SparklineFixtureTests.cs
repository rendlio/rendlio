using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §9.4's geometry and §9.5's colours, asserted against the committed bytes of
/// <c>spec/fixtures/CF/sparkline-line</c>, <c>CF/sparkline-column</c> and <c>CF/sparkline-winloss</c>.
/// </summary>
/// <remarks>
/// <para><b>A stated plot box, not a paginated one.</b> Every case hands
/// <see cref="SparklinePlot.Build"/> the same 100 × 50 pt rectangle, so an expected number is
/// §9.4's arithmetic over two constants a reader can check by hand rather than the output of
/// FS-03's grid. Where the box meets a real cell is FS-03 §12 layer 4's wiring, which is not this
/// module's to assert.</para>
/// <para><b>±0.005 pt</b>, the tolerance <c>DataBarX14FixtureTests</c> uses an order of magnitude
/// looser: every figure here is exact in binary-ish arithmetic and the tolerance exists for the
/// division by 1.4 and by 3, not for a measurement.</para>
/// </remarks>
public sealed class SparklineFixtureTests
{
    /// <summary>The plot box every case is measured in — an ordinary cell interior.</summary>
    private static readonly IrRect Box = new(0d, 0d, 100d, 50d);

    /// <summary>The plot area <see cref="Box"/> gives: §9.4's 0.72 pt and 1.44 pt insets.</summary>
    private const double PlotX = 0.72;
    private const double PlotY = 1.44;
    private const double PlotW = 100d - (2d * 0.72);
    private const double PlotH = 50d - (2d * 1.44);

    private const double Tolerance = 0.005;

    [Fact]
    public void The_plot_area_is_the_box_inset_by_the_two_measured_constants()
    {
        IrRect plot = SparklineBox.PlotArea(Box);
        plot.X.ShouldBe(PlotX, Tolerance);
        plot.Y.ShouldBe(PlotY, Tolerance);
        plot.W.ShouldBe(PlotW, Tolerance);
        plot.H.ShouldBe(PlotH, Tolerance);
    }

    [Theory]
    [InlineData(0, 4, new[] { 0, 1, 2, 3 })]
    [InlineData(1, 3, new[] { 0, 1, 2 })]
    [InlineData(2, 6, new[] { 0, 1, 3, 4 })]
    public void A_columns_marks_are_slot_over_1_point_4_wide_and_centred_in_their_slots(
        int group,
        int points,
        int[] slots)
    {
        // §9.4's horizontal rule, at three of the four point counts the probe fitted it over
        // (the unpublished oracle-probe record FS-04-sparklines §4.3). One n could be matched by an
        // expression that is not this one; three at once cannot.
        //
        // The `slots` column is which points drew, which on the third row is 0, 1, 3, 4 rather than
        // 0..3: its two exact zeros draw nothing AND keep their slots, so the marks after them do
        // not shift left. A renderer that packed the drawn marks together would pass a width-only
        // assertion and fail this one.
        double slot = PlotW / points;
        double width = slot / 1.4;
        double inset = (slot - width) / 2d;

        IReadOnlyList<IrFillRectOp> marks = Rects(Column(group));
        marks.Count.ShouldBe(slots.Length);

        for (int at = 0; at < marks.Count; at++)
        {
            marks[at].Rect.W.ShouldBe(width, Tolerance);
            marks[at].Rect.X.ShouldBe(PlotX + (slots[at] * slot) + inset, Tolerance);
        }
    }

    [Fact]
    public void A_one_sign_columns_height_is_the_floor_plus_a_compressed_span()
    {
        // §9.4: `h(v) = MinColumnPt + m × (H − MinColumnPt)` for data of one sign — NOT
        // `max(MinColumnPt, m × H)`. The two agree at m = 0 and m = 1 and differ everywhere between,
        // which is why the middle two values are the rows that matter. 25/50/75/100 → m = 0, ⅓, ⅔, 1.
        double[] expected =
        [
            SparklineBox.MinColumnPt,
            SparklineBox.MinColumnPt + ((1d / 3d) * (PlotH - SparklineBox.MinColumnPt)),
            SparklineBox.MinColumnPt + ((2d / 3d) * (PlotH - SparklineBox.MinColumnPt)),
            PlotH,
        ];

        IReadOnlyList<IrFillRectOp> marks = Rects(Column(0));
        marks.Count.ShouldBe(4);
        for (int at = 0; at < marks.Count; at++)
        {
            marks[at].Rect.H.ShouldBe(expected[at], Tolerance);

            // And every one of them stands ON the baseline, which for `lo ≥ 0` is the plot area's
            // bottom edge. A height that was right with a floating bar would be no rendering at all.
            (marks[at].Rect.Y + marks[at].Rect.H).ShouldBe(PlotY + PlotH, Tolerance);
        }

        // The clincher against the clamp reading: the m = ⅓ mark is TALLER than ⅓ of the plot,
        // because the span was compressed rather than the value clamped.
        marks[1].Rect.H.ShouldBeGreaterThan(PlotH / 3d);
    }

    [Fact]
    public void A_zero_spanning_columns_marks_hang_off_the_zero_line_with_no_floor()
    {
        // §9.4's other sign case, measured separately and genuinely different: the baseline is the
        // position of zero, and `h(v) = |v| / (hi − lo) × H` takes no floor at all.
        // Row 3 is −100, −50, 0, 50, 100, 0 → lo = −100, hi = 100, so zero is the plot's midpoint.
        double zero = PlotY + (PlotH / 2d);

        IReadOnlyList<IrFillRectOp> marks = Rects(Column(2));

        // Four marks for six values: §9.4's "a value of exactly zero draws no column", twice.
        marks.Count.ShouldBe(4);

        marks[0].Rect.H.ShouldBe(PlotH / 2d, Tolerance);          // −100
        marks[0].Rect.Y.ShouldBe(zero, Tolerance);                // hangs below the zero line
        marks[1].Rect.H.ShouldBe(PlotH / 4d, Tolerance);          // −50
        marks[1].Rect.Y.ShouldBe(zero, Tolerance);
        marks[2].Rect.H.ShouldBe(PlotH / 4d, Tolerance);          // +50
        (marks[2].Rect.Y + marks[2].Rect.H).ShouldBe(zero, Tolerance);
        marks[3].Rect.H.ShouldBe(PlotH / 2d, Tolerance);          // +100
        marks[3].Rect.Y.ShouldBe(PlotY, Tolerance);               // reaches the top

        // No floor: the ±50 marks are exactly a quarter of the plot. Under the one-sign formula they
        // would be 1.08 + ¼ × (H − 1.08), which is bigger, and that difference is the whole point of
        // the two cases being stated separately.
        marks[1].Rect.H.ShouldBeLessThan(
            SparklineBox.MinColumnPt + (0.25 * (PlotH - SparklineBox.MinColumnPt)));
    }

    [Fact]
    public void An_all_negative_columns_baseline_is_the_top_edge()
    {
        // §9.4: "the baseline is … its top edge when `hi ≤ 0`". Row 4 is −100 … −10, so the LARGEST
        // magnitude gets the longest mark and every mark starts at the top.
        IReadOnlyList<IrFillRectOp> marks = Rects(Column(3));
        marks.Count.ShouldBe(6);
        marks.ShouldAllBe(mark => Math.Abs(mark.Rect.Y - PlotY) < Tolerance);

        // −100 is the row's minimum, so it is the FULL plot height; −10 is its maximum, so it is the
        // floor. A reader that took `m = (v − lo)/(hi − lo)` unreflected would have these reversed.
        marks[0].Rect.H.ShouldBe(PlotH, Tolerance);
        marks[5].Rect.H.ShouldBe(SparklineBox.MinColumnPt, Tolerance);

        // And the intermediate marks, because the two ends alone are also what a `1 − u` that was
        // right by luck would give. `m = (hi − v)/(hi − lo)` over −100 … −10 is the ratio Excel drew
        // — 166, 120, 75, 30, 3 px of a 166 px plot (probe §4.4) — so each mark is checked against
        // the fraction of THIS plot height the measurement puts it at.
        double floor = SparklineBox.MinColumnPt;
        foreach ((int at, double value) in new[] { (1, -50d), (2, -30d), (3, -20d), (4, -15d) })
        {
            double m = (-10d - value) / (-10d - -100d);
            marks[at].Rect.H.ShouldBe(floor + (m * (PlotH - floor)), Tolerance);
        }
    }

    [Fact]
    public void A_win_loss_mark_is_half_the_plot_whatever_the_magnitude()
    {
        // §9.4's `stacked` branch, and the fixture's whole argument: 5 and 100 are twenty times
        // apart and draw the same rectangle; −3 and −0.5 are six times apart and draw the same
        // rectangle; the zero draws none.
        double middle = PlotY + (PlotH / 2d);
        IReadOnlyList<IrFillRectOp> marks = Rects(Group(CfFixtureNames.SparklineWinLoss, 0));

        marks.Count.ShouldBe(5);
        marks.ShouldAllBe(mark => Math.Abs(mark.Rect.H - (PlotH / 2d)) < Tolerance);

        // 5, 100, 1 up; −3, −0.5 down — in the file's own order, so the sign is read per point.
        marks[0].Rect.Y.ShouldBe(PlotY, Tolerance);
        marks[1].Rect.Y.ShouldBe(middle, Tolerance);
        marks[2].Rect.Y.ShouldBe(PlotY, Tolerance);
        marks[3].Rect.Y.ShouldBe(middle, Tolerance);
        marks[4].Rect.Y.ShouldBe(PlotY, Tolerance);
    }

    [Fact]
    public void A_lines_vertices_are_the_slot_centres_and_its_y_is_linear_in_the_value()
    {
        // §9.4's `line` branch: `x_i = (i + 0.5) × slot` and `y(v) = H × (1 − u(v))`, with no floor
        // and no zero rule — the two things that make it different from `column`.
        // Row 1 is −40, 10, 55, 100, 25, −15 → lo = −40, hi = 100.
        double slot = PlotW / 6d;
        double[] values = [-40d, 10d, 55d, 100d, 25d, -15d];

        IReadOnlyList<IrPathSeg> path = Strokes(Group(CfFixtureNames.SparklineLine, 0))
            .ShouldHaveSingleItem()
            .Path;

        path.Count.ShouldBe(6);
        path[0].Cmd.ShouldBe('M');
        path.Skip(1).ShouldAllBe(segment => segment.Cmd == 'L');

        for (int at = 0; at < 6; at++)
        {
            path[at].Args[0].ShouldBe(PlotX + ((at + 0.5) * slot), Tolerance);
            path[at].Args[1].ShouldBe(
                PlotY + (PlotH * ((100d - values[at]) / 140d)),
                Tolerance);
        }
    }

    [Fact]
    public void A_gap_breaks_the_polyline_where_a_span_joins_across_it()
    {
        // §9.3's two arms over the SAME six cells — the only comparison that isolates them. Both
        // rows are 10, _, 30, 40, _, 60, so the vertices are identical and only the commands differ.
        IReadOnlyList<IrPathSeg> gap = Strokes(Group(CfFixtureNames.SparklineLine, 1))
            .ShouldHaveSingleItem()
            .Path;
        IReadOnlyList<IrPathSeg> span = Strokes(Group(CfFixtureNames.SparklineLine, 2))
            .ShouldHaveSingleItem()
            .Path;

        // Four vertices either way — an empty point is not plotted under either arm.
        gap.Count.ShouldBe(4);
        span.Count.ShouldBe(4);
        gap.Select(static segment => segment.Args[0]).ShouldBe(span.Select(static segment => segment.Args[0]));
        gap.Select(static segment => segment.Args[1]).ShouldBe(span.Select(static segment => segment.Args[1]));

        // `gap` lifts the pen at B and E, so the four vertices fall into three subpaths: A alone,
        // C–D, and F alone. Two of them are single points, which is what the data actually says —
        // the row has one adjacent pair and no more — and the only stroked segment is C→D.
        gap.Select(static segment => segment.Cmd).ShouldBe(['M', 'M', 'L', 'M']);

        // `span` never lifts it: one subpath of four.
        span.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L']);
    }

    [Fact]
    public void An_empty_point_still_owns_its_slot()
    {
        // §9.4: "n … empty ones included — a gap occupies its slot". Both rows hold six cells with
        // two blank, so the four drawn vertices must sit at slots 0, 2, 3 and 5 — not at 0, 1, 2, 3.
        // A renderer that re-spaced them would draw a plausible picture of the wrong data.
        double slot = PlotW / 6d;
        IReadOnlyList<IrPathSeg> gap = Strokes(Group(CfFixtureNames.SparklineLine, 1))
            .ShouldHaveSingleItem()
            .Path;

        gap.Select(static segment => segment.Args[0])
            .Select(x => (int)Math.Round(((x - PlotX) / slot) - 0.5))
            .ShouldBe([0, 2, 3, 5]);
    }

    [Fact]
    public void The_x_axis_is_drawn_at_the_baseline_and_spans_the_plot_area()
    {
        // §9.4's axis, over data that spans zero so the line is at neither edge — which is the only
        // placement that can be got wrong. −40 … 100 puts zero at 100/140 of the plot from the top.
        IrLineOp axis = Group(CfFixtureNames.SparklineLine, 0).OfType<IrLineOp>().ShouldHaveSingleItem();

        axis.X1.ShouldBe(PlotX, Tolerance);
        axis.X2.ShouldBe(PlotX + PlotW, Tolerance);
        axis.Y1.ShouldBe(axis.Y2);
        axis.Y1.ShouldBe(PlotY + (PlotH * (100d / 140d)), Tolerance);
        axis.WidthPt.ShouldBe(SparklineBox.AxisWidthPt);
        axis.Dash.ShouldBeNull();

        // The fixture states x14:colorAxis, so the stroke is that colour and not §9.5's black.
        axis.Rgba.ShouldBe(Rgba.FromRgb(0x7F, 0x7F, 0x7F).Value);

        // And a group that states no @displayXAxis draws none — the flag is read, not assumed.
        Group(CfFixtureNames.SparklineLine, 1).OfType<IrLineOp>().ShouldBeEmpty();
    }

    [Fact]
    public void A_marked_lines_markers_take_the_colour_ladder_in_order()
    {
        // §9.5's ladder over the one row that makes every rung reachable at once. Row 1 is
        // −40, 10, 55, 100, 25, −15 with all five flags set, so:
        //   A (−40) is first AND the low point AND negative → Negative wins
        //   D (100) is the high point                       → High
        //   F (−15) is last AND negative                    → Negative
        //   B, C, E are marked only by @markers             → Markers
        IReadOnlyList<IrFillRectOp> markers = Rects(Group(CfFixtureNames.SparklineLine, 0));
        markers.Count.ShouldBe(6);

        markers.Select(static marker => marker.Rgba).ShouldBe(
        [
            Rgba.FromRgb(0xD6, 0x27, 0x28).Value,   // A — Negative, over Low and First
            Rgba.FromRgb(0x94, 0x67, 0xBD).Value,   // B — Markers
            Rgba.FromRgb(0x94, 0x67, 0xBD).Value,   // C — Markers
            Rgba.FromRgb(0x17, 0xBE, 0xCF).Value,   // D — High
            Rgba.FromRgb(0x94, 0x67, 0xBD).Value,   // E — Markers
            Rgba.FromRgb(0xD6, 0x27, 0x28).Value,   // F — Negative, over Last
        ]);

        // Every marker is a square of the measured side, centred on its vertex.
        markers.ShouldAllBe(marker => marker.Rect.W == SparklineBox.MarkerSidePt);
        markers.ShouldAllBe(marker => marker.Rect.H == SparklineBox.MarkerSidePt);
    }

    [Fact]
    public void A_line_that_switches_no_mark_on_draws_no_markers()
    {
        // §9.5: "a line group's points are marked when ANY of @markers, @high, @low, @first or
        // @last is set". The gap/span rows set none, so the only op either produces is its stroke.
        Group(CfFixtureNames.SparklineLine, 1).ShouldAllBe(op => op is IrStrokePathOp);
        Group(CfFixtureNames.SparklineLine, 2).ShouldAllBe(op => op is IrStrokePathOp);
    }

    [Fact]
    public void A_group_with_no_colour_children_falls_back_to_the_measured_defaults()
    {
        // §9.5's fallbacks are Excel's own written defaults, read off its writer rather than chosen
        // (probe §3). The gap/span rows state no colour at all, which is what makes them reachable.
        Strokes(Group(CfFixtureNames.SparklineLine, 1))
            .ShouldHaveSingleItem()
            .Rgba
            .ShouldBe(SparklinePlot.DefaultSeries.Value);

        SparklinePlot.DefaultSeries.ShouldBe(Rgba.FromRgb(0x37, 0x60, 0x92));
        SparklinePlot.DefaultPointMark.ShouldBe(Rgba.FromRgb(0xD0, 0x00, 0x00));
        SparklinePlot.DefaultAxis.ShouldBe(Rgba.FromRgb(0, 0, 0));
    }

    [Fact]
    public void The_line_weight_the_group_states_is_the_stroke_width()
    {
        Strokes(Group(CfFixtureNames.SparklineLine, 0)).ShouldHaveSingleItem().WidthPt.ShouldBe(1.75);

        // And a group that states none takes §9.1's measured 0.75.
        Strokes(Group(CfFixtureNames.SparklineLine, 1))
            .ShouldHaveSingleItem()
            .WidthPt
            .ShouldBe(SparklineGroup.DefaultLineWeightPt);
    }

    [Fact]
    public void A_groups_two_sparklines_draw_their_own_ranges_under_its_shared_options()
    {
        // §9.1's "the group's attributes and colours are shared by every sparkline in it", at the
        // level that matters: row 4 ascends and row 5 is its mirror, so the two hosts' polylines
        // must be reflections of each other while their stroke colour and weight are identical.
        IReadOnlyList<SparklineCell> cells = Plan(CfFixtureNames.SparklineLine);
        SparklineCell fourth = cells.Single(static cell => cell.Host.ToA1() == "H4");
        SparklineCell fifth = cells.Single(static cell => cell.Host.ToA1() == "H5");

        fourth.Group.ShouldBeSameAs(fifth.Group);
        fourth.Values.ShouldBe([5d, 15d, 10d, 20d, 12d, 25d]);
        fifth.Values.ShouldBe([25d, 12d, 20d, 10d, 15d, 5d]);

        IReadOnlyList<double> up = [.. Ops(fourth).OfType<IrStrokePathOp>().Single().Path.Select(static s => s.Args[1])];
        IReadOnlyList<double> down = [.. Ops(fifth).OfType<IrStrokePathOp>().Single().Path.Select(static s => s.Args[1])];
        down.ShouldBe(up.Reverse());
    }

    private static IReadOnlyList<IrFillRectOp> Rects(IReadOnlyList<IrOp> ops) => [.. ops.OfType<IrFillRectOp>()];

    private static IReadOnlyList<IrStrokePathOp> Strokes(IReadOnlyList<IrOp> ops) =>
        [.. ops.OfType<IrStrokePathOp>()];

    private static IReadOnlyList<IrOp> Column(int group) => Group(CfFixtureNames.SparklineColumn, group);

    /// <summary>The ops one fixture group's single sparkline draws in <see cref="Box"/>.</summary>
    /// <remarks>
    /// One run, so the identity comparison below is against the very groups the plan was built from.
    /// Two runs would give two equal-but-distinct object graphs and match nothing.
    /// </remarks>
    private static IReadOnlyList<IrOp> Group(string fixture, int group)
    {
        CfRunResult run = CfRun.Of(fixture);
        SparklineGroup wanted = run.Sheet.SparklineGroups[group];
        SparklineCell cell = SparklineLayer.Plan(run.Sheet, [run.Sheet], run.Builder)
            .Where(candidate => ReferenceEquals(candidate.Group, wanted))
            .ToList()
            .ShouldHaveSingleItem();

        return Ops(cell);
    }

    private static IReadOnlyList<IrOp> Ops(SparklineCell cell) =>
        SparklinePlot.Build(cell.Group, cell.Values, Box);

    private static IReadOnlyList<SparklineCell> Plan(string fixture)
    {
        CfRunResult run = CfRun.Of(fixture);
        return SparklineLayer.Plan(run.Sheet, [run.Sheet], run.Builder);
    }
}
