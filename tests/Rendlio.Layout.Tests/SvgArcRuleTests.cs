using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §2.1.1's <b>arc rule</b>, which is normative and is what lets an SVG arc take status
/// <c>rendered</c> rather than <c>approximated</c>.
/// </summary>
/// <remarks>
/// The claim the grade rests on is stated in the subsection and is the one asserted here: the
/// emitted curve is nowhere further from the true arc than <b>the coordinate quantum every emitted
/// number is rounded to</b> (FS-08 §6.1 rule 6, 1e-4 pt), so no <c>IrPathSeg</c> list expresses the
/// arc more closely. That is the bound these tests are written against — not a tighter number
/// somebody liked the look of, which would pass today and redden the first time a split count
/// legitimately changed.
/// </remarks>
public sealed class SvgArcRuleTests
{
    /// <summary>
    /// <c>E₉₀</c> is re-derived rather than transcribed: the subsection says it "is re-derived in
    /// ten lines by sampling the cubic against the unit circle", and a second copy of the digits
    /// would only assert that somebody typed them twice.
    /// </summary>
    [Fact]
    public void The_ninety_degree_residual_constant_is_a_property_of_the_construction()
    {
        const int Samples = 100_000;
        double theta = Math.PI / 2;
        double k = 4.0 / 3.0 * Math.Tan(theta / 4);

        // The quarter arc from (1,0) to (0,1), with control points along the tangents.
        (double X, double Y)[] control =
        [
            (1.0, 0.0),
            (1.0, k),
            (Math.Cos(theta) + (k * Math.Sin(theta)), Math.Sin(theta) - (k * Math.Cos(theta))),
            (Math.Cos(theta), Math.Sin(theta)),
        ];

        double worst = 0;
        for (int i = 0; i <= Samples; i++)
        {
            double t = (double)i / Samples;
            double u = 1 - t;
            double x = (u * u * u * control[0].X) + (3 * u * u * t * control[1].X)
                + (3 * u * t * t * control[2].X) + (t * t * t * control[3].X);
            double y = (u * u * u * control[0].Y) + (3 * u * u * t * control[1].Y)
                + (3 * u * t * t * control[2].Y) + (t * t * t * control[3].Y);

            worst = Math.Max(worst, Math.Abs(Math.Sqrt((x * x) + (y * y)) - 1.0));
        }

        worst.ShouldBe(
            SvgArcs.NinetyDegreeResidual,
            tolerance: 1e-9,
            "E90 is the maximum radial residual of a 90 degree segment of the k = (4/3)tan(theta/4) "
                + "family, as a fraction of the radius. It is a property of the construction, so a "
                + "disagreement here means the constant in SvgArcs is wrong rather than that this "
                + "sampling is.");
    }

    /// <summary>
    /// The control-point constant at a quarter turn is FS-05 §8's marker-circle number, which is
    /// what §2.1.1 means by "this is the same family, split finer".
    /// </summary>
    [Fact]
    public void A_quarter_turn_segment_uses_the_same_constant_the_chart_marker_does()
    {
        (double c1x, double c1y, _, _, _, _) = SvgArcs.UnitSegment(0, Math.PI / 2);

        c1y.ShouldBe(0.5522847498307933, tolerance: 1e-15);
        c1x.ShouldBe(1.0, tolerance: 1e-15);
    }

