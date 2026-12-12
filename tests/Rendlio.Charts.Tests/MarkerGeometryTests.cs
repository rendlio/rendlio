using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §8 through <see cref="MarkerGeometry"/>: the vocabulary, the <c>auto</c> cycle, and each
/// symbol's construction measured off the path it emits.
/// </summary>
/// <remarks>
/// The expected numbers are §8's own, transcribed rather than read from <c>ChartDefaults</c> — an
/// assertion that takes its expectation from the constant it is pinning passes whatever the
/// constant becomes.
/// </remarks>
public sealed class MarkerGeometryTests
{
    private const double Size = 5.0;
    private const double Cx = 100.0;
    private const double Cy = 50.0;

    private static readonly MarkerPaint Plain = new(Rgba.FromRgb(0x44, 0x72, 0xC4), null, 0.75);

    /// <summary>§8's vocabulary, every name it lists.</summary>
    /// <remarks>The symbol is named rather than passed: the enum is internal and the theory is public.</remarks>
    [Theory]
    [InlineData("none", nameof(MarkerSymbol.None))]
    [InlineData("circle", nameof(MarkerSymbol.Circle))]
    [InlineData("square", nameof(MarkerSymbol.Square))]
    [InlineData("diamond", nameof(MarkerSymbol.Diamond))]
    [InlineData("triangle", nameof(MarkerSymbol.Triangle))]
    [InlineData("x", nameof(MarkerSymbol.X))]
    [InlineData("plus", nameof(MarkerSymbol.Plus))]
    [InlineData("dash", nameof(MarkerSymbol.Dash))]
    [InlineData("dot", nameof(MarkerSymbol.Dot))]
    [InlineData("star", nameof(MarkerSymbol.Star))]
    public void Every_name_section_8_lists_resolves_to_its_own_symbol(string token, string expected)
    {
        (MarkerSymbol symbol, bool unknown) = MarkerGeometry.Resolve(token, 3);
        symbol.ShouldBe(Enum.Parse<MarkerSymbol>(expected));
        unknown.ShouldBeFalse();
    }

    /// <summary>
    /// §8: <c>auto</c> and an absent <c>c:symbol</c> take the measured cycle, period 8.
    /// </summary>
    [Fact]
    public void Auto_and_an_absent_symbol_take_the_measured_cycle_by_series_index()
    {
        MarkerSymbol[] measured =
        [
            MarkerSymbol.Diamond,
            MarkerSymbol.Square,
            MarkerSymbol.Triangle,
            MarkerSymbol.X,
            MarkerSymbol.Star,
            MarkerSymbol.Circle,
            MarkerSymbol.Plus,
            MarkerSymbol.Dot,
        ];

        for (int index = 0; index < 20; index++)
        {
            MarkerGeometry.Resolve("auto", index).ShouldBe((measured[index % 8], false), $"auto, series {index}");
            MarkerGeometry.Resolve(null, index).ShouldBe((measured[index % 8], false), $"absent, series {index}");
        }
    }

    /// <summary>§8's unknown arm: a circle, flagged for W4014 — <c>picture</c> included.</summary>
    [Theory]
    [InlineData("picture")]
    [InlineData("hexagon")]
    [InlineData("")]
    [InlineData("Circle")]
    public void A_name_section_8_does_not_list_is_a_circle_and_flagged(string token) =>
        MarkerGeometry.Resolve(token, 0).ShouldBe((MarkerSymbol.Circle, true));

    /// <summary>The extent is the size on both axes — measured 5.04 × 5.04 at size 5 (record §5).</summary>
    [Theory]
    [InlineData("circle")]
    [InlineData("square")]
    [InlineData("diamond")]
    [InlineData("x")]
    [InlineData("star")]
    public void A_symbols_bounding_box_is_the_size_and_is_centred_on_the_point(string token)
    {
        MarkerSymbol symbol = MarkerGeometry.Resolve(token, 0).Symbol;
        (double left, double top, double right, double bottom) = Box(MarkerGeometry.Path(symbol, Cx, Cy, Size));

        (right - left).ShouldBe(Size, 1e-12);
        (bottom - top).ShouldBe(Size, 1e-12);
        ((left + right) / 2.0).ShouldBe(Cx, 1e-12);
        ((top + bottom) / 2.0).ShouldBe(Cy, 1e-12);
    }

    /// <summary>§8's circle: four cubics, control points at <c>k = 0.5523</c> of the radius.</summary>
    [Fact]
    public void The_circle_is_four_cubics_at_k_0_5523()
    {
        IReadOnlyList<IrPathSeg> path = MarkerGeometry.Path(MarkerSymbol.Circle, Cx, Cy, Size);

        path.Select(static seg => seg.Cmd).ShouldBe(['M', 'C', 'C', 'C', 'C', 'Z']);
        path[0].Args.ShouldBe([Cx + 2.5, Cy]);

        // The first quadrant's first control point is k·r below the start along the tangent.
        path[1].Args[0].ShouldBe(Cx + 2.5, 1e-12);
        path[1].Args[1].ShouldBe(Cy + (0.5523 * 2.5), 1e-12);
        path[1].Args[4].ShouldBe(Cx, 1e-12);
        path[1].Args[5].ShouldBe(Cy + 2.5, 1e-12);
    }

