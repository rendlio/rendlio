using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>FS-05 §8's marker vocabulary — what a <c>c:marker/c:symbol</c> can name.</summary>
internal enum MarkerSymbol
{
    /// <summary><c>none</c> — no marker.</summary>
    None,

    /// <summary><c>circle</c> — four Béziers at <c>k = 0.5523</c>, filled.</summary>
    Circle,

    /// <summary><c>square</c> — filled.</summary>
    Square,

    /// <summary><c>diamond</c> — the square rotated, filled.</summary>
    Diamond,

    /// <summary><c>triangle</c> — pointing up, equilateral, filled.</summary>
    Triangle,

    /// <summary><c>x</c> — two crossed lines, stroked.</summary>
    X,

    /// <summary><c>plus</c> — two lines, stroked.</summary>
    Plus,

    /// <summary><c>dash</c> — a short horizontal line, stroked.</summary>
    Dash,

    /// <summary><c>dot</c> — a filled bar.</summary>
    Dot,

    /// <summary><c>star</c> — the x plus a vertical line, stroked.</summary>
    Star,
}

/// <summary>How one marker is painted.</summary>
/// <param name="Fill">
/// The colour a filled shape takes — FS-05 §7's colour of the series unless
/// <c>c:marker/c:spPr</c> overrides it — or <see langword="null"/> for a marker whose fill the file
/// switched off (<c>a:noFill</c>).
/// </param>
/// <param name="Outline">
/// The pen an explicit outline is drawn with: a filled shape is outlined only when this is set, and
/// a stroked shape uses it in place of <paramref name="Fill"/> when it is. <see langword="null"/>
/// when the file states no outline of its own.
/// </param>
/// <param name="OutlineWidthPt">
/// The width every stroke of the marker is drawn at — §8's 0.75 pt pen unless the file states one.
/// </param>
internal readonly record struct MarkerPaint(Rgba? Fill, Rgba? Outline, double OutlineWidthPt)
{
    /// <summary>The pen's dash pattern, in points, or <see langword="null"/>.</summary>
    internal IReadOnlyList<double>? Dash { get; init; }

    /// <summary>The gradient, pattern or picture a filled shape has in the place of its colour (§7.1), or <see langword="null"/>.</summary>
    internal FillStyle? RichFill { get; init; }
}

/// <summary>
/// FS-05 §8's marker constructions — the symbol a <c>c:marker</c> resolves to, and the vector ops it
/// draws at a point.
/// </summary>
/// <remarks>
/// <para>
/// <b>Kind-agnostic, deliberately.</b> Nothing here knows which family asked: a centre, a size, a
/// symbol and a paint go in and ops come out. §3.2's line family and §3.5's scatter family both draw
/// "markers per §8", and §3.5 takes §8's <c>auto</c> cycle by its own decision; one helper is what
/// keeps the two families' markers from drifting apart. Whichever of the two lands second calls
/// this type rather than writing a twin of it.
/// </para>
/// <para>
/// <b>No trigonometry.</b> Every shape §8 names is an axis-aligned polygon or the fixed-<c>k</c>
/// circle, so the constructions below are additions and multiplications of the centre and the size —
/// plus one <see cref="Math.Sqrt(double)"/> for the equilateral triangle's height, which IEEE 754
/// rounds correctly on every platform (<see cref="ChartMath"/>'s remarks). The CHT goldens are
/// asserted byte-identical on the Linux leg, and a marker built from <c>Math.Sin</c> could not be.
/// </para>
/// <para>
/// <b>The extent is the size, on both axes, for every shape but the triangle.</b> §8 gives
/// <c>c:size</c> as the "side/diameter", and the rig read every symbol's bounding box at the drawn
/// size (the unpublished oracle-probe record FS-05-open-1-13 §5: 5.04 × 5.04 pt at size 5, one
/// 0.12 pt quantum from it). So the diamond is the square rotated <em>within</em> that box — its
/// vertices on the box's edge midpoints — and not a square of side <c>size</c> turned 45°, whose box
/// would be 7.07 pt. The triangle is the one exception, and it is FS-05 <c>OPEN-35</c>(f): §8 says
/// "equilateral", which a box of 5.04 × 5.04 cannot hold, and §8's word is what is drawn.
/// </para>
/// </remarks>
internal static class MarkerGeometry
{
    /// <summary>
    /// §8's <c>auto</c> cycle, by series index: diamond, square, triangle, x, star, circle, plus, dot.
    /// </summary>
    /// <remarks>
    /// Measured on the rig at build 16.0.20326 on two arms of one eight-series chart — <c>auto</c>
    /// written in, and the <c>c:symbol</c> removed — and two read-outs that agree
    /// (the unpublished oracle-probe record FS-05-open-1-13 §5). Period 8 for a ninth series is §8's
    /// own decision; the rig authored eight.
    /// </remarks>
    private static readonly MarkerSymbol[] AutoCycle =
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

