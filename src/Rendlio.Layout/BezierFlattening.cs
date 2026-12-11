using System.Collections.Immutable;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// Turns an outline's cubics into line segments at a stated tolerance — the polyline RE-1162's
/// gradient clipper (FS-19 §4) and its bounds checks consume.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a polyline exists at all.</b> FS-08 §3.1 gives the IR one clip and it is an axis-aligned
/// <c>clipRect</c>, so FS-19 §4's gradient strips have to be clipped to the shape's outline
/// <em>producer-side</em>, by polygon clipping. A polygon clipper takes edges, not curves, so the
/// curves are flattened first — and FS-19 §4's own sentence says the clipping is done "by
/// polygon-clipping the shape outline flattened at a stated tolerance".
/// </para>
/// <para>
/// <b>This is where that number is stated.</b> FS-19 OPEN-7's reading is 32 strips, FS-08 §3.2's
/// cap, and a tolerance stated with the helper — the FS deliberately leaves the tolerance to the
/// implementation and names the row that would move it. <see cref="TolerancePt"/> is it, and the
/// row now quotes it.
/// </para>
/// <para>
/// <b>Flattening owes no report entry, and that is not an exemption.</b> FS-00 §3 R2 makes the
/// report the place a deviation is recorded, and a tolerance is not a deviation from anything the
/// file states: the curve it approximates is the curve, and the consumers here are a clipper and a
/// bounds test rather than the ink. The ink is emitted as <c>C</c> segments and stays curved
/// (FS-19 §2.4). What the gradient banding costs is recorded by the banding — W4202, per frame —
/// at the moment that decision is made, in <c>ShapeFramePainter</c>'s gradient arm.
/// </para>
/// <para>
/// <b>Deterministic by construction.</b> The subdivision count is computed from the control
/// points' second differences by a fixed formula and a fixed cap, never by an adaptive loop that
/// stops when it likes: an adaptive recursion is a search, and a search can terminate one step
/// differently on two platforms (FS-00 §3 R4).
/// </para>
/// </remarks>
internal static class BezierFlattening
{
    /// <summary>
    /// The flattening tolerance, in points: how far a chord may lie from the curve it replaces.
    /// </summary>
    /// <remarks>
    /// 0.05 pt, which is one fifteenth of a 96-dpi device pixel (0.75 pt, FS-07 §2) and one
    /// thirtieth of a 192-dpi one. Chosen so the polyline is finer than the finest raster this
    /// engine writes, so that a gradient strip's clipped edge and the curved ink beside it cannot
    /// disagree by a visible amount at any supported scale; and not finer than that, because every
    /// halving of the tolerance costs the clipper roughly √2 as many edges for a difference no
    /// output can carry. FS-19 OPEN-7 is the row that would move it, and its rig task scores
    /// 32 strips against 64 at the same time.
    /// </remarks>
    internal const double TolerancePt = 0.05;

    /// <summary>
    /// The most line segments one cubic is ever split into.
    /// </summary>
    /// <remarks>
    /// A cap rather than a trusted formula, because the count is derived from the control points
    /// and a hostile <c>custGeom</c> can place those as far apart as <c>ST_Coordinate</c> allows
    /// (FS-12 §4's posture: bound what the file can ask for). At the tolerance above, 256 chords
    /// hold a cubic whose second differences reach about 87 000 pt — a control polygon spanning a
    /// hundred US Letter pages — so the cap is reached only by geometry no page can show.
    /// </remarks>
    internal const int MaxSegmentsPerCurve = 256;

