using System.Globalization;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §16.4's composition, replayed against the measurement it is derived from —
/// the unpublished oracle-probe record FS-01-open-4-10 §1.1 and §6.
/// </summary>
/// <remarks>
/// <para><b>The probe's two passes are the oracle, and this file is the replay.</b> §6's table is
/// 24 ids read twice: pass 1 on a machine §1.1 records exactly (<c>sShortDate dd/MM/yyyy</c>,
/// <c>sShortTime HH:mm</c>, <c>sTimeFormat HH:mm:ss</c>, <c>sCurrency $</c>) and pass 2 under
/// distinctive probe values (<c>yyyy.MM.dd</c>, <c>h.mm tt</c>, <c>h.mm.ss tt</c>, <c>ZZZ</c>). A
/// composition rule is only as good as its ability to produce §6's observed columns from §6's own
/// inputs, so both are built as profiles here and both columns are asserted. Anything this file
/// asserts that §6 does not print is marked as the decision it is.</para>
/// <para><b>Nothing here is a hand-copy of the implementation.</b> The expected strings are §6's
/// table, and the inputs are §1.1's and §6's settings; a rule that drifted would have to move both
/// to stay green, which is what makes the replay a test rather than a mirror.</para>
/// </remarks>
public sealed class RegionalCompositionTests
{
    /// <summary>
    /// §1.1's machine, as a profile: the settings the probe found in place before it touched
    /// anything, and the ones pass 1's column is a reading of.
    /// </summary>
    /// <remarks>
    /// Only the four settings §6 put on the lever are the probe's; the rest are stock <c>en-US</c>,
    /// which is what §1.1's first row states the box was. None of them reaches a composed id, so
    /// none of them can move a column below.
    /// </remarks>
    private static RegionalProfile ProbePassOne => Machine(
        shortDate: "dd/MM/yyyy",
        shortTime: "HH:mm",
        longTime: "HH:mm:ss",
        currency: "$");

    /// <summary>§6's pass 2: the distinctive values the probe wrote into `HKCU`.</summary>
    private static RegionalProfile ProbePassTwo => Machine(
        shortDate: "yyyy.MM.dd",
        shortTime: "h.mm tt",
        longTime: "h.mm.ss tt",
        currency: "ZZZ");

    /// <summary>
    /// §6's pass-1 column, for the ten ids §16.4 composes — read off the record.
    /// </summary>
    public static TheoryData<int, string> PassOne() => new()
    {
        { 5, "$#,##0_);($#,##0)" },
        { 6, "$#,##0_);[Red]($#,##0)" },
        { 7, "$#,##0.00_);($#,##0.00)" },
        { 8, "$#,##0.00_);[Red]($#,##0.00)" },
        { 14, "dd/mm/yyyy" },
        { 20, "hh:mm" },
        { 21, "hh:mm:ss" },
        { 22, "dd/mm/yyyy hh:mm" },
    };

    [Theory]
    [MemberData(nameof(PassOne))]
    public void Pass_one_of_the_regional_sweep_is_reproduced_from_the_machine_section_1_1_records(
        int id,
        string expected)
    {
        BuiltInFormatCodes.Compose(ProbePassOne).Codes[id].ShouldBe(expected);
    }

    /// <summary>
    /// §6's pass-2 column for the same ten ids. Ids 42 and 44 are printed elided in the record
    /// (<c>_(ZZZ* #,##0_);…</c>), so they are asserted on their prefix below rather than here.
    /// </summary>
    public static TheoryData<int, string> PassTwo() => new()
    {
        { 5, "\"ZZZ\"#,##0_);(\"ZZZ\"#,##0)" },
        { 6, "\"ZZZ\"#,##0_);[Red](\"ZZZ\"#,##0)" },
        { 7, "\"ZZZ\"#,##0.00_);(\"ZZZ\"#,##0.00)" },
        { 8, "\"ZZZ\"#,##0.00_);[Red](\"ZZZ\"#,##0.00)" },
        { 14, "yyyy.mm.dd" },
        { 20, "h:mm" },
        { 21, "h:mm:ss" },
        { 22, "yyyy.mm.dd h:mm" },
    };

    [Theory]
    [MemberData(nameof(PassTwo))]
    public void Pass_two_of_the_regional_sweep_is_reproduced_from_the_probe_values(int id, string expected)
    {
        BuiltInFormatCodes.Compose(ProbePassTwo).Codes[id].ShouldBe(expected);
    }

