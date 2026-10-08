using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §11's <c>General</c> algorithm, driven through the public surface — a compiled
/// <c>General</c> program and <see cref="INumberFormatEngine.Format"/> — because that is the path
/// numFmtId 0 and §5 step 6's substitute both take.
/// </summary>
/// <remarks>
/// <para><b>What is here and what is in the fixture.</b> <c>NUM/general-11char</c> carries §18 rows
/// 1–6, §11's own example and one value per branch boundary, all asserted through the shared
/// expected-strings driver; those are not repeated here. This file holds the three things a fixture
/// case cannot say: the values §11's numbered steps reach that <b>OPEN-4</b> flags as unmeasured,
/// the structural facts about a <c>General</c> token's <em>position</em> inside a larger section
/// (§4), and the argument contract.</para>
/// <para><b>OPEN-4 and the values below.</b> Every expectation in
/// <see cref="The_numbered_steps_reach_the_values_they_state"/> is what §11's numbered algorithm
/// computes, which under CONTRIBUTING.md's "the FS text IS the requirement" is what this child ships. It
/// is <em>not</em> a claim about what Excel prints at these magnitudes: OPEN-4 asks exactly that —
/// "behaviour at <c>99999999999.5</c> and similar boundary values" — and <b>RE-34</b> owns the
/// oracle probe (<c>NUM/general-edge</c>). If the probe finds Excel elsewhere, §11 moves and these
/// rows move with it.</para>
/// </remarks>
public sealed class GeneralAlgorithmTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    /// <param name="value">The cell value.</param>
    /// <param name="expected">What §11's steps compute for it.</param>
    /// <param name="step">The step the case is about, for the failure message.</param>
    [Theory]
    // Step 4.2's carry overflow, and the only way to reach it: the carry has to cross the eleventh
    // integer digit, which needs a value already filling all eleven. Step 5 then re-derives from
    // the unrounded magnitude, whose own mantissa carries to ten — so one value exercises both.
    [InlineData(99999999999.6, "1E+11", "4.2 → 5.3")]
    // The same carry one decade down, where it stays inside the budget and no branch changes.
    [InlineData(9999999999.96, "10000000000", "4.2")]
    // Step 5.3's recompute is load-bearing exactly here: the carry takes the exponent from 99 to
    // 100, which lengthens the exponent part and shortens the mantissa budget with it.
    [InlineData(9.99999999999e99, "1E+100", "5.3")]
    // Step 5.2's zero-padding, at both widths a finite double can produce.
    [InlineData(1e-300, "1E-300", "5.2")]
    [InlineData(1e308, "1E+308", "5.2")]
    [InlineData(double.Epsilon, "5E-324", "5.2")]
    // Step 5.3's mantissa rounding on the small side, the mirror of §18 row 3.
    [InlineData(1.234567890123e-7, "1.23457E-07", "5.3")]
    // Step 1 answers for −0.0 as well as 0: decimal15 of it is the canonical zero, so there is no
    // sign left for step 6 to re-attach and no "-0" to print.
    [InlineData(-0.0, "0", "1")]
    // Step 6 on the integer branch.
    [InlineData(-1, "-1", "6")]
    public void The_numbered_steps_reach_the_values_they_state(
        double value,
        string expected,
        string step)
    {
        Render("General", CellValue.ForNumber(value)).Segments.ShouldBe(
            [new OutText(expected)],
            customMessage: $"FS-02 §11 step {step}");
    }

    [Fact]
    public void A_General_section_renders_a_Number_that_the_narrow_column_rule_may_hash()
    {
        FormatResult result = Render("General", CellValue.ForNumber(1234.5));

        // §2's biconditional: only a date or elapsed section makes a number class Date.
        result.Class.ShouldBe(ValueClass.Number);

        // §11's closing note relies on this: Rendlio prints the full-width General string and lets
        // §17's rule hash it downstream, rather than shrinking the decimals as Excel does on screen.
        result.NumericHashEligible.ShouldBeTrue();
        result.ColorOverride.ShouldBeNull();
        result.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void The_rejected_code_path_renders_its_substitute_and_reports_only_the_rejection()
    {
        // §5 step 6: the substituted program is a General program, so a rejected code renders the
        // value per §11 — the W2101 is the whole report entry (§1 consequence 1).
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0;0;0;0;0", CultureSpec.EnUs, date1904: false, Palette);

        compiled.Sections[0].Kind.ShouldBe(SectionKind.General);
        compiled.Diagnostics.Count.ShouldBe(1);
        compiled.Diagnostics[0].Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);

        FormatResult result = engine.Format(CellValue.ForNumber(1234.5), compiled);

        result.Segments.ShouldBe([new OutText("1234.5")]);
        result.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void A_General_token_renders_at_its_position_inside_a_larger_section()
    {
        // §4's `General` row: "render the value per §11 at this position", so literals may surround
        // it. The result is one coalesced run, which is §18's canonical segment form.
        Render("\"[\"General\"]\"", CellValue.ForNumber(1234.5))
            .Segments.ShouldBe([new OutText("[1234.5]")]);
    }

    [Fact]
    public void A_fill_or_a_skip_around_a_General_token_still_breaks_the_run()
    {
        // Layout resolves both by width (§17), so neither may be folded into the glyph run.
        Render("*-General_)", CellValue.ForNumber(0.5)).Segments.ShouldBe(
        [
            new OutFill('-'),
            new OutText("0.5"),
            new OutSkip(')'),
        ]);
    }

    [Fact]
    public void Each_General_token_in_a_section_emits_the_value_in_full()
    {
        // The reading §12 rule 2 gives a repeated `@`, applied to the token §4 gives a position to.
        // Nothing in §4 or OPEN-15 makes a second `General` a grammar violation, so it renders.
        CompiledFormat compiled = new NumberFormatEngine()
            .Compile("GeneralGeneral", CultureSpec.EnUs, date1904: false, Palette);

        compiled.Diagnostics.ShouldBeEmpty();
        compiled.Sections[0].Tokens.Length.ShouldBe(2);
        Render("GeneralGeneral", CellValue.ForNumber(12)).Segments.ShouldBe([new OutText("1212")]);
    }

    [Fact]
    public void A_colour_modifier_on_a_General_section_lands_in_the_result()
    {
        // §14: layout writes TextRun.rgba = ColorOverride ?? fontColor, over the whole cell text.
        Render("[Red]General", CellValue.ForNumber(1)).ColorOverride.ShouldBe(0xFF0000FFu);
    }

    [Fact]
    public void The_decimal_point_General_emits_is_the_section_cultures()
    {
        // §11 does not spell the separator, and three other sections do: §15 makes the section
        // culture's DecimalSep the section's, §16 says the section culture localises separators for
        // the built-in codes — numFmtId 0 being `General` itself — and §4's `.` row emits the
        // culture's separator rather than a dot. So General's point localises too.
        var comma = new CultureSpec(
            "en-US",
            ",",
            ".",
            [3],
            CultureSpec.EnUs.MonthNames,
            CultureSpec.EnUs.MonthAbbr,
            CultureSpec.EnUs.DayNames,
            CultureSpec.EnUs.DayAbbr,
            "AM",
            "PM");
        var engine = new NumberFormatEngine();

        engine.Format(
                CellValue.ForNumber(1234.567),
                engine.Compile("General", comma, date1904: false, Palette))
            .Segments.ShouldBe([new OutText("1234,567")]);

        // The scientific branch localises the mantissa's point and nothing else: `E` and the sign
        // are the algorithm's own characters, not the culture's.
        engine.Format(
                CellValue.ForNumber(0.000012345),
                engine.Compile("General", comma, date1904: false, Palette))
            .Segments.ShouldBe([new OutText("1,2345E-05")]);
    }

    /// <param name="value">A value with no decimal expansion.</param>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_non_finite_Number_is_refused_at_the_modules_boundary(double value)
    {
        // FS-01 §4.3 never hands one over — a `<v>` that parses to ±∞ takes its Text(raw) + W1019
        // path — so this is the module's precondition, checked once for every renderer rather than
        // section by section. The section kind does not enter it: the same call on a literal-only
        // program is refused too, because the contract is about the value.
        var engine = new NumberFormatEngine();

        Should.Throw<ArgumentOutOfRangeException>(() => engine.Format(
            CellValue.ForNumber(value),
            engine.Compile("General", CultureSpec.EnUs, date1904: false, Palette)));

        Should.Throw<ArgumentOutOfRangeException>(() => engine.Format(
            CellValue.ForNumber(value),
            engine.Compile("\"n/a\"", CultureSpec.EnUs, date1904: false, Palette)));
    }

    [Fact]
    public void The_eleven_character_budget_is_the_number_the_FS_states()
    {
        // The one number §11 is built on, pinned so a change to it is a deliberate edit here rather
        // than a silent one in the algorithm. Its OPEN-4 citation lives on the constant.
        NumberFormatLimits.GeneralCharacterBudget.ShouldBe(11);
    }

    /// <summary>
    /// The budget as a property over every value this child asserts anywhere, rather than as three
    /// per-branch arithmetics that happen to agree. This is what pins the one place §11's own text
    /// is ambiguous — step 5.3's <c>md</c> counts the mantissa's significant digits, not its
    /// fraction digits, because the other reading spends twelve characters on
    /// <c>1234567890123</c> — and it states the OPEN-4 assumption as an executable line: the minus
    /// sign comes off before the measurement.
    /// </summary>
    [Fact]
    public void No_rendering_spends_more_than_the_budget_on_the_value()
    {
        double[] values =
        [
            .. NumFixtures.General11CharValues,
            99999999999.6,
            9999999999.96,
            9.99999999999e99,
            1e-300,
            1e308,
            double.Epsilon,
            1.234567890123e-7,
            -1.0000000001,
            -0.000123456789,
            -99999999999.6,
        ];

        foreach (double value in values)
        {
            string rendered = Text(Render("General", CellValue.ForNumber(value)));

            // §11's opening sentence: eleven characters for digits plus the decimal point, and the
            // minus sign is not one of them (FS-02 OPEN-4, probe owned by RE-34).
            rendered.TrimStart('-').Length.ShouldBeLessThanOrEqualTo(
                NumberFormatLimits.GeneralCharacterBudget,
                customMessage: $"'{rendered}' overspends §11's budget.");
        }
    }

    private static string Text(FormatResult result) =>
        ((OutText)result.Segments.ShouldHaveSingleItem()).Text;

    private static FormatResult Render(string code, CellValue value)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(value, engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette));
    }
}
