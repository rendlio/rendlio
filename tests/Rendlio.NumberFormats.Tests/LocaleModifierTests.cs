using System.Globalization;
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
/// <c>CultureDataTests</c>', and that exactly 27 LCIDs resolve anywhere in the 16-bit space is
/// <c>CultureSnapshotRenderingTests</c>'. <em>Reproducing</em> §18 rows 27, 43 and 44 belongs to
/// <c>spec/fixtures/NUM/locale-lcid</c> and its two drivers; which rows that fixture <em>claims</em>
/// is pinned here, at the bottom, because nothing else pins it. What is left, and is here, is the
/// behaviour of rules 1 and 2 and of every composition between them.</para>
/// <para>Rule 2's two patterns are read out of <c>docs/FS/FS-02-number-formats.md</c> rather than
/// transcribed a second time here.</para>
/// </remarks>
public sealed class LocaleModifierTests
{
    /// <summary>§18 row 27's serial: 2023-01-01, a Sunday.</summary>
    private const double Serial = 44_927;

    /// <summary>The same day at 18:00, so a system <em>time</em> format has a time to show.</summary>
    private const double SerialWithTime = 44_927.75;

    /// <summary>The same day at 06:00 — the AM side of the designator §10.4 picks on the hour.</summary>
    private const double SerialAtSixAm = 44_927.25;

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

    // ---- What the locale names, and what it leaves alone ----

    [Theory]
    [InlineData("[$-407]mmm", "Mrz")]
    [InlineData("[$-de-DE]mmm", "Mrz")]
    [InlineData("[$-DE-de]mmm", "Mrz")]
    [InlineData("[$-de]mmmm", "März")]
    [InlineData("[$-7]mmmm", "März")]
    [InlineData("[$-de-DE-x-anything]mmmm", "März")]
    [InlineData("[$-418]dddd, d mmmm yyyy", "miercuri, 15 martie 2023")]
    [InlineData("[$-ro-RO]d mmm yyyy", "15 mar. 2023")]
    [InlineData("[$-419]d mmmm", "15 Март")]
    [InlineData("[$-FC19]d mmmm", "15 марта")]
    [InlineData("[$-FC07]d mmmm", "15 März")]
    [InlineData("[$-404]e/m/d", "2023/3/15")]
    [InlineData("[$-411]aaaa", "水曜日")]
    [InlineData("[$-1010409]mmmm", "March")]
    [InlineData("[$-0]mmmm", "March")]
    [InlineData("mmmm[$-407]", "März")]
    [InlineData("[$-zh-Hans-CN]ddd", "周三")]
    [InlineData("[$-zh-Hans]ddd", "週三")]
    public void The_locale_names_the_months_and_days(string code, string expected)
    {
        Compile(code).Diagnostics.ShouldBeEmpty();
        Render(code, 45_000).Segments.ShouldBe([new OutText(expected)]);
    }

    /// <summary>Every row of <c>excel-locale-names.tsv</c>, and every id that reads one, is whole.</summary>
    [Fact]
    public void Every_known_locale_has_its_twelve_months_and_seven_days()
    {
        int known = 0;
        for (int localeId = 0; localeId <= 0xFFFF; localeId++)
        {
            if (!LocaleNames.TryGet(localeId, CultureSpec.EnUs, out CultureSpec? culture))
            {
                continue;
            }

            known++;
            string id = localeId.ToString("X4", CultureInfo.InvariantCulture);
            (culture.MonthNames.Length, culture.MonthAbbr.Length, culture.DayNames.Length, culture.DayAbbr.Length)
                .ShouldBe((12, 12, 7, 7), id);
            culture.MonthNames.Concat(culture.MonthAbbr).Concat(culture.DayNames).Concat(culture.DayAbbr)
                .ShouldAllBe(static name => name.Trim().Length > 0, id);
        }

        known.ShouldBeGreaterThan(269, "the file has 269 locales, and a language without a region reads one too");
    }

    /// <summary>
    /// Languages of which Excel reads another region than their first when the id names none: the engine
    /// culture stands, and that is reported.
    /// </summary>
    [Theory]
    [InlineData("59")]
    [InlineData("5D")]
    [InlineData("5F")]
    [InlineData("67")]
    [InlineData("84")]
    [InlineData("8C")]
    public void A_language_whose_region_is_not_known_is_reported(string language)
    {
        string code = "[$-" + language + "]mmmm";

        Only(Compile(code)).Kind.ShouldBe(DiagnosticKind.UnknownLocaleId);
        Render(code, 45_000).Segments.ShouldBe([new OutText("March")]);
    }

