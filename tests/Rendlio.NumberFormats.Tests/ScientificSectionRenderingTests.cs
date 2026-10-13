using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §8's render steps for a <see cref="SectionKind.Scientific"/> section, step by step.
/// </summary>
/// <remarks>
/// <para>The normative assertions are the fixture — <c>NUM/scientific</c> carries §18's rows 17, 18
/// and 48 verbatim through <see cref="ExpectedStringsFixtureTests"/>. This file is the other half:
/// the mechanics of each numbered step in isolation, and the cases no §18 row reaches — the snap at
/// both signs of the exponent, the re-round overflow's neighbours, the exponent field's two padding
/// rules, and the double-range extremes.</para>
/// <para>Every expectation here is read off §8's own text, never off an Excel observation.</para>
/// </remarks>
public sealed class ScientificSectionRenderingTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    /// <param name="code">The format code.</param>
    /// <param name="value">The cell value.</param>
    /// <param name="expected">The one coalesced text run §18's canonical form expects.</param>
    [Theory]

    // Steps 2–4 with i = 1: plain normalised scientific, the mantissa rounded at f.
    [InlineData("0.00E+00", 12200000, "1.22E+07")]
    [InlineData("0.0E+0", 12200000, "1.2E+7")]
    [InlineData("0E+0", 12200000, "1E+7")]
    [InlineData("0.00E+00", 1, "1.00E+00")]
    [InlineData("0.00E+00", 0.0000122, "1.22E-05")]
    [InlineData("0.000E+00", 1.2345e7, "1.235E+07")]

    // Step 3's snap with i = 3 and i = 2, above and below 1. Every leading placeholder counts
    // towards i, so `#0` snaps to even exponents and `##0` to multiples of three. floor(e0 / i)
    // is a floor: below 1 a truncating division answers one step higher and moves a whole
    // exponent — 1.22e-5 under `#0.0E+0` would be `0.1E-4` rather than `12.2E-6`.
    [InlineData("##0.0E+0", 12200000, "12.2E+6")]
    [InlineData("##0.0E+0", 1220000, "1.2E+6")]
    [InlineData("##0.0E+0", 122000000, "122.0E+6")]
    [InlineData("##0.0E+0", 0.0000122, "12.2E-6")]
    [InlineData("##0.0E+0", 0.00122, "1.2E-3")]
    [InlineData("##0.0E+0", 0.122, "122.0E-3")]
    [InlineData("#0.0E+0", 0.0000122, "12.2E-6")]
    [InlineData("#0.0E+0", 0.000122, "1.2E-4")]

    // Step 5: the rounding that pushes the mantissa to 10^i, and its neighbours on both sides.
    [InlineData("0.0E+0", 9.999, "1.0E+1")]
    [InlineData("0.0E+0", 9.94, "9.9E+0")]
    [InlineData("0.0E+0", 9.95, "1.0E+1")]
    [InlineData("0E+0", 9.5, "1E+1")]
    [InlineData("##0.0E+0", 999.99, "1.0E+3")]

    // Step 5 where the snap put the exponent below zero, which is the one place the step's two
    // clauses interact with step 6's sign: `exp += i` moves the exponent by a whole snap step, so it
    // can cross zero and change which of step 6's two sign rules fires. 0.999999 under `##0.0E+0`
    // has e0 = −1 and exp = −3, the mantissa rounds from 999.999 to 1000.0, and the bump lands the
    // exponent on exactly 0 — where `E+` prints a `+` for what a moment earlier was negative. The
    // rows below it are the two neighbours that say the crossing is the step and not the sign: one
    // overflow that stays negative, and one that does not overflow at all.
    [InlineData("##0.0E+0", 0.999999, "1.0E+0")]
    [InlineData("##0.0E+0", 0.000999999, "1.0E-3")]
    [InlineData("##0.0E+0", 0.0999999, "100.0E-3")]
    [InlineData("##0.0E+0", -0.999999, "-1.0E+0")]

    // …and the bound step 5 tests is 10^i rather than 10, so a wider mantissa overflows later:
    // 0.99999999 under four integer placeholders rounds to 10000.0 and divides by 10^4.
    [InlineData("###0.0E+0", 0.99999999, "1.0E+0")]

    // Step 6's sign rule, both markers and both signs of the exponent.
    [InlineData("0.00E-00", 12200000, "1.22E07")]
    [InlineData("0.00E-00", 0.0000122, "1.22E-05")]
    [InlineData("0.00e+00", 12200000, "1.22e+07")]
    [InlineData("0.00e-00", 0.0000122, "1.22e-05")]

    // Step 6's exponent width: zero-padded to the placeholder count, wider when it must be.
    [InlineData("0.0E+000", 12200000, "1.2E+007")]
    [InlineData("0.0E+0", 1.22e100, "1.2E+100")]
    [InlineData("0.0E+0", 1.22e-100, "1.2E-100")]
    [InlineData("0.0E+0000", 1.22e100, "1.2E+0100")]

    // Step 1's zero, at every mantissa and exponent width.
    [InlineData("0.00E+00", 0, "0.00E+00")]
    [InlineData("##0.0E+0", 0, "0.0E+0")]
    [InlineData("0.00E-00", 0, "0.00E00")]

    // Step 6's "per §7 steps 6–9": the mantissa's pads and sign are §7's.
    [InlineData("0.00E+00", -12200000, "-1.22E+07")]
    [InlineData("##0.0E+0", -12200000, "-12.2E+6")]
    [InlineData("0.0##E+0", 1.2e7, "1.2E+7")]
    [InlineData("0.0??E+0", 1.2e7, "1.2  E+7")]
    [InlineData("??0.0E+0", 12200000, " 12.2E+6")]
    [InlineData("??0.0E+0", -12200000, " -12.2E+6")]
    public void A_scientific_section_renders_what_the_step_states(string code, double value, string expected) =>
        Render(code, value).Segments.ShouldBe([new OutText(expected)]);

    [Fact]
    public void The_exponent_comes_off_the_decimal_digits_rather_than_a_floating_logarithm()
    {
        // Step 2 says so in as many words. A value whose binary log10 lands a hair under an integer
        // is where the two disagree: 1e23 is not exactly representable, and Math.Log10 of the
        // nearest double answers 23 only because it rounds — the digits answer it outright.
        Render("0.00E+00", 1e23).Segments.ShouldBe([new OutText("1.00E+23")]);
        Render("0.00E+00", 1e-23).Segments.ShouldBe([new OutText("1.00E-23")]);

        // The extremes of the double range, where a logarithm has the least room left.
        Render("0.00E+00", double.MaxValue).Segments.ShouldBe([new OutText("1.80E+308")]);
        // decimal15 starts from the "R" round-trip string, so the smallest subnormal enters as
        // its shortest round-trippable spelling — 5E-324, not the exact 4.94065...E-324 — and
        // §8 renders that. The exponent is still the digits' own (§7's decimal15, §8 step 2).
        Render("0.00E+00", double.Epsilon).Segments.ShouldBe([new OutText("5.00E-324")]);
    }

    [Fact]
    public void The_engineering_snap_holds_across_a_whole_run_of_exponents()
    {
        // Step 3 with i = 3 partitions the exponents into runs of three, and the mantissa's integer
        // digit count is what moves inside a run. Walking a decade at a time is what shows the
        // partition rather than one point of it.
        Render("##0.0E+0", 1e0).Segments.ShouldBe([new OutText("1.0E+0")]);
        Render("##0.0E+0", 1e1).Segments.ShouldBe([new OutText("10.0E+0")]);
        Render("##0.0E+0", 1e2).Segments.ShouldBe([new OutText("100.0E+0")]);
        Render("##0.0E+0", 1e3).Segments.ShouldBe([new OutText("1.0E+3")]);
        Render("##0.0E+0", 1e-1).Segments.ShouldBe([new OutText("100.0E-3")]);
        Render("##0.0E+0", 1e-2).Segments.ShouldBe([new OutText("10.0E-3")]);
        Render("##0.0E+0", 1e-3).Segments.ShouldBe([new OutText("1.0E-3")]);
        Render("##0.0E+0", 1e-4).Segments.ShouldBe([new OutText("100.0E-6")]);
    }

    [Fact]
    public void The_scaling_of_step_1_is_seven_steps_1_to_4()
    {
        // Step 1 is "the value after §7 steps 1–4", so the trailing commas and the percents scale
        // the value before the exponent is taken off it — and they compose into one exact shift.
        Render("0.0E+0%", 0.0122).Segments.ShouldBe([new OutText("1.2E+0%")]);
        Render("0.0E+0,", 12200000).Segments.ShouldBe([new OutText("1.2E+4")]);
        Render("0.0E+0,,", 12200000).Segments.ShouldBe([new OutText("1.2E+1")]);

        // A hostile scaling run may leave the double range in either direction; the shift is on the
        // decimal triple, so neither end wraps or loses a digit.
        Render("0.0E+0" + new string(',', 40), 1e300).Segments.ShouldBe([new OutText("1.0E+180")]);
        Render("0.0E+0" + new string('%', 40), 1e-300).Segments.ShouldBe(
            [new OutText("1.0E-220" + new string('%', 40))]);
    }

    [Fact]
    public void Literals_fills_and_skips_keep_their_token_positions()
    {
        // §7 step 10 with §17, which §8 inherits by walking the same token stream.
        Render("\"x\"0.0E+0\" u\"", 12200000).Segments.ShouldBe([new OutText("x1.2E+7 u")]);
        Render("*-0.0E+0_)", 12200000).Segments.ShouldBe(
        [
            new OutFill('-'),
            new OutText("1.2E+7"),
            new OutSkip(')'),
        ]);
    }

    [Fact]
    public void A_scientific_section_reports_nothing_and_stays_a_hash_eligible_Number()
    {
        // §8 has no W21xx row of its own: a faithful rendering emits no diagnostic at all (§1).
        FormatResult result = Render("0.00E+00", 12200000);

        result.Diagnostics.ShouldBeEmpty();
        result.Class.ShouldBe(ValueClass.Number);
        result.NumericHashEligible.ShouldBeTrue();
        result.ColorOverride.ShouldBeNull();

        // §14 still applies: the selected section's colour rides out on the result.
        Render("[Red]0.00E+00", 12200000).ColorOverride.ShouldBe(0xFF0000FFu);
    }

    [Fact]
    public void The_decimal_point_is_the_section_cultures_separator()
    {
        // §4: the `.` token emits DecimalSep wherever it sits, the exponent marker included.
        Render("0.00E+00", 12200000, Culture("de-DE")).Segments.ShouldBe([new OutText("1,22E+07")]);
    }

    [Fact]
    public void Step_1s_value_is_section_6s_and_not_the_cells()
    {
        // Step 1 opens on `v'`, and §6 — not §8 — is what makes `v'` differ from the cell's number:
        // in positional mode the second of two sections renders the *negated* value, so the minus is
        // gone before step 1 ever runs and the section shows a magnitude. Every other case in this
        // file writes one section, where the two coincide; this is the one that says which of them
        // step 1 means, and the sections either side of the code say it is positional §6 doing the
        // negating rather than the section's own index.
        Render("0.00E+00;0.00E+00", -12200000).Segments.ShouldBe([new OutText("1.22E+07")]);
        Render("0.00E+00;0.00E+00", 12200000).Segments.ShouldBe([new OutText("1.22E+07")]);
        Render("# ?/?;0.00E+00", -12200000).Segments.ShouldBe([new OutText("1.22E+07")]);

        // The minus a negative section shows is therefore the code's own literal, not the value's.
        Render("0.00E+00;-0.00E+00", -12200000).Segments.ShouldBe([new OutText("-1.22E+07")]);

        // And the contrast that keeps this about §6 rather than about section order: §6's
        // *conditional* mode negates nothing, so the same second section keeps the sign — which is
        // also why the negation cannot be folded into §8 step 1 itself.
        Render("[>1]0.00E+00;##0.0E+0", -12200000).Segments.ShouldBe([new OutText("-12.2E+6")]);
    }

    [Fact]
    public void A_second_decimal_point_draws_a_separator_after_the_exponent_step_6_emitted_whole()
    {
        // "Wherever it sits" includes right of the marker, where §8 has no field for a point at all:
        // step 6 emits `|exp|` whole *at* the marker, so a second point draws a separator after the
        // exponent's digits and moves none of them. §9's fractions raise the same question — a point
        // in a section whose steps have none — and there it can move a digit, which is why that
        // shape is rejected and this one is not (`NumberFormatCompilerTests`). FS-02's OPEN-15 row
        // states this string, so it is pinned here to keep the row falsifiable.
        Render("0.0E+0.0", 12200000).Segments.ShouldBe([new OutText("1.2E+07.")]);
    }

    [Fact]
    public void One_compiled_program_renders_the_same_thing_from_every_thread()
    {
        // §5's memo hands one CompiledFormat to every render thread (§1: the engine is free of
        // ambient state), and §8's renderer holds none of its own.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("##0.0E+0", CultureSpec.EnUs, date1904: false, Palette);
        string[] rendered = new string[256];

        Parallel.For(0, rendered.Length, index =>
        {
            FormatResult result = engine.Format(CellValue.ForNumber(0.0000122), compiled);
            rendered[index] = ExpectedStrings.Describe(result.Segments);
        });

        rendered.ShouldAllBe(entry => entry == "text(12.2E-6)");
    }

    [Fact]
    public void The_mantissa_is_grouped_by_the_section_culture()
    {
        // Step 6 emits the mantissa "per §7 steps 6–9", and step 7 of those four is grouping — so a
        // mantissa wide enough to cross a group boundary carries the separator. `#,##0.0E+0` is what
        // makes it that wide: the comma sits between two digit placeholders, so §4 reads it as
        // grouping rather than as scaling, and step 3's `i` counts all four placeholders — exponents
        // snap to multiples of four and the mantissa runs to four integer digits.
        Render("#,##0.0E+0", 12200000).Segments.ShouldBe([new OutText("1,220.0E+4")]);

        // Grouping enabled and no separator emitted, which is the half that says the positions come
        // from step 7 rather than from the comma's own site: `i` is 5 here, so the mantissa is three
        // digits and no boundary falls inside it.
        Render("##,##0.0E+0", 12200000).Segments.ShouldBe([new OutText("122.0E+5")]);

        // §7 step 8's minus lands inside the grouped field, immediately before the first digit.
        Render("#,##0.0E+0", -12200000).Segments.ShouldBe([new OutText("-1,220.0E+4")]);

        // Both separators are the section culture's, never the ambient one's (§15).
        Render("#,##0.0E+0", 12200000, Culture("de-DE")).Segments
            .ShouldBe([new OutText("1.220,0E+4")]);
    }

    [Fact]
    public void A_non_finite_value_is_a_broken_caller_contract_rather_than_a_rendering()
    {
        // FS-01 §4.3 admits a numeric cell only on a round-trip finite parse (W1019 otherwise), so
        // §8 has no reading for NaN or ±∞ and no rule to fall back on. The guard lives once at the
        // module boundary rather than inside each renderer, which is exactly why this case is worth
        // stating for §8's kind too: `NumberSectionRenderingTests`' copy would still pass if the
        // guard moved into §7's renderer alone.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0.00E+00", CultureSpec.EnUs, date1904: false, Palette);

        Should.Throw<ArgumentOutOfRangeException>(
            () => engine.Format(CellValue.ForNumber(double.NaN), compiled));
        Should.Throw<ArgumentOutOfRangeException>(
            () => engine.Format(CellValue.ForNumber(double.NegativeInfinity), compiled));
    }

    [Fact]
    public void A_text_section_between_the_numeric_ones_does_not_move_which_section_a_negative_takes()
    {
        // §8 step 1 reads `v'`, and which section supplies it is §6's answer over the list §3 builds:
        // "text sections are removed from the numeric positional list; numeric selection runs over
        // the remaining sections in order". So the `@` here is not S[1] — the scientific section is,
        // and §6 step 2.2 hands it |v|. The positive row is the discriminator: if the text section
        // were counted, k would be 3 and step 2.3 would send a negative somewhere else entirely.
        //
        // Worth its own case because the dispatch this exercises is the *merged* one — §12's text
        // arm and §8's arrived from different work items — and every other selection case in this
        // file writes a code with no text section in it at all.
        Render("0;@;0.00E+00", -12200000).Segments.ShouldBe([new OutText("1.22E+07")]);
        Render("0;@;0.00E+00", 12200000).Segments.ShouldBe([new OutText("12200000")]);

        // And the section really is being selected rather than the text one silently rendering: a
        // text *value* under the same program takes the `@` section, which is §12's route and not
        // §6's, so the two live side by side.
        new NumberFormatEngine()
            .Format(
                CellValue.ForText("txt"),
                new NumberFormatEngine().Compile("0;@;0.00E+00", CultureSpec.EnUs, date1904: false, Palette))
            .Segments.ShouldBe([new OutText("txt")]);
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
