using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The doughnuts, radars and stock charts of three workbooks Excel saved, read back off the pages of a conversion: what
/// each fixture's README measured on Excel's own export is where the engine puts it.
/// </summary>
/// <remarks>
/// One chart stands on each sheet and prints on a page of its own. The README's numbers are in the coordinates of that
/// export; what is compared here is what does not depend on the face the names are set in — angles, shares of the radius,
/// values on the scale, colours, widths.
/// </remarks>
public sealed class ChartFamilyFixtureTests
{
    private const string Doughnuts = "CHT/doughnut-ofpie";
    private const string Radars = "CHT/radar";
    private const string Stocks = "CHT/stock";

    /// <summary>The three workbooks.</summary>
    internal static IReadOnlyList<string> Workbooks => [Doughnuts, Radars, Stocks];

    /// <summary>
    /// <c>CHT/doughnut-ofpie</c>: the hole is the stated part of the radius, the first series is the inner ring, and the
    /// first slice begins where the file says.
    /// </summary>
    [Theory]
    [InlineData(0, 0.50, new[] { 0.0, 126.0, 216.0, 295.2 })]
    [InlineData(2, 0.50, new[] { 90.0, 216.0, 306.0, 25.2 })]
    [InlineData(3, 0.25, new[] { 0.0, 126.0, 216.0, 295.2 })]
    public void A_doughnut_has_the_hole_and_the_sweeps_Excel_draws(int page, double hole, double[] starts)
    {
        Sector[] sectors = Sectors(ChartConversionRun.Cached(Doughnuts).Page(page));

        sectors.Length.ShouldBe(4);
        sectors.Select(static sector => sector.Start).ToArray().ShouldBe(starts, 0.01);
        sectors.ShouldAllBe(sector => Math.Abs((sector.Inner / sector.Outer) - hole) < 1e-4);
        sectors.Select(static sector => Math.Round(sector.Outer, 3)).Distinct().Count().ShouldBe(1);
    }

    /// <summary>The two rings are of one width; the inner one has the first series' sweeps, the outer one the second's.</summary>
    [Fact]
    public void The_first_series_of_a_doughnut_is_its_inner_ring()
    {
        Sector[] sectors = Sectors(ChartConversionRun.Cached(Doughnuts).Page(1));

        sectors.Select(static sector => sector.Start).ToArray().ShouldBe([0.0, 126.0, 216.0, 295.2, 0.0, 36.0, 180.0, 288.0], 0.01);
        double radius = sectors.Max(static sector => sector.Outer);
        sectors[..4].ShouldAllBe(sector => Math.Abs(sector.Inner - (0.5 * radius)) < 0.001 && Math.Abs(sector.Outer - (0.75 * radius)) < 0.001);
        sectors[4..].ShouldAllBe(sector => Math.Abs(sector.Inner - (0.75 * radius)) < 0.001 && Math.Abs(sector.Outer - radius) < 0.001);
    }