    [Theory]
    [InlineData("[$€-407]#,##0.00", "€1,234.50")]
    [InlineData("#,##0.00 [$€-40C]", "1,234.50 €")]
    [InlineData("[$€-de-DE] #,##0.00", "€ 1,234.50")]
    [InlineData("[$€-2]\\ #,##0.00", "€ 1,234.50")]
    [InlineData("[$€]#,##0.00", "€1,234.50")]
    [InlineData("[$EUR-x-euro2]\\ #,##0.00", "EUR 1,234.50")]
    [InlineData("#,##0.00\\ [$lei-418]", "1,234.50 lei")]
    [InlineData("[$-439]#,##0.00", "1,234.50")]
    public void The_locale_changes_no_separator(string code, string expected)
    {
        Compile(code).Diagnostics.ShouldBeEmpty();
        Render(code, 1234.5).Segments.ShouldBe([new OutText(expected)]);

        // The separators are the engine culture's, also when that is not en-US.
        RenderIn("[$-409]#,##0.00", 1234.5, ExpectedStrings.Culture("de-DE")).Segments
            .ShouldBe([new OutText("1.234,50")]);
    }

    [Theory]
    [InlineData("[$-2000401]0.0", "١٢٣٤.٥")]
    [InlineData("[$-en-US,200]0.0", "١٢٣٤.٥")]
    [InlineData("[$-4000439]0\" 5\"", "१२३५ 5")]
    [InlineData("[$-9000409]0,000,0", "0௧,௨௩௫")]
    public void Rule_1_prints_the_numeral_shape_for_the_digits_of_the_value(string code, string expected)
    {
        Compile(code).Diagnostics.ShouldBeEmpty();
        Render(code, 1234.5).Segments.ShouldBe([new OutText(expected)]);
    }

    [Theory]
    [InlineData("[$-1080000]d/m/yyyy", "[$-1080000]", "1/1/2023")]
    [InlineData("[$-40404]d/m/yyyy", "[$-40404]", "1/1/2023")]
    [InlineData("[$-ko-KR,105]d/m/yyyy", "[$-ko-KR,105]", "1/1/2023")]
    public void Rule_1_reports_a_calendar_it_does_not_print(string code, string modifier, string expected)
    {
        FormatDiagnostic only = Only(Compile(code));

        only.Kind.ShouldBe(DiagnosticKind.LocaleHighBitsStripped);
        only.Status.ShouldBe(DiagnosticStatus.Approximated);
        only.MessageArgs.ShouldBe([modifier, "the Gregorian calendar"]);
        Render(code, Serial).Segments.ShouldBe([new OutText(expected)]);
    }

    /// <summary>
    /// The first section's <c>[$…]</c> is the locale of the whole code (§15). One in a later section prints its
    /// currency, and says nothing about names, numerals or a calendar; so nothing of it is reported either.
    /// </summary>
    [Theory]
    [InlineData("[$-407]mmmm;[$-40C]mmmm;mmmm", "März")]
    [InlineData("mmmm;[$-40C]mmmm;[$-407]mmmm", "March")]
    [InlineData("[$€]mmmm;[$-40C]mmmm;[$-FFFF]mmmm", "March")]
    [InlineData("[$-409]mmmm;[$-60401]mmmm;[$-80411]mmmm", "March")]
    public void Every_section_takes_the_locale_of_the_first_one(string code, string march)
    {
        CompiledFormat compiled = Compile(code);

        compiled.Sections.Select(static section => section.Culture.MonthNames[2]).ShouldBe([march, march, march]);
        compiled.Diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("[>50000]0;[$-F800]d", "1")]
    [InlineData("[>50000][$-F800];[$-407]d mmmm", "Sunday, January 1, 2023")]
    [InlineData("[>50000][$-F800];d mmmm", "1 January")]
    [InlineData("[>50000][$-7041E]d;d mmm yyyy", "1 ม.ค. 2023")]
    [InlineData("[>50000][$-7041E]d;[$-409]d mmm yyyy", "1 ม.ค. 2566")]
    [InlineData("[>50000]0;[$€-7041E]d mmm yyyy", "€1 Jan 2023")]
    [InlineData("[>50000]B2d;d mmm yyyy", "1 Jan 2023")]
    [InlineData("[>50000][$-409]d;B2d mmmm yyyy", "9 Jamada El Thaniah 1444")]
    public void A_later_section_takes_what_its_own_tag_asks_for_from_the_first_one(string code, string expected) =>
        Render(code, Serial).Segments.ShouldBe([new OutText(expected)]);

