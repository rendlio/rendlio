using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// One case per row of FS-01 §2.1.1's three construct tables. A row graded <c>approximated</c> or
/// not-carried must yield <b>exactly that finding and no other</b>; a row graded <c>rendered</c>
/// must yield none.
/// </summary>
/// <remarks>
/// The tables are the requirement, so the assertions are written against the grade rather than
/// against a shape of output that happens to follow from it. Two properties matter as much as the
/// grade itself and are asserted everywhere below: the not-carried path emits <b>no ops</b> and
/// <b>exactly one</b> entry ("the whole picture is replaced, so no further construct is examined
/// and none of the in-place rows above can fire beside it"), and W4105 is once per picture and
/// distinct construct rather than once per occurrence.
/// </remarks>
public sealed class SvgConstructTableTests
{
    // ------------------------------------------------- approximated in place

    /// <summary>
    /// <c>opacity</c> &lt; 1 on a <c>g</c> with more than one <b>overlapping</b> child. A single
    /// child, or children that do not overlap, is exact and stays <c>rendered</c>.
    /// </summary>
    [Fact]
    public void Group_opacity_over_overlapping_children_is_approximated()
    {
        SvgTranslation overlapping = SvgHarness.Body(
            """<g opacity="0.5"><rect x="0" y="0" width="50" height="50"/><rect x="25" y="25" width="50" height="50"/></g>""");

        overlapping.Outcome.ShouldBe(SvgOutcome.Approximated);
        SvgHarness.OnlyFinding(overlapping).Construct.ShouldBe(SvgConstructs.Opacity);

        // Folded into each child's alpha whatever the grade -- the picture is still drawn.
        overlapping.Ops.OfType<IrFillPathOp>().Count().ShouldBe(2);
        overlapping.Ops.OfType<IrFillPathOp>().First().Rgba.ShouldBe(0x00000080u);
    }

    /// <summary>The two exact arms of the same row: one child, and children that do not overlap.</summary>
    [Theory]
    [InlineData("""<g opacity="0.5"><rect x="0" y="0" width="50" height="50"/></g>""", "a single child")]
    [InlineData("""<g opacity="0.5"><rect x="0" y="0" width="10" height="10"/><rect x="50" y="50" width="10" height="10"/></g>""", "children that do not overlap")]
    public void Group_opacity_that_is_exact_stays_rendered(string body, string why)
    {
        SvgTranslation translation = SvgHarness.Body(body);

        translation.Outcome.ShouldBe(SvgOutcome.Rendered, why);
        translation.Findings.ShouldBeEmpty(why);
    }

