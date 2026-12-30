using System.Globalization;

namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.7's precedence ladder: rules 1–5, first present attribute wins, and every documented
/// substitution reported rather than swallowed.
/// </summary>
public sealed class ColorResolverTests
{
    private static readonly ResolvedTheme Theme = new(
        [
            Rgba.FromRgb(0x00_0000u),   // dk1
            Rgba.FromRgb(0xFF_FFFFu),   // lt1
            Rgba.FromRgb(0x44_546Au),   // dk2
            Rgba.FromRgb(0xE7_E6E6u),   // lt2
            Rgba.FromRgb(0x44_72C4u),   // accent1
            Rgba.FromRgb(0xED_7D31u),   // accent2
            Rgba.FromRgb(0xA5_A5A5u),   // accent3
            Rgba.FromRgb(0xFF_C000u),   // accent4
            Rgba.FromRgb(0x5B_9BD5u),   // accent5
            Rgba.FromRgb(0x70_AD47u),   // accent6
            Rgba.FromRgb(0x05_63C1u),   // hlink
            null,                       // folHlink — deliberately undeclared
        ],
        "Cambria",
        "Calibri");

    [Fact]
    public void The_context_default_is_black_for_text_and_white_for_a_fill_background()
    {
        ColorResolver.DefaultFor(ColorContext.TextOrBorder).ShouldBe(Rgba.Black);
        ColorResolver.DefaultFor(ColorContext.FillBackground).ShouldBe(Rgba.White);
    }

