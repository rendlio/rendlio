using System.Globalization;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.1, §3.2 and §3.4 where <c>c:grouping</c> is <c>stacked</c> or <c>percentStacked</c>: what stands on what,
/// what the axis then spans, and what a blank or a negative value does.
/// </summary>
/// <remarks>The rules are measured on some forty of Excel's own charts; the numbers here follow from them by hand.</remarks>
public sealed partial class ChartRendererTests
{
    // ----------------------------------------------------------------- bars ---

    /// <summary>§3.1: the second series stands on the first, and the axis reaches what the two make together.</summary>
    [Fact]
    public void A_stacked_bar_stands_on_the_ones_before_it()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Grouping = Grouping.Stacked, Overlap = 100 }, Axes()));

        // 10, 20, 30 and on them 15, 5, 25: 55 at the most, so 0 … 60.
        ValueLabelsOf(ops).ShouldBe(["0", "10", "20", "30", "40", "50", "60"]);
        IrRect[] first = Rects(ops, Accent1);
        IrRect[] second = Rects(ops, Accent2);
        Ends(ops, first).ShouldBe([(0.0, 10.0), (0.0, 20.0), (0.0, 30.0)]);
        Ends(ops, second).ShouldBe([(10.0, 25.0), (20.0, 25.0), (30.0, 55.0)]);
        second.Select(static bar => bar.X).ShouldBe(first.Select(static bar => bar.X), 1e-9);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Stacked).ShouldBe(FeatureStatus.Rendered);
        report.Features.ShouldNotContain(
            static entry => entry.Id == Features.F_CHT_ColumnClustered,
            "a stacked bar plot is not §12's column-clustered row");
        report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal));
    }

    /// <summary>§3.1: stacked bars that state no <c>c:overlap</c> stand beside each other all the same, as clustered ones do.</summary>
    [Fact]
    public void Stacked_bars_without_an_overlap_stand_side_by_side()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Grouping = Grouping.Stacked }, Axes()));

        IrRect first = Rects(ops, Accent1)[0];
        IrRect second = Rects(ops, Accent2)[0];
        second.X.ShouldBe(first.X + first.W, 1e-9);
        (second.Y + second.H).ShouldBe(first.Y, 1e-9, "but at its height");
    }

    /// <summary>
    /// §3.1: the positive bars of a category stand on each other and the negative ones hang from each other, both
    /// from zero — also where the category axis crosses somewhere else.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(20.0)]
    public void Negative_bars_have_a_stack_of_their_own(double? crossesAt)
    {
        ChartPlot plot = ColumnPlot() with
        {
            Grouping = Grouping.Stacked,
            Overlap = 100,
            Series =
            [
                Series(0, "a", [10.0]) with { InvertIfNegative = false },
                Series(1, "b", [-15.0]) with { InvertIfNegative = false },
                Series(2, "c", [20.0]) with { InvertIfNegative = false },
                Series(3, "d", [-5.0]) with { InvertIfNegative = false },
            ],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, [Axes()[0] with { CrossesAt = crossesAt }, Axes()[1]]));

        Ends(ops, Rects(ops, Accent1)).ShouldBe([(0.0, 10.0)]);
        Ends(ops, Rects(ops, Accent2)).ShouldBe([(-15.0, 0.0)]);
        Ends(ops, Rects(ops, Accent3)).ShouldBe([(10.0, 30.0)]);
        Ends(ops, Rects(ops, 0xFFC000FFu)).ShouldBe([(-20.0, -15.0)]);
    }

    /// <summary>
    /// §3.1: a <c>percentStacked</c> value is its part of the category's magnitudes, the axis is one of percentages
    /// whatever the cells' format says, and it ends at 100 % where any other would leave a twentieth.
    /// </summary>
    [Fact]
    public void Shares_are_of_the_categorys_magnitudes_on_an_axis_of_percentages()
    {
        ChartPlot plot = ColumnPlot() with
        {
            Grouping = Grouping.PercentStacked,
            Overlap = 100,
            Series = [Coded(Series(0, "a", [10.0, 0.0]), "#,##0"), Coded(Series(1, "b", [30.0, 0.0]), "#,##0")],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        ValueLabelsOf(ops).ShouldBe(["0%", "10%", "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%"]);
        Ends(ops, Rects(ops, Accent1)).ShouldBe([(0.0, 0.25)], "a category of nothing but zeros has no bar");
        Ends(ops, Rects(ops, Accent2)).ShouldBe([(0.25, 1.0)]);

        // One negative of three quarters: a quarter up and three quarters down.
        using var mixed = new ChartRendererTests();
        ops = mixed.Paint(Chart(
            plot with { Series = [Series(0, "a", [10.0]), Series(1, "b", [-30.0]) with { InvertIfNegative = false }] },
            Axes()));
        Ends(ops, Rects(ops, Accent1)).ShouldBe([(0.0, 0.25)]);
        Ends(ops, Rects(ops, Accent2)).ShouldBe([(-0.75, 0.0)]);
    }

    /// <summary>§3.1: a stated number format is the axis's own, on an axis of shares too.</summary>
    [Fact]
    public void An_axis_of_shares_keeps_a_format_of_its_own()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(
            ColumnPlot() with { Grouping = Grouping.PercentStacked },
            [Axes()[0], Axes()[1] with { NumberFormat = new NumberFormat("0.0", SourceLinked: false) }]));

        ValueLabelsOf(ops)[^1].ShouldBe("1.0");
    }

    /// <summary>§3.1: <c>c:serLines</c> joins the ends of each series from bar to bar, side to side.</summary>
    [Fact]
    public void Series_lines_join_the_ends_of_neighbouring_bars()
    {
        ChartPlot plot = ColumnPlot() with { Grouping = Grouping.Stacked, Overlap = 100, Decorations = ["serLines"] };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        IrRect[] first = Rects(ops, Accent1);
        IrRect[] second = Rects(ops, Accent2);
        (double X1, double Y1, double X2, double Y2)[] expected =
        [
            .. new[] { first, second }.SelectMany(static bars => Enumerable.Range(0, 2).Select(at =>
                (bars[at].X + bars[at].W, bars[at].Y, bars[at + 1].X, bars[at + 1].Y))),
        ];
        (double X1, double Y1, double X2, double Y2)[] drawn =
        [
            .. ops.OfType<IrLineOp>()
                .Select(static op => (op.X1, op.Y1, op.X2, op.Y2))
                .Where(line => expected.Any(one => Math.Abs(one.X1 - line.X1) < 1e-9 && Math.Abs(one.Y1 - line.Y1) < 1e-9)),
        ];
        drawn.Length.ShouldBe(4, "two series between three bars");
        for (int at = 0; at < 4; at++)
        {
            drawn[at].X2.ShouldBe(expected[at].X2, 1e-9);
            drawn[at].Y2.ShouldBe(expected[at].Y2, 1e-9);
        }

        Report().Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal));
    }

    /// <summary>One that states no line is black, in a chart too whose axes are grey because Excel wrote it (measured).</summary>
    [Fact]
    public void Series_lines_without_a_line_of_their_own_are_black()
    {
        ChartPlot plot = ColumnPlot() with { Grouping = Grouping.Stacked, Overlap = 100, Decorations = ["serLines"] };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { LastEditedByExcel2007 = true });

        ops.OfType<IrLineOp>().Count(static line => line.Rgba == 0x000000FF).ShouldBe(4, "two series between three bars");
    }

    /// <summary>Series lines between bars that stand side by side have no rule (OPEN-35): none is drawn, and the report says so.</summary>
    [Fact]
    public void Series_lines_between_bars_that_do_not_stack_are_named()
    {
        int Lines(IReadOnlyList<string> decorations)
        {
            using var one = new ChartRendererTests();
            int lines = one.Paint(Chart(ColumnPlot() with { Decorations = decorations }, Axes())).OfType<IrLineOp>().Count();
            Status(one.Report(), Features.F_CHT_ColumnClustered).ShouldBe(decorations.Count > 0 ? FeatureStatus.Approximated : FeatureStatus.Rendered);
            return lines;
        }

        Lines(["serLines"]).ShouldBe(Lines([]));
    }

    // ------------------------------------------------------- lines and areas ---

    /// <summary>
    /// §3.2: a stacked line runs on the plain sum of the ones before it, signs and all, and through a category it
    /// has no value at — whatever <c>c:dispBlanksAs</c> says.
    /// </summary>
    [Fact]
    public void A_stacked_line_runs_on_the_sum_of_the_ones_before_it()
    {
        ChartPlot plot = LinePlot(
            Line(0, "a", [10.0, -20.0, 30.0], NoMarker()),
            Line(1, "b", [5.0, null, 5.0], NoMarker())) with
        {
            Grouping = Grouping.Stacked,
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { DispBlanksAs = DisplayBlanks.Gap });

        Heights(ops, Polylines(ops, Accent1).ShouldHaveSingleItem()).ShouldBe([10.0, -20.0, 30.0], 1e-6);
        Heights(ops, Polylines(ops, Accent2).ShouldHaveSingleItem("one run, over the blank too")).ShouldBe([15.0, -20.0, 35.0], 1e-6);
        Status(Report(), Features.F_CHT_Stacked).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§3.2: shares of the magnitudes, summed with their signs; a marker stands on its vertex.</summary>
    [Fact]
    public void A_line_of_shares_ends_at_what_the_signs_leave()
    {
        ChartPlot plot = LinePlot(
            Line(0, "a", [10.0, 10.0], Circle()),
            Line(1, "b", [30.0, -30.0], Circle())) with
        {
            Grouping = Grouping.PercentStacked,
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        Heights(ops, Polylines(ops, Accent1)[0]).ShouldBe([0.25, 0.25], 1e-6);
        IrStrokePathOp second = Polylines(ops, Accent2)[0];
        Heights(ops, second).ShouldBe([1.0, -0.5], 1e-6);
        CircleCentreX(Circles(ops, Accent2)[1]).ShouldBe(second.Path[1].Args[0], 1e-9);
        Status(Report(), Features.F_CHT_Markers).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>§3.4: the lower edge of a stacked area is the upper edge of the one before it.</summary>
    [Theory]
    [InlineData(Grouping.Stacked, 40.0)]
    [InlineData(Grouping.PercentStacked, 1.0)]
    public void A_stacked_area_fills_what_is_between_two_sums(Grouping grouping, double highest)
    {
        ChartPlan plan = Plan(Chart(
            AreaPlot(Sparse(0, "a", [10.0, 20.0, 30.0]), Sparse(1, "b", [5.0, 5.0, 10.0])) with { Grouping = grouping },
            Axes())).ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = Paint(plan);
        List<IrFillPathOp> polygons = Polygons(plan);
        polygons.Select(static op => op.Rgba).ShouldBe([Accent1, Accent2]);

        // A band: its top from left to right, then its foot from right to left.
        double[] lower = Heights(ops, polygons[0]);
        double[] upper = Heights(ops, polygons[1]);
        lower.Length.ShouldBe(6);
        lower[3..].ShouldBe([0.0, 0.0, 0.0], 1e-6);
        upper[3..].ShouldBe([lower[2], lower[1], lower[0]], 1e-6);
        upper[2].ShouldBe(highest, 1e-6);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Stacked).ShouldBe(FeatureStatus.Rendered);
        report.Features.ShouldNotContain(
            static entry => entry.Id == Features.F_CHT_Area,
            "§12 gives a stacked area plot the stacked row and not the area one");
    }

    /// <summary>
    /// What a stacked line runs through without a point of its own no byte of the file pays for, so very many series
    /// of one point beside one of very many cost no more than a million vertices, and the report says so.
    /// </summary>
    [Fact]
    public void Very_many_stacked_series_are_not_multiplied_by_very_many_categories()
    {
        const int Many = 3000;
        ChartSeries wide = Line(0, "wide", [.. Enumerable.Repeat<double?>(1.0, Many)], NoMarker());
        ChartPlot plot = LinePlot([wide, .. Enumerable.Range(1, Many).Select(static at => Line(at, "one", [1.0], NoMarker()))]) with
        {
            Grouping = Grouping.Stacked,
        };

        long before = GC.GetAllocatedBytesForCurrentThread();
        Plan(Chart(plot, Axes())).ShouldNotBeNull();
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(2_000_000_000L);
        Status(Report(), Features.F_CHT_Stacked).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>Shares under zero alone end their axis at the whole below it, and not a step past it.</summary>
    [Fact]
    public void Shares_below_zero_end_at_the_whole()
    {
        ChartPlot plot = ColumnPlot() with
        {
            Grouping = Grouping.PercentStacked,
            Overlap = 100,
            Series = [Series(0, "one", [-10.0, -20.0]), Series(1, "two", [-30.0, -20.0])],
        };

        string[] labels = ValueLabelsOf(Paint(Chart(plot, Axes())));

        (labels[0], labels[^1]).ShouldBe(("-100%", "0%"));
    }

    /// <summary>
    /// A line of plain numbers on the axis of stacked shares is on it with its own values: the axis goes as far as they do,
    /// and does not end at the whole. So it does where the line has a pair of axes of its own whose value axis is deleted.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shares_beside_plain_numbers_do_not_end_the_axis_at_the_whole(bool secondPair)
    {
        ChartPlot bars = ColumnPlot() with { Grouping = Grouping.PercentStacked, Overlap = 100 };
        ChartPlot line = LinePlot(Line(2, "line", [3.0, 8.0, 5.0], NoMarker()));
        ChartSpace chart = secondPair
            ? TwoPairs(bars, line, [SecondAxes()[0], SecondAxes()[1] with { Deleted = true }])
            : Chart(bars, Axes()) with { PlotArea = new PlotArea(Layout: null, [bars, line], Axes(), Fill: null, Line: null) };

        IReadOnlyList<IrOp> ops = Paint(chart);

        Heights(ops, Polylines(ops, Accent3).ShouldHaveSingleItem()).ShouldBe([3.0, 8.0, 5.0], 1e-6);
        Number(ValueLabelsOf(ops)[^1]).ShouldBe(9.0);
    }

    // --------------------------------------------------------------- reading ---

    /// <summary>The value axis's labels, from its low end up: every text that reads as a number.</summary>
    private static string[] ValueLabelsOf(IReadOnlyList<IrOp> ops) =>
        [.. ops.OfType<IrTextOp>().Where(static op => Number(op.Unicode) is not null).OrderByDescending(static op => op.YBaselinePt).Select(static op => op.Unicode)];

    private static double? Number(string text)
    {
        bool share = text.EndsWith('%');
        return double.TryParse(share ? text[..^1] : text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            ? share ? number / 100.0 : number
            : null;
    }

    /// <summary>What value a height on the page stands for, on the one upright value axis a chart has.</summary>
    private static double ValueAt(IReadOnlyList<IrOp> ops, double y)
    {
        double[] ticks = [.. ValueLabelsOf(ops).Select(static text => Number(text)!.Value)];
        IrRect plot = PlotRect(ops);
        return Math.Round(ticks[0] + ((plot.Y + plot.H - y) / plot.H * (ticks[^1] - ticks[0])), 9);
    }

    /// <summary>The low and the high end of some bars, as values.</summary>
    private static (double Low, double High)[] Ends(IReadOnlyList<IrOp> ops, IrRect[] bars) =>
        [.. bars.Select(bar => (ValueAt(ops, bar.Y + bar.H) + 0.0, ValueAt(ops, bar.Y) + 0.0))];

    /// <summary>The values of a path's vertices.</summary>
    private static double[] Heights(IReadOnlyList<IrOp> ops, IrStrokePathOp line) => Heights(ops, line.Path);

    private static double[] Heights(IReadOnlyList<IrOp> ops, IrFillPathOp area) => Heights(ops, area.Path);

    private static double[] Heights(IReadOnlyList<IrOp> ops, IReadOnlyList<IrPathSeg> path) =>
        [.. path.Where(static seg => seg.Args.Length > 0).Select(seg => ValueAt(ops, seg.Args[^1]))];

    private static IrRect[] Rects(IReadOnlyList<IrOp> ops, uint rgba) =>
        [.. ops.OfType<IrFillRectOp>().Where(op => op.Rgba == rgba).Select(static op => op.Rect)];

    /// <summary>A series whose cached values carry a number format.</summary>
    private static ChartSeries Coded(ChartSeries series, string code) => series with { Values = series.Values! with { FormatCode = code } };
}
