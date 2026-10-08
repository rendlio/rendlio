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
/// expected-strings driver; those are not repeated here. This file holds the four things a fixture
/// case cannot say: the values §11's numbered steps reach that <b>OPEN-4</b> flags as unmeasured,
/// the sub-step arithmetic no fixture value is extreme enough to observe — the exponent-dependent
/// mantissa budget, the two rounding directions, step 2's fifteen-digit cut — the structural facts
/// about a <c>General</c> token's <em>position</em> inside a larger section (§4), and the argument
/// contract.</para>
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
    // Step 5.3's `md = 11 − len(X) − 1` measured against a three-digit exponent, which is the only
    // place `len(X)` is observable: at `E+12` the mantissa may keep six significant digits, at
    // `E+100` only five. A budget that assumed the four-character exponent part every other case
    // here carries would print `1.23457E+100` — twelve characters, one over §11's opening sentence.
    [InlineData(1.23456789e100, "1.2346E+100", "5.3")]
    [InlineData(1.23456789e-100, "1.2346E-100", "5.3")]
    // The widest exponent a double reaches, on a value whose round-trip string carries seventeen
    // significant digits: step 2's decimal15 cuts it to fifteen and step 5.3's five-digit budget
    // then cuts the mantissa to `1.7977`.
    [InlineData(double.MaxValue, "1.7977E+308", "2 → 5.3")]
    [InlineData(double.MinValue, "-1.7977E+308", "2 → 5.3 → 6")]
    // Step 5.3's recompute in the other direction: this carry takes the exponent from −100 to −99,
    // which *shortens* the exponent part. The 99 → 100 case above only pins the lengthening half.
    [InlineData(9.99999999999e-100, "1E-99", "5.3")]
    // Step 4.2's carry crossing into the units place — the smallest carry there is — then step
    // 4.3's trim taking the nine zeros and the point with them.
    [InlineData(0.99999999999, "1", "4.2 → 4.3")]
    [InlineData(-0.99999999999, "-1", "4.2 → 4.3 → 6")]
    // Step 5.3's carry landing on a magnitude step 4 would have printed plainly. §11 says
    // "recompute", not "start again": the value stays in the scientific branch, so this renders
    // `1E-04` where the neighbouring `0.0001` (fixture `A11`) renders `0.0001`.
    [InlineData(9.9999999999e-5, "1E-04", "5.3")]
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

    /// <summary>
    /// Steps 4.2 and 5.3 both say <b>half-away-from-zero</b>, and no other case in this file or in
    /// the fixture is an exact tie: every one of them discards a first digit above or below five, so
    /// a half-to-even rounding would render all of them identically. These four are the values where
    /// the discarded part is exactly half, which is the only place the direction is observable.
    /// </summary>
    /// <remarks>
    /// The direction itself is the kernel's (<see cref="Decimal15.RoundToFractionDigits"/> and
    /// <see cref="Decimal15.RoundToSignificantDigits"/>, pinned in <c>Decimal15Tests</c>). What is
    /// asserted here is that §11's two rounding steps reach it — a branch that truncated, or that
    /// rounded the signed value toward positive infinity instead of away from zero, would still
    /// satisfy every other case.
    /// </remarks>
    /// <param name="value">A value whose discarded part is exactly half of the last kept digit.</param>
    /// <param name="expected">What half-away-from-zero computes for it.</param>
    /// <param name="step">The step the case is about, for the failure message.</param>
    [Theory]
    // Step 4.2, at `fd = 9`: the tenth fraction digit is a five with nothing after it. Half-to-even
    // would keep `0.000123456`.
    [InlineData(0.0001234565, "0.000123457", "4.2")]
    // The same tie negated. "Away from zero" makes this the *larger* magnitude, so a renderer that
    // rounded toward positive infinity on the signed value would keep `-0.000123456`.
    [InlineData(-0.0001234565, "-0.000123457", "4.2 → 6")]
    // Step 5.3, at six significant mantissa digits: `1.234565` discards exactly half.
    [InlineData(1.234565e12, "1.23457E+12", "5.3")]
    [InlineData(-1.234565e12, "-1.23457E+12", "5.3 → 6")]
    public void Both_rounding_steps_round_half_away_from_zero(
        double value,
        string expected,
        string step)
    {
        Render("General", CellValue.ForNumber(value)).Segments.ShouldBe(
            [new OutText(expected)],
            customMessage: $"FS-02 §11 step {step} rounds half-away-from-zero");
    }

    /// <summary>
    /// Step 2 — <c>D = decimal15(v)</c> — runs before the branches, so the digits §11 spends its
    /// budget on are the fifteen significant ones and never the seventeen a round-trip string can
    /// carry. Each of these renders differently if the algorithm reads the double directly.
    /// </summary>
    /// <param name="value">A value whose shortest round-trip form exceeds fifteen digits.</param>
    /// <param name="expected">What §11 computes once step 2 has cut it to fifteen.</param>
    [Theory]
    // The canonical binary-artefact value: seventeen digits, of which step 2 keeps one.
    [InlineData(0.30000000000000004, "0.3")]
    // Step 2's own carry decides the branch here: rounding at the fifteenth digit makes this 10¹⁵,
    // sixteen integer digits, so step 3 refuses it and step 5 prints a mantissa of exactly 1.
    [InlineData(999999999999999.5, "1E+15")]
    // Sixteen digits cut to fifteen, then step 5.3's six.
    [InlineData(123456789012345.6, "1.23457E+14")]
    public void Step_2s_decimal15_runs_before_the_branches(double value, string expected)
    {
        Render("General", CellValue.ForNumber(value)).Segments.ShouldBe(
            [new OutText(expected)],
            customMessage: "FS-02 §11 step 2");
    }

    /// <summary>
    /// FS-00 §3 R4: the same input renders the same output, every time and on every engine. §11 is
    /// a pure function of the value and the section culture — no state, no host, no cache — and this
    /// is what says so for the whole battery rather than for one value.
    /// </summary>
    [Fact]
    public void The_same_value_renders_the_same_string_on_a_second_call_and_a_second_engine()
    {
        var first = new NumberFormatEngine();
        var second = new NumberFormatEngine();

        foreach (double value in NumFixtures.General11CharValues)
        {
            CompiledFormat program = first.Compile(
                "General",
                CultureSpec.EnUs,
                date1904: false,
                Palette);
            string once = Text(first.Format(CellValue.ForNumber(value), program));

            // Again on the same engine and the same program — the second call through a memoised
            // program must not see anything the first one left behind.
            Text(first.Format(CellValue.ForNumber(value), program)).ShouldBe(once);

            // And on an engine with its own cache, compiled from the code a second time.
            Text(second.Format(
                    CellValue.ForNumber(value),
                    second.Compile("General", CultureSpec.EnUs, date1904: false, Palette)))
                .ShouldBe(once);
        }
    }

    [Fact]
    public void A_General_section_renders_a_Number_that_the_narrow_column_rule_may_hash()
    {
        FormatResult result = Render("General", CellValue.ForNumber(1234.5));

        // §2's biconditional: only a date or elapsed section makes a number class Date.
        result.Class.ShouldBe(ValueClass.Number);

        // §11's closing note relies on this: Rendlio prints the full-width General string and lets
        // §17's rule hash it downstream. Shrinking the decimals to fit the column is the on-screen
        // behaviour that note puts out of scope.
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

    /// <summary>
    /// The one arm of the shared token walk that <see cref="SectionKind.General"/> reaches and
    /// nothing else covers: a bare <c>.</c> beside the <c>General</c> token. §5 step 6's rejection
    /// list is digits, dates, <c>/</c>, <c>E</c> and <c>%</c> — a decimal point is not on it, so the
    /// code compiles clean and §4's <c>.</c> row emits the section culture's separator at its
    /// position, after the General string.
    /// </summary>
    /// <remarks>
    /// Whether §5 step 6 <em>should</em> reject this is open, not settled: it is the OPEN-15 family
    /// and the subject of <b>RE-192</b>. This asserts what the code does today so that a ruling
    /// changes it deliberately rather than silently — the same treatment the OPEN-4 values above get.
    /// </remarks>
    [Fact]
    public void A_decimal_point_beside_a_General_token_compiles_clean_and_emits_its_separator()
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            "General.",
            CultureSpec.EnUs,
            date1904: false,
            Palette);

        compiled.Diagnostics.ShouldBeEmpty();
        compiled.Sections[0].Kind.ShouldBe(SectionKind.General);

        engine.Format(CellValue.ForNumber(1234.5), compiled)
            .Segments.ShouldBe([new OutText("1234.5.")]);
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

            // The three-digit exponents, where the budget is tightest: `len(X)` is five, so the
            // mantissa gets five significant digits and the whole string lands exactly on eleven.
            1.23456789e100,
            1.23456789e-100,
            double.MaxValue,
            double.MinValue,

            // The two exact ties, so the property covers the rounding direction as well.
            0.0001234565,
            -1.234565e12,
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
