using System.Reflection;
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
    /// <c>inherit</c> beats a declaration that came EARLIER in the cascade for the same element —
    /// the case that separates "take the parent's value" from "leave what is already there".
    /// </summary>
    /// <remarks>
    /// Both assertions above have <c>inherit</c> as the element's only declaration, where the two
    /// readings agree: the parent's value is already sitting in the element's style because
    /// <c>Inherit()</c> copied it down. They part company as soon as a lower level of the cascade
    /// has set the property, and then only the parent's value is right — SVG 1.1 §6.4, and the
    /// cascade row of §2.1.1's table. Taking what was already there would paint the *presentation
    /// attribute's* colour and report nothing.
    /// </remarks>
    [Fact]
    public void Inherit_beats_an_earlier_declaration_on_the_same_element()
    {
        // presentation attribute (lowest) then `inherit` in the style attribute (highest).
        Fill("""<g fill="#00ff00"><rect fill="#ff0000" style="fill:inherit" width="10" height="10"/></g>""")
            .ShouldBe(Green, "the style attribute's `inherit` outranks the presentation attribute");

        // A style-sheet rule is the middle level, and loses to `inherit` in the style attribute too.
        Fill("""<style>.c{fill:#ff0000}</style><g fill="#00ff00"><rect class="c" style="fill:inherit" width="10" height="10"/></g>""")
            .ShouldBe(Green, "the style attribute's `inherit` outranks a class rule");

        // Not just `fill`: every inherited property in the subset has the same shape. `visibility`
        // is the one whose wrong answer is an invisible shape rather than a wrong colour.
        SvgHarness.Body(
            """<g visibility="visible"><rect visibility="hidden" style="visibility:inherit" fill="#00ff00" width="10" height="10"/></g>""")
            .Ops.OfType<IrFillPathOp>()
            .ShouldHaveSingleItem();

        // And the inverse, so the assertion above cannot pass by the property being ignored.
        SvgHarness.Body(
            """<g visibility="hidden"><rect visibility="visible" style="visibility:inherit" fill="#00ff00" width="10" height="10"/></g>""")
            .Ops.OfType<IrFillPathOp>()
            .ShouldBeEmpty();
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
    /// The colour table carries as many keywords as it claims — <see cref="SvgColors.KeywordCount"/>,
    /// whose own remark says it is "stated so the table can be held to it".
    /// </summary>
    /// <remarks>
    /// <para>Nothing was holding it. The table is built with <b>indexer assignment</b>, which
    /// silently overwrites a repeated name where <c>Add</c> would throw, so a transcription slip
    /// that spelled one keyword twice leaves 146 colours and no symptom at all until a file uses the
    /// one that went missing — at which point the picture falls back to its PNG blip and W4105 names
    /// <c>fill</c>, pointing a reader at the declaration rather than at the gap in the table. A
    /// count is the only thing that sees it, and 147 is §2.1.1's own cardinal.</para>
    /// <para>The literal is written out beside the constant rather than only compared to it: an
    /// assertion that read the constant alone would move with a typo in the constant, and then the
    /// FS row and the code would disagree with nothing to say so.</para>
    /// </remarks>
    [Fact]
    public void The_colour_table_carries_every_keyword_it_claims()
    {
        FieldInfo field = typeof(SvgColors)
            .GetField("Keywords", BindingFlags.Static | BindingFlags.NonPublic)
            .ShouldNotBeNull();

        IReadOnlyDictionary<string, uint> keywords = field.GetValue(null)
            .ShouldNotBeNull()
            .ShouldBeAssignableTo<IReadOnlyDictionary<string, uint>>();

        SvgColors.KeywordCount.ShouldBe(147, "FS-01 §2.1.1's paint row says 'the 147 CSS named colours'.");
        keywords.Count.ShouldBe(
            SvgColors.KeywordCount,
            "a keyword spelled twice overwrites rather than throwing, so only the count sees it.");
    }

    /// <summary>
    /// The nine keyword pairs that are two names for one colour each resolve, and to the same
    /// colour — which is what makes the count 147 rather than 138.
    /// </summary>
    /// <remarks>
    /// The <c>gray</c>/<c>grey</c> spellings are the ones a table written from one source and
    /// checked against another loses, and an icon that names the missing spelling falls back whole.
    /// Both halves are asserted: each resolves, and the pair agrees.
    /// </remarks>
    [Theory]
    [InlineData("aqua", "cyan", 0x00FFFFFFu)]
    [InlineData("fuchsia", "magenta", 0xFF00FFFFu)]
    [InlineData("gray", "grey", 0x808080FFu)]
    [InlineData("darkgray", "darkgrey", 0xA9A9A9FFu)]
    [InlineData("dimgray", "dimgrey", 0x696969FFu)]
    [InlineData("lightgray", "lightgrey", 0xD3D3D3FFu)]
    [InlineData("slategray", "slategrey", 0x708090FFu)]
    [InlineData("darkslategray", "darkslategrey", 0x2F4F4FFFu)]
    [InlineData("lightslategray", "lightslategrey", 0x778899FFu)]
    public void The_keyword_pairs_that_name_one_colour_twice_both_resolve(string one, string other, uint expected)
    {
        Fill($"""<rect fill="{one}" width="10" height="10"/>""").ShouldBe(expected);
        Fill($"""<rect fill="{other}" width="10" height="10"/>""").ShouldBe(expected);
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

    /// <summary>
    /// A transform percentage too large to scale into a <c>ST_Percentage</c> is not a hook, rather
    /// than a silently wrong colour.
    /// </summary>
    /// <remarks>
    /// <para>The digit cap admits more digits than <c>int</c> survives once multiplied by a
    /// thousand, so this used to wrap in an unchecked context. Nothing threw — the luminance helper
    /// clamps — so the hook resolved a <em>wrong colour with no entry</em>, which §2.1.1 and FS-09
    /// §3 both forbid. It is only reachable adversarially, and the <c>SvgTranslate</c> fuzz target
    /// now supplies a theme, which puts it in reach.</para>
    /// <para>A percentage that cannot be scaled makes the segment <b>unresolved</b> rather than
    /// the name a non-hook, so it lands on the arm
    /// <see cref="An_unresolved_transform_paints_the_declared_value_with_an_entry"/> already pins:
    /// the declared value is painted <em>with</em> an entry naming the class. Reported, which is
    /// the whole point — not silently wrong, and not a refusal of an otherwise exact picture.</para>
    /// </remarks>
    [Theory]
    [InlineData("MsftOfcThm_Accent1_lumMod_999999999_Fill")]
    [InlineData("MsftOfcThm_Accent1_lumMod_2147484_Fill")]
    [InlineData("MsftOfcThm_Accent1_lumMod_60_lumOff_999999999_Fill")]
    public void A_transform_percentage_that_cannot_be_scaled_is_reported(string className)
    {
        SvgTranslation translation = SvgHarness.Body(
            $$"""<style>.{{className}}{fill:#ff0000}</style><rect class="{{className}}" width="10" height="10"/>""",
            theme: SvgHarness.Theme());

        translation.Outcome.ShouldBe(SvgOutcome.Approximated);
        translation.Ops.OfType<IrFillPathOp>().Single().Rgba.ShouldBe(
            Red,
            "the declared value, not a wrapped percentage applied to the slot");

        SvgFinding finding = SvgHarness.OnlyFinding(translation);
        finding.Construct.ShouldBe(className, "§2.1.1: `detail` names the class");
        finding.Grade.ShouldBe(Rendlio.Report.FeatureStatus.Approximated);

        // The control: one digit fewer is inside range and resolves against the slot, so the rows
        // above are about the SCALING and not about long class names being rejected.
        Themed("MsftOfcThm_Accent1_lumMod_214748_Fill")
            .ShouldNotBe(Red, "a percentage that still scales is applied to the theme slot");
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
    /// Whitespace between two character-data nodes inside <c>&lt;style&gt;</c> survives, so the
    /// tokens either side of it are not concatenated into one selector.
    /// </summary>
    /// <remarks>
    /// The reader collects <c>Text</c> and <c>CDATA</c>; a whitespace-only node is a third node
    /// type, and dropping it turns <c>.a</c> + <c>" "</c> + <c>.b{…}</c> into <c>.a.b{…}</c>. That
    /// is not a harmless difference in this subset, it inverts the verdict: a <b>descendant
    /// combinator</b> is outside the selector subset and has to fall the whole picture back
    /// (§2.1.1's <c>&lt;style&gt;</c> row), while <c>.a.b</c> is an ordinary compound that is accepted and
    /// <em>matched</em>. So the concatenation silently paints a picture where the FS says fall
    /// back, and the element it paints is one the author's selector never named. The ordinary
    /// one-node <c>&lt;style&gt;</c> cannot show this, which is why it is pinned with two.
    /// </remarks>
    [Fact]
    public void Whitespace_between_two_style_nodes_is_not_dropped()
    {
        // `.a` + whitespace + `.b{…}` is a DESCENDANT combinator, which the subset refuses.
        // Concatenated to `.a.b{…}` it would instead match this rect and paint it red.
        SvgTranslation translation = SvgHarness.Body(
            """<style><![CDATA[.a]]> <![CDATA[.b{fill:#ff0000}]]></style><rect class="a b" width="10" height="10"/>""");

        translation.Outcome.ShouldBe(
            SvgOutcome.Unsupported,
            "two nodes either side of whitespace are a descendant combinator, not a compound");
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.Style);

        // The control, and what makes the assertion above about the WHITESPACE rather than about
        // CDATA: the same compound written as one token is inside the subset and is matched.
        Fill("""<style><![CDATA[.a.b{fill:#00ff00}]]></style><rect class="a b" width="10" height="10"/>""")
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
