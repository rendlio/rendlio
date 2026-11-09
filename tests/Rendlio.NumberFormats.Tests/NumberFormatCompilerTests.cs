using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §4 and §5: the token grammar, the section classification, the <c>m</c>/<c>mm</c>
/// disambiguation pass, the <see cref="NumberSpec"/> precompute, and every compile-time diagnostic.
/// </summary>
/// <remarks>
/// The compiler is exercised directly rather than through
/// <see cref="NumberFormatEngine.Compile"/> so a memo hit can never be mistaken for a compile, and
/// so the cache's own behaviour is asserted in one place — <see cref="CompiledFormatCacheTests"/>.
/// </remarks>
public sealed class NumberFormatCompilerTests
{
    /// <summary>One <c>id</c> + <c>`code`</c> pair of §16's table; each row prints two.</summary>
    private static readonly Regex BuiltInPair = new(
        @"\|\s*(?<id>[0-9]{1,2})\s*\|\s*`(?<code>[^`]+)`",
        RegexOptions.None);

    /// <summary>
    /// One <c>`[Name]`</c> + <c>#RRGGBB</c> pair of §14's colour table; each row prints two.
    /// </summary>
    private static readonly Regex NamedColorPair = new(
        @"\|\s*`\[(?<name>[A-Za-z]+)\]`\s*\|\s*#(?<rgb>[0-9A-Fa-f]{6})",
        RegexOptions.None);

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    // ---- §5 step 6: rejection and the General substitute ----

    /// <param name="code">A format code §4/§5 rejects.</param>
    /// <param name="reason">Part of the reason the diagnostic must carry.</param>
    [Theory]
    [InlineData("0;0;0;0;0", "5 sections")]
    [InlineData("0\"abc", "unterminated quote")]
    [InlineData("0[Red", "unterminated bracket")]
    [InlineData("0;0;[<0]0", "condition on section 3")]
    [InlineData("[>1]0;0;0;[<0]0", "condition on section 4")]
    [InlineData("0@", "@ mixed with digit")]
    [InlineData("@yyyy", "@ mixed with digit")]
    [InlineData("0General", "General mixed with a digit")]
    [InlineData("yyyyGeneral", "General mixed with a digit")]
    // A `%` is a value-scaling token (§7 step 3) and a General section carries no NumberSpec for its
    // count to live in, so the mixing rule reaches it too. OPEN-15.
    [InlineData("General%", "General mixed with a digit")]
    // §8 step 3 divides by the mantissa's integer-placeholder count, so a scientific section with
    // none is a program §8 cannot execute rather than one it renders oddly. OPEN-15.
    [InlineData("E+0", "no mantissa integer placeholder")]
    [InlineData(".0E+0", "no mantissa integer placeholder")]
    [InlineData("[Color0]0", "outside 1–56")]
    [InlineData("[Color57]0", "outside 1–56")]
    [InlineData("[Color99]0", "outside 1–56")]
    [InlineData("[123]0", "unrecognised bracket modifier")]
    [InlineData("[ENG2]0", "unrecognised bracket modifier")]
    [InlineData("[]0", "unrecognised bracket modifier")]
    [InlineData("[$409]0", "malformed locale modifier")]
    [InlineData("[$-]0", "malformed locale modifier")]
    [InlineData("[$-xyz]0", "malformed locale modifier")]
    [InlineData("[<]0", "malformed condition")]
    [InlineData("[<1.]0", "malformed condition")]
    [InlineData("[<.5]0", "malformed condition")]
    [InlineData("[<1e]0", "malformed condition")]
    [InlineData("[>1][<2]0", "more than one condition")]
    [InlineData("[Red][Blue]0", "more than one colour")]
    [InlineData("0E+0E+0", "more than one exponent")]
    [InlineData("0/0/0", "more than one fraction separator")]

    // §5 step 3 classifies a section carrying both a slash and a marker as a fraction, and §9's six
    // steps have no exponent for the marker to land in — the same one-slot argument as the two
    // rows above. OPEN-15.
    [InlineData("0E+0 ?/?", "exponent marker in a fraction section")]
    [InlineData("# ?/?E+0", "exponent marker in a fraction section")]

    // §9's six steps have no decimal point either, and `Zones` splits a section on the point only
    // when it has no slash — so an *integer* placeholder standing right of one still counts into
    // `IntPlaceholders`, and §7 step 6's right-to-left assignment would spread the integer digits
    // across the separator: 2.5 under `0.0 ?/?` as `0.2 1/2`. OPEN-15.
    [InlineData("0.0 ?/?", "digit placeholder after a decimal point in a fraction section")]
    [InlineData("#,##0.00 ?/?", "digit placeholder after a decimal point in a fraction section")]
    [InlineData("0.0 0/0", "digit placeholder after a decimal point in a fraction section")]
    [InlineData("0*", "'*' at section end")]
    [InlineData("0_", "'_' at section end")]
    [InlineData("YYYY", "unexpected character 'Y'")]
    // §10.4 spells two designators, `A/P` and `a/p`, and §4 annotates case-insensitivity only for
    // `AM/PM` — so the mixed spellings are not tokens (OPEN-13, the same reading as `YYYY` above).
    // The exact-case match is also why DateField.ApShort can carry the letter in Length at all.
    [InlineData("hh:mm A/p", "unexpected character 'A'")]
    [InlineData("hh:mm a/P", "unexpected character 'a'")]
    [InlineData("0E0", "unexpected character 'E'")]
    [InlineData("16", "unexpected character '1'")]
    // §9's `?/16` is the only place §4 admits the digits 1–9, so the run has to touch the slash…
    [InlineData("0/0 16", "unexpected character '1'")]
    // …and the slash has to have been a fraction separator, which it is not in a date section.
    [InlineData("d/16", "literal digits outside a fraction denominator")]
    public void A_grammar_violation_becomes_W2101_and_the_General_substitute(string code, string reason)
    {
        CompiledFormat compiled = Compile(code);

        Only(compiled).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        Only(compiled).Kind.ShouldBe(DiagnosticKind.InvalidFormatCode);

        // §5 step 6 and §1 consequence 1: an unusable code is not an occurrence of any NUM feature,
        // so there is nothing to grade — the warning is the whole report entry.
        Only(compiled).Status.ShouldBeNull();
        Only(compiled).MessageArgs.Count.ShouldBe(2);
        Only(compiled).MessageArgs[0].ShouldBe(code);
        Only(compiled).MessageArgs[1].ShouldBeOfType<string>().ShouldContain(reason);
        ShouldBeTheGeneralSubstitute(compiled);
    }