    /// <summary><c>400</c> is the machine's own locale, whichever that is: its years too.</summary>
    [Theory]
    [InlineData("ja-JP", "令 05")]
    [InlineData("zh-TW", " 2023")]
    [InlineData("zh-CN", " 23")]
    public void A_year_behind_an_era_is_read_in_the_locale_of_the_machine(string machine, string expected) =>
        Displayed.Text(RenderIn("[$-400]gg yy", Serial, ExpectedStrings.Culture(machine)).Segments).ShouldBe(expected);

    /// <summary>Taiwan's own tag has Taiwan's numerals, in any spelling. Read in Excel 16.0.20625 on 2026-12-31.</summary>
    [Theory]
    [InlineData("[DBNum1][$-zh-TW]General")]
    [InlineData("[DBNum1][$-zh-tw]General")]
    [InlineData("[DBNum1][$-zh-Hant-TW]General")]
    public void The_tag_of_Taiwan_has_its_own_numerals(string code) =>
        Displayed.Text(Render(code, 45_061.75).Segments).ShouldBe("四萬五千○六十一.七五");

    /// <summary>
    /// A later section has the numerals of the country the first one names: China's for a tag that names none,
    /// though its month names are Taiwan's. Read in Excel 16.0.20625 on 2026-12-31.
    /// </summary>
    [Theory]
    [InlineData("[$-4]0;[DBNum2]-0", "-肆伍零陆贰")]
    [InlineData("[$-4]0;[DBNum2]-General", "-肆万伍仟零陆拾壹.柒伍")]
    [InlineData("[$-zh]0;[DBNum2]-0", "-肆伍零陆贰")]
    [InlineData("[$-804]0;[DBNum2]-0", "-肆伍零陆贰")]
    [InlineData("[$-404]0;[DBNum2]-0", "-肆伍零陸貳")]
    [InlineData("[$-zh-Hant]0;[DBNum2]-0", "-肆伍零陸貳")]
    public void A_later_section_has_the_numerals_of_the_first_ones_country(string code, string expected) =>
        Displayed.Text(Render(code, -45_061.75).Segments).ShouldBe(expected);

    // ---- Rule 2: the two system formats ----

    /// <param name="code">The system-format modifier.</param>
    /// <param name="pattern">The pattern §15 rule 2 expands it to.</param>
    /// <param name="value">A serial whose rendering the pattern can show.</param>
    /// <param name="expected">What the expansion renders.</param>
    [Theory]
    [InlineData("[$-F800]", FormatSectionScanner.SystemLongDatePattern, Serial, "Sunday, January 1, 2023")]
    [InlineData("[$-F800]dddd, mmmm dd, yyyy", FormatSectionScanner.SystemLongDatePattern, Serial, "Sunday, January 1, 2023")]
    [InlineData("[$-F800]dddd\\,\\ mmmm\\ dd\\,\\ yyyy", FormatSectionScanner.SystemLongDatePattern, Serial, "Sunday, January 1, 2023")]
    [InlineData("[$-f800]yyyy", FormatSectionScanner.SystemLongDatePattern, Serial, "Sunday, January 1, 2023")]
    [InlineData("[$-x-sysdate]dddd, mmmm dd, yyyy", FormatSectionScanner.SystemLongDatePattern, Serial, "Sunday, January 1, 2023")]
    [InlineData("\"x\"[$-F800]\"y\"", FormatSectionScanner.SystemLongDatePattern, Serial, "Sunday, January 1, 2023")]
    [InlineData("[$-F800]0.00", FormatSectionScanner.SystemLongDatePattern, Serial, "Sunday, January 1, 2023")]
    [InlineData("[$-F400]", FormatSectionScanner.SystemTimePattern, SerialWithTime, "6:00:00 PM")]
    [InlineData("[$-F400]h:mm:ss AM/PM", FormatSectionScanner.SystemTimePattern, SerialWithTime, "6:00:00 PM")]
    [InlineData("[$-x-systime]h:mm:ss AM/PM", FormatSectionScanner.SystemTimePattern, SerialWithTime, "6:00:00 PM")]
    [InlineData("[$-F400]yyyy", FormatSectionScanner.SystemTimePattern, SerialWithTime, "6:00:00 PM")]
    public void Rule_2_prints_the_system_format_once_whatever_stands_beside_the_modifier(
        string code,
        string pattern,
        double value,
        string expected)
    {
        CompiledFormat expanded = Compile(code);
        CompiledFormat written = Compile(pattern);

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
            .ShouldBe([new OutText("Sonntag, Januar 1, 2023")]);

        // And a locale modifier beside it does not carry into it, on either side.
        Render("[$-407][$-F800]", Serial).Segments
            .ShouldBe([new OutText("Sunday, January 1, 2023")]);
        Render("[$-F800][$-407]", Serial).Segments
            .ShouldBe([new OutText("Sunday, January 1, 2023")]);
    }

