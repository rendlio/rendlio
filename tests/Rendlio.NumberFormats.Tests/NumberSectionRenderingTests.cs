using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §7's render steps for a plain <see cref="SectionKind.Number"/> section, step by step.
/// </summary>
/// <remarks>
/// <para>The normative assertions are the fixtures — <c>NUM/placeholders</c>,
/// <c>NUM/grouping-scaling</c> and <c>NUM/percent</c> carry §18's rows 7, 8, 9, 13, 14, 15, 16, 24
/// and 47 verbatim through <see cref="ExpectedStringsFixtureTests"/>. This file is the other half:
/// the mechanics of each numbered step in isolation, and the edge cases no §18 row reaches — a
/// placeholder run shorter than the value, a literal wedged between two integer placeholders, a
/// value that rounds away its own sign, a hostile scaling exponent, and a
/// <see cref="CultureSpec"/> a caller built with group sizes §1 does not admit.</para>
/// <para>Every expectation here is read off §7's own text, never off an Excel observation; where the
/// text has two readings the case names the OPEN row that owns it and asserts the shipped one.</para>
/// </remarks>
public sealed class NumberSectionRenderingTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    /// <param name="code">The format code.</param>
    /// <param name="value">The cell value.</param>
    /// <param name="expected">The one coalesced text run §18's canonical form expects.</param>
    [Theory]

    // Step 5: half-away-from-zero at FracPlaceholders, carries propagating into the integer digits.
    [InlineData("0", 2.5, "3")]
    [InlineData("0", -2.5, "-3")]
    [InlineData("0", 3.5, "4")]
    [InlineData("0.0", 9.96, "10.0")]
    [InlineData("0.00", 1234.567, "1234.57")]

    // Step 6: right-to-left assignment, the surplus run at the leftmost placeholder, and the three
    // pad characters.
    [InlineData("00000000", 12345, "00012345")]
    [InlineData("00", 12345, "12345")]
    [InlineData("###", 5, "5")]
    [InlineData("???", 5, "  5")]
    [InlineData("#.##", 0.5, ".5")]
    [InlineData("0.##", 0.5, "0.5")]
    [InlineData("?.##", 0.5, " .5")]

    // Step 7: the separator falls over the full digit run, surplus digits included.
    [InlineData("#,##0", 1234567, "1,234,567")]
    [InlineData("#,##0", 5, "5")]
    [InlineData("#,##0", 999, "999")]
    [InlineData("#,##0", 1000, "1,000")]

    // Step 8: after the leading literals, before the first integer digit — a forced zero included.
    [InlineData("\"x\"0.0", -5, "x-5.0")]
    [InlineData("000.00", -5, "-005.00")]
    [InlineData("#.##", -0.5, "-.5")]
    [InlineData("#,##0", -1234567, "-1,234,567")]

    // Step 9: `0` forces, `?` pads, `#` drops the insignificant zeros beyond the rounded digits.
    [InlineData("0.000", 1.5, "1.500")]
    [InlineData("0.0##", 1.5, "1.5")]
    [InlineData("0.0??", 1.5, "1.5  ")]
    [InlineData("0.0##", 1.05, "1.05")]
    [InlineData("0.00", 0, "0.00")]

    // Step 10: literals, and the `%` that emits where it sits.
    [InlineData("0\" units\"", 255, "255 units")]
    [InlineData("(0.00)", 1.5, "(1.50)")]
    public void A_numeric_section_renders_what_the_step_states(string code, double value, string expected) =>
        Render(code, value).Segments.ShouldBe([new OutText(expected)]);

    [Fact]
    public void The_surplus_run_lands_at_the_leftmost_placeholder_and_a_literal_between_them_holds_its_place()
    {
        // Step 6's two halves at once: 12345 through `0"|"0` puts one digit at the rightmost
        // placeholder and all four remaining high-order digits at the leftmost, as one run. A
        // left-to-right assignment renders `1|2`, and a surplus run appended after the last
        // placeholder renders `1|2345` — the literal is what tells the three apart.
        Render("0\"|\"0", 12345).Segments.ShouldBe([new OutText("1234|5")]);
    }

    [Fact]
    public void Trailing_commas_and_percents_compose_into_one_exact_power_of_ten_shift()
    {
        // Steps 2 and 3 on the decimal triple, not on the double (§7's preamble). `#,##0,,` is the
        // spelling §4 calls out: grouping AND ÷10⁶ in one code.
        Render("#,##0,", 1234567).Segments.ShouldBe([new OutText("1,235")]);
        Render("0.0,,", 12345678).Segments.ShouldBe([new OutText("12.3")]);
        Render("#,##0,,", 1234567890123).Segments.ShouldBe([new OutText("1,234,568")]);
        Render("0%", 0.5).Segments.ShouldBe([new OutText("50%")]);
        Render("0.0%", 0.123).Segments.ShouldBe([new OutText("12.3%")]);

        // Each `%` scales once and prints once, wherever it sits; a quoted one does neither.
        Render("0%%", 0.005).Segments.ShouldBe([new OutText("50%%")]);
        Render("%0.0", 0.123).Segments.ShouldBe([new OutText("%12.3")]);
        Render("0.0\"%\"", 0.123).Segments.ShouldBe([new OutText("0.1%")]);

        // A comma and a percent in the same code compose: ÷10³ then ×10² is ÷10.
        Render("0.0,%", 12345).Segments.ShouldBe([new OutText("1234.5%")]);
    }

    [Fact]
    public void The_culture_group_sizes_decide_where_the_separators_fall()
    {
        // §1 publishes hi-IN's [3,2] and en-US's [3]; §7 step 7 counts them from the right. Same
        // code, same value, two cultures — so the difference is the snapshot row and nothing else.
        Render("#,##0", 12345678).Segments.ShouldBe([new OutText("12,345,678")]);
        Render("#,##0", 12345678, Culture("hi-IN")).Segments.ShouldBe([new OutText("1,23,45,678")]);

        // A forced zero is one of "the emitted integer digits" step 7 counts; a `?` pad is a space
        // and is not, so no separator lands in the blank run.
        Render("0,000", 5).Segments.ShouldBe([new OutText("0,005")]);
        Render("??,??0", 5).Segments.ShouldBe([new OutText("    5")]);

        // The separator is the culture's, not a comma: de-DE writes a dot.
        Render("#,##0", 1234567, Culture("de-DE")).Segments.ShouldBe([new OutText("1.234.567")]);
    }

    [Fact]
    public void The_decimal_point_is_the_section_cultures_separator()
    {
        // §4: the `.` token emits DecimalSep. de-DE's is a comma, and its group separator a dot, so
        // both halves of `#,##0.00` move together.
        Render("#,##0.00", 1234.5, Culture("de-DE")).Segments.ShouldBe([new OutText("1.234,50")]);
    }

    [Fact]
    public void A_fill_and_a_skip_break_the_run_and_keep_their_positions()
    {
        // §7 step 10 with §17: layout resolves both by width, so they cannot join a glyph run.
        Render("*-0.0_)", 1.5).Segments.ShouldBe(
        [
            new OutFill('-'),
            new OutText("1.5"),
            new OutSkip(')'),
        ]);

        // §4 keeps one fill per section and the scanner drops the rest (W2108), so the second `*`
        // reaches no renderer — the code still renders, which is what the W2108 row promises.
        FormatResult second = Render("*x0*y", 1234.5);

        second.Segments.ShouldBe([new OutFill('x'), new OutText("1235")]);
        second.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void A_number_section_reports_nothing_and_stays_a_hash_eligible_Number()
    {
        // §7 has no W21xx row of its own: a faithful rendering emits no diagnostic at all (§1).
        FormatResult result = Render("#,##0.00", 1234.567);

        result.Diagnostics.ShouldBeEmpty();
        result.Class.ShouldBe(ValueClass.Number);
        result.NumericHashEligible.ShouldBeTrue();
        result.ColorOverride.ShouldBeNull();

        // §14 still applies: the selected section's colour rides out on the result.
        Render("[Red]0.0", 1.5).ColorOverride.ShouldBe(0xFF0000FFu);
    }

    [Fact]
    public void A_value_that_rounds_to_zero_loses_its_sign_with_it()
    {
        // OPEN-17. Step 8 asks whether "the value being rendered" is negative, and steps 6, 7 and 9
        // all render the value step 5 rounded — so −0.4 under `0` is `0`, not `-0`. The other
        // reading, the cell value's sign, would print `-0` and `-0.0`; which one Excel prints is
        // what OPEN-17 measures.
        Render("0", -0.4).Segments.ShouldBe([new OutText("0")]);
        Render("0.0", -0.04).Segments.ShouldBe([new OutText("0.0")]);
        Render("0.00", -0.004).Segments.ShouldBe([new OutText("0.00")]);

        // The boundary the rounding itself decides: half away from zero keeps the sign.
        Render("0", -0.5).Segments.ShouldBe([new OutText("-1")]);
    }

    [Fact]
    public void A_pad_left_of_the_first_digit_does_not_take_the_minus()
    {
        // OPEN-16. Step 8's parenthetical — "first integer digit, or the decimal point when no
        // integer digit" — is the reading that ships, so the pads stay left of the sign. Its main
        // clause, "the first character of the numeric core", would put the sign left of the pads;
        // the two coincide for every `0` and `#` spelling, §18 row 47 included.
        Render("??0.0", -5).Segments.ShouldBe([new OutText("  -5.0")]);
        Render("??.??", -0.5).Segments.ShouldBe([new OutText("  -.5 ")]);
    }

    [Fact]
    public void A_section_with_no_integer_placeholder_still_shows_the_integer_digits()
    {
        // OPEN-18. Step 6 emits the surplus digits "at the leftmost integer placeholder" and `.00`
        // has none. Dropping them renders 1234.5 as `.50` — a fidelity loss with no W21xx code to
        // report it, which FS-00 §3 forbids — so they are emitted where the numeric core begins.
        Render(".00", 1234.5).Segments.ShouldBe([new OutText("1234.50")]);
        Render(".00", 0.5).Segments.ShouldBe([new OutText(".50")]);
        Render(".00", -1234.5).Segments.ShouldBe([new OutText("-1234.50")]);
        Render(".0%", 0.123).Segments.ShouldBe([new OutText("12.3%")]);
    }

    [Fact]
    public void An_empty_integer_field_puts_the_minus_before_the_decimal_point()
    {
        // Step 8's second branch, reached three ways: no placeholder has a digit (`#`), every one of
        // them pads a space (`?`), and there is no placeholder at all (OPEN-18's shape).
        Render("#.00", -0.5).Segments.ShouldBe([new OutText("-.50")]);
        Render("?.00", -0.5).Segments.ShouldBe([new OutText(" -.50")]);
        Render(".00", -0.5).Segments.ShouldBe([new OutText("-.50")]);
    }

    [Fact]
    public void The_arithmetic_is_exact_at_the_15_digit_edge_and_under_a_hostile_exponent()
    {
        // decimal15 rounds half-away at the 15th significant digit and every later step is a decimal
        // shift, so a 16-digit value renders its 15-digit rounding rather than a binary artefact.
        Render("0", 123456789012345.0).Segments.ShouldBe([new OutText("123456789012345")]);

        // A code may carry up to 255 units of scaling, so the shift can leave the double range in
        // both directions. Neither end may wrap, throw, or lose a digit: 1e300 ÷ 10¹²⁰ is exactly
        // 1e180, and 1e-300 × 10⁸⁰ is below half the last place `0.0` can show.
        Render("0.0" + new string(',', 40), 1e300).Segments
            .ShouldBe([new OutText("1" + new string('0', 180) + ".0")]);
        Render("0.0" + new string('%', 40), 1e-300).Segments
            .ShouldBe([new OutText("0.0" + new string('%', 40))]);
    }

    [Fact]
    public void Group_sizes_a_caller_invented_stop_grouping_instead_of_hanging()
    {
        // §1 declares GroupSizes as widths with the last repeating, so each is ≥ 1 and the list is
        // non-empty — CultureDataTests pins that for all 26 snapshot rows. CultureSpec is public,
        // though, and a width of 0 repeated forever is a hang rather than a rendering.
        Render("#,##0", 1234567, Sizes([])).Segments.ShouldBe([new OutText("1234567")]);
        Render("#,##0", 1234567, Sizes([0])).Segments.ShouldBe([new OutText("1234567")]);
        Render("#,##0", 1234567, Sizes([3, 0])).Segments.ShouldBe([new OutText("1234,567")]);
    }

    [Fact]
    public void A_non_finite_value_is_a_broken_caller_contract_rather_than_a_rendering()
    {
        // FS-01 §4.3 admits a numeric cell only on a round-trip finite parse (W1019 otherwise), so
        // §7 has no reading for NaN and no rule to fall back on. Failing at the call is the honest
        // answer; rendering 0 would be a wrong number nothing reported.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0.00", CultureSpec.EnUs, date1904: false, Palette);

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

    /// <summary>en-US with the group sizes a caller supplied instead of the snapshot's.</summary>
    private static CultureSpec Sizes(int[] groupSizes) => CultureSpec.EnUs with { GroupSizes = groupSizes };
}
