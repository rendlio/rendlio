using System.Globalization;
using Rendlio.Model;
using static Rendlio.NumberFormats.Tests.HostileCultures;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02's engine is a library: it never chooses the ambient culture it runs under, and FS-00 §3 R4
/// makes its output a product guarantee — the same workbook must render identically on every host.
/// Every conversion in the module names <see cref="CultureInfo.InvariantCulture"/> today, and the
/// display culture arrives as a <see cref="CultureSpec"/> argument rather than from the thread, so
/// there is nothing for the host to leak through. These tests are what keeps that true as §7–§11
/// land the renderers: they run the kernel, the compiler and the renderer under a hostile ambient
/// culture and assert the output does not move.
/// </summary>
/// <remarks>
/// <para><b>Two hostile cultures, because the two leak classes are different</b> — a comma-decimal
/// clone of the invariant culture for the numeric class (a <c>ToString("R")</c>, a
/// <c>double.TryParse</c> or an interpolated hole that forgot its provider), and real <c>tr-TR</c>
/// for the casing class, which a clone cannot reach. <see cref="HostileCultures"/> holds both, the
/// reasoning for the pair, and the self-checks that keep them hostile; every test in this project
/// runs through it rather than standing up its own culture, because a second copy is a copy without
/// the self-check. <c>WHITE</c> is §14's one colour name containing an <c>i</c>, which is what makes
/// the Turkish dotted capital a live hazard here rather than a theoretical one.</para>
/// <para>Each case compares the hostile run against a run under the test host's own culture rather
/// than against a transcribed literal, so the assertion is the invariance itself and stays true as
/// later children extend what these codes render to.</para>
/// </remarks>
public sealed class NumberFormatCultureInvarianceTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    // ---- §7 preamble: the decimal15 kernel every later numeric child builds on ----

    /// <summary>
    /// <see cref="Decimal15.TryFromDouble"/> reaches the host through exactly one call —
    /// <c>value.ToString("R", InvariantCulture)</c> — and feeds the result to the module's own
    /// strict parser, which knows only <c>.</c>. Dropping the provider there does not merely
    /// mis-punctuate: the round-trip string stops being the grammar the parser accepts.
    /// </summary>
    /// <param name="value">A double with a fractional part, where the separator is observable.</param>
    [Theory]
    [InlineData(1234.5)]
    [InlineData(-2.5)]
    [InlineData(0.1)]
    [InlineData(-0.0005)]
    [InlineData(1e-7)]
    [InlineData(123456789012345.6)]
    [InlineData(999999999999999.5)]
    public void The_kernel_reads_and_writes_the_same_digits_under_a_hostile_ambient_culture(double value)
    {
        string host = Decimal15.FromDouble(value).ToPlainString();

        string hostile = InCommaDecimalCulture(() => Decimal15.FromDouble(value).ToPlainString());

        hostile.ShouldBe(host);
        hostile.ShouldNotContain(",");
        hostile.ShouldNotContain("!");
        hostile.ShouldNotContain("?");
    }

    /// <summary>
    /// The triple itself, not just its rendering: a leaked separator would change the digits and the
    /// exponent, which is what every §7–§11 renderer reads.
    /// </summary>
    [Fact]
    public void The_kernels_triple_is_the_same_triple_under_a_hostile_ambient_culture()
    {
        var host = Decimal15.FromDouble(-1234.5678);

        Decimal15 hostile = InCommaDecimalCulture(() => Decimal15.FromDouble(-1234.5678));

        hostile.ShouldBe(host);
        hostile.Digits.ShouldBe(host.Digits);
        hostile.Exponent.ShouldBe(host.Exponent);
        hostile.Sign.ShouldBe(host.Sign);
        hostile.IntegerDigits().ShouldBe("1234");
        hostile.FractionDigits(4).ShouldBe("5678");
    }

    /// <summary>
    /// The reading side. The kernel's parser is deliberately not culture-aware, so the hostile
    /// culture's separator must stay unparseable and the invariant one must stay parseable — the
    /// property <c>Decimal15Tests.The_kernels_only_decimal_separator_is_the_invariant_one</c> states
    /// in prose, exercised on the host that would falsify it.
    /// </summary>
    [Fact]
    public void The_kernels_parser_ignores_the_ambient_separator()
    {
        InCommaDecimalCulture(() =>
        {
            Decimal15.TryParse("1234.5", out Decimal15 dot).ShouldBeTrue();
            dot.ToPlainString().ShouldBe("1234.5");

            Decimal15.TryParse("1234,5", out _).ShouldBeFalse();

            // The clone's negative sign is '!'. The parser takes '-' and nothing else.
            Decimal15.TryParse("-1234.5", out Decimal15 negative).ShouldBeTrue();
            negative.ToPlainString().ShouldBe("-1234.5");
            Decimal15.TryParse("!1234.5", out _).ShouldBeFalse();
            return 0;
        });
    }

    /// <summary>Rounding is decimal-string arithmetic, so it must not move with the host either.</summary>
    [Fact]
    public void The_kernels_rounding_is_ambient_culture_independent()
    {
        var value = Decimal15.FromDouble(9.96);

        InCommaDecimalCulture(() => Decimal15.FromDouble(9.96).RoundToFractionDigits(1).ToPlainString())
            .ShouldBe(value.RoundToFractionDigits(1).ToPlainString());
        InCommaDecimalCulture(() => Decimal15.FromDouble(2.5).RoundToFractionDigits(0).ToPlainString())
            .ShouldBe("3");
        InCommaDecimalCulture(() => Decimal15.FromDouble(1234.5).MultiplyByPowerOfTen(-3).ToPlainString())
            .ShouldBe("1.2345");
    }

    // ---- §4/§5: the compiler's own parses ----

    /// <summary>
    /// Every code whose compilation reads a number out of the format string: a condition operand
    /// (<c>double.TryParse</c>), a <c>[ColorN]</c> index and a subsecond run length
    /// (<c>int.Parse</c>), an LCID (<c>uint.Parse</c> hex), plus the exponent, fraction, grouping
    /// and scaling precomputes §5 step 5 derives from token positions.
    /// </summary>
    /// <param name="code">The format code.</param>
    [Theory]
    [InlineData("0.00")]
    [InlineData("#,##0.00")]
    [InlineData("[<1.5]0;0")]
    [InlineData("[>=2.5]0;[<1.5]0;0")]
    [InlineData("[Color12]0")]
    [InlineData("[$-407]#,##0.00")]
    [InlineData("0.00E+00")]
    [InlineData("# ??/??")]
    [InlineData("s.0000")]
    [InlineData("mmss.0")]
    [InlineData("m/d/yyyy h:mm")]
    [InlineData("0.0,,")]
    [InlineData("General")]
    [InlineData("[White]0")]
    public void A_compiled_program_is_identical_under_a_hostile_ambient_culture(string code)
    {
        string host = CompiledFormats.Describe(Compile(code));

        InCommaDecimalCulture(() => CompiledFormats.Describe(Compile(code))).ShouldBe(host, code);
        InTurkishCulture(() => CompiledFormats.Describe(Compile(code))).ShouldBe(host, code);
    }

    /// <summary>
    /// The sharpest of the compile-time parses, asserted against the literal rather than only
    /// against the host run: <c>[&lt;1.5]</c>'s operand is one and a half, and a culture-sensitive
    /// <c>double.TryParse</c> under a comma culture would either reject the operand — sending the
    /// whole code to W2101 and General — or read it as fifteen.
    /// </summary>
    [Fact]
    public void A_condition_operand_keeps_its_invariant_decimal_point_under_a_comma_culture()
    {
        CompiledFormat compiled = InCommaDecimalCulture(() => Compile("[<1.5]0.0;0.0"));

        compiled.Diagnostics.ShouldBeEmpty();
        compiled.HasConditions.ShouldBeTrue();
        SectionCondition condition = compiled.Sections[0].Condition.ShouldNotBeNull();
        condition.Operand.ShouldBe(1.5);
    }

    /// <summary>
    /// §14's colour names are matched case-insensitively, and the FS makes that an ordinal property.
    /// <c>WHITE</c> is the one name with an <c>i</c> in it, so under <c>tr-TR</c> a
    /// <c>ToUpper()</c> would produce a dotted capital and lose the colour.
    /// </summary>
    /// <param name="code">A colour modifier in some letter case.</param>
    /// <param name="expected">§14's sRGB value for it.</param>
    [Theory]
    [InlineData("[White]0", 0xFFFFFFFFu)]
    [InlineData("[white]0", 0xFFFFFFFFu)]
    [InlineData("[WHITE]0", 0xFFFFFFFFu)]
    [InlineData("[wHiTe]0", 0xFFFFFFFFu)]
    [InlineData("[Magenta]0", 0xFF00FFFFu)]
    public void Case_insensitive_colour_recognition_is_ordinal_rather_than_ambient(
        string code,
        uint expected)
    {
        CompiledFormat compiled = InTurkishCulture(() => Compile(code));

        compiled.Diagnostics.ShouldBeEmpty(code);
        compiled.Sections[0].Color.ShouldBe(expected, code);
    }

    /// <summary>
    /// The other two case-insensitive recognitions §4 annotates — <c>General</c> and the twelve-hour
    /// designator — under the same hostile casing.
    /// </summary>
    [Fact]
    public void The_other_case_insensitive_recognitions_are_ordinal_too()
    {
        InTurkishCulture(() =>
        {
            Compile("gEnErAl").Sections[0].Kind.ShouldBe(SectionKind.General);
            Compile("GENERAL").Sections[0].Kind.ShouldBe(SectionKind.General);
            Compile("h:mm AM/PM").Sections[0].TwelveHour.ShouldBeTrue();
            Compile("h:mm am/pm").Sections[0].TwelveHour.ShouldBeTrue();
            return 0;
        });
    }

    // ---- §5/§7: the rendered result ----

    /// <summary>
    /// The decimal separator a section renders is the <see cref="CultureSpec"/>'s, never the
    /// thread's. Asserted in both directions, because only the pair distinguishes "reads the
    /// argument" from "happens to agree with the host": en-US renders a dot under a comma host, and
    /// a comma-separator spec renders a comma under a dot host.
    /// </summary>
    [Fact]
    public void A_rendered_separator_comes_from_the_culture_spec_not_from_the_thread()
    {
        var engine = new NumberFormatEngine();

        // The section culture says dot; the ambient culture says comma. The dot wins.
        InCommaDecimalCulture(() => engine.Format(
                CellValue.ForNumber(1),
                engine.Compile(".", CultureSpec.EnUs, date1904: false, Palette))
            .Segments)
            .ShouldBe([new OutText("1.")]);

        // And the converse, so the assertion above cannot be passing by coincidence. A fresh engine
        // is required, not tidiness: §5 keys the memo on culture.Bcp47, and this spec carries the
        // same en-US tag as the one above, so reusing that engine would hand back its program —
        // the documented consequence The_palette_is_not_in_the_key_… pins for the palette.
        var commaEngine = new NumberFormatEngine();
        commaEngine.Format(
                CellValue.ForNumber(1),
                commaEngine.Compile(".", CommaSeparatorSpec(), date1904: false, Palette))
            .Segments
            .ShouldBe([new OutText("1,")]);
    }

    /// <summary>
    /// The whole committed corpus, under the hostile culture, driven off the same theory data as
    /// <see cref="ExpectedStringsFixtureTests.Cases"/> — so every case a later child of the FS-02
    /// front adds to a <c>NUM/*/expected-strings.json</c> is covered here the day it lands, with no
    /// edit to this file.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <param name="index">The case index.</param>
    /// <param name="label">The case label, for the failure message.</param>
    [Theory]
    [MemberData(nameof(ExpectedStringsFixtureTests.Cases), MemberType = typeof(ExpectedStringsFixtureTests))]
    public void Every_fixture_case_produces_the_same_result_under_a_hostile_ambient_culture(
        string fixture,
        int index,
        string label)
    {
        string host = RunCase(fixture, index);

        InCommaDecimalCulture(() => RunCase(fixture, index)).ShouldBe(host, label);
        InTurkishCulture(() => RunCase(fixture, index)).ShouldBe(host, label);
    }

    // ---- §17: the width-resolved segments ----

    /// <summary>
    /// <see cref="SegmentFillResolver"/> is the module's second public surface and its arithmetic is
    /// over <see cref="double"/>s, so it gets the same pin as the renderer: the count a width
    /// resolves to does not move with the host.
    /// </summary>
    /// <remarks>
    /// <para>Nothing in §17's arithmetic converts a number to text — <see cref="Math.Floor(double)"/>
    /// and <c>new string(char, int)</c> are both culture-blind, and the two exception messages name
    /// <see cref="FormattableString.Invariant"/> explicitly — so this test is expected to be
    /// invariant by construction. That is exactly why it is worth having: it is cheap, and the
    /// change that would break it is a later maintainer reaching for a bare interpolated hole or a
    /// <c>ToString()</c> on a width. The fractional widths are deliberate; an integral one could not
    /// observe a leaked separator at all.</para>
    /// <para>Both hostile cultures, for the same reason the rest of the file uses both: the
    /// comma-decimal clone catches the numeric class and <c>tr-TR</c> catches the casing class,
    /// which a clone cannot reach.</para>
    /// </remarks>
    [Fact]
    public void A_width_resolves_to_the_same_count_under_a_hostile_ambient_culture()
    {
        IReadOnlyList<OutSegment> display =
            [new OutSkip('('), new OutText("1,234.57"), new OutFill('*'), new OutSkip(')')];

        static string Resolve(IReadOnlyList<OutSegment> display, double width) =>
            ExpectedStrings.Describe(SegmentFillResolver.Resolve(display, width, static _ => 5.5))
            + " | " + ExpectedStrings.Describe(SegmentFillResolver.HashFill(width, static _ => 5.5));

        foreach (double width in new[] { 100.5, 5.25, 0.5, -12.75 })
        {
            string host = Resolve(display, width);

            InCommaDecimalCulture(() => Resolve(display, width)).ShouldBe(host, host);
            InTurkishCulture(() => Resolve(display, width)).ShouldBe(host, host);
        }
    }

    /// <summary>
    /// One fixture case, compiled and — where the case states a rendering — formatted, rendered to
    /// the canonical description the cache tests already compare programs by.
    /// </summary>
    private static string RunCase(string fixture, int index)
    {
        ExpectedStringsFile file = ExpectedStrings.Load(fixture);
        ExpectedStringsCase item = file.Cases[index];

        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            item.FormatCode,
            ExpectedStrings.Culture(item.Culture ?? file.EngineCulture),
            item.Date1904 ?? file.Date1904,
            file.Palette is null
                ? IndexedPalette.Default.LegacyValues
                : [.. file.Palette.Select(ExpectedStrings.Color)]);

        string described = CompiledFormats.Describe(compiled);
        if (item.Expect.Segments is null)
        {
            return described;
        }

        FormatResult result = engine.Format(ExpectedStrings.Cell(item.Value), compiled);
        return described
            + " | " + ExpectedStrings.Describe(result.Segments)
            + " | " + result.Class
            + " | " + (result.ColorOverride?.ToString("X8", CultureInfo.InvariantCulture) ?? "none")
            + " | " + result.NumericHashEligible
            + " | " + string.Join(",", result.Diagnostics.Select(static entry => entry.Code));
    }

    private static CompiledFormat Compile(string code) =>
        new NumberFormatEngine().Compile(code, CultureSpec.EnUs, date1904: false, Palette);

    private static CultureSpec CommaSeparatorSpec() => new(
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

}