    [Fact]
    public void Rule_2_keeps_the_sections_colour_and_condition()
    {
        CompiledFormat compiled = Compile("[Red][>5][$-F800]dddd;0.0");

        compiled.Sections[0].Color.ShouldBe(0xFF0000FFu);
        compiled.Sections[0].Condition.ShouldBe(new SectionCondition(CondOp.Greater, 5));
        Render("[Red][>5][$-F800]dddd;0.0", 2).Segments.ShouldBe([new OutText("2.0")]);
    }

    [Fact]
    public void Rule_2_leaves_a_text_section_its_text()
    {
        Compile("[$-F800]dddd;@").Diagnostics.Count.ShouldBe(1);
        new NumberFormatEngine().Format(CellValue.ForText("abc"), Compile("[$-F800]@")).Segments
            .ShouldBe([new OutText("abc")]);
    }

    [Theory]
    [InlineData("dddd, d MMMM yyyy", "HH:mm:ss", "Sunday, 1 January 2023", "18:00:00")]
    [InlineData("d' de 'MMMM' de 'yyyy", "h.mm.ss tt", "1 de January de 2023", "6.00.00 PM")]
    public void Rule_2_prints_the_stated_machines_own_patterns_and_reports_nothing(
        string longDate,
        string longTime,
        string date,
        string time)
    {
        RegionalComposition machine = BuiltInFormatCodes.Compose(Machine(longDate, longTime));
        var engine = new NumberFormatEngine(machine);
        CompiledFormat dated = engine.Compile("[$-F800]dddd, mmmm dd, yyyy", CultureSpec.EnUs, date1904: false, Palette);
        CompiledFormat timed = engine.Compile("[$-F400]h:mm:ss AM/PM", CultureSpec.EnUs, date1904: false, Palette);

        dated.Diagnostics.ShouldBeEmpty();
        timed.Diagnostics.ShouldBeEmpty();
        engine.Format(CellValue.ForNumber(Serial), dated).Segments.ShouldBe([new OutText(date)]);
        engine.Format(CellValue.ForNumber(SerialWithTime), timed).Segments.ShouldBe([new OutText(time)]);
    }

    [Fact]
    public void A_long_date_no_format_code_can_spell_leaves_the_pinned_one_and_its_report()
    {
        var engine = new NumberFormatEngine(BuiltInFormatCodes.Compose(Machine("gg yyyy", "HH:mm:ss")));
        CompiledFormat compiled = engine.Compile("[$-F800]", CultureSpec.EnUs, date1904: false, Palette);

        Only(compiled).Kind.ShouldBe(DiagnosticKind.SystemFormatExpanded);
        engine.Format(CellValue.ForNumber(Serial), compiled).Segments
            .ShouldBe([new OutText("Sunday, January 1, 2023")]);
    }