    /// <summary>
    /// Every <c>A</c> variant — both flags, both directions, a rotated ellipse — lands on the
    /// ellipse the command names.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 20, 20)]
    [InlineData(0, 1, 20, 20)]
    [InlineData(1, 0, 20, 20)]
    [InlineData(1, 1, 20, 20)]
    [InlineData(0, 0, 30, 10)]
    [InlineData(1, 1, 30, 10)]
    public void Every_arc_variant_lands_on_the_ellipse_it_names(int largeArc, int sweep, double rx, double ry)
    {
        // Filled rather than stroked, and that is not incidental: section 2.1.1's miter-limit row
        // fires on every stroke whose limit is not 10, and SVG's own initial value is 4 -- so a
        // stroked probe could never be `rendered` and would be measuring that row instead of this
        // one. SvgConstructTableTests owns the miter-limit row.
        SvgTranslation translation = SvgHarness.Body(
            $"""<path d="M 20 50 A {rx} {ry} 0 {largeArc} {sweep} 80 50"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);

        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(translation);

        // The centre form F.6.5 produces from these endpoints, re-derived here from the same
        // appendix so the measurement does not read the translator's own answer.
        (double cx, double cy, double correctedRx, double correctedRy) =
            CentreOf(20, 50, 80, 50, rx, ry, largeArc == 1, sweep == 1);

        SvgGeometry.WorstEllipseResidual(path, cx, cy, correctedRx, correctedRy).ShouldBeLessThanOrEqualTo(
            SvgArcs.Quantum,
            "§2.1.1's arc rule splits until the emitted curve is nowhere further from the true arc "
                + "than FS-08 §6.1 rule 6's coordinate quantum. That is the whole claim behind the "
                + "`rendered` grade.");
    }

    /// <summary>
    /// A fixed 90° split would not earn the grade, and the subsection says by how much: its
    /// residual on a 96 pt radius is 0.0262 pt, 262 times the quantum. The rule splits by the bound
    /// instead, so the count grows with the radius.
    /// </summary>
    [Theory]
    [InlineData(1.0, 5)]
    [InlineData(20.0, 8)]
    [InlineData(96.0, 11)]
    public void The_split_count_grows_with_the_radius_rather_than_being_a_number(double radius, int expected)
    {
        SvgArcs.SegmentCountForSweep(2 * Math.PI, radius).ShouldBe(
            expected,
            "n = ceil(|dTheta| / thetaMax) with thetaMax = 90° · min(1, (q / (E90·R))^(1/6)). "
                + "§2.1.1 states the 96 pt case: 'a full circle takes 11 segments at a 96 pt "
                + "radius'.");
    }

    /// <summary>A radius small enough to need no splitting still takes a quarter turn at most.</summary>
    [Fact]
    public void A_radius_inside_the_quantum_is_still_split_into_quarter_turns()
    {
        // E90 * R <= q is the arm that would otherwise divide by zero, and the min(1, ...) in the
        // rule is what caps it at a quarter turn rather than letting one cubic carry a whole circle.
        SvgArcs.SegmentCountForSweep(2 * Math.PI, 0).ShouldBe(4);
        SvgArcs.SegmentCountForSweep(Math.PI / 2, 0).ShouldBe(1);
    }

    /// <summary>
    /// The radius that decides the split is measured <b>after</b> the CTM — "max(rx, ry) times the
    /// larger singular value of the CTM's 2×2 linear part" — so a small arc scaled up is split as
    /// finely as a large one written out.
    /// </summary>
    [Fact]
    public void The_split_is_decided_after_the_transform_and_not_before()
    {
        IReadOnlyList<IrPathSeg> small = SvgHarness.OneFill(
            SvgHarness.Body("""<circle cx="50" cy="50" r="2"/>"""));

        IReadOnlyList<IrPathSeg> scaled = SvgHarness.OneFill(
            SvgHarness.Body("""<g transform="scale(10)"><circle cx="5" cy="5" r="2"/></g>"""));

        // Same final geometry, same split: 20 pt of radius either way.
        scaled.Count.ShouldBe(SvgHarness.OneFill(SvgHarness.Body("""<circle cx="50" cy="50" r="20"/>""")).Count);
        scaled.Count.ShouldBeGreaterThan(
            small.Count,
            "An r=2 circle and an r=2 circle under scale(10) are different pictures, and the second "
                + "is 20 pt across -- so it is split as finely as one written out at r=20. A rule "
                + "that read the radius before the CTM would give both the same coarse split.");
    }

    /// <summary>
    /// F.6.6.2's radii correction: a radius pair too small to span the chord is scaled up together
    /// until it can, rather than making the square root in F.6.5 step 2 negative.
    /// </summary>
    [Fact]
    public void Radii_too_small_to_span_the_chord_are_scaled_up_rather_than_refused()
    {
        // The chord is 60 long; radii of 10 cannot reach, so both are multiplied by sqrt(lambda) = 3.
        SvgTranslation translation = SvgHarness.Body(
            """<path d="M 20 50 A 10 10 0 0 1 80 50"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);

        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(translation);
        SvgGeometry.WorstEllipseResidual(path, 50, 50, 30, 30).ShouldBeLessThanOrEqualTo(SvgArcs.Quantum);
    }

    /// <summary>F.6.2's two degenerate arcs: a zero radius is a line, coincident endpoints are nothing.</summary>
    [Fact]
    public void A_zero_radius_arc_is_a_line_and_a_zero_length_arc_is_omitted()
    {
        IReadOnlyList<IrPathSeg> line = SvgHarness.OneFill(
            SvgHarness.Body("""<path d="M 10 10 A 0 0 0 0 1 90 90 Z"/>"""));

        line.Select(segment => segment.Cmd).ShouldBe(['M', 'L', 'Z']);

        IReadOnlyList<IrPathSeg> empty = SvgHarness.OneFill(
            SvgHarness.Body("""<path d="M 10 10 A 20 20 0 0 1 10 10 Z"/>"""));

        empty.Select(segment => segment.Cmd).ShouldBe(
            ['M', 'Z'],
            "F.6.2: coincident endpoints omit the segment entirely.");
    }

    /// <summary>
    /// SVG 1.1 F.6.5's endpoint-to-centre conversion, written out here so the assertions above
    /// measure against the appendix rather than against <c>SvgArcs</c>.
    /// </summary>
    private static (double Cx, double Cy, double Rx, double Ry) CentreOf(
        double x1,
        double y1,
        double x2,
        double y2,
        double rx,
        double ry,
        bool largeArc,
        bool sweep)
    {
        double halfDx = (x1 - x2) / 2;
        double halfDy = (y1 - y2) / 2;

        double lambda = ((halfDx * halfDx) / (rx * rx)) + ((halfDy * halfDy) / (ry * ry));
        if (lambda > 1)
        {
            double correction = Math.Sqrt(lambda);
            rx *= correction;
            ry *= correction;
        }

        double rxSquared = rx * rx;
        double rySquared = ry * ry;
        double numerator = (rxSquared * rySquared) - (rxSquared * halfDy * halfDy) - (rySquared * halfDx * halfDx);
        double denominator = (rxSquared * halfDy * halfDy) + (rySquared * halfDx * halfDx);
        double factor = Math.Sqrt(Math.Max(0.0, numerator / denominator));

        if (largeArc == sweep)
        {
            factor = -factor;
        }

        return (
            (factor * rx * halfDy / ry) + ((x1 + x2) / 2),
            (-factor * ry * halfDx / rx) + ((y1 + y2) / 2),
            rx,
            ry);
    }
}
