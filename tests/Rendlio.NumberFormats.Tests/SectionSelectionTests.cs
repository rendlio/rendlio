using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §6's section-selection algorithm, sub-step by sub-step.
/// </summary>
/// <remarks>
/// <para>The normative assertions are the fixtures — <c>NUM/sections-basic</c> and
/// <c>NUM/conditions</c> carry §18's rows 10, 11, 12, 37, 38 and 39 verbatim through
/// <see cref="ExpectedStringsFixtureTests"/>. This file is the other half: each numbered sub-step in
/// isolation, and the cases no §18 row reaches — the sign a negation would double, the two IEEE
/// operators, negative zero at both count boundaries, and the colour that travels with the section
/// selection actually chose.</para>
/// <para>Everything is asserted through <see cref="INumberFormatEngine.Format"/> rather than against
/// <c>SectionSelector</c>, because selection has no output of its own: what it decides is visible
/// only as the string, the colour and the diagnostics of a formatted cell, and that is the surface a
/// caller has. Each case therefore picks sections that render differently, so the assertion names
/// the section that ran.</para>
/// </remarks>
public sealed class SectionSelectionTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    // ---- §6 step 2: implicit mode ----

    /// <param name="code">The format code.</param>
    /// <param name="value">The cell value.</param>
    /// <param name="expected">The one coalesced text run §18's canonical form expects.</param>
    [Theory]

    // 2.1 — one section takes every value, and §7 step 8 supplies the minus.
    [InlineData("0.0", -5, "-5.0")]
    [InlineData("0.0", 0, "0.0")]
    [InlineData("0.0", 5, "5.0")]

    // 2.2 — `v ≥ 0` is S[0]'s; a negative goes to S[1] as |v| with NO automatic minus, so a section
    // that supplies no sign shows none and one that supplies `-` or `()` shows its own.
    [InlineData("0.0;0.0", -5, "5.0")]
    [InlineData("0.0;-0.0", -5, "-5.0")]
    [InlineData("0.0;(0.0)", -5, "(5.0)")]
    [InlineData("0.0;-0.0", 5, "5.0")]
    [InlineData("\"p\";\"n\"", 0, "p")]

    // 2.3 — three sections split strictly at zero, which a two-section code cannot do.
    [InlineData("\"p\";\"n\";\"z\"", 5, "p")]
    [InlineData("\"p\";\"n\";\"z\"", -5, "n")]
    [InlineData("\"p\";\"n\";\"z\"", 0, "z")]

    // §3: the fourth of four sections is the text section, so the numeric list is the first three.
    [InlineData("\"p\";\"n\";\"z\";@", 0, "z")]
    [InlineData("\"p\";\"n\";\"z\";@", -5, "n")]
    public void Implicit_mode_selects_by_section_count(string code, double value, string expected) =>
        Render(code, value).Segments.ShouldBe([new OutText(expected)]);

    [Fact]
    public void A_two_section_code_hands_the_negative_branch_the_absolute_value()
    {
        // The whole of §6 step 2.2's second half, stated as the difference one code makes: the same
        // `0.0` section renders `5.0` for −5 here and `-5.0` under a one-section code, because only
        // selection negates. An engine that negated AND let §7 step 8 emit its sign would print
        // `-5.0` twice; one that did neither would print `5.0` twice.
        Render("0.0;0.0", -5).Segments.ShouldBe([new OutText("5.0")]);
        Render("0.0", -5).Segments.ShouldBe([new OutText("-5.0")]);
    }

    [Fact]
    public void Negative_zero_is_not_the_negative_branch_at_either_count()
    {
        // §6 step 2.2 tests `v ≥ 0` and step 2.3 tests `v < 0`, both under IEEE comparison, and
        // −0.0 satisfies neither of the negative arms. So the two-section code takes S[0] and the
        // three-section code takes the zero section — and neither shows a minus, because §7's
        // decimal15 canonicalises −0.0 to zero.
        Render("\"p\";\"n\"", -0.0).Segments.ShouldBe([new OutText("p")]);
        Render("\"p\";\"n\";\"z\"", -0.0).Segments.ShouldBe([new OutText("z")]);
        Render("0.0", -0.0).Segments.ShouldBe([new OutText("0.0")]);
    }

    [Fact]
    public void A_text_section_is_removed_from_the_positional_list_before_selection_runs()
    {
        // §3. `[Red]0.0;@` has two sections in the file and one in §6's list, so it is step 2.1 and
        // the minus is automatic. Counting the `@` section would make it step 2.2 and render `5.0`.
        FormatResult result = Render("[Red]0.0;@", -5);

        result.Segments.ShouldBe([new OutText("-5.0")]);
        result.ColorOverride.ShouldBe(0xFF0000FFu);

        // The same reading, one section further along: a code whose only numeric section is the
        // second is still `k = 1`.
        Render("@;0.0", -5).Segments.ShouldBe([new OutText("-5.0")]);
    }

    [Fact]
    public void Every_text_section_leaves_the_positional_list_and_not_only_the_first()
    {
        // §3 says it in the plural — "Text sections are removed from the numeric positional list
        // above" — and then spells the plural out: "every one of them, not only the one a text value
        // takes". §6's input line shuts the same door from the other side: "so no `S[i]` is ever a
        // text section and no sub-step below can select one". So `0;@;@` has three sections in the
        // file and ONE in §6's list: −5 is step 2.1 and §7 step 8 supplies the minus. Removing only
        // the first text section makes it step 2.2, which hands a number to a section §12 owns and
        // §6's input line says is not in the list at all.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0;@;@", CultureSpec.EnUs, date1904: false, Palette);

        // §4 admits the code — the point of the case is that a legal code selects, not that an
        // illegal one is refused — so nothing here rides on §5 step 6's substitute.
        compiled.Diagnostics.ShouldBeEmpty();
        engine.Format(CellValue.ForNumber(-5), compiled).Segments.ShouldBe([new OutText("-5")]);

        // One position further along, where the second text section is also §3's positional fourth:
        // the list is the two numeric sections, so step 2.2 sends 0 to `S[0]` and −5 to `S[1]` as
        // |v| with no automatic minus. Counting the fourth section would make it step 2.3 and select
        // an `@` for the zero.
        Render("0;0;@;@", 0).Segments.ShouldBe([new OutText("0")]);
        Render("0;0;@;@", -5).Segments.ShouldBe([new OutText("5")]);
        Render("0;0;@;@", 5).Segments.ShouldBe([new OutText("5")]);
    }

    [Fact]
    public void A_text_section_ahead_of_the_numeric_one_leaves_the_list_with_its_successor()
    {
        // The case above puts both `@` sections last, so only a negative or a zero tells the two
        // readings apart. Put one FIRST and the shipped rule shows its shape: §3 removes by section
        // kind, not "everything after the first `@`", so the section `TextSectionIndex` names is no
        // more removed than the one it does not name. `@;@;0` therefore has one section in §6's
        // list — the `0` — and every value is step 2.1's, with §7 step 8 supplying the minus.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("@;@;0", CultureSpec.EnUs, date1904: false, Palette);

        // Named at the compiler rather than in this comment: index 0 is the section the reading
        // this case rules out would have removed, and index 1 the one it would have kept.
        compiled.Diagnostics.ShouldBeEmpty();
        compiled.TextSectionIndex.ShouldBe(0);
        compiled.Sections[1].Kind.ShouldBe(SectionKind.Text);

        engine.Format(CellValue.ForNumber(5), compiled).Segments.ShouldBe([new OutText("5")]);
        engine.Format(CellValue.ForNumber(0), compiled).Segments.ShouldBe([new OutText("0")]);

        // −5 is the value worth naming, and it is the one case in this file where the reading ruled
        // out does not throw. Keeping `@`(1) gives the list `["@", "0"]`, which is step 2.2 — and
        // step 2.2 hands the negative branch |v| with no automatic minus, so −5 came back as `5`:
        // a wrong string, silently, with no diagnostic. Every other shape announced itself by
        // reaching a section §6 has no renderer for; this one just printed the wrong number.
        FormatResult negative = engine.Format(CellValue.ForNumber(-5), compiled);
        negative.Segments.ShouldBe([new OutText("-5")]);
        negative.Diagnostics.ShouldBeEmpty();

        // Interleaved, where the surviving numeric section is `S[0]` under either reading and it is
        // the negative that the ruled-out one sent to an `@`.
        Render("@;0;@", -5).Segments.ShouldBe([new OutText("-5")]);
        Render("@;0;@", 5).Segments.ShouldBe([new OutText("5")]);
    }

    [Fact]
    public void A_fourth_section_is_the_text_section_even_when_it_spells_no_at_sign()
    {
        // §3's four-section row makes the fourth section text, and the compiler applies that by
        // position when no section carries `@`. That is what holds §6's positional list at three:
        // step 1.3's search and step 2.3's `S[2]` both rest on `k ≤ 3`, and a fourth numeric section
        // would be a position §6 names no rule for.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            "\"p\";\"n\";\"z\";\"t\"",
            CultureSpec.EnUs,
            date1904: false,
            Palette);

        compiled.Sections.Length.ShouldBe(4);
        compiled.TextSectionIndex.ShouldBe(3);

        // So the numeric list is the first three, and the fourth renders no number at all.
        engine.Format(CellValue.ForNumber(5), compiled).Segments.ShouldBe([new OutText("p")]);
        engine.Format(CellValue.ForNumber(-5), compiled).Segments.ShouldBe([new OutText("n")]);
        engine.Format(CellValue.ForNumber(0), compiled).Segments.ShouldBe([new OutText("z")]);
    }

    [Fact]
    public void A_condition_on_a_text_section_does_not_put_the_code_in_conditional_mode()
    {
        // §6 step 1 asks about S[0] and S[1] of the POSITIONAL list, and §3 has already removed the
        // text section from it — so `[>1]@;0.0` is an implicit one-section code and −5 renders with
        // step 2.1's automatic minus. Asking `CompiledFormat.HasConditions` instead, which is the
        // whole program's answer, would put this in conditional mode: 1.1 would not apply, 1.2 and
        // 1.3 would find nothing later, and the cell would hash.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("[>1]@;0.0", CultureSpec.EnUs, date1904: false, Palette);

        compiled.HasConditions.ShouldBeTrue();
        compiled.TextSectionIndex.ShouldBe(0);

        FormatResult result = engine.Format(CellValue.ForNumber(-5), compiled);
        result.Segments.ShouldBe([new OutText("-5.0")]);
        result.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_section_selected_by_count_hides_the_value()
    {
        // §3: "An empty section (e.g. `0;;` zero section) renders the empty string — the value is
        // hidden". The zero branch is §18 row 12; the negative branch is the same rule and no row.
        Render("0;;", 0).Segments.ShouldBeEmpty();
        Render("0;;", -5).Segments.ShouldBeEmpty();
        Render("0;;", 5).Segments.ShouldBe([new OutText("5")]);
    }

    // ---- §6 step 1: conditional mode ----

    /// <param name="code">The format code.</param>
    /// <param name="value">The cell value.</param>
    /// <param name="expected">The one coalesced text run §18's canonical form expects.</param>
    [Theory]

    // 1.1 — S[0]'s own condition, when it has one.
    [InlineData("[<5]\"low\";[<10]\"mid\"", 3, "low")]
    [InlineData("[>=100]\"big\";0", 100, "big")]

    // 1.2 — else S[1]'s.
    [InlineData("[<5]\"low\";[<10]\"mid\"", 7, "mid")]

    // 1.3 — else the first later section without a condition, which is reached past a conditional
    // S[1] as well as directly.
    [InlineData("[>=100]\"big\";\"other\"", 5, "other")]
    [InlineData("[>=100]\"big\";[<0]\"neg\";\"other\"", 5, "other")]

    // Conditional mode is entered by a condition on EITHER of S[0] and S[1], so a code whose S[1]
    // alone carries one is not implicit: 12 matches S[1] and takes it sign-preserved, where step
    // 2.2 would have sent a positive to S[0].
    [InlineData("0.0;[>10]\"big\"", 12, "big")]
    public void Conditional_mode_walks_step_1s_substeps_in_order(
        string code,
        double value,
        string expected) =>
        Render(code, value).Segments.ShouldBe([new OutText(expected)]);

    [Fact]
    public void An_unconditional_first_section_is_not_step_1_point_3s_fallback()
    {
        // OPEN-21. `0.0;[>100]"big"` on −5: step 1 puts it in conditional mode, 1.1 does not apply
        // (S[0] has no condition), 1.2 fails, and 1.3 searches only LATER sections — so the
        // algorithm arrives at 1.4 even though its parenthetical ("every section conditional") does
        // not describe this code. The literal Else ships and reports; the other reading would render
        // S[0] with no W-code to say the algorithm never selected it.
        FormatResult result = Render("0.0;[>100]\"big\"", -5);

        result.Segments.ShouldBe([new OutFill('#')]);
        result.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.NoConditionalSectionMatched);

        // The matching arm of the same code is unaffected: 200 takes S[1].
        Render("0.0;[>100]\"big\"", 200).Segments.ShouldBe([new OutText("big")]);
    }

    [Fact]
    public void A_text_section_is_not_step_1_point_3s_unconditional_fallback()
    {
        // §3 removes the text section before §6 runs, so `[>5]0;@` is a one-section conditional code
        // and step 1.3 has nothing later to find: an unmatched value hashes. Counting the `@` as a
        // later unconditional section would render 3 through a section §12 owns and §6 never chose.
        FormatResult result = Render("[>5]0;@", 3);

        result.Segments.ShouldBe([new OutFill('#')]);
        result.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.NoConditionalSectionMatched);

        // The matching arm still renders through the numeric section it selected.
        Render("[>5]0;@", 7).Segments.ShouldBe([new OutText("7")]);
    }

    [Fact]
    public void A_second_text_section_is_not_step_1_point_3s_unconditional_fallback_either()
    {
        // The case above, one text section further along — and the shape that needs neither a
        // negative nor a zero to reach a text section, because the condition routes any value.
        // `[<0]0;@;@` on 1234.5: both `@` sections leave the list, so `k = 1`, 1.1 does not match,
        // there is no `S[1]` for 1.2 and nothing later for 1.3 — step 1.4's hash and its W2105.
        // Keeping the second `@` in the list would make it 1.3's "first later unconditional
        // section" and render the value through it. 1234.5 is the first entry of `Rendlio.Fuzz`'s
        // five-value battery on purpose: the `NumberFormatParser` target declares no refusal at all
        // (it declared only the engine's staged NotImplementedException before the FS-02 front's
        // closing work item retired that), so the InvalidOperationException this shape used to raise
        // was — and would still be — an undeclared escape, a nightly `NumberFormatParse` crash
        // waiting on a corpus seed. The target formats whatever the fuzzer hands it and pins no
        // code of its own; what pins one is its unit test, and this is the code
        // `NumberFormatParserTargetTests.No_staged_format_path_is_reachable_from_the_engine_any_more`
        // carries — because that test formats only 1234.5, at which no sign discriminates the two
        // readings and only a condition routes a value to a text section.
        FormatResult result = Render("[<0]0;@;@", 1234.5);

        result.Segments.ShouldBe([new OutFill('#')]);
        result.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.NoConditionalSectionMatched);

        // The matching arm still renders through the numeric section, sign-preserved (step 1.1).
        Render("[<0]0;@;@", -3).Segments.ShouldBe([new OutText("-3")]);
    }

    [Fact]
    public void An_empty_section_reached_by_step_1_point_3_hides_the_value()
    {
        // Step 1.3 takes the first later section without a condition, and §3 makes an empty one
        // render the empty string — so `[>5]0;` hides every value its condition did not match. And
        // silently, deliberately: a section was selected and rendered what §3 says it renders, which
        // is not step 1.4's no-match at all, so there is no W2105 to emit.
        FormatResult result = Render("[>5]0;", 3);

        result.Segments.ShouldBeEmpty();
        result.Diagnostics.ShouldBeEmpty();
        Render("[>5]0;", 7).Segments.ShouldBe([new OutText("7")]);
    }

    /// <param name="code">The format code.</param>
    /// <param name="value">A negative value.</param>
    /// <param name="expected">The rendering, which carries the value's own sign.</param>
    [Theory]

    // 1.1, 1.2 and 1.3, each on a negative value. "In conditional mode the value is never negated
    // by selection", so every one of the three renders with §7 step 8's automatic minus — including
    // the arms whose implicit-mode counterparts would have received |v|.
    [InlineData("[<0]0.0;0.0", -5, "-5.0")]
    [InlineData("[>100]\"big\";[<0]0.0", -5, "-5.0")]
    [InlineData("[>=100]\"big\";0.0", -5, "-5.0")]
    public void Conditional_mode_never_negates(string code, double value, string expected) =>
        Render(code, value).Segments.ShouldBe([new OutText(expected)]);

    [Fact]
    public void Row_37_is_the_unmatched_negative_the_parenthetical_names()
    {
        // §18 row 37, quoted inside §6 step 1.3's own parenthetical. `NUM/conditions` A1 is the
        // normative copy; this is the step's example asserted where the step is tested.
        Render("[>=100]\"big\";0", -3).Segments.ShouldBe([new OutText("-3")]);
    }

    [Fact]
    public void Step_1_point_3s_fallback_keeps_the_sign_at_the_third_position_too()
    {
        // The search runs past a conditional `S[1]`, and what it finds is still applied
        // sign-preserved: −5 matches neither condition, so `S[2]` renders it with §7 step 8's minus.
        // Implicit mode's step 2.3 hands that same position |v|, so this is the one value that tells
        // the two modes apart at the third section.
        Render("[>=100]\"big\";[>=50]\"mid\";0.0", -5).Segments.ShouldBe([new OutText("-5.0")]);

        // Both conditional arms of the same code, so the case cannot be passing by rendering `S[2]`
        // for everything.
        Render("[>=100]\"big\";[>=50]\"mid\";0.0", 100).Segments.ShouldBe([new OutText("big")]);
        Render("[>=100]\"big\";[>=50]\"mid\";0.0", 60).Segments.ShouldBe([new OutText("mid")]);
    }

    /// <param name="operand">The condition operand as the code spells it.</param>
    /// <param name="value">The cell value.</param>
    /// <param name="matched">Whether the first section is expected to be selected.</param>
    [Theory]
    [InlineData("<5", 4.999, true)]
    [InlineData("<5", 5, false)]
    [InlineData("<=5", 5, true)]
    [InlineData("<=5", 5.001, false)]
    [InlineData(">5", 5.001, true)]
    [InlineData(">5", 5, false)]
    [InlineData(">=5", 5, true)]
    [InlineData(">=5", 4.999, false)]
    [InlineData("=5", 5, true)]
    [InlineData("=5", 5.000000000000001, false)]
    [InlineData("<>5", 5, false)]
    [InlineData("<>5", 5.000000000000001, true)]
    [InlineData("<-3", -4, true)]
    [InlineData("<-3", -3, false)]
    [InlineData(">=1E2", 100, true)]
    [InlineData(">=1E2", 99, false)]
    public void Every_operator_compares_the_way_step_3_states(string operand, double value, bool matched) =>
        Render("[" + operand + "]\"hit\";\"miss\"", value)
            .Segments.ShouldBe([new OutText(matched ? "hit" : "miss")]);

    [Fact]
    public void Equality_is_exact_double_equality_rather_than_a_tolerance()
    {
        // §6 step 3: "`=` uses exact double equality". 0.1 + 0.2 is 0.30000000000000004, so it is
        // not 0.3 — the one comparison where a tolerance FS-02 does not state would show up.
        Render("[=0.3]\"eq\";\"ne\"", 0.1 + 0.2).Segments.ShouldBe([new OutText("ne")]);
        Render("[=0.3]\"eq\";\"ne\"", 0.3).Segments.ShouldBe([new OutText("eq")]);

        // And `<>` is `!=` over the same comparison, so it answers the other way on both.
        Render("[<>0.3]\"ne\";\"eq\"", 0.1 + 0.2).Segments.ShouldBe([new OutText("ne")]);
        Render("[<>0.3]\"ne\";\"eq\"", 0.3).Segments.ShouldBe([new OutText("eq")]);
    }

    [Fact]
    public void Exact_double_equality_is_IEEE_equality_rather_than_bit_equality()
    {
        // The other reading of §6 step 3's "exact": under IEEE −0.0 == 0.0, so a `[=0]` section
        // takes a negative zero. Comparing the bit patterns instead — which is what "exact double
        // equality" would mean if it meant identity — sends it to the second section, and the two
        // readings disagree on this one value and no other.
        Render("[=0]\"zero\";0.0", -0.0).Segments.ShouldBe([new OutText("zero")]);

        // `<>` over the same comparison answers the other way, so the negative zero lands on step
        // 1.3's unconditional fallback rather than on the section that names it.
        Render("[<>0]0.0;\"zero\"", -0.0).Segments.ShouldBe([new OutText("zero")]);
    }

    [Fact]
    public void The_condition_reads_the_raw_unscaled_value()
    {
        // §6 step 3: the comparison is on `v`, not on anything §7 steps 2 and 3 produced. Testing
        // the scaled value would pick the second section in both of these — 1.5 is not ≥ 1000 and
        // 50 is not < 1 — so each case fails in the direction its own scaling points.
        Render("[>=1000]0.0,;\"small\"", 1500).Segments.ShouldBe([new OutText("1.5")]);
        Render("[<1]0%;\"big\"", 0.5).Segments.ShouldBe([new OutText("50%")]);
    }

    // ---- §6 step 1.4: the no-match hash ----

    [Fact]
    public void Every_section_conditional_and_none_matched_is_a_hash_fill_and_W2105()
    {
        // §18 row 39, and the whole of §6 step 1.4's stated output.
        FormatResult result = Render("[<5]\"low\";[<10]\"mid\"", 12);

        result.Segments.ShouldBe([new OutFill('#')]);
        result.NumericHashEligible.ShouldBeTrue();

        // §2's biconditional: no section was applied, so none was a date section.
        result.Class.ShouldBe(ValueClass.Number);

        FormatDiagnostic diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Code.ShouldBe(NumberFormatWarnings.NoConditionalSectionMatched);
        diagnostic.Kind.ShouldBe(DiagnosticKind.NoConditionalSectionMatched);

        // §1 consequence 1: the path grades no NUM feature, so the warning is its whole report entry.
        diagnostic.Status.ShouldBeNull();
    }

    [Fact]
    public void The_no_match_diagnostic_carries_the_value_and_the_code_the_template_prints()
    {
        // §1 consequence 3: the hole VALUES, unformatted and in the published order. The double
        // travels as a double because the report's message table formats under the invariant culture
        // on purpose, and the code travels because the template quotes it.
        FormatDiagnostic diagnostic = Render("[<5]\"low\";[<10]\"mid\"", 12)
            .Diagnostics.ShouldHaveSingleItem();

        diagnostic.MessageArgs.Count.ShouldBe(2);
        diagnostic.MessageArgs[0].ShouldBe(12d);
        diagnostic.MessageArgs[1].ShouldBe("[<5]\"low\";[<10]\"mid\"");

        // And the pair renders the wording FS-02 publishes, through the real report table — §1
        // consequence 2's adapter, built here from the published rows exactly as a referencing
        // project would build it.
        var table = WarningMessageTable.Create(
        [
            .. NumberFormatWarnings.Rows.Select(
                static row => new WarningMessageDefinition(row.Code, row.Template)),
        ]);

        table.Format(diagnostic.Code, diagnostic.MessageArgs)
            .ShouldBe("Value 12 matched no conditional section in '[<5]\"low\";[<10]\"mid\"'; cell hashed");
    }

    [Fact]
    public void A_no_match_hash_carries_no_colour_override()
    {
        // §14 puts "the selected section's colour" into ColorOverride and step 1.4 selects none, so
        // a program whose every section carries one still has none to hand on. §14's "fills and the
        // `#` hash fill included" is §17 rule 4's too-narrow hash, which replaces a rendering that
        // did select a section. What Excel prints for this path, colour included, is OPEN-3.
        Render("[Red][<5]0;[Blue][<10]0", 12).ColorOverride.ShouldBeNull();
    }

    [Fact]
    public void A_single_conditional_section_that_does_not_match_is_still_step_1_point_4()
    {
        // §6 step 1 needs only ONE conditional section to enter conditional mode, and with `k = 1`
        // there is no later section for step 1.3 — so a lone unmatched condition hashes rather than
        // falling back to itself.
        Render("[>=100]0.0", 5).Segments.ShouldBe([new OutFill('#')]);
        Render("[>=100]0.0", 100).Segments.ShouldBe([new OutText("100.0")]);
    }

    // ---- what travels with the selection ----

    [Fact]
    public void The_colour_that_lands_in_the_result_is_the_selected_sections_own()
    {
        // §14: "The selected section's colour lands in FormatResult.ColorOverride". So a two-section
        // code with two colours answers differently per branch, and a section with none clears it
        // rather than inheriting S[0]'s.
        Render("[Red]0.0;[Blue]-0.0", 5).ColorOverride.ShouldBe(0xFF0000FFu);
        Render("[Red]0.0;[Blue]-0.0", -5).ColorOverride.ShouldBe(0x0000FFFFu);
        Render("[Red]0.0;-0.0", -5).ColorOverride.ShouldBeNull();

        // The same in conditional mode, where the section that matched is the one that speaks.
        Render("[Red][<5]0.0;[Blue][<10]0.0", 7).ColorOverride.ShouldBe(0x0000FFFFu);
    }

    [Fact]
    public void A_General_section_renders_the_value_selection_handed_it()
    {
        // §11 is a section kind like any other, so §6 step 2.2 sends the negative branch |v| and
        // General renders that. Nothing here is General-specific; it is the one kind besides Number
        // that shows the value at all, so it is the second witness that selection negates.
        Render("General;General", -5).Segments.ShouldBe([new OutText("5")]);
        Render("General", -5).Segments.ShouldBe([new OutText("-5")]);
    }

    [Fact]
    public void A_rejected_code_selects_the_substitute_programs_only_section()
    {
        // §5 step 6 replaces the whole program with the one-section General substitute, so selection
        // sees `k = 1` whatever the rejected code's own section count was — and the substitute is
        // unconditional, so it never reaches step 1.4.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            "[>1]0;0;[<0]0",
            CultureSpec.EnUs,
            date1904: false,
            Palette);

        compiled.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        engine.Format(CellValue.ForNumber(-5), compiled).Segments.ShouldBe([new OutText("-5")]);
    }

    [Fact]
    public void The_compiled_program_carries_the_code_it_was_compiled_from()
    {
        // §5: the code is the cache key's first component, and W2105's template quotes it. A
        // rejected code's substitute carries the code the workbook wrote rather than `General`,
        // because that is the string a report entry has to name.
        var engine = new NumberFormatEngine();

        engine.Compile("0.0;-0.0", CultureSpec.EnUs, date1904: false, Palette)
            .FormatCode.ShouldBe("0.0;-0.0");
        engine.Compile("0;0;0;0;0", CultureSpec.EnUs, date1904: false, Palette)
            .FormatCode.ShouldBe("0;0;0;0;0");
        engine.Compile(new string('0', 300), CultureSpec.EnUs, date1904: false, Palette)
            .FormatCode.ShouldBe(new string('0', 300));
    }

    // ---- §3's exclusion as a property, over every arrangement rather than the known shapes ----

    /// <summary>
    /// The premise the engine's render dispatch rests on: §6 selects no text section, from any
    /// arrangement of them, at any value.
    /// </summary>
    /// <remarks>
    /// <para>The four facts above this one — a text section leaving the list, every text section
    /// leaving it, and neither the first nor the second serving as step 1.3's unconditional
    /// fallback — are the shapes RE-309 was found at, each pinned by the code that found it. This
    /// is the same claim without a shape: build every code of one to four sections over an alphabet
    /// that spells a text section, a numeric one, a conditional one, a literal-only one and an
    /// empty one, and render each over values that reach every arm of §6 — a positive, a negative,
    /// both zeros, and one no condition in the alphabet matches.</para>
    /// <para><b>What a failure here is.</b> Text is the one <see cref="SectionKind"/> the dispatch
    /// in <c>NumberFormatEngine</c> has no arm for, so §6 handing it one is the whole of how that
    /// dispatch's default arm becomes reachable — and it now throws an
    /// <see cref="InvalidOperationException"/> saying §6 cannot select the kind, which a selection
    /// that just did would make a false statement as well as a crash. It is also an undeclared
    /// escape from <c>fuzz-numfmt</c>, whose declared-refusal set is empty: a nightly AFL crash
    /// waiting on a corpus seed of the shape, which is exactly how RE-309 would have surfaced if a
    /// seed had reached it first. Asserted over the arrangements rather than only at the codes
    /// those four pin, because the defect was never about a particular code — it was about which
    /// sections §3 removes, and a reading that removes the wrong subset fails at some arrangement,
    /// not necessarily at one somebody thought to write down. Measured: a reading under which text
    /// sections leave the list only in two- and three-section programs is caught here and missed by
    /// three of the four.</para>
    /// </remarks>
    [Fact]
    public void Section_6_selects_no_text_section_from_any_arrangement_of_them()
    {
        // `@` and `"t"@` are text by content (§3); `;;;` positions a fourth section, which is text
        // by position whatever it spells. The rest are what a text section can sit among.
        string[] alphabet = ["@", "\"t\"@", "0.0", "[<0]0.0", "\"n/a\"", string.Empty];

        // Every arm of §6: 2.1/2.2/2.3 by sign, step 3's `[<0]` matched and unmatched, and negative
        // zero, which §6 sends to the non-negative arm at both section counts.
        double[] values = [5, -5, 0, -0.0, 1234.5];

        var engine = new NumberFormatEngine();
        int asserted = 0;

        foreach (string code in Arrangements(alphabet))
        {
            if (!code.Contains('@', StringComparison.Ordinal) && code.Count(static c => c == ';') < 3)
            {
                // No text section to select — neither by content nor by §3's fourth position — so
                // the code says nothing about this property and only costs time.
                continue;
            }

            // Compile is inside the guard for the same reason Format is: §5 step 6 answers a
            // grammar violation with W2101 and the substituted General program, so it has no throw
            // to make either, and `fuzz-numfmt` declares neither. (The one code the FS does refuse
            // outright is the empty one — argument validation, not a format decision — and the
            // filter above has already let it past.)
            CompiledFormat compiled = Should.NotThrow(
                () => engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette),
                customMessage: $"'{code}' throws out of Compile.");

            // §12 rule 4 routes an all-text program without consulting §6 at all, and that routing
            // is TextSectionTests'. Counting those as evidence here would let the sweep look large
            // while asserting the property over fewer codes than it appears to.
            bool everySectionIsText = compiled.Sections.All(
                static section => section.Kind == SectionKind.Text);

            foreach (double value in values)
            {
                FormatResult result = Should.NotThrow(
                    () => engine.Format(CellValue.ForNumber(value), compiled),
                    customMessage: FormattableString.Invariant($"'{code}' over {value}"));

                // §2's biconditional reads the applied section back out: only a text section gives a
                // number class Text, and §6 never applies one. `NumericHashEligible` is the same
                // decision from the other side — §17 rule 1 hashes class Number or Date and never
                // class Text — so a selection that reached the text section would have to lie about
                // both to pass, and it is the pair that says which section ran when the string alone
                // cannot.
                if (!everySectionIsText)
                {
                    result.Class.ShouldNotBe(
                        ValueClass.Text,
                        customMessage: FormattableString.Invariant(
                            $"§6 applied a text section to {value} under '{code}'. §3 removes every ")
                            + "text section from the positional list before §6 runs, so no walk of "
                            + "that list can yield one — and NumberFormatEngine's dispatch has no "
                            + "arm for the kind.");
                    asserted++;
                }
            }
        }

        // Non-vacuity, counted where the property is asserted rather than where the loop runs: a
        // filter or a compile change that quietly left only all-text programs behind would still
        // render thousands of cells while saying nothing about §6 at all.
        asserted.ShouldBeGreaterThan(1000);
    }

    /// <summary>Every format code of one to four sections over an alphabet of section spellings.</summary>
    /// <param name="alphabet">The section spellings.</param>
    /// <returns>The codes, shortest first.</returns>
    private static IEnumerable<string> Arrangements(IReadOnlyList<string> alphabet)
    {
        IEnumerable<string[]> tuples = [.. alphabet.Select(static section => new[] { section })];

        for (int length = 1; length <= 4; length++)
        {
            foreach (string[] tuple in tuples)
            {
                yield return string.Join(';', tuple);
            }

            if (length < 4)
            {
                tuples = [.. tuples.SelectMany(tuple => alphabet.Select(section => (string[])[.. tuple, section]))];
            }
        }
    }

    private static FormatResult Render(string code, double value)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(
            CellValue.ForNumber(value),
            engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette));
    }
}