    /// <summary>A character of the machine's pattern prints as itself, also where a code would read it.</summary>
    [Theory]
    [InlineData("dddd * d MMMM", "Sunday * 1 January")]
    [InlineData("d_MMMM", "1_January")]
    [InlineData("d MMMM [yyyy]", "1 January [2023]")]
    [InlineData("d MMMM 2 yyyy", "1 January 2 2023")]
    [InlineData("d; MMMM", "1; January")]
    [InlineData("_' de '\"", "_ de \"")]
    public void A_machines_long_date_prints_its_characters_as_they_stand(string longDate, string printed)
    {
        var engine = new NumberFormatEngine(BuiltInFormatCodes.Compose(Machine(longDate, "HH:mm:ss")));
        CompiledFormat compiled = engine.Compile("[$-F800]dddd", CultureSpec.EnUs, date1904: false, Palette);

        compiled.Diagnostics.ShouldBeEmpty(longDate);
        engine.Format(CellValue.ForNumber(44_927), compiled).Segments.ShouldBe([new OutText(printed)], longDate);
    }

    /// <summary>
    /// The machine's time does the same for <c>[$-F400]</c>. The printed column is what Windows prints for
    /// the pattern (<c>GetTimeFormatEx</c>).
    /// </summary>
    [Theory]
    [InlineData("HH_mm_ss", "18_00_00")]
    [InlineData("HH*mm*ss", "18*00*00")]
    [InlineData("HH:mm:ss [24]", "18:00:00 [24]")]
    [InlineData("HH'h'mm'm'ss_'s'", "18h00m00_s")]
    [InlineData("h:mm:ss;tt", "6:00:00;PM")]
    public void A_machines_time_prints_its_characters_as_they_stand(string longTime, string printed)
    {
        var engine = new NumberFormatEngine(BuiltInFormatCodes.Compose(Machine("dddd, d MMMM yyyy", longTime)));
        CompiledFormat compiled = engine.Compile("[$-F400]h:mm", CultureSpec.EnUs, date1904: false, Palette);

        compiled.Diagnostics.ShouldBeEmpty(longTime);
        engine.Format(CellValue.ForNumber(SerialWithTime), compiled).Segments.ShouldBe([new OutText(printed)], longTime);
    }

    /// <summary>
    /// A profile is a file a person writes, so its long date can hold anything. A <c>_</c> or a <c>*</c>
    /// before a quoted word takes the quote with it, and the word's letters then stand bare in the code.
    /// </summary>
    [Theory]
    [InlineData("_' de '\"")]
    [InlineData("*'e'\"")]
    [InlineData("d MMMM_'g'\"")]
    public void A_machines_long_date_never_ends_a_conversion(string longDate)
    {
        var engine = new NumberFormatEngine(BuiltInFormatCodes.Compose(Machine(longDate, "HH:mm:ss")));

        CompiledFormat compiled = Should.NotThrow(
            () => engine.Compile("[$-F800]dddd", CultureSpec.EnUs, date1904: false, Palette));

        engine.Format(CellValue.ForNumber(Serial), compiled).ShouldNotBeNull();
    }

    private static RegionalProfile Machine(string longDate, string longTime) => new(
        "test", "en-US", 1033, "M/d/yyyy", longDate, "HH:mm", longTime, "/", ":", ",", ".", ",", "$", 0, 1, "AM", "PM", 0);

    [Theory]
    [InlineData("[$-1F800]", Serial, "Sunday, January 1, 2023")]
    [InlineData("[$-1F400]", SerialWithTime, "6:00:00 PM")]
    [InlineData("[$USD -F800]", Serial, "Sunday, January 1, 2023")]
    public void High_bits_and_a_currency_beside_a_system_format_change_nothing(
        string code,
        double value,
        string expected)
    {
        Only(Compile(code)).Kind.ShouldBe(DiagnosticKind.SystemFormatExpanded);
        Render(code, value).Segments.ShouldBe([new OutText(expected)]);
    }

    // ---- Rule 4's boundary, as behaviour ----

    // ---- §15's opening paragraph: the five fields the section culture decides ----

    [Fact]
    public void The_section_cultures_designators_are_the_modifiers_and_not_the_engines()
    {
        // The last of §15's five fields, and the other one no modifier reaches today: §10.4 says
        // `AM/PM` renders "the culture designators", and §15 says which culture that is for a
        // section carrying a modifier. hi-IN's are lowercase where en-US's are not, so the two
        // renderings differ in a character rather than in a separator.
        //
        // What is asserted is *which culture* the designator came from, so the expectation is read out of
        // the snapshot rather than transcribed.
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

    // ---- "the section culture": the modifier's scope is its own section ----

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