    /// <summary>
    /// The one place this composition deliberately departs from §6's printed string, and why.
    /// </summary>
    /// <remarks>
    /// §6 read <c>ZZZ#,##0_);(ZZZ#,##0)</c> off Excel's object model — the symbol unquoted. This
    /// composes it quoted, because FS-02 §4's unquoted-literal set does not hold a letter and
    /// §10.3 would read the <c>Z</c>-less case that matters — <c>CHF</c> — as carrying an hour
    /// field, turning a currency into a time. The two spellings print the same glyphs, Excel's own
    /// file spelling quotes the symbol as well (§16.1), and only one of them compiles to a number.
    /// Asserted rather than left implicit so the departure is visible where the replay is.
    /// </remarks>
    [Fact]
    public void A_currency_symbol_the_grammar_would_read_as_a_field_is_quoted()
    {
        // Composed, then rendered through the engine: the claim is about what the cell prints, and
        // a code that classified as a time would still be a string this assertion could match.
        IReadOnlyDictionary<int, string> swiss = BuiltInFormatCodes.Compose(
            Machine("dd.MM.yyyy", "HH:mm", "HH:mm:ss", "CHF")).Codes;

        swiss[5].ShouldBe("\"CHF\"#,##0_);(\"CHF\"#,##0)");

        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            swiss[5],
            CultureSpec.EnUs,
            date1904: false,
            IndexedPalette.Default.LegacyValues);
        string printed = string.Concat(
            engine.Format(CellValue.ForNumber(1.5), compiled)
                .Segments
                .OfType<OutText>()
                .Select(static segment => segment.Text));

        printed.ShouldBe("CHF2");