    [Fact]
    public void A_code_past_the_255_unit_limit_becomes_W2109_and_the_same_substitute()
    {
        CompiledFormat rejected = Compile(new string('0', NumberFormatLimits.FormatCodeLengthLimit + 1));

        Only(rejected).Code.ShouldBe(NumberFormatWarnings.FormatCodeTooLong);
        Only(rejected).Kind.ShouldBe(DiagnosticKind.FormatCodeTooLong);
        Only(rejected).Status.ShouldBeNull();

        // The template takes no argument, so passing one would break the wording it publishes.
        Only(rejected).MessageArgs.ShouldBeEmpty();
        ShouldBeTheGeneralSubstitute(rejected);

        // The boundary itself: 255 units compile, 256 do not.
        Compile(new string('0', NumberFormatLimits.FormatCodeLengthLimit)).Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void A_rejected_code_carries_only_its_rejection()
    {
        // `s.0000` alone clamps and warns W2107, and `ggg` alone drops and warns W2102 — but in a
        // five-section code the whole program is replaced, so the decisions those sections would
        // have taken describe sections that are not there.
        CompiledFormat compiled = Compile("s.0000;ggg;0;0;0");

        Only(compiled).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        Compile("s.0000").Diagnostics.Count.ShouldBe(1);
        Compile("ggg").Diagnostics.Count.ShouldBe(1);
    }

    [Fact]
    public void A_valid_General_code_compiles_to_the_same_program_shape_with_no_diagnostic()
    {
        foreach (string code in new[] { "General", "general", "GENERAL" })
        {
            CompiledFormat compiled = Compile(code);

            compiled.Diagnostics.ShouldBeEmpty(code);
            ShouldBeTheGeneralSubstitute(compiled);
        }
    }

    // ---- §4: the decisions a section survives ----

    /// <param name="code">A code with a subsecond run longer than three digits.</param>
    /// <param name="digits">The clamped digit count.</param>
    [Theory]
    [InlineData("s.0000", 3)]
    [InlineData("ss.00000000", 3)]
    [InlineData("[ss].0000", 3)]
    public void A_subsecond_run_past_three_digits_clamps_and_warns_W2107(string code, int digits)
    {
        CompiledFormat compiled = Compile(code);

        Only(compiled).Code.ShouldBe(NumberFormatWarnings.SubSecondClamped);
        Only(compiled).Kind.ShouldBe(DiagnosticKind.SubSecondPrecisionClamped);
        Only(compiled).Status.ShouldBeNull();
        Only(compiled).MessageArgs.ShouldBeEmpty();
        SubSecond(compiled).Length.ShouldBe(digits);
    }

    /// <param name="code">A code whose subsecond run is within the limit.</param>
    /// <param name="digits">Its digit count.</param>
    [Theory]
    [InlineData("s.0", 1)]
    [InlineData("ss.00", 2)]
    [InlineData("ss.000", 3)]
    [InlineData("mmss.0", 1)]
    public void A_subsecond_run_within_three_digits_is_silent(string code, int digits)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        SubSecond(compiled).Length.ShouldBe(digits);
    }

    [Fact]
    public void The_second_fill_in_a_section_emits_nothing_and_warns_W2108()
    {
        CompiledFormat compiled = Compile("*x0*y");

        Only(compiled).Code.ShouldBe(NumberFormatWarnings.ExtraFillIgnored);
        Only(compiled).Kind.ShouldBe(DiagnosticKind.ExtraFillTokenIgnored);
        Only(compiled).Status.ShouldBeNull();
        Only(compiled).MessageArgs.ShouldBeEmpty();

        FormatToken[] tokens = compiled.Sections[0].Tokens;
        tokens.OfType<FillToken>().ShouldBe([new FillToken('x')]);
        tokens.Length.ShouldBe(2);
    }

    [Fact]
    public void A_fill_is_counted_per_section_not_per_code()
    {
        CompiledFormat compiled = Compile("*x0;*y0");

        compiled.Diagnostics.ShouldBeEmpty();
        compiled.Sections[0].Tokens.OfType<FillToken>().ShouldBe([new FillToken('x')]);
        compiled.Sections[1].Tokens.OfType<FillToken>().ShouldBe([new FillToken('y')]);
    }

    /// <summary>
    /// §4's era, calendar and unrecognised-modifier rows: detected, dropped from the program, and
    /// reported <c>unsupported</c> under one code. The kind is what tells the caller which feature
    /// id to report against, which is why the three rows are three kinds.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="kind">The diagnostic kind the row carries.</param>
    /// <param name="token">The token the message names.</param>
    [Theory]
    [InlineData("ggg0", DiagnosticKind.CjkEraModifier, "ggg")]
    [InlineData("gg0", DiagnosticKind.CjkEraModifier, "gg")]
    [InlineData("e0", DiagnosticKind.CjkEraModifier, "e")]
    [InlineData("ee0", DiagnosticKind.CjkEraModifier, "ee")]
    [InlineData("[DBNum1]0", DiagnosticKind.CjkEraModifier, "[DBNum1]")]
    [InlineData("[DBNum4]0", DiagnosticKind.CjkEraModifier, "[DBNum4]")]
    [InlineData("B10", DiagnosticKind.ThaiCalendarModifier, "B1")]
    [InlineData("B20", DiagnosticKind.ThaiCalendarModifier, "B2")]
    [InlineData("[ENG]0", DiagnosticKind.UnrecognisedBracketedModifier, "[ENG]")]
    [InlineData("[eng]0", DiagnosticKind.UnrecognisedBracketedModifier, "[eng]")]
    [InlineData("[JPN]0", DiagnosticKind.UnrecognisedBracketedModifier, "[JPN]")]
    [InlineData("[Rd]0", DiagnosticKind.UnrecognisedBracketedModifier, "[Rd]")]
    public void A_detected_modifier_is_dropped_and_reported_unsupported(
        string code,
        DiagnosticKind kind,
        string token)
    {
        CompiledFormat compiled = Compile(code);

        Only(compiled).Code.ShouldBe(NumberFormatWarnings.UnsupportedModifier);
        Only(compiled).Kind.ShouldBe(kind);
        Only(compiled).Status.ShouldBe(DiagnosticStatus.Unsupported);
        Only(compiled).MessageArgs.ShouldBe([token]);

        // Dropped, and the rest of the section renders: the digit placeholder survives.
        compiled.Sections[0].Tokens.ShouldBe([new DigitToken('0', DigitZone.Whole)]);
        compiled.Sections[0].Kind.ShouldBe(SectionKind.Number);
    }

