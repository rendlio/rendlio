using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §2.1.1's basic-shape and <c>transform</c> rows: the shapes "converted to path segments",
/// and the six transform functions "composed left to right and <b>flattened into the emitted
/// coordinates</b>".
/// </summary>
public sealed class SvgShapeTests
{
    /// <summary>
    /// A rectangle under a composed transform lands on exact corners — the claim behind flattening
    /// being <c>rendered</c> rather than an approximation.
    /// </summary>
    [Fact]
    public void A_rect_under_translate_and_scale_has_exact_corners()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="translate(10,20) scale(2)"><rect x="1" y="2" width="3" height="4"/></g>"""));

        path.Select(segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'Z']);
        SvgGeometry.Endpoints(path).ShouldBe(
            [(12.0, 24.0), (18.0, 24.0), (18.0, 32.0), (12.0, 32.0)],
            "translate(10,20) scale(2) maps (x,y) to (10+2x, 20+2y), and a Bézier's control points "
                + "map with it -- exactly.");
    }

    /// <summary>Nested <c>g</c> transforms compose, outermost first.</summary>
    [Fact]
    public void Nested_group_transforms_compose_left_to_right()
    {
        IReadOnlyList<IrPathSeg> nested = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="translate(10,20)"><g transform="scale(2)"><rect x="1" y="2" width="3" height="4"/></g></g>"""));

        IReadOnlyList<IrPathSeg> flat = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="translate(10,20) scale(2)"><rect x="1" y="2" width="3" height="4"/></g>"""));

        SvgGeometry.Describe(nested).ShouldBe(
            SvgGeometry.Describe(flat),
            "Nesting two groups and writing one transform list are the same map.");
    }

    /// <summary>
    /// <c>rotate(a cx cy)</c> is the specification's own expansion,
    /// <c>translate(cx cy) rotate(a) translate(-cx -cy)</c>.
    /// </summary>
    [Fact]
    public void Rotate_about_a_point_is_its_own_expansion()
    {
        IReadOnlyList<IrPathSeg> aboutPoint = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="rotate(37,20,30)"><rect x="5" y="5" width="10" height="10"/></g>"""));

        IReadOnlyList<IrPathSeg> expanded = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="translate(20,30) rotate(37) translate(-20,-30)"><rect x="5" y="5" width="10" height="10"/></g>"""));

        SvgGeometry.Describe(aboutPoint).ShouldBe(SvgGeometry.Describe(expanded));
    }

    /// <summary>A quarter turn takes the unit x axis onto the unit y axis, and nothing else moves.</summary>
    [Fact]
    public void Rotate_and_skew_are_the_maps_the_specification_names()
    {
        IReadOnlyList<IrPathSeg> rotated = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="rotate(90)"><path d="M0 0L10 0Z"/></g>"""));

        (double x, double y) = SvgGeometry.Endpoints(rotated)[1];
        x.ShouldBe(0.0, tolerance: 1e-12);
        y.ShouldBe(10.0, tolerance: 1e-12);

        // skewX(45) takes (0,1) to (1,1): x' = x + tan(45)*y.
        IReadOnlyList<IrPathSeg> skewed = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="skewX(45)"><path d="M0 0L0 10Z"/></g>"""));

        (double sx, double sy) = SvgGeometry.Endpoints(skewed)[1];
        sx.ShouldBe(10.0, tolerance: 1e-12);
        sy.ShouldBe(10.0, tolerance: 1e-12);
    }

    /// <summary>
    /// <c>matrix(a b c d e f)</c> — the general affine the other five are special cases of, and the
    /// one a file written by an application rather than by hand most often carries.
    /// </summary>
    /// <remarks>
    /// SVG 1.1 §7.4 spells it column-major: <c>x' = a·x + c·y + e</c> and <c>y' = b·x + d·y + f</c>,
    /// so <c>b</c> and <c>c</c> are the pair a reader transposes. The six entries here are distinct
    /// and the two probe points are the basis vectors, which is what makes the row falsifiable —
    /// under a symmetric matrix, or with the origin as the only probe, a transposed <c>b</c>/<c>c</c>
    /// would land on the right answer and the shear would reach every icon in silence.
    /// </remarks>
    [Fact]
    public void A_matrix_transform_is_the_map_the_specification_names()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="matrix(2 3 5 7 11 13)"><path d="M1 0L0 1Z"/></g>"""));

        // (1,0) -> (2·1 + 5·0 + 11, 3·1 + 7·0 + 13) = (13, 16)
        // (0,1) -> (2·0 + 5·1 + 11, 3·0 + 7·1 + 13) = (16, 20)
        SvgGeometry.Endpoints(path).ShouldBe(
            [(13.0, 16.0), (16.0, 20.0)],
            "matrix(a b c d e f) is x' = a·x + c·y + e, y' = b·x + d·y + f — SVG 1.1 §7.4.");
    }

    /// <summary>
    /// <c>skewY(a)</c> is the other shear, and the one a copy-paste of <c>skewX</c> would satisfy
    /// with nobody noticing.
    /// </summary>
    /// <remarks>
    /// The two differ on exactly this point: <c>skewY</c> takes (10,0) to (10,10), while
    /// <c>skewX</c> leaves it where it is. The second half is the control, so the first is an
    /// assertion about <c>skewY</c> rather than about there being a shear at all.
    /// </remarks>
    [Fact]
    public void SkewY_shears_the_axis_skewX_leaves_alone()
    {
        IReadOnlyList<IrPathSeg> sheared = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="skewY(45)"><path d="M0 0L10 0Z"/></g>"""));

        (double x, double y) = SvgGeometry.Endpoints(sheared)[1];
        x.ShouldBe(10.0, tolerance: 1e-12);
        y.ShouldBe(10.0, tolerance: 1e-12, "skewY(45) is y' = y + tan(45)·x.");

        IReadOnlyList<IrPathSeg> untouched = SvgHarness.OneFill(SvgHarness.Body(
            """<g transform="skewX(45)"><path d="M0 0L10 0Z"/></g>"""));

        (double cx, double cy) = SvgGeometry.Endpoints(untouched)[1];
        cx.ShouldBe(10.0, tolerance: 1e-12);
        cy.ShouldBe(0.0, tolerance: 1e-12, "skewX moves a point off the x axis by tan(a)·y, and y is 0 here.");
    }

    /// <summary>
    /// A circle's cubics lie on the circle, and its cardinal points are on the curve. At a 20 pt
    /// radius the rule's split is eight equal segments, so every quarter turn lands on one.
    /// </summary>
    [Fact]
    public void A_circles_cubics_pass_through_its_cardinal_points()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(
            SvgHarness.Body("""<circle cx="50" cy="50" r="20"/>"""));

        SvgGeometry.PassesThrough(path, 70, 50).ShouldBeTrue("the +x cardinal point, where SVG 2's shape-to-path equivalence starts");
        SvgGeometry.PassesThrough(path, 50, 70, 1e-9).ShouldBeTrue("the +y cardinal point");
        SvgGeometry.PassesThrough(path, 30, 50, 1e-9).ShouldBeTrue("the -x cardinal point");
        SvgGeometry.PassesThrough(path, 50, 30, 1e-9).ShouldBeTrue("the -y cardinal point");

        SvgGeometry.WorstEllipseResidual(path, 50, 50, 20, 20).ShouldBeLessThanOrEqualTo(SvgArcs.Quantum);
    }

    /// <summary>An ellipse is the circle's rule with two radii.</summary>
    [Fact]
    public void An_ellipse_lies_on_its_own_curve()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(
            SvgHarness.Body("""<ellipse cx="50" cy="50" rx="40" ry="15"/>"""));

        SvgGeometry.WorstEllipseResidual(path, 50, 50, 40, 15).ShouldBeLessThanOrEqualTo(SvgArcs.Quantum);
        SvgGeometry.PassesThrough(path, 90, 50).ShouldBeTrue();
    }

    /// <summary>SVG 1.1 §9.2's auto-rounding: one radius supplies the other, and both are clamped.</summary>
    [Theory]
    [InlineData("""rx="5" """, 5.0, 5.0)]
    [InlineData("""ry="5" """, 5.0, 5.0)]
    [InlineData("""rx="5" ry="3" """, 5.0, 3.0)]
    [InlineData("""rx="500" ry="500" """, 20.0, 10.0)]
    public void Rect_corner_radii_follow_the_auto_and_clamp_rules(string attributes, double rx, double ry)
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(SvgHarness.Body(
            $"""<rect x="0" y="0" width="40" height="20" {attributes}/>"""));

        // The path starts at (rx, 0) -- the first straight run's left end on the top edge.
        SvgGeometry.Endpoints(path)[0].ShouldBe((rx, 0.0));

        // ... and the last corner returns to it, having come up the left edge from (0, ry).
        SvgGeometry.PassesThrough(path, 0, ry, 1e-9).ShouldBeTrue();
    }

    /// <summary>A zero radius squares the corners; no radius at all is the same four lines.</summary>
    [Fact]
    public void A_zero_corner_radius_is_a_square_corner()
    {
        IReadOnlyList<IrPathSeg> zero = SvgHarness.OneFill(
            SvgHarness.Body("""<rect x="0" y="0" width="40" height="20" rx="0"/>"""));

        IReadOnlyList<IrPathSeg> none = SvgHarness.OneFill(
            SvgHarness.Body("""<rect x="0" y="0" width="40" height="20"/>"""));

        SvgGeometry.Describe(zero).ShouldBe(SvgGeometry.Describe(none));
        zero.Select(segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'Z']);
    }

    /// <summary>
    /// A rounded rect's corner arcs are the arc rule's, so the emitted curve lies on the corner
    /// ellipse to within the quantum.
    /// </summary>
    [Fact]
    public void Rounded_rect_corners_are_quarter_ellipses()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(SvgHarness.Body(
            """<rect x="10" y="10" width="80" height="60" rx="8" ry="6"/>"""));

        // Every sampled point is inside the rectangle and, near a corner, on that corner's ellipse.
        foreach ((double x, double y) in SvgGeometry.Sample(path))
        {
            x.ShouldBeInRange(10 - SvgArcs.Quantum, 90 + SvgArcs.Quantum);
            y.ShouldBeInRange(10 - SvgArcs.Quantum, 70 + SvgArcs.Quantum);
        }

        // The top-right corner ellipse is centred at (82,16) with radii 8 and 6.
        foreach ((double x, double y) in SvgGeometry.Sample(path).Where(p => p.X > 82 && p.Y < 16))
        {
            double dx = (x - 82) / 8;
            double dy = (y - 16) / 6;
            Math.Sqrt((dx * dx) + (dy * dy)).ShouldBe(1.0, tolerance: SvgArcs.Quantum / 6);
        }
    }

    /// <summary>
    /// A <c>polygon</c> closes and a <c>polyline</c> does not; a <c>line</c> has no interior, so
    /// nothing fills it.
    /// </summary>
    [Fact]
    public void Polygon_closes_polyline_does_not_and_a_line_never_fills()
    {
        SvgHarness.OneFill(SvgHarness.Body("""<polygon points="0,0 10,0 10,10"/>"""))
            .Select(segment => segment.Cmd)
            .ShouldBe(['M', 'L', 'L', 'Z']);

        SvgHarness.OneFill(SvgHarness.Body("""<polyline points="0,0 10,0 10,10"/>"""))
            .Select(segment => segment.Cmd)
            .ShouldBe(['M', 'L', 'L']);

        SvgTranslation line = SvgHarness.Body("""<line x1="0" y1="0" x2="10" y2="10" stroke-miterlimit="10" stroke="#000"/>""");
        line.Ops.OfType<IrFillPathOp>().ShouldBeEmpty("a line has no interior, so a fillPath over it would paint nothing");
        line.Ops.OfType<IrStrokePathOp>().Count().ShouldBe(1);
    }

    /// <summary>An odd <c>points</c> list is malformed and refuses the picture.</summary>
    [Fact]
    public void An_odd_points_list_refuses_the_picture()
    {
        SvgTranslation translation = SvgHarness.Body("""<polygon points="0,0 10,0 10"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe("polygon");
    }

    /// <summary>
    /// SVG 1.1's "a value of zero disables rendering": nothing is drawn, and it is not a gap to
    /// report — the author asked for it.
    /// </summary>
    [Theory]
    [InlineData("""<rect x="0" y="0" width="0" height="20"/>""")]
    [InlineData("""<circle cx="10" cy="10" r="0"/>""")]
    [InlineData("""<ellipse cx="10" cy="10" rx="5" ry="0"/>""")]
    public void A_zero_sized_shape_draws_nothing_and_reports_nothing(string body)
    {
        SvgTranslation translation = SvgHarness.Body(body);

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
        translation.Ops.OfType<IrFillPathOp>().ShouldBeEmpty();
    }

    /// <summary>A negative extent is an error in SVG 1.1, and a value no FS-01 §2.1.1 table names.</summary>
    [Theory]
    [InlineData("""<rect x="0" y="0" width="-5" height="20"/>""", "rect")]
    [InlineData("""<circle cx="10" cy="10" r="-2"/>""", "circle")]
    [InlineData("""<rect x="0" y="0" width="5" height="20" rx="-1"/>""", "rect")]
    public void A_negative_extent_refuses_the_picture(string body, string construct)
    {
        SvgTranslation translation = SvgHarness.Body(body);

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(construct);
    }

    /// <summary>
    /// A unit suffix is a value no table names, so it falls back rather than being converted —
    /// the narrowing FS-01 <b>OPEN-44</b> carries.
    /// </summary>
    [Theory]
    [InlineData("10pt")]
    [InlineData("10px")]
    [InlineData("50%")]
    public void A_length_with_a_unit_suffix_is_not_carried(string width)
    {
        SvgTranslation translation = SvgHarness.Body($"""<rect x="0" y="0" width="{width}" height="20"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe("rect");
    }
}