    /// <summary>
    /// <c>CHT/radar</c>: six spokes of one length, a hexagon for each ten of a scale of fifty, and the series through the
    /// points of the README's table.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_radar_stands_on_six_spokes_with_a_hexagon_for_every_ten(int page)
    {
        IReadOnlyList<IrOp> ops = ChartConversionRun.Cached(Radars).Page(page);
        IrLineOp[] spokes = [.. ops.OfType<IrLineOp>()
            .GroupBy(static line => (line.X1, line.Y1))
            .Where(static lines => lines.Count() == 6)
            .ShouldHaveSingleItem("six lines from one place")];
        (double x, double y) = (spokes[0].X1, spokes[0].Y1);
        double radius = y - spokes[0].Y2;
        radius.ShouldBe(89.0, 1.5, "what the README measured");

        double[][] rings = [.. ops.OfType<IrStrokePathOp>()
            .Where(static op => op.Path.Count == 7 && op.Path[^1].Cmd == 'Z')
            .Select(ring => ring.Path.Take(6).Select((corner, at) => Out(corner.Args, at)).ToArray())
            .Where(static ring => ring.All(static part => part <= 1.0001))
            .Take(5)];
        rings.Length.ShouldBe(5);
        for (int ring = 0; ring < rings.Length; ring++)
        {
            rings[ring].ShouldAllBe(part => Math.Abs(part - ((ring + 1) / 5.0)) < 1e-4);
        }

        // The closed line, or the polygon of the filled one: a path of six corners that is no ring.
        double[] values = [30.0, 45.0, 20.0, 50.0, 35.0, 25.0];
        IReadOnlyList<IrPathSeg> series = page == 2
            ? ops.OfType<IrFillPathOp>().ShouldHaveSingleItem().Path
            : ops.OfType<IrStrokePathOp>().Where(static op => op.Path.Count == 7 && op.Path[^1].Cmd == 'L').ShouldHaveSingleItem().Path;
        for (int at = 0; at < 6; at++)
        {
            Out(series[at].Args, at).ShouldBe(values[at] / 50.0, 1e-4);
        }

        // How far out a place is, in radii, and that it is on its category's spoke.
        double Out(double[] place, int category)
        {
            (double right, double up) = (place[0] - x, y - place[1]);
            double angle = category * Math.PI / 3.0;
            double reach = (right * Math.Sin(angle)) + (up * Math.Cos(angle));
            Math.Abs((right * Math.Cos(angle)) - (up * Math.Sin(angle))).ShouldBeLessThan(0.01, $"category {category}");
            return reach / radius;
        }
    }

    /// <summary><c>CHT/stock</c>, high, low and close: a line from the high to the low of each day, and the close's small bar right of it.</summary>
    [Fact]
    public void A_high_low_close_chart_has_a_line_a_day_and_the_close_beside_it()
    {
        IReadOnlyList<IrOp> ops = ChartConversionRun.Cached(Stocks).Page(0);

        (double Low, double High)[] days = [.. Days(ops).Select(static day => (day.Low, day.High))];
        days.ShouldBe([(22.0, 30.0), (25.0, 34.0), (24.0, 31.0), (28.0, 36.0), (26.0, 33.0)]);

        IrFillPathOp[] closes = [.. ops.OfType<IrFillPathOp>()];
        closes.Length.ShouldBe(6, "one a day, and the legend's");
        IrLineOp[] lines = [.. Days(ops).Select(static day => day.Line)];
        for (int at = 0; at < lines.Length; at++)
        {
            closes[at].Path.Where(static corner => corner.Args.Length > 0).Min(static corner => corner.Args[0]).ShouldBe(lines[at].X1, 0.001);
        }
    }

    /// <summary>
    /// Open, high, low and close: a light bar on a day that closed higher than it opened and a dark one on any other, each
    /// with a black edge and two fifths of its slot wide.
    /// </summary>
    [Fact]
    public void An_open_high_low_close_chart_has_light_and_dark_bars()
    {
        IReadOnlyList<IrOp> ops = ChartConversionRun.Cached(Stocks).Page(1);
        IrLineOp[] lines = [.. Days(ops).Select(static day => day.Line)];
        lines.Length.ShouldBe(5);
        double slot = lines[1].X1 - lines[0].X1;

        IrFillRectOp[] bars = [.. ops.OfType<IrFillRectOp>().Where(op => Math.Abs(op.Rect.W - (slot / 2.5)) < 0.001).OrderBy(static op => op.Rect.X)];

        bars.Select(static bar => bar.Rgba >> 24).ShouldBe([249u, 63u, 249u, 63u, 249u]);
        (double, double)[] ends = [.. bars.Select(bar => (Value(ops, bar.Rect.Y + bar.Rect.H), Value(ops, bar.Rect.Y)))];
        ends.ShouldBe([(24.0, 27.0), (26.0, 31.0), (25.0, 30.0), (29.0, 34.0), (27.0, 32.0)]);
        ops.OfType<IrStrokePathOp>().Count(static op => op.Path.Count == 5 && op.Rgba == Rgba.Black.Value && op.WidthPt == 1.0).ShouldBe(5);
    }