    /// <summary>§8's plus: the two lines of the measured 0 × 5.04 and 5.04 × 0 boxes.</summary>
    [Fact]
    public void The_plus_is_a_horizontal_and_a_vertical_line_of_the_size()
    {
        IReadOnlyList<IrPathSeg> path = MarkerGeometry.Path(MarkerSymbol.Plus, Cx, Cy, Size);

        path.Select(static seg => seg.Cmd).ShouldBe(['M', 'L', 'M', 'L']);
        path[0].Args.ShouldBe([Cx - 2.5, Cy]);
        path[1].Args.ShouldBe([Cx + 2.5, Cy]);
        path[2].Args.ShouldBe([Cx, Cy - 2.5]);
        path[3].Args.ShouldBe([Cx, Cy + 2.5]);
    }

    /// <summary>§8's star: the x plus a vertical line — three arms, measured with one vertical.</summary>
    [Fact]
    public void The_star_is_the_x_plus_a_vertical_line()
    {
        IReadOnlyList<IrPathSeg> star = MarkerGeometry.Path(MarkerSymbol.Star, Cx, Cy, Size);
        IReadOnlyList<IrPathSeg> x = MarkerGeometry.Path(MarkerSymbol.X, Cx, Cy, Size);

        star.Take(4).Select(static seg => seg.Args).ShouldBe(x.Select(static seg => seg.Args));
        star[4].Args.ShouldBe([Cx, Cy - 2.5]);
        star[5].Args.ShouldBe([Cx, Cy + 2.5]);
    }

    /// <summary>§8's dash: a horizontal line 0.75 × the size.</summary>
    [Fact]
    public void The_dash_is_three_quarters_of_the_size_long()
    {
        (double left, double top, double right, double bottom) = Box(MarkerGeometry.Path(MarkerSymbol.Dash, Cx, Cy, Size));

        (right - left).ShouldBe(0.75 * Size, 1e-12);
        (bottom - top).ShouldBe(0.0);
    }

    /// <summary>§8's dot: a bar 0.5 × the size long and 0.19 × tall — measured 2.52 × 0.96 pt at 5.</summary>
    [Fact]
    public void The_dot_is_a_bar_half_the_size_long_and_nineteen_hundredths_tall()
    {
        (double left, double top, double right, double bottom) = Box(MarkerGeometry.Path(MarkerSymbol.Dot, Cx, Cy, Size));

        (right - left).ShouldBe(2.5, 1e-12);
        (bottom - top).ShouldBe(0.95, 1e-12);
        MarkerGeometry.IsFilled(MarkerSymbol.Dot).ShouldBeTrue("a filled bar");
    }

    /// <summary>
    /// §8's triangle as §8 states it: up, equilateral, side = size — so its height is size·√3/2, and
    /// its box is centred on the point (FS-05 OPEN-35).
    /// </summary>
    [Fact]
    public void The_triangle_is_equilateral_with_the_size_for_its_side()
    {
        IReadOnlyList<IrPathSeg> path = MarkerGeometry.Path(MarkerSymbol.Triangle, Cx, Cy, Size);
        (double left, double top, double right, double bottom) = Box(path);

        (right - left).ShouldBe(Size, 1e-12);
        (bottom - top).ShouldBe(Size * Math.Sqrt(3.0) / 2.0, 1e-12);
        ((top + bottom) / 2.0).ShouldBe(Cy, 1e-12);

        // Apex up: the first vertex is the topmost, on the centre line.
        path[0].Args.ShouldBe([Cx, top]);

        // Three equal sides.
        double Side(int a, int b) => Math.Sqrt(
            Math.Pow(path[a].Args[0] - path[b].Args[0], 2) + Math.Pow(path[a].Args[1] - path[b].Args[1], 2));
        Side(0, 1).ShouldBe(Size, 1e-12);
        Side(1, 2).ShouldBe(Size, 1e-12);
        Side(2, 0).ShouldBe(Size, 1e-12);
    }

