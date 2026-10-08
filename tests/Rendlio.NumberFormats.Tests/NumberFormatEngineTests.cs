using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The engine's public surface: argument validation, the literal-only rendering this child
/// implements, and the staged paths that name the FS-02 section still to land.
/// </summary>
public sealed class NumberFormatEngineTests
{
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
    public void A_decimal_point_in_a_literal_only_section_emits_the_section_culture_separator()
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
            .Segments.ShouldBe([new OutText("a,b")]);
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
        FormatResult result = Render(string.Empty, CellValue.ForNumber(1234.5));

        result.Segments.ShouldBeEmpty();
        result.Class.ShouldBe(ValueClass.Number);
    }

    [Fact]
    public void The_selected_sections_colour_lands_in_the_result()
    {
        // §14: layout writes TextRun.rgba = ColorOverride ?? fontColor.
        Render("[Red]\"n/a\"", CellValue.ForNumber(1)).ColorOverride.ShouldBe(0xFF0000FFu);
        Render("[Color3]\"n/a\"", CellValue.ForNumber(1)).ColorOverride.ShouldBe(Palette[2]);
    }

    /// <summary>
    /// The staged paths. Each throws rather than returning something plausible, and the message
    /// names the FS-02 section that lands it — a silently empty cell is the failure mode this
    /// staging exists to avoid.
    /// </summary>
    /// <param name="code">A format code whose rendering is not implemented yet.</param>
    /// <param name="section">The FS-02 section the message must name.</param>
    [Theory]
    [InlineData("0.00", "§7")]
    [InlineData("0.00E+00", "§8")]
    [InlineData("# ?/?", "§9")]
    [InlineData("yyyy-mm-dd", "§10")]
    [InlineData("[h]:mm", "§10.5")]
    [InlineData("General", "§11")]
    [InlineData("@", "§12")]
    [InlineData("0.0;-0.0", "§6")]
    [InlineData("[>=100]\"big\";0", "§6")]
    [InlineData("0;0;0", "§6")]
    public void An_unimplemented_rendering_throws_naming_the_section_that_lands_it(
        string code,
        string section)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);

        NotImplementedException thrown = Should.Throw<NotImplementedException>(
            () => engine.Format(CellValue.ForNumber(1), compiled));

        thrown.Message.ShouldContain("FS-02 " + section);
        thrown.Message.ShouldContain("not implemented yet");
    }

    /// <param name="value">A value kind whose rendering is not implemented yet.</param>
    /// <param name="section">The FS-02 section the message must name.</param>
    [Theory]
    [InlineData(CellValueKind.Text, "§12")]
    [InlineData(CellValueKind.Boolean, "§13")]
    [InlineData(CellValueKind.Error, "§13")]
    [InlineData(CellValueKind.Blank, "§13")]
    public void An_unimplemented_value_kind_throws_the_same_way(CellValueKind value, string section)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("\"n/a\"", CultureSpec.EnUs, date1904: false, Palette);
        CellValue cell = value switch
        {
            CellValueKind.Text => CellValue.ForText("abc"),
            CellValueKind.Boolean => CellValue.ForBoolean(true),
            CellValueKind.Error => CellValue.ForError(ExcelError.Div0),
            _ => CellValue.Blank,
        };

        Should.Throw<NotImplementedException>(() => engine.Format(cell, compiled))
            .Message.ShouldContain("FS-02 " + section);
    }

    [Fact]
    public void The_rejected_code_path_compiles_and_only_its_rendering_is_staged()
    {
        // The fallback program is reachable and complete — what is missing is §11's General
        // rendering, not the substitution itself.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("0;0;0;0;0", CultureSpec.EnUs, date1904: false, Palette);

        compiled.Sections[0].Kind.ShouldBe(SectionKind.General);
        compiled.Diagnostics.Count.ShouldBe(1);
        Should.Throw<NotImplementedException>(() => engine.Format(CellValue.ForNumber(1), compiled))
            .Message.ShouldContain("FS-02 §11");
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

    private static FormatResult Render(string code, CellValue value)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(value, engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette));
    }
}
