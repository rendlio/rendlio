using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §2.1.1's style row — "class, element, id and comma-list selectors, in SVG 1.1 §6.4 cascade
/// order (<c>&lt;style&gt;</c> rule over presentation attribute, <c>style</c> attribute over both,
/// later over earlier at equal specificity)" — and its <c>MsftOfcThm_*</c> rule.
/// </summary>
public sealed class SvgCascadeTests
{
    private const uint Red = 0xFF0000FFu;
    private const uint Green = 0x00FF00FFu;
    private const uint Blue = 0x0000FFFFu;

    /// <summary>A stylesheet rule beats a presentation attribute.</summary>
    [Fact]
    public void A_rule_beats_a_presentation_attribute()
    {
        Fill("""<style>.c{fill:#00ff00}</style><rect class="c" fill="#ff0000" width="10" height="10"/>""")
            .ShouldBe(Green);
    }

    /// <summary>The <c>style</c> attribute beats both.</summary>
    [Fact]
    public void The_style_attribute_beats_a_rule_and_an_attribute()
    {
        Fill("""<style>.c{fill:#00ff00}</style><rect class="c" fill="#ff0000" style="fill:#0000ff" width="10" height="10"/>""")
            .ShouldBe(Blue);
    }

    /// <summary>At equal specificity the later rule wins.</summary>
    [Fact]
    public void Later_wins_at_equal_specificity()
    {
        Fill("""<style>.c{fill:#ff0000}.c{fill:#00ff00}</style><rect class="c" width="10" height="10"/>""")
            .ShouldBe(Green);
    }

    /// <summary>An id beats a class, which beats an element — CSS Selectors 3's specificity.</summary>
    [Fact]
    public void Id_beats_class_beats_element()
    {
        // Written in the order that would give the WRONG answer under source order alone.
        Fill("""<style>#i{fill:#0000ff}.c{fill:#00ff00}rect{fill:#ff0000}</style><rect id="i" class="c" width="10" height="10"/>""")
            .ShouldBe(Blue);

        Fill("""<style>.c{fill:#00ff00}rect{fill:#ff0000}</style><rect class="c" width="10" height="10"/>""")
            .ShouldBe(Green);
    }

    /// <summary>A comma list is one declaration block over several selectors.</summary>
    [Fact]
    public void A_comma_list_applies_to_every_selector_in_it()
    {
        Fill("""<style>.a, .b{fill:#00ff00}</style><rect class="b" width="10" height="10"/>""")
            .ShouldBe(Green);
    }

    /// <summary>A compound selector needs every one of its parts to match.</summary>
    [Fact]
    public void A_compound_selector_matches_only_when_every_part_does()
    {
        Fill("""<style>rect.c{fill:#00ff00}</style><rect class="c" fill="#ff0000" width="10" height="10"/>""")
            .ShouldBe(Green);

        Fill("""<style>circle.c{fill:#00ff00}</style><rect class="c" fill="#ff0000" width="10" height="10"/>""")
            .ShouldBe(Red, "the element part does not match, so the rule does not apply");
    }

    /// <summary>Inherited properties reach a leaf through any number of groups.</summary>
    [Fact]
    public void Fill_and_stroke_properties_inherit_through_groups()
    {
        Fill("""<g fill="#00ff00"><g><rect width="10" height="10"/></g></g>""").ShouldBe(Green);

        // fill-opacity inherits too, and folds into the alpha rather than into a separate field.
        Fill("""<g fill="#00ff00" fill-opacity="0.5"><rect width="10" height="10"/></g>""")
            .ShouldBe(0x00FF0080u);
    }

    /// <summary><c>currentColor</c> resolves through the inherited <c>color</c> property.</summary>
    [Fact]
    public void CurrentColor_resolves_through_the_inherited_color_property()
    {
        Fill("""<g color="#00ff00"><rect fill="currentColor" width="10" height="10"/></g>""").ShouldBe(Green);

        // With no `color` anywhere, the initial value is black -- the same colour an undeclared
        // `fill` would have painted.
        Fill("""<rect fill="currentColor" width="10" height="10"/>""").ShouldBe(0x000000FFu);
    }

    /// <summary><c>inherit</c> takes the parent's computed value, for an inherited property or not.</summary>
    [Fact]
    public void Inherit_takes_the_parents_computed_value()
    {
        Fill("""<g fill="#00ff00"><rect fill="inherit" width="10" height="10"/></g>""").ShouldBe(Green);

        // opacity is NOT inherited, so `inherit` is the only way a child takes the parent's.
        Fill("""<g opacity="0.5"><rect opacity="inherit" fill="#00ff00" width="10" height="10"/></g>""")
            .ShouldBe(0x00FF0040u, "0.5 from the group times 0.5 inherited onto the child");
    }