    [Fact]
    public void Rule_5_an_absent_colour_element_is_the_context_default()
    {
        // Which is also §6.5's rule for an omitted fgColor (black) and bgColor (white) — the trap
        // that makes a `solid` fill carrying only a bgColor print black.
        Resolve(ColorAttributes.None, ColorContext.TextOrBorder)
            .ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.ContextDefault, ColorDeviations.None));
        Resolve(ColorAttributes.None, ColorContext.FillBackground)
            .ShouldBe(new ResolvedColor(Rgba.White, ColorRule.ContextDefault, ColorDeviations.None));
    }

    [Fact]
    public void Rule_5_a_colour_element_carrying_only_a_tint_resolves_to_nothing()
    {
        // @tint is rule 3's companion, not a rung of its own.
        ResolvedColor resolved = Resolve(ColorAttributes.None with { Tint = "0.5" }, ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.ContextDefault, ColorDeviations.None));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    public void Rule_1_auto_wins_over_every_later_attribute(string auto)
    {
        // First present wins, so an @auto="1" alongside a loud @rgb resolves to the default. If
        // this ever came back FF0000 the ladder would be running in schema order instead.
        ResolvedColor resolved = Resolve(
            new ColorAttributes(auto, "FFFF0000", "4", "0.5", "2"),
            ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.Auto, ColorDeviations.None));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("false")]
    public void Rule_1_auto_false_is_not_a_colour_and_the_ladder_carries_on(string auto)
    {
        ResolvedColor resolved = Resolve(
            new ColorAttributes(auto, "FFFF0000", null, null, null),
            ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.FromRgb(0xFF_0000u), ColorRule.Literal, ColorDeviations.None));
    }

    [Theory]
    [InlineData("True")]
    [InlineData("TRUE")]
    [InlineData("yes")]
    [InlineData("")]
    public void A_malformed_auto_is_reported_and_read_as_false(string auto)
    {
        // xsd:boolean is case-sensitive, so "True" is not a truth value. FS-01 OPEN-19's reading:
        // report it (W2010) and take the schema default — which here leaves the rest of the ladder
        // standing, so the flag is additive rather than terminal.
        ResolvedColor resolved = Resolve(
            new ColorAttributes(auto, "FFFF0000", null, null, null),
            ColorContext.TextOrBorder);

        resolved.Color.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        resolved.Rule.ShouldBe(ColorRule.Literal);
        resolved.Deviations.ShouldBe(ColorDeviations.MalformedAuto);
        resolved.IsFaithful.ShouldBeFalse();
    }

    [Fact]
    public void Rule_2_an_rgb_attribute_wins_over_theme_and_indexed()
    {
        ResolvedColor resolved = Resolve(
            new ColorAttributes(null, "FF112233", "4", "0.5", "2"),
            ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.FromRgb(0x11_2233u), ColorRule.Literal, ColorDeviations.None));
    }

    [Theory]
    [InlineData("#112233")]
    [InlineData("")]
    [InlineData("nothex!!")]
    public void A_malformed_rgb_takes_the_context_default_and_does_not_fall_through(string rgb)
    {
        // §6.7 rule 2: "malformed → W2002 + context default". Crucially NOT "fall through to
        // @theme" — the @theme below would otherwise resolve to accent1.
        ResolvedColor text = Resolve(
            new ColorAttributes(null, rgb, "4", null, null),
            ColorContext.TextOrBorder);
        ResolvedColor fill = Resolve(
            new ColorAttributes(null, rgb, "4", null, null),
            ColorContext.FillBackground);

        text.ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.Literal, ColorDeviations.MalformedRgb));
        fill.ShouldBe(new ResolvedColor(Rgba.White, ColorRule.Literal, ColorDeviations.MalformedRgb));
    }

    [Fact]
    public void Rule_3_theme_zero_is_lt1_and_theme_one_is_dk1()
    {
        // The dk/lt swap, end to end through the ladder rather than through the mapping table.
        Resolve(Themed(0), ColorContext.TextOrBorder).Color.ShouldBe(Rgba.White);
        Resolve(Themed(1), ColorContext.TextOrBorder).Color.ShouldBe(Rgba.Black);
        Resolve(Themed(2), ColorContext.TextOrBorder).Color.ShouldBe(Rgba.FromRgb(0xE7_E6E6u));
        Resolve(Themed(3), ColorContext.TextOrBorder).Color.ShouldBe(Rgba.FromRgb(0x44_546Au));
    }

    [Fact]
    public void Rule_3_a_theme_slot_resolves_untinted_when_no_tint_is_written()
    {
        ResolvedColor resolved = Resolve(Themed(4), ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.FromRgb(0x44_72C4u), ColorRule.Theme, ColorDeviations.None));
    }

    [Theory]
    [InlineData("-0.5", "203864")]
    [InlineData("-0.25", "2F5597")]
    [InlineData("0", "4472C4")]
    [InlineData("0.25", "7395D3")]
    [InlineData("0.5", "A2B9E2")]
    [InlineData("2.5e-1", "7395D3")]
    public void Rule_3_a_tint_is_applied_through_the_HSL_algorithm(string tint, string expected)
    {
        // Including the exponent form, because @tint is an xsd:double and a producer may write one.
        ResolvedColor resolved = Resolve(Themed(4, tint), ColorContext.TextOrBorder);

        Rgba.TryParseRgb(expected, out Rgba wanted).ShouldBeTrue();
        resolved.ShouldBe(new ResolvedColor(wanted, ColorRule.Theme, ColorDeviations.None));
    }

    [Theory]
    [InlineData("12")]
    [InlineData("-1")]
    [InlineData("")]
    [InlineData("accent1")]
    [InlineData("4.0")]
    [InlineData(" 4")]
    [InlineData("+4")]
    [InlineData("99999999999999999999")]
    public void A_theme_index_that_addresses_no_slot_takes_the_context_default(string theme)
    {
        // §6.7.2's table runs 0-11 and states no meaning outside it, and @theme is declared as an
        // unsigned integer — so a sign, a decimal point, whitespace or a name is not an index
        // (FS-01 OPEN-21).
        ResolvedColor resolved = Resolve(new ColorAttributes(null, null, theme, null, null), ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.Theme, ColorDeviations.UnreadableThemeIndex));
    }

    [Fact]
    public void A_theme_referencing_colour_with_no_theme_part_takes_the_context_default()
    {
        // FS-01 §6.7 rule 5. §6.7.2 states no default clrScheme, so there is nothing for rule 3 to
        // resolve to and the ladder's last rung is what remains — reported, never silent.
        ResolvedColor text = ColorResolver.Resolve(
            Themed(4, "-0.25"),
            ColorContext.TextOrBorder,
            theme: null,
            IndexedPalette.Default);
        ResolvedColor fill = ColorResolver.Resolve(
            Themed(4),
            ColorContext.FillBackground,
            theme: null,
            IndexedPalette.Default);

        text.ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.Theme, ColorDeviations.ThemeSlotUnavailable));
        fill.ShouldBe(new ResolvedColor(Rgba.White, ColorRule.Theme, ColorDeviations.ThemeSlotUnavailable));
    }

    [Fact]
    public void A_slot_the_theme_declares_nothing_for_takes_the_context_default()
    {
        // Same rung, different cause: the theme parsed but folHlink holds nothing usable.
        ResolvedColor resolved = Resolve(Themed(11), ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.Theme, ColorDeviations.ThemeSlotUnavailable));
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("-1.5")]
    [InlineData("half")]
    [InlineData("")]
    [InlineData("0,5")]
    [InlineData("NaN")]
    public void A_tint_outside_its_declared_domain_leaves_the_slot_untinted(string tint)
    {
        // The colour still resolves — the slot is fine and only the modifier is not — so the
        // deviation is additive: W2010 on @tint, and the base slot colour.
        ResolvedColor resolved = Resolve(Themed(4, tint), ColorContext.TextOrBorder);

        resolved.Color.ShouldBe(Rgba.FromRgb(0x44_72C4u));
        resolved.Rule.ShouldBe(ColorRule.Theme);
        resolved.Deviations.ShouldBe(ColorDeviations.MalformedTint);
    }

    [Fact]
    public void A_malformed_auto_and_a_malformed_tint_are_both_reported()
    {
        // The reason the deviations are flags: two additive problems in one element, neither of
        // which ends the ladder.
        ResolvedColor resolved = Resolve(
            new ColorAttributes("True", null, "4", "nonsense", null),
            ColorContext.TextOrBorder);

        resolved.Color.ShouldBe(Rgba.FromRgb(0x44_72C4u));
        resolved.Deviations.ShouldBe(ColorDeviations.MalformedAuto | ColorDeviations.MalformedTint);
    }

    [Fact]
    public void Rule_4_an_indexed_colour_reads_the_palette()
    {
        Resolve(Indexed(2), ColorContext.TextOrBorder)
            .ShouldBe(new ResolvedColor(Rgba.FromRgb(0xFF_0000u), ColorRule.Indexed, ColorDeviations.None));
        Resolve(Indexed(22), ColorContext.TextOrBorder).Color.ShouldBe(Rgba.FromRgb(0xC0_C0C0u));
    }

    [Fact]
    public void Rule_4_reads_the_workbooks_override_rather_than_the_default_palette()
    {
        var palette = IndexedPalette.WithOverride([Rgba.FromRgb(0x10_2030u), Rgba.FromRgb(0x20_3040u)]);

        ColorResolver.Resolve(Indexed(0), ColorContext.TextOrBorder, Theme, palette)
            .Color.ShouldBe(Rgba.FromRgb(0x10_2030u));
        ColorResolver.Resolve(Indexed(8), ColorContext.TextOrBorder, Theme, palette)
            .Color.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void Rule_4_index_sixty_four_follows_the_context()
    {
        Resolve(Indexed(64), ColorContext.TextOrBorder).Color.ShouldBe(Rgba.Black);
        Resolve(Indexed(64), ColorContext.FillBackground).Color.ShouldBe(Rgba.White);
        Resolve(Indexed(65), ColorContext.TextOrBorder).Color.ShouldBe(Rgba.White);
    }

    [Theory]
    [InlineData("66")]
    [InlineData("100")]
    public void An_index_outside_the_palette_takes_the_context_default(string indexed)
    {
        // §6.7.1: "Index out of 0-65 → W2005 + context default."
        ResolvedColor resolved = Resolve(
            new ColorAttributes(null, null, null, null, indexed),
            ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.Indexed, ColorDeviations.IndexedOutOfPalette));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("")]
    [InlineData("two")]
    [InlineData("2.0")]
    public void An_indexed_value_that_is_not_an_index_is_a_different_deviation(string indexed)
    {
        // It cannot be "out of palette" because it is not an index at all, so it takes W2002's
        // invalid-colour path rather than W2005's (FS-01 OPEN-21).
        ResolvedColor resolved = Resolve(
            new ColorAttributes(null, null, null, null, indexed),
            ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.Indexed, ColorDeviations.UnreadableIndexedValue));
    }

    [Fact]
    public void A_tint_beside_an_indexed_colour_is_not_applied()
    {
        // §6.7 attaches @tint to rule 3 only. Applying it to a palette entry would be a rule the
        // FS does not state — and it is not validated either, because it is not read.
        ResolvedColor resolved = Resolve(
            new ColorAttributes(null, null, null, "0.5", "2"),
            ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.FromRgb(0xFF_0000u), ColorRule.Indexed, ColorDeviations.None));
    }

    [Fact]
    public void A_tint_beside_an_rgb_colour_is_not_applied_and_not_validated()
    {
        ResolvedColor resolved = Resolve(
            new ColorAttributes(null, "FF112233", null, "not a number", null),
            ColorContext.TextOrBorder);

        resolved.ShouldBe(new ResolvedColor(Rgba.FromRgb(0x11_2233u), ColorRule.Literal, ColorDeviations.None));
    }

    [Fact]
    public void Every_resolved_colour_is_opaque()
    {
        // §6.7: alpha forced FF, across every rung of the ladder including the failure arms.
        ColorAttributes[] cases =
        [
            ColorAttributes.None,
            new("1", null, null, null, null),
            new(null, "00112233", null, null, null),
            new(null, "not hex", null, null, null),
            Themed(4),
            Themed(4, "-0.25"),
            Themed(11),
            Themed(99),
            Indexed(0),
            Indexed(64),
            Indexed(65),
            Indexed(66),
        ];

        foreach (ColorAttributes attributes in cases)
        {
            foreach (ColorContext context in Enum.GetValues<ColorContext>())
            {
                Resolve(attributes, context).Color.IsOpaque.ShouldBeTrue(attributes.ToString());
            }
        }
    }

    [Fact]
    public void The_same_element_resolves_to_the_same_bytes_twice()
    {
        // FS-00 §3 R4: the resolver is a pure function of its arguments, with no cache that could
        // make a second read differ from the first.
        ColorAttributes attributes = Themed(4, "-0.25");

        ResolvedColor first = Resolve(attributes, ColorContext.TextOrBorder);
        ResolvedColor second = Resolve(attributes, ColorContext.TextOrBorder);

        second.ShouldBe(first);
        first.Color.ShouldBe(Rgba.FromRgb(0x2F, 0x55, 0x97));
    }

    [Fact]
    public void A_null_palette_is_refused() =>
        Should.Throw<ArgumentNullException>(static () =>
            ColorResolver.Resolve(ColorAttributes.None, ColorContext.TextOrBorder, null, null!));

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1E400")]
    [InlineData("-1E400")]
    public void A_tint_text_that_reads_as_a_non_finite_double_never_reaches_the_algorithm(string tint)
    {
        // These five all PARSE: double.TryParse accepts the IEEE symbols and overflows an
        // out-of-range exponent to an infinity rather than failing, so the lexical guard alone
        // would let them through. ColorTransforms.ApplyTint throws ArgumentOutOfRangeException on
        // any of them (§6.7.2 gives the algorithm over [-1, 1] only), and an escaped exception out
        // of the model layer is FS-01 §7's exit 5 — a workbook that fails to convert because one
        // @tint said "NaN". What stops it is the range test in ReadTint, which NaN fails on both
        // comparisons and the infinities fail on one, so the value is reported and read as 0.
        ResolvedColor resolved = Resolve(Themed(4, tint), ColorContext.TextOrBorder);

        resolved.Color.ShouldBe(Rgba.FromRgb(0x44_72C4u));
        resolved.Rule.ShouldBe(ColorRule.Theme);
        resolved.Deviations.ShouldBe(ColorDeviations.MalformedTint);
    }

    [Fact]
    public void A_tint_that_underflows_to_zero_is_inside_the_domain_and_is_not_a_deviation()
    {
        // The other side of the same guard: "1e-400" underflows to 0, which IS in [-1, 1], so it
        // is §6.7.2's "t = 0 -> unchanged" and there is nothing to report. Pinned so a future
        // tightening of ReadTint cannot start warning about a value the section admits.
        Resolve(Themed(4, "1e-400"), ColorContext.TextOrBorder)
            .ShouldBe(new ResolvedColor(Rgba.FromRgb(0x44_72C4u), ColorRule.Theme, ColorDeviations.None));
    }

    [Theory]
    [InlineData("99", ColorDeviations.UnreadableThemeIndex)]
    [InlineData("11", ColorDeviations.ThemeSlotUnavailable)]
    public void A_malformed_tint_is_not_reported_when_the_theme_reference_already_failed(
        string theme,
        ColorDeviations expected)
    {
        // Rule 3 leaves the ladder as soon as the slot cannot be produced, so @tint is never read
        // and never reported — the tint of a colour that resolved to the context default modifies
        // nothing. That makes MalformedTint and the two terminal theme deviations mutually
        // exclusive, which is the invariant ColorReader relies on when it says at most one W2002
        // can fire per element. Pinned because it is a property of statement ORDER: hoisting the
        // @tint read above the slot lookup would quietly add a second warning to these elements.
        //
        // @theme="11" is folHlink, which the theme above deliberately leaves undeclared.
        Resolve(new ColorAttributes(null, null, theme, "not a double", null), ColorContext.TextOrBorder)
            .ShouldBe(new ResolvedColor(Rgba.Black, ColorRule.Theme, expected));
    }

    private static ColorAttributes Themed(int themeIndex, string? tint = null) => new(
        null,
        null,
        themeIndex.ToString(CultureInfo.InvariantCulture),
        tint,
        null);

    private static ColorAttributes Indexed(int index) => new(
        null,
        null,
        null,
        null,
        index.ToString(CultureInfo.InvariantCulture));

    private static ResolvedColor Resolve(ColorAttributes attributes, ColorContext context) =>
        ColorResolver.Resolve(attributes, context, Theme, IndexedPalette.Default);
}
