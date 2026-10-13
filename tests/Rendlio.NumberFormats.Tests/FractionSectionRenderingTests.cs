using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §9's render steps for a <see cref="SectionKind.Fraction"/> section, step by step.
/// </summary>
/// <remarks>
/// <para>The normative assertions are the fixture — <c>NUM/fractions</c> carries §18's rows 19–23
/// and 49 verbatim through <see cref="ExpectedStringsFixtureTests"/>. This file is the other half:
/// each numbered step in isolation, and the cases no §18 row reaches — the convergent winning where
/// π's semiconvergent won, the exact equidistant tie OPEN-2 owns, both carries, the padding rules,
/// and the blanked area under a fill.</para>
/// <para>Every expectation here is read off §9's own text, never off an Excel observation; where the
/// text has two readings the case names the OPEN row that owns it and asserts the shipped one.</para>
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
    [InlineData("# ??/??", 3.14159, "3 14/99")]
    [InlineData("# ???/???", 3.14159, "3  16/113")]
    [InlineData("# ?/?", 0.9, " 8/9")]
    [InlineData("# ??/??", 0.9, "  9/10")]
    [InlineData("# ?/?", 1.0 / 3.0, " 1/3")]

    // Step 5's padding: numerator `?` on the left, denominator `?` on the right.
    [InlineData("# ??/??", 0.5, "  1/2 ")]
    [InlineData("# ???/???", 0.5, "   1/2  ")]
    [InlineData("# ##/##", 0.5, " 1/2")]

    // Step 6's improper mode: `a` itself, and a numerator past its budget emitted in full.
    [InlineData("?/?", 3.5, "7/2")]
    [InlineData("?/?", 12.5, "25/2")]
    [InlineData("??/??", 3.5, " 7/2 ")]

    // §7 step 8's sign, at each of the three sites a fraction has. The third — no integer digit and
    // no decimal point, so the step's parenthetical names no site at all — is the one OPEN-16
    // measures; step 1 ships its main clause, the numerator's first digit.
    [InlineData("# ?/?", -2.5, "-2 1/2")]
    [InlineData("# ?/?", -0.5, " -1/2")]
    [InlineData("0 ?/?", -0.5, "-0 1/2")]

    // §7 steps 1–4's scaling reaches §9 too: `v'` is the scaled value.
    [InlineData("# ?/?%", 0.005, " 1/2%")]
    [InlineData("0 ?/?,", 2500, "2 1/2")]
    public void A_fraction_section_renders_what_the_step_states(string code, double value, string expected) =>
        Render(code, value).Segments.ShouldBe([new OutText(expected)]);

    [Fact]
    public void The_semiconvergent_wins_only_when_it_is_closer_than_the_last_convergent()
    {
        // §18 row 21 is the half where it wins: the convergents of 0.14159 are 0/1, 1/7 and 15/106,
        // and 106 is past Dmax = 99 — so step 3.3 takes j = floor((99 − 1) / 7) = 14 and the
        // candidate 14/99 beats 1/7 by an order of magnitude. An implementation that stops at the
        // last convergent renders `3 1/7`.
        Render("# ??/??", 3.14159).Segments.ShouldBe([new OutText("3 14/99")]);

        // Widening the budget by one digit flips it: with Dmax = 999 the convergent 16/113 is inside
        // the budget and beats its own semiconvergent 127/897, so step 3.4 keeps the convergent.
        // Always preferring the semiconvergent renders `3 127/897`.
        Render("# ???/???", 3.14159).Segments.ShouldBe([new OutText("3  16/113")]);
    }

    [Fact]
    public void An_exact_equidistant_tie_takes_the_smaller_denominator()
    {
        // OPEN-2. 0.3875 is exactly halfway between the convergent 2/5 and the semiconvergent 3/8
        // under Dmax = 9 — (0.4 + 0.375) / 2 — so step 3.4's distances are equal and its tie rule
        // decides: the smaller denominator, 5. 0.6125 is the mirror, between 3/5 and 5/8.
        Render("# ?/?", 0.3875).Segments.ShouldBe([new OutText(" 2/5")]);
        Render("# ?/?", 0.6125).Segments.ShouldBe([new OutText(" 3/5")]);

        // These two values are also what pins the arithmetic to BigInteger: an exact tie is only an
        // exact tie when the distances are compared exactly. Neither 0.3875 nor 2/5 is representable
        // in binary, so a double comparison decides this pair by its own rounding error rather than
        // by step 3.4.
    }

    [Fact]
    public void Both_carries_move_the_value_into_the_integer_part()
    {
        // Step 3.5: the best approximation of 0.95 under Dmax = 9 is 1/1 — |1 − 0.95| = 0.05 beats
        // |8/9 − 0.95| ≈ 0.061 — so the numerator becomes 0 and the integer part becomes 1.
        Render("# ?/?", 0.95).Segments.ShouldBe(
            [new OutText("1"), new OutSkip(' '), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);
        Render("# 0/0", 0.95).Segments.ShouldBe([new OutText("1 0/1")]);

        // Step 2's carry, which is the same shape against a literal denominator: 0.8 × 2 rounds to
        // 2, which is the denominator.
        Render("# 0/2", 2.8).Segments.ShouldBe([new OutText("3 0/2")]);
        Render("# ?/2", 2.8).Segments.ShouldBe(
            [new OutText("3"), new OutSkip(' '), new OutSkip('?'), new OutSkip('/'), new OutSkip('2')]);
    }

    [Fact]
    public void Improper_mode_keeps_the_whole_value_in_the_fraction_rather_than_carrying()
    {
        // OPEN-19. Steps 2 and 3.5 write `i += 1`, and step 6's mode has no integer placeholder for
        // `i` to reach — so running the carry there would print `0/2` for 0.8 and nothing at all for
        // 1.0. The carry does not run, and the fraction keeps the value.
        Render("?/2", 0.8).Segments.ShouldBe([new OutText("2/2")]);
        Render("?/?", 1.0).Segments.ShouldBe([new OutText("1/1")]);

        // The controls: the same values under the same denominators WITH an integer placeholder,
        // where the carry has a site and does run.
        Render("# 0/2", 0.8).Segments.ShouldBe([new OutText("1 0/2")]);
        Render("# 0/0", 1.0).Segments.ShouldBe([new OutText("1 0/1")]);
    }

    [Fact]
    public void A_zero_numerator_blanks_the_whole_fraction_area_unless_a_zero_placeholder_forces_it()
    {
        // Step 4 and §18 row 23. The area runs from just after the integer placeholders through the
        // end of the denominator, which is why the leading skip is the literal space.
        Render("# ?/?", 5).Segments.ShouldBe(
            [new OutText("5"), new OutSkip(' '), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);

        // With no integer digit to show either, the cell is nothing but reserved width.
        Render("# ?/?", 0.02).Segments.ShouldBe(
            [new OutSkip(' '), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);

        // Step 4 names `?` and `0`. A `#`-spelled fraction is simply not forced, so it takes the
        // same blanking, over the characters the code wrote.
        Render("# #/#", 5).Segments.ShouldBe(
            [new OutText("5"), new OutSkip(' '), new OutSkip('#'), new OutSkip('/'), new OutSkip('#')]);

        // A `0` anywhere in the fraction group forces it — the numerator alone is enough.
        Render("# 0/0", 5).Segments.ShouldBe([new OutText("5 0/1")]);
        Render("# 0/2", 5).Segments.ShouldBe([new OutText("5 0/2")]);
        // The flag §5 step 5 compiles is one per fraction group, so a `0` in the DENOMINATOR
        // forces the fraction too — and the numerator then pads per its own character, which for
        // `?` is step 5's space rather than a zero the code never wrote.
        Render("# ?/0", 5).Segments.ShouldBe([new OutText("5  /1")]);
    }

    [Fact]
    public void A_zero_denominator_placeholder_pads_on_the_left_so_the_number_survives()
    {
        // Step 5 states the side for `?` only. A `0` is a digit rather than a blank, so padding one
        // after the digits would print 1/2 as `1/20` — a wrong value with no W21xx code to report
        // it, which FS-00 §3 forbids. The forced zeros lead the digits instead.
        Render("# 00/00", 0.5).Segments.ShouldBe([new OutText(" 01/02")]);
        Render("# ?/00", 0.5).Segments.ShouldBe([new OutText(" 1/02")]);

        // The discriminating shapes, and the reason the rule is "cover the rightmost `0`" rather
        // than "pad to how many `0`s there are": with `?0` the field has one forced zero and one
        // digit, so a count-based pad shifts nothing and the trailing `0` pads — printing a
        // denominator of 20. These rows fail on that reading and pass on this one.
        Render("# ?/?0", 0.5).Segments.ShouldBe([new OutText(" 1/ 2")]);
        Render("# #/#0", 0.5).Segments.ShouldBe([new OutText(" 1/2")]);

        // The `0` need not be adjacent to the run — a literal between them changes nothing, and
        // improper mode reaches the same field.
        Render("?/? 0", 0.5).Segments.ShouldBe([new OutText("1/  2")]);

        // OPEN-20 is what these two spell: the run shifts by the minimum that covers the rightmost
        // `0`, and every placeholder it does not reach pads per its own character — `?` a space,
        // `#` nothing. Right-aligning the whole field whenever it holds a `0` would print `1/02`
        // for both of the rows above and would move this one too; it keeps the value as well, which
        // is why the choice is an open decision rather than a bug.
        Render("# ?/0?", 0.5).Segments.ShouldBe([new OutText(" 1/2 ")]);

        // Neither of these reaches the surplus branch — `Approximate` caps the denominator at
        // `Dmax = 10^DenDigits − 1`, so it never has more digits than placeholders. What they pin is
        // the numerator's left pad and a denominator that fills its field exactly.
        Render("# ??/?", 3.14159).Segments.ShouldBe([new OutText("3  1/7")]);
        Render("# ?/??", 0.9).Segments.ShouldBe([new OutText(" 9/10")]);
    }

    [Fact]
    public void A_fixed_denominator_is_the_one_the_code_prints_however_many_digits_it_has()
    {
        // Step 2 rounds against `den`, and `den` is the run of digits the section emits as a
        // literal. FractionSpec.FixedDenominator is an int and the tokenizer clamps a run of ten or
        // more digits into it, so reading the compiled value would round 0.5 against 2147483647
        // and print `1073741824/1234567890` — a numerator that does not belong to the denominator
        // beside it. The literal is what the arithmetic uses.
        Render("# ?/1234567890", 0.5).Segments.ShouldBe([new OutText(" 617283945/1234567890")]);

        // The control, one digit shorter, where the compiled int holds the value exactly — and the
        // odd denominator puts step 2's half-away rounding on the boundary as well.
        Render("# ?/123456789", 0.5).Segments.ShouldBe([new OutText(" 61728395/123456789")]);
    }

    [Fact]
    public void The_blanked_area_reserves_one_skip_per_character_it_would_have_drawn()
    {
        // Step 4 replaces the area with "OutSkip segments of the corresponding characters", so a
        // two-character literal inside it reserves two — the column keeps the width the fraction
        // would have taken (§17).
        Render("# \"ab\"?/?", 5).Segments.ShouldBe(
        [
            new OutText("5"),
            new OutSkip(' '),
            new OutSkip('a'),
            new OutSkip('b'),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
        ]);

        // Anything left of the integer placeholders is outside the area and draws as usual.
        Render("\"x\"# ?/?", 5).Segments.ShouldBe(
        [
            new OutText("x5"),
            new OutSkip(' '),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
        ]);
    }

    [Fact]
    public void A_fraction_with_no_numerator_placeholder_still_shows_the_numerator()
    {
        // OPEN-18's shape inside a fraction: §4's grammar admits `0 /?`, whose numerator run does
        // not touch the slash, so the numerator has no placeholder to land on. Dropping the digits
        // would be a wrong value nothing reported, so they are emitted where the numerator would
        // have been — immediately before the `/`.
        Render("0 /?", 2.5).Segments.ShouldBe([new OutText("2 1/2")]);
        Render("0 /?", 5).Segments.ShouldBe(
            [new OutText("5"), new OutSkip(' '), new OutSkip('/'), new OutSkip('?')]);
    }

    [Fact]
    public void A_value_that_renders_a_zero_loses_its_sign_with_it()
    {
        // OPEN-17's shipped reading, which §9 inherits: the sign belongs to the value being
        // rendered, and a forced fraction whose integer part and numerator are both zero renders a
        // zero — exactly as `0.0` on −0.04 renders `0.0`.
        Render("# 0/0", -0.02).Segments.ShouldBe([new OutText(" 0/1")]);
        Render("0 0/0", -0.02).Segments.ShouldBe([new OutText("0 0/1")]);

        // Blanked, there is not even a character for a sign to precede.
        Render("# ?/?", -0.02).Segments.ShouldBe(
            [new OutSkip(' '), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);
    }

    [Fact]
    public void The_rational_work_is_exact_at_the_15_digit_edge_and_under_a_hostile_scaling()
    {
        // decimal15 rounds at the 15th significant digit and §9 works on that value, so a repeating
        // decimal enters the loop as the exact rational of its 15 digits — and step 3 then finds
        // the convergent 1/3 rather than the six-digit 333333/999999 the digits spell, because
        // step 3.4 compares by closeness and 1/3 is nine orders of magnitude nearer.
        Render("# ??????/??????", 1.0 / 3.0).Segments.ShouldBe(
            [new OutText(new string(' ', 6) + "1/3" + new string(' ', 5))]);

        // A value far outside the fraction's reach still splits exactly: the integer part is emitted
        // in full and the remainder is zero, so step 4 blanks the fraction.
        Render("# ?/?", 1e20).Segments.ShouldBe(
        [
            new OutText("1" + new string('0', 20)),
            new OutSkip(' '),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
        ]);

        // A code may carry up to 255 units of scaling, so the shift can leave the double range in
        // both directions without wrapping or losing a digit.
        Render("# ?/?" + new string(',', 40), 1e300).Segments.ShouldBe(
        [
            new OutText("1" + new string('0', 180)),
            new OutSkip(' '),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
        ]);
    }

    [Fact]
    public void A_fill_and_a_skip_break_the_run_and_survive_the_blanking()
    {
        // §7 step 10 with §17, which §9 inherits by walking the same token stream.
        Render("*-# ?/?_)", 2.5).Segments.ShouldBe(
        [
            new OutFill('-'),
            new OutText("2 1/2"),
            new OutSkip(')'),
        ]);

        // A fill inside the blanked area stays a fill: layout resolves it by width (§17), and one
        // skip in its place would narrow the run step 4's blanking exists to keep.
        Render("#*-?/?", 5).Segments.ShouldBe(
        [
            new OutText("5"),
            new OutFill('-'),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
        ]);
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

        rendered.ShouldAllBe(entry => entry == "text(3 14/99)");
    }

    private static FormatResult Render(string code, double value)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(
            CellValue.ForNumber(value),
            engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette));
    }
}