    /// <summary>
    /// The 147 colour keywords, the two hex spellings and both <c>rgb()</c> forms — the five
    /// spellings §2.1.1's paint row names.
    /// </summary>
    [Theory]
    [InlineData("lime", 0x00FF00FFu)]
    [InlineData("LIME", 0x00FF00FFu)]
    [InlineData("rebeccapurple", 0x000000FFu)]
    [InlineData("#0f0", 0x00FF00FFu)]
    [InlineData("#00ff00", 0x00FF00FFu)]
    [InlineData("rgb(0,255,0)", 0x00FF00FFu)]
    [InlineData("rgb(0%, 100%, 0%)", 0x00FF00FFu)]
    [InlineData("rgb(-5, 300, 0)", 0x00FF00FFu)]
    public void The_paint_spellings_the_row_names_are_read(string value, uint expected)
    {
        if (expected == 0x000000FFu)
        {
            // rebeccapurple is CSS Color 4's, not one of SVG 1.1's 147 keywords, so it is a value
            // no table names and the picture falls back rather than painting a guess.
            SvgTranslation translation = SvgHarness.Body($"""<rect fill="{value}" width="10" height="10"/>""");
            translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
            SvgHarness.OnlyFinding(translation).Construct.ShouldBe("fill");
            return;
        }

        Fill($"""<rect fill="{value}" width="10" height="10"/>""").ShouldBe(expected);
    }

    /// <summary>
    /// The spellings §2.1.1's closing rule names as deliberately out, plus <c>transparent</c> —
    /// a CSS keyword and not one of the 147.
    /// </summary>
    [Theory]
    [InlineData("rgba(0,255,0,0.5)")]
    [InlineData("hsl(120,100%,50%)")]
    [InlineData("#00ff0080")]
    [InlineData("transparent")]
    [InlineData("url(#grad)")]
    public void A_paint_spelling_outside_the_subset_is_not_carried(string value)
    {
        SvgTranslation translation = SvgHarness.Body($"""<rect fill="{value}" width="10" height="10"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        translation.Ops.ShouldBeEmpty();
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe("fill");
    }

    /// <summary>
    /// The theme hook: Excel resolves the class against the workbook theme and <b>ignores the value
    /// the file declares for it</b>.
    /// </summary>
    [Fact]
    public void A_theme_hook_overrides_the_colour_the_file_declares()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<style>.MsftOfcThm_Accent1_Fill_v2{fill:#ff0000}</style><rect class="MsftOfcThm_Accent1_Fill_v2" width="10" height="10"/>""",
            theme: SvgHarness.Theme(accent1: 0x1309A8u));

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(0x1309A8FFu);
    }

    /// <summary><c>_v2</c> is inert — the probe measured both spellings resolving identically.</summary>
    [Fact]
    public void The_version_suffix_does_not_change_the_colour()
    {
        uint withSuffix = Themed("MsftOfcThm_Accent1_Fill_v2");
        uint without = Themed("MsftOfcThm_Accent1_Fill");

        withSuffix.ShouldBe(without);
        withSuffix.ShouldBe(0x1309A8FFu);
    }