    /// <summary>The height of an equilateral triangle of unit side — <c>√3 / 2</c>.</summary>
    private static readonly double TriangleHeightFactor = Math.Sqrt(3.0) / 2.0;

    /// <summary>
    /// The symbol one <c>c:marker</c> draws.
    /// </summary>
    /// <param name="token">
    /// <c>c:symbol/@val</c> verbatim, or <see langword="null"/> for a <c>c:marker</c> with no
    /// <c>c:symbol</c> child.
    /// </param>
    /// <param name="seriesIndex">§8's series index for the <c>auto</c> cycle, 0-based.</param>
    /// <returns>
    /// The symbol, and whether the token was outside §8's vocabulary — the case §8 draws as a circle
    /// and reports with <b>W4014</b>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="seriesIndex"/> is negative.</exception>
    /// <remarks>
    /// <c>auto</c> and an absent <c>c:symbol</c> are one arm: §8 measured both and they agree. An
    /// unknown name — <c>picture</c>, which ECMA-376 defines and §8 does not list, among them — is
    /// §8's "unknown name → circle + W4014", and the caller owes the warning.
    /// </remarks>
    internal static (MarkerSymbol Symbol, bool Unknown) Resolve(string? token, int seriesIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seriesIndex);

        return token switch
        {
            null or "auto" => (AutoCycle[seriesIndex % AutoCycle.Length], false),
            "none" => (MarkerSymbol.None, false),
            "circle" => (MarkerSymbol.Circle, false),
            "square" => (MarkerSymbol.Square, false),
            "diamond" => (MarkerSymbol.Diamond, false),
            "triangle" => (MarkerSymbol.Triangle, false),
            "x" => (MarkerSymbol.X, false),
            "plus" => (MarkerSymbol.Plus, false),
            "dash" => (MarkerSymbol.Dash, false),
            "dot" => (MarkerSymbol.Dot, false),
            "star" => (MarkerSymbol.Star, false),
            _ => (MarkerSymbol.Circle, true),
        };
    }

    /// <summary>Whether §8 draws the symbol as a filled shape rather than a stroked one.</summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns>
    /// <see langword="true"/> for the circle, square, diamond, triangle and dot; <see langword="false"/>
    /// for the four line shapes and for <see cref="MarkerSymbol.None"/>.
    /// </returns>
    internal static bool IsFilled(MarkerSymbol symbol) => symbol is
        MarkerSymbol.Circle or MarkerSymbol.Square or MarkerSymbol.Diamond
        or MarkerSymbol.Triangle or MarkerSymbol.Dot;

    /// <summary>
    /// Appends the ops one marker draws, centred on (<paramref name="cx"/>, <paramref name="cy"/>).
    /// </summary>
    /// <param name="symbol">What §8 constructs.</param>
    /// <param name="cx">The point's x, in sheet points.</param>
    /// <param name="cy">The point's y, in sheet points.</param>
    /// <param name="sizePt">§8's side/diameter, in points.</param>
    /// <param name="paint">The marker's fill and pen.</param>
    /// <param name="ops">Where the ops go, in paint order.</param>
    /// <param name="filled">Fills the outline of a filled shape in the place of its one colour, or <see langword="null"/>.</param>
    /// <remarks>
    /// <b>Filled shapes are a <c>fillPath</c>, stroked shapes a <c>strokePath</c>.</b> §8 says so in
    /// as many words, at a 0.75 pt pen. A filled shape whose file states an outline of its own gets
    /// that outline as a second, stroked op over the fill — the reading §3.1 states for a bar's
    /// <c>c:spPr/a:ln</c>, "honoured when explicit", applied to the marker's own <c>c:spPr</c>;
    /// FS-05 <c>OPEN-35</c>(d) records that §8 does not state it. A stroked shape is drawn with that
    /// outline's pen when there is one and with the fill colour otherwise, because its lines are the
    /// whole of what it draws.
    /// </remarks>
    internal static void Draw(
        MarkerSymbol symbol,
        double cx,
        double cy,
        double sizePt,
        MarkerPaint paint,
        List<IrOp> ops,
        Action<IReadOnlyList<IrPathSeg>>? filled = null)
    {
        if (symbol == MarkerSymbol.None || !(sizePt > 0.0))
        {
            return;
        }

        IReadOnlyList<IrPathSeg> path = Path(symbol, cx, cy, sizePt);

        if (IsFilled(symbol))
        {
            if (filled is not null)
            {
                filled(path);
            }
            else if (paint.Fill is { } fill)
            {
                ops.Add(new IrFillPathOp(path, fill.Value, IrFillRule.Nonzero));
            }

            if (paint.Outline is { } outline)
            {
                ops.Add(new IrStrokePathOp(path, outline.Value, paint.OutlineWidthPt, paint.Dash));
            }

            return;
        }

        if ((paint.Outline ?? paint.Fill) is { } pen)
        {
            ops.Add(new IrStrokePathOp(path, pen.Value, paint.OutlineWidthPt, paint.Dash));
        }
    }

    /// <summary>§8's construction for one symbol, as a path.</summary>
    /// <param name="symbol">The symbol; never <see cref="MarkerSymbol.None"/>.</param>
    /// <param name="cx">The centre's x.</param>
    /// <param name="cy">The centre's y.</param>
    /// <param name="size">The side/diameter.</param>
    /// <returns>The path, in FS-08 §3.1's subset.</returns>
    internal static IReadOnlyList<IrPathSeg> Path(MarkerSymbol symbol, double cx, double cy, double size)
    {
        double h = size / 2.0;

        switch (symbol)
        {
            case MarkerSymbol.Circle:
                {
                    // §8: "circle (4-Bézier, k=0.5523)" — one cubic per quadrant, the control
                    // points k·r along the tangent at each end. Clockwise on the page from the
                    // 3 o'clock point.
                    double k = ChartDefaults.MarkerCircleKappa * h;
                    return
                    [
                        Seg('M', cx + h, cy),
                        Seg('C', cx + h, cy + k, cx + k, cy + h, cx, cy + h),
                        Seg('C', cx - k, cy + h, cx - h, cy + k, cx - h, cy),
                        Seg('C', cx - h, cy - k, cx - k, cy - h, cx, cy - h),
                        Seg('C', cx + k, cy - h, cx + h, cy - k, cx + h, cy),
                        new IrPathSeg('Z', []),
                    ];
                }

            case MarkerSymbol.Square:
                return Closed(
                    (cx - h, cy - h),
                    (cx + h, cy - h),
                    (cx + h, cy + h),
                    (cx - h, cy + h));

            case MarkerSymbol.Diamond:
                return Closed(
                    (cx, cy - h),
                    (cx + h, cy),
                    (cx, cy + h),
                    (cx - h, cy));

            case MarkerSymbol.Triangle:
                {
                    // §8: "triangle (up, equilateral)", side = size — so its height is size·√3/2
                    // and its bounding box, not its centroid, is what is centred on the point, the
                    // way every other shape here centres its box (FS-05 OPEN-35(f)).
                    double half = TriangleHeightFactor * size / 2.0;
                    return Closed(
                        (cx, cy - half),
                        (cx + h, cy + half),
                        (cx - h, cy + half));
                }

            case MarkerSymbol.X:
                return
                [
                    Seg('M', cx - h, cy - h),
                    Seg('L', cx + h, cy + h),
                    Seg('M', cx - h, cy + h),
                    Seg('L', cx + h, cy - h),
                ];

            case MarkerSymbol.Plus:
                return
                [
                    Seg('M', cx - h, cy),
                    Seg('L', cx + h, cy),
                    Seg('M', cx, cy - h),
                    Seg('L', cx, cy + h),
                ];

            case MarkerSymbol.Dash:
                {
                    // §8: "dash (short horizontal line 0.75×size)".
                    double half = ChartDefaults.MarkerDashLengthFactor * size / 2.0;
                    return
                    [
                        Seg('M', cx - half, cy),
                        Seg('L', cx + half, cy),
                    ];
                }

            case MarkerSymbol.Dot:
                {
                    // §8: "dot (filled bar 0.5×size long and 0.19×size tall)" — measured
                    // 2.52 × 0.96 pt at size 5 (record §5).
                    double halfLong = ChartDefaults.MarkerDotLengthFactor * size / 2.0;
                    double halfTall = ChartDefaults.MarkerDotHeightFactor * size / 2.0;
                    return Closed(
                        (cx - halfLong, cy - halfTall),
                        (cx + halfLong, cy - halfTall),
                        (cx + halfLong, cy + halfTall),
                        (cx - halfLong, cy + halfTall));
                }

            case MarkerSymbol.Star:
                // §8: "star (x plus vertical line)" — measured as three arms, one of them vertical.
                return
                [
                    Seg('M', cx - h, cy - h),
                    Seg('L', cx + h, cy + h),
                    Seg('M', cx - h, cy + h),
                    Seg('L', cx + h, cy - h),
                    Seg('M', cx, cy - h),
                    Seg('L', cx, cy + h),
                ];

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(symbol),
                    symbol,
                    "FS-05 §8 constructs no path for this symbol.");
        }
    }

    private static IrPathSeg Seg(char command, params double[] args) => new(command, args);

    private static IrPathSeg[] Closed(params (double X, double Y)[] corners)
    {
        var path = new IrPathSeg[corners.Length + 1];
        for (int index = 0; index < corners.Length; index++)
        {
            path[index] = Seg(index == 0 ? 'M' : 'L', corners[index].X, corners[index].Y);
        }

        path[^1] = new IrPathSeg('Z', []);
        return path;
    }
}
