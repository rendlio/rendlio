using System.Text.RegularExpressions;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <see cref="ChartMath"/> against the identities that characterise it, and the source scan that
/// keeps the C runtime's transcendentals out of this front.
/// </summary>
public sealed partial class ChartMathTests
{
    /// <summary>
    /// The transcendental family <c>Rendlio.Charts</c> may not call. Every one of them is the C
    /// runtime's, and glibc's and the Windows CRT's are free to differ in the last place — see
    /// <c>Rendlio.Layout.DegreeTrig</c>'s remarks, which refuse the same functions for the same
    /// reason, and <see cref="ChartMath"/>'s, which states what this front does instead.
    /// </summary>
    /// <remarks>
    /// The acceptance this protects is stronger than "close": the Linux leg regenerates every
    /// <c>CHT/</c> golden byte-identical to the one Windows committed, so a single last-place
    /// difference anywhere in §5's ladder is a red gate rather than a rounding note.
    /// </remarks>
    [Fact]
    public void No_source_file_in_the_charts_front_calls_a_C_runtime_transcendental()
    {
        string root = Path.Combine(RepoPaths.Root, "src", "Rendlio.Charts");
        Directory.Exists(root).ShouldBeTrue(root);

        List<string> offenders = [];
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            foreach (Match match in Transcendental().Matches(StripComments(File.ReadAllText(file))))
            {
                offenders.Add($"{Path.GetRelativePath(RepoPaths.Root, file)}: {match.Value}");
            }
        }