    /// <summary>
    /// <c>opacity</c> on a <b>leaf</b> is exact by the <c>rendered</c> table, however many ops the
    /// element emits.
    /// </summary>
    [Fact]
    public void Opacity_on_a_leaf_is_rendered()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<rect x="0" y="0" width="50" height="50" opacity="0.5" fill="#ff0000" stroke="#00ff00" stroke-miterlimit="10"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(0xFF000080u);
        translation.Ops.OfType<IrStrokePathOp>().Single().Rgba.ShouldBe(0x00FF0080u);
    }

    /// <summary>
    /// <c>stroke-dashoffset</c> that does not land on an entry boundary: the offset is dropped and
    /// the dash starts at phase 0.
    /// </summary>
    [Fact]
    public void A_dash_offset_off_a_boundary_is_approximated()
    {
        SvgTranslation translation = Dashed("""stroke-dasharray="4 2" stroke-dashoffset="1" """);

        translation.Outcome.ShouldBe(SvgOutcome.Approximated);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.StrokeDashOffset);
        translation.Ops.OfType<IrStrokePathOp>().Single().Dash.ShouldBe([4.0, 2.0]);
    }

    /// <summary>Absent, zero, or a whole number of periods: the array as written, exact.</summary>
    [Theory]
    [InlineData("""stroke-dasharray="4 2" """)]
    [InlineData("""stroke-dasharray="4 2" stroke-dashoffset="0" """)]
    [InlineData("""stroke-dasharray="4 2" stroke-dashoffset="6" """)]
    [InlineData("""stroke-dasharray="4 2" stroke-dashoffset="12" """)]
    [InlineData("""stroke-dasharray="4 2" stroke-dashoffset="-6" """)]
    public void A_dash_offset_on_a_whole_period_is_rendered(string attributes)
    {
        SvgTranslation translation = Dashed(attributes);

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.OfType<IrStrokePathOp>().Single().Dash.ShouldBe([4.0, 2.0]);
    }

    /// <summary>
    /// An offset landing on an even-indexed entry boundary <b>rotates</b> the array and is exact.
    /// An odd boundary starts the pattern at a gap, which a phase-less <c>dash</c> cannot draw, so
    /// it takes the "otherwise" arm.
    /// </summary>
    [Fact]
    public void A_dash_offset_on_an_entry_boundary_rotates_the_array()
    {
        SvgTranslation rotated = Dashed("""stroke-dasharray="1 2 3 4" stroke-dashoffset="3" """);

        rotated.Outcome.ShouldBe(SvgOutcome.Rendered);
        rotated.Ops.OfType<IrStrokePathOp>().Single().Dash.ShouldBe(
            [3.0, 4.0, 1.0, 2.0],
            "an offset of 1+2 starts the pattern at the third entry, which is another `on` -- so "
                + "rotating left by two carries it exactly.");

        SvgTranslation odd = Dashed("""stroke-dasharray="1 2 3 4" stroke-dashoffset="1" """);

        odd.Outcome.ShouldBe(SvgOutcome.Approximated);
        SvgHarness.OnlyFinding(odd).Construct.ShouldBe(SvgConstructs.StrokeDashOffset);
        odd.Ops.OfType<IrStrokePathOp>().Single().Dash.ShouldBe([1.0, 2.0, 3.0, 4.0]);
    }

    /// <summary>An odd count is doubled; an empty or <c>none</c> array is solid.</summary>
    [Fact]
    public void An_odd_dash_count_is_doubled_and_an_empty_one_is_solid()
    {
        Dashed("""stroke-dasharray="4 2 1" """).Ops.OfType<IrStrokePathOp>().Single().Dash
            .ShouldBe([4.0, 2.0, 1.0, 4.0, 2.0, 1.0]);

        Dashed("""stroke-dasharray="none" """).Ops.OfType<IrStrokePathOp>().Single().Dash.ShouldBeNull();
        Dashed("""stroke-dasharray="0 0" """).Ops.OfType<IrStrokePathOp>().Single().Dash.ShouldBeNull();
    }

    /// <summary>
    /// <c>stroke-miterlimit</c> other than 10: <c>strokePath</c> carries no miter-limit field, so
    /// the emitter's PDF default of 10 stands. SVG's own initial value is 4, which is why the row
    /// "fires for essentially every miter join".
    /// </summary>
    [Fact]
    public void A_miter_limit_other_than_ten_is_approximated()
    {
        SvgTranslation declared = SvgHarness.Body(
            """<rect width="10" height="10" fill="none" stroke="#000" stroke-miterlimit="4"/>""");

        declared.Outcome.ShouldBe(SvgOutcome.Approximated);
        SvgHarness.OnlyFinding(declared).Construct.ShouldBe(SvgConstructs.StrokeMiterLimit);

        SvgTranslation initial = SvgHarness.Body(
            """<rect width="10" height="10" fill="none" stroke="#000"/>""");

        initial.Outcome.ShouldBe(
            SvgOutcome.Approximated,
            "SVG's initial miter limit is 4, so a stroke that declares nothing is already deviating.");

        SvgTranslation exact = SvgHarness.Body(
            """<rect width="10" height="10" fill="none" stroke="#000" stroke-miterlimit="10"/>""");

        exact.Outcome.ShouldBe(SvgOutcome.Rendered, "10 is the one value that renders exactly.");
    }

    /// <summary>
    /// <c>stroke-width</c> under a non-uniform CTM scale: one IR width cannot be two, so the
    /// geometric mean of the two axis scales is used.
    /// </summary>
    [Fact]
    public void A_non_uniform_scale_approximates_the_stroke_width()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<g transform="scale(2,8)"><rect width="10" height="10" fill="none" stroke="#000" stroke-width="1" stroke-miterlimit="10"/></g>""");

        translation.Outcome.ShouldBe(SvgOutcome.Approximated);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.StrokeWidth);
        translation.Ops.OfType<IrStrokePathOp>().Single().WidthPt.ShouldBe(4.0, tolerance: 1e-12);
    }

    /// <summary>A uniform scale, including one under a rotation, is exact.</summary>
    [Fact]
    public void A_uniform_scale_carries_the_stroke_width_exactly()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<g transform="rotate(37) scale(3)"><rect width="10" height="10" fill="none" stroke="#000" stroke-width="2" stroke-miterlimit="10"/></g>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.OfType<IrStrokePathOp>().Single().WidthPt.ShouldBe(6.0, tolerance: 1e-12);
    }

    /// <summary>
    /// A nested viewport's <c>preserveAspectRatio</c> is honoured, as Excel's export honours it: the
    /// default fits a 2 : 1 viewBox into a square viewport, and <c>none</c> fills it.
    /// </summary>
    /// <param name="attribute">What the nested <c>svg</c> states.</param>
    /// <param name="top">Where the picture's own 2 : 1 rectangle begins.</param>
    /// <param name="height">How high it is.</param>
    [Theory]
    [InlineData("", 10.0, 20.0)]
    [InlineData("""preserveAspectRatio="xMidYMid meet" """, 10.0, 20.0)]
    [InlineData("""preserveAspectRatio="none" """, 0.0, 40.0)]
    public void A_nested_viewports_aspect_ratio_is_honoured(string attribute, double top, double height)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<svg width="40" height="40" viewBox="0 0 10 5" {attribute}><rect width="10" height="5"/></svg>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        List<(double X, double Y)> corners = SvgGeometry.Endpoints(SvgHarness.OneFill(translation));
        corners[0].ShouldBe((0.0, top));
        corners[2].ShouldBe((40.0, top + height));
    }

    /// <summary><c>overflow: visible</c> is honoured on a nested viewport, as in Excel's export.</summary>
    [Fact]
    public void A_nested_viewports_visible_overflow_is_drawn()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<svg width="40" height="40" style="overflow:visible"><rect x="-50" y="-50" width="10" height="10"/></svg>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);

        // The frame clip stays unconditional: one clipRect, and it is the frame.
        translation.Ops.OfType<IrClipRectOp>().Single().Rect.ShouldBe(SvgHarness.UnitFrame);
    }

    // ------------------------------------------------- not carried

    /// <summary>
    /// Every element the not-carried table names: no ops, exactly one entry, graded
    /// <c>unsupported</c> and naming the construct.
    /// </summary>
    [Theory]
    [InlineData("linearGradient")]
    [InlineData("radialGradient")]
    [InlineData("pattern")]
    [InlineData("mask")]
    [InlineData("filter")]
    [InlineData("text")]
    [InlineData("tspan")]
    [InlineData("textPath")]
    [InlineData("image")]
    [InlineData("marker")]
    [InlineData("foreignObject")]
    [InlineData("switch")]
    public void Every_not_carried_element_replaces_the_whole_picture(string element)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<rect width="10" height="10"/><{element}/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        translation.Ops.ShouldBeEmpty("the whole picture is replaced by the package's PNG blip");

        SvgFinding finding = SvgHarness.OnlyFinding(translation);
        finding.Construct.ShouldBe(element);
        finding.Grade.ShouldBe(FeatureStatus.Unsupported);
    }

    /// <summary>An element no table names at all takes the same path: not carried rather than half-drawn.</summary>
    [Fact]
    public void An_unrecognised_element_that_may_draw_is_not_carried()
    {
        SvgTranslation translation = SvgHarness.Body("""<rect width="10" height="10"/><nonesuch/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe("nonesuch");
    }

    /// <summary>
    /// The first not-carried construct is the only entry, whatever else the picture contains —
    /// none of the in-place rows may fire beside it.
    /// </summary>
    [Fact]
    public void Exactly_one_entry_survives_the_not_carried_path()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<rect width="10" height="10" stroke="#000" stroke-miterlimit="4"/><filter/><mask/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        translation.Findings.Count.ShouldBe(1);
        translation.Findings[0].Construct.ShouldBe("filter");
    }

    /// <summary>
    /// A <c>clipPath</c> of one axis-aligned <c>rect</c> becomes a <c>clipRect</c>, exact; anything
    /// else is not carried.
    /// </summary>
    [Fact]
    public void A_single_axis_aligned_rect_clip_is_exact()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<defs><clipPath id="c"><rect x="10" y="20" width="30" height="40"/></clipPath></defs><rect width="100" height="100" clip-path="url(#c)"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.OfType<IrClipRectOp>().Select(op => op.Rect).ShouldContain(new IrRect(10, 20, 30, 40));
    }

    /// <summary>Everything else a <c>clipPath</c> can hold has no IR expression.</summary>
    [Theory]
    [InlineData("""<circle cx="5" cy="5" r="5"/>""", "a circle")]
    [InlineData("""<rect width="10" height="10" rx="2"/>""", "a rounded rect")]
    [InlineData("""<rect width="10" height="10"/><rect x="20" width="10" height="10"/>""", "two rects")]
    [InlineData("""<rect width="10" height="10" transform="rotate(30)"/>""", "a rotated rect")]
    public void A_clip_path_that_is_not_one_axis_aligned_rect_is_not_carried(string content, string why)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<defs><clipPath id="c">{content}</clipPath></defs><rect width="100" height="100" clip-path="url(#c)"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported, why);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.ClipPath, why);
    }

    /// <summary>An unresolvable internal reference is the same as an unrecognised construct.</summary>
    [Theory]
    [InlineData("""<use href="#nothing"/>""", SvgConstructs.Use)]
    [InlineData("""<use xlink:href="other.svg#x"/>""", SvgConstructs.Use)]
    [InlineData("""<rect width="10" height="10" clip-path="url(#nothing)"/>""", SvgConstructs.ClipPath)]
    public void An_unresolvable_reference_is_not_carried(string body, string construct)
    {
        SvgTranslation translation = SvgHarness.Body(body);

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(construct);
    }

    // ------------------------------------------------- rendered, and silent

    /// <summary>
    /// <c>defs</c>, <c>use</c> and <c>symbol</c> are instantiated inline at each reference, with a
    /// <c>symbol</c>'s own <c>viewBox</c> establishing a viewport and clip.
    /// </summary>
    [Fact]
    public void Use_instantiates_the_referenced_element_inline()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<defs><rect id="r" width="10" height="10"/></defs><use href="#r" x="20" y="30"/><use href="#r" x="60" y="70"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);

        List<IrFillPathOp> fills = [.. translation.Ops.OfType<IrFillPathOp>()];
        fills.Count.ShouldBe(2, "one instantiation per reference");
        SvgGeometry.Endpoints(fills[0].Path)[0].ShouldBe((20.0, 30.0));
        SvgGeometry.Endpoints(fills[1].Path)[0].ShouldBe((60.0, 70.0));
    }

    /// <summary>A <c>symbol</c>'s own viewBox establishes a viewport and clip.</summary>
    [Fact]
    public void A_symbol_establishes_a_viewport_and_clip()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<defs><symbol id="s" viewBox="0 0 10 10"><rect width="10" height="10"/></symbol></defs><use href="#s" x="0" y="0" width="50" height="50"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);

        // The symbol's 10x10 box is fitted into the use's 50x50, so the rect is five times as wide.
        SvgGeometry.Endpoints(SvgHarness.OneFill(translation)).ShouldContain((50.0, 50.0));
        translation.Ops.OfType<IrClipRectOp>().Select(op => op.Rect).ShouldContain(new IrRect(0, 0, 50, 50));
    }

    /// <summary>
    /// "Reference cycles are refused — the picture takes the not-carried path." And it does not
    /// hang doing so.
    /// </summary>
    [Fact]
    public void A_use_cycle_is_refused_rather_than_followed()
    {
        SvgTranslation direct = SvgHarness.Body("""<g id="a"><use href="#a"/></g>""");

        direct.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(direct).Construct.ShouldBe(SvgConstructs.Use);

        SvgTranslation mutual = SvgHarness.Body(
            """<defs><g id="a"><use href="#b"/></g><g id="b"><use href="#a"/></g></defs><use href="#a"/>""");

        mutual.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(mutual).Construct.ShouldBe(SvgConstructs.Use);
    }

    /// <summary>
    /// <c>display: none</c> and <c>visibility: hidden</c>: the subtree is not drawn and is not
    /// reported — an author's own hidden element is not a fidelity gap.
    /// </summary>
    [Theory]
    [InlineData("""<g display="none"><filter/><rect width="10" height="10"/></g>""", "display:none removes the subtree, filter and all")]
    [InlineData("""<rect width="10" height="10" visibility="hidden"/>""", "visibility:hidden draws nothing")]
    public void A_hidden_subtree_is_neither_drawn_nor_reported(string body, string why)
    {
        SvgTranslation translation = SvgHarness.Body(body);

        translation.Outcome.ShouldBe(SvgOutcome.Rendered, why);
        translation.Findings.ShouldBeEmpty(why);
        translation.Ops.OfType<IrFillPathOp>().ShouldBeEmpty(why);
    }

    /// <summary><c>visibility</c> is inherited, and a descendant may turn it back on.</summary>
    [Fact]
    public void A_visible_child_of_a_hidden_group_is_drawn()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<g visibility="hidden"><rect width="10" height="10" visibility="visible"/></g>""");

        translation.Ops.OfType<IrFillPathOp>().Count().ShouldBe(1);
    }

    /// <summary>
    /// Scripting and animation are ignored with no entry; <c>title</c>, <c>desc</c>,
    /// <c>metadata</c> and <c>view</c> are skipped with their children; <c>a</c> earns none either
    /// and its children <b>are</b> drawn.
    /// </summary>
    [Theory]
    [InlineData("""<script>alert(1)</script><rect width="10" height="10"/>""", 1)]
    [InlineData("""<rect width="10" height="10"><animate attributeName="x" to="5"/></rect>""", 1)]
    [InlineData("""<title>An icon</title><desc>Drawn by hand</desc><metadata><x/></metadata><rect width="10" height="10"/>""", 1)]
    [InlineData("""<a href="https://example.invalid"><rect width="10" height="10"/></a>""", 1)]
    public void The_two_exceptions_earn_no_entry(string body, int fills)
    {
        SvgTranslation translation = SvgHarness.Body(body);

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
        translation.Ops.OfType<IrFillPathOp>().Count().ShouldBe(fills);
    }

    /// <summary>
    /// An element in a foreign namespace is not drawn, together with its children — SVG 1.1's own
    /// rule for one — and earns no entry either.
    /// </summary>
    [Fact]
    public void A_foreign_namespace_island_is_skipped_in_silence()
    {
        SvgTranslation translation = SvgHarness.Translate(
            """<svg xmlns="http://www.w3.org/2000/svg" xmlns:x="urn:example" viewBox="0 0 100 100"><x:thing><x:inner/><rect width="99" height="99"/></x:thing><rect width="10" height="10"/></svg>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
        translation.Ops.OfType<IrFillPathOp>().Count().ShouldBe(
            1,
            "the rect INSIDE the foreign island goes with it; the sibling after it is still drawn.");
    }

    /// <summary>
    /// W4105 is once per picture and distinct construct — "an icon whose four hundred joins all
    /// deviate is one entry, not four hundred".
    /// </summary>
    [Fact]
    public void One_entry_per_distinct_construct_and_not_per_occurrence()
    {
        SvgTranslation translation = SvgHarness.Body(
            string.Concat(Enumerable.Repeat(
                """<rect width="10" height="10" fill="none" stroke="#000" stroke-miterlimit="4"/>""",
                40)));

        translation.Outcome.ShouldBe(SvgOutcome.Approximated);
        translation.Findings.Count.ShouldBe(1);
        translation.Ops.OfType<IrStrokePathOp>().Count().ShouldBe(40);
    }

    // ------------------------------------------------- limits and the guard

    /// <summary>
    /// The guard's two size limits are the picture's: a long outline, a bitmap inside a logo and a deep
    /// tree each stop the read and are one finding, as the translator's own limits are. Excel writes the
    /// first two.
    /// </summary>
    /// <param name="kind">Which value is too large.</param>
    /// <param name="construct">The finding.</param>
    [Theory]
    [InlineData("path", SvgConstructs.StringLimit)]
    [InlineData("bitmap", SvgConstructs.StringLimit)]
    [InlineData("style", SvgConstructs.StringLimit)]
    [InlineData("depth", SvgConstructs.DepthLimit)]
    public void A_value_past_the_guards_size_limits_is_a_finding(string kind, string construct)
    {
        string body = kind switch
        {
            "path" => $"""<path d="M0 0{string.Concat(Enumerable.Repeat("L1 1", 300_000))}"/>""",
            "bitmap" => $"""<image xmlns:xlink="http://www.w3.org/1999/xlink" xlink:href="data:image/png;base64,{new string('A', 141_358)}"/>""",
            "style" => $"<style>{new string(' ', 40_000)}</style>",
            _ => string.Concat(Enumerable.Repeat("<g>", 200)) + string.Concat(Enumerable.Repeat("</g>", 200)),
        };

        SvgTranslation translation = SvgHarness.Body(body);

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        translation.Ops.ShouldBeEmpty();
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(construct);
    }

    /// <summary>A <c>DOCTYPE</c> is no size: it stays the guard's refusal and the run's (FS-12 §4).</summary>
    [Fact]
    public void A_doctype_stays_the_runs_refusal() =>
        Should.Throw<InvalidContainerException>(() => SvgHarness.Translate(
            """<!DOCTYPE svg><svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"/>"""))
            .Fault.Code.ShouldBe(SecurityWarnings.DtdProhibited);

    /// <summary>Markup that is not well-formed is content, and content never throws out of here.</summary>
    [Fact]
    public void Malformed_markup_is_a_finding_rather_than_an_exception()
    {
        SvgTranslation translation = SvgHarness.Translate(
            """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.MalformedXml);
    }

    /// <summary>A root outside the SVG namespace is the whole picture, so it falls back loudly.</summary>
    [Theory]
    [InlineData("""<html><body/></html>""")]
    [InlineData("""<svg viewBox="0 0 10 10"><rect width="1" height="1"/></svg>""")]
    public void A_root_that_is_not_an_svg_element_is_not_carried(string markup)
    {
        SvgTranslation translation = SvgHarness.Translate(markup);

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.Root);
    }

    /// <summary>
    /// Ten thousand nested <c>g</c> is a finding and not a stack overflow — the walk's depth test
    /// runs before anything else it does.
    /// </summary>
    [Fact]
    public void Deep_nesting_is_a_finding_rather_than_a_stack_overflow()
    {
        const int Depth = 10_000;
        string body = string.Concat(Enumerable.Repeat("<g>", Depth))
            + """<rect width="10" height="10"/>"""
            + string.Concat(Enumerable.Repeat("</g>", Depth));

        // The XML guard's own depth cap stands in front of the walk's and is the lower of the two by
        // default, so it is the one a 10 000-deep part meets.
        SvgTranslation translation = SvgHarness.Body(body);

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.DepthLimit);
    }

    /// <summary>The translator's own nesting cap, reached below the XML guard's.</summary>
    [Fact]
    public void The_translators_nesting_cap_is_a_finding()
    {
        const int Depth = 40;
        string body = string.Concat(Enumerable.Repeat("<g>", Depth))
            + """<rect width="10" height="10"/>"""
            + string.Concat(Enumerable.Repeat("</g>", Depth));

        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document(body),
            limits: SvgLimits.Defaults with { MaxNesting = 8 });

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.NestingLimit);
    }

    /// <summary>The element and instantiation caps answer the same way.</summary>
    [Fact]
    public void The_element_and_use_caps_are_findings()
    {
        string many = string.Concat(Enumerable.Repeat("""<rect width="1" height="1"/>""", 20));

        SvgHarness.Translate(SvgHarness.Document(many), limits: SvgLimits.Defaults with { MaxElements = 5 })
            .Findings.Single().Construct.ShouldBe(SvgConstructs.ElementLimit);

        string uses = """<defs><rect id="r" width="1" height="1"/></defs>"""
            + string.Concat(Enumerable.Repeat("""<use href="#r"/>""", 20));

        SvgHarness.Translate(SvgHarness.Document(uses), limits: SvgLimits.Defaults with { MaxUseInstantiations = 5 })
            .Findings.Single().Construct.ShouldBe(SvgConstructs.UseInstantiationLimit);
    }

    /// <summary>The segment cap is a finding rather than a truncated picture.</summary>
    [Fact]
    public void The_path_segment_cap_is_a_finding()
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document("""<circle cx="50" cy="50" r="40"/>"""),
            limits: SvgLimits.Defaults with { MaxPathSegments = 3 });

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.PathSegmentLimit);
    }

    /// <summary>
    /// <c>clip-path</c> is graded the same way wherever it sits, including on the two elements the
    /// walk reaches without passing through the ordinary element visit.
    /// </summary>
    /// <remarks>
    /// The cases above all put the property on a child <c>rect</c>. The root <c>svg</c> goes
    /// straight to its children and a <c>use</c>-referenced <c>symbol</c> goes straight to its
    /// viewport, so while the property was handled only inside the element visit both of those
    /// resolved it and then dropped it: content drawn unclipped, no entry, which is the spill
    /// §2.1.1's not-carried table exists to prevent. Both halves of the row are asserted on both
    /// elements, because a fix that refused everything would satisfy the second half alone.
    /// </remarks>
    [Fact]
    public void A_clip_path_is_graded_on_the_root_and_on_a_symbol_too()
    {
        const string rectClip = """<defs><clipPath id="c"><rect x="10" y="20" width="30" height="40"/></clipPath></defs>""";
        const string circleClip = """<defs><clipPath id="c"><circle cx="5" cy="5" r="5"/></clipPath></defs>""";

        // On the root: carried as a clipRect, and the picture stays exact.
        SvgTranslation root = SvgHarness.Translate(
            SvgHarness.Document(
                $"""{rectClip}<rect width="100" height="100"/>""",
                rootAttributes: """ clip-path="url(#c)" """));

        root.Outcome.ShouldBe(SvgOutcome.Rendered);
        root.Ops.OfType<IrClipRectOp>().Select(op => op.Rect)
            .ShouldContain(new IrRect(10, 20, 30, 40), "the root's clip-path reaches the ops");

        // On the root, not carried: one entry, no ops -- never silence.
        SvgTranslation rootRefused = SvgHarness.Translate(
            SvgHarness.Document(
                $"""{circleClip}<rect width="100" height="100"/>""",
                rootAttributes: """ clip-path="url(#c)" """));

        rootRefused.Outcome.ShouldBe(SvgOutcome.Unsupported);
        rootRefused.Ops.ShouldBeEmpty();
        SvgHarness.OnlyFinding(rootRefused).Construct.ShouldBe(SvgConstructs.ClipPath);

        // On a symbol a `use` instantiates: the same two arms.
        SvgTranslation symbol = SvgHarness.Body(
            $"""{rectClip}<defs><symbol id="s" viewBox="0 0 100 100" clip-path="url(#c)"><rect width="100" height="100"/></symbol></defs><use href="#s"/>""");

        symbol.Outcome.ShouldBe(SvgOutcome.Rendered);
        symbol.Ops.OfType<IrClipRectOp>().Select(op => op.Rect)
            .ShouldContain(new IrRect(10, 20, 30, 40), "the symbol's clip-path reaches the ops");

        SvgTranslation symbolRefused = SvgHarness.Body(
            $"""{circleClip}<defs><symbol id="s" viewBox="0 0 100 100" clip-path="url(#c)"><rect width="100" height="100"/></symbol></defs><use href="#s"/>""");

        symbolRefused.Outcome.ShouldBe(SvgOutcome.Unsupported);
        symbolRefused.Ops.ShouldBeEmpty();
        SvgHarness.OnlyFinding(symbolRefused).Construct.ShouldBe(SvgConstructs.ClipPath);
    }

    /// <summary>
    /// A coordinate the CTM sends to ±∞ or NaN is not carried, rather than reaching the IR and
    /// being caught by <c>IrValidator</c> far from its cause.
    /// </summary>
    /// <remarks>
    /// <para><c>SvgNumbers.TryReadNumber</c> refuses a non-finite <em>literal</em>; this is the
    /// same value arriving by arithmetic, which nothing was checking. A denormal <c>viewBox</c> in
    /// the 100 pt frame is a viewport scale of 1e302, so a user coordinate of 1e7 maps to 1e309 —
    /// <c>+∞</c> — and a shear term then multiplies an infinity by zero to <c>NaN</c>. Either
    /// would otherwise travel inside <c>IrFillPathOp</c> with outcome <c>Rendered</c> and an empty
    /// findings list, leaving <c>IrValidator.CheckPath</c> to reject the whole document far from
    /// the cause.</para>
    /// <para>The finding names the arithmetic rather than a limit, because no cap of
    /// <see cref="SvgLimits"/> produced it and a reader sent to the limits would find nothing.</para>
    /// </remarks>
    [Fact]
    public void A_coordinate_that_overflows_under_the_ctm_is_not_carried()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<rect width="1e7" height="1e7"/>""",
            viewBox: "0 0 1e-300 1e-300");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        translation.Ops.ShouldBeEmpty();
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.NonFiniteValue);

        // Two controls, so the row above is about the PRODUCT and not about either factor. The
        // denormal viewBox alone is exact when the coordinates under it stay in range...
        SvgHarness.Body("""<rect width="1e-300" height="1e-300"/>""", viewBox: "0 0 1e-300 1e-300")
            .Outcome.ShouldBe(SvgOutcome.Rendered, "1e-300 user units at 1e302 is ~100 pt, finite");

        // ...and so is the large coordinate on its own, at a scale that does not magnify it.
        SvgHarness.Body("""<rect width="1e7" height="1e7"/>""", viewBox: "0 0 1e7 1e7")
            .Outcome.ShouldBe(SvgOutcome.Rendered, "1e7 user units at a unit scale is 100 pt");
    }

    /// <summary>
    /// A stroke <b>length</b> the CTM sends out of range is not carried either — the third route a
    /// mapped number reaches the IR by, and the one no coordinate guard can see.
    /// </summary>
    /// <remarks>
    /// Every coordinate in this markup is finite: the scale is 1e10 and the two endpoints map to
    /// <c>(0,0)</c> and <c>(100,0)</c>, so the path builder's guard never fires. But FS-08 §3.1's
    /// <c>WidthPt</c> and dash entries are <em>lengths</em>, and <c>IrValidator.CheckLength</c>
    /// calls <c>CheckFinite</c> on them exactly as <c>CheckPath</c> does on a coordinate — so
    /// either one would have travelled as <c>Rendered</c> with an empty findings list and been
    /// rejected at document level, far from the picture that produced it.
    /// </remarks>
    [Theory]
    [InlineData("""stroke-dasharray="1e300" """, "a dash entry")]
    [InlineData("""stroke-width="1e300" """, "the stroke width")]
    public void A_stroke_length_that_overflows_under_the_ctm_is_not_carried(string attribute, string which)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<line x1="0" y1="0" x2="1e-8" y2="0" stroke="#000" stroke-miterlimit="10" {attribute}/>""",
            viewBox: "0 0 1e-8 1e-8");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported, which);
        translation.Ops.ShouldBeEmpty(which);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.NonFiniteValue, which);
    }

    /// <summary>
    /// A number that is finite and too large for any page takes the same path, on each of the routes
    /// one reaches the IR by. The largest one that can be drawn is drawn.
    /// </summary>
    [Theory]
    [InlineData("""<line x1="0" y1="0" x2="9" y2="0" stroke="#000" stroke-miterlimit="10" stroke-width="{0}"/>""")]
    [InlineData("""<line x1="0" y1="0" x2="9" y2="0" stroke="#000" stroke-miterlimit="10" stroke-dasharray="{0}"/>""")]
    [InlineData("""<line x1="0" y1="0" x2="{0}" y2="0" stroke="#000" stroke-miterlimit="10"/>""")]
    [InlineData("""<path d="M0 0L9 9 -{0} 9Z"/>""")]
    [InlineData("""<clipPath id="c"><rect width="{0}" height="9"/></clipPath><rect width="9" height="9" clip-path="url(#c)"/>""")]
    public void A_number_too_large_for_any_page_is_not_carried(string markup)
    {
        // One user unit is one point here, so the number in the markup is the one on the page.
        SvgTranslation far = SvgHarness.Body(string.Format(null, markup, "1e39"), viewBox: "0 0 100 100");

        far.Outcome.ShouldBe(SvgOutcome.Unsupported);
        far.Ops.ShouldBeEmpty();

        SvgTranslation near = SvgHarness.Body(string.Format(null, markup, "1e29"), viewBox: "0 0 100 100");

        near.Outcome.ShouldBe(SvgOutcome.Rendered);
        IrProbe.Validate(near.Ops).ShouldBeEmpty();
    }

    /// <summary>
    /// The control for the two rows above: the same line, at the same 1e10 scale, with lengths
    /// whose products stay in range.
    /// </summary>
    [Fact]
    public void A_stroke_length_that_stays_in_range_is_exact()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<line x1="0" y1="0" x2="1e-8" y2="0" stroke="#000" stroke-miterlimit="10" stroke-width="1e-9" stroke-dasharray="1e-9"/>""",
            viewBox: "0 0 1e-8 1e-8");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered, "the scale is the same; only the lengths differ");
        translation.Ops.OfType<IrStrokePathOp>().ShouldHaveSingleItem();
    }

    /// <summary>
    /// A CTM too large for its singular values to be representable is not carried, rather than
    /// reported as a <c>stroke-width</c> deviation the file does not have.
    /// </summary>
    /// <remarks>
    /// At a scale near 1e302 the sums of squares inside <c>SvgAffine.SingularValues</c> overflow,
    /// so the difference of two infinities is NaN and every comparison in <c>IsUniformScale</c>
    /// answers <see langword="false"/>. This map is <em>exactly</em> uniform — a viewBox fit with
    /// no rotation or skew — so classifying it as non-uniform would emit a W4105 that is not true
    /// of the picture, and <c>MeanScale</c> would then hand <c>√∞</c> to the width. Refused before
    /// the classification, so neither can happen.
    /// </remarks>
    [Fact]
    public void A_scale_too_large_to_classify_is_refused_rather_than_misreported()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<line x1="0" y1="0" x2="1e-300" y2="0" stroke="#000" stroke-miterlimit="10"/>""",
            viewBox: "0 0 1e-300 1e-300");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(
            SvgConstructs.NonFiniteValue,
            "the map is uniform; the scale is simply not representable, which is not a stroke-width deviation");
    }

    /// <summary>
    /// A not-carried element that is itself <c>display:none</c> is skipped in silence, exactly as
    /// one inside a hidden group already is.
    /// </summary>
    /// <remarks>
    /// §2.1.1's <c>display:none</c> row says the subtree "is not drawn and is not reported", and
    /// two spellings of one author intent cannot mean a PNG fallback and an exact picture:
    /// <c>&lt;g display="none"&gt;&lt;filter/&gt;&lt;/g&gt;</c> is skipped because the group never
    /// descends, so <c>&lt;filter display="none"/&gt;</c> has to be skipped too.
    /// </remarks>
    [Theory]
    [InlineData("""<filter display="none"/>""")]
    [InlineData("""<text display="none">hi</text>""")]
    [InlineData("""<linearGradient display="none"/>""")]
    [InlineData("""<filter style="display:none"/>""")]

    // The rows that matter most, because they are what a REAL hidden element looks like: one that
    // also carries presentation properties the subset does not know. Resolving the whole cascade
    // to find `display` would refuse on `font-family` before ever reading it.
    [InlineData("""<text display="none" font-family="Arial">hi</text>""")]
    [InlineData("""<filter display="none" mix-blend-mode="multiply"/>""")]
    [InlineData("""<mask style="display:none" paint-order="stroke"/>""")]
    public void A_hidden_not_carried_element_is_skipped_in_silence(string hidden)
    {
        SvgTranslation translation = SvgHarness.Body($"""{hidden}<rect width="10" height="10"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
        translation.Ops.OfType<IrFillPathOp>().ShouldHaveSingleItem();

        // The control: visible, the same element refuses the picture. Without this the assertion
        // above would pass just as well if the element were never graded at all.
        SvgHarness.Body($"""{hidden.Replace("none", "inline", StringComparison.Ordinal)}<rect width="10" height="10"/>""")
            .Outcome.ShouldBe(SvgOutcome.Unsupported);
    }

    /// <summary>
    /// A not-carried element reports <b>its own name</b>, even when it carries presentation
    /// properties the subset does not know — which every real one does.
    /// </summary>
    /// <remarks>
    /// §2.1.1's not-carried table names the element, and W4105's <c>{construct}</c> carries what
    /// the table names. A `<c>text</c>` in a real icon is never bare: it has a <c>font-family</c>,
    /// a <c>font-size</c>, a <c>text-anchor</c>. If the element's grade were decided by running the
    /// cascade first, the closing rule would fire on whichever of those came first and the report
    /// would name a <em>property</em> — telling a reader to look at the font when the picture fell
    /// back because the IR has no text op at all.
    /// </remarks>
    [Theory]
    [InlineData("""<text font-family="Arial" font-size="12">hi</text>""", "text")]
    [InlineData("""<filter mix-blend-mode="multiply"/>""", "filter")]
    [InlineData("""<mask paint-order="stroke"/>""", "mask")]
    [InlineData("""<linearGradient vector-effect="non-scaling-stroke"/>""", "linearGradient")]
    public void A_not_carried_element_reports_its_own_name_not_a_property(string body, string construct)
    {
        SvgTranslation translation = SvgHarness.Body($"""{body}<rect width="10" height="10"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(
            construct,
            "the table names the element, not whichever property the cascade would have reached first");
    }

    /// <summary>
    /// <c>clip-rule</c> is carried rather than refused, though nothing reads it: a declaration that
    /// cannot change what is drawn is not a fidelity gap.
    /// </summary>
    /// <remarks>
    /// The IR's only clip is an axis-aligned <c>clipRect</c>, which has no interior rule, so
    /// <c>SvgComputedStyle.ClipRule</c> is cascaded and read by nothing. Pinned because the
    /// alternative — dropping the field and letting the property fall to the closing rule — would
    /// fall an otherwise exact picture back to its PNG blip, and that difference is invisible in
    /// the production code.
    /// </remarks>
    [Fact]
    public void Clip_rule_is_carried_and_changes_nothing()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<defs><clipPath id="c"><rect width="30" height="40"/></clipPath></defs><rect width="100" height="100" clip-path="url(#c)" clip-rule="evenodd"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
    }

    /// <summary>
    /// <c>stroke-linecap</c> — one IR enum member per value, rather than the nearest neighbour.
    /// </summary>
    /// <remarks>
    /// <para>The row's claim is "all six values exist on the IR", and it is the whole of the row: a
    /// mapping that folded <c>square</c> onto <c>butt</c> would draw a different line end on every
    /// stroke carrying it and report <em>nothing</em>, because an enum that is merely wrong is not a
    /// deviation the translator can see. That makes these the rows where a silent mapping error
    /// lives, and only two of the six were pinned — <c>round</c>/<c>round</c> by the goldens, and
    /// one upper-case <c>MITER</c> by the culture suite.</para>
    /// <para>The refusal half is pinned beside each: a value outside the three SVG 1.1 names is a
    /// value no table names, so §2.1.1's closing rule falls the picture back rather than letting the
    /// initial value stand in for something the author asked for and did not get.</para>
    /// </remarks>
    [Theory]
    [InlineData("butt", IrLineCap.Butt)]
    [InlineData("round", IrLineCap.Round)]
    [InlineData("square", IrLineCap.Square)]
    public void Every_line_cap_the_row_names_reaches_the_IR(string value, IrLineCap cap)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<path d="M0 0L50 0" fill="none" stroke="#000" stroke-miterlimit="10" stroke-linecap="{value}"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
        translation.Ops.OfType<IrStrokePathOp>().Single().Cap.ShouldBe(cap);
    }

    /// <summary><c>stroke-linejoin</c> — the same, for the three join values.</summary>
    [Theory]
    [InlineData("miter", IrLineJoin.Miter)]
    [InlineData("round", IrLineJoin.Round)]
    [InlineData("bevel", IrLineJoin.Bevel)]
    public void Every_line_join_the_row_names_reaches_the_IR(string value, IrLineJoin join)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<path d="M0 0L50 0" fill="none" stroke="#000" stroke-miterlimit="10" stroke-linejoin="{value}"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
        translation.Ops.OfType<IrStrokePathOp>().Single().Join.ShouldBe(join);
    }

    /// <summary>
    /// A stroke that declares neither takes SVG 1.1's initial values — <c>butt</c> and
    /// <c>miter</c> — which §2.1.1's initial-values paragraph states rather than leaves to be
    /// inferred.
    /// </summary>
    [Fact]
    public void A_stroke_that_declares_no_cap_or_join_takes_the_initial_values()
    {
        IrStrokePathOp stroke = SvgHarness.Body(
            """<path d="M0 0L50 0" fill="none" stroke="#000" stroke-miterlimit="10"/>""")
            .Ops.OfType<IrStrokePathOp>().Single();

        stroke.Cap.ShouldBe(IrLineCap.Butt);
        stroke.Join.ShouldBe(IrLineJoin.Miter);
    }

    /// <summary>
    /// A cap or join value outside the three SVG 1.1 names each — SVG 2's <c>arcs</c> and
    /// <c>miter-clip</c> among them — is a value no table names and falls the picture back.
    /// </summary>
    /// <remarks>
    /// The property is named by the report because it names itself (<c>SvgConstructs</c>'s "an
    /// element or property that names itself takes its own name"), so a reader is sent to the
    /// declaration that was refused rather than to the element.
    /// </remarks>
    [Theory]
    [InlineData("stroke-linecap", "arcs")]
    [InlineData("stroke-linecap", "flat")]
    [InlineData("stroke-linejoin", "arcs")]
    [InlineData("stroke-linejoin", "miter-clip")]
    public void A_cap_or_join_value_outside_the_subset_is_not_carried(string property, string value)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<path d="M0 0L50 0" fill="none" stroke="#000" stroke-miterlimit="10" {property}="{value}"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        translation.Ops.ShouldBeEmpty();
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(property);
    }

    private static SvgTranslation Dashed(string attributes) => SvgHarness.Body(
        $"""<path d="M0 0L50 0" fill="none" stroke="#000" stroke-miterlimit="10" {attributes}/>""");
}