    /// <summary>With a volume: five columns on the left scale, and the quotations on a scale of their own on the right.</summary>
    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 5)]
    public void A_stock_chart_with_a_volume_has_its_columns_and_a_second_scale(int page, int upDown)
    {
        IReadOnlyList<IrOp> ops = ChartConversionRun.Cached(Stocks).Page(page);

        // What is narrower than the plot and is no key of the legend.
        var bars = ops.OfType<IrFillRectOp>().Where(static op => op.Rect.W is > 6.0 and < 60.0)
            .GroupBy(static op => op.Rgba)
            .ToDictionary(static color => color.Key, static color => color.Count());
        bars.Where(static color => color.Key >> 24 is not (249 or 63)).ShouldHaveSingleItem("the volume").Value.ShouldBe(5);
        bars.Where(static color => color.Key >> 24 is 249 or 63).Sum(static color => color.Value).ShouldBe(upDown);

        string[] numbers = [.. ops.OfType<IrTextOp>().Select(static op => op.Unicode)];
        numbers.ShouldContain("2000");
        numbers.ShouldContain("40");
        ops.OfType<IrLineOp>().Count(static line => line.X1 == line.X2 && line.Y2 > line.Y1 + 20.0 && line.Y2 < line.Y1 + 60.0).ShouldBe(5, "high to low");
    }

    /// <summary>One slice of a doughnut, about the centre its own edges meet in.</summary>
    private sealed record Sector(double Inner, double Outer, double Start);

    private static Sector[] Sectors(IReadOnlyList<IrOp> ops)
    {
        IReadOnlyList<IrPathSeg>[] paths = [.. ops.OfType<IrFillPathOp>().Select(static op => op.Path)];
        (double[] outer, double[] inner)[] edges = [.. paths.Select(static path => (path[0].Args, path[^2].Args[^2..]))];

        // Two edges of two slices cross in the middle of the ring.
        (double[] a, double[] b) = edges[0];
        (double[] c, double[] d) = edges[1];
        double across = ((a[0] - b[0]) * (c[1] - d[1])) - ((a[1] - b[1]) * (c[0] - d[0]));
        double along = (((a[0] - c[0]) * (c[1] - d[1])) - ((a[1] - c[1]) * (c[0] - d[0]))) / across;
        (double x, double y) = (a[0] + (along * (b[0] - a[0])), a[1] + (along * (b[1] - a[1])));
        return
        [
            .. edges.Select(edge =>
            {
                double degrees = Math.Atan2(edge.outer[0] - x, y - edge.outer[1]) * 180.0 / Math.PI;
                return new Sector(Far(edge.inner), Far(edge.outer), degrees < -1e-6 ? degrees + 360.0 : Math.Abs(degrees));
            }),
        ];

        double Far(double[] place) => Math.Sqrt(Math.Pow(place[0] - x, 2) + Math.Pow(place[1] - y, 2));
    }

    /// <summary>The upright lines between a high and a low, as values of a scale of 0 to 40, from the left.</summary>
    private static (double Low, double High, IrLineOp Line)[] Days(IReadOnlyList<IrOp> ops)
    {
        IrLineOp[] grid = Grid(ops);
        return
        [
            .. ops.OfType<IrLineOp>()
                .Where(line => line.X1 == line.X2 && line.X1 > grid[0].X1 + 1.0 && line.Y2 - line.Y1 > 10.0 && line.Y2 <= grid[0].Y1)
                .Select(line => (Value(ops, line.Y2), Value(ops, line.Y1), line)),
        ];
    }

    /// <summary>The value at a height, by the gridlines of a scale of 0 to 40.</summary>
    private static double Value(IReadOnlyList<IrOp> ops, double y)
    {
        IrLineOp[] grid = Grid(ops);
        return Math.Round((grid[0].Y1 - y) / (grid[0].Y1 - grid[^1].Y1) * 40.0, 4);
    }

    /// <summary>The level lines across the plot, from the bottom up.</summary>
    private static IrLineOp[] Grid(IReadOnlyList<IrOp> ops)
    {
        IrLineOp[] level = [.. ops.OfType<IrLineOp>().Where(static line => line.Y1 == line.Y2 && line.X2 - line.X1 > 100.0)];
        return [.. level.OrderByDescending(static line => line.Y1)];
    }
}
