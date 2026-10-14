using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §15 — the <c>[$</c> currency-literal <c>-</c> LCID-hex <c>]</c> modifier's semantics: the
/// literal's placement, and rules 1–4 both alone and composed in the order §15 numbers them.
/// </summary>
/// <remarks>
/// <para><b>What is asserted elsewhere, and deliberately not repeated.</b> The modifier's
/// <em>syntax</em> — which spellings are malformed — is <c>NumberFormatCompilerTests</c>'; rule 3's
/// plain misses are there too. That §15.4's snapshot holds the right values is
/// <c>CultureDataTests</c>', and that exactly 26 LCIDs resolve anywhere in the 16-bit space is
/// <c>CultureSnapshotRenderingTests</c>'. <em>Reproducing</em> §18 rows 27, 43 and 44 belongs to
/// <c>spec/fixtures/NUM/locale-lcid</c> and its two drivers; which rows that fixture <em>claims</em>
/// is pinned here, at the bottom, because nothing else pins it. What is left, and is here, is the
/// behaviour of rules 1 and 2 and of every composition between them.</para>
/// <para><b>The FS document is the oracle for the two constants rule 2 ships.</b> §15 rule 2 prints
/// one fixed pattern per system format and FS-02 <b>OPEN-9</b> owns replacing them with measured
/// ones, so the patterns are read out of <c>docs/FS/FS-02-number-formats.md</c> rather than
/// transcribed a second time here — a transcription that fell behind the FS would agree with a
/// module that had fallen behind it too.</para>
/// </remarks>
public sealed class LocaleModifierTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";

    /// <summary>§18 row 27's serial: 2023-01-01, a Sunday.</summary>
    private const double Serial = 44_927;

    /// <summary>The same day at 18:00, so a system <em>time</em> format has a time to show.</summary>
    private const double SerialWithTime = 44_927.75;

    /// <summary>The same day at 06:00 — the AM side of the designator §10.4 picks on the hour.</summary>
    private const double SerialAtSixAm = 44_927.25;

    /// <summary>A backticked span of a §15 rule, in source order.</summary>
    private static readonly Regex Quoted = new(
        @"`(?<span>[^`]*)`",
        RegexOptions.None);

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    // ---- §15's opening paragraph: the currency literal, and the bare `$` ----

    [Fact]
    public void The_currency_literal_is_emitted_verbatim_at_the_modifiers_position()
    {
        // §15: "possibly empty, possibly multi-char, e.g. `USD `". The multi-char case is the one
        // that pins both halves at once — it is emitted whole, and it is emitted where the modifier
        // stood rather than at the front of the section.
        Render("[$USD -409]#,##0.00", 1234.5).Segments.ShouldBe([new OutText("USD 1,234.50")]);

        // The same literal in the middle of a literal-only section (§7 step 11), which is the one
        // section kind whose output is the token walk and nothing else — so its position in the
        // output is its position in the code, with no digit assignment to explain it away.
        Render("\"a\"[$USD -409]\"b\"", 5).Segments.ShouldBe([new OutText("aUSD b")]);

        // Empty, which is the spelling §18 rows 27 and 44 use: nothing is emitted, and no empty
        // literal token is left behind for a later renderer to trip over.
        Compile("[$-409]#,##0.00").Sections[0].Tokens
            .ShouldNotContain(new LiteralToken(string.Empty));
        Render("[$-409]#,##0.00", 1234.5).Segments.ShouldBe([new OutText("1,234.50")]);

        // §15's last sentence: a bare `$` outside a modifier is always a literal — the same
        // character, one position earlier, meaning something entirely different.
        Render("$#,##0.00", 1234.5).Segments.ShouldBe([new OutText("$1,234.50")]);
    }

    // ---- The FS text these rules are implemented from ----

    [Fact]
    public void Rules_1_and_2_are_implemented_with_the_values_S15_prints_for_them()
    {
        // Read before anything is compared to it: a reader that stopped matching §15's rules would
        // make both assertions below vacuous and they would pass.
        string strip = Rule("1. Parse LCID as hex.");
        string system = Rule("2. Special LCIDs:");

        // Rule 1's three load-bearing values. The mask is spelled in the FS and in the scanner; the
        // code and the status are what the diagnostic below has to carry.
        strip.ShouldContain("0xFFFF");
        strip.ShouldContain("low 16 bits");
        strip.ShouldContain("W2103");
        strip.ShouldContain("approximated");

        // Rule 2's two patterns, in the order §15 prints them: the modifier, then what it expands
        // to. These four spans are the whole of what OPEN-9 will replace.
        string[] spans = [.. Quoted.Matches(system).Select(static match => match.Groups["span"].Value)];

        spans[0].ShouldBe("[$-F800]");
        spans[1].ShouldBe(FormatSectionScanner.SystemLongDatePattern);
        spans[2].ShouldBe("[$-F400]");
        spans[3].ShouldBe(FormatSectionScanner.SystemTimePattern);
        system.ShouldContain("engine culture");
        system.ShouldContain("W2110");
        system.ShouldContain("approximated");
        system.ShouldContain("OPEN-9");
    }

    // ---- Rule 1: the high-bit strip ----

    [Fact]
    public void Rule_1_strips_the_high_bits_reports_the_strip_and_hands_the_rest_of_S15_the_low_16()
    {
        // 0x0401 in the high half is a calendar/numeral variant the engine does not implement;
        // 0x0409 in the low half is en-US, which rule 4 then resolves as if it had been written
        // alone. One diagnostic, not two: the strip is reported, the resolution is not a deviation.
        CompiledFormat compiled = Compile("[$-04010409]#,##0.00");

        FormatDiagnostic only = Only(compiled);
        only.Code.ShouldBe(NumberFormatWarnings.BuiltInApproximated);
        only.Kind.ShouldBe(DiagnosticKind.LocaleHighBitsStripped);
        only.Status.ShouldBe(DiagnosticStatus.Approximated);

        // §1 consequence 3: hole values, unformatted. W2103's wording is §16's and takes an id and
        // a code, so this path fills them with what was asked for and what it was approximated with.
        only.MessageArgs.ShouldBe([0x04010409, "[$-0409]"]);

        compiled.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);
        Render("[$-04010409]#,##0.00", 1234.5).Segments.ShouldBe([new OutText("1,234.50")]);

        // And the strip really is a strip rather than a fallback to the engine culture: the same
        // high half over a low half that is NOT the engine culture must render in that culture.
        CompiledFormat german = Compile("[$-04010407]#,##0.00");

        Only(german).Kind.ShouldBe(DiagnosticKind.LocaleHighBitsStripped);
        german.Sections[0].Culture.Bcp47.ShouldBe("de-DE");
        Render("[$-04010407]#,##0.00", 1234.5).Segments.ShouldBe([new OutText("1.234,50")]);
    }

    [Fact]
    public void Rule_1s_boundary_is_the_0xFFFF_S15_writes()
    {
        // The largest LCID that is not stripped, and the smallest that is. Both miss the snapshot,
        // so what separates them is the presence of the W2103 and nothing else.
        CompiledFormat unstripped = Compile("[$-FFFF]0.00");

        Only(unstripped).Code.ShouldBe(NumberFormatWarnings.UnknownLocaleId);
        Only(unstripped).MessageArgs.ShouldBe([0xFFFF, CultureSpec.EnUs.Bcp47]);

        CompiledFormat stripped = Compile("[$-10000]0.00");

        stripped.Diagnostics.Select(static entry => entry.Code)
            .ShouldBe([NumberFormatWarnings.BuiltInApproximated, NumberFormatWarnings.UnknownLocaleId]);
        stripped.Diagnostics[0].MessageArgs.ShouldBe([0x10000, "[$-0000]"]);
    }

    [Fact]
    public void Rule_1_runs_before_rule_3_so_the_miss_is_reported_against_the_stripped_LCID()
    {
        // 0x0463 is a real LCID and is not one of §15.4's 26, so this is rule 1 landing on a rule-3
        // miss. Two diagnostics in §15's own order, and the second names 0x0463 rather than the
        // 32-bit value the modifier wrote — a W2104 quoting an LCID no snapshot could ever carry
        // would send a reader looking for a culture row that cannot exist.
        CompiledFormat compiled = Compile("[$-04010463]#,##0.00");

        compiled.Diagnostics.Select(static entry => entry.Kind)
            .ShouldBe([DiagnosticKind.LocaleHighBitsStripped, DiagnosticKind.UnknownLocaleId]);
        compiled.Diagnostics[0].MessageArgs.ShouldBe([0x04010463, "[$-0463]"]);
        compiled.Diagnostics[1].MessageArgs.ShouldBe([0x0463, CultureSpec.EnUs.Bcp47]);
        compiled.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);
    }

    // ---- Rule 2: the two system formats ----

    /// <param name="code">The system-format modifier.</param>
    /// <param name="pattern">The pattern §15 rule 2 expands it to.</param>
    /// <param name="value">A serial whose rendering the pattern can show.</param>
    /// <param name="expected">What the expansion renders.</param>
    [Theory]
    [InlineData("[$-F800]", FormatSectionScanner.SystemLongDatePattern, Serial, "Sunday, January 01, 2023")]
    [InlineData("[$-F400]", FormatSectionScanner.SystemTimePattern, SerialWithTime, "6:00:00 PM")]
    public void Rule_2_expands_a_system_format_to_exactly_the_program_its_pattern_compiles_to(
        string code,
        string pattern,
        double value,
        string expected)
    {
        CompiledFormat expanded = Compile(code);
        CompiledFormat written = Compile(pattern);

        // The strongest form of "expand to": the section is the one the pattern itself compiles to,
        // token for token — including the 12-hour switch `AM/PM` sets, which is a compile-time flag
        // and not a token. A splice through a second grammar could match the rendering and miss this.
        written.Diagnostics.ShouldBeEmpty(pattern);
        expanded.Sections[0].Tokens.ShouldBe(written.Sections[0].Tokens, code);
        expanded.Sections[0].Kind.ShouldBe(written.Sections[0].Kind, code);
        expanded.Sections[0].TwelveHour.ShouldBe(written.Sections[0].TwelveHour, code);

        FormatDiagnostic only = Only(expanded);
        only.Code.ShouldBe(NumberFormatWarnings.SystemFormatExpanded);
        only.Kind.ShouldBe(DiagnosticKind.SystemFormatExpanded);
        only.Status.ShouldBe(DiagnosticStatus.Approximated);

        // The published wording states its either/or in prose — `[$-{F800|F400}]` — so it declares
        // no hole and this emitter has nothing to pass. FS-02 doubles the braces to say exactly
        // that, and NumberFormatWarningsTests pins the row as formattable with no argument.
        only.MessageArgs.ShouldBeEmpty(code);

        Render(code, value).Segments.ShouldBe([new OutText(expected)], code);
    }

    [Fact]
    public void Rule_2_renders_in_the_engine_culture_and_not_in_a_culture_the_section_selected()
    {
        // "Both in the engine culture" is a claim about which culture, not about en-US: under a
        // de-DE engine culture the same modifier has to produce German names.
        CultureSpec german = ExpectedStrings.Culture("de-DE");

        RenderIn("[$-F800]", Serial, german).Segments
            .ShouldBe([new OutText("Sonntag, Januar 01, 2023")]);

        // And a locale modifier earlier in the same section does not carry into the expansion —
        // which is the half that would silently pass if the rule left the section culture alone.
        Render("[$-407][$-F800]", Serial).Segments
            .ShouldBe([new OutText("Sunday, January 01, 2023")]);
    }

    [Fact]
    public void Rule_2s_expansion_lands_at_the_modifiers_position()
    {
        // §15 gives the modifier a position and this is what the splice reading means: the pattern
        // appears where the modifier stood, with the section's own literals still on either side of
        // it. FS-02 OPEN-9 owns measuring whether Excel instead replaces the rest of the section.
        Render("\"x\"[$-F400]\"y\"", SerialWithTime).Segments
            .ShouldBe([new OutText("x6:00:00 PMy")]);

        // OPEN-9's own shape: `[$-F800]dddd, mmmm dd, yyyy` is the spelling desktop Excel writes,
        // and under the splice reading it prints the long date twice. Reported, never silent.
        FormatResult doubled = Render("[$-F800]" + FormatSectionScanner.SystemLongDatePattern, Serial);

        doubled.Segments.ShouldBe([new OutText("Sunday, January 01, 2023Sunday, January 01, 2023")]);
        Only(Compile("[$-F800]" + FormatSectionScanner.SystemLongDatePattern)).Code
            .ShouldBe(NumberFormatWarnings.SystemFormatExpanded);
    }

    [Fact]
    public void Rule_1_runs_before_rule_2_so_a_high_bit_system_format_still_expands()
    {
        // The third composition §15's rule order implies, and the one no other test reaches: strip
        // 0x1F800 to 0xF800, then expand it. Both losses are reported, in the order they happen.
        CompiledFormat compiled = Compile("[$-1F800]");

        compiled.Diagnostics.Select(static entry => entry.Kind)
            .ShouldBe([DiagnosticKind.LocaleHighBitsStripped, DiagnosticKind.SystemFormatExpanded]);
        compiled.Diagnostics[0].MessageArgs.ShouldBe([0x1F800, "[$-F800]"]);
        compiled.Diagnostics.ShouldAllBe(static entry => entry.Status == DiagnosticStatus.Approximated);

        Render("[$-1F800]", Serial).Segments.ShouldBe([new OutText("Sunday, January 01, 2023")]);
    }

    [Fact]
    public void Rule_2s_expansion_is_S4s_own_tokens_so_S5_step_6_judges_the_section_it_produced()
    {
        // The expansion goes back through the §4 tokenizer rather than through a grammar of its
        // own, so the section it produces is a Date section like any other — and §5 step 6's
        // "digit placeholder in a date section" reaches it. Recorded rather than special-cased:
        // the alternative is a compiled program §7 and §10 both decline to render.
        FormatDiagnostic only = Only(Compile("[$-F800]0.00"));

        only.Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        only.MessageArgs[1].ShouldBe("digit placeholder in a date section");

        // The rejection is the whole report for that code (§5 step 6): the W2110 describes a
        // section the substituted General program does not have.
        Compile("[$-F800]0.00").Sections[0].Kind.ShouldBe(SectionKind.General);
    }

    [Fact]
    public void Rule_1_composes_with_rule_2s_other_system_format_too()
    {
        // The F800 composition is above; F400 is the other half of rule 2, and the pair is what
        // says the strip runs before rule 2's *dispatch* rather than before one branch of it. A
        // strip that only reached the long date would leave `[$-1F400]` a rule-3 miss on 0xF400 —
        // green on every assertion in this file except this one.
        CompiledFormat compiled = Compile("[$-1F400]");

        compiled.Diagnostics.Select(static entry => entry.Kind)
            .ShouldBe([DiagnosticKind.LocaleHighBitsStripped, DiagnosticKind.SystemFormatExpanded]);
        compiled.Diagnostics[0].MessageArgs.ShouldBe([0x1F400, "[$-F400]"]);
        compiled.Diagnostics.ShouldAllBe(static entry => entry.Status == DiagnosticStatus.Approximated);

        Render("[$-1F400]", SerialWithTime).Segments.ShouldBe([new OutText("6:00:00 PM")]);
    }

    // ---- Where §15's clauses meet, and §15 orders nothing ----

    [Fact]
    public void A_currency_literal_and_rule_2s_pattern_share_the_position_literal_first()
    {
        // §15's opening paragraph and rule 2 both put something at "the modifier's position": the
        // currency literal is emitted verbatim there, and the expansion is spliced in there. §15
        // never says which comes first, because it never contemplates one modifier doing both.
        // Shipped order is the syntax's own — literal, then LCID — and it is pinned here rather
        // than left for a reader of the output to discover. Both losses rule 2 reports are still
        // reported: the literal is not one of them.
        Render("[$USD -F800]", Serial).Segments
            .ShouldBe([new OutText("USD Sunday, January 01, 2023")]);

        FormatDiagnostic only = Only(Compile("[$USD -F800]"));
        only.Code.ShouldBe(NumberFormatWarnings.SystemFormatExpanded);
        only.Status.ShouldBe(DiagnosticStatus.Approximated);

        // And through rule 1 as well, which is the deepest composition §15's four rules allow:
        // literal, strip, expand. Two diagnostics, the literal still first in the output.
        Render("[$€-1F400]", SerialWithTime).Segments.ShouldBe([new OutText("€6:00:00 PM")]);
        Compile("[$€-1F400]").Diagnostics.Select(static entry => entry.Kind)
            .ShouldBe([DiagnosticKind.LocaleHighBitsStripped, DiagnosticKind.SystemFormatExpanded]);
    }

    [Fact]
    public void A_locale_modifier_after_a_system_format_still_takes_the_section_culture()
    {
        // The mirror of Rule_2_renders_in_the_engine_culture_…, and the one order where the two
        // disagree. §15 words ONE modifier per section and pins no rule for a second, so this is
        // the section culture's existing last-modifier-wins behaviour reaching an expansion that
        // was spliced in before the second modifier was scanned: rule 2 sets the engine culture
        // affirmatively, and `[$-407]` then overwrites it, so the fixed pattern renders German.
        // Recorded, not endorsed — FS-02 §15 says nothing here, and the note at
        // `FormatSectionScanner.ExpandSystemFormat` is where the choice is argued. A change to it
        // should be a change to this test rather than a silent move in someone's output.
        CompiledFormat compiled = Compile("[$-F800][$-407]");

        compiled.Sections[0].Culture.Bcp47.ShouldBe("de-DE");
        Only(compiled).Code.ShouldBe(NumberFormatWarnings.SystemFormatExpanded);
        Render("[$-F800][$-407]", Serial).Segments
            .ShouldBe([new OutText("Sonntag, Januar 01, 2023")]);

        // The order §15 rule 2 does cover, restated here only so the pair is visible in one place:
        // a modifier BEFORE the expansion does not carry into it.
        Compile("[$-407][$-F800]").Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);
    }

    // ---- Rule 4's boundary, as behaviour ----

    [Fact]
    public void The_last_LCID_S15_4_lists_resolves_and_one_outside_the_set_does_not()
    {
        // 0x041F tr-TR closes §15.4's list of 26 and 0x0463 is not on it, so this is the fixture's
        // 26-versus-27 boundary through the rendering rather than through the table: a comma
        // decimal separator can only have come from a resolved snapshot row.
        CompiledFormat turkish = Compile("[$-41F]#,##0.00");

        turkish.Diagnostics.ShouldBeEmpty();
        turkish.Sections[0].Culture.Bcp47.ShouldBe("tr-TR");
        Render("[$-41F]#,##0.00", 1234.5).Segments.ShouldBe([new OutText("1.234,50")]);

        CompiledFormat unlisted = Compile("[$-0463]#,##0.00");

        Only(unlisted).Kind.ShouldBe(DiagnosticKind.UnknownLocaleId);
        unlisted.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);
        Render("[$-0463]#,##0.00", 1234.5).Segments.ShouldBe([new OutText("1,234.50")]);
    }

    // ---- §15's opening paragraph: the five fields the section culture decides ----

    [Fact]
    public void The_section_cultures_group_sizes_are_the_modifiers_and_not_the_engines()
    {
        // §15's opening paragraph names the five fields the LCID's CultureSpec supplies, and group
        // sizes are the one of them nothing renders through a modifier: CultureSnapshotRenderingTests
        // sweeps all 26 rows through a decimal separator, and NumberSectionRenderingTests drives the
        // sizes through the ENGINE culture. A renderer that read `GroupSizes` off the engine culture
        // while reading `DecimalSep` off the section would be green in both.
        CultureSpec india = ExpectedStrings.Culture("hi-IN");

        // The premise, from the snapshot rather than transcribed: hi-IN is §15.4's one row whose
        // sizes are not en-US's, which is what makes the pair below falsifiable at all.
        india.GroupSizes.SequenceEqual(CultureSpec.EnUs.GroupSizes).ShouldBeFalse(
            "§1 prints \"[3] en-US, [3,2] hi-IN\" as the reason GroupSizes is a list; if the "
            + "snapshot ever agreed on the two, this test would assert nothing.");

        // Same code, same value, one modifier apart — and the engine culture is en-US throughout,
        // so the second grouping can only have come from 0439's row.
        Render("#,##0", 12345678).Segments.ShouldBe([new OutText("12,345,678")]);
        Render("[$-439]#,##0", 12345678).Segments.ShouldBe([new OutText("1,23,45,678")]);
    }

    [Fact]
    public void The_section_cultures_designators_are_the_modifiers_and_not_the_engines()
    {
        // The last of §15's five fields, and the other one no modifier reaches today: §10.4 says
        // `AM/PM` renders "the culture designators", and §15 says which culture that is for a
        // section carrying a modifier. hi-IN's are lowercase where en-US's are not, so the two
        // renderings differ in a character rather than in a separator.
        //
        // The uppercase token spelling on purpose: OPEN-7 is open on what a lowercase `am/pm` token
        // renders and §10.4's shipped sentence covers `AM/PM` outright. What is asserted here is
        // *which culture* the designator came from, so the expectation is read out of the snapshot
        // rather than transcribed — a regenerated CultureData moves this test with it.
        CultureSpec india = ExpectedStrings.Culture("hi-IN");

        india.PmDesignator.ShouldNotBe(CultureSpec.EnUs.PmDesignator);
        india.AmDesignator.ShouldNotBe(CultureSpec.EnUs.AmDesignator);

        Render("h:mm AM/PM", SerialWithTime).Segments
            .ShouldBe([new OutText("6:00 " + CultureSpec.EnUs.PmDesignator)]);
        Render("[$-439]h:mm AM/PM", SerialWithTime).Segments
            .ShouldBe([new OutText("6:00 " + india.PmDesignator)]);

        // Both designators, because §10.4 picks between them on the hour and a section that
        // delivered one from the right culture could still be reading the other from the wrong one.
        Render("[$-439]h:mm AM/PM", SerialAtSixAm).Segments
            .ShouldBe([new OutText("6:00 " + india.AmDesignator)]);
    }

    [Fact]
    public void S15_4s_ar_SA_row_supplies_its_separators_and_leaves_the_digits_Latin()
    {
        // §15.4 gives one row a parenthetical — "ar-SA (numerals kept Latin in M1)" — and §1's
        // culture-snapshot paragraph scopes it: digit shaping is neither snapshotted nor applied,
        // while the separators are snapshotted verbatim like every other row's. Both halves are one
        // rendering, and this is the M1 contract the WI names as "nothing to do here beyond not
        // adding it" — an assertion is what makes *not adding it* observable.
        CultureSpec arabic = ExpectedStrings.Culture("ar-SA");

        FormatResult result = Render("[$-401]#,##0.00", 1234.5);

        result.Segments.ShouldBe(
            [new OutText("1" + arabic.GroupSep + "234" + arabic.DecimalSep + "50")]);

        // The separators above are non-ASCII, so the digits beside them are the whole of the claim:
        // `char.IsDigit` is true of the Arabic-Indic digits too, which is what a shaping step would
        // have produced and what this rules out.
        string text = ((OutText)result.Segments.ShouldHaveSingleItem()).Text;

        text.Where(char.IsDigit).ShouldAllBe(static digit => digit >= '0' && digit <= '9');
        text.Count(char.IsDigit).ShouldBe(6);
    }

    // ---- "the section culture": the modifier's scope is its own section ----

    [Fact]
    public void Each_section_takes_its_own_modifier_and_a_section_without_one_takes_the_engine()
    {
        // §15 says the LCID selects the SECTION culture and §3 gives a code up to four sections, so
        // the word is load-bearing: two modifiers in one code must not collapse to one culture, and
        // a section with no modifier of its own must take "otherwise the engine culture" rather than
        // inherit the section before it. Nothing else in the suite reaches `Sections[1].Culture`.
        CompiledFormat both = Compile("[$-407]#,##0.00;[$-409]#,##0.00");

        both.Diagnostics.ShouldBeEmpty();
        both.Sections[0].Culture.Bcp47.ShouldBe("de-DE");
        both.Sections[1].Culture.ShouldBeSameAs(CultureSpec.EnUs);

        // Through the rendering as well, because a compiled `Culture` no renderer consulted would
        // look identical here. §6 step 2.2: two sections, a negative value takes the second against
        // |v| with no auto minus.
        Render("[$-407]#,##0.00;[$-409]#,##0.00", 1234.5).Segments
            .ShouldBe([new OutText("1.234,50")]);
        Render("[$-407]#,##0.00;[$-409]#,##0.00", -1234.5).Segments
            .ShouldBe([new OutText("1,234.50")]);

        // And the same pair with the two modifiers swapped, which is the half that can fail: 0409
        // is the engine culture, so a second section that had silently kept the engine culture
        // rather than reading its own modifier would be green on every line above. Here the second
        // section is the one that must NOT be en-US.
        CompiledFormat swapped = Compile("[$-409]#,##0.00;[$-407]#,##0.00");

        swapped.Diagnostics.ShouldBeEmpty();
        swapped.Sections[0].Culture.ShouldBeSameAs(CultureSpec.EnUs);
        swapped.Sections[1].Culture.Bcp47.ShouldBe("de-DE");
        Render("[$-409]#,##0.00;[$-407]#,##0.00", 1234.5).Segments
            .ShouldBe([new OutText("1,234.50")]);
        Render("[$-409]#,##0.00;[$-407]#,##0.00", -1234.5).Segments
            .ShouldBe([new OutText("1.234,50")]);

        // The bare second section: en-US, and not the de-DE the section before it selected.
        CompiledFormat bare = Compile("[$-407]#,##0.00;#,##0.00");

        bare.Diagnostics.ShouldBeEmpty();
        bare.Sections[1].Culture.ShouldBeSameAs(CultureSpec.EnUs);
        Render("[$-407]#,##0.00;#,##0.00", -1234.5).Segments.ShouldBe([new OutText("1,234.50")]);
    }

    [Fact]
    public void Rules_1_and_2_run_in_a_section_that_is_not_the_first_one()
    {
        // Both new rules are reached from `ScanLocale`, which the scanner runs once per section —
        // but every assertion above puts the modifier in section 1. A rule wired to the first
        // section's scan would pass all of them and would silently drop the loss it exists to
        // report the moment the modifier moved.
        //
        // Rule 1 in the second section: one diagnostic, from there, naming the same two values.
        CompiledFormat stripped = Compile("#,##0.00;[$-04010407]#,##0.00");

        Only(stripped).Kind.ShouldBe(DiagnosticKind.LocaleHighBitsStripped);
        Only(stripped).MessageArgs.ShouldBe([0x04010407, "[$-0407]"]);
        stripped.Sections[1].Culture.Bcp47.ShouldBe("de-DE");
        Render("#,##0.00;[$-04010407]#,##0.00", -1234.5).Segments
            .ShouldBe([new OutText("1.234,50")]);

        // Rule 2 in the second section: the pattern is spliced into the section that carried the
        // modifier and into no other, and the W2110 is emitted from there. Asserted on the compiled
        // program rather than on a rendering, because §6 step 2.2 would hand this section a negative
        // serial and §10.1 has its own answer for those — one §15 does not reach.
        CompiledFormat expanded = Compile("0.00;[$-F800]");

        Only(expanded).Kind.ShouldBe(DiagnosticKind.SystemFormatExpanded);
        Only(expanded).Status.ShouldBe(DiagnosticStatus.Approximated);
        expanded.Sections[0].Kind.ShouldBe(SectionKind.Number);
        expanded.Sections[1].Kind.ShouldBe(SectionKind.Date);
        expanded.Sections[1].Tokens.ShouldBe(
            Compile(FormatSectionScanner.SystemLongDatePattern).Sections[0].Tokens);
    }

    // ---- §18: which rows this fixture claims, as opposed to whether it reproduces them ----

    /// <summary>
    /// <c>row</c> is an optional field, so a case that loses it keeps rendering the same string and
    /// silently stops being cross-checked against the FS document at all.
    /// </summary>
    /// <remarks>
    /// <para>Measured, not supposed: deleting <c>"row": 27</c> from case 0 of
    /// <c>expected-strings.json</c> leaves this whole assembly <b>green</b>, one theory case lighter
    /// — <c>Fs02WorkedExamplesTests.Every_case_that_claims_a_S18_row_reproduces_it</c> simply has
    /// one fewer row to check — and the count is no tripwire either, because this assembly's
    /// <c>spec/test-assemblies.json</c> floor is 875 against 1363 executed. So the three rows this
    /// work item owes are asserted here as a set, each bound to the code that carries it: dropping a
    /// claim now fails rather than shrinking the sweep.</para>
    /// <para><b>Scoped to this fixture on purpose.</b> The same hole is open for every other NUM
    /// fixture and is filed as its own work item (<c>[discovered:RE-138]</c>, tier-2); a table over
    /// all sixteen belongs there, not in a §15 test class.</para>
    /// </remarks>
    [Fact]
    public void The_fixture_claims_exactly_the_three_S18_rows_this_child_owes()
    {
        ExpectedStringsCase[] cases = ExpectedStrings.Load(NumFixtures.LocaleLcid).Cases;

        // In case order, not sorted: the fixture's README states the three §18 rows come first and
        // in §18's own order, and a set assertion would let them drift out of it unnoticed.
        cases
            .Where(static item => item.Row is not null)
            .Select(static item => (item.Row!.Value, item.FormatCode))
            .ShouldBe(
            [
                (27, "[$-407]dddd, d. mmmm yyyy"),
                (43, "[$€-407]#,##0.00"),
                (44, "[$-409]#,##0.00"),
            ]);
    }

    /// <summary>One numbered rule of §15, from its opening to the end of its line.</summary>
    private static string Rule(string opening) =>
        RepoPaths.Lines(Fs02).Single(line => line.StartsWith(opening, StringComparison.Ordinal));

    private static CompiledFormat Compile(string code) =>
        new NumberFormatEngine().Compile(code, CultureSpec.EnUs, date1904: false, Palette);

    private static FormatResult Render(string code, double value) =>
        RenderIn(code, value, CultureSpec.EnUs);

    private static FormatResult RenderIn(string code, double value, CultureSpec engineCulture)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(
            CellValue.ForNumber(value),
            engine.Compile(code, engineCulture, date1904: false, Palette));
    }

    private static FormatDiagnostic Only(CompiledFormat compiled)
    {
        compiled.Diagnostics.Count.ShouldBe(1, compiled.FormatCode);
        return compiled.Diagnostics[0];
    }
}
