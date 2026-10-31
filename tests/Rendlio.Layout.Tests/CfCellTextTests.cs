using Rendlio.Model;
using Rendlio.NumberFormats;
using EngineValue = Rendlio.NumberFormats.CellValue;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfCellText"/> — FS-04 §5.2's <c>S</c> at the unit: the value-class table, the route it
/// takes to get a number's characters, and the locale it takes it in.
/// </summary>
/// <remarks>
/// The fixture pins what matches; this pins <em>where the characters come from</em>. The two are not
/// the same claim — a hand-rolled General that happened to agree on `2024` and `12` would satisfy
/// every assertion in <c>TextRulesFixtureTests</c> and none of the ones here.
/// </remarks>
public sealed class CfCellTextTests
{
    [Fact]
    public void The_cell_text_of_every_value_class_is_FS_04_5_2s_table()
    {
        // §5.2: "Text → the string; Number → the cached value formatted with the General format,
        // invariant locale, via the FS-02 engine; Boolean → TRUE/FALSE; Error → its literal;
        // Blank → """.
        var text = new CfCellText();

        text.Of(ModelValue.Blank.Instance).ShouldBe(string.Empty);
        text.Of(Text("alpha")).ShouldBe("alpha");
        text.Of(new ModelValue.Number(12)).ShouldBe("12");
        text.Of(new ModelValue.Boolean(true)).ShouldBe("TRUE");
        text.Of(new ModelValue.Boolean(false)).ShouldBe("FALSE");
        text.Of(new ModelValue.Error(CellError.Div0)).ShouldBe("#DIV/0!");
    }

    [Fact]
    public void A_rich_text_cell_reads_as_its_runs_concatenated()
    {
        // FS-01 §5 makes a text cell a list of runs, and §5.2 compares "the string" — so a
        // derivation that took the first run would match `half` and miss `half a loaf`.
        new CfCellText()
            .Of(new ModelValue.Text(new RichText([new RichRun("half ", null), new RichRun("a loaf", null)])))
            .ShouldBe("half a loaf");
    }

    [Fact]
    public void Every_error_kind_reads_as_the_literal_FS_02_13_spells_for_it()
    {
        // §5.2 says "Error → its literal" and stops there; FS-02 §13 is where the literals are,
        // which is why this module keeps no table of its own to drift from that one. Spelled out
        // rather than derived, so this asserts the composition — the ExcelError/CellError mapping
        // included — instead of restating it. A mapping off by one member renders `#N/A` for a
        // `#GETTING_DATA` cell: no warning, no crash, the wrong literal in the match.
        var text = new CfCellText();
        (CellError Kind, string Literal)[] fourteen =
        [
            (CellError.Null, "#NULL!"),
            (CellError.Div0, "#DIV/0!"),
            (CellError.Value, "#VALUE!"),
            (CellError.Ref, "#REF!"),
            (CellError.Name, "#NAME?"),
            (CellError.Num, "#NUM!"),
            (CellError.NA, "#N/A"),
            (CellError.GettingData, "#GETTING_DATA"),
            (CellError.Spill, "#SPILL!"),
            (CellError.Calc, "#CALC!"),
            (CellError.Field, "#FIELD!"),
            (CellError.Connect, "#CONNECT!"),
            (CellError.Blocked, "#BLOCKED!"),
            (CellError.Python, "#PYTHON!"),
        ];

        foreach ((CellError kind, string literal) in fourteen)
        {
            text.Of(new ModelValue.Error(kind)).ShouldBe(literal, kind.ToString());
        }

        // The fifteenth, whose text is data rather than a constant — and the one a mapping that
        // dropped CellValue.Error.Literal would fail on rather than answer wrong.
        text.Of(new ModelValue.Error(CellError.Unknown, "#WHAT!")).ShouldBe("#WHAT!");

        // The census: all fifteen kinds are above, so a sixteenth cannot arrive unnoticed.
        (fourteen.Length + 1).ShouldBe(Enum.GetValues<CellError>().Length);
    }

