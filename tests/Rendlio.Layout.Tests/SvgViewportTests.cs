using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §2.1.1's viewport paragraph: "<c>viewBox</c> maps onto the anchor rectangle under
/// <c>preserveAspectRatio</c>, default <c>xMidYMid meet</c>", clipped to the frame unconditionally
/// and additionally to the viewBox unless <c>overflow: visible</c>.
/// </summary>
/// <remarks>
/// A 100×50 viewBox in a 60×60 frame is the shape every alignment keyword can be read off: the
/// uniform <c>meet</c> scale is 0.6 and leaves 30 pt of height over, the <c>slice</c> scale is 1.2
/// and overflows 60 pt of width, and <c>none</c> takes both scales independently.
/// </remarks>
public sealed class SvgViewportTests
{
    private static readonly IrRect SixtySquare = new(0, 0, 60, 60);

    /// <summary>Every alignment keyword places the viewBox where SVG 1.1 §7.8 says it does.</summary>
    [Theory]
    // meet: the box scales by 0.6 to 60x30, and the keyword distributes the 30 pt left over in y.
    [InlineData("xMinYMin meet", 0.0, 0.0, 60.0, 30.0)]
    [InlineData("xMidYMin meet", 0.0, 0.0, 60.0, 30.0)]
    [InlineData("xMaxYMin meet", 0.0, 0.0, 60.0, 30.0)]
    [InlineData("xMinYMid meet", 0.0, 15.0, 60.0, 45.0)]
    [InlineData("xMidYMid meet", 0.0, 15.0, 60.0, 45.0)]
    [InlineData("xMaxYMax meet", 0.0, 30.0, 60.0, 60.0)]
    [InlineData("xMinYMid", 0.0, 15.0, 60.0, 45.0)]
    // slice: the box scales by 1.2 to 120x60, and the keyword distributes the 60 pt overflow in x.
    [InlineData("xMinYMin slice", 0.0, 0.0, 120.0, 60.0)]
    [InlineData("xMidYMid slice", -30.0, 0.0, 90.0, 60.0)]
    [InlineData("xMaxYMax slice", -60.0, 0.0, 60.0, 60.0)]
    // none: both axes scale independently and fill the frame exactly.
    [InlineData("none", 0.0, 0.0, 60.0, 60.0)]
    public void Each_aspect_ratio_places_the_viewbox_where_the_specification_says(
        string ratio,
        double x0,
        double y0,
        double x1,
        double y1)
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document(
                """<rect x="0" y="0" width="100" height="50"/>""",
                viewBox: "0 0 100 50",
                rootAttributes: $""" preserveAspectRatio="{ratio}" """),
            frame: SixtySquare);

        List<(double X, double Y)> corners = SvgGeometry.Endpoints(SvgHarness.OneFill(translation));

        corners[0].X.ShouldBe(x0, tolerance: 1e-12);
        corners[0].Y.ShouldBe(y0, tolerance: 1e-12);
        corners[2].X.ShouldBe(x1, tolerance: 1e-12);
        corners[2].Y.ShouldBe(y1, tolerance: 1e-12);
    }

    /// <summary>
    /// One <c>clipRect</c>, and it is the frame intersected with the viewBox's image: under
    /// <c>meet</c> that is the letterboxed inner rectangle, under <c>slice</c> it is the frame.
    /// </summary>
    [Theory]
    [InlineData("xMidYMid meet", 0.0, 15.0, 60.0, 30.0)]
    [InlineData("xMinYMin meet", 0.0, 0.0, 60.0, 30.0)]
    [InlineData("xMidYMid slice", 0.0, 0.0, 60.0, 60.0)]
    [InlineData("none", 0.0, 0.0, 60.0, 60.0)]
    public void The_overflow_clip_is_the_viewbox_intersected_with_the_frame(
        string ratio,
        double x,
        double y,
        double width,
        double height)
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document(
                """<rect x="0" y="0" width="100" height="50"/>""",
                viewBox: "0 0 100 50",
                rootAttributes: $""" preserveAspectRatio="{ratio}" """),
            frame: SixtySquare);

        IrClipRectOp clip = translation.Ops.OfType<IrClipRectOp>().Single();

        clip.Rect.X.ShouldBe(x, tolerance: 1e-12);
        clip.Rect.Y.ShouldBe(y, tolerance: 1e-12);
        clip.Rect.W.ShouldBe(width, tolerance: 1e-12);
        clip.Rect.H.ShouldBe(height, tolerance: 1e-12);
    }

    /// <summary>
    /// The initial fit measures the letterbox it leaves and grades nothing: whether a letterbox is a
    /// deviation needs the frame to be the picture's own, which only the caller knows
    /// (<see cref="SvgTranslation.Letterbox"/>). Spelling the initial value out changes nothing.
    /// </summary>
    /// <param name="viewBox">The root's viewBox, in the 60 pt square frame.</param>
    /// <param name="rootAttributes">Extra root markup.</param>
    /// <param name="letterbox">The frame left unfilled, pt.</param>
    [Theory]
    [InlineData("0 0 100 50", "", 30.0)]
    [InlineData("0 0 50 100", "", 30.0)]
    [InlineData("0 0 100 100", "", 0.0)]
    [InlineData("0 0 100 50", """ preserveAspectRatio="xMidYMid meet" """, 30.0)]
    [InlineData("0 0 100 50", """ preserveAspectRatio="xMidYMid" """, 30.0)]
    public void The_initial_fit_measures_its_letterbox_and_grades_nothing(string viewBox, string rootAttributes, double letterbox)
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document("""<rect width="10" height="10"/>""", viewBox, rootAttributes),
            frame: SixtySquare);

        translation.Letterbox.ShouldBe(letterbox, tolerance: 1e-12);
        translation.Findings.ShouldBeEmpty();
        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
    }

    /// <summary>
    /// Any other stated fit is the construct table's row — a finding — and measures no letterbox, so
    /// a caller that reports both never names the construct twice.
    /// </summary>
    /// <param name="ratio">The stated <c>preserveAspectRatio</c>.</param>
    [Theory]
    [InlineData("xMinYMin meet")]
    [InlineData("xMidYMid slice")]
    [InlineData("none")]
    public void Any_other_stated_fit_is_a_finding_and_measures_no_letterbox(string ratio)
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document(
                """<rect width="10" height="10"/>""",
                viewBox: "0 0 100 50",
                rootAttributes: $""" preserveAspectRatio="{ratio}" """),
            frame: SixtySquare);

        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.PreserveAspectRatio);
        translation.Letterbox.ShouldBe(0.0);
    }

    /// <summary>
    /// A root with no <c>viewBox</c> fits its intrinsic size and measures no letterbox: the viewport
    /// rule's letterbox is about a stated viewBox, the case the oracle measured.
    /// </summary>
    [Fact]
    public void A_root_without_a_viewbox_measures_no_letterbox()
    {
        SvgTranslation translation = SvgHarness.Translate(
            """<svg xmlns="http://www.w3.org/2000/svg" width="100" height="50"><rect width="10" height="10"/></svg>""",
            frame: SixtySquare);

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Letterbox.ShouldBe(0.0);
    }

    /// <summary>The ops are wrapped <c>save</c> / <c>clipRect</c> / … / <c>restore</c>, balanced.</summary>
    [Fact]
    public void The_picture_is_wrapped_in_one_balanced_save_and_restore()
    {
        SvgTranslation translation = SvgHarness.Body("""<rect width="10" height="10"/>""");

        translation.Ops[0].ShouldBeOfType<IrSaveOp>();
        translation.Ops[1].ShouldBeOfType<IrClipRectOp>();
        translation.Ops[^1].ShouldBeOfType<IrRestoreOp>();

        translation.Ops.OfType<IrSaveOp>().Count()
            .ShouldBe(translation.Ops.OfType<IrRestoreOp>().Count());
    }

    /// <summary>A viewBox with a non-zero origin translates the content.</summary>
    [Fact]
    public void A_viewbox_origin_translates_the_content()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(
            SvgHarness.Body("""<rect x="10" y="10" width="10" height="10"/>""", viewBox: "10 10 100 100"));

        SvgGeometry.Endpoints(path)[0].ShouldBe((0.0, 0.0), "(10,10) is the viewBox's own origin");
    }

    /// <summary>
    /// With no <c>viewBox</c>, <c>width</c>/<c>height</c> are the intrinsic size — "used only when
    /// <c>viewBox</c> is absent".
    /// </summary>
    [Fact]
    public void The_intrinsic_size_is_the_extent_when_there_is_no_viewbox()
    {
        SvgTranslation translation = SvgHarness.Translate(
            """<svg xmlns="http://www.w3.org/2000/svg" width="50" height="50"><rect x="0" y="0" width="50" height="50"/></svg>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        SvgGeometry.Endpoints(SvgHarness.OneFill(translation))[2].ShouldBe((100.0, 100.0));
    }

    /// <summary>
    /// A root with neither a viewBox nor a declared size takes SVG 1.1 §7.2's <c>100%</c> default,
    /// which for the root is the frame: user units become points, one for one.
    /// </summary>
    [Fact]
    public void A_root_with_no_declared_size_fills_the_frame_one_to_one()
    {
        SvgTranslation translation = SvgHarness.Translate(
            """<svg xmlns="http://www.w3.org/2000/svg"><rect x="10" y="20" width="30" height="40"/></svg>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        SvgGeometry.Endpoints(SvgHarness.OneFill(translation))[0].ShouldBe((10.0, 20.0));
        SvgGeometry.Endpoints(SvgHarness.OneFill(translation))[2].ShouldBe((40.0, 60.0));
    }

    /// <summary>
    /// A declared size this subset cannot read is a different case: it is a value no table names,
    /// and §2.1.1's closing rule puts it on the not-carried path rather than guessing an extent.
    /// </summary>
    [Fact]
    public void A_root_whose_declared_size_is_a_percentage_is_not_carried()
    {
        SvgTranslation translation = SvgHarness.Translate(
            """<svg xmlns="http://www.w3.org/2000/svg" width="100%" height="100%"><rect width="10" height="10"/></svg>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.ViewBox);
    }

    /// <summary>
    /// SVG 1.1 §7.7: a zero viewBox width or height "disables rendering of the element". The author
    /// asked for nothing, so nothing is drawn and nothing is reported.
    /// </summary>
    [Fact]
    public void A_zero_viewbox_draws_nothing_and_reports_nothing()
    {
        SvgTranslation translation = SvgHarness.Body("""<rect width="10" height="10"/>""", viewBox: "0 0 0 100");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.ShouldBeEmpty();
        translation.Findings.ShouldBeEmpty();
    }

    /// <summary>A negative viewBox extent is an error in SVG 1.1 and a value no table names.</summary>
    [Theory]
    [InlineData("0 0 -100 100")]
    [InlineData("0 0 100")]
    [InlineData("a b c d")]
    public void A_malformed_viewbox_is_not_carried(string viewBox)
    {
        SvgTranslation translation = SvgHarness.Body("""<rect width="10" height="10"/>""", viewBox: viewBox);

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.ViewBox);
    }

    /// <summary>A nested <c>svg</c> establishes a new viewport and clip.</summary>
    [Fact]
    public void A_nested_svg_establishes_a_new_viewport_and_clip()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<svg x="20" y="20" width="40" height="40" viewBox="0 0 10 10"><rect x="0" y="0" width="20" height="20"/></svg>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);

        // The inner viewBox is 10 units across in a 40 pt viewport, so the rect scales by 4 and is
        // clipped to the nested viewport at (20,20,40,40).
        translation.Ops.OfType<IrClipRectOp>().Select(op => op.Rect).ShouldContain(new IrRect(20, 20, 40, 40));
        SvgGeometry.Endpoints(SvgHarness.OneFill(translation))[0].ShouldBe((20.0, 20.0));
    }

    /// <summary>
    /// A viewport under a rotation has no <c>clipRect</c> expression at all, which is the spill
    /// §2.1.1's not-carried table is about.
    /// </summary>
    [Fact]
    public void A_rotated_nested_viewport_is_not_carried()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<g transform="rotate(30)"><svg x="0" y="0" width="40" height="40" viewBox="0 0 10 10"><rect width="10" height="10"/></svg></g>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.Viewport);
    }

    /// <summary>A quarter turn swaps the axes and still leaves a rectangle, so it is carried.</summary>
    [Fact]
    public void A_quarter_turn_still_leaves_an_axis_aligned_viewport()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<g transform="rotate(90)"><svg x="0" y="0" width="40" height="40" viewBox="0 0 10 10"><rect width="10" height="10"/></svg></g>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.OfType<IrClipRectOp>().Count().ShouldBe(2, "the frame's, and the nested viewport's");
    }

    /// <summary>
    /// <c>preserveAspectRatio</c>'s keywords are <b>case-sensitive</b>, so a re-cased spelling is a
    /// value no table names rather than the nearest legal one.
    /// </summary>
    /// <remarks>
    /// SVG 1.1 §7.8's grammar spells `xMidYMid`, `meet` and `slice` exactly, and §2.1.1's closing
    /// rule puts a spelling none of its tables names on the not-carried path. This is the one value
    /// in the subset that is not a CSS keyword, so the ASCII-insensitive fold that makes `MITER`
    /// and `miter` one value deliberately does not reach it — which is what these rows pin.
    /// </remarks>
    [Theory]
    [InlineData("XMIDYMID SLICE")]
    [InlineData("xmidymid slice")]
    [InlineData("xMidYmid meet")]
    [InlineData("xMidYMid MEET")]
    [InlineData("XMinYMax")]
    public void An_aspect_ratio_keyword_in_the_wrong_case_is_not_carried(string value)
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document(
                """<rect width="10" height="10"/>""",
                rootAttributes: $""" preserveAspectRatio="{value}" """));

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(
            SvgConstructs.PreserveAspectRatio,
            "the attribute names itself, per §2.1.1's closing rule");
    }

    /// <summary>The nine align keywords in their own spelling, so the rows above are not vacuous.</summary>
    [Theory]
    [InlineData("xMinYMin")]
    [InlineData("xMidYMin")]
    [InlineData("xMaxYMin")]
    [InlineData("xMinYMid")]
    [InlineData("xMidYMid")]
    [InlineData("xMaxYMid")]
    [InlineData("xMinYMax")]
    [InlineData("xMidYMax")]
    [InlineData("xMaxYMax")]
    public void Every_align_keyword_is_read_in_the_specs_own_case(string align)
    {
        foreach (string value in new[] { align, $"{align} meet", $"{align} slice" })
        {
            SvgTranslation translation = SvgHarness.Translate(
                SvgHarness.Document(
                    """<rect width="10" height="10"/>""",
                    rootAttributes: $""" preserveAspectRatio="{value}" """));

            translation.Outcome.ShouldNotBe(SvgOutcome.Unsupported, value);
        }
    }
}
