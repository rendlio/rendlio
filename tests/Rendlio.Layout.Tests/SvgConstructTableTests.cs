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
    /// <c>preserveAspectRatio</c> other than the default is carried per the specification, which is
    /// not what Excel's exporter draws — so it is reported.
    /// </summary>
    [Fact]
    public void A_non_default_aspect_ratio_is_approximated()
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document(
                """<rect width="10" height="10"/>""",
                rootAttributes: """ preserveAspectRatio="none" """));

        translation.Outcome.ShouldBe(SvgOutcome.Approximated);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.PreserveAspectRatio);
    }

    /// <summary>The default spelled out is still the default.</summary>
    [Theory]
    [InlineData("xMidYMid meet")]
    [InlineData("xMidYMid")]
    public void The_default_aspect_ratio_spelled_out_is_rendered(string value)
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document("""<rect width="10" height="10"/>""", rootAttributes: $""" preserveAspectRatio="{value}" """));

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
    }

    /// <summary><c>overflow: visible</c> is honoured here and ignored by Excel's exporter.</summary>
    [Fact]
    public void Overflow_visible_is_honoured_and_reported()
    {
        SvgTranslation translation = SvgHarness.Translate(
            SvgHarness.Document(
                """<rect x="-50" y="-50" width="10" height="10"/>""",
                rootAttributes: """ style="overflow:visible" """));

        translation.Outcome.ShouldBe(SvgOutcome.Approximated);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.Overflow);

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
    /// §2.1.1: the FS-12 §4 per-value string cap "applies to a <c>path/@d</c> like any other
    /// attribute value and would refuse the whole conversion … A part past it is refused, loudly,
    /// at exit 4."
    /// </summary>
    [Fact]
    public void A_path_past_the_string_cap_is_the_guards_refusal_and_not_a_finding()
    {
        string d = "M0 0" + string.Concat(Enumerable.Repeat("L1 1", 300_000));
        d.Length.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxStringLength);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => SvgHarness.Body($"""<path d="{d}"/>"""));

        refusal.Kind.ShouldBe(LimitKind.StringLength);
        refusal.Message.ShouldContain(SvgHarness.PartName, Case.Sensitive);
    }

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

        // The XML guard's own depth cap stands in front of this one and is the lower of the two by
        // default, so its refusal is what a 10 000-deep part meets first. Both are bounded answers
        // rather than a crash, which is the property this asserts.
        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => SvgHarness.Body(body));

        refusal.Kind.ShouldBe(LimitKind.XmlDepth);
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

    private static SvgTranslation Dashed(string attributes) => SvgHarness.Body(
        $"""<path d="M0 0L50 0" fill="none" stroke="#000" stroke-miterlimit="10" {attributes}/>""");
}
