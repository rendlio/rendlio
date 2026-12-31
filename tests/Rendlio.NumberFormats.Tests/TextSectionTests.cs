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
/// say: a code of two text sections, which Excel refuses to load, so that only the shipped reading of it
/// can be asserted (§3: "text values use the first text section"), the degenerate token combinations §12
/// rule 2's closing clause resolves, how long a formatted text may be, and the argument contract.</para>
/// </remarks>
public sealed class TextSectionTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void A_text_value_with_no_text_section_renders_verbatim_and_takes_no_colour()
    {
        // §12 rule 1, and §14: a section that is not General alone keeps its colour to its numbers.
        FormatResult result = Render("[Red]0.00", CellValue.ForText("abc"));

        result.Segments.ShouldBe([new OutText("abc")]);
        result.Class.ShouldBe(ValueClass.Text);
        result.ColorOverride.ShouldBeNull();
        result.NumericHashEligible.ShouldBeFalse();
        result.Diagnostics.ShouldBeEmpty();
    }

    /// <param name="code">A code without a text section.</param>
    /// <param name="coloured">Whether Excel prints a text and a boolean under it in the first section's colour.</param>
    [Theory]
    [InlineData("[Red]General", true)]
    [InlineData("[Red]", true)]
    [InlineData("[Red]General;[Blue]-0;0", true)]
    [InlineData("[Red][>5]General;[Blue]0", true)]
    [InlineData("0;[Red]General", false)]
    [InlineData("[Red]0;-0;General", false)]
    [InlineData("[Red]General\" x\"", false)]
    [InlineData("[Red]\"x \"General", false)]
    [InlineData("[Red]\"lit\"", false)]
    [InlineData("[Red][$-409]General", false)]
    [InlineData("[Red][$-400]General", false)]
    [InlineData("[Red]\"\"General", false)]
    [InlineData("[Red]B1General", false)]
    [InlineData("[Red]B2General", false)]
    [InlineData("[Red][DBNum1]General", true)]
    public void Without_a_text_section_only_a_plain_General_gives_its_colour_to_words(string code, bool coloured)
    {
        // §14, measured in Excel 16.0.20625 on 2026-12-30 and 31. Not through Render: B2 is reported.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
        uint? expected = coloured ? 0xFF0000FFu : null;

        compiled.Sections[0].Color.ShouldBe(code.StartsWith("[Red]", StringComparison.Ordinal) ? 0xFF0000FFu : null, code);
        engine.Format(CellValue.ForText("abc"), compiled).ColorOverride.ShouldBe(expected);
        engine.Format(CellValue.ForBoolean(true), compiled).ColorOverride.ShouldBe(expected);
        engine.Format(CellValue.ForError(ExcelError.NA), compiled).ColorOverride.ShouldBeNull();
    }

    [Theory]
    [InlineData("[Red]@")]
    [InlineData("[Red]\"x \"@")]
    public void A_number_under_a_text_section_alone_takes_no_colour(string code)
    {
        // §14, measured on the same day: 5 under `[Red]@` is in the font's colour, `abc` is red.
        Render(code, CellValue.ForNumber(5)).ColorOverride.ShouldBeNull();
        Render(code, CellValue.ForText("abc")).ColorOverride.ShouldBe(0xFF0000FFu);
        Render(code, CellValue.ForBoolean(true)).ColorOverride.ShouldBe(0xFF0000FFu);
    }

    [Theory]
    [InlineData("@", 1_000, false)]
    [InlineData("General", 1_000, false)]
    [InlineData("0.00", 1_000, false)]
    [InlineData("@\" kg\"", 252, false)]
    [InlineData("@\" kg\"", 253, true)]
    [InlineData("@_-", 254, false)]
    [InlineData("@_-", 255, true)]
    [InlineData("@@", 127, false)]
    [InlineData("@@", 128, true)]

    // Excel 16.0.20625, 31 December 2026: anything beside a bare @ or General counts, also what prints nothing.
    [InlineData("0;-0;0;@", 256, false)]
    [InlineData("0;-0;0;General", 256, false)]
    [InlineData("[Blue]@", 256, true)]
    [InlineData("[Blue]@", 255, false)]
    [InlineData("0;-0;0;[Red]@", 256, true)]
    [InlineData("[$-409]@", 256, true)]
    [InlineData("\"\"@", 256, true)]
    [InlineData("@_)", 256, true)]
    [InlineData("@* ", 256, true)]
    public void A_text_its_format_makes_longer_than_255_characters_is_hashed(string code, int length, bool hashed)
    {
        // Measured: what the format adds to is a formatted value, and Excel prints none that is longer. A skip counts
        // as one character. A text the format leaves as it is prints whole.
        FormatResult result = Render(code, CellValue.ForText(new string('w', length)));

        result.Class.ShouldBe(ValueClass.Text);
        result.NumericHashEligible.ShouldBe(hashed);
        FormatResult.IsTooLong(result.Segments).ShouldBe(hashed || length > 255);
    }

    [Theory]
    [InlineData("@")]
    [InlineData("\"No. \"@")]
    public void A_number_under_a_code_of_text_sections_alone_may_be_hashed(string code)
    {
        FormatResult result = Render(code, CellValue.ForNumber(1234.567));

        result.Segments.ShouldBe([new OutText("1234.567")]);
        result.Class.ShouldBe(ValueClass.Text);
        result.NumericHashEligible.ShouldBeTrue();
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
        // §3: a text value uses the first text section. Excel refuses such a code, so this is the
        // engine's own rule for files another program wrote.
        Render("0;\"first\"@;\"second\"@", CellValue.ForText("x"))
            .Segments.ShouldBe([new OutText("firstx")]);

        // Both text sections leave the numeric list, so one numeric section takes every number.
        Render("\"n\";\"first\"@;\"second\"@", CellValue.ForNumber(1))
            .Segments.ShouldBe([new OutText("n")]);
        Render("\"n\";\"first\"@;\"second\"@", CellValue.ForNumber(-1))
            .Segments.ShouldBe([new OutText("-n")]);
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
