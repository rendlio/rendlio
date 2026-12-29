using System.Globalization;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The engine's public surface: argument validation, the literal-only rendering this child
/// implements, and the staged paths that name the FS-02 section still to land.
/// </summary>
public sealed class NumberFormatEngineTests
{
    /// <summary>
    /// The codes <see cref="One_engine_renders_every_value_kind_identically_from_every_thread"/>
    /// crosses with every value kind: a literal-only section, <c>General</c>, and two text sections.
    /// All four have a reading for each of §2's five kinds, which a code with several numeric
    /// sections would not while §6's selection is staged.
    /// </summary>
    private static readonly string[] EveryKindCodes = ["\"n/a\"", "General", "\"--\"@\"--\"", "[Red]@"];

    /// <summary>One value per row of §2's table, plus §13's <c>Unknown</c> error.</summary>
    private static readonly CellValue[] EveryKindValues =
    [
        CellValue.ForNumber(1234.5),
        CellValue.ForText("abc"),
        CellValue.ForBoolean(true),
        CellValue.ForError(ExcelError.Div0),
        CellValue.ForError(ExcelError.Unknown, "#WHAT!"),
        CellValue.Blank,
    ];

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void Compile_validates_its_arguments()
    {
        var engine = new NumberFormatEngine();

        Should.Throw<ArgumentNullException>(() => engine.Compile(null!, CultureSpec.EnUs, false, Palette));
        Should.Throw<ArgumentNullException>(() => engine.Compile("0", null!, false, Palette));
        Should.Throw<ArgumentNullException>(() => engine.Compile("0", CultureSpec.EnUs, false, null!));

        // §1 takes the resolved 56-entry legacy palette, so a shorter one is a caller error rather
        // than something to work around — [Color56] would otherwise index past the end.
        Should.Throw<ArgumentException>(() => engine.Compile("0", CultureSpec.EnUs, false, [.. Palette.Take(55)]));
        Should.Throw<ArgumentException>(() => engine.Compile("0", CultureSpec.EnUs, false, []));
        engine.Compile("[Color56]0", CultureSpec.EnUs, false, Palette)
            .Sections[0].Color.ShouldBe(Palette[55]);
    }

    [Fact]
    public void Format_validates_its_arguments() =>
        Should.Throw<ArgumentNullException>(
            static () => new NumberFormatEngine().Format(CellValue.ForNumber(1), null!));

    [Fact]
    public void A_literal_only_section_emits_its_literals_and_hides_the_value()
    {
        // §7 step 11. The value is 1234.5 and appears nowhere in the output.
        FormatResult result = Render("\"n/a\"", CellValue.ForNumber(1234.5));

        result.Segments.ShouldBe([new OutText("n/a")]);
        result.Class.ShouldBe(ValueClass.Number);
        result.ColorOverride.ShouldBeNull();
        result.Diagnostics.ShouldBeEmpty();

        // §2's biconditional makes it a Number, and §1 makes every Number rendering hash-eligible.
        result.NumericHashEligible.ShouldBeTrue();
    }

    [Fact]
    public void Adjacent_literal_runs_are_coalesced_into_one_segment()
    {
        // §18's canonical form: segment equality is over coalesced OutText, so the engine returns
        // the canonical shape rather than leaving every fixture to normalise it.
        Render("\"a\"\\b\"c\"", CellValue.ForNumber(1)).Segments.ShouldBe([new OutText("abc")]);
    }

    [Fact]
    public void A_fill_or_a_skip_breaks_a_literal_run_because_layout_resolves_it_by_width()
    {
        FormatResult result = Render("\"a\"*-\"b\"_)\"c\"", CellValue.ForNumber(1));

        result.Segments.ShouldBe(
        [
            new OutText("a"),
            new OutFill('-'),
            new OutText("b"),
            new OutSkip(')'),
            new OutText("c"),
        ]);
    }