    /// <summary>
    /// Flattens one path into the polylines of its <c>M</c>-delimited runs.
    /// </summary>
    /// <param name="segments">The path — <c>M</c>/<c>L</c>/<c>C</c>/<c>Z</c>, starting with <c>M</c>.</param>
    /// <param name="tolerancePt">The tolerance, in points. Must be positive.</param>
    /// <returns>
    /// One point list per run, in order. A run closed by <c>Z</c> does <b>not</b> repeat its first
    /// point at the end: the closing edge is implied, exactly as <c>Z</c> implies it in the IR
    /// (FS-06 §13 rule 4), and a consumer that needs the edge draws it from last to first.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerancePt"/> is not positive and finite.</exception>
    internal static ImmutableArray<ImmutableArray<(double X, double Y)>> Flatten(
        ImmutableArray<IrPathSeg> segments,
        double tolerancePt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tolerancePt);
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(tolerancePt), false);

        if (segments.IsDefaultOrEmpty)
        {
            return [];
        }

        ImmutableArray<ImmutableArray<(double X, double Y)>>.Builder runs =
            ImmutableArray.CreateBuilder<ImmutableArray<(double X, double Y)>>();
        List<(double X, double Y)> current = [];

        void Close()
        {
            // A run of one point draws nothing — it is a bare moveTo — and an empty polygon would
            // make a clipper's job ambiguous rather than trivial.
            if (current.Count > 1)
            {
                runs.Add([.. current]);
            }

            current = [];
        }

        double x = 0.0;
        double y = 0.0;

        foreach (IrPathSeg segment in segments)
        {
            switch (segment.Cmd)
            {
                case 'M':
                    Close();
                    x = segment.Args[0];
                    y = segment.Args[1];
                    current.Add((x, y));
                    break;

                case 'L':
                    x = segment.Args[0];
                    y = segment.Args[1];
                    current.Add((x, y));
                    break;

                case 'C':
                    AppendCubic(
                        current,
                        x,
                        y,
                        segment.Args[0],
                        segment.Args[1],
                        segment.Args[2],
                        segment.Args[3],
                        segment.Args[4],
                        segment.Args[5],
                        tolerancePt);
                    x = segment.Args[4];
                    y = segment.Args[5];
                    break;

                case 'Z':
                    Close();
                    break;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(segments),
                        segment.Cmd,
                        "IR 1.0 allows only M, L, C and Z (FS-08 §3.1).");
            }
        }

        Close();
        return runs.ToImmutable();
    }

    /// <summary>Flattens a whole outline at <see cref="TolerancePt"/>.</summary>
    /// <param name="subpaths">The outline.</param>
    /// <returns>Every run of every subpath, in order.</returns>
    internal static ImmutableArray<ImmutableArray<(double X, double Y)>> Flatten(
        ImmutableArray<ShapeSubpath> subpaths)
    {
        if (subpaths.IsDefaultOrEmpty)
        {
            return [];
        }

        ImmutableArray<ImmutableArray<(double X, double Y)>>.Builder all =
            ImmutableArray.CreateBuilder<ImmutableArray<(double X, double Y)>>();

        foreach (ShapeSubpath subpath in subpaths)
        {
            all.AddRange(Flatten(subpath.Segments, TolerancePt));
        }

        return all.ToImmutable();
    }

    /// <summary>
    /// Appends one cubic's interior and end points to <paramref name="into"/>, at uniform parameter
    /// steps.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The step count comes from the control points' second differences</b>, because those bound
    /// the curve's second derivative and the second derivative is what linear interpolation's own
    /// error bound is stated in: a chord over a parameter step <c>h</c> is within
    /// <c>h²/8 · max|P″|</c> of the curve it replaces. <c>n</c> uniform chords therefore stay
    /// inside a tolerance <c>tol</c> when <c>n ≥ √(6·Δ² / (8·tol))</c>, with <c>Δ²</c> the larger
    /// of <c>|P₀ − 2P₁ + P₂|</c> and <c>|P₁ − 2P₂ + P₃|</c>.
    /// </para>
    /// <para>
    /// <b>Not a control-hull bound, which is the version that is easy to get wrong.</b> "A cubic
    /// never strays further from its chord than its control points do" is true and is about the
    /// <em>whole</em> curve; it says nothing about a sub-chord's sagitta, and using it as though it
    /// did under-counts. Measured, not assumed: on a quarter-circle cubic the hull reading gives
    /// 35 chords at <c>r = 400</c> and a worst sagitta of 0.109 pt against a 0.05 pt tolerance,
    /// while the bound above gives 53 and 0.044 pt. <c>BezierFlatteningTests</c> takes that
    /// measurement at four radii spanning three orders of magnitude, which is what makes the
    /// tolerance a promise rather than a hope.
    /// </para>
    /// <para>
    /// Uniform rather than adaptive, for the reason the type's remarks give: a fixed count from a
    /// fixed formula is the same count everywhere, and an adaptive subdivision is a search.
    /// </para>
    /// </remarks>
    private static void AppendCubic(
        List<(double X, double Y)> into,
        double x0,
        double y0,
        double x1,
        double y1,
        double x2,
        double y2,
        double x3,
        double y3,
        double tolerancePt)
    {
        // The SECOND differences of the control points, which bound the curve's second derivative:
        // P″(t) = 6(1−t)·(P₀ − 2P₁ + P₂) + 6t·(P₁ − 2P₂ + P₃), so |P″| never exceeds six times
        // the larger of the two.
        double a1x = x0 - (2.0 * x1) + x2;
        double a1y = y0 - (2.0 * y1) + y2;
        double a2x = x1 - (2.0 * x2) + x3;
        double a2y = y1 - (2.0 * y2) + y3;

        double secondDifference = Math.Sqrt(Math.Max(
            (a1x * a1x) + (a1y * a1y),
            (a2x * a2x) + (a2y * a2y)));

        int steps = 1;
        if (double.IsFinite(secondDifference) && secondDifference > 0.0)
        {
            // Linear interpolation of a twice-differentiable curve over a parameter step h is
            // within h²/8 · max|P″| of it, so n uniform chords are within
            // max|P″| / (8n²) — and with max|P″| ≤ 6·secondDifference the count that brings that
            // inside the tolerance is n ≥ √(6·secondDifference / (8·tol)).
            //
            // Two square roots rather than one fourth root: IEEE-754 requires square root to be
            // correctly rounded and does not require it of Math.Pow, which is also banned in this
            // front (FS-19 §2.3 rule 8). Derived from the control points rather than from a
            // sampled curvature so the count is a closed form and not a search (FS-00 §3 R4).
            double n = Math.Sqrt(6.0 * secondDifference / (8.0 * tolerancePt));
            if (double.IsFinite(n) && n > 1.0)
            {
                steps = n >= MaxSegmentsPerCurve ? MaxSegmentsPerCurve : (int)Math.Ceiling(n);
            }
        }

        for (int i = 1; i <= steps; i++)
        {
            double t = (double)i / steps;
            double u = 1.0 - t;

            // de Casteljau's weights, written out: one expression per coordinate, no loop, and no
            // accumulation of a running product that could differ by association.
            double w0 = u * u * u;
            double w1 = 3.0 * u * u * t;
            double w2 = 3.0 * u * t * t;
            double w3 = t * t * t;

            into.Add((
                (w0 * x0) + (w1 * x1) + (w2 * x2) + (w3 * x3),
                (w0 * y0) + (w1 * y1) + (w2 * y2) + (w3 * y3)));
        }
    }
}
