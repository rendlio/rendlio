using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §13 — <c>TRUE</c>/<c>FALSE</c>, the canonical error literals and the blank cell: the three
/// value kinds §2's table marks "bypasses format".
/// </summary>
/// <remarks>
/// <para><b>What is here and what is in the fixture.</b> <c>NUM/bool-error</c> carries §18 rows 45
/// and 46, one cell per canonical literal, an <c>Unknown</c> error and a blank, each under a code
/// chosen to make "the format is ignored" observable; those are not repeated here. This file holds
/// the exhaustiveness §13 asks for that a fixture cannot state — every <see cref="ExcelError"/>
/// member maps to a literal, and no member is left to a default — plus the §17 rule 1 consequence
/// and the argument contract.</para>
/// <para><b>Narrow columns are OPEN-5, and §13 already answers it for M1.</b> "Error values in
/// too-narrow columns: hash, clip, or shrink" — §13's own words are "Narrow-column behaviour is
/// OPEN-5 (M1 default: clip, never hash)", and §17 rule 1 says the same from the other side.
/// This module ships that by returning <c>NumericHashEligible = false</c>, which is the only thing
/// it can decide: the measuring and the clipping are FS-03's. Asserted below so the M1 default is
/// visible in a test rather than only in prose.</para>
/// </remarks>
public sealed class BooleanErrorBlankTests
{
    /// <summary>
    /// FS-01 §4.3's fourteen spelled literals, in that table's order — transcribed here rather than
    /// read from the engine, because a table that agreed with itself would assert nothing.
    /// </summary>
    public static TheoryData<ExcelError, string> Canonical =>
        new()
        {
            { ExcelError.Null, "#NULL!" },
            { ExcelError.Div0, "#DIV/0!" },
            { ExcelError.Value, "#VALUE!" },
            { ExcelError.Ref, "#REF!" },
            { ExcelError.Name, "#NAME?" },
            { ExcelError.Num, "#NUM!" },
            { ExcelError.NA, "#N/A" },
            { ExcelError.GettingData, "#GETTING_DATA" },
            { ExcelError.Spill, "#SPILL!" },
            { ExcelError.Calc, "#CALC!" },
            { ExcelError.Field, "#FIELD!" },
            { ExcelError.Connect, "#CONNECT!" },
            { ExcelError.Blocked, "#BLOCKED!" },
            { ExcelError.Python, "#PYTHON!" },
        };

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    /// <param name="value">The boolean.</param>
    /// <param name="literal">§13's literal for it.</param>
    [Theory]
    [InlineData(true, "TRUE")]
    [InlineData(false, "FALSE")]
    public void A_boolean_renders_its_invariant_literal_whatever_the_code_says(bool value, string literal)
    {
        // §13: "ignoring the format code entirely". Every code below would render something else if
        // it were consulted — a numeric section, a text section, a colour, a literal-only section,
        // a conditional — so the assertion is the ignoring and not just the literal.
        foreach (string code in Codes)
        {
            FormatResult result = Render(code, CellValue.ForBoolean(value));

            result.Segments.ShouldBe([new OutText(literal)], code);
            result.Class.ShouldBe(ValueClass.Boolean, code);
            result.ColorOverride.ShouldBeNull(code);
            result.NumericHashEligible.ShouldBeFalse(code);
            result.Diagnostics.ShouldBeEmpty(code);
        }
    }

    /// <param name="error">The kind.</param>
    /// <param name="literal">FS-01 §4.3's literal for it.</param>
    [Theory]
    [MemberData(nameof(Canonical))]
    public void An_error_renders_its_canonical_literal_whatever_the_code_says(
        ExcelError error,
        string literal)
    {
        foreach (string code in Codes)
        {
            FormatResult result = Render(code, CellValue.ForError(error));

            result.Segments.ShouldBe([new OutText(literal)], code);
            result.Class.ShouldBe(ValueClass.Error, code);
            result.ColorOverride.ShouldBeNull(code);

            // §17 rule 1 and §13: errors are never hashed — OPEN-5's M1 default is clip, which is
            // FS-03's to carry out and this flag's to permit.
            result.NumericHashEligible.ShouldBeFalse(code);
            result.Diagnostics.ShouldBeEmpty(code);
        }
    }

    [Fact]
    public void The_canonical_list_is_every_error_kind_but_Unknown()
    {
        // §13 names "the full FS-01 §4.3 list", so the theory above has to be the whole enum minus
        // the one kind that has no literal. Without this, adding a fifteenth spelled kind to
        // ExcelError would leave it untested and still green.
        Canonical.Select(static row => (ExcelError)row[0]).Order().ShouldBe(
            Enum.GetValues<ExcelError>().Where(static kind => kind != ExcelError.Unknown).Order());
    }