    [Fact]
    public void A_decimal_point_without_a_placeholder_prints_the_integer_digits_before_it()
    {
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
            CellValue.ForNumber(1),
            engine.Compile("\"a\".\"b\"", comma, date1904: false, Palette))
            .Segments.ShouldBe([new OutText("a1,b")]);
    }

    [Fact]
    public void A_percent_in_a_literal_only_section_emits_its_literal_and_scales_nothing()
    {
        // §4: the `%` emits at its position. There is no value on show for its ×100 to reach.
        Render("\"a\"%", CellValue.ForNumber(1234.5)).Segments.ShouldBe([new OutText("a%")]);
    }

    [Fact]
    public void An_empty_section_renders_nothing_at_all()
    {
        // §3: an empty section renders the empty string — the value is hidden, not shown as blank.
        FormatResult result = Render("0;", CellValue.ForNumber(-1234.5));

        result.Segments.ShouldBeEmpty();
        result.Class.ShouldBe(ValueClass.Number);

        // The empty code is General, and so is a section of nothing but a colour.
        Render(string.Empty, CellValue.ForNumber(1234.5)).Segments.ShouldBe([new OutText("1234.5")]);
        Render("0;[Red]", CellValue.ForNumber(-1234.5)).Segments.ShouldBe([new OutText("1234.5")]);
    }

    [Fact]
    public void The_selected_sections_colour_lands_in_the_result()
    {
        // §14: layout writes TextRun.rgba = ColorOverride ?? fontColor.
        Render("[Red]\"n/a\"", CellValue.ForNumber(1)).ColorOverride.ShouldBe(0xFF0000FFu);
        Render("[Color3]\"n/a\"", CellValue.ForNumber(1)).ColorOverride.ShouldBe(Palette[2]);
    }

    /// <summary>
    /// The staged paths, and there are none left. Every section kind §6 can select now renders, so
    /// what this used to assert — that an unbuilt path throws naming the FS-02 section that lands it
    /// — has no subject any more: §8's scientific and §9's fraction were the last two to land.
    /// </summary>
    /// <remarks>
    /// <para><c>General</c>, <c>Scientific</c>, <c>Fraction</c> and <c>Elapsed</c> were on this list
    /// and are not any more: §11, §8, §9 and §10.5 landed, so those sections render.
    /// <see cref="GeneralAlgorithmTests"/>, <see cref="ScientificSectionRenderingTests"/>,
    /// <see cref="FractionSectionRenderingTests"/> and <see cref="ElapsedRenderingTests"/> own them,
    /// and the fact that nothing here throws is what says the staged paths are gone rather than
    /// moved.</para>
    /// <para>So were <c>0.0;-0.0</c>, <c>[&gt;=100]"big";0</c> and <c>0;0;0</c>, which stood for the
    /// three §6 selection shapes: §6 landed, and <see cref="SectionSelectionTests"/> owns it. So did
    /// <c>@</c> — §12 landed, <see cref="TextSectionTests"/> owns it — and with it the whole
    /// value-kind theory that used to sit below: §13's three kinds render, so there is no
    /// unimplemented value kind left to name.</para>
    /// <para>Nothing remains. §7's rendering landed with <see cref="NumberSectionRenderer"/>, §8's
    /// with <see cref="ScientificSectionRenderer"/>, §9's with
    /// <see cref="FractionSectionRenderer"/>, §10.1–§10.4's with the date renderer and
    /// §10.5–§10.6's with the elapsed one. So the theory that named a staged section becomes the
    /// fact that none is staged — the same turn
    /// <see cref="Every_value_kind_FS02_S2_admits_now_renders"/> took when §13 landed. The engine's
    /// <c>Owner</c>/<c>Staged</c> scaffolding was unreachable from every kind once the last
    /// renderer landed, and the front's closing work item deleted it: the dispatch's default arm
    /// now says §6 cannot select the kind rather than that the kind is staged, and
    /// <c>Fs02BatteryAuditTests.No_staging_stub_remains_in_the_number_formats_module</c> greps the
    /// module's source so it cannot come back.</para>
    /// </remarks>
    [Fact]
    public void Every_section_kind_FS02_admits_now_renders()
    {
        var engine = new NumberFormatEngine();

        foreach (SectionKind kind in Enum.GetValues<SectionKind>())
        {
            // One single-section code per kind, driven off the enum so a kind added later cannot
            // slip through unrendered. §12 selects a text section without reaching §6, which is why
            // that row carries a text value where the rest carry a number.
            (string code, CellValue value) = kind switch
            {
                SectionKind.Number => ("0.00", CellValue.ForNumber(1)),
                SectionKind.Scientific => ("0.00E+00", CellValue.ForNumber(1)),
                SectionKind.Fraction => ("# ?/?", CellValue.ForNumber(1)),
                SectionKind.Date => ("yyyy-mm-dd", CellValue.ForNumber(1)),
                SectionKind.Elapsed => ("[h]:mm", CellValue.ForNumber(1)),
                SectionKind.Text => ("@", CellValue.ForText("abc")),
                SectionKind.General => ("General", CellValue.ForNumber(1)),
                SectionKind.LiteralOnly => ("\"n/a\"", CellValue.ForNumber(1)),
                _ => throw new InvalidOperationException($"No code stands for {kind}."),
            };

            CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);

            compiled.Sections[0].Kind.ShouldBe(kind, code);
            engine.Format(value, compiled).ShouldNotBeNull(code);
        }
    }

    [Fact]
    public void Every_value_kind_FS02_S2_admits_now_renders()
    {
        // The staged value-kind path is gone rather than narrowed: §2's table has five rows and each
        // one produces a result. A sixth — a kind cast in from outside the enum — is a caller error,
        // and saying so is what keeps the switch from acquiring a silent default later.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("\"n/a\"", CultureSpec.EnUs, date1904: false, Palette);

        foreach (CellValueKind kind in Enum.GetValues<CellValueKind>())
        {
            CellValue cell = kind switch
            {
                CellValueKind.Text => CellValue.ForText("abc"),
                CellValueKind.Boolean => CellValue.ForBoolean(true),
                CellValueKind.Error => CellValue.ForError(ExcelError.Div0),
                CellValueKind.Number => CellValue.ForNumber(1),
                _ => CellValue.Blank,
            };

            engine.Format(cell, compiled).ShouldNotBeNull(kind.ToString());
        }

        Should.Throw<ArgumentOutOfRangeException>(
            () => engine.Format(new CellValue((CellValueKind)99, 0, null, ExcelError.Null, false), compiled));
    }

    [Fact]
    public void The_cell_value_factories_build_the_kinds_they_name()
    {
        CellValue.Blank.Kind.ShouldBe(CellValueKind.Blank);
        CellValue.ForNumber(1.5).ShouldBe(new CellValue(CellValueKind.Number, 1.5, null, ExcelError.Null, false));
        CellValue.ForText("x").Text.ShouldBe("x");
        CellValue.ForBoolean(true).Boolean.ShouldBeTrue();
        CellValue.ForError(ExcelError.Div0).Error.ShouldBe(ExcelError.Div0);
        CellValue.ForError(ExcelError.Unknown, "#WHAT!").Text.ShouldBe("#WHAT!");
        Should.Throw<ArgumentNullException>(static () => CellValue.ForText(null!));
    }

    [Fact]
    public void The_engine_culture_default_is_the_committed_en_US_snapshot()
    {
        // §1: the engine never reads OS/ICU culture data at run time. These values come from the
        // committed CultureData.g.cs rather than from a CultureInfo lookup, so a host with a
        // different ICU version cannot move them; CultureDataTests owns the rest of the snapshot,
        // this pins the row the engine falls back to when no [$…-LCID] modifier is present.
        CultureSpec.EnUs.ShouldBeSameAs(CultureData.EngineDefault);
        CultureSpec.EnUs.Bcp47.ShouldBe("en-US");
        CultureSpec.EnUs.DecimalSep.ShouldBe(".");
        CultureSpec.EnUs.GroupSep.ShouldBe(",");
        CultureSpec.EnUs.GroupSizes.ShouldBe([3]);
        CultureSpec.EnUs.MonthNames.Length.ShouldBe(12);
        CultureSpec.EnUs.MonthNames[0].ShouldBe("January");
        CultureSpec.EnUs.MonthAbbr.Length.ShouldBe(12);
        CultureSpec.EnUs.MonthAbbr[11].ShouldBe("Dec");
        CultureSpec.EnUs.DayNames.Length.ShouldBe(7);
        CultureSpec.EnUs.DayNames[0].ShouldBe("Sunday");
        CultureSpec.EnUs.DayAbbr.Length.ShouldBe(7);
        CultureSpec.EnUs.DayAbbr[6].ShouldBe("Sat");
        CultureSpec.EnUs.AmDesignator.ShouldBe("AM");
        CultureSpec.EnUs.PmDesignator.ShouldBe("PM");
    }

    /// <summary>
    /// This class's own remark says one engine may be called "from every render thread", and FS-00
    /// §3 R4 makes the rendering a product guarantee rather than a convenience.
    /// <c>CacheDeterminismFixtureTests</c> measures that over ten thousand codes and one numeric
    /// value; §12 and §13 added four value kinds, so it is re-measured over all five — the same
    /// engine, every kind, from every thread, against the single-threaded answer.
    /// </summary>
    /// <remarks>
    /// The pairs are chosen so every one of them renders: a literal-only section, <c>General</c>,
    /// and two text sections all have a reading for each of §2's five kinds, which a code with
    /// several numeric sections would not while §6's selection is staged.
    /// </remarks>
    [Fact]
    public void One_engine_renders_every_value_kind_identically_from_every_thread()
    {
        var engine = new NumberFormatEngine();
        (string Code, CellValue Value)[] pairs =
        [
            .. from code in EveryKindCodes from value in EveryKindValues select (code, value),
        ];

        string[] sequential = [.. pairs.Select(pair => Describe(engine, pair.Code, pair.Value))];

        // Every pair rendered by every worker, so the memo is read concurrently for keys already in
        // it and the per-call General memo inside a section walk is exercised in parallel with
        // itself — the two pieces of state a Format that stopped being pure would show up in.
        string[] concurrent = new string[pairs.Length * 8];
        Parallel.For(0, concurrent.Length, index =>
        {
            (string Code, CellValue Value) pair = pairs[index % pairs.Length];
            concurrent[index] = Describe(engine, pair.Code, pair.Value);
        });

        for (int index = 0; index < concurrent.Length; index++)
        {
            concurrent[index].ShouldBe(sequential[index % pairs.Length]);
        }

        // Sequentially too: a second Format of the same value through the same program is the same
        // rendering, which is what says nothing was consumed by the first.
        foreach ((string code, CellValue value) in pairs)
        {
            Describe(engine, code, value).ShouldBe(Describe(engine, code, value));
        }
    }

    /// <summary>Everything <see cref="FormatResult"/> publishes, as one comparable string.</summary>
    private static string Describe(NumberFormatEngine engine, string code, CellValue value)
    {
        FormatResult result = engine.Format(
            value,
            engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette));

        return string.Join(
            " | ",
            ExpectedStrings.Describe(result.Segments),
            result.Class,
            result.ColorOverride?.ToString("X8", CultureInfo.InvariantCulture) ?? "none",
            result.NumericHashEligible,
            string.Join(",", result.Diagnostics.Select(static entry => entry.Code)));
    }

    private static FormatResult Render(string code, CellValue value)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(value, engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette));
    }
}