    /// <summary>
    /// <c>_v2</c> is a suffix of the whole name and not an infix: a grammar admitting
    /// <c>…_v2_Fill</c> would have recognised 11 of the census's 20 selector occurrences wrongly.
    /// </summary>
    [Fact]
    public void The_version_suffix_before_the_property_segment_is_not_a_hook()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<style>.MsftOfcThm_Accent1_v2_Fill{fill:#ff0000}</style><rect class="MsftOfcThm_Accent1_v2_Fill" width="10" height="10"/>""",
            theme: SvgHarness.Theme());

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(
            Red,
            "outside the grammar it is an ordinary CSS class, painted the colour the file declares, "
                + "in silence.");
    }

    /// <summary><c>lumMod</c>/<c>lumOff</c> reproduce §6.7.2's <c>L' = L·mod + off</c>.</summary>
    [Fact]
    public void The_two_measured_transforms_resolve()
    {
        uint plain = Themed("MsftOfcThm_Accent1_Fill");
        uint lightened = Themed("MsftOfcThm_Accent1_lumMod_60_lumOff_40_Fill");

        lightened.ShouldNotBe(plain);
        lightened.ShouldBe(
            Rendlio.Model.DrawingMlColorTransforms
                .LuminanceModulation(Rendlio.Model.Rgba.FromRgb(0x1309A8u), 60_000, 40_000)
                .Value,
            "the same helper FS-01 §6.7.2's chart side uses, applied to the same slot");
    }

    /// <summary>
    /// A slot the table does not list takes the declared value and stays <c>rendered</c> — measured
    /// (probe cell 16), so it earns no entry.
    /// </summary>
    [Fact]
    public void An_unknown_slot_paints_the_declared_value_in_silence()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<style>.MsftOfcThm_Nonesuch_Fill{fill:#ff0000}</style><rect class="MsftOfcThm_Nonesuch_Fill" width="10" height="10"/>""",
            theme: SvgHarness.Theme());

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Findings.ShouldBeEmpty();
        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(Red);
    }

    /// <summary>
    /// A transform segment this rule does not resolve takes the declared value <b>with</b> an
    /// entry: a fallback nothing read back is a deviation this engine owns rather than assumes
    /// away (FS-01 OPEN-40).
    /// </summary>
    [Theory]
    [InlineData("MsftOfcThm_Accent1_satMod_150_Fill")]
    [InlineData("MsftOfcThm_Accent1_tint_40_Fill")]
    [InlineData("MsftOfcThm_Accent1_shade_50_Fill_v2")]
    [InlineData("MsftOfcThm_Accent1_alpha_50_Fill")]
    public void An_unresolved_transform_paints_the_declared_value_with_an_entry(string className)
    {
        SvgTranslation translation = SvgHarness.Body(
            $$"""<style>.{{className}}{fill:#ff0000}</style><rect class="{{className}}" width="10" height="10"/>""",
            theme: SvgHarness.Theme());

        translation.Outcome.ShouldBe(SvgOutcome.Approximated);
        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(Red);

        SvgFinding finding = SvgHarness.OnlyFinding(translation);
        finding.Construct.ShouldBe(className, "§2.1.1: `detail` names the class");
        finding.Grade.ShouldBe(Rendlio.Report.FeatureStatus.Approximated);
    }

    /// <summary>The <c>_Stroke</c> segment names the property the paint lands on, not the slot.</summary>
    [Fact]
    public void A_stroke_hook_paints_the_stroke_and_not_the_fill()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<rect class="MsftOfcThm_Accent1_Stroke" width="10" height="10" fill="#ff0000" stroke="#000" stroke-miterlimit="10"/>""",
            theme: SvgHarness.Theme());

        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(Red);
        translation.Ops.OfType<IrStrokePathOp>().Single().Rgba.ShouldBe(0x1309A8FFu);
    }

    /// <summary>
    /// A theme slot the package cannot supply — no theme part at all — is the arm nothing measured,
    /// so it is graded rather than painted in silence.
    /// </summary>
    [Fact]
    public void A_hook_with_no_theme_behind_it_is_reported()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<rect class="MsftOfcThm_Accent1_Fill" width="10" height="10" fill="#ff0000"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Approximated);
        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(Red);
    }

    /// <summary>
    /// <c>!important</c> reorders the cascade, so it is not decoration that can be dropped: no
    /// table names it, and it takes the not-carried path.
    /// </summary>
    [Fact]
    public void Important_is_not_carried()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<style>.c{fill:#00ff00 !important}</style><rect class="c" style="fill:#ff0000" width="10" height="10"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.Style);
    }

    /// <summary>CSS beyond the selector subset makes the whole stylesheet, and so the picture, fall back.</summary>
    [Theory]
    [InlineData("@import url(other.css);", "an at-rule")]
    [InlineData("g rect{fill:#00ff00}", "a descendant combinator")]
    [InlineData("*{fill:#00ff00}", "the universal selector")]
    [InlineData("rect:hover{fill:#00ff00}", "a pseudo-class")]
    [InlineData("rect[fill]{fill:#00ff00}", "an attribute selector")]
    public void CSS_beyond_the_selector_subset_is_not_carried(string css, string why)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<style>{css}</style><rect class="c" width="10" height="10"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported, why);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.Style, why);
    }

    /// <summary>A CSS comment is not a construct; it is removed before the sheet is read.</summary>
    [Fact]
    public void Comments_are_stripped_rather_than_refused()
    {
        Fill("""<style>/* the accent */.c{fill:#00ff00}</style><rect class="c" width="10" height="10"/>""")
            .ShouldBe(Green);
    }

    /// <summary>
    /// A presentation property outside the subset is not carried, "so a blend mode never changes
    /// the picture in silence" — the three §2.1.1 names, and one it does not.
    /// </summary>
    [Theory]
    [InlineData("paint-order")]
    [InlineData("vector-effect")]
    [InlineData("mix-blend-mode")]
    [InlineData("font-family")]
    public void A_presentation_property_outside_the_subset_is_not_carried(string property)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<rect {property}="whatever" width="10" height="10"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(property);
    }

    /// <summary>
    /// A name that is not a presentation property at all carries neither paint nor geometry, so it
    /// is skipped without a word.
    /// </summary>
    [Theory]
    [InlineData("data-name")]
    [InlineData("aria-label")]
    [InlineData("Fill")]
    public void A_name_that_is_not_a_property_is_skipped_in_silence(string attribute)
    {
        SvgTranslation translation = SvgHarness.Body(
            $"""<rect {attribute}="whatever" width="10" height="10" fill="#00ff00"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(Green);
    }

    private static uint Fill(string body) =>
        SvgHarness.Body(body).Ops.OfType<IrFillPathOp>().Single().Rgba;

    private static uint Themed(string className) =>
        SvgHarness.Body(
            $"""<rect class="{className}" width="10" height="10" fill="#ff0000"/>""",
            theme: SvgHarness.Theme(accent1: 0x1309A8u))
            .Ops.OfType<IrFillPathOp>().Single().Rgba;
}
