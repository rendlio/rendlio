using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §10.1–§10.4, the parts <c>spec/fixtures/NUM/date-tokens</c> cannot reach: the 1904 system
/// (whose fixtures land with the §10.5–§10.6 sibling), the two serial bounds FS-01 §4.4 sets, the
/// grapheme rule behind <c>mmmmm</c>, and the compile-time decisions a date section rests on.
/// </summary>
/// <remarks>
/// The §18 rows, §10.3's matrix, the 1900 weekday table and §10.4's designator spellings are
/// asserted by the fixture and its shared driver instead, so they are deliberately not repeated
/// here — a second copy of an expectation is a second thing to keep in step.
/// </remarks>
public sealed class DateRenderingTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    // ---- §10.1: the arithmetic under both systems ----

    /// <summary>
    /// The three epochs §10.1 names, against an independent statement of the same dates. They are
    /// derived in the engine through <see cref="DateSerial.DaysFromCivil(int, int, int)"/> rather
    /// than written as day counts, and this is what makes that derivation checkable: a wrong epoch
    /// moves every date in the module by a day and nothing else would notice.
    /// </summary>
    [Fact]
    public void The_three_epochs_are_the_dates_S10_1_names()
    {
        // 1900-01-01 is 25 567 days before 1970-01-01: seventy years of 365 days plus the
        // seventeen leap days from 1904 to 1968, 1900 not being one of them.
        DateSerial.DaysFromCivil(1900, 1, 1).ShouldBe(-25_567);
        DateSerial.DaysFromCivil(1899, 12, 31).ShouldBe(-25_568);
        DateSerial.DaysFromCivil(1899, 12, 30).ShouldBe(-25_569);
        DateSerial.DaysFromCivil(1904, 1, 1).ShouldBe(-24_107);

        DateSerial.CivilFromDays(-25_567).ShouldBe((1900, 1, 1));
        DateSerial.CivilFromDays(-24_107).ShouldBe((1904, 1, 1));
        DateSerial.CivilFromDays(0).ShouldBe((1970, 1, 1));
    }

    /// <summary>
    /// Both bounds FS-01 §4.4 sets are the same day, 9999-12-31, and they differ by the 1 462 days
    /// the two systems differ by. §10.1 rule 6 rests on that, so it is asserted rather than assumed.
    /// </summary>
    [Fact]
    public void Both_serial_bounds_are_the_same_day_and_differ_by_the_system_offset()
    {
        (DateSerial.MaxSerial1900 - DateSerial.MaxSerial1904).ShouldBe(1462);

        DateSerial.CivilFromDays(DateSerial.DaysFromCivil(1899, 12, 30) + DateSerial.MaxSerial1900)
            .ShouldBe((9999, 12, 31));
        DateSerial.CivilFromDays(DateSerial.DaysFromCivil(1904, 1, 1) + DateSerial.MaxSerial1904)
            .ShouldBe((9999, 12, 31));
    }

    /// <param name="days">A day count relative to 1970-01-01.</param>
    [Theory]
    [InlineData(-25_569L)]
    [InlineData(-1L)]
    [InlineData(0L)]
    [InlineData(59L)]
    [InlineData(2_932_896L)]
    [InlineData(-719_468L)]
    public void The_calendar_conversion_round_trips(long days)
    {
        (int year, int month, int day) = DateSerial.CivilFromDays(days);

        DateSerial.DaysFromCivil(year, month, day).ShouldBe(days);
    }

    /// <summary>
    /// §10.1's 1904 half: <c>1904-01-01 + floor(serial)</c> with the
    /// <c>[Fri,Sat,Sun,Mon,Tue,Wed,Thu]</c> weekday table. The fixtures for the 1904 system land
    /// with the §10.5–§10.6 sibling; the arithmetic is this child's, so it is pinned here.
    /// </summary>
    /// <param name="serial">The 1904-system serial.</param>
    /// <param name="expected">What <c>dddd d mmmm yyyy</c> renders.</param>
    [Theory]
    [InlineData(0, "Friday 1 January 1904")]
    [InlineData(1, "Saturday 2 January 1904")]
    [InlineData(6, "Thursday 7 January 1904")]
    [InlineData(7, "Friday 8 January 1904")]
    [InlineData(43_465, "Sunday 1 January 2023")]
    public void The_1904_system_maps_from_its_own_epoch_and_its_own_weekday_table(
        int serial,
        string expected) =>
        Render("dddd d mmmm yyyy", serial, date1904: true).Segments
            .ShouldBe([new OutText(expected)]);

    /// <summary>
    /// The 1 462-day offset, which is 1 461 real days plus the 1900 leap bug: the same calendar day
    /// is 1 462 higher in the 1900 system.
    /// </summary>
    [Fact]
    public void The_same_day_is_1462_serials_apart_between_the_systems()
    {
        FormatResult under1900 = Render("yyyy-mm-dd", 44927, date1904: false);

        under1900.Segments.ShouldBe([new OutText("2023-01-01")]);
        Render("yyyy-mm-dd", 44927 - 1462, date1904: true).Segments.ShouldBe(under1900.Segments);
    }

    // ---- §10.1 rule 1 and rule 6: the serials with no date ----

    /// <summary>
    /// Rule 6's cases, each hashing with W2111 and each carrying the value that caused it so the
    /// report can name it. The bound is FS-01 §4.4's; OPEN-19 owns what Excel really prints.
    /// </summary>
    /// <param name="value">The cached value.</param>
    /// <param name="date1904">The date system.</param>
    [Theory]
    [InlineData(2_958_466d, false)]
    [InlineData(2_957_004d, true)]
    [InlineData(1e15, false)]
    [InlineData(1e300, true)]
    [InlineData(-1d, true)]
    [InlineData(-1e300, true)]
    public void A_serial_with_no_calendar_date_hashes_with_W2111(double value, bool date1904)
    {
        FormatResult result = Render("m/d/yyyy", value, date1904);

        result.Segments.ShouldBe([new OutFill('#')]);
        result.Class.ShouldBe(ValueClass.Date);
        result.NumericHashEligible.ShouldBeTrue();
        FormatDiagnostic diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Code.ShouldBe(NumberFormatWarnings.DateSerialOutOfRange);
        diagnostic.Kind.ShouldBe(DiagnosticKind.DateSerialOutOfRange);
        diagnostic.Status.ShouldBeNull();
        diagnostic.MessageArgs.ShouldBe(new object?[] { value });
    }

    /// <summary>
    /// The last serial that does have a date, under each system — without this the theory above
    /// would pass just as well against a renderer that hashed every large serial.
    /// </summary>
    [Fact]
    public void The_bound_itself_still_renders()
    {
        Render("yyyy-mm-dd", DateSerial.MaxSerial1900, date1904: false).Segments
            .ShouldBe([new OutText("9999-12-31")]);
        Render("yyyy-mm-dd", DateSerial.MaxSerial1904, date1904: true).Segments
            .ShouldBe([new OutText("9999-12-31")]);
    }

    /// <summary>
    /// Rule 1 keeps its own code under 1900 and rule 6 takes the 1904 negative: they are different
    /// reports about different rules, and W2106's published wording names the 1900 system.
    /// </summary>
    [Fact]
    public void A_negative_serial_reports_the_rule_that_words_it()
    {
        Render("m/d/yyyy", -1, date1904: false).Diagnostics.ShouldHaveSingleItem()
            .Code.ShouldBe(NumberFormatWarnings.NegativeDateUnder1900);
        Render("m/d/yyyy", -1, date1904: true).Diagnostics.ShouldHaveSingleItem()
            .Code.ShouldBe(NumberFormatWarnings.DateSerialOutOfRange);
    }

    /// <summary>
    /// A non-finite value has no decimal expansion, so it has no serial either. This asks the
    /// decomposer rather than <c>Format</c>, which never gets that far: the engine refuses a
    /// non-finite Number at its own boundary, section-kind-independently, and FS-01 §4.3 keeps one
    /// from arriving there at all (W1019). What is pinned is <see cref="DateSerial.Decompose"/>'s
    /// own answer — <see cref="DateSerialStatus.OutOfRange"/>, not
    /// <see cref="DateSerialStatus.Negative"/>, even for −∞, because a value with no decimal
    /// expansion has no sign to read either.
    /// </summary>
    /// <param name="value">A value with no decimal expansion.</param>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_non_finite_value_has_no_serial(double value) =>
        DateSerial.Decompose(value, DisplayUnit.Day, date1904: false).Status
            .ShouldBe(DateSerialStatus.OutOfRange);

    /// <summary>
    /// The hash fill carries the section's colour, because §14's override covers the whole cell
    /// text — the <c>#</c> fill included.
    /// </summary>
    [Fact]
    public void The_hash_fill_keeps_the_sections_colour() =>
        Render("[Red]m/d/yyyy", -1, date1904: false).ColorOverride.ShouldBe(0xFF0000FFu);

    // ---- §10.2: the rounding, and its interaction with §10.1 ----

    /// <summary>
    /// §10.2 step 2's rounding is at the finest unit the section <em>displays</em>, so one value
    /// rounds to a different place under each code. 23:59:59.6 is the FS's own example of why the
    /// rounding comes before the decomposition rather than after.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="expected">What it renders for 1900-01-01 23:59:59.6.</param>
    [Theory]
    [InlineData("yyyy-mm-dd hh:mm:ss.0", "1900-01-01 23:59:59.6")]
    [InlineData("yyyy-mm-dd hh:mm:ss", "1900-01-02 00:00:00")]
    [InlineData("yyyy-mm-dd hh:mm", "1900-01-02 00:00")]
    [InlineData("hh", "00")]
    [InlineData("yyyy-mm-dd", "1900-01-02")]
    public void The_rounding_happens_at_the_finest_displayed_unit(string code, string expected)
    {
        // Serial 1 (1900-01-01) plus 86 399.6 / 86 400 of a day, to the fifteen digits decimal15
        // keeps.
        const double Value = 1.99999537037037;

        Render(code, Value, date1904: false).Segments.ShouldBe([new OutText(expected)], code);
    }

    /// <summary>
    /// §10.2 step 3 is <c>floor</c>, not truncation. A value just below zero rounds to a negative
    /// unit count, and only flooring turns that into serial −1 and rule 1's hash; truncating
    /// towards zero would render it as day zero.
    /// </summary>
    [Fact]
    public void The_serial_is_floored_rather_than_truncated()
    {
        Render("hh:mm", -0.0004, date1904: false).Segments.ShouldBe([new OutFill('#')]);

        // The control: a shade less and it rounds to zero minutes, so serial 0 and a real render.
        Render("hh:mm", -0.0003, date1904: false).Segments.ShouldBe([new OutText("00:00")]);
    }

    // ---- §10.4 and §10.6: the token rules the fixture does not spell out ----

    /// <param name="hour">The hour of 1900-01-01.</param>
    /// <param name="expected">What <c>h:mm AM/PM</c> renders.</param>
    [Theory]
    [InlineData(0, "12:00 AM")]
    [InlineData(1, "1:00 AM")]
    [InlineData(11, "11:00 AM")]
    [InlineData(12, "12:00 PM")]
    [InlineData(13, "1:00 PM")]
    [InlineData(23, "11:00 PM")]
    public void The_twelve_hour_switch_covers_both_noon_and_midnight(int hour, string expected) =>
        Render("h:mm AM/PM", 1 + (hour / 24.0), date1904: false).Segments
            .ShouldBe([new OutText(expected)]);

    /// <summary>
    /// §10.6: the subsecond field emits the section culture's decimal separator, not a literal dot.
    /// FS-02 §18 row 34 belongs to the <c>NUM/subseconds</c> fixture; what an en-US fixture cannot
    /// see is which separator comes out, so that half is pinned here.
    /// </summary>
    [Fact]
    public void A_subsecond_field_emits_the_section_cultures_separator()
    {
        // §18 row 34's value and code, so the digits are the FS's own.
        Render("hh:mm:ss.00", 0.00001, date1904: false).Segments
            .ShouldBe([new OutText("00:00:00.86")]);

        RenderIn(Comma(), "hh:mm:ss.00", 0.00001).Segments
            .ShouldBe([new OutText("00:00:00,86")]);
    }

    /// <summary>
    /// §4's <c>mmmmm</c> is the first <b>grapheme</b> of the full month name. The cases that tell a
    /// grapheme from a UTF-16 unit are a name whose first letter carries a combining mark and one
    /// whose first letter is outside the BMP: taking <c>name[0]</c> would print a bare <c>e</c> for
    /// the first and half a surrogate pair for the second.
    /// </summary>
    /// <remarks>
    /// The non-ASCII data is written as <c>\uXXXX</c> escapes on purpose. The decomposed case is
    /// only a test at all while it stays decomposed, and an editor that normalised the source would
    /// silently turn it into the precomposed one, which any implementation passes.
    /// </remarks>
    /// <param name="monthName">The full name of January in some culture.</param>
    /// <param name="expected">Its first grapheme.</param>
    [Theory]
    [InlineData("January", "J")]
    [InlineData("1\u6708", "1")]
    [InlineData("\u091C\u0928\u0935\u0930\u0940", "\u091C")]
    [InlineData("e\u0301t\u00E9", "e\u0301")]
    [InlineData("\uD83D\uDE00x", "\uD83D\uDE00")]
    [InlineData("", "")]
    public void The_month_initial_is_the_first_grapheme_not_the_first_char(
        string monthName,
        string expected)
    {
        string[] months = [.. CultureSpec.EnUs.MonthNames];
        months[0] = monthName;
        OutSegment[] segments = expected.Length == 0 ? [] : [new OutText(expected)];

        RenderIn(With(months), "mmmmm", 1).Segments.ShouldBe(segments, monthName);
    }

    // ---- the token stream a date section can hold ----

    /// <summary>
    /// A fill and a skip break the literal run, exactly as they do in a literal-only section:
    /// layout resolves both by width and cannot do that inside an <see cref="OutText"/>.
    /// </summary>
    [Fact]
    public void A_fill_or_a_skip_in_a_date_section_breaks_the_run() =>
        Render("yyyy*-_)mm", 44927, date1904: false).Segments.ShouldBe(
        [
            new OutText("2023"),
            new OutFill('-'),
            new OutSkip(')'),
            new OutText("01"),
        ]);

    /// <summary>
    /// §4 scopes the decimal point to the numeric body, so a <c>.</c> in a date section is a
    /// literal. Under en-US both readings print a dot, which is why this is asserted on the
    /// compiled program and against a comma-separator culture rather than only on the fixture.
    /// </summary>
    [Fact]
    public void A_dot_in_a_date_section_is_a_literal_not_the_decimal_point()
    {
        CompiledFormat compiled = Compile("dd.mm.yyyy", CultureSpec.EnUs, date1904: false);

        compiled.Sections[0].Tokens.ShouldBe(
        [
            new DateToken(DateField.DayNum, 2),
            new LiteralToken("."),
            new DateToken(DateField.MonthNum, 2),
            new LiteralToken("."),
            new DateToken(DateField.Year, 4),
        ]);

        // The observable half: FS-02 §18 row 27 prints `Sonntag, 1. Januar 2023` under de-DE, whose
        // decimal separator is a comma — so a `.` read as the decimal point would print `1,` there.
        RenderIn(Comma(), "dd.mm.yyyy", 44927).Segments.ShouldBe([new OutText("01.01.2023")]);
    }

    /// <summary>
    /// §10.6's <c>ss.00</c> is untouched by the rule above: the tokenizer folds that <c>.</c> into
    /// the subsecond field before the compiler classifies the section, so it is still a separator.
    /// </summary>
    [Fact]
    public void The_rule_above_does_not_reach_a_subsecond_separator() =>
        Compile("ss.00", CultureSpec.EnUs, date1904: false).Sections[0].Tokens.ShouldBe(
        [
            new DateToken(DateField.Second, 2),
            new DateToken(DateField.SubSecond, 2),
        ]);

    /// <summary>
    /// An exponent marker in a date section is W2101 → General (OPEN-15): §5 step 3 makes the
    /// section Date or Elapsed, so §8 never runs, and §10 has no rendering for §8's marker. Without
    /// the rejection the compiled program would hold a token nothing can render.
    /// </summary>
    /// <param name="code">A code carrying both a date field and an exponent marker.</param>
    [Theory]
    [InlineData("mmE+dd")]
    [InlineData("yyyye-mm")]
    [InlineData("[h]E+mm")]
    public void An_exponent_marker_in_a_date_section_is_rejected(string code)
    {
        CompiledFormat compiled = Compile(code, CultureSpec.EnUs, date1904: false);

        compiled.Sections[0].Kind.ShouldBe(SectionKind.General, code);
        compiled.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.InvalidFormatCode, code);
    }

    /// <summary>
    /// A digit placeholder in a date section is W2101 → General (OPEN-15), for the reason one test
    /// up: §5 step 3 makes the section Date or Elapsed, so §7 — whose token a <c>0</c>, <c>#</c> or
    /// <c>?</c> is — never runs, and §10 renders no placeholder. §4 refuses the same thing spelled as
    /// a literal digit (<c>d/16</c>, in <c>NumberFormatCompilerTests</c>), so this is the reading
    /// that agrees with it rather than a new rule.
    /// </summary>
    /// <param name="code">A code carrying both a date field and a digit placeholder.</param>
    [Theory]
    [InlineData("m0")]
    [InlineData("0m")]
    [InlineData("mmm 0")]
    [InlineData("yyyy#")]
    [InlineData("m?")]
    // A `%` is admitted beside a date field (the test below) and a placeholder is not, so a code
    // carrying both is rejected for the placeholder alone.
    [InlineData("m%0")]
    // The shape a mutated `s.0000` reaches: the `.` that made those digits a subsecond field is
    // gone, so they are placeholders in a date section again.
    [InlineData("s&0000")]
    // §10.5's kind takes the same rule, and it is the sibling child's renderer that would otherwise
    // inherit the unrenderable token.
    [InlineData("[h]0")]
    // A `/` is a literal in a date section (§4), so this is not a fraction: it is two placeholders.
    [InlineData("m ?/?")]
    public void A_digit_placeholder_in_a_date_section_is_rejected(string code)
    {
        CompiledFormat compiled = Compile(code, CultureSpec.EnUs, date1904: false);

        compiled.Sections[0].Kind.ShouldBe(SectionKind.General, code);
        compiled.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.InvalidFormatCode, code);
    }

    /// <summary>
    /// A second subsecond field in one section is W2101 → General (OPEN-15). §10.2 step 1 words
    /// <em>the</em> subsecond token and §10.6 the same, and the §5 model has one displayed unit for
    /// the section to round at: <c>ss.0-ss.000</c> rounds the value at 10⁻¹ s and would then print
    /// three digits of it, <c>ss.000-ss.0</c> rounds at 10⁻³ s and would print all three at a token
    /// asking for one. Either way one of the two widths is silently wrong, with no W-code to report
    /// it. An equal-width pair is rejected too: §10.2 names one field, and first-wins versus
    /// last-wins is unmeasured whatever the widths.
    /// </summary>
    /// <param name="code">A section carrying two subsecond fields.</param>
    [Theory]
    [InlineData("ss.0-ss.000")]
    [InlineData("ss.000-ss.0")]
    [InlineData("hh:mm:ss.00 ss.00")]
    // §10.5's kind takes the same rule, for the sibling child's renderer.
    [InlineData("[h]:mm:ss.0 ss.00")]
    // The subsecond digits do not have to be adjacent to the seconds they follow, so the two fields
    // can sit either side of a literal run that looks like an ordinary time code.
    [InlineData("ss.00\"and\"ss.000")]
    public void A_second_subsecond_field_in_a_section_is_rejected(string code)
    {
        CompiledFormat compiled = Compile(code, CultureSpec.EnUs, date1904: false);

        compiled.Sections[0].Kind.ShouldBe(SectionKind.General, code);
        compiled.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.InvalidFormatCode, code);
    }

    /// <summary>
    /// The shapes none of the three rejections above may reach. §10.6's subsecond digits are a date
    /// field by the time the checks run, one per section is what §10.2 words — so a code spelling
    /// one in each of two sections spells no second unit for either — and the fourth section of four
    /// is Text however it is spelled (§3's count table), so its placeholders are OPEN-6's row, not
    /// OPEN-15's, and rejecting the code over them would take the three ordinary sections beside it
    /// down too.
    /// </summary>
    [Fact]
    public void The_rejections_reach_neither_a_lone_subsecond_field_nor_the_text_section()
    {
        Compile("hh:mm:ss.00", CultureSpec.EnUs, date1904: false).Diagnostics.ShouldBeEmpty();
        Compile("[h]:mm:ss.000", CultureSpec.EnUs, date1904: false).Diagnostics.ShouldBeEmpty();
        Compile("ss.0;ss.000", CultureSpec.EnUs, date1904: false).Diagnostics.ShouldBeEmpty();

        foreach (string code in new[] { "0;0;0;yyyy0", "0;0;0;yyyyE+0", "0;0;0;ss.0-ss.000" })
        {
            CompiledFormat compiled = Compile(code, CultureSpec.EnUs, date1904: false);

            compiled.Diagnostics.ShouldBeEmpty(code);
            compiled.Sections.Length.ShouldBe(4, code);
            compiled.Sections[^1].Kind.ShouldBe(SectionKind.Text, code);
        }
    }

    /// <summary>
    /// A <c>%</c> in a date section emits its literal and scales nothing: §10.2 step 2's formula
    /// reads <c>v</c>, and §4 puts the <c>%</c> at its position. §5 step 3 admits the combination at
    /// all because it classifies on the date field first.
    /// </summary>
    [Fact]
    public void A_percent_in_a_date_section_emits_its_literal_and_scales_nothing()
    {
        Compile("yyyy%", CultureSpec.EnUs, date1904: false).Sections[0].Kind
            .ShouldBe(SectionKind.Date);

        Render("yyyy%", 44927, date1904: false).Segments.ShouldBe([new OutText("2023%")]);
    }

    // ---- the seam: the date system rides on the compiled program ----

    /// <summary>
    /// §5's cache key is <c>(formatCode, culture, date1904)</c> and <see cref="CompiledFormat"/>
    /// carries the third component, because <see cref="INumberFormatEngine.Format"/> takes only the
    /// value and the program while §10.1 is a different function under each system.
    /// </summary>
    [Fact]
    public void The_compiled_program_carries_the_workbook_date_system()
    {
        var engine = new NumberFormatEngine();

        engine.Compile("yyyy", CultureSpec.EnUs, date1904: false, Palette).Date1904.ShouldBeFalse();
        engine.Compile("yyyy", CultureSpec.EnUs, date1904: true, Palette).Date1904.ShouldBeTrue();

        // The rejected-code substitute carries it too, or a General fallback compiled under one
        // system would answer for the other.
        engine.Compile("0;0;0;0;0", CultureSpec.EnUs, date1904: true, Palette)
            .Date1904.ShouldBeTrue();

        // And Elapsed1904Negatable stays the precompute FS-02 §5 declares: elapsed AND 1904.
        engine.Compile("[h]:mm", CultureSpec.EnUs, date1904: true, Palette)
            .Sections[0].Elapsed1904Negatable.ShouldBeTrue();
        engine.Compile("[h]:mm", CultureSpec.EnUs, date1904: false, Palette)
            .Sections[0].Elapsed1904Negatable.ShouldBeFalse();
        engine.Compile("h:mm", CultureSpec.EnUs, date1904: true, Palette)
            .Sections[0].Elapsed1904Negatable.ShouldBeFalse();
    }

    /// <summary>
    /// §10.5 is the sibling's, and its sections are a different kind — so an elapsed code still
    /// names the section that lands it rather than falling into the date renderer.
    /// </summary>
    [Fact]
    public void An_elapsed_section_is_still_staged()
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            "[h]:mm",
            CultureSpec.EnUs,
            date1904: false,
            Palette);

        Should.Throw<NotImplementedException>(
            () => engine.Format(CellValue.ForNumber(1.5), compiled))
            .Message.ShouldContain("FS-02 §10.5");
    }

    private static CompiledFormat Compile(string code, CultureSpec culture, bool date1904) =>
        new NumberFormatEngine().Compile(code, culture, date1904, Palette);

    private static FormatResult Render(string code, double value, bool date1904) =>
        RenderIn(CultureSpec.EnUs, code, value, date1904);

    private static FormatResult RenderIn(
        CultureSpec culture,
        string code,
        double value,
        bool date1904 = false)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(
            CellValue.ForNumber(value),
            engine.Compile(code, culture, date1904, Palette));
    }

    /// <summary>
    /// en-US with a comma decimal separator. A fresh engine per render keeps the §5 memo out of it:
    /// the tag is still <c>en-US</c>, so a shared engine would hand back the other spec's program.
    /// </summary>
    private static CultureSpec Comma() => CultureSpec.EnUs with { DecimalSep = "," };

    /// <summary>en-US with substituted month names, for the grapheme rule.</summary>
    private static CultureSpec With(string[] monthNames) =>
        CultureSpec.EnUs with { MonthNames = monthNames };
}
