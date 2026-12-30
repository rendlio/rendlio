using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §11's area F-rows over <c>CHT/area-basic</c>, plus the shared rows its two charts add:
/// the legend and the value-axis ladder of the first, and the second's combo on shared axes.
/// </summary>
/// <remarks>
/// <b>Read off the drawn polygons, not restated.</b> Every row below takes its geometry from the
/// conversion's own ops — the plot's clip rectangle, the polygons' vertices, the gridlines — and
/// checks it against the rule §3.4 or §5 states, so a golden re-baselined for the wrong reason
/// fails here even when the bytes are self-consistent. The fixture README carries the same numbers
/// worked by hand.
/// </remarks>
public sealed partial class ChartRenderFixtureTests
{
    /// <summary>The first sheet's page: the area chart.</summary>
    private const int AreaPage = 0;

    /// <summary>The second sheet's page: the area + line combo.</summary>
    private const int AreaComboPage = 1;

    /// <summary>§11 area F1: one polygon per run, its vertices the run's points closed to the baseline.</summary>
    [Fact]
    public void Area_F1_a_polygon_is_its_runs_points_closed_down_to_the_baseline()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AreaBasic);

        IrFillPathOp plan = Polygons(run, AreaPage, Accents[0])
            .ShouldHaveSingleItem("Plan has no blank, so it is one run and one polygon");

        // §3.4: (x_first, yb) → (x_i, y(v_i))… → (x_last, yb) → close — seven points between the two
        // corners on the baseline.
        plan.Path.Select(static segment => segment.Cmd)
            .ShouldBe(['M', 'L', 'L', 'L', 'L', 'L', 'L', 'L', 'L', 'Z']);
        plan.FillRule.ShouldBe(IrFillRule.Nonzero);

        double baseline = plan.Path[0].Args[1];
        plan.Path[^2].Args[1].ShouldBe(baseline, "the polygon closes on the baseline it opened on");
        plan.Path[0].Args[0].ShouldBe(plan.Path[1].Args[0], "the first corner is under the first point");
        plan.Path[^2].Args[0].ShouldBe(plan.Path[^3].Args[0], "the last corner is under the last point");

        // §3's y(v) is linear, and the baseline is y(0) here (0 is inside −20…60): each vertex's rise
        // above the baseline is its value times one factor.
        IReadOnlyList<double?> values = ChartFixtureExpectations.AreaValues[0];
        double factor = (baseline - plan.Path[1].Args[1]) / values[0]!.Value;
        factor.ShouldBeGreaterThan(0.0);
        for (int at = 0; at < values.Count; at++)
        {
            (baseline - plan.Path[at + 1].Args[1]).ShouldBe(values[at]!.Value * factor, 0.001, $"point {at}");
        }
    }

    /// <summary>§11 area F2: a gap splits a series into polygons, and a lone point draws none.</summary>
    [Fact]
    public void Area_F2_a_gap_splits_actual_into_two_polygons_and_the_lone_july_point_draws_nothing()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AreaBasic);
        IrRect plot = PlotClip(run, AreaPage);
        double slot = plot.W / ChartFixtureExpectations.AreaCategories.Count;

        List<IrFillPathOp> actual = Polygons(run, AreaPage, Accents[1]);

        // Jan–Feb and Apr–May: the blank March and June end the runs (§6's gap). July is a run of
        // one point, whose polygon (x, yb) → (x, y) → (x, yb) has no area, so it is not drawn.
        actual.Count.ShouldBe(2);
        foreach (IrFillPathOp polygon in actual)
        {
            polygon.Path.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'Z']);
        }

        Slots(actual[0], plot, slot).ShouldBe([0, 1]);
        Slots(actual[1], plot, slot).ShouldBe([3, 4]);

        double july = plot.X + ((6 + 0.5) * slot);
        actual.SelectMany(static polygon => polygon.Path)
            .Where(static segment => segment.Args.Length == 2)
            .ShouldAllBe(segment => Math.Abs(segment.Args[0] - july) > 0.01);
    }

    /// <summary>§11 area F3: the later series paints over the earlier one.</summary>
    [Fact]
    public void Area_F3_actual_is_painted_after_plan()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AreaBasic);
        IReadOnlyList<IrOp> ops = run.Page(AreaPage);

        int plan = Index(ops, Polygons(run, AreaPage, Accents[0]).Single());
        List<int> actual = [.. Polygons(run, AreaPage, Accents[1]).Select(polygon => Index(ops, polygon))];

        actual.ShouldAllBe(at => at > plan, "§3.4: later series paint over earlier");

        // And all three inside §4 step 7's one clip: the save/clipRect pair opens before the first
        // polygon and its restore closes after the last.
        int clip = LastBefore<IrClipRectOp>(ops, plan);
        ops[clip - 1].ShouldBeOfType<IrSaveOp>();
        ops[actual.Max() + 1].ShouldBeOfType<IrRestoreOp>();
    }

    /// <summary>§11 area F4: the baseline is the zero crossing, and negatives hang below it.</summary>
    [Fact]
    public void Area_F4_the_baseline_is_y_of_zero_and_negative_points_lie_below_it()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AreaBasic);
        IrRect plot = PlotClip(run, AreaPage);
        List<IrFillPathOp> actual = Polygons(run, AreaPage, Accents[1]);
        double baseline = actual[0].Path[0].Args[1];

        // −20…60: zero sits a quarter of the way up the plot.
        ((plot.Y + plot.H - baseline) / plot.H).ShouldBe(20.0 / 80.0, 0.0002);

        // §5's gridline at the 0 tick is drawn exactly there — it is the same y(0).
        run.Page(AreaPage).OfType<IrLineOp>()
            .Count(op => op.Rgba == ChartFixtureExpectations.Gridline.Value
                && Math.Abs(op.Y1 - op.Y2) < 0.0002
                && Math.Abs(op.Y1 - baseline) < 0.0002
                && Math.Abs(op.X2 - op.X1 - plot.W) < 0.001)
            .ShouldBeGreaterThanOrEqualTo(1, "the 0 gridline lies on the baseline");

        // Jan −15 hangs below the baseline (a larger y), Feb 25 rises above it; Apr 40 above, May −10
        // below. The two lobes of each polygon are on either side of yb.
        actual[0].Path[1].Args[1].ShouldBeGreaterThan(baseline, "Jan −15");
        actual[0].Path[2].Args[1].ShouldBeLessThan(baseline, "Feb 25");
        actual[1].Path[1].Args[1].ShouldBeLessThan(baseline, "Apr 40");
        actual[1].Path[2].Args[1].ShouldBeGreaterThan(baseline, "May −10");
    }

    /// <summary>§11 area F5: include-zero on the value axis — the combo's positive data starts at 0.</summary>
    [Fact]
    public void Area_F5_positive_data_puts_a_forced_zero_under_the_area()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AreaBasic);

        List<string> drawn =
        [
            .. run.Page(AreaComboPage).OfType<IrTextOp>()
                .Select(static op => op.Unicode)
                .Where(static text => ChartFixtureExpectations.AreaComboValueLabels.Contains(text, StringComparer.Ordinal)),
        ];

        drawn.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ShouldBe(ChartFixtureExpectations.AreaComboValueLabels.Order(StringComparer.Ordinal));

        // axisMin is 0, so the baseline y(clamp(0)) is the plot's bottom edge.
        IrRect plot = PlotClip(run, AreaComboPage);
        IrFillPathOp area = Polygons(run, AreaComboPage, Accents[0]).ShouldHaveSingleItem();
        area.Path[0].Args[1].ShouldBe(plot.Y + plot.H, 0.0002);

        // And the polygon's highest point is 36 of the axis's 40.
        double top = area.Path.Where(static segment => segment.Args.Length == 2).Min(static segment => segment.Args[1]);
        ((plot.Y + plot.H - top) / plot.H).ShouldBe(36.0 / 40.0, 0.0002);
    }

    /// <summary>§11 area F6: every point sits at its slot's centre.</summary>
    [Fact]
    public void Area_F6_every_vertex_is_at_its_slot_centre()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AreaBasic);
        IrRect plot = PlotClip(run, AreaPage);
        double slot = plot.W / ChartFixtureExpectations.AreaCategories.Count;

        IrFillPathOp plan = Polygons(run, AreaPage, Accents[0]).Single();
        for (int at = 0; at < ChartFixtureExpectations.AreaCategories.Count; at++)
        {
            // §3.4's x positions are §3.2's: x_i = P.left + (i + 0.5)·S, S = W/n.
            plan.Path[at + 1].Args[0].ShouldBe(plot.X + ((at + 0.5) * slot), 0.0002, $"slot {at}");
        }
    }

    /// <summary>§11 S3 and S4 for the area chart: its legend and its value-axis ladder.</summary>
    [Fact]
    public void Area_S3_S4_the_legend_is_two_squares_and_the_value_axis_runs_minus_20_to_60()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AreaBasic);

        // §9: an area sample is the same filled square a bar's is, in the series' colour.
        List<IrRect> samples =
        [
            .. Enumerable.Range(0, 2).Select(series => run.Page(AreaPage).OfType<IrFillRectOp>()
                .Where(op => op.Rgba == Accents[series].Value
                    && Math.Abs(op.Rect.W - ChartFixtureExpectations.LegendSamplePt) < 0.001
                    && Math.Abs(op.Rect.H - ChartFixtureExpectations.LegendSamplePt) < 0.001)
                .Select(static op => op.Rect)
                .ToList()
                .ShouldHaveSingleItem($"one legend sample for series {series}")),
        ];

        samples[0].X.ShouldBe(samples[1].X);
        samples[1].Y.ShouldBeGreaterThan(samples[0].Y, "Plan's entry is above Actual's");

        List<string> drawn =
        [
            .. run.Page(AreaPage).OfType<IrTextOp>()
                .Select(static op => op.Unicode)
                .Where(static text => ChartFixtureExpectations.AreaValueLabels.Contains(text, StringComparer.Ordinal)),
        ];

        drawn.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ShouldBe(ChartFixtureExpectations.AreaValueLabels.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// §1's combo: the area plot and the line plot share one axis pair, so both are drawn — the area's
    /// polygon, the axes, and then §3.2's polyline over both (§4 step 7).
    /// </summary>
    [Fact]
    public void The_combo_draws_its_area_and_then_its_line_over_it()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AreaBasic);
        IReadOnlyList<IrOp> ops = run.Page(AreaComboPage);
        IrRect plot = PlotClip(run, AreaComboPage);
        double slot = plot.W / ChartFixtureExpectations.AreaComboCategories.Count;

        IrFillPathOp area = Polygons(run, AreaComboPage, Accents[0]).ShouldHaveSingleItem();
        area.Path.Count.ShouldBe(ChartFixtureExpectations.AreaComboCategories.Count + 3);

        // §3.2: one polyline through the five numeric points, at the theme's width in the part's second series'
        // colour (FS-05 OPEN-35(c)), at the slot centres the polygon's own vertices sit at and on the
        // same 0 … 40 scale. Its c:marker states c:symbol none, so nothing else is painted in it.
        IrStrokePathOp line = ops.OfType<IrStrokePathOp>()
            .Where(op => op.Rgba == Accents[1].Value)
            .ToList()
            .ShouldHaveSingleItem();
        line.WidthPt.ShouldBe(ChartFixtureExpectations.SeriesLineWidthPt);
        line.Path.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'L']);

        IReadOnlyList<double> values = ChartFixtureExpectations.AreaComboLineValues;
        for (int at = 0; at < values.Count; at++)
        {
            line.Path[at].Args[0].ShouldBe(plot.X + ((at + 0.5) * slot), 0.001, $"x of point {at}");
            line.Path[at].Args[0].ShouldBe(area.Path[at + 1].Args[0], 0.0002, $"point {at} shares the area's slot");
            line.Path[at].Args[1].ShouldBe(plot.Y + plot.H - (values[at] / 40.0 * plot.H), 0.001, $"y of point {at}");
        }

        ops.OfType<IrFillPathOp>().Count(op => op.Rgba == Accents[1].Value).ShouldBe(0, "no marker");

        // Each in a clip of its own to the one plot, and the axes between them.
        int polygon = Index(ops, area);
        int polyline = Index(ops, line);
        LastBefore<IrLineOp>(ops, polyline).ShouldBeGreaterThan(polygon);
        ((IrClipRectOp)ops[LastBefore<IrClipRectOp>(ops, polyline)]).Rect.ShouldBe(plot);
        ops[polyline + 1].ShouldBeOfType<IrRestoreOp>();

        // Every construct both plots draw is `rendered`, and FS-09 §6 keeps those out of a convert
        // report: the combo leaves no F-CHT row and no W40xx at all.
        run.Reports(Features.F_CHT_Area).ShouldBeFalse();
        run.Reports(Features.F_CHT_Line).ShouldBeFalse();
        run.Reports(Features.F_CHT_SeriesColors).ShouldBeFalse();
        run.Report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    /// <summary>The <c>fillPath</c> ops on one page drawn in one colour, in paint order.</summary>
    private static List<IrFillPathOp> Polygons(ChartConversion run, int page, Rgba color) =>
        [.. run.Page(page).OfType<IrFillPathOp>().Where(op => op.Rgba == color.Value)];

    /// <summary>The clip §4 step 7 wraps the series in: the last <c>clipRect</c> before the first polygon.</summary>
    private static IrRect PlotClip(ChartConversion run, int page)
    {
        IReadOnlyList<IrOp> ops = run.Page(page);
        int first = Index(ops, Polygons(run, page, Accents[0])[0]);
        return ((IrClipRectOp)ops[LastBefore<IrClipRectOp>(ops, first)]).Rect;
    }

    /// <summary>Which slots a polygon's points sit in, read from their x.</summary>
    private static List<int> Slots(IrFillPathOp polygon, IrRect plot, double slot) =>
    [
        .. polygon.Path.Skip(1).Take(polygon.Path.Count - 3)
            .Select(segment => (int)Math.Round(((segment.Args[0] - plot.X) / slot) - 0.5, MidpointRounding.AwayFromZero)),
    ];

    /// <summary>The index of one op in a page, by reference.</summary>
    private static int Index(IReadOnlyList<IrOp> ops, IrOp op)
    {
        for (int at = 0; at < ops.Count; at++)
        {
            if (ReferenceEquals(ops[at], op))
            {
                return at;
            }
        }

        throw new InvalidOperationException("The op is not on the page.");
    }

    /// <summary>The index of the last op of a kind before <paramref name="limit"/>.</summary>
    private static int LastBefore<T>(IReadOnlyList<IrOp> ops, int limit)
        where T : IrOp
    {
        for (int at = limit - 1; at >= 0; at--)
        {
            if (ops[at] is T)
            {
                return at;
            }
        }

        throw new InvalidOperationException($"No {typeof(T).Name} before op {limit}.");
    }
}