    [Fact]
    public void The_derivation_is_the_published_format_engine_and_nothing_else()
    {
        // FS-04 §5.2 names the route, not only the answer: "formatted with the General format,
        // invariant locale, via the FS-02 engine". A local General that agreed on today's numbers
        // would pass every other assertion in this file, so the route is asserted directly —
        // through the INTERFACE FS-02 §1 publishes, over an engine this test hands in.
        var spy = new RecordingEngine(new NumberFormatEngine());
        var text = new CfCellText(spy);

        // One compile, at construction: the memo FS-02 §5 describes is the engine's, and asking it
        // to compile General once per cell would be this module paying for a cache it already has.
        (string Code, CultureSpec Culture, bool Date1904, int Palette) compile = spy.Compiles.ShouldHaveSingleItem();
        compile.Code.ShouldBe(BuiltInFormatCodes.General);
        compile.Culture.ShouldBeSameAs(CfCellText.Culture);
        compile.Date1904.ShouldBeFalse();

        // FS-02 §1 refuses a palette of any other length, and General reads none of its entries —
        // so the count is the whole of the contract and it is what this pins.
        compile.Palette.ShouldBe(NumberFormatLimits.LegacyPaletteSize);

        // And every value class goes through Format, including the three §13 resolves without
        // consulting the format code — which is why this module needs no error-literal table.
        spy.Formats.ShouldBe(0);
        foreach (ModelValue value in EveryValueClass())
        {
            text.Of(value);
        }

        spy.Formats.ShouldBe(EveryValueClass().Count);
    }

    [Fact]
    public void The_culture_is_invariant_rather_than_the_engine_default()
    {
        // There is no CultureSpec.Invariant, and CultureSpec.EnUs is the CLI --culture default
        // (FS-02 §1) rather than the invariant locale §5.2 demands. The two agree on the decimal
        // separator today, which is exactly why taking EnUs would be an undetectable coupling: the
        // day that default moved, §5.2 would move with it.
        CfCellText.Culture.DecimalSep.ShouldBe(".");
        CfCellText.Culture.ShouldNotBeSameAs(CultureSpec.EnUs);
        CfCellText.Culture.Bcp47.ShouldNotBe(CultureSpec.EnUs.Bcp47);
    }

    [Fact]
    public void A_comma_decimal_engine_culture_does_not_move_a_CF_text_match()
    {
        // The claim behind the constant above, made falsifiable: the engine really is
        // culture-sensitive here — the same value through the same code under a comma culture
        // writes `2024,5` — and §5.2's derivation is not. So `containsText "4.5"` matches this
        // cell whatever culture the document is being rendered in.
        var engine = new NumberFormatEngine();
        var comma = new CultureSpec(
            "de-DE",
            ",",
            ".",
            [3],
            CultureSpec.EnUs.MonthNames,
            CultureSpec.EnUs.MonthAbbr,
            CultureSpec.EnUs.DayNames,
            CultureSpec.EnUs.DayAbbr,
            "AM",
            "PM");

        engine.Format(
                EngineValue.ForNumber(2024.5),
                engine.Compile(BuiltInFormatCodes.General, comma, date1904: false, Palette))
            .Segments.ShouldBe([new OutText("2024,5")]);

        new CfCellText().Of(new ModelValue.Number(2024.5)).ShouldBe("2024.5");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () => new CfCellText(null!));
        Should.Throw<ArgumentNullException>(static () => new CfCellText().Of(null!));
    }

    /// <summary>One value of every class FS-01 §4.3 admits.</summary>
    private static IReadOnlyList<ModelValue> EveryValueClass() =>
    [
        ModelValue.Blank.Instance,
        Text("alpha"),
        new ModelValue.Number(12),
        new ModelValue.Boolean(true),
        new ModelValue.Error(CellError.Div0),
    ];

    private static ModelValue.Text Text(string text) => new(RichText.Plain(text));

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    /// <summary>
    /// A pass-through <see cref="INumberFormatEngine"/> that records what it was asked for.
    /// </summary>
    /// <remarks>
    /// The decorator is the whole point: it can only see calls that go through FS-02 §1's published
    /// interface, so a derivation that formatted a number any other way would show up here as a
    /// <see cref="Format"/> that never happened.
    /// </remarks>
    private sealed class RecordingEngine(INumberFormatEngine inner) : INumberFormatEngine
    {
        internal List<(string Code, CultureSpec Culture, bool Date1904, int Palette)> Compiles { get; } = [];

        internal int Formats { get; private set; }

        public CompiledFormat Compile(
            string formatCode,
            CultureSpec culture,
            bool date1904,
            IReadOnlyList<uint> palette)
        {
            Compiles.Add((formatCode, culture, date1904, palette.Count));
            return inner.Compile(formatCode, culture, date1904, palette);
        }

        public FormatResult Format(in EngineValue value, CompiledFormat format)
        {
            Formats++;
            return inner.Format(value, format);
        }
    }
}