    [Fact]
    public void The_error_kinds_are_value_for_value_FS01s_own_CellError()
    {
        // <see cref="ExcelError"/>'s own summary: the list is spelled in this module because
        // Rendlio.NumberFormats is a leaf library and cannot name Rendlio.Model.CellError (FS-00
        // §4), and "the two enums are value-for-value the same list, in the same order". That is a
        // public claim about the mapping FS-03 has to make when it wires the engine, and nothing
        // measured it. The two pins that exist are each one-sided: ModelRecordTests spells
        // CellError's names in order, and the theory above ties each ExcelError member to its
        // literal BY NAME — so reordering or renumbering ExcelError alone leaves both green while
        // the correspondence is gone.
        //
        // The failure that hides is silent and total. A call site that casts one enum to the other,
        // which is what "value-for-value" invites, would then render `#N/A` for a `#GETTING_DATA`
        // cell: no warning, no crash, the wrong literal in the PDF. Only this project can state the
        // relation — the module under test is on the wrong side of the FS-00 §4 layering to say it
        // about itself.
        Enum.GetNames<ExcelError>().ShouldBe(Enum.GetNames<CellError>());

        // Names in value order agreeing is membership and order; the numbers agreeing is what a
        // cast actually rides on, and an explicit `= 7` on one side would move that alone.
        foreach (string name in Enum.GetNames<ExcelError>())
        {
            ((int)Enum.Parse<ExcelError>(name, ignoreCase: false))
                .ShouldBe((int)Enum.Parse<CellError>(name, ignoreCase: false), name);
        }
    }

    [Fact]
    public void An_Unknown_error_renders_the_source_text_FS01_preserved()
    {
        // §13: "kind Unknown renders the source text preserved by FS-01 (§4.3, W1018)". The carrier
        // is CellValue.Text — the convention §1's value model pins and the driver's value encoding
        // spells as {"kind":"error","error":"Unknown","text":"…"}.
        FormatResult result = Render("0.00", CellValue.ForError(ExcelError.Unknown, "#WHAT!"));

        result.Segments.ShouldBe([new OutText("#WHAT!")]);
        result.Class.ShouldBe(ValueClass.Error);
        result.NumericHashEligible.ShouldBeFalse();
    }

    [Fact]
    public void An_Unknown_error_without_its_source_text_is_a_caller_error()
    {
        // Rendering an empty cell instead would discard the one thing FS-01 §4.3 went out of its way
        // to preserve, and W1018 would have been reported for a literal nothing ever showed.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0.00", CultureSpec.EnUs, date1904: false, Palette);

        Should.Throw<ArgumentException>(
            () => engine.Format(CellValue.ForError(ExcelError.Unknown), compiled))
            .Message.ShouldContain("CellValue.Text");

        // The table itself refuses the same question rather than answering it with a literal. This
        // is the module-INTERNAL invariant — Format resolves both shapes before asking, so reaching
        // either arm means the module asked something it had already answered.
        Should.Throw<InvalidOperationException>(static () => ErrorLiterals.Of(ExcelError.Unknown));
        Should.Throw<InvalidOperationException>(static () => ErrorLiterals.Of((ExcelError)99));
    }

    [Fact]
    public void An_error_kind_outside_the_enum_leaves_the_boundary_as_an_argument_exception()
    {
        // The PUBLIC contract, and it has to match the one Format already sets for the sibling enum
        // on this same argument: an out-of-range Kind is an ArgumentOutOfRangeException naming
        // `value`, so an out-of-range Error is too. A consumer guarding the boundary on `Format`'s
        // documented exception list catches this; an InvalidOperationException escaping from the
        // literal table would not be in that list.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0.00", CultureSpec.EnUs, date1904: false, Palette);

        Should.Throw<ArgumentOutOfRangeException>(
            () => engine.Format(CellValue.ForError((ExcelError)99), compiled))
            .ParamName.ShouldBe("value");

        Should.Throw<ArgumentOutOfRangeException>(
            () => engine.Format(new CellValue((CellValueKind)99, 0, null, ExcelError.Null, false), compiled))
            .ParamName.ShouldBe("value");
    }