    /// <summary>
    /// Filled shapes are a <c>fillPath</c> (plus an outline only when one is stated); stroked shapes
    /// a 0.75 pt <c>strokePath</c> in the fill colour unless an outline colour is stated.
    /// </summary>
    [Fact]
    public void Filled_shapes_fill_and_stroked_shapes_stroke_at_the_pen_width()
    {
        var ops = new List<IrOp>();
        MarkerGeometry.Draw(MarkerSymbol.Square, Cx, Cy, Size, Plain, ops);
        ops.ShouldHaveSingleItem().ShouldBeOfType<IrFillPathOp>().Rgba.ShouldBe(0x4472C4FFu);

        ops.Clear();
        MarkerGeometry.Draw(MarkerSymbol.X, Cx, Cy, Size, Plain, ops);
        IrStrokePathOp x = ops.ShouldHaveSingleItem().ShouldBeOfType<IrStrokePathOp>();
        x.Rgba.ShouldBe(0x4472C4FFu);
        x.WidthPt.ShouldBe(0.75);

        ops.Clear();
        var outlined = new MarkerPaint(null, Rgba.FromRgb(255, 0, 0), 1.5);
        MarkerGeometry.Draw(MarkerSymbol.Circle, Cx, Cy, Size, outlined, ops);
        IrStrokePathOp ring = ops.ShouldHaveSingleItem().ShouldBeOfType<IrStrokePathOp>();
        ring.Rgba.ShouldBe(0xFF0000FFu, "a hollow marker: no fill, its own outline");
        ring.WidthPt.ShouldBe(1.5);

        ops.Clear();
        MarkerGeometry.Draw(MarkerSymbol.None, Cx, Cy, Size, Plain, ops);
        ops.ShouldBeEmpty();
    }

    /// <summary>
    /// The three filled polygons walk their outline in order — corner after corner, never across —
    /// so a nonzero fill paints the whole shape. A path visiting the same four points in another
    /// order has the same bounding box and fills two triangles.
    /// </summary>
    [Fact]
    public void The_filled_polygons_walk_their_outline_corner_after_corner()
    {
        double h = Size / 2.0;
        double halfLong = 0.5 * Size / 2.0;
        double halfTall = 0.19 * Size / 2.0;

        Vertices(MarkerGeometry.Path(MarkerSymbol.Square, Cx, Cy, Size)).ShouldBe(
            [(Cx - h, Cy - h), (Cx + h, Cy - h), (Cx + h, Cy + h), (Cx - h, Cy + h)],
            "the box's four corners, clockwise from the top left");
        Vertices(MarkerGeometry.Path(MarkerSymbol.Diamond, Cx, Cy, Size)).ShouldBe(
            [(Cx, Cy - h), (Cx + h, Cy), (Cx, Cy + h), (Cx - h, Cy)],
            "the box's four edge midpoints, clockwise from the top");
        Vertices(MarkerGeometry.Path(MarkerSymbol.Dot, Cx, Cy, Size)).ShouldBe(
            [(Cx - halfLong, Cy - halfTall), (Cx + halfLong, Cy - halfTall), (Cx + halfLong, Cy + halfTall), (Cx - halfLong, Cy + halfTall)],
            "the bar's four corners, clockwise from the top left");

        foreach (MarkerSymbol symbol in new[] { MarkerSymbol.Square, MarkerSymbol.Diamond, MarkerSymbol.Dot, MarkerSymbol.Triangle })
        {
            IReadOnlyList<IrPathSeg> path = MarkerGeometry.Path(symbol, Cx, Cy, Size);
            path[0].Cmd.ShouldBe('M', $"{symbol} starts with a move");
            path[^1].Cmd.ShouldBe('Z', $"{symbol} is closed");
            path.Skip(1).SkipLast(1).ShouldAllBe(static seg => seg.Cmd == 'L', $"{symbol} is straight edges");
        }
    }

    /// <summary>
    /// A marker of no size draws nothing — the helper is kind-agnostic, so the guard is its own and
    /// not the family's that calls it.
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(-2.0)]
    [InlineData(double.NaN)]
    public void A_marker_of_no_size_draws_nothing(double size)
    {
        var ops = new List<IrOp>();
        MarkerGeometry.Draw(MarkerSymbol.Circle, Cx, Cy, size, Plain, ops);
        MarkerGeometry.Draw(MarkerSymbol.X, Cx, Cy, size, Plain, ops);
        ops.ShouldBeEmpty();
    }

    /// <summary>
    /// §8's cycle is indexed by a series position, which is never negative; <c>none</c> has no
    /// construction to ask for.
    /// </summary>
    [Fact]
    public void A_negative_series_index_and_a_path_for_none_are_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(static () => MarkerGeometry.Resolve("auto", -1));
        Should.Throw<ArgumentOutOfRangeException>(static () => MarkerGeometry.Resolve("square", -1));
        Should.Throw<ArgumentOutOfRangeException>(static () => MarkerGeometry.Path(MarkerSymbol.None, Cx, Cy, Size));
    }

    private static List<(double X, double Y)> Vertices(IReadOnlyList<IrPathSeg> path) =>
        [.. path.Where(static seg => seg.Args.Length == 2).Select(static seg => (seg.Args[0], seg.Args[1]))];

    private static (double Left, double Top, double Right, double Bottom) Box(IReadOnlyList<IrPathSeg> path)
    {
        List<double> xs = [];
        List<double> ys = [];
        foreach (IrPathSeg seg in path)
        {
            for (int arg = 0; arg + 1 < seg.Args.Length; arg += 2)
            {
                xs.Add(seg.Args[arg]);
                ys.Add(seg.Args[arg + 1]);
            }
        }

        return (xs.Min(), ys.Min(), xs.Max(), ys.Max());
    }
}