        offenders.ShouldBeEmpty(
            "FS-00 §3 R4 makes deterministic output normative and the CHT goldens are asserted "
            + "byte-identical across platforms. Math.Sin/Cos/Tan/Atan/Atan2/Log/Log10/Pow/Exp are "
            + "the C runtime's, and glibc's and the Windows CRT's are free to differ in the last "
            + "place; a last-place difference in log10 moves FS-05 §5 step 5's k across an integer, "
            + "which moves the unit, which moves every gridline on the page. Use ChartMath.");
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(1, 10.0)]
    [InlineData(3, 1000.0)]
    [InlineData(-1, 0.1)]
    [InlineData(-3, 0.001)]
    [InlineData(22, 1e22)]
    [InlineData(-22, 1e-22)]
    public void Pow10_is_the_tabulated_power_of_ten(int exponent, double expected) =>
        ChartMath.Pow10(exponent).ShouldBe(expected);

    /// <summary>
    /// Beyond the table the value is composed, so it is checked against the identity
    /// <c>10^a × 10^b = 10^(a+b)</c> rather than against a second transcription.
    /// </summary>
    [Theory]
    [InlineData(23)]
    [InlineData(40)]
    [InlineData(-23)]
    [InlineData(-45)]
    public void Pow10_beyond_the_table_is_composed_and_finite(int exponent)
    {
        double value = ChartMath.Pow10(exponent);
        double.IsFinite(value).ShouldBeTrue();
        (value > 0.0).ShouldBeTrue();
        ChartMath.FloorLog10(value).ShouldBe(exponent);
    }

    [Theory]
    [InlineData(1.0, 0)]
    [InlineData(9.999, 0)]
    [InlineData(10.0, 1)]
    [InlineData(1000.0, 3)]
    [InlineData(999.999, 2)]
    [InlineData(0.1, -1)]
    [InlineData(0.09999, -2)]
    [InlineData(0.000525, -4)]
    [InlineData(504000.0, 5)]
    public void FloorLog10_is_the_largest_k_whose_power_of_ten_does_not_exceed_the_value(
        double value,
        int expected) =>
        ChartMath.FloorLog10(value).ShouldBe(expected);

    /// <summary>
    /// The property the comparison buys over a logarithm: at an exact power of ten the answer is
    /// that power and never one below it.
    /// </summary>
    [Fact]
    public void FloorLog10_is_exact_at_every_tabulated_power_of_ten()
    {
        for (int exponent = ChartMath.MinTabulatedExponent; exponent <= ChartMath.MaxTabulatedExponent; exponent++)
        {
            ChartMath.FloorLog10(ChartMath.Pow10(exponent)).ShouldBe(exponent, exponent.ToString());
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void FloorLog10_refuses_a_value_no_power_of_ten_answers(double value) =>
        Should.Throw<ArgumentOutOfRangeException>(() => ChartMath.FloorLog10(value));

    /// <summary>
    /// <see cref="ChartMath.Sin"/> and <see cref="ChartMath.Cos"/> against the exact values, at the
    /// angles FS-05 §3.3's pies reach and at the last representable step before a full turn.
    /// </summary>
    /// <remarks>
    /// The expectations are the real numbers' correctly rounded doubles, computed once to sixty
    /// digits and written down — not values this box's C runtime produced, which would make the
    /// table a comparison of one approximation against another. <c>359.999°</c> is the row a
    /// reduction that lost precision would fail: its sine is <c>−sin(0.001°)</c>, five orders below
    /// the angle, and the subtraction from 360° is where an inexact reduction would show.
    /// </remarks>
    [Theory]
    [InlineData(0.0, 0.0, 1.0)]
    [InlineData(30.0, 0.5, 0.8660254037844386)]
    [InlineData(45.0, 0.7071067811865476, 0.7071067811865476)]
    [InlineData(60.0, 0.8660254037844386, 0.5)]
    [InlineData(90.0, 1.0, 0.0)]
    [InlineData(180.0, 0.0, -1.0)]
    [InlineData(270.0, -1.0, 0.0)]
    [InlineData(359.999, -1.74532925190572e-05, 0.9999999998476913)]
    public void Sin_and_Cos_are_the_exact_values_to_a_part_in_a_trillion(
        double degrees,
        double sine,
        double cosine)
    {
        ChartMath.Sin(degrees).ShouldBe(sine, 1e-12, $"sin({degrees}°)");
        ChartMath.Cos(degrees).ShouldBe(cosine, 1e-12, $"cos({degrees}°)");
    }

    /// <summary>
    /// The reduction is exact, so an angle a whole number of turns away, or negated, lands on the
    /// same double — the property that lets a running slice boundary past 360° draw where its
    /// reduced twin would.
    /// </summary>
    [Theory]
    [InlineData(17.25)]
    [InlineData(90.0)]
    [InlineData(234.0)]
    [InlineData(359.999)]
    public void A_whole_turn_away_is_the_same_double_and_a_negation_is_odd_and_even(double degrees)
    {
        ChartMath.Sin(degrees + 360.0).ShouldBe(ChartMath.Sin(degrees));
        ChartMath.Cos(degrees + 720.0).ShouldBe(ChartMath.Cos(degrees));
        ChartMath.Sin(-degrees).ShouldBe(-ChartMath.Sin(degrees));
        ChartMath.Cos(-degrees).ShouldBe(ChartMath.Cos(degrees));
    }

    /// <summary>
    /// Pythagoras over a sweep of a full turn, and the monotonicity that characterises the first
    /// quadrant — the identities the polynomials must hold, checked rather than trusted.
    /// </summary>
    [Fact]
    public void Sine_and_cosine_satisfy_Pythagoras_and_sine_rises_through_the_first_quadrant()
    {
        double previous = -1.0;
        for (int step = 0; step <= 3600; step++)
        {
            double degrees = step / 10.0;
            double sine = ChartMath.Sin(degrees);
            double cosine = ChartMath.Cos(degrees);

            ((sine * sine) + (cosine * cosine)).ShouldBe(1.0, 1e-15, $"{degrees}°");

            if (degrees <= 90.0)
            {
                sine.ShouldBeGreaterThanOrEqualTo(previous, $"sin is non-decreasing on [0°, 90°] at {degrees}°");
                previous = sine;
            }
        }
    }

    /// <summary>
    /// Every quadrant's signs, against the runtime's own functions to within a rounding — the
    /// comparison Pythagoras cannot make, since a sine with the wrong sign still squares right.
    /// </summary>
    /// <remarks>
    /// The runtime is the yardstick here and only here: a test may call it, and the point of
    /// <see cref="ChartMath"/> is that the source under <c>src/Rendlio.Charts</c> may not. A
    /// disagreement of a few units in the last place is the two implementations rounding
    /// differently, which is the whole reason the engine does not use the runtime's.
    /// </remarks>
    [Fact]
    public void Every_quadrant_agrees_with_the_runtime_to_within_a_rounding()
    {
        for (int step = -7200; step <= 7200; step += 7)
        {
            double degrees = step / 10.0;
            double radians = degrees * Math.PI / 180.0;

            ChartMath.Sin(degrees).ShouldBe(Math.Sin(radians), 1e-14, $"sin({degrees}°)");
            ChartMath.Cos(degrees).ShouldBe(Math.Cos(radians), 1e-14, $"cos({degrees}°)");
        }
    }

    /// <summary>The tangent is the quotient, and §3.3's quarter-turn factor is the one FS-05 §8 states.</summary>
    [Fact]
    public void Tan_of_an_eighth_of_a_turn_halved_is_root_two_less_one_and_k_is_the_circle_constant()
    {
        ChartMath.Tan(22.5).ShouldBe(0.41421356237309503, 1e-15);
        ChartMath.Tan(45.0).ShouldBe(1.0, 1e-15);
        ChartMath.Tan(-30.0).ShouldBe(-0.5773502691896257, 1e-15);

        // §3.3's k = 4/3 × tan(θseg/4) at a 90° segment is the 0.5523 §8 draws its circle marker
        // with — the same construction, written down twice in one section.
        PieGeometry.ControlFactor(90.0).ShouldBe(0.5522847498307935, 1e-15);
        PieGeometry.ControlFactor(72.0).ShouldBe(0.4332262616438751, 1e-15);
        PieGeometry.ControlFactor(54.0).ShouldBe(0.3201050121068214, 1e-15);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void An_angle_that_is_not_finite_has_no_sine_and_no_cosine(double degrees)
    {
        double.IsNaN(ChartMath.Sin(degrees)).ShouldBeTrue();
        double.IsNaN(ChartMath.Cos(degrees)).ShouldBeTrue();
    }

    /// <summary>
    /// A full circle of four 90° segments, as FS-05 §3.3 builds a pie of one value, closes on its
    /// own start point — the "no visible seam" the single-slice pie needs.
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(90.0)]
    [InlineData(37.0)]
    [InlineData(-450.0)]
    public void A_full_circle_of_four_quarter_turns_closes_on_its_start_point(double start)
    {
        IReadOnlyList<Rendlio.Ir.IrPathSeg> path = PieGeometry.Slice(100.0, 200.0, 80.0, start, start + 360.0);

        // M centre, L arc start, four C, Z.
        path.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'C', 'C', 'C', 'C', 'Z']);

        double[] arcStart = path[1].Args;
        double[] arcEnd = path[5].Args[4..6];
        arcEnd[0].ShouldBe(arcStart[0], 1e-9);
        arcEnd[1].ShouldBe(arcStart[1], 1e-9);

        // And every on-curve point is on the circle.
        for (int at = 2; at <= 5; at++)
        {
            double x = path[at].Args[4] - 100.0;
            double y = path[at].Args[5] - 200.0;
            Math.Sqrt((x * x) + (y * y)).ShouldBe(80.0, 1e-9);
        }
    }

    /// <summary>
    /// The cubic §3.3 writes for a quarter turn stays within the classical bound of its circle —
    /// 2.7 × 10⁻⁴ of the radius at its midpoint — which says the control points face the way the
    /// arc travels, clockwise in a y-down frame.
    /// </summary>
    [Fact]
    public void A_quarter_turn_cubic_runs_clockwise_and_hugs_its_circle()
    {
        const double R = 100.0;
        IReadOnlyList<Rendlio.Ir.IrPathSeg> path = PieGeometry.Slice(0.0, 0.0, R, 0.0, 90.0);

        // 12 o'clock to 3 o'clock: from (0, −r) to (r, 0), the first control point to the right of
        // the start and the second above the end.
        path[1].Args.ShouldBe([0.0, -R], 1e-12);
        double[] curve = path[2].Args;
        curve[0].ShouldBe(0.5522847498307935 * R, 1e-9);
        curve[1].ShouldBe(-R, 1e-9);
        curve[2].ShouldBe(R, 1e-9);
        curve[3].ShouldBe(-0.5522847498307935 * R, 1e-9);
        curve[4].ShouldBe(R, 1e-9);
        curve[5].ShouldBe(0.0, 1e-9);

        // B(½) = (p0 + 3·c1 + 3·c2 + p3) / 8.
        double midX = (0.0 + (3.0 * curve[0]) + (3.0 * curve[2]) + curve[4]) / 8.0;
        double midY = (-R + (3.0 * curve[1]) + (3.0 * curve[3]) + curve[5]) / 8.0;
        Math.Abs(Math.Sqrt((midX * midX) + (midY * midY)) - R).ShouldBeLessThan(2.8e-4 * R);
    }

    /// <summary>§3.3's split: ⌈θ/90°⌉ segments, so an exact multiple of 90° takes no empty remainder.</summary>
    [Theory]
    [InlineData(54.0, 1)]
    [InlineData(90.0, 1)]
    [InlineData(90.000001, 2)]
    [InlineData(144.0, 2)]
    [InlineData(180.0, 2)]
    [InlineData(270.0, 3)]
    [InlineData(360.0, 4)]
    public void An_arc_is_split_into_the_fewest_segments_of_at_most_90_degrees(double sweep, int segments)
    {
        PieGeometry.SegmentCount(sweep).ShouldBe(segments);
        PieGeometry.Slice(0.0, 0.0, 10.0, 0.0, sweep).Count(static segment => segment.Cmd == 'C').ShouldBe(segments);
    }

    /// <summary>A slice with no positive sweep has no path at all, rather than a degenerate one.</summary>
    [Theory]
    [InlineData(30.0, 30.0)]
    [InlineData(30.0, 10.0)]
    [InlineData(0.0, double.NaN)]
    public void A_slice_that_sweeps_nothing_is_no_path(double from, double to) =>
        PieGeometry.Slice(0.0, 0.0, 10.0, from, to).ShouldBeEmpty();

    /// <summary>
    /// Strips <c>//</c> and <c>/* */</c> comments, so that the scan reads code and not the prose
    /// that names the functions it forbids — this file's own remarks would otherwise fail it, and so
    /// would <see cref="ChartMath"/>'s.
    /// </summary>
    private static string StripComments(string source) =>
        Comment().Replace(source, string.Empty);

    [GeneratedRegex(@"\bMath\s*\.\s*(Sin|Cos|Tan|Atan|Atan2|Log|Log10|Log2|Pow|Exp|Cbrt|Sinh|Cosh|Tanh)\s*\(")]
    private static partial Regex Transcendental();

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();
}