        // The `$` of §16's own rows is in §4's unquoted set, so it stays verbatim — which is what
        // makes the en-US preset comparable with §16 character for character below.
        BuiltInFormatCodes.Compose(Machine("M/d/yyyy", "h:mm tt", "h:mm:ss tt", "$")).Codes[5]
            .ShouldBe(BuiltInFormatCodes.Pinned[5]);
    }

    /// <summary>
    /// The accounting pair, whose §6 rows are printed elided — asserted on the part the record
    /// prints.
    /// </summary>
    [Theory]
    [InlineData(42, "_($* #,##0_)")]
    [InlineData(44, "_($* #,##0.00_)")]
    public void The_two_accounting_ids_take_the_currency_symbol_where_section_16_pins_a_dollar(
        int id,
        string passOnePrefix)
    {
        IReadOnlyDictionary<int, string> passOne = BuiltInFormatCodes.Compose(ProbePassOne).Codes;
        IReadOnlyDictionary<int, string> passTwo = BuiltInFormatCodes.Compose(ProbePassTwo).Codes;

        passOne[id].ShouldStartWith(passOnePrefix);

        // §6's pass-1 reading of these two IS §16's row, so the whole string is comparable.
        passOne[id].ShouldBe(BuiltInFormatCodes.Pinned[id]);
        passTwo[id].ShouldStartWith("_(\"ZZZ\"* ");
    }

    /// <summary>
    /// Ids 15, 16 and 17 are machine-composed and are not composed from a profile — §6.2's
    /// unmeasured function, FS-02 OPEN-27.
    /// </summary>
    /// <remarks>
    /// Asserted as an absence from <c>Codes</c> rather than as "equals §16's pin", because the two
    /// claims differ exactly where it matters: a composition that happened to agree with the pin
    /// would satisfy the second and would still be a guess, and the absence is what makes
    /// <c>Resolve</c> report the id as a <b>pin</b> (W2112) rather than as a composition.
    /// </remarks>
    [Theory]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    public void The_three_ids_the_probe_could_not_resolve_a_rule_for_are_not_composed(int id)
    {
        BuiltInFormatCodes.MachineComposedIds.ShouldContain(id);
        BuiltInFormatCodes.Compose(ProbePassTwo).Codes.ContainsKey(id).ShouldBeFalse();

        EffectiveNumberFormat resolved = BuiltInFormatCodes.Resolve(
            customFormats: null,
            id,
            BuiltInFormatCodes.Compose(ProbePassTwo));

        resolved.Code.ShouldBe(BuiltInFormatCodes.Pinned[id]);
        resolved.MachineComposed.ShouldBeTrue();
        resolved.ComposedFrom.ShouldBeNull();
    }

    /// <summary>
    /// A field §16.4's measurement does not translate is refused, not approximated.
    /// </summary>
    /// <remarks>
    /// <para>The messages name the field, because the host turns the exception into FS-10 §4's
    /// usage error and a user who cannot tell which of five patterns was rejected cannot fix it.
    /// </para>
    /// <para>The last four rows are the minute and second widths. §6 read <c>mm</c> and <c>ss</c>
    /// in all four passes and nothing else, so a one-character field — or none at all — is as
    /// unmeasured as a three-character hour, and composing <c>mm</c> over it would put a width in
    /// the output that no machine stated.</para>
    /// </remarks>
    [Theory]
    [InlineData("ggyy/MM/dd", "HH:mm", "HH:mm:ss", "$", "ShortDate")]
    [InlineData("M/d/y", "HH:mm", "HH:mm:ss", "$", "ShortDate")]
    [InlineData("M/d/yyy", "HH:mm", "HH:mm:ss", "$", "ShortDate")]
    [InlineData("M/d/yyyy", "mm only", "HH:mm:ss", "$", "ShortTime")]
    [InlineData("M/d/yyyy", "HH:mm", "hhh:mm:ss", "$", "LongTime")]
    [InlineData("M/d/yyyy", "HH:mm", "HH:mm:ss", "a\"b", "CurrencySymbol")]
    [InlineData("M/d/yyyy", "H.m", "HH:mm:ss", "$", "ShortTime")]
    [InlineData("M/d/yyyy", "HH", "HH:mm:ss", "$", "ShortTime")]
    [InlineData("M/d/yyyy", "HH:mm", "HH:mm:s", "$", "LongTime")]
    [InlineData("M/d/yyyy", "HH:mm", "HH:mm", "$", "LongTime")]
    public void A_pattern_the_measurement_does_not_translate_is_refused_naming_the_field(
        string shortDate,
        string shortTime,
        string longTime,
        string currency,
        string field)
    {
        Should.Throw<ArgumentException>(
                () => BuiltInFormatCodes.Compose(Machine(shortDate, shortTime, longTime, currency)))
            .Message
            .ShouldContain(field);
    }

    /// <summary>
    /// A .NET quoted literal becomes an FS-02 §4 quoted literal, and an escape survives.
    /// </summary>
    /// <remarks>
    /// Not a measurement — no probe machine carried a literal in its short date — so it is a
    /// documented translation rather than a reading, and it exists because refusing every pattern
    /// with a literal would refuse locales that have one. The two grammars quote with different
    /// characters and escape with the same one; that is all this claims.
    /// </remarks>
    [Fact]
    public void A_literal_in_the_pattern_is_re_quoted_into_the_format_grammar()
    {
        BuiltInFormatCodes.Compose(Machine("d 'de' MMMM 'de' yyyy", "HH:mm", "HH:mm:ss", "$"))
            .Codes[14]
            .ShouldBe("d \"de\" mmmm \"de\" yyyy");

        BuiltInFormatCodes.Compose(Machine(@"d\.MM.yyyy", "HH:mm", "HH:mm:ss", "$"))
            .Codes[14]
            .ShouldBe(@"d\.mm.yyyy");
    }

    /// <summary>
    /// A character of the machine's short date prints as itself in ids 14 and 22, also where a format
    /// code gives it a meaning: a fill, a skip, a placeholder, a new section, a modifier.
    /// </summary>
    /// <remarks>The printed column is what Windows prints for the pattern (<c>GetDateFormatEx</c>).</remarks>
    [Theory]
    [InlineData("dd*MM*yyyy", "01*01*2023")]
    [InlineData("d_M_yyyy", "1_1_2023")]
    [InlineData("[yyyy]MM-dd", "[2023]01-01")]
    [InlineData("d;M;yyyy", "1;1;2023")]
    [InlineData("yyyy#MM#dd", "2023#01#01")]
    [InlineData("d.M.yyyy 1", "1.1.2023 1")]
    [InlineData("d@M@yyyy", "1@1@2023")]
    [InlineData("d?M?yyyy", "1?1?2023")]
    [InlineData("d%M%yyyy", "1%1%2023")]
    [InlineData("_'de'dd/MM/yyyy", "_de01/01/2023")]
    public void A_character_of_the_short_date_prints_as_it_stands(string shortDate, string printed)
    {
        RegionalComposition machine = BuiltInFormatCodes.Compose(Machine(shortDate, "HH:mm", "HH:mm:ss", "$"));

        Print(machine, id: 14, serial: 44_927).ShouldBe([new OutText(printed)], shortDate);
        Print(machine, id: 22, serial: 44_927.75).ShouldBe([new OutText(printed + " 18:00")], shortDate);
    }

    private static IReadOnlyList<OutSegment> Print(RegionalComposition machine, int id, double serial)
    {
        var engine = new NumberFormatEngine(machine);
        CompiledFormat compiled = engine.Compile(
            machine.Codes[id],
            CultureSpec.EnUs,
            date1904: false,
            IndexedPalette.Default.LegacyValues);

        compiled.Diagnostics.ShouldBeEmpty();
        return engine.Format(CellValue.ForNumber(serial), compiled).Segments;
    }

    /// <summary>
    /// <see cref="BuiltInFormatCodes.Resolve"/> with no composition is what it was before §16.4 —
    /// the claim FS-02 §16.4 and FS-10 §2 both make, that a run without the option is unchanged.
    /// </summary>
    /// <remarks>
    /// Asserted against §16's table rather than against a second call of the same method: a
    /// no-profile arm compared with itself is green under any implementation of it, including the
    /// one arm this file exists to keep honest. <c>Pinned</c> is anchored to §16's printed codes by
    /// <c>BuiltInFormatCodesTests.Every_code_section_16_prints_is_transcribed_verbatim</c>, so the
    /// expected side here is the section, one indirection away.
    /// </remarks>
    [Fact]
    public void Resolution_without_a_composition_is_section_16_s_pinned_table()
    {
        foreach (int id in Enumerable.Range(0, 59))
        {
            EffectiveNumberFormat expected = BuiltInFormatCodes.Pinned.TryGetValue(id, out string? pinned)
                ? new EffectiveNumberFormat(
                    id,
                    pinned,
                    NumberFormatOrigin.BuiltIn,
                    BuiltInFormatCodes.MachineComposedIds.Contains(id))
                : new EffectiveNumberFormat(
                    id,
                    BuiltInFormatCodes.Pinned[BuiltInFormatCodes.ReservedAliases[id]],
                    NumberFormatOrigin.Approximated,
                    BuiltInFormatCodes.MachineComposedIds.Contains(BuiltInFormatCodes.ReservedAliases[id]));

            BuiltInFormatCodes.Resolve(customFormats: null, id, composed: null)
                .ShouldBe(expected, Invariant(id));
            BuiltInFormatCodes.Resolve(customFormats: null, id, composed: null)
                .ComposedFrom.ShouldBeNull(Invariant(id));
        }

        // Non-vacuity: the left-hand side above is sensitive to the third argument. Every id §16.4
        // composes answers differently under one, so a `Resolve` that ignored the composition —
        // or a sweep that had quietly stopped reading it — cannot satisfy both this and the file.
        RegionalComposition composed = BuiltInFormatCodes.Compose(ProbePassTwo);
        foreach (int id in composed.Codes.Keys)
        {
            BuiltInFormatCodes.Resolve(customFormats: null, id, composed)
                .ShouldNotBe(BuiltInFormatCodes.Resolve(customFormats: null, id, composed: null), Invariant(id));
        }
    }

    /// <summary>
    /// A reserved id inherits the composition through the id §16.2 aliases it onto, and stays
    /// <c>Approximated</c> — the two facts are independent (§16.2, §16.3).
    /// </summary>
    [Theory]
    [InlineData(27, 14)]
    [InlineData(33, 21)]
    [InlineData(58, 14)]
    public void A_reserved_id_takes_the_composed_code_of_the_id_it_aliases(int reserved, int alias)
    {
        RegionalComposition composed = BuiltInFormatCodes.Compose(ProbePassTwo);
        EffectiveNumberFormat resolved = BuiltInFormatCodes.Resolve(null, reserved, composed);

        resolved.Code.ShouldBe(composed.Codes[alias]);
        resolved.Origin.ShouldBe(NumberFormatOrigin.Approximated);
        resolved.MachineComposed.ShouldBeTrue();
        resolved.ComposedFrom.ShouldBe(composed.Name);
    }

    /// <summary>
    /// The workbook's own <c>numFmt</c> still wins, under a profile as without one — §16's override
    /// sentence is over the whole section.
    /// </summary>
    [Fact]
    public void A_workbook_s_own_number_format_wins_over_a_profile()
    {
        EffectiveNumberFormat resolved = BuiltInFormatCodes.Resolve(
            new Dictionary<int, string> { [14] = "yyyy" },
            14,
            BuiltInFormatCodes.Compose(ProbePassTwo));

        resolved.Code.ShouldBe("yyyy");
        resolved.Origin.ShouldBe(NumberFormatOrigin.Custom);
        resolved.MachineComposed.ShouldBeFalse();
        resolved.ComposedFrom.ShouldBeNull();
    }

    /// <summary>
    /// One machine, with the four settings §6's lever moved and stock <c>en-US</c> everywhere else.
    /// </summary>
    private static RegionalProfile Machine(
        string shortDate,
        string shortTime,
        string longTime,
        string currency) =>
        new(
            Name: "probe",
            Culture: "en-US",
            Lcid: 1033,
            ShortDate: shortDate,
            LongDate: "dddd, MMMM d, yyyy",
            ShortTime: shortTime,
            LongTime: longTime,
            DateSeparator: "/",
            TimeSeparator: ":",
            ListSeparator: ",",
            DecimalSeparator: ".",
            GroupSeparator: ",",
            CurrencySymbol: currency,
            CurrencyPositivePattern: 0,
            CurrencyNegativePattern: 1,
            Am: "AM",
            Pm: "PM",
            FirstDayOfWeek: 0);

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
