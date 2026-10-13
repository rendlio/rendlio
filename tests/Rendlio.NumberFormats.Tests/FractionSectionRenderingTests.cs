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

    // …and the third site is the only one step 6's improper mode has, because that mode is defined
    // by there being no integer digit placeholder at all. The rows above reach it through a `#` that
    // shows nothing; these reach it through a section that has no integer field to begin with, which
    // is a different way into the same clause and the one no §18 row and no row above covers. The
    // pad row is OPEN-16's shipped placement — the minus after the numerator's `?` pads, before its
    // first digit, exactly as `??0.0E+0` on −12200000 places it — and `?/2` on −0.8 is OPEN-23's
    // no-carry reading wearing a sign: `num = den` and the value stays in the fraction.
    [InlineData("?/?", -3.5, "-7/2")]
    [InlineData("??/??", -3.5, " -7/2 ")]
    [InlineData("0/0", -3.5, "-7/2")]
    [InlineData("?/2", -0.8, "-2/2")]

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
        // OPEN-23. Steps 2 and 3.5 write `i += 1`, and step 6's mode has no integer placeholder for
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

        // OPEN-24 is what these two spell: the run shifts by the minimum that covers the rightmost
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

        // And the skip inside the area, which the row above's `_)` does not reach — it sits right of
        // the denominator and so is outside it. An `_` is already an OutSkip of the character it
        // measures (§17), so blanking it is the identity: one skip of `x`, not a skip of `_` and not
        // a dropped token. Both spellings, because the area's left edge is the last integer
        // placeholder rather than the literal after it: `0_x ?/?` puts the skip immediately inside.
        Render("0 _x?/?", 5).Segments.ShouldBe(
        [
            new OutText("5"),
            new OutSkip(' '),
            new OutSkip('x'),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
        ]);
        Render("0_x ?/?", 5).Segments.ShouldBe(
        [
            new OutText("5"),
            new OutSkip('x'),
            new OutSkip(' '),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
        ]);
    }

    [Fact]
    public void A_blanked_percent_still_scales_the_value_it_no_longer_draws()
    {
        // A `%` is two things at once and only one of them is inside step 4's area: §4 scales the
        // value once per `%` — §7 step 1, which §9 step 1 inherits by working on `v'` — and §7 step
        // 10 draws the glyph. So the scaling stands and the glyph is reserved. 0.05 under `0 %?/?`
        // is a `v'` of 5, whose fraction part is zero, so the cell is a `5` and five reserved
        // characters. Were the blanking to swallow the scaling too the integer part would read `0`,
        // and were the `%` outside the area it would draw — the two ways this can go wrong differ
        // from each other and from the right answer in different segments.
        Render("0 %?/?", 0.05).Segments.ShouldBe(
        [
            new OutText("5"),
            new OutSkip(' '),
            new OutSkip('%'),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
        ]);

        // The control, so the row above is about the blanking rather than about the scaling: the
        // same code on a value whose fraction part survives step 3 draws every one of them.
        Render("0 %?/?", 0.025).Segments.ShouldBe([new OutText("2 %1/2")]);

        // The right edge, which is what makes the `%` above a member of the area rather than merely
        // adjacent to it: the same token one place further right is outside, so it draws while the
        // fraction beside it is reserved. Which characters the area covers is a reading §9 step 4's
        // list ("numerator, `/`, denominator, surrounding `?`") does not spell out — §18 row 23 is
        // what fixes it, by blanking the literal space its list does not name either — so these two
        // rows pin the shipped span rather than a rule the step states.
        Render("0 ?/?%", 5).Segments.ShouldBe(
        [
            new OutText("500"),
            new OutSkip(' '),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
            new OutText("%"),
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

    [Fact]
    public void The_integer_part_is_grouped_by_the_section_culture()
    {
        // §9's integer part is §7 step 6's field, so step 7's grouping reaches it — and the
        // separator is the section culture's, never the ambient one's (§15). Nothing groups the
        // numerator or the denominator: step 7 counts "the emitted integer digits", and neither of
        // those two is one.
        Render("#,##0 ?/?", 1234.5).Segments.ShouldBe([new OutText("1,234 1/2")]);
        Render("#,##0 ?/?", 1234.5, Culture("de-DE")).Segments.ShouldBe([new OutText("1.234 1/2")]);

        // The control, so the rows above are about the comma and not about the width: the same value
        // under a code with no grouping comma emits its integer digits unbroken.
        Render("# ??/??", 1234.5).Segments.ShouldBe([new OutText("1234  1/2 ")]);
    }

    [Fact]
    public void The_sign_lands_at_the_decimal_point_when_the_section_writes_one()
    {
        // §7 step 8's parenthetical names two sites and §9 step 1 adds a third; this is the
        // parenthetical's *second* one — "the decimal point when no integer digit" — which a
        // fraction can reach, because a section may write a point and still show no integer digit.
        // The minus then precedes the point rather than the numerator, so step 1's third site is the
        // fallback for the shape that has neither and not a blanket rule for §9.
        Render("#. ?/?", -0.5).Segments.ShouldBe([new OutText("-. 1/2")]);
        Render(".?/?", -0.5).Segments.ShouldBe([new OutText("-.1/2")]);

        // The positive controls, so the two rows above are about the sign and not about the point.
        Render("#. ?/?", 0.5).Segments.ShouldBe([new OutText(". 1/2")]);
        Render(".?/?", 0.5).Segments.ShouldBe([new OutText(".1/2")]);

        // And the parenthetical's first site for contrast: a `0` pad IS an emitted integer digit, so
        // the minus precedes it and the point is untouched.
        Render("0. ?/?", -0.5).Segments.ShouldBe([new OutText("-0. 1/2")]);
    }

    [Fact]
    public void An_integer_placeholder_right_of_the_decimal_point_is_rejected_rather_than_misplaced()
    {
        // The point the test above writes is legal because no *integer* placeholder stands right of
        // it. One that does is a different shape: §9's six steps have no decimal point, and the
        // compiler splits a section's zones on the point only when it has no slash, so such a
        // placeholder still counts into `IntPlaceholders` and §7 step 6's right-to-left assignment
        // fills it — putting the integer digits on the wrong side of the separator. 2.5 under
        // `0.0 ?/?` would render `0.2 1/2` and 1234.5 under `#,##0.00 ?/?` would render
        // `1,2.34 1/2`: a different number with no W21xx code to report it, which FS-00 §3 forbids.
        // §5 step 6's W2101 → General is the documented fallback, so the value survives; OPEN-15
        // owns the probe for what Excel accepts here.
        Render("0.0 ?/?", 2.5).Segments.ShouldBe([new OutText("2.5")]);
        Render("#,##0.00 ?/?", 1234.5).Segments.ShouldBe([new OutText("1234.5")]);
        Render("0.0 ?/?", -2.5).Segments.ShouldBe([new OutText("-2.5")]);

        // The rejected shape *moves* a digit between slots; a point that only sits between two
        // fields does not, so it keeps compiling wherever the code wrote it. `?.?/?` puts every
        // digit in its own slot and the separator between the integer part and the numerator, and a
        // point inside the denominator field leaves step 5's pad and digit where step 5 put them and
        // draws the separator between them. Both are stated in OPEN-15's row, so both are pinned
        // here: the row is falsifiable, and a later change to either string has to say so.
        Render("?.?/?", 2.5).Segments.ShouldBe([new OutText("2.1/2")]);
        Render("# ?/?.0", 0.5).Segments.ShouldBe([new OutText(" 1/ .2")]);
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

    [Fact]
    public void The_point_a_fraction_section_may_keep_is_the_section_cultures_separator()
    {
        // The two legal points above are drawn characters, so they are §15's question rather than
        // §9's: the separator is the *section's* culture's, never the ambient one's, exactly as
        // `The_decimal_point_is_the_section_cultures_separator` states for §8. Both sites — step 8's
        // second sign site and the point between the integer part and the numerator — and the
        // denominator's, which is a third place a `.` can survive in a fraction section.
        Render("?.?/?", 2.5, Culture("de-DE")).Segments.ShouldBe([new OutText("2,1/2")]);
        Render("#. ?/?", -0.5, Culture("de-DE")).Segments.ShouldBe([new OutText("-, 1/2")]);
        Render("# ?/?.0", 0.5, Culture("de-DE")).Segments.ShouldBe([new OutText(" 1/ ,2")]);

        // And step 4's blanking reserves the separator the same way it reserves every other
        // character of the area — one skip carrying the culture's own character, so the blanked
        // column is as wide as the drawn one in either culture. That the point between the integer
        // part and the numerator is inside the blanked area at all is a detail §9 step 4's list
        // ("numerator, `/`, denominator, surrounding `?`") does not name, so it belongs to OPEN-15's
        // point-in-a-fraction row with the two strings above; it is pinned here to keep the row
        // falsifiable, and the width it keeps is what step 4 asks the blanking for.
        Render("?.?/?", 2.04).Segments
            .ShouldBe([new OutText("2"), new OutSkip('.'), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);
        Render("?.?/?", 2.04, Culture("de-DE")).Segments
            .ShouldBe([new OutText("2"), new OutSkip(','), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);
    }

    [Fact]
    public void A_multi_character_fixed_denominator_reserves_every_character_it_would_have_drawn()
    {
        // Step 4 replaces the area with "OutSkip segments of the corresponding characters", and a
        // literal denominator is as many characters as the code wrote — two for `16`. §18 row 23's
        // denominator is a single placeholder, so nothing there tells one skip from two.
        Render("# ?/16", 5).Segments.ShouldBe(
        [
            new OutText("5"),
            new OutSkip(' '),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('1'),
            new OutSkip('6'),
        ]);

        // Improper mode reaches the same area, and with no integer placeholder in front of it the
        // cell is nothing but reserved width: step 2 rounds 0.02 × 16 = 0.32 to a numerator of 0.
        Render("?/16", 0.02).Segments.ShouldBe(
            [new OutSkip('?'), new OutSkip('/'), new OutSkip('1'), new OutSkip('6')]);
    }

    [Fact]
    public void A_value_the_denominator_budget_cannot_reach_still_renders_as_step_4_says()
    {
        // Step 4 is stated over the numerator rather than over the value, and the two part company
        // below the budget: 0.04's best approximation under `Dmax = 9` is 0/1 — |0 − 0.04| = 0.04
        // beats |1/9 − 0.04| ≈ 0.071 — so the numerator is zero and a `?` fraction blanks even
        // though the value is not. The whole cell is then reserved width, which is the consequence
        // worth pinning: it reads like a dropped value and is what §9 step 4 states.
        Render("# ?/?", 0.04).Segments.ShouldBe(
            [new OutSkip(' '), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);
        Render("# ??/??", 0.005).Segments.ShouldBe(
        [
            new OutSkip(' '),
            new OutSkip('?'),
            new OutSkip('?'),
            new OutSkip('/'),
            new OutSkip('?'),
            new OutSkip('?'),
        ]);

        // A `0` placeholder forces the same numerator to print, which is step 4's other half.
        Render("# 0/0", 0.04).Segments.ShouldBe([new OutText(" 0/1")]);

        // And step 4's parenthetical — "including `f` = 0" — over the value zero itself, which no
        // other case here reaches: §18 rows 23 and 49 both carry 5.
        Render("# 0/0", 0).Segments.ShouldBe([new OutText(" 0/1")]);
        Render("# ?/?", 0).Segments.ShouldBe(
            [new OutSkip(' '), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);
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

    [Fact]
    public void A_text_section_between_the_numeric_ones_does_not_move_which_section_a_negative_takes()
    {
        // §9 step 1 reads `v'` from §6, over the list §3 builds: "text sections are removed from the
        // numeric positional list; numeric selection runs over the remaining sections in order". The
        // `@` is therefore not S[1] — the fraction section is — and §6 step 2.2 hands it |v|, which
        // is why the minus is gone and §18 row 20's string comes back out. The positive row is the
        // discriminator: were the text section counted, k would be 3 and step 2.3 would route a
        // negative elsewhere.
        //
        // Worth its own case because the dispatch this exercises is the *merged* one — §12's text
        // arm and §9's arrived from different work items — and every other selection case in this
        // file writes a code with no text section in it.
        Render("0;@;# ?/?", -2.5).Segments.ShouldBe([new OutText("2 1/2")]);
        Render("0;@;# ?/?", 2.5).Segments.ShouldBe([new OutText("3")]);

        // Blanking survives the same route, segment for segment: |v| is a whole number, so step 4
        // zeroes the numerator and the whole fraction area becomes skips (§18 row 23's shape).
        Render("0;@;# ?/?", -5).Segments.ShouldBe(
            [new OutText("5"), new OutSkip(' '), new OutSkip('?'), new OutSkip('/'), new OutSkip('?')]);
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
