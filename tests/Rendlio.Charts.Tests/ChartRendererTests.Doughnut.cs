using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.7 on hand-built charts: a doughnut's hole and its rings, what is pulled out of it, its names and its labels,
/// and the pies that share its circle.
/// </summary>
/// <remarks>
/// The chart is 360 × 240 pt at (10, 20), so its centre is (190, 140) and the circle of a chart without a title, a legend
/// and labels has a radius of 109 pt. With labels the room of §4.8 makes it 94.
/// </remarks>
public sealed partial class ChartRendererTests
{
    private const double RoundX = 190.0;
    private const double RoundY = 140.0;
    private const double RoundRadius = 109.0;
    private const double RoundRadiusWithLabels = 94.0;

    /// <summary>
    /// The hole is a percentage of the radius; without the element there is none, and more than 90 is taken as 90.
    /// </summary>
    [Theory]
    [InlineData(50, 0.5)]
    [InlineData(25, 0.25)]
    [InlineData(90, 0.9)]
    [InlineData(100, 0.9)]
    [InlineData(0, 0.0)]
    [InlineData(-10, 0.0)]
    [InlineData(null, 0.0)]
    public void A_doughnuts_hole_is_a_part_of_its_radius(int? stated, double part)
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Doughnut(stated, PieSeries(0, "share", [50.0, 25.0, 25.0]))));

        IrFillPathOp[] sectors = [.. ops.OfType<IrFillPathOp>()];
        sectors.Length.ShouldBe(3);
        foreach (IrFillPathOp sector in sectors)
        {
            (double inner, double outer) = BandOf(sector);
            inner.ShouldBe(part * RoundRadius, 0.001);
            outer.ShouldBe(RoundRadius, 0.001);
        }

        sectors.Select(static sector => sector.Rgba).ShouldBe([Accent1, Accent2, Accent3]);
        sectors.Select(static sector => Math.Round(StartOf(sector), 6)).ShouldBe([0.0, 180.0, 270.0]);
        Status(Report(), Features.F_CHT_Doughnut).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// Every series is a ring, the first the innermost, all of one width; one with nothing in it keeps its place, and each
    /// ring begins the cycle of colours anew.
    /// </summary>
    [Fact]
    public void A_doughnuts_series_are_rings_of_one_width_from_the_hole_outwards()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Doughnut(
            40,
            PieSeries(0, "inner", [50.0, 50.0]),
            PieSeries(1, "nothing", [0.0, 0.0]),
            PieSeries(2, "outer", [25.0, 75.0]))));

        IrFillPathOp[] sectors = [.. ops.OfType<IrFillPathOp>()];
        double hole = 0.4 * RoundRadius;
        double ring = (RoundRadius - hole) / 3.0;
        sectors.Select(static sector => sector.Rgba).ShouldBe([Accent1, Accent2, Accent1, Accent2]);
        sectors.Select(static sector => Math.Round(StartOf(sector), 6)).ShouldBe([0.0, 180.0, 0.0, 90.0]);
        foreach ((IrFillPathOp sector, double from) in sectors.Zip([hole, hole, hole + (2.0 * ring), hole + (2.0 * ring)]))
        {
            (double inner, double outer) = BandOf(sector);
            inner.ShouldBe(from, 0.001);
            outer.ShouldBe(from + ring, 0.001);
        }
    }

    /// <summary>A ring of one slice is two circles with no edge between them, the inner one the other way round.</summary>
    [Fact]
    public void A_ring_of_one_slice_is_two_circles()
    {
        ChartSeries series = PieSeries(0, "share", [0.0, 7.0]) with { Line = RedLine(1.0) };

        IReadOnlyList<IrOp> ops = Paint(Chart(Doughnut(50, series)));

        IReadOnlyList<IrPathSeg> fill = ops.OfType<IrFillPathOp>().ShouldHaveSingleItem().Path;
        string.Concat(fill.Select(static segment => segment.Cmd)).ShouldBe("MCCCCZMCCCCZ");
        Corners(RedStrokes(ops).ShouldHaveSingleItem().Path).ShouldBe(Corners(fill));
        Turn(fill, 0).ShouldBe(1);
        Turn(fill, 6).ShouldBe(-1);

        // Whether a circle goes with the clock: from its first point to the end of its first quarter.
        static int Turn(IReadOnlyList<IrPathSeg> path, int at)
        {
            (double x, double y) = (path[at].Args[0] - RoundX, path[at].Args[1] - RoundY);
            (double toX, double toY) = (path[at + 1].Args[4] - RoundX, path[at + 1].Args[5] - RoundY);
            return Math.Sign((x * toY) - (y * toX));
        }
    }

    /// <summary>
    /// What an inner series says of pulling slices out changes nothing; the last one's moves its slices, and where the whole
    /// series says it, the radius gives way.
    /// </summary>
    [Theory]
    [InlineData(50, null, RoundRadius, 0.0)]
    [InlineData(50, 25, RoundRadius / 1.25, RoundRadius / 5.0)]
    [InlineData(null, 25, RoundRadius / 1.25, RoundRadius / 5.0)]
    public void Only_a_doughnuts_outermost_ring_is_pulled_out(int? inside, int? outside, double radius, double moved)
    {
        ChartSeries within = PieSeries(0, "inner", [50.0, 50.0]) with
        {
            Explosion = inside,
            Points = [new DataPoint(1, null, null, null, 80)],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(Doughnut(50, within, PieSeries(1, "outer", [50.0, 50.0]) with { Explosion = outside })));

        IrFillPathOp[] sectors = [.. ops.OfType<IrFillPathOp>()];
        sectors.Length.ShouldBe(4);
        double ring = radius / 4.0;
        foreach (IrFillPathOp sector in sectors[..2])
        {
            (double inner, double outer) = BandOf(sector);
            inner.ShouldBe(radius / 2.0, 0.001);
            outer.ShouldBe((radius / 2.0) + ring, 0.001);
        }

        // The right half starts on top, and is moved to the right.
        sectors[2].Path[0].Args.ShouldBe([RoundX + moved, RoundY - radius], 0.001);
        sectors[3].Path[0].Args.ShouldBe([RoundX - moved, RoundY + radius], 0.001);
    }

    /// <summary>One slice of the outermost ring is pulled out without the circle giving way.</summary>
    [Fact]
    public void One_slice_of_a_doughnut_is_pulled_out_alone()
    {
        ChartSeries series = PieSeries(0, "share", [50.0, 50.0]) with { Points = [new DataPoint(0, null, null, null, 20)] };

        IReadOnlyList<IrOp> ops = Paint(Chart(Doughnut(50, series)));

        IrFillPathOp[] sectors = [.. ops.OfType<IrFillPathOp>()];
        sectors[0].Path[0].Args.ShouldBe([RoundX + (0.2 * RoundRadius), RoundY - RoundRadius], 0.001);
        sectors[1].Path[0].Args.ShouldBe([RoundX, RoundY + RoundRadius], 0.001);
    }

    /// <summary>
    /// A label stands in the middle of its ring, and the room a pie's would take is kept; the line to one that was moved
    /// away starts there too. A place is nothing a doughnut's label can state: Excel does not open the workbook.
    /// </summary>
    [Theory]
    [InlineData(null, 0.0)]
    [InlineData(null, 0.1)]
    [InlineData("outEnd", 0.0)]
    public void A_doughnuts_labels_stand_in_the_middle_of_their_ring(string? place, double moved)
    {
        DataLabels own = Values with { Position = place, Layout = new ManualLayout(null, moved, 0.0, null, null, null, null, null, null) };
        ChartSeries outer = PieSeries(1, "outer", [30.0, 30.0]) with
        {
            Labels = Values with { Position = place, ShowLeaderLines = true, Points = moved > 0.0 ? [new PointLabel(0, own)] : [] },
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(Doughnut(50, PieSeries(0, "inner", [20.0, 20.0]) with { Labels = Values }, outer)));

        BandOf(ops.OfType<IrFillPathOp>().First()).Inner.ShouldBe(RoundRadiusWithLabels / 2.0, 0.001);
        double first = RoundRadiusWithLabels * 0.625;
        double second = RoundRadiusWithLabels * 0.875;
        IrTextOp[] labels = [.. ops.OfType<IrTextOp>()];
        labels.Select(static label => label.Unicode).ShouldBe(["20.00", "20.00", "30.00", "30.00"]);
        labels.ShouldAllBe(static label => Math.Abs(label.YBaselinePt - RoundY - LabelBaseline) < 0.001);
        double[] middles = [.. labels.Select(static label => label.XPt + (Advance(label) / 2.0))];
        middles.ShouldBe([RoundX + first, RoundX - first, RoundX + second + (moved * 360.0), RoundX - second], 0.001);

        IrStrokePathOp[] leaders = [.. ops.OfType<IrStrokePathOp>().Where(static op => op.Path.Count == 3)];
        leaders.Length.ShouldBe(moved > 0.0 ? 1 : 0);
        leaders.ShouldAllBe(leader => Math.Abs(leader.Path[0].Args[0] - RoundX - second) < 0.001);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(place is null ? FeatureStatus.Rendered : FeatureStatus.Approximated);
    }

    /// <summary>
    /// The legend lists what the first ring calls its points, in their look; a doughnut whose colours do not vary has one
    /// for each ring, and the legend lists the rings.
    /// </summary>
    [Fact]
    public void A_doughnuts_legend_lists_its_points_or_its_rings()
    {
        ChartSeries[] rings = [PieSeries(0, "inner", [50.0, 50.0]), PieSeries(1, "outer", [10.0, 20.0, 30.0]) with { Categories = Texts("x", "y", "z") }];
        ChartPlot plot = Doughnut(50, rings);

        IReadOnlyList<IrOp> points = Paint(Chart(plot) with { Legend = RightLegend() });

        // Three points, and the first ring has names for two of them.
        points.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["cat0", "cat1"]);
        points.OfType<IrFillRectOp>().Skip(1).Select(static op => op.Rgba).ShouldBe([Accent1, Accent2, Accent3]);
        points.OfType<IrFillPathOp>().Select(static op => op.Rgba).ShouldBe([Accent1, Accent2, Accent1, Accent2, Accent3]);

        using var one = new ChartRendererTests();
        IReadOnlyList<IrOp> series = one.Paint(Chart(plot with { VaryColors = false }) with { Legend = RightLegend() });
        series.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["inner", "outer"]);
        series.OfType<IrFillRectOp>().Skip(1).Select(static op => op.Rgba).ShouldBe([Accent1, Accent2]);
        series.OfType<IrFillPathOp>().Select(static op => op.Rgba).ShouldBe([Accent1, Accent1, Accent2, Accent2, Accent2]);
    }

    /// <summary>The entry of a ring that is filled with a gradient shows the gradient, as its points do (§7.1).</summary>
    [Fact]
    public void A_rings_entry_has_its_gradient()
    {
        ChartPlot plot = Doughnut(50, PieSeries(0, "inner", [50.0, 50.0]) with { Fill = Banded(Down, RedGoldBlue) }, PieSeries(1, "outer", [50.0, 50.0]));

        IReadOnlyList<IrOp> ops = Paint(Chart(plot with { VaryColors = false }) with { Legend = RightLegend() });

        IrRect plain = Rects(ops, Accent2).ShouldHaveSingleItem();
        IrRect[] bands = [.. ops.OfType<IrFillRectOp>().Select(static op => op.Rect).Where(rect => rect.X >= plain.X - 0.01 && rect.Y < plain.Y - 0.01 && rect.W <= plain.W + 0.01)];
        bands.Length.ShouldBeGreaterThan(2);
        bands.Min(static rect => rect.X).ShouldBe(plain.X, 0.01);
        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>
    /// A gauge: a doughnut of which a part is hidden, and a pie over it for the needle. Both stand on one centre with the
    /// room for labels kept, each with its own start, and the legend lists the series.
    /// </summary>
    [Fact]
    public void Doughnuts_and_pies_of_one_chart_share_their_circle()
    {
        ChartSeries dial = PieSeries(0, "dial", [25.0, 25.0, 50.0]) with { Points = [new DataPoint(2, Hidden, null, null, null)] };
        ChartPlot needle = PiePlot(PieSeries(1, "needle", [2.0, 198.0]) with
        {
            Points = [new DataPoint(1, Hidden, null, null, null)],
        });

        IReadOnlyList<IrOp> ops = Paint(Combo([], Doughnut(50, dial) with { FirstSliceAng = 270 }, needle with { FirstSliceAng = 44 }) with { Legend = RightLegend() });

        IrFillPathOp[] sectors = [.. ops.OfType<IrFillPathOp>()];
        sectors.Select(static sector => Math.Round(StartOf(sector), 6)).ShouldBe([270.0, 0.0, 44.0]);
        sectors[2].Path[0].Args.Length.ShouldBe(2);
        double[] centre = sectors[2].Path[0].Args;
        double radius = Distance(sectors[2].Path[1].Args, centre);
        Distance(sectors[0].Path[0].Args, centre).ShouldBe(radius, 0.001);
        Distance(sectors[0].Path.Single(static segment => segment.Cmd == 'L').Args, centre).ShouldBe(radius / 2.0, 0.001);
        ops.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["dial", "needle"]);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Doughnut).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_Pie).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.ChartTypeNotSupported);

        // Without a legend beside it the circle is as large as one with labels.
        using var alone = new ChartRendererTests();
        BandOf(alone.Paint(Combo([], Doughnut(50, dial), needle)).OfType<IrFillPathOp>().First()).Outer.ShouldBe(RoundRadiusWithLabels, 0.001);
    }

    /// <summary>What is behind a doughnut or a pie is the square round its circle, not the width of the chart.</summary>
    [Theory]
    [InlineData(false, RoundRadius)]
    [InlineData(true, RoundRadiusWithLabels)]
    public void The_plot_area_of_a_doughnut_is_the_square_round_it(bool labelled, double half)
    {
        foreach (ChartPlot plot in (ChartPlot[])[PiePlot(PieSeries(0, "share", [1.0, 2.0])), Doughnut(50, PieSeries(0, "share", [1.0, 2.0]))])
        {
            using var one = new ChartRendererTests();
            ChartSpace chart = Chart(plot with { Labels = labelled ? Values : null });

            IReadOnlyList<IrOp> ops = one.Paint(chart with { PlotArea = chart.PlotArea with { Fill = Solid(Red), Line = RedLine(2.0) } });

            IrRect back = Rects(ops, Red.Value).ShouldHaveSingleItem();
            new[] { back.X, back.Y, back.W, back.H }.ShouldBe([RoundX - half, RoundY - half, 2.0 * half, 2.0 * half], 0.001);
            RedStrokes(ops).ShouldHaveSingleItem().Path[0].Args.ShouldBe([RoundX - half, RoundY - half], 0.001);
        }
    }

    /// <summary>A doughnut with nothing in it says so, and its title and legend are drawn.</summary>
    [Fact]
    public void A_doughnut_with_nothing_to_draw_is_named_in_the_report()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Doughnut(50, PieSeries(0, "share", [0.0, 0.0]))) with { Legend = RightLegend() });

        ops.OfType<IrFillPathOp>().ShouldBeEmpty();
        Text(ops, "cat1").ShouldNotBeNull();
        Status(Report(), Features.F_CHT_Doughnut).ShouldBe(FeatureStatus.Approximated);
    }

    private static FillStyle Hidden => new FillStyle(FillKind.None, null, null, false, false);

    private static ChartPlot Doughnut(int? hole, params ChartSeries[] rings) => PiePlot(rings) with { Element = "doughnutChart", HoleSize = hole };

    private static double Distance(double[] from, double[] to) => Math.Sqrt(Math.Pow(to[0] - from[0], 2) + Math.Pow(to[1] - from[1], 2));

    /// <summary>How far a sector's inner and outer arc are from the middle of the chart; a wedge's inner one is its point.</summary>
    private static (double Inner, double Outer) BandOf(IrFillPathOp sector)
    {
        double[] centre = [RoundX, RoundY];
        double first = Distance(sector.Path[0].Args, centre);
        double second = Distance(sector.Path.First(static segment => segment.Cmd == 'L').Args, centre);
        return (Math.Min(first, second), Math.Max(first, second));
    }

    /// <summary>Where a sector or a wedge begins, in degrees clockwise from the top, on a chart without a legend beside it.</summary>
    private static double StartOf(IrFillPathOp sector)
    {
        bool wedge = sector.Path[1].Cmd == 'L';
        double[] start = sector.Path[wedge ? 1 : 0].Args;
        double[] end = sector.Path[wedge ? 0 : sector.Path.Count - 2].Args[^2..];

        // The edge from the inner arc's end to the outer one's start runs through the centre, whatever that is.
        double degrees = Math.Atan2(start[0] - end[0], end[1] - start[1]) * 180.0 / Math.PI;
        return degrees < -1e-6 ? degrees + 360.0 : Math.Abs(degrees);
    }
}
