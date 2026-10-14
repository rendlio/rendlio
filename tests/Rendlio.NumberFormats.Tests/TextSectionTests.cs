using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §12 — text values, the <c>@</c> placeholder and the numeric-through-text route — driven
/// through the public surface, which is the path FS-03 will call.
/// </summary>
/// <remarks>
/// <para><b>What is here and what is in the fixture.</b> <c>NUM/text-at</c> carries §18 rows 40 and
/// 41 and one case per clause of §12 that a workbook cell can carry, all asserted through the shared
/// expected-strings driver; those are not repeated here. This file holds what a fixture case cannot
/// say: the section shapes <b>OPEN-6</b> leaves unmeasured and which this child therefore ships as
/// §12's own words rather than as a guess, the degenerate token combinations §12 rule 2's closing
/// clause resolves, and the argument contract.</para>
/// <para><b>OPEN-6, and the two questions it owns.</b> "Numeric value through <c>@</c> section: hash
/// on overflow? ordering rules for multiple text sections (<c>0;@;@</c>)". Neither is decided here:
/// overflow is settled by §17 rule 1 the only way this module can settle it — class Text means
/// <c>NumericHashEligible</c> is false, so nothing downstream may hash the cell — and ordering ships
/// as §3's "text values use the first text section", asserted below so the shipped reading is
/// visible. A fixture case for an unpinned ordering would read as a measured expectation, which is
/// why the ordering assertions live here instead.</para>
/// </remarks>
public sealed class TextSectionTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void A_text_value_with_no_text_section_renders_verbatim_and_takes_no_colour()
    {
        // §12 rule 1. No section is selected, so §14 — "the selected section's colour lands in
        // FormatResult.ColorOverride" — has nothing to put there, even though the code names one.
        FormatResult result = Render("[Red]0.00", CellValue.ForText("abc"));

        result.Segments.ShouldBe([new OutText("abc")]);
        result.Class.ShouldBe(ValueClass.Text);
        result.ColorOverride.ShouldBeNull();
        result.NumericHashEligible.ShouldBeFalse();
        result.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_text_value_renders_no_segment_at_all()
    {
        // §18's canonical form carries no empty OutText, on either path into a rendering: verbatim
        // (rule 1) and through an `@` (rule 2) both produce a segment list with nothing in it.
        Render("0.00", CellValue.ForText(string.Empty)).Segments.ShouldBeEmpty();
        Render("@", CellValue.ForText(string.Empty)).Segments.ShouldBeEmpty();

        // …but a literal beside the `@` still emits: what is empty is the substitution, not the
        // section.
        Render("\"[\"@\"]\"", CellValue.ForText(string.Empty)).Segments.ShouldBe([new OutText("[]")]);
    }

    [Fact]
    public void A_text_value_takes_the_first_text_section_when_a_program_has_two()
    {
        // §3: "Text values use the first text section." `0;@;@` is OPEN-6's own example, so this is
        // the shipped reading rather than a measured one — the second section wins, and if the probe
        // finds Excel elsewhere, §3 moves and this assertion moves with it.
        Render("0;\"first\"@;\"second\"@", CellValue.ForText("x"))
            .Segments.ShouldBe([new OutText("firstx")]);

        // The same program's numeric side is not OPEN-6's: §3 removes *both* text sections from the
        // positional list, which leaves one unconditional numeric section for §6 step 2.1 to apply.
        // The negative is what tells that apart from removing only the first. Under that reading
        // the section removed is `"first"@` — `TextSectionIndex` names it — so the list is
        // `["n", "second"@]`, the program is step 2.2, and −1 goes to `"second"@`, which has no
        // renderer §6 can reach. A positive takes `S[0]` either way, which is why the sign is the
        // whole case.
        Render("\"n\";\"first\"@;\"second\"@", CellValue.ForNumber(1))
            .Segments.ShouldBe([new OutText("n")]);
        Render("\"n\";\"first\"@;\"second\"@", CellValue.ForNumber(-1))
            .Segments.ShouldBe([new OutText("n")]);
    }

    [Fact]
    public void A_number_through_a_text_only_program_substitutes_its_General_string()
    {
        // §12 rule 4 and §3: the number becomes its §11 General string, that string substitutes each
        // `@`, and the class is Text — which is what makes it left-aligned and unhashable.
        FormatResult result = Render("@\"/\"@", CellValue.ForNumber(0.000012345));

        result.Segments.ShouldBe([new OutText("1.2345E-05/1.2345E-05")]);
        result.Class.ShouldBe(ValueClass.Text);
        result.NumericHashEligible.ShouldBeFalse();
        result.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void A_conditional_text_only_program_still_takes_rule_4()
    {
        // §3's "if only text sections exist" is a property of the program, and §6's positional list
        // is empty here — there is no S[0] for the condition to be evaluated against. So the
        // condition cannot select anything and rule 4 applies, rather than §6's staged selection.
        Render("[>1]@", CellValue.ForNumber(5)).Segments.ShouldBe([new OutText("5")]);
    }

    [Fact]
    public void The_General_substitution_uses_the_section_culture()
    {
        // §15 makes the section culture the section's, and §11 emits that culture's DecimalSep. The
        // text section is the section, so `[$-407]` moves the point the substitution carries.
        var engine = new NumberFormatEngine();
        FormatResult result = engine.Format(
            CellValue.ForNumber(1234.5),
            engine.Compile("[$-407]@", CultureSpec.EnUs, date1904: false, Palette));

        result.Segments.ShouldBe([new OutText("1234,5")]);
    }

    [Fact]
    public void A_text_section_with_no_at_shows_only_its_literals()
    {
        // §12 rule 2's own example, and its consequence: the value is hidden, not blanked — the
        // class is still Text and the literals are still the cell's display.
        FormatResult result = Render(";;;\"hidden\"", CellValue.ForText("abc"));

        result.Segments.ShouldBe([new OutText("hidden")]);
        result.Class.ShouldBe(ValueClass.Text);
    }

    [Fact]
    public void A_placeholder_in_the_positional_fourth_section_emits_nothing()
    {
        // §3's count table makes the fourth of four sections a text section even without an `@`, so
        // a fourth section carrying digit or date tokens is a text section carrying them — the shape
        // the compiler already assigns to OPEN-6. §12 rule 2 is what this ships: the section shows
        // its literals, and a placeholder with no value to render shows nothing.
        Render("0;0;0;\"[\"0.00\"]\"", CellValue.ForText("abc"))
            .Segments.ShouldBe([new OutText("[.]")]);
        Render("0;0;0;\"<\"yyyy\">\"", CellValue.ForText("abc"))
            .Segments.ShouldBe([new OutText("<>")]);

        // The other two value-rendering tokens §3 can strand in a fourth section, and the reason
        // they are named separately: the walk lists the kinds it silences, so a token missing from
        // that list is not "emits nothing" but the walk's own "a Text section cannot carry a …"
        // throw. The workbook that would hit it is ordinary — one text cell in a column formatted
        // with a four-section code whose last section is scientific or a fraction — and the
        // conversion would fail on it, which is the failure §12 rule 2 has a complete answer for.
        // The decimal point is not silenced and is not meant to be: §4 makes it a character
        // emission, so it lands in the exponent case's `[.]` exactly as it does above.
        Render("0;0;0;\"[\"0.00E+00\"]\"", CellValue.ForText("abc"))
            .Segments.ShouldBe([new OutText("[.]")]);
        Render("0;0;0;\"[\"?/?\"]\"", CellValue.ForText("abc"))
            .Segments.ShouldBe([new OutText("[]")]);
    }

    [Fact]
    public void A_General_token_beside_an_at_renders_for_a_number_and_not_for_text()
    {
        // §4's General row gives the token a position and §11 is a numeric algorithm, so on the
        // §12 rule 4 route the two tokens agree — both emit the same General string. On a text value
        // §11 has no reading and §12 rule 2's "only its literals" is what stands.
        Render("@General", CellValue.ForNumber(5)).Segments.ShouldBe([new OutText("55")]);
        Render("@General", CellValue.ForText("ab")).Segments.ShouldBe([new OutText("ab")]);
    }

    [Fact]
    public void Fills_and_skips_in_a_text_section_break_the_run_the_way_they_do_elsewhere()
    {
        // §12 rule 2: "literals/fills/skips emit normally". Layout resolves both by width (§17), so
        // they cannot be folded into the glyph run beside them.
        Render("_(\"a\"@\"b\"*-", CellValue.ForText("x")).Segments.ShouldBe(
        [
            new OutSkip('('),
            new OutText("axb"),
            new OutFill('-'),
        ]);
    }

    [Fact]
    public void A_percent_and_a_decimal_point_in_a_text_section_emit_their_characters()
    {
        // §4's own rows: a `%` "emits the literal `%` at its position" and a `.` is "emitted as the
        // culture's DecimalSep". Both are character emissions rather than value renderings, which is
        // why they are among §12 rule 2's literals — and the same treatment the literal-only walk
        // already gives them, so one module does not read §4 two ways.
        Render("@%", CellValue.ForText("x")).Segments.ShouldBe([new OutText("x%")]);
        Render("@.", CellValue.ForText("x")).Segments.ShouldBe([new OutText("x.")]);
    }

    [Fact]
    public void A_percent_beside_an_at_scales_no_number_on_the_rule_4_route()
    {
        // The other half of §4's `%` row, and the half a text value cannot reach: the ×100. Rule 4
        // fixes what an `@` emits — "substitute the number's General string (§11)" — and §11 renders
        // the value rather than a hundred times it, so the scaling has nothing to act on and the `%`
        // is the character emission the case above already pins. The production remark beside the
        // token justifies this by a literal-only section showing no value at all, which stopped
        // being the whole story when rule 4 gave a text section a number to show; half a percent
        // reading `50%` is what an inherited ×100 would look like.
        Render("@%", CellValue.ForNumber(0.5)).Segments.ShouldBe([new OutText("0.5%")]);
    }

    [Fact]
    public void The_text_sections_colour_lands_in_the_result()
    {
        // §14 through §12's selection: the colour of the section §12 selected, not of section 1.
        Render("[Blue]0.00;;;[Red]@", CellValue.ForText("x")).ColorOverride.ShouldBe(0xFF0000FFu);
    }

    [Fact]
    public void A_text_value_without_its_characters_is_a_caller_error()
    {
        // CellValue.ForText rejects null, so this shape only arrives from the record constructor.
        // Rendering it as an empty cell would hide a dropped string; §1 makes Text the carrier.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("@", CultureSpec.EnUs, date1904: false, Palette);

        Should.Throw<ArgumentException>(
            () => engine.Format(new CellValue(CellValueKind.Text, 0, null, ExcelError.Null, false), compiled))
            .Message.ShouldContain("CellValue.Text");
    }

    /// <summary>
    /// The codes carrying no text section at all, from a text value's side.
    /// <see cref="NumberFormatEngineTests"/> asserts that eight of these nine throw for a
    /// <em>number</em>, and its remark says a text value renders anyway "because §12 selects for it
    /// without reaching §6" — which is a claim about dispatch order, and worth a test rather than a
    /// sentence.
    /// </summary>
    /// <remarks>
    /// <c>0.00</c> is the ninth, and it is here deliberately: §7 landed, so it is the one row whose
    /// numeric rendering would have succeeded. That makes it the control — without it the theory
    /// could pass because a staged throw happened not to be reached, which is a weaker claim than
    /// §12 rule 1 owning the text value whatever the section kind beside it does.
    /// </remarks>
    /// <param name="code">A code with no text section in it — <c>0.00</c> renders for a number, the
    /// other eight are staged.</param>
    [Theory]
    [InlineData("0.00")]
    [InlineData("0.00E+00")]
    [InlineData("# ?/?")]
    [InlineData("yyyy-mm-dd")]
    [InlineData("[h]:mm")]
    [InlineData("0.0;-0.0")]
    [InlineData("[>=100]\"big\";0")]
    [InlineData("0;0;0")]
    [InlineData("[>1]\"big\"")]
    public void A_numeric_only_code_still_renders_a_text_value(string code)
    {
        // None of these carries a text section, so §12 rule 1 is the whole rendering and no numeric
        // renderer — landed or staged — is ever asked for one. The failure this pins is not
        // cosmetic: a NotImplementedException here would mean one text cell in a date-formatted
        // column takes down the conversion of a workbook that FS-02 has a complete answer for.
        FormatResult result = Render(code, CellValue.ForText("abc"));

        result.Segments.ShouldBe([new OutText("abc")], code);
        result.Class.ShouldBe(ValueClass.Text, code);
        result.NumericHashEligible.ShouldBeFalse(code);
        result.Diagnostics.ShouldBeEmpty(code);
    }

    [Fact]
    public void A_number_through_a_text_only_program_takes_the_first_text_section_too()
    {
        // The other half of OPEN-6's `0;@;@` question. §12 rule 4 says which *string* substitutes
        // and §3 says which *section*, so a text-only program holding two of them takes the first on
        // the numeric route for the same reason a text value does — the reading
        // A_text_value_takes_the_first_text_section_when_a_program_has_two pins from the other side.
        // Shipped as §3's words; if the probe battery finds Excel elsewhere, both assertions move.
        Render("\"first\"@;\"second\"@", CellValue.ForNumber(5))
            .Segments.ShouldBe([new OutText("first5")]);
    }

    [Fact]
    public void A_negative_number_through_a_text_section_carries_the_sign_its_General_string_has()
    {
        // §12 rule 4 substitutes the §11 string and nothing else. §3's "no automatic minus" is a
        // rule about the two-section numeric table, and there is no numeric section here for it to
        // be about — so the minus arrives because §11 put it there, not because a section supplied
        // one. §18 row 41 is this case with the sign the other way.
        Render("\"Qty: \"@", CellValue.ForNumber(-5)).Segments.ShouldBe([new OutText("Qty: -5")]);
    }

    [Fact]
    public void A_rejected_code_carrying_an_at_selects_no_text_section()
    {
        // `0@` is §5 step 3's "@ mixed with digit or date tokens": W2101, and step 6 substitutes the
        // General program — which has no text section, so §12 rule 1 renders the text verbatim. Both
        // halves matter. A refused code must stop selecting, and the refusal must still travel: the
        // compat report says the code was rejected even though the display never depended on it.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0@", CultureSpec.EnUs, date1904: false, Palette);

        compiled.Diagnostics.Select(static entry => entry.Code)
            .ShouldBe([NumberFormatWarnings.InvalidFormatCode]);
        compiled.TextSectionIndex.ShouldBe(CompiledFormat.NoTextSection);

        FormatResult result = engine.Format(CellValue.ForText("abc"), compiled);

        result.Segments.ShouldBe([new OutText("abc")]);
        result.Class.ShouldBe(ValueClass.Text);
        result.Diagnostics.ShouldBeEmpty();
    }

    private static FormatResult Render(string code, CellValue value)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);

        // A text section that rendered only because the code was rejected would prove nothing, so
        // every case here asserts its code compiled cleanly first.
        compiled.Diagnostics.ShouldBeEmpty(code);
        return engine.Format(value, compiled);
    }
}