    /// <summary>
    /// §4's unrecognised-modifier note draws two boundaries, and both are what keeps W2101
    /// meaningful. Letters-only bracket content the table does not name is an unsupported modifier;
    /// a recognised form with a bad operand, and bracket content that is not letters-only, stay
    /// malformed codes.
    /// </summary>
    [Fact]
    public void The_unrecognised_modifier_row_is_bounded_on_both_sides()
    {
        Only(Compile("[ENG]0")).Code.ShouldBe(NumberFormatWarnings.UnsupportedModifier);
        Only(Compile("[ENG2]0")).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        Only(Compile("[123]0")).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        Only(Compile("[??]0")).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        Only(Compile("[Color99]0")).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);

        // And the forms the table does name are not caught by the row at all.
        Compile("[Red]0").Diagnostics.ShouldBeEmpty();
        Compile("[h]:mm").Diagnostics.ShouldBeEmpty();
        Compile("[>=100]0").Diagnostics.ShouldBeEmpty();
        Compile("[$-409]0").Diagnostics.ShouldBeEmpty();
    }

    /// <summary>
    /// A run longer than the table's longest era token is two tokens under longest-match, not one
    /// unknown token — which is why both are reported.
    /// </summary>
    [Fact]
    public void A_long_era_run_is_matched_longest_first()
    {
        CompiledFormat compiled = Compile("gggg0");

        compiled.Diagnostics.Count.ShouldBe(2);
        compiled.Diagnostics.Select(static entry => entry.MessageArgs[0]).ShouldBe(["ggg", "g"]);
    }

    // ---- §4: the token grammar ----

    [Fact]
    public void A_quoted_run_suppresses_token_recognition_inside_it()
    {
        // The `;` is inside the quoted run, so §3's splitter never reached it either.
        Tokens("\"0#?@;General\"").ShouldBe([new LiteralToken("0#?@;General")]);
        Tokens("\"\"0").ShouldBe([new DigitToken('0', DigitZone.Whole)]);
    }

    [Fact]
    public void An_escaped_character_is_a_literal_and_a_dangling_escape_is_dropped()
    {
        Tokens("\\00").ShouldBe([new LiteralToken("0"), new DigitToken('0', DigitZone.Whole)]);
        Tokens("0\\").ShouldBe([new DigitToken('0', DigitZone.Whole)]);
        Tokens("\\;").ShouldBe([new LiteralToken(";")]);
    }

    [Fact]
    public void The_unquoted_literal_set_is_exactly_the_one_S4_prints()
    {
        const string Literals = "$+-/():! ^&'~{}<>=";
        foreach (char literal in Literals)
        {
            Compile(literal.ToString()).Diagnostics.ShouldBeEmpty(literal.ToString());
            Tokens(literal.ToString()).ShouldBe([new LiteralToken(literal.ToString())], literal.ToString());
        }

        // A character outside the set is not a literal by default; that is what makes an unknown
        // token reachable at all.
        foreach (char other in "abcijklnopqrtuvwxzABCDFGHIJKLMNOPQRSTUVWXYZ")
        {
            Only(Compile(other.ToString())).Code.ShouldBe(
                NumberFormatWarnings.InvalidFormatCode,
                other.ToString());
        }
    }

    [Fact]
    public void A_fill_and_a_skip_take_the_character_after_the_marker()
    {
        Tokens("*x").ShouldBe([new FillToken('x')]);
        Tokens("_)").ShouldBe([new SkipToken(')')]);
        Tokens("_(0_)").ShouldBe(
        [
            new SkipToken('('),
            new DigitToken('0', DigitZone.Whole),
            new SkipToken(')'),
        ]);

        // The character is taken verbatim, so a marker's subject may be a token character.
        Tokens("*0").ShouldBe([new FillToken('0')]);
        Tokens("_0").ShouldBe([new SkipToken('0')]);
        Tokens("*#").ShouldBe([new FillToken('#')]);
    }

    /// <param name="code">The code.</param>
    /// <param name="alwaysSign">Whether the marker always emits its sign.</param>
    /// <param name="marker">The marker character as written.</param>
    /// <param name="minDigits">The exponent's minimum width.</param>
    [Theory]
    [InlineData("0.00E+00", true, 'E', 2)]
    [InlineData("0.00E-00", false, 'E', 2)]
    [InlineData("0.00e+00", true, 'e', 2)]
    [InlineData("0.00e-0", false, 'e', 1)]
    [InlineData("##0.0E+0", true, 'E', 1)]
    public void An_exponent_marker_records_its_sign_rule_width_and_spelling(
        string code,
        bool alwaysSign,
        char marker,
        int minDigits)
    {
        CompiledFormat compiled = Compile(code);

        // Every row here carries a mantissa integer placeholder, which is what keeps §8 step 3's
        // divisor non-zero — the control for the two rejections OPEN-15 covers.
        compiled.Diagnostics.ShouldBeEmpty(code);
        compiled.Sections[0].Number!.IntPlaceholders.ShouldBeGreaterThan(0, code);
        compiled.Sections[0].Kind.ShouldBe(SectionKind.Scientific);
        compiled.Sections[0].Tokens.OfType<ExponentToken>().Single()
            .ShouldBe(new ExponentToken(alwaysSign, marker, minDigits));
        compiled.Sections[0].Number!.ExpDigits.ShouldBe(minDigits);
    }

    /// <param name="code">A date run.</param>
    /// <param name="field">The field it resolves to.</param>
    /// <param name="length">Its effective width after §4's run rules.</param>
    [Theory]
    [InlineData("y", DateField.Year, 2)]
    [InlineData("yy", DateField.Year, 2)]
    [InlineData("yyy", DateField.Year, 4)]
    [InlineData("yyyy", DateField.Year, 4)]
    [InlineData("yyyyyy", DateField.Year, 4)]
    [InlineData("mmm", DateField.MonthAbbr, 3)]
    [InlineData("mmmm", DateField.MonthFull, 4)]
    [InlineData("mmmmm", DateField.MonthInitial, 5)]
    [InlineData("mmmmmm", DateField.MonthFull, 4)]
    [InlineData("mmmmmmm", DateField.MonthFull, 4)]
    [InlineData("d", DateField.DayNum, 1)]
    [InlineData("dd", DateField.DayNum, 2)]
    [InlineData("ddd", DateField.DayAbbr, 3)]
    [InlineData("dddd", DateField.DayFull, 4)]
    [InlineData("ddddd", DateField.DayFull, 4)]
    [InlineData("h", DateField.Hour, 1)]
    [InlineData("hh", DateField.Hour, 2)]
    [InlineData("hhh", DateField.Hour, 2)]
    [InlineData("s", DateField.Second, 1)]
    [InlineData("ss", DateField.Second, 2)]
    [InlineData("sss", DateField.Second, 2)]
    [InlineData("[h]", DateField.ElapsedHour, 1)]
    [InlineData("[hh]", DateField.ElapsedHour, 2)]
    [InlineData("[m]", DateField.ElapsedMinute, 1)]
    [InlineData("[mm]", DateField.ElapsedMinute, 2)]
    [InlineData("[s]", DateField.ElapsedSecond, 1)]
    [InlineData("[ss]", DateField.ElapsedSecond, 2)]
    public void A_date_run_collapses_to_the_effective_width_S4_gives_it(
        string code,
        DateField field,
        int length)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        compiled.Sections[0].Tokens.ShouldBe([new DateToken(field, length)], code);
    }

    [Fact]
    public void The_twelve_hour_tokens_are_recognised_and_switch_the_section()
    {
        foreach (string spelling in new[] { "AM/PM", "am/pm", "Am/Pm", "aM/pM" })
        {
            CompiledFormat compiled = Compile("h " + spelling);

            compiled.Diagnostics.ShouldBeEmpty(spelling);
            compiled.Sections[0].TwelveHour.ShouldBeTrue(spelling);
            compiled.Sections[0].Tokens.OfType<DateToken>().Last()
                .ShouldBe(new DateToken(DateField.AmPm, 5), spelling);
        }

        // §10.4 renders A/P and a/p in the case the code writes, and DateToken carries that case in
        // Length because it has no other slot for it.
        Compile("hA/P").Sections[0].Tokens.OfType<DateToken>().Last()
            .ShouldBe(new DateToken(DateField.ApShort, 'A'));
        Compile("ha/p").Sections[0].Tokens.OfType<DateToken>().Last()
            .ShouldBe(new DateToken(DateField.ApShort, 'a'));
        Compile("ha/p").Sections[0].TwelveHour.ShouldBeTrue();
        Compile("hh:mm").Sections[0].TwelveHour.ShouldBeFalse();
    }

    [Fact]
    public void A_General_token_is_recognised_in_any_letter_case_at_any_position()
    {
        Tokens("\"x\"General").ShouldBe([new LiteralToken("x"), GeneralToken.Instance]);
        Compile("gEnErAl").Sections[0].Kind.ShouldBe(SectionKind.General);
        Compile("General").Sections[0].Kind.ShouldBe(SectionKind.General);
    }

    // ---- §14 and §15: the section-level modifiers ----

    /// <param name="code">A colour modifier.</param>
    /// <param name="expected">Its sRGB value.</param>
    [Theory]
    [InlineData("[Black]0", 0x000000FFu)]
    [InlineData("[White]0", 0xFFFFFFFFu)]
    [InlineData("[Red]0", 0xFF0000FFu)]
    [InlineData("[GREEN]0", 0x00FF00FFu)]
    [InlineData("[magenta]0", 0xFF00FFFFu)]
    [InlineData("[Yellow]0", 0xFFFF00FFu)]
    [InlineData("[Cyan]0", 0x00FFFFFFu)]
    [InlineData("[BlUe]0", 0x0000FFFFu)]
    public void A_named_colour_resolves_to_S14s_fixed_sRGB_case_insensitively(string code, uint expected)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        compiled.Sections[0].Color.ShouldBe(expected, code);

        // The modifier is section-level: it leaves no token behind.
        compiled.Sections[0].Tokens.ShouldBe([new DigitToken('0', DigitZone.Whole)], code);
    }

    /// <param name="index">The <c>[ColorN]</c> index.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(17)]
    [InlineData(56)]
    public void ColorN_resolves_to_entry_N_minus_one_of_the_palette_passed_to_Compile(int index)
    {
        string code = "[Color" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]0";

        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        compiled.Sections[0].Color.ShouldBe(Palette[index - 1], code);
    }

    [Fact]
    public void ColorN_reads_the_workbooks_own_palette_rather_than_a_built_in_table()
    {
        uint[] overridden = [.. Palette];
        overridden[2] = 0x123456FFu;

        NumberFormatCompiler.Compile("[Color3]0", CultureSpec.EnUs, date1904: false, overridden)
            .Sections[0].Color.ShouldBe(0x123456FFu);
    }

    /// <summary>
    /// §14's colour table, read out of the FS rather than transcribed — the same pattern
    /// <see cref="BuiltInCodes"/> uses for §16 and <c>Fs01ColorTableTests</c> for FS-01 §6.7.1. The
    /// theory above states the same eight values as <c>InlineData</c>, which is the readable half;
    /// this is the half that notices when the document moves.
    /// </summary>
    [Fact]
    public void The_eight_named_colours_are_the_ones_S14s_table_prints()
    {
        MatchCollection rows = NamedColorPair.Matches(Section("## 14. ", "## 15. "));

        // Four table rows printing two pairs each. A parser that matched nothing, or a table that
        // grew a ninth name with no code behind it, both fail here.
        rows.Count.ShouldBe(8);

        foreach (Match pair in rows)
        {
            string name = pair.Groups["name"].Value;
            uint rgb = uint.Parse(pair.Groups["rgb"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            // FS-00 §6: colours cross this module's boundary as 0xRRGGBBAA, and §14's table prints
            // #RRGGBB — these are the classic palette values, always opaque.
            Compile("[" + name + "]0").Sections[0].Color.ShouldBe((rgb << 8) | 0xFFu, name);
        }
    }

    /// <param name="code">A bracket modifier spelling a colour name §14 does not recognise.</param>
    [Theory]
    [InlineData("[Rouge]0")]
    [InlineData("[Rot]0")]
    [InlineData("[Rosso]0")]
    public void A_non_English_colour_name_is_a_dropped_modifier_rather_than_an_invalid_code(string code)
    {
        // §14: "locale colour names other than English are not recognised (matches stored file
        // format)". Which code that earns is §4's, not §14's: the content is letters-only and
        // matches no bracketed form the grammar names, so it is the by-exclusion row's unrecognised
        // modifier — the token is dropped, the rest of the section renders, and W2102 reports it.
        // The alternative reading, W2101 → General, is the one §4's own boundary note refuses: that
        // is reserved for a form the grammar matched with an operand it rejected, `[Color99]`.
        CompiledFormat compiled = Compile(code);

        FormatDiagnostic diagnostic = Only(compiled);
        diagnostic.Code.ShouldBe(NumberFormatWarnings.UnsupportedModifier, code);
        diagnostic.Kind.ShouldBe(DiagnosticKind.UnrecognisedBracketedModifier, code);
        diagnostic.Status.ShouldBe(DiagnosticStatus.Unsupported, code);

        // The section survives with no colour, which is what "token dropped" means.
        compiled.Sections.Length.ShouldBe(1, code);
        compiled.Sections[0].Kind.ShouldBe(SectionKind.Number, code);
        compiled.Sections[0].Color.ShouldBeNull(code);
        compiled.Sections[0].Tokens.ShouldBe([new DigitToken('0', DigitZone.Whole)], code);
    }

    /// <param name="code">A condition modifier.</param>
    /// <param name="op">The operator it parses to.</param>
    /// <param name="operand">The operand it parses to.</param>
    [Theory]
    [InlineData("[<5]0", CondOp.Less, 5d)]
    [InlineData("[<=5]0", CondOp.LessOrEqual, 5d)]
    [InlineData("[>100]0", CondOp.Greater, 100d)]
    [InlineData("[>=100]0", CondOp.GreaterOrEqual, 100d)]
    [InlineData("[=0]0", CondOp.Equal, 0d)]
    [InlineData("[<>0]0", CondOp.NotEqual, 0d)]
    [InlineData("[<-1.5]0", CondOp.Less, -1.5d)]
    [InlineData("[<+1.5]0", CondOp.Less, 1.5d)]
    [InlineData("[<1E+3]0", CondOp.Less, 1000d)]
    [InlineData("[<1e-2]0", CondOp.Less, 0.01d)]
    public void A_condition_parses_to_its_operator_and_operand(string code, CondOp op, double operand)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        compiled.Sections[0].Condition.ShouldBe(new SectionCondition(op, operand), code);
        compiled.HasConditions.ShouldBeTrue(code);
    }

    [Fact]
    public void At_most_one_condition_on_each_of_sections_one_and_two()
    {
        // §4's hostile-limits paragraph: sections 1–2 may each carry one, section 3 or later none.
        Compile("[>1]0;[<0]0").Diagnostics.ShouldBeEmpty();
        Compile("[>1]0;[<0]0;0").Diagnostics.ShouldBeEmpty();
        Only(Compile("[>1]0;0;[<0]0")).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        Compile("0").HasConditions.ShouldBeFalse();
    }

    [Fact]
    public void A_locale_modifier_parses_its_currency_literal_and_selects_the_section_culture()
    {
        // §15: the currency literal is emitted verbatim at the modifier's position, and the LCID
        // selects the section culture. 0409 is §15.4's first row — the engine default.
        CompiledFormat resolved = Compile("[$-409]#,##0.00");

        resolved.Diagnostics.ShouldBeEmpty();
        resolved.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);

        CompiledFormat withCurrency = Compile("[$USD -409]0");

        withCurrency.Diagnostics.ShouldBeEmpty();
        withCurrency.Sections[0].Tokens[0].ShouldBe(new LiteralToken("USD "));
    }

    /// <summary>
    /// §15 rule 4: a covered LCID selects that culture for the section, quietly — no diagnostic,
    /// because resolving a snapshotted locale is not a deviation from anything.
    /// </summary>
    /// <param name="code">A locale modifier §15.4 covers.</param>
    /// <param name="tag">The BCP-47 tag it must resolve to.</param>
    [Theory]
    [InlineData("[$-407]0", "de-DE")]
    [InlineData("[$€-407]#,##0.00", "de-DE")]
    [InlineData("[$-439]#,##0", "hi-IN")]
    [InlineData("[$-411]yyyy/m/d", "ja-JP")]
    public void An_LCID_inside_the_snapshot_selects_its_culture_without_a_diagnostic(
        string code,
        string tag)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty();
        compiled.Sections[0].Culture.Bcp47.ShouldBe(tag);

        // The section holds the snapshot's own instance, not a copy: §5's cache key is the tag, so
        // two compilations of the same locale must not disagree about the culture behind it.
        CultureData.TryGet(tag, out CultureSpec expected).ShouldBeTrue();
        compiled.Sections[0].Culture.ShouldBeSameAs(expected);
    }

    /// <summary>
    /// §15 rule 3: an LCID outside §15.4's 26 falls back to the engine culture and says so. Every
    /// row here reaches rule 3 <em>alone</em> — the LCID is inside 16 bits and is neither system
    /// format, so rules 1 and 2 do not fire and the warning is the whole of the code's report.
    /// Rules 1 and 2, and the compositions where one of them precedes this one, are
    /// <c>LocaleModifierTests</c>'.
    /// </summary>
    /// <param name="code">A locale modifier the snapshot does not cover.</param>
    /// <param name="localeId">The LCID the warning must name.</param>
    [Theory]
    [InlineData("[$-405]0", 0x0405)]
    [InlineData("[$€-40E]0", 0x040E)]
    [InlineData("[$-0463]0", 0x0463)]
    [InlineData("[$-0]0", 0x0000)]
    [InlineData("[$-FFFF]0", 0xFFFF)]
    public void An_LCID_outside_the_snapshot_warns_W2104_and_keeps_the_engine_culture(
        string code,
        int localeId)
    {
        CompiledFormat compiled = Compile(code);

        Only(compiled).Code.ShouldBe(NumberFormatWarnings.UnknownLocaleId);
        Only(compiled).Kind.ShouldBe(DiagnosticKind.UnknownLocaleId);
        Only(compiled).Status.ShouldBeNull();

        // §1 consequence 3: the arguments are values, so the table's `0x{lcid:X4}` can format them.
        Only(compiled).MessageArgs.ShouldBe([localeId, CultureSpec.EnUs.Bcp47]);
        compiled.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);
    }

    // ---- §5 steps 3 and 5: classification and the NumberSpec ----

    /// <param name="code">The code.</param>
    /// <param name="kind">The kind it classifies to.</param>
    [Theory]
    [InlineData("0.00", SectionKind.Number)]
    [InlineData("#,##0", SectionKind.Number)]
    [InlineData("0.00E+00", SectionKind.Scientific)]
    [InlineData("# ?/?", SectionKind.Fraction)]
    [InlineData("# ?/16", SectionKind.Fraction)]
    [InlineData("yyyy-mm-dd", SectionKind.Date)]
    [InlineData("h:mm AM/PM", SectionKind.Date)]
    [InlineData("[h]:mm", SectionKind.Elapsed)]
    [InlineData("[mm]:ss", SectionKind.Elapsed)]
    [InlineData("@", SectionKind.Text)]
    [InlineData("\"Qty: \"@", SectionKind.Text)]
    [InlineData("General", SectionKind.General)]
    [InlineData("\"n/a\"", SectionKind.LiteralOnly)]
    [InlineData("", SectionKind.LiteralOnly)]
    [InlineData("*-", SectionKind.LiteralOnly)]
    public void A_section_classifies_by_the_tokens_it_carries(string code, SectionKind kind)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        compiled.Sections[0].Kind.ShouldBe(kind, code);

        // §5: the numeric precompute exists exactly for the kinds that render a number.
        bool numeric = kind is SectionKind.Number or SectionKind.Scientific or SectionKind.Fraction;
        (compiled.Sections[0].Number is not null).ShouldBe(numeric, code);
    }

    [Fact]
    public void The_fourth_of_four_sections_is_the_text_section_even_without_an_at()
    {
        // §3's count table, and what §12 rule 2's `;;;"hidden"` relies on.
        CompiledFormat hidden = Compile(";;;\"hidden\"");

        hidden.TextSectionIndex.ShouldBe(3);
        hidden.Sections[3].Kind.ShouldBe(SectionKind.Text);
        hidden.Sections[0].Kind.ShouldBe(SectionKind.LiteralOnly);

        // With an `@` anywhere, that section is the text one instead — by content, not by position.
        CompiledFormat byContent = Compile("0.00;;;\"--\"@\"--\"");
        byContent.TextSectionIndex.ShouldBe(3);
        byContent.Sections[3].Kind.ShouldBe(SectionKind.Text);

        CompiledFormat early = Compile("@;0");
        early.TextSectionIndex.ShouldBe(0);
        early.Sections[0].Kind.ShouldBe(SectionKind.Text);
        early.Sections[1].Kind.ShouldBe(SectionKind.Number);

        // Fewer than four sections and no `@`: there is no text section at all.
        Compile("0;0;0").TextSectionIndex.ShouldBe(CompiledFormat.NoTextSection);
    }

    /// <summary>
    /// The section <see cref="CompiledFormat.TextSectionIndex"/> names is always
    /// <see cref="SectionKind.Text"/>. Without that invariant a caller would have to decide which
    /// of the two statements about a fourth section wins.
    /// </summary>
    /// <param name="code">The code.</param>
    [Theory]
    [InlineData(";;;\"hidden\"")]
    [InlineData("0;0;0;0")]
    [InlineData("0;0;0;@")]
    [InlineData("@;0;0;0")]
    [InlineData("0.00;;;\"--\"@\"--\"")]
    public void The_text_section_index_always_names_a_text_section(string code)
    {
        CompiledFormat compiled = Compile(code);

        compiled.TextSectionIndex.ShouldNotBe(CompiledFormat.NoTextSection, code);
        compiled.Sections[compiled.TextSectionIndex].Kind.ShouldBe(SectionKind.Text, code);
    }

    /// <param name="code">The code.</param>
    /// <param name="whole">Integer placeholders.</param>
    /// <param name="frac">Fraction placeholders.</param>
    /// <param name="grouping">Whether grouping is on.</param>
    /// <param name="scale">Trailing commas that divide by 1000.</param>
    /// <param name="percent">Percent tokens.</param>
    [Theory]
    [InlineData("0", 1, 0, false, 0, 0)]
    [InlineData("00000000", 8, 0, false, 0, 0)]
    [InlineData("0.00", 1, 2, false, 0, 0)]
    [InlineData("#.##", 1, 2, false, 0, 0)]
    [InlineData("#,##0.00", 4, 2, true, 0, 0)]
    [InlineData("#,##0,", 4, 0, true, 1, 0)]
    [InlineData("#,##0,,", 4, 0, true, 2, 0)]
    [InlineData("0.0,,", 1, 1, false, 2, 0)]
    [InlineData("0%", 1, 0, false, 0, 1)]
    [InlineData("0.0%%", 1, 1, false, 0, 2)]
    [InlineData("#,##0,%", 4, 0, true, 1, 1)]
    [InlineData("0,.0", 1, 1, false, 0, 0)]
    [InlineData("#, ##0", 4, 0, true, 0, 0)]
    public void The_NumberSpec_precomputes_S4s_counts(
        string code,
        int whole,
        int frac,
        bool grouping,
        int scale,
        int percent)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        NumberSpec spec = compiled.Sections[0].Number!;
        spec.IntPlaceholders.ShouldBe(whole, code);
        spec.FracPlaceholders.ShouldBe(frac, code);
        spec.Grouping.ShouldBe(grouping, code);
        spec.ScaleCommas.ShouldBe(scale, code);
        spec.PercentCount.ShouldBe(percent, code);
    }

    /// <summary>
    /// §4's comma row against §18 row 16. A run of commas scales only where §4's terminator list
    /// puts it; anywhere else the comma is a literal, and it must still be emitted as one rather
    /// than disappearing. <b>OPEN-14</b> carries the two spellings the two readings disagree about.
    /// </summary>
    [Fact]
    public void A_comma_that_neither_groups_nor_scales_is_emitted_as_a_literal()
    {
        // Followed by a literal rather than the section end, so §4's terminator list does not
        // reach it: the comma stays a comma.
        CompiledFormat trailing = Compile("#,##0, \"K\"");

        trailing.Sections[0].Number!.ScaleCommas.ShouldBe(0);
        trailing.Sections[0].Tokens.OfType<LiteralToken>()
            .Select(static token => token.Text)
            .ShouldBe([",", " ", "K"]);

        // Grouping and scaling commas leave no token at all — they are counts, not output.
        Compile("#,##0,,").Sections[0].Tokens.OfType<LiteralToken>().ShouldBeEmpty();
    }

    /// <param name="code">A fraction code.</param>
    /// <param name="numerator">Numerator placeholders.</param>
    /// <param name="denominator">Denominator placeholders.</param>
    /// <param name="fixedDenominator">The literal denominator, or -1 for none.</param>
    /// <param name="integerPart">Whether integer placeholders precede the fraction group.</param>
    /// <param name="zeroForced">Whether the fraction group uses <c>0</c> placeholders.</param>
    [Theory]
    [InlineData("# ?/?", 1, 1, -1, true, false)]
    [InlineData("# ??/??", 2, 2, -1, true, false)]
    [InlineData("??/??", 2, 2, -1, false, false)]
    [InlineData("# ?/16", 1, 0, 16, true, false)]
    [InlineData("# 0/0", 1, 1, -1, true, true)]
    [InlineData("0 ??/??", 2, 2, -1, true, false)]
    public void The_FractionSpec_precomputes_S9s_geometry(
        string code,
        int numerator,
        int denominator,
        int fixedDenominator,
        bool integerPart,
        bool zeroForced)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        FractionSpec fraction = compiled.Sections[0].Number!.Fraction!;
        fraction.NumDigits.ShouldBe(numerator, code);
        fraction.DenDigits.ShouldBe(denominator, code);
        fraction.FixedDenominator.ShouldBe(fixedDenominator < 0 ? null : fixedDenominator, code);
        fraction.HasIntegerPart.ShouldBe(integerPart, code);
        fraction.ZeroForced.ShouldBe(zeroForced, code);
    }

    [Fact]
    public void A_slash_is_a_literal_wherever_it_is_not_a_fraction_separator()
    {
        // §4: in a date section and anywhere without placeholders on both sides.
        Compile("m/d/yyyy").Sections[0].Tokens.OfType<LiteralToken>()
            .Select(static token => token.Text)
            .ShouldBe(["/", "/"]);
        Compile("m/d/yyyy").Sections[0].Kind.ShouldBe(SectionKind.Date);
        Tokens("\"a\"/\"b\"").ShouldBe([new LiteralToken("a"), new LiteralToken("/"), new LiteralToken("b")]);
        Compile("0/").Sections[0].Kind.ShouldBe(SectionKind.Number);
        Compile("/0").Sections[0].Kind.ShouldBe(SectionKind.Number);
    }

    [Fact]
    public void A_fixed_denominator_is_emitted_as_the_literal_S9_prints()
    {
        // §9 rule 2: 0.26 under `# ?/16` prints `4/16`, so the denominator is the code's own text.
        Compile("# ?/16").Sections[0].Tokens.OfType<LiteralToken>()
            .Select(static token => token.Text)
            .ShouldBe([" ", "16"]);
    }

    /// <param name="code">The code.</param>
    /// <param name="zones">The digit zones in source order, one letter each.</param>
    [Theory]
    [InlineData("0.00", "WFF")]
    [InlineData("0.00E+00", "WFFEE")]
    [InlineData("# ?/?", "WNd")]
    [InlineData("# ??/??", "WNNdd")]
    [InlineData("??/??", "NNdd")]
    [InlineData("#,##0.0", "WWWWF")]
    public void A_digit_placeholders_zone_comes_from_where_the_separators_fell(string code, string zones)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        string produced = string.Concat(
            compiled.Sections[0].Tokens.OfType<DigitToken>().Select(static token => token.Zone switch
            {
                DigitZone.Whole => "W",
                DigitZone.Frac => "F",
                DigitZone.Exp => "E",
                DigitZone.FracNum => "N",
                _ => "d",
            }));

        produced.ShouldBe(zones, code);
    }

    [Fact]
    public void Only_the_first_decimal_point_is_the_decimal_point()
    {
        // §4: later `.` are literals. The second one below sits in the fraction zone and must not
        // silently become a second separator.
        FormatToken[] tokens = Compile("0.0.0").Sections[0].Tokens;

        tokens.OfType<DecimalPointToken>().Count().ShouldBe(1);
        tokens.OfType<LiteralToken>().Select(static token => token.Text).ShouldBe(["."]);
        Compile("0.0.0").Sections[0].Number!.FracPlaceholders.ShouldBe(2);
    }

    // ---- §10.3: the m/mm disambiguation pass ----

    /// <param name="code">The code.</param>
    /// <param name="fields">The resolved date fields, comma-separated.</param>
    [Theory]
    [InlineData("h:mm", "Hour,Minute")]
    [InlineData("mm:ss", "Minute,Second")]
    [InlineData("m/d/yyyy h:mm", "MonthNum,DayNum,Year,Hour,Minute")]
    [InlineData("yyyy-mm-dd", "Year,MonthNum,DayNum")]
    [InlineData("m/d", "MonthNum,DayNum")]
    [InlineData("mmss.0", "Minute,Second,SubSecond")]
    [InlineData("[h]:mm", "ElapsedHour,Minute")]
    [InlineData("[hh]:mm:ss", "ElapsedHour,Minute,Second")]
    [InlineData("mm", "MonthNum")]
    [InlineData("mmm", "MonthAbbr")]
    [InlineData("h:mm:ss AM/PM", "Hour,Minute,Second,AmPm")]
    [InlineData("mm/yyyy", "MonthNum,Year")]
    [InlineData("ss.0 mm", "Second,SubSecond,MonthNum")]
    public void An_m_run_is_minutes_only_where_S10_3s_two_rules_say_so(string code, string fields)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        string.Join(
            ',',
            compiled.Sections[0].Tokens.OfType<DateToken>().Select(static token => token.Field))
            .ShouldBe(fields, code);
    }

    [Fact]
    public void The_disambiguation_ignores_everything_that_is_not_a_date_field()
    {
        // §10.3 step 1: literals, fills, skips and non-elapsed bracket modifiers are not in the list
        // the rules look along, so a literal between an hour and a minute changes nothing.
        Compile("[Red]h\"x\"*-mm").Sections[0].Tokens.OfType<DateToken>()
            .Select(static token => token.Field)
            .ShouldBe([DateField.Hour, DateField.Minute]);
    }

    // ---- §10.5 rule 4: the 1904 flag on an elapsed section ----

    [Fact]
    public void Only_an_elapsed_section_under_1904_may_render_a_negative()
    {
        NumberFormatCompiler.Compile("[h]:mm", CultureSpec.EnUs, date1904: true, Palette)
            .Sections[0].Elapsed1904Negatable.ShouldBeTrue();
        NumberFormatCompiler.Compile("[h]:mm", CultureSpec.EnUs, date1904: false, Palette)
            .Sections[0].Elapsed1904Negatable.ShouldBeFalse();
        NumberFormatCompiler.Compile("hh:mm", CultureSpec.EnUs, date1904: true, Palette)
            .Sections[0].Elapsed1904Negatable.ShouldBeFalse();
        NumberFormatCompiler.Compile("0.00", CultureSpec.EnUs, date1904: true, Palette)
            .Sections[0].Elapsed1904Negatable.ShouldBeFalse();
    }

    // ---- Totality ----

    /// <param name="label">
    /// A name for the case. Every row carries one because xUnit derives a test-case ID from the
    /// display name and a lone surrogate serialises to U+FFFD: without a discriminator the two
    /// surrogate rows collapse to a single ID, the runner <em>skips</em> the second, and the suite
    /// still reports green — the silent-skip failure mode the rest of this file guards against.
    /// Every non-printing character is written as an escape for the same reason: a raw control
    /// character in the source is invisible to a reader and survives the format gate.
    /// </param>
    /// <param name="code">A hostile format code.</param>
    [Theory]
    [InlineData("lone high surrogate", "\ud800")]
    [InlineData("lone low surrogate", "\udc00")]
    [InlineData("surrogate pair between placeholders", "0\ud800\udc000")]
    [InlineData("NUL", "\0")]
    [InlineData("C0 control characters", "\u0001\u0002")]
    [InlineData("empty code", "")]
    [InlineData("unterminated bracket", "[")]
    [InlineData("stray close bracket", "]")]
    [InlineData("unterminated quote", "\"")]
    [InlineData("dangling escape", "\\")]
    [InlineData("dangling fill", "*")]
    [InlineData("dangling skip", "_")]
    [InlineData("ten empty sections", ";;;;;;;;;;")]
    [InlineData("truncated locale modifier", "[$")]
    [InlineData("truncated colour modifier", "[Color")]
    [InlineData("five decimal points", "0.0.0.0.0")]
    public void Compilation_is_total_over_arbitrary_UTF_16(string label, string code)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Sections.Length.ShouldBeGreaterThan(0, label);
        compiled.Diagnostics.ShouldNotBeNull(label);
    }

    [Fact]
    public void A_lone_surrogate_is_an_unknown_token_rather_than_a_crash()
    {
        Only(Compile("0\ud800")).Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        Only(Compile("0\ud800")).MessageArgs[0].ShouldBe("0\ud800");
    }

    [Fact]
    public void A_deeply_nonsensical_but_legal_code_still_compiles()
    {
        // Every token type at once, inside the length limit: the point is that nothing here needs a
        // diagnostic, so a tokenizer that over-rejects fails this rather than passing quietly.
        CompiledFormat compiled = Compile("[Red][>=100]_($* #,##0.00_);[Blue](#,##0.00);\"-\"??;@");

        compiled.Diagnostics.ShouldBeEmpty();
        compiled.Sections.Length.ShouldBe(4);
        compiled.HasConditions.ShouldBeTrue();
        compiled.TextSectionIndex.ShouldBe(3);
        compiled.Sections[0].Color.ShouldBe(0xFF0000FFu);
        compiled.Sections[1].Color.ShouldBe(0x0000FFFFu);
        compiled.Sections[0].Tokens.OfType<FillToken>().Single().ShouldBe(new FillToken(' '));
        compiled.Sections[0].Tokens.OfType<SkipToken>().Count().ShouldBe(2);
    }

    /// <summary>
    /// Every code FS-02 §16 pins for a built-in <c>numFmtId</c>, read out of §16's own table rather
    /// than transcribed. These are the codes an ordinary workbook uses, so a tokenizer that
    /// over-rejects shows up here first — and a diagnostic on any of them would mean the engine
    /// warns about a format Excel itself writes by default.
    /// </summary>
    public static TheoryData<string> BuiltInCodes
    {
        get
        {
            string section = Section("## 16. ", "## 17. ");
            var data = new TheoryData<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match pair in BuiltInPair.Matches(section))
            {
                string code = pair.Groups["code"].Value.Replace("&quot;", "\"", StringComparison.Ordinal);
                if (seen.Add(code))
                {
                    data.Add(code);
                }
            }

            return data;
        }
    }

    /// <param name="code">A built-in format code from §16's table.</param>
    [Theory]
    [MemberData(nameof(BuiltInCodes))]
    public void Every_built_in_code_S16_pins_compiles_with_no_diagnostic(string code)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Diagnostics.ShouldBeEmpty(code);
        compiled.Sections.Length.ShouldBeGreaterThan(0, code);
        Array.Exists(compiled.Sections, static section => section.Kind != SectionKind.LiteralOnly)
            .ShouldBeTrue(
                customMessage: $"'{code}' compiled to literal-only sections, so nothing in it renders "
                    + "the value — a placeholder was dropped rather than tokenized.");
    }

    [Fact]
    public void The_built_in_table_this_theory_reads_is_still_there()
    {
        // A row parser that matched nothing would make the theory above vacuous, and §16 is the
        // one table in FS-02 whose codes are load-bearing for every workbook.
        // §16 says so itself, and every printed code is distinct, so the two numbers must agree.
        BuiltInCodes.Count.ShouldBe(36);
        Section("## 16. ", "## 17. ").ShouldContain("**36 ids printed below**");
    }

    private static string Section(string from, string to)
    {
        string document = RepoPaths.Text("docs/FS/FS-02-number-formats.md");
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }

    private static CompiledFormat Compile(string code) =>
        NumberFormatCompiler.Compile(code, CultureSpec.EnUs, date1904: false, Palette);

    private static FormatToken[] Tokens(string code)
    {
        CompiledFormat compiled = Compile(code);
        compiled.Diagnostics.ShouldBeEmpty(code);
        return compiled.Sections[0].Tokens;
    }

    private static FormatDiagnostic Only(CompiledFormat compiled)
    {
        compiled.Diagnostics.Count.ShouldBe(1);
        return compiled.Diagnostics[0];
    }

    private static DateToken SubSecond(CompiledFormat compiled) =>
        compiled.Sections[0].Tokens.OfType<DateToken>()
            .Single(static token => token.Field == DateField.SubSecond);

    private static void ShouldBeTheGeneralSubstitute(CompiledFormat compiled)
    {
        compiled.Sections.Length.ShouldBe(1);
        compiled.Sections[0].Kind.ShouldBe(SectionKind.General);
        compiled.Sections[0].Tokens.ShouldBe([GeneralToken.Instance]);
        compiled.Sections[0].Number.ShouldBeNull();
        compiled.Sections[0].Condition.ShouldBeNull();
        compiled.Sections[0].Color.ShouldBeNull();
        compiled.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);
        compiled.HasConditions.ShouldBeFalse();
        compiled.TextSectionIndex.ShouldBe(CompiledFormat.NoTextSection);
    }
}
