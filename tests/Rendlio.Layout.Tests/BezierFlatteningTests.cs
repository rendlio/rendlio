using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="BezierFlattening"/> and <see cref="PathBounds"/>: the tolerance FS-19 §4 leaves to
/// the helper (OPEN-7), the run splitting <c>donut</c>'s hole depends on, and the bounds that are
/// measured from the curve rather than from its hull.
/// </summary>
public sealed class BezierFlatteningTests
{
    [Fact]
    public void A_straight_cubic_flattens_to_its_own_endpoints()
    {
        // Control points on the chord: no curvature, so one segment is exact and the count must
        // not grow with the chord's length.
        ImmutableArray<IrPathSeg> line =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('C', [100.0, 100.0, 200.0, 200.0, 300.0, 300.0]),
        ];

        ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
            BezierFlattening.Flatten(line, BezierFlattening.TolerancePt);

        runs.Length.ShouldBe(1);
        runs[0].Length.ShouldBe(2, "a flat cubic is one segment however long it is");
        runs[0][^1].ShouldBe((300.0, 300.0));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(10.0)]
    [InlineData(100.0)]
    [InlineData(400.0)]
    public void A_curve_never_leaves_its_own_polyline_by_more_than_the_stated_tolerance(double radius)
    {
        // What the tolerance is a promise about: how far the CURVE strays from the chords that
        // replace it. Measured as the sagitta of each chord — the curve at the parameter midpoint
        // against the chord's own midpoint — which is the quantity the step formula bounds.
        //
        // NOT measured against a true circle. The quarter-circle cubic's deviation from the circle
        // it approximates is about 2.7e-4 of the radius and is a property of the
        // k = 4/3·tan(theta/4) construction rather than of this helper, so a test that compared
        // the polyline to the circle would be scoring FS-05 §3.3's arc rule and would fail at a
        // large radius however fine the flattening was. The ellipse test in ShapeOutlineTests is
        // the one that scores that, at the box size FS-19's own fixtures use.
        const double kappa = 0.5522847498307933;
        double[] p = [radius, 0.0, radius, kappa * radius, kappa * radius, radius, 0.0, radius];

        ImmutableArray<IrPathSeg> quarter =
        [
            new IrPathSeg('M', [p[0], p[1]]),
            new IrPathSeg('C', [p[2], p[3], p[4], p[5], p[6], p[7]]),
        ];

        ImmutableArray<(double X, double Y)> polyline =
            BezierFlattening.Flatten(quarter, BezierFlattening.TolerancePt)[0];
        int steps = polyline.Length - 1;
        steps.ShouldBeGreaterThan(0);

        double worst = 0.0;
        for (int i = 0; i < steps; i++)
        {
            double t = ((double)i + 0.5) / steps;
            (double cx, double cy) = Cubic(p, t);

            double mx = (polyline[i].X + polyline[i + 1].X) / 2.0;
            double my = (polyline[i].Y + polyline[i + 1].Y) / 2.0;

            worst = Math.Max(worst, Math.Sqrt(((cx - mx) * (cx - mx)) + ((cy - my) * (cy - my))));
        }

        worst.ShouldBeLessThanOrEqualTo(
            BezierFlattening.TolerancePt,
            FormattableString.Invariant(
                $"r = {radius}: worst sagitta {worst} pt over {steps} chords"));

        // And the step count grows with the radius, which is what makes the bound hold at every
        // scale: a fixed count would pass at r = 1 and fail at r = 400.
        steps.ShouldBeGreaterThan(1);
    }

    [Fact]
    public void A_tighter_tolerance_buys_more_segments_and_a_closer_polyline()
    {
        // The tolerance is load-bearing rather than decorative: halving it has to change the
        // output, or the parameter would be inert and OPEN-7's rig task would have nothing to move.
        ImmutableArray<IrPathSeg> curve =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('C', [0.0, 100.0, 100.0, 100.0, 100.0, 0.0]),
        ];

        int coarse = BezierFlattening.Flatten(curve, 1.0)[0].Length;
        int fine = BezierFlattening.Flatten(curve, 0.01)[0].Length;

        fine.ShouldBeGreaterThan(coarse);
        coarse.ShouldBeGreaterThan(1);
    }

    [Fact]
    public void No_curve_is_ever_split_into_more_than_the_capped_number_of_segments()
    {
        // FS-12 §4's posture, at this seam: the step count comes from the control polygon, and a
        // hostile custGeom can make that polygon as large as ST_Coordinate allows. The cap is what
        // keeps the segment count bounded rather than proportional to the file's ambition.
        ImmutableArray<IrPathSeg> vast =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('C', [0.0, 1e12, 1e12, 1e12, 1e12, 0.0]),
        ];

        BezierFlattening.Flatten(vast, BezierFlattening.TolerancePt)[0].Length
            .ShouldBe(BezierFlattening.MaxSegmentsPerCurve + 1, "the cap, plus the start point");
    }

    [Fact]
    public void A_non_positive_or_non_finite_tolerance_is_refused()
    {
        // A zero tolerance is a division by zero in the step formula and a negative one is
        // meaningless; both are calling errors rather than file content, so they throw.
        foreach (double bad in (double[])[0.0, -1.0, double.NaN, double.PositiveInfinity])
        {
            Should.Throw<ArgumentOutOfRangeException>(() => BezierFlattening.Flatten(
                [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [1.0, 1.0])],
                bad));
        }
    }

    [Fact]
    public void Each_M_starts_a_new_run_and_Z_ends_one_without_repeating_the_first_point()
    {
        // The property donut's hole depends on: the runs are what a polygon clipper and a winding
        // test see, so an M that did not split them would merge the ring and the hole into one
        // polygon and the hole would vanish.
        ImmutableArray<IrPathSeg> two =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('L', [10.0, 0.0]),
            new IrPathSeg('L', [10.0, 10.0]),
            new IrPathSeg('Z', []),
            new IrPathSeg('M', [2.0, 2.0]),
            new IrPathSeg('L', [8.0, 2.0]),
            new IrPathSeg('L', [8.0, 8.0]),
            new IrPathSeg('Z', []),
        ];

        ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
            BezierFlattening.Flatten(two, BezierFlattening.TolerancePt);

        runs.Length.ShouldBe(2);
        runs[0].Length.ShouldBe(3, "three stated points; Z implies the closing edge rather than a point");
        runs[0][0].ShouldBe((0.0, 0.0));
        runs[1][0].ShouldBe((2.0, 2.0));
    }

    [Fact]
    public void A_run_of_one_point_is_dropped()
    {
        // A bare moveTo draws nothing, and an empty or single-point polygon would make a clipper's
        // job ambiguous rather than trivial.
        BezierFlattening.Flatten(
                [new IrPathSeg('M', [1.0, 1.0]), new IrPathSeg('M', [2.0, 2.0]), new IrPathSeg('L', [3.0, 3.0])],
                BezierFlattening.TolerancePt)
            .Length.ShouldBe(1);
    }

    [Fact]
    public void An_op_the_IR_does_not_have_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => BezierFlattening.Flatten(
            [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('Q', [1.0, 1.0, 2.0, 2.0])],
            BezierFlattening.TolerancePt));
    }

    [Fact]
    public void Bounds_are_measured_from_the_curve_and_not_from_its_control_hull()
    {
        // The reason PathBounds flattens. `ellipse`'s four arcs have control legs standing about
        // 10 % outside the curve on every side, so a hull-based measurement would report a box
        // bigger than the frame — which FS-19 §10.1 would read as intersecting a page the shape
        // does not reach.
        ShapeOutline.TryBuildPreset("ellipse", 100.0, 50.0, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();

        PathBounds.TryMeasure(outline, out IrRect bounds).ShouldBeTrue();

        bounds.X.ShouldBe(0.0, 0.01);
        bounds.Y.ShouldBe(0.0, 0.01);
        bounds.W.ShouldBe(100.0, 0.01);
        bounds.H.ShouldBe(50.0, 0.01);

    }

    [Fact]
    public void A_control_hull_larger_than_the_curve_is_not_what_bounds_reports()
    {
        // The falsifier for the test above, on a curve where the two answers differ by a lot. A
        // quarter-arc cubic's control polygon lies inside its own quadrant box, so `ellipse` cannot
        // separate a hull measurement from a curve one — this cubic can: its control points stand
        // 100 pt above a curve that never rises past 75.
        ImmutableArray<IrPathSeg> bowed =
        [
            new IrPathSeg('M', [0.0, 100.0]),
            new IrPathSeg('C', [0.0, 0.0, 100.0, 0.0, 100.0, 100.0]),
        ];

        PathBounds.TryMeasure(bowed, out IrRect bounds).ShouldBeTrue();

        // The hull's top is y = 0; the curve's is y = 25 — the cubic's minimum, at t = ½, where
        // y(t) = 100(u³ + t³) is 25. Within the flattening tolerance rather than exactly, because
        // the sample points are at t = i/n and ½ need not be one of them; what the assertion
        // separates is 25 from the hull's 0.
        bounds.Y.ShouldBe(25.0, BezierFlattening.TolerancePt, "the curve's own extent, not its control points'");
        bounds.H.ShouldBe(75.0, BezierFlattening.TolerancePt);
        bounds.X.ShouldBe(0.0, 1e-12);
        bounds.W.ShouldBe(100.0, 1e-12);
    }

    [Fact]
    public void Bounds_of_a_path_with_no_point_or_a_non_finite_one_are_refused()
    {
        PathBounds.TryMeasure(ImmutableArray<IrPathSeg>.Empty, out _).ShouldBeFalse();
        PathBounds.TryMeasure(default(ImmutableArray<ShapeSubpath>), out _).ShouldBeFalse();
        PathBounds.TryMeasure([new IrPathSeg('M', [1.0, 1.0])], out _)
            .ShouldBeFalse("a single point is not a measurable run");

        PathBounds.TryMeasure(
                [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [double.NaN, 1.0])],
                out _)
            .ShouldBeFalse("reporting the extent of the rest would be a smaller rectangle stated as "
                + "if it were the geometry's");
    }

    [Fact]
    public void Flattening_is_reproducible_bit_for_bit()
    {
        // FS-00 §3 R4: the step count is a fixed formula rather than an adaptive search, so two
        // runs give the same points and not merely points within a tolerance of each other.
        ShapeOutline.TryBuildPreset("cloudCallout", 200.0, 120.0, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();

        Spell(BezierFlattening.Flatten(outline)).ShouldBe(Spell(BezierFlattening.Flatten(outline)));
    }

    /// <summary>A cubic at parameter <paramref name="t"/>, from its eight flattened coordinates.</summary>
    private static (double X, double Y) Cubic(double[] p, double t)
    {
        double u = 1.0 - t;
        double w0 = u * u * u;
        double w1 = 3.0 * u * u * t;
        double w2 = 3.0 * u * t * t;
        double w3 = t * t * t;

        return (
            (w0 * p[0]) + (w1 * p[2]) + (w2 * p[4]) + (w3 * p[6]),
            (w0 * p[1]) + (w1 * p[3]) + (w2 * p[5]) + (w3 * p[7]));
    }

    private static string Spell(ImmutableArray<ImmutableArray<(double X, double Y)>> runs) => string.Join(
        ";",
        runs.Select(static run => string.Join(
            " ",
            run.Select(static p =>
                p.X.ToString("R", CultureInfo.InvariantCulture)
                + "," + p.Y.ToString("R", CultureInfo.InvariantCulture)))));
}
