using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §9's render steps for a <see cref="SectionKind.Fraction"/> section, step by step.
/// </summary>
/// <remarks>
/// <para>The normative assertions are the fixture — <c>NUM/fractions</c> carries §18's rows 19–23
/// and 49 verbatim through <see cref="ExpectedStringsFixtureTests"/>. This file is the other half:
/// each numbered step in isolation, and the cases no §18 row reaches: both carries, the padding rules,
/// and the hidden fraction under a fill.</para>
/// </remarks>
public sealed class FractionSectionRenderingTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    /// <param name="code">The format code.</param>
    /// <param name="value">The cell value.</param>
    /// <param name="expected">The one coalesced text run §18's canonical form expects.</param>
    [Theory]

    // Step 1: the split, and the integer field's own pads (§7 step 6).
    [InlineData("# ?/?", 0.5, " 1/2")]
    [InlineData("# ?/?", 2.5, "2 1/2")]
    [InlineData("0 ?/?", 0.5, "0 1/2")]
    [InlineData("?0 ?/?", 2.5, " 2 1/2")]

    // Step 2: roundHalfAway(f × den) against a literal denominator, half-away included.
    [InlineData("# ?/16", 0.26, " 4/16")]
    [InlineData("# ?/16", 0.5, " 8/16")]
    [InlineData("# ?/8", 0.3, " 2/8")]
    [InlineData("# ?/4", 0.125, " 1/4")]
    [InlineData("# ??/100", 0.265, " 27/100")]

    // Step 3: the convergent, the semiconvergent, and the budget that decides between them.
    [InlineData("# ??/??", 3.14159, "3  1/7 ")]
    [InlineData("# ???/???", 3.14159, "3  16/113")]
    [InlineData("# ?/?", 0.9, " 8/9")]
    [InlineData("# ??/??", 0.9, "  9/10")]
    [InlineData("# ?/?", 1.0 / 3.0, " 1/3")]

    // Step 5's padding: numerator `?` on the left, denominator `?` on the right.
    [InlineData("# ??/??", 0.5, "  1/2 ")]
    [InlineData("# ???/???", 0.5, "   1/2  ")]
    [InlineData("# ##/##", 0.5, "1/2")]

    // Step 6's improper mode: `a` itself, and a numerator past its budget emitted in full.
    [InlineData("?/?", 3.5, "7/2")]
    [InlineData("?/?", 12.5, "25/2")]
    [InlineData("??/??", 3.5, " 7/2 ")]

    // §6's minus stands before the whole section, its blanks included.
    [InlineData("# ?/?", -2.5, "-2 1/2")]
    [InlineData("# ?/?", -0.5, "- 1/2")]
    [InlineData("0 ?/?", -0.5, "-0 1/2")]

    // The same for an improper fraction, which never carries.
    [InlineData("?/?", -3.5, "-7/2")]
    [InlineData("??/??", -3.5, "- 7/2 ")]
    [InlineData("0/0", -3.5, "-7/2")]
    [InlineData("?/2", -0.8, "-2/2")]

    // §7 steps 1–4's scaling reaches §9 too: `v'` is the scaled value.
    [InlineData("# ?/?%", 0.005, " 1/2%")]
    public void A_fraction_section_renders_what_the_step_states(string code, double value, string expected) =>
        Displayed.Text(Render(code, value).Segments).ShouldBe(expected);

    [Fact]
    public void Improper_mode_keeps_the_whole_value_in_the_fraction_rather_than_carrying()
    {
        // There is no integer placeholder for step 4's carry, so the fraction keeps the value.
        Render("?/2", 0.8).Segments.ShouldBe([new OutText("2/2")]);
        Render("?/?", 1.0).Segments.ShouldBe([new OutText("1/1")]);

        // The controls: the same values under the same denominators WITH an integer placeholder,
        // where the carry has a site and does run.
        Render("# 0/2", 0.8).Segments.ShouldBe([new OutText("1 0/2")]);
        Render("# 0/0", 1.0).Segments.ShouldBe([new OutText("1 0/1")]);
    }

    /// <summary>
    /// The ends of a double. <c>number-formats.tsv</c> holds what Excel prints for the first four; it
    /// refuses to load the last one, which this module's limit of 255 characters lets through.
    /// </summary>
    [Fact]
    public void A_value_past_a_double_is_a_zero_and_the_search_ends()
    {
        Displayed.Text(Render("# ?/?%", 1E+307).Segments).ShouldBe("0    %");
        Displayed.Text(Render("?/?%", 1E+307).Segments).ShouldBe("0/1%");
        Displayed.Text(Render("#/5", double.MaxValue).Segments).ShouldBe("0/5");
        Displayed.Text(Render("?/100", 1E+306).Segments).ShouldBe("0/100");

        string percents = new('%', 160);
        Displayed.Text(Render("# ?/?" + percents, 0).Segments).ShouldBe("0    " + percents);
        Displayed.Text(Render("0/0" + percents, 1234.5).Segments).ShouldBe("0/1" + percents);
        Displayed.Text(Render("?/16" + percents, 5).Segments).ShouldBe("0/16" + percents);
    }

    /// <summary>A numerator Excel has no room for is a cell full of <c>#</c>, without a minus.</summary>
    [Fact]
    public void A_numerator_too_large_is_a_hash_fill()
    {
        Render("?/2", 16383.5).Segments.ShouldBe([new OutText("32767/2")]);
        Render("?/2", 16384).Segments.ShouldBe([new OutFill('#')]);
        Render("?/2", -20000).Segments.ShouldBe([new OutFill('#')]);
        Render("?/2", -20000).NumericHashEligible.ShouldBeTrue();
        Render("?/?", 999_999_999).Segments.ShouldBe([new OutText("999999999/1")]);
        Render("?/?", 2_147_483_648).Segments.ShouldBe([new OutFill('#')]);

        // Beside an integer part the fraction carries instead.
        Displayed.Text(Render("# ?/32768", 0.99999).Segments).ShouldBe("1        ");
    }

    [Fact]
    public void A_fixed_denominator_above_32768_is_not_a_fraction()
    {
        Displayed.Text(Render("# ?/32768", 0.5).Segments).ShouldBe(" 16384/32768");

        var engine = new NumberFormatEngine();
        foreach (string code in (string[])["# ?/32769", "# ?/99999", "# ?/100000", "# ?/1000000000", "?/9999999999999"])
        {
            CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);

            compiled.Diagnostics.ShouldHaveSingleItem(code).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode, code);
            Displayed.Text(engine.Format(CellValue.ForNumber(0.5), compiled).Segments).ShouldBe("0.5", code);
        }
    }

    [Fact]
    public void Digits_and_a_slash_without_a_placeholder_are_a_literal()
    {
        Render("24/7", 5).Segments.ShouldBe([new OutText("24/7")]);
        Render("24/7", 5).Diagnostics.ShouldBeEmpty();

        var engine = new NumberFormatEngine();
        foreach (string code in (string[])["/5", "\"Q\"/1", "1/2/3"])
        {
            engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette)
                .Diagnostics.ShouldHaveSingleItem(code).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode, code);
        }
    }

    [Fact]
    public void A_fraction_section_reports_nothing_and_stays_a_hash_eligible_Number()
    {
        // §9 has no W21xx row of its own: a faithful rendering emits no diagnostic at all (§1).
        FormatResult result = Render("# ??/??", 3.14159);

        result.Diagnostics.ShouldBeEmpty();
        result.Class.ShouldBe(ValueClass.Number);
        result.NumericHashEligible.ShouldBeTrue();
        result.ColorOverride.ShouldBeNull();

        // §14 still applies: the selected section's colour rides out on the result.
        Render("[Red]# ??/??", 3.14159).ColorOverride.ShouldBe(0xFF0000FFu);
    }

    [Fact]
    public void One_compiled_program_renders_the_same_thing_from_every_thread()
    {
        // §5's memo hands one CompiledFormat to every render thread (§1: the engine is free of
        // ambient state), and §9's renderer holds none of its own.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("# ??/??", CultureSpec.EnUs, date1904: false, Palette);
        string[] rendered = new string[256];

        Parallel.For(0, rendered.Length, index =>
        {
            FormatResult result = engine.Format(CellValue.ForNumber(3.14159), compiled);
            rendered[index] = ExpectedStrings.Describe(result.Segments);
        });

        rendered.ShouldAllBe(entry => entry == "text(3 ) skip(0) text(1/7) skip(0)");
    }

    [Fact]
    public void The_integer_part_is_grouped_by_the_section_culture()
    {
        // §9's integer part is §7 step 6's field, so step 7's grouping reaches it — and the
        // separator is the section culture's, never the ambient one's (§15). Nothing groups the
        // numerator or the denominator: step 7 counts "the emitted integer digits", and neither of
        // those two is one.
        Displayed.Text(Render("#,##0 ?/?", 1234.5).Segments).ShouldBe("1,234 1/2");
        Displayed.Text(Render("#,##0 ?/?", 1234.5, Culture("de-DE")).Segments).ShouldBe("1.234 1/2");

        // The control, so the rows above are about the comma and not about the width: the same value
        // under a code with no grouping comma emits its integer digits unbroken.
        Displayed.Text(Render("# ??/??", 1234.5).Segments).ShouldBe("1234  1/2 ");
    }

    [Fact]
    public void The_rejection_is_scoped_to_the_section_and_replaces_the_whole_program()
    {
        // A new compile-time rejection is the risky half of the rule above — it turns a code that
        // rendered into `General` — so where it stops is worth stating as loudly as where it fires.
        // It is per-section, as every §5 step 6 rejection but the whole-code ones is: it reads one
        // section's own point and slash. So a decimal point in the *number* section beside a
        // fraction section is untouched, and each section keeps rendering its own kind — §6 picking
        // the second for a negative value and negating it first.
        Render("0.00;# ?/?", 1.5).Segments.ShouldBe([new OutText("1.50")]);
        Render("0.00;# ?/?", -1.5).Segments.ShouldBe([new OutText("1 1/2")]);

        // …and when the offending shape *is* one of the sections, §5 step 6 replaces the whole
        // program rather than that section, which is what `A_rejected_code_carries_only_its_
        // rejection` states in general and what makes this guard's blast radius a code-level
        // decision the caller sees once.
        CompiledFormat rejected = new NumberFormatEngine()
            .Compile("# ?/?;0.0 ?/?", CultureSpec.EnUs, date1904: false, Palette);
        rejected.Sections[0].Kind.ShouldBe(SectionKind.General);
        rejected.Diagnostics.ShouldHaveSingleItem().Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
    }

    [Fact]
    public void A_slash_bearing_date_code_with_a_subsecond_point_is_still_a_date()
    {
        // The shape that looks like it should have been caught: a date section is full of slashes
        // and §10.6 spells `ss.00`, so Excel's own built-in date-times (§16's id 22 and its
        // seconds-bearing siblings) carry a slash and a `.` in one section. Three independent things
        // keep the rule above off them — §4 scopes the point to the numeric body, §10.6's `.` is
        // folded into the subsecond field before the compiler classifies at all, and a slash needs
        // digit placeholders on both sides to be a separator, which a date section may not have —
        // and each is asserted somewhere on its own (`A_dot_in_a_date_section_is_a_literal_not_the_
        // decimal_point`, `The_rule_above_does_not_reach_a_subsecond_separator`, the `d/16` row of
        // `A_grammar_violation_becomes_W2101_and_the_General_substitute`). What none of them covers
        // is the *combination*, which is the spelling a real workbook writes: measured, all three
        // hold at once, so this is the outcome rather than a fourth mechanism. `DateRenderingTests`
        // owns what these print; this states that §9's guard is not what decides it.
        foreach (string code in new[] { "m/d/yy h:mm:ss.00", "m/d/yy h:mm", "[$-409]m/d/yy h:mm:ss.000" })
        {
            CompiledFormat compiled = new NumberFormatEngine()
                .Compile(code, CultureSpec.EnUs, date1904: false, Palette);

            compiled.Sections[0].Kind.ShouldBe(SectionKind.Date, code);
            compiled.Sections[0].Tokens.ShouldNotContain(
                static token => token is DecimalPointToken,
                code);
            compiled.Diagnostics.ShouldBeEmpty(code);
        }

        Render("m/d/yy h:mm:ss.00", 1.5).Segments.ShouldBe([new OutText("1/1/00 12:00:00.00")]);
    }

    /// <summary>
    /// The precondition §9 step 3's search rests on and nothing else states: a Fraction section
    /// always has a denominator budget of at least one digit.
    /// </summary>
    /// <remarks>
    /// Step 3.3 divides by the convergent's denominator <c>q1</c>, which is non-zero only because
    /// the loop shifts at least once, which holds only because <c>Dmax = 10^DenDigits − 1</c> is at
    /// least 9. A Fraction section with neither a denominator placeholder nor a literal denominator
    /// would make <c>Dmax</c> zero, break on the first term with <c>q1 = 0</c>, and divide by zero —
    /// so the budget is a grammar property rather than a comment's assumption. §4 is what supplies
    /// it: a <c>/</c> is a fraction separator only with a digit placeholder before it AND a
    /// placeholder or a literal denominator after it, so <c>#&#160;?/</c> is a Number section whose
    /// slash is a literal. Relaxing that classifier would turn a hostile format code into a crash,
    /// which is why every spelling's kind is asserted here rather than assumed.
    /// </remarks>
    /// <param name="code">A format code carrying a slash.</param>
    /// <param name="kind">The section kind §5 step 3 classifies it as.</param>
    [Theory]

    // A slash with nothing §4 accepts as a denominator after it: a literal, a quoted digit run, a
    // percent, a skip, a fill, or the section end. None of these is a fraction.
    [InlineData("# ?/", SectionKind.Number)]
    [InlineData("# ?/-", SectionKind.Number)]
    [InlineData("# ?/\"16\"", SectionKind.Number)]
    [InlineData("# ?/%", SectionKind.Number)]
    [InlineData("# ?/_x", SectionKind.Number)]
    [InlineData("# ?/*x", SectionKind.Number)]
    [InlineData("# 0/", SectionKind.Number)]
    [InlineData("?/", SectionKind.Number)]
    [InlineData("0/", SectionKind.Number)]

    // A digit run is a fixed denominator only immediately after the slash (§4), so a placeholder in
    // front of one is not a code §4 spells at all: W2101 → General, not a fraction with `Dmax = 0`.
    [InlineData("# ?/01", SectionKind.General)]

    // And the spellings that ARE fractions, each with a budget the search can use.
    [InlineData("# ?/?", SectionKind.Fraction)]
    [InlineData("# ??/??", SectionKind.Fraction)]
    [InlineData("# ?/16", SectionKind.Fraction)]
    [InlineData("# ?/0", SectionKind.Fraction)]
    [InlineData("# ?/ ?", SectionKind.Fraction)]
    [InlineData("# ?/16?", SectionKind.Fraction)]
    [InlineData("?/?", SectionKind.Fraction)]
    [InlineData("0/0", SectionKind.Fraction)]
    public void Every_fraction_section_the_compiler_builds_has_a_denominator_the_search_can_use(
        string code,
        SectionKind kind)
    {
        FormatSection section = new NumberFormatEngine()
            .Compile(code, CultureSpec.EnUs, date1904: false, Palette)
            .Sections[0];

        section.Kind.ShouldBe(kind, code);
        if (kind != SectionKind.Fraction)
        {
            return;
        }

        FractionSpec geometry = section.Number.ShouldNotBeNull().Fraction.ShouldNotBeNull();
        (geometry.DenDigits > 0 || geometry.FixedDenominator is not null).ShouldBeTrue(code);

        // And the search itself, over a value with a fractional part to approximate: a `Dmax` of
        // zero would surface here as a DivideByZeroException rather than as a wrong string.
        Render(code, 0.26).Segments.ShouldNotBeEmpty(code);
    }

    [Fact]
    public void A_non_finite_value_is_a_broken_caller_contract_rather_than_a_rendering()
    {
        // FS-01 §4.3 admits a numeric cell only on a round-trip finite parse (W1019 otherwise), so
        // §9 has no reading for NaN or ±∞ and no rule to fall back on. The guard lives once at the
        // module boundary rather than inside each renderer, which is why the case is worth stating
        // for §9's kind too: `NumberSectionRenderingTests`' copy would still pass if the guard moved
        // into §7's renderer alone.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("# ?/?", CultureSpec.EnUs, date1904: false, Palette);

        Should.Throw<ArgumentOutOfRangeException>(
            () => engine.Format(CellValue.ForNumber(double.NaN), compiled));
        Should.Throw<ArgumentOutOfRangeException>(
            () => engine.Format(CellValue.ForNumber(double.PositiveInfinity), compiled));
    }

    private static FormatResult Render(string code, double value, CultureSpec? culture = null)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(
            CellValue.ForNumber(value),
            engine.Compile(code, culture ?? CultureSpec.EnUs, date1904: false, Palette));
    }

    private static CultureSpec Culture(string tag) => ExpectedStrings.Culture(tag);
}