    [Fact]
    public void A_blank_cell_renders_nothing_whatever_the_code_says()
    {
        // §2's table and §13: empty output, class Blank. A literal-only section is the case worth
        // stating — `"n/a"` renders `n/a` for a number (§7 step 11) and nothing at all here,
        // because what the section would have decorated is absent.
        foreach (string code in Codes)
        {
            FormatResult result = Render(code, CellValue.Blank);

            result.Segments.ShouldBeEmpty(code);
            result.Class.ShouldBe(ValueClass.Blank, code);
            result.ColorOverride.ShouldBeNull(code);
            result.NumericHashEligible.ShouldBeFalse(code);
            result.Diagnostics.ShouldBeEmpty(code);
        }
    }

    [Fact]
    public void The_literals_are_constants_rather_than_culture_lookups()
    {
        // §13: "invariant, never localised". tr-TR is the hazard that matters — a ToLower()/ToUpper()
        // anywhere on this path would fold the `I` of TRUE to a dotless one.
        // NumberFormatCultureInvarianceTests sweeps every fixture case under both hostile cultures
        // and asserts the *invariance*; this asserts the two literals themselves, which is where
        // §13's word sits. Through the shared HostileCultures helper rather than a local
        // CurrentCulture swap, so this run carries the self-check that stops it passing vacuously if
        // the project ever loses its InvariantGlobalization opt-out.
        HostileCultures.InTurkishCulture(() =>
        {
            Text(Render("0.00", CellValue.ForBoolean(true))).ShouldBe("TRUE");
            Text(Render("0.00", CellValue.ForBoolean(false))).ShouldBe("FALSE");
            Text(Render("0.00", CellValue.ForError(ExcelError.Name))).ShouldBe("#NAME?");
        });
    }

    /// <summary>
    /// §13's "entirely" against codes a bypass kind must ignore whole — eight of them carrying a
    /// section kind this front has not landed yet, which is the consequence <see cref="Codes"/>
    /// cannot show, because every code there renders for a number as well.
    /// </summary>
    /// <remarks>
    /// The ninth is <c>0.00</c>, whose numeric rendering did land (§7), and it is here for the
    /// reason it is in
    /// <see cref="TextSectionTests.A_numeric_only_code_still_renders_a_text_value"/>: it is the
    /// control that says the bypass is §13 ignoring the code, not a staged throw that happened not
    /// to be reached. When the last of the eight lands, that is the row this theory keeps.
    /// </remarks>
    /// <param name="code">A code a bypass kind must ignore entirely — <c>0.00</c> renders for a
    /// number, the other eight are staged.</param>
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
    public void A_numeric_only_code_is_never_reached_by_the_kinds_that_bypass(string code)
    {
        // A boolean in a column formatted `yyyy-mm-dd` is an ordinary workbook, and §13 answers it
        // completely: TRUE, whatever §10 has or has not landed. Reaching the staged throw would fail
        // a conversion FS-02 has a full answer for — the same failure
        // TextSectionTests.A_numeric_only_code_still_renders_a_text_value pins for §12.
        Render(code, CellValue.ForBoolean(true)).Segments.ShouldBe([new OutText("TRUE")], code);
        Render(code, CellValue.ForError(ExcelError.Div0)).Segments.ShouldBe([new OutText("#DIV/0!")], code);
        Render(code, CellValue.Blank).Segments.ShouldBeEmpty(code);
    }

    [Fact]
    public void A_rejected_code_still_renders_the_literal_and_still_reports_its_rejection()
    {
        // §5 step 6 substitutes the General program for a refused code and §13 ignores whichever
        // program it was handed, so the two are independent: the literal renders and W2101 still
        // travels. The report reader sees the refusal; the cell never depended on it.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0@", CultureSpec.EnUs, date1904: false, Palette);

        compiled.Diagnostics.Select(static entry => entry.Code)
            .ShouldBe([NumberFormatWarnings.InvalidFormatCode]);

        FormatResult result = engine.Format(CellValue.ForBoolean(value: false), compiled);

        result.Segments.ShouldBe([new OutText("FALSE")]);
        result.Class.ShouldBe(ValueClass.Boolean);
        result.Diagnostics.ShouldBeEmpty();
    }

    /// <summary>
    /// The codes every bypass case runs under: a numeric section, a coloured text section, a
    /// literal-only section, <c>General</c>, and a conditional. Each would produce something other
    /// than the literal if §13's "entirely" were read as "mostly".
    /// </summary>
    private static IEnumerable<string> Codes =>
    [
        "0.00",
        "[Red]\"x\"@",
        "[Blue]\"n/a\"",
        "General",
        "[>1]0.00",
    ];

    private static string Text(FormatResult result) =>
        ((OutText)result.Segments.ShouldHaveSingleItem()).Text;

    private static FormatResult Render(string code, CellValue value)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
        compiled.Diagnostics.ShouldBeEmpty(code);
        return engine.Format(value, compiled);
    }
}
