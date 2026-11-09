using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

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

    // ---- §10.1 rules 1, 6 and 7: the serials with no date, and the one that renders signed ----

    /// <summary>
    /// Rule 6's cases, each hashing with W2111 and each carrying the value that caused it so the
    /// report can name it. The bound is FS-01 §4.4's; OPEN-19 owns what Excel really prints.
    /// </summary>
    /// <remarks>
    /// A negative serial under 1904 is <b>not</b> one of these any more — rule 7 renders it — but a
    /// negative past the magnitude gate still is, which is the −1×10³⁰⁰ row: rule 7 takes the sign
    /// out and hands the decomposer a magnitude no serial can hold, so the answer is rule 6's and
    /// not rule 7's.
    /// </remarks>
    /// <param name="value">The cached value.</param>
    /// <param name="date1904">The date system.</param>
    [Theory]
    [InlineData(2_958_466d, false)]
    [InlineData(2_957_004d, true)]
    [InlineData(1e15, false)]
    [InlineData(1e300, true)]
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
    /// Rule 1 keeps its own code under 1900 and rule 7 takes the 1904 negative — and rule 7 is not
    /// a report at all: the cell renders, so there is nothing to say about it. W2106's published
    /// wording names the 1900 system and would be false on the other row.
    /// </summary>
    [Fact]
    public void A_negative_serial_reports_the_rule_that_words_it()
    {
        Render("m/d/yyyy", -1, date1904: false).Diagnostics.ShouldHaveSingleItem()
            .Code.ShouldBe(NumberFormatWarnings.NegativeDateUnder1900);

        FormatResult under1904 = Render("m/d/yyyy", -1, date1904: true);
        under1904.Segments.ShouldBe([new OutText("-1/2/1904")]);
        under1904.Diagnostics.ShouldBeEmpty();
    }

    /// <summary>
    /// §10.1 rule 7, against the grid RE-34 read out of licensed Excel
    /// (<c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §7.2): emit <c>-</c>, then render on
    /// <c>|S|</c>. Every negative row of that grid's two date columns is here.
    /// </summary>
    /// <remarks>
    /// <para>The four fractional values are what says the serial is <c>floor(|v|)</c> and not
    /// §10.2 step 2's nearer day: −1.5 is the date of serial 1, where a round-to-nearer-day gives
    /// serial 2, and −0.5 is the date of serial 0 where it gives serial 1. Both are exact ties, so
    /// they also fail a round-half-away applied to the magnitude.</para>
    /// <para>−1×10⁻⁷ is the sign's own row: it rounds to a magnitude of zero at every unit, so a
    /// sign read off the rounded count instead of off <c>v</c> renders <c>1/1/1904</c> here and
    /// passes every other row.</para>
    /// </remarks>
    /// <param name="code">A date-only format code from the grid.</param>
    /// <param name="value">The cached value.</param>
    /// <param name="expected">What Excel printed for it.</param>
    [Theory]
    [InlineData("m/d/yyyy", -0.5, "-1/1/1904")]
    [InlineData("m/d/yyyy", -1d, "-1/2/1904")]
    [InlineData("m/d/yyyy", -1.5, "-1/2/1904")]
    [InlineData("m/d/yyyy", -2.25, "-1/3/1904")]
    [InlineData("m/d/yyyy", -1e-7, "-1/1/1904")]
    [InlineData("m/d/yyyy", -36d, "-2/6/1904")]
    [InlineData("m/d/yyyy", 0d, "1/1/1904")]
    [InlineData("d-mmm-yy", -0.5, "-1-Jan-04")]
    [InlineData("d-mmm-yy", -1d, "-2-Jan-04")]
    [InlineData("d-mmm-yy", -1.5, "-2-Jan-04")]
    [InlineData("d-mmm-yy", -2.25, "-3-Jan-04")]
    [InlineData("d-mmm-yy", -1e-7, "-1-Jan-04")]
    [InlineData("d-mmm-yy", -36d, "-6-Feb-04")]
    [InlineData("d-mmm-yy", 0d, "1-Jan-04")]

    // `mm:ss` carries no elapsed token, so it is a DATE section (§5 step 3) reached with a
    // sub-day unit — the arm where rule 7 keeps §10.2 step 2 rather than flooring.
    [InlineData("mm:ss", -0.5, "-00:00")]
    [InlineData("mm:ss", -1d, "-00:00")]
    [InlineData("mm:ss", -1.5, "-00:00")]
    [InlineData("mm:ss", -2.25, "-00:00")]
    [InlineData("mm:ss", -36d, "-00:00")]
    [InlineData("mm:ss", 0d, "00:00")]
    public void Rule_7_renders_a_negative_1904_serial_the_way_Excel_printed_it(
        string code,
        double value,
        string expected)
    {
        FormatResult result = Render(code, value, date1904: true);

        result.Segments.ShouldBe([new OutText(expected)], code);
        result.Class.ShouldBe(ValueClass.Date, code);
        result.NumericHashEligible.ShouldBeTrue(code);

        // Rule 7 is a rendering and not a deviation, so nothing is reported for it.
        result.Diagnostics.ShouldBeEmpty(code);

        // The 1900 control, which is what makes the asymmetry observed rather than assumed: the
        // same bytes, the same code, and every negative hash-fills — −1×10⁻⁷ included, which is the
        // row that says rule 1 is read off `v` rather than off the count §10.2 step 2 made of it.
        FormatResult under1900 = Render(code, value, date1904: false);
        if (value < 0)
        {
            under1900.Segments.ShouldBe([new OutFill('#')], code);
            under1900.Diagnostics.ShouldHaveSingleItem().Code
                .ShouldBe(NumberFormatWarnings.NegativeDateUnder1900, code);
        }
    }

    /// <summary>
    /// §10.1 rule 1's <b>subject</b>: the serial the cell carries, read ahead of §10.2 step 2 — not
    /// the count step 2 made of it. Every value here rounds to a magnitude of <b>zero</b> at the
    /// section's displayed unit, so a rule 1 asked about that count finds it non-negative and
    /// prints the 1900 epoch's day zero; asked about <c>v</c> it hashes, which is what Excel did
    /// (<c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §7.2 hash-filled −1×10⁻⁷ under every
    /// date and elapsed code it carried).
    /// </summary>
    /// <remarks>
    /// <para>The 1904 half of each row is the control that keeps this from passing for the wrong
    /// reason — the same value, the same rounding to zero, and rule 7's minus in front of the
    /// epoch. A renderer that had merely stopped rounding, or that treated a tiny magnitude as a
    /// special case, would move both halves rather than one.</para>
    /// <para><c>-0.4</c> is <c>NUM/date-tokens</c> <c>A23</c>'s value, and <c>-1e-7</c> the grid's
    /// own. The elapsed side of the same reading is
    /// <c>ElapsedRenderingTests.Rule_4s_1900_arm_reads_its_sign_off_the_value</c>.</para>
    /// </remarks>
    /// <param name="code">A date code whose displayed unit rounds the value below away.</param>
    /// <param name="value">A negative whose magnitude is under half a displayed unit.</param>
    /// <param name="renders1904">What rule 7 prints for the same value under 1904.</param>
    [Theory]
    [InlineData("m/d/yyyy", -1e-7, "-1/1/1904")]
    [InlineData("m/d/yyyy", -0.4, "-1/1/1904")]
    [InlineData("d-mmm-yy", -0.4, "-1-Jan-04")]
    [InlineData("mm:ss", -1e-7, "-00:00")]
    public void Rule_1_is_read_off_the_value_and_not_off_step_2s_count(
        string code,
        double value,
        string renders1904)
    {
        FormatResult result = Render(code, value, date1904: false);

        result.Segments.ShouldBe([new OutFill('#')], code);
        result.Class.ShouldBe(ValueClass.Date, code);
        result.NumericHashEligible.ShouldBeTrue(code);
        FormatDiagnostic rule1 = result.Diagnostics.ShouldHaveSingleItem();
        rule1.Code.ShouldBe(NumberFormatWarnings.NegativeDateUnder1900, code);
        rule1.MessageArgs.ShouldBeEmpty(code);

        Render(code, value, date1904: true).Segments.ShouldBe([new OutText(renders1904)], code);
    }

    /// <summary>
    /// The <b>zero row</b> of the same 1900 grid, which is the only row of it that renders — and
    /// therefore the control that says rule 1's gate is the sign rather than a small magnitude.
    /// Excel printed these three
    /// (<c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §7.2, the 1900 table's `0` row), and
    /// they are the values a gate spelled <c>v &lt;= 0</c>, or read off a sign bit, or moved ahead
    /// of the decimal conversion, would have hashed instead.
    /// </summary>
    /// <remarks>
    /// The elapsed half of the same row is
    /// <c>ElapsedRenderingTests.The_1900_grids_zero_row_renders_under_every_elapsed_code</c>.
    /// Between them the two make §7.2's claim — every cell of its six format columns, in both
    /// systems — checkable rather than asserted in prose: the negatives of both systems are the two
    /// grid theories above, and this row is what those theories' <c>value &lt; 0</c> guard skips.
    /// </remarks>
    /// <param name="code">A date code from the grid.</param>
    /// <param name="expected">What Excel printed for zero under it in a 1900 workbook.</param>
    [Theory]
    [InlineData("m/d/yyyy", "1/0/1900")]
    [InlineData("d-mmm-yy", "0-Jan-00")]
    [InlineData("mm:ss", "00:00")]
    public void The_1900_grids_zero_row_renders_under_every_date_code(string code, string expected)
    {
        FormatResult result = Render(code, 0d, date1904: false);

        result.Segments.ShouldBe([new OutText(expected)], code);
        result.Diagnostics.ShouldBeEmpty(code);

        // Negative zero is the same cell: `-0.0 < 0` is false, so nothing about it reaches rule 1.
        Render(code, -0.0, date1904: false).Segments.ShouldBe([new OutText(expected)], code);
    }

    /// <summary>
    /// Rule 7's minus goes ahead of the <b>whole</b> rendering, the way §10.5 rule 4's does — so a
    /// section opening with a literal renders the sign before that literal, and a fill or skip
    /// still breaks the segment run after it.
    /// </summary>
    [Fact]
    public void Rule_7_emits_the_minus_ahead_of_the_whole_rendering()
    {
        Render("\"on \"m/d/yyyy", -1, date1904: true).Segments
            .ShouldBe([new OutText("-on 1/2/1904")]);

        Render("m/d*-_)yyyy", -1, date1904: true).Segments.ShouldBe(
            [new OutText("-1/2"), new OutFill('-'), new OutSkip(')'), new OutText("1904")]);
    }

    /// <summary>
    /// Rule 7's <c>floor(|S|)</c> is the <b>day</b> unit's alone. §10.1 rule 7's second bullet says
    /// a section that does display a time keeps §10.2 step 2 at that finer unit, so <c>u</c> = one
    /// day is the only unit at which the signed arm and the ordinary one part — and the measured
    /// grid cannot say so by itself, because every negative it carries has a day fraction that is a
    /// whole number of hours and its one sub-day date code, <c>mm:ss</c>, therefore prints
    /// <c>-00:00</c> for all seven rows.
    /// </summary>
    /// <remarks>
    /// An arm that took the whole days for <em>every</em> negative rather than only for a date-only
    /// section would drop the time from each of these — <c>-0:00</c>, <c>-1/2/1904 0:00</c> — and
    /// still pass every row of the grid theory above.
    /// </remarks>
    /// <param name="code">A date section that displays a time.</param>
    /// <param name="value">The cached value.</param>
    /// <param name="expected">What step 2's rounding at the finer unit gives it.</param>
    [Theory]
    [InlineData("h:mm", -2.5, "-12:00")]
    [InlineData("m/d/yyyy h:mm", -1.5, "-1/2/1904 12:00")]
    [InlineData("m/d/yyyy h:mm", -1.7, "-1/2/1904 16:48")]
    [InlineData("m/d/yyyy h:mm", -2.25, "-1/3/1904 6:00")]
    public void Rule_7_keeps_step_2s_rounding_at_every_unit_below_the_day(
        string code,
        double value,
        string expected)
    {
        FormatResult result = Render(code, value, date1904: true);

        result.Segments.ShouldBe([new OutText(expected)], code);
        result.Diagnostics.ShouldBeEmpty(code);
    }

    /// <summary>
    /// The ceiling rule 7's magnitude is measured against is the <b>1904</b> system's — serial
    /// 2 957 003, where FS-01 §4.4 stops that system — and not the 1900 system's 2 958 465. The two
    /// are the 1 462 days apart that separate the epochs, so an arm reaching for the wrong constant
    /// would render 1 462 negatives no year token can print instead of hashing them; every value
    /// the theories above carry is orders of magnitude clear of both bounds and would not notice.
    /// </summary>
    [Fact]
    public void Rule_7s_magnitude_is_bounded_by_the_1904_ceiling()
    {
        FormatResult last = Render("m/d/yyyy", -2_957_003d, date1904: true);
        last.Segments.ShouldBe([new OutText("-12/31/9999")]);
        last.Diagnostics.ShouldBeEmpty();

        FormatResult past = Render("m/d/yyyy", -2_957_004d, date1904: true);
        past.Segments.ShouldBe([new OutFill('#')]);
        FormatDiagnostic rule6 = past.Diagnostics.ShouldHaveSingleItem();
        rule6.Code.ShouldBe(NumberFormatWarnings.DateSerialOutOfRange);

        // W2111 names the value the workbook carried, sign and all — not the magnitude rule 7
        // handed the decomposer.
        rule6.MessageArgs.ShouldBe(new object?[] { -2_957_004d });
    }

    /// <summary>
    /// Rule 7's sign is <c>v &lt; 0</c>, which a negative zero is not: it prints the epoch with no
    /// minus in front of it, exactly as the grid's own <c>0</c> row does. <c>ElapsedRenderingTests</c>
    /// makes the same statement about rule 4, and the two arms read the sign in two places.
    /// </summary>
    [Fact]
    public void Rule_7_prints_no_sign_for_a_negative_zero()
    {
        Render("m/d/yyyy", -0.0, date1904: true).Segments.ShouldBe([new OutText("1/1/1904")]);
        Render("d-mmm-yy", -0.0, date1904: true).Segments.ShouldBe([new OutText("1-Jan-04")]);

        // And rule 1 does not fire on it either, from the other side: the 1900 system's day zero
        // prints rather than hashing.
        FormatResult under1900 = Render("m/d/yyyy", -0.0, date1904: false);
        under1900.Segments.ShouldBe([new OutText("1/0/1900")]);
        under1900.Diagnostics.ShouldBeEmpty();
    }

    /// <summary>
    /// Rule 7's <c>floor</c> is taken on the fifteen significant digits §10.2's arithmetic runs
    /// over and not on the double, which is what the decomposer's own remark claims and nothing
    /// else asks it. −1.999 999 999 999 999 8 is the double a hair below 2, and fifteen digits make
    /// it 2, so it prints the date of serial 2; <see cref="Math.Floor(double)"/> would answer serial
    /// 1 and print the day before.
    /// </summary>
    /// <remarks>
    /// The second value is the control that keeps this from passing for the wrong reason: it is
    /// below 2 by more than a fifteen-digit rounding can absorb, so it really is serial 1, and an
    /// arm that had rounded to the nearer day rather than flooring the decimal would fail it.
    /// </remarks>
    [Fact]
    public void Rule_7s_floor_is_taken_on_the_15_digit_decimal()
    {
        Render("m/d/yyyy", -1.9999999999999998, date1904: true).Segments
            .ShouldBe([new OutText("-1/3/1904")]);

        Render("m/d/yyyy", -1.99999999999998, date1904: true).Segments
            .ShouldBe([new OutText("-1/2/1904")]);
    }

    /// <summary>
    /// <c>DateRenderer.HashFill</c> stopped taking the date system when rule 7 landed: it tells §10.1
    /// rule 1's W2106 from rule 6's W2111 by the status alone, resting on the claim that a
    /// decomposition can only report <see cref="DateSerialStatus.Negative"/> for a 1900 workbook.
    /// W2106's published wording names the 1900 system, so the day that claim stops holding a 1904
    /// cell carries a warning that is false about it. This is the sweep that says it holds — across
    /// both decomposers, every unit either of them can be given, and both sides of the magnitude
    /// gate and the serial bound.
    /// </summary>
    [Fact]
    public void No_negative_under_1904_can_report_W2106_whatever_the_section()
    {
        string[] codes =
        [
            "m/d/yyyy", "d-mmm-yy", "yyyy", "mm:ss", "m/d/yyyy h:mm", "h:mm:ss.000",
            "[h]:mm", "[h]:mm:ss", "[mm]:ss", "[ss].000",
        ];

        double[] values =
        [
            -1e-7, -0.5, -1d, -1.5, -2.25, -36d,
            -2_957_003d, -2_957_004d, -9_999_999d, -1e7, -1e15, -1e300,
        ];

        foreach (string code in codes)
        {
            foreach (double value in values)
            {
                string where = FormattableString.Invariant($"{code} at {value}");
                foreach (FormatDiagnostic diagnostic in Render(code, value, date1904: true).Diagnostics)
                {
                    diagnostic.Code.ShouldNotBe(NumberFormatWarnings.NegativeDateUnder1900, where);
                }
            }
        }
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
    /// <remarks>
    /// This is what makes rule 1's gate on <c>v</c> deliberately the <em>second</em> question the
    /// decomposer asks and not the first: −∞ is negative, so a gate hoisted ahead of the decimal
    /// conversion would answer W2106 for it and claim a 1900 calendar reading of a value that has
    /// none.
    /// </remarks>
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
    /// §10.2 step 3's <c>floor</c> and plain truncation coincide, because no negative count reaches
    /// step 3: §10.1 rule 1 refuses one arm outright and rule 7 takes the sign off the other, and
    /// the population the two operators disagree over is exactly the negatives. That is what
    /// licenses the decomposer's plain <c>/</c> — this test is the claim, across every unit either
    /// decomposition can be given and both date systems.
    /// </summary>
    /// <remarks>
    /// Asked of <see cref="DateSerial.Decompose"/> rather than through a rendering, because a
    /// rendering cannot show a count that never arrives. Before rule 1 read its subject off
    /// <c>v</c>, step 3 <em>did</em> see negative counts and the difference was observable — a
    /// truncating step 3 rendered <c>-0.0003</c> under <c>hh:mm</c> as day zero where flooring
    /// hashed it. Both now hash for rule 1's own reason, so the operator is unobservable and the
    /// invariant that makes it so is what has to be pinned instead.
    /// </remarks>
    [Fact]
    public void No_negative_count_reaches_step_3_so_floor_and_truncation_coincide()
    {
        DisplayUnit[] units =
        [
            DisplayUnit.Day, DisplayUnit.Hour, DisplayUnit.Minute, DisplayUnit.Second,
            DisplayUnit.SubSecond(3),
        ];

        double[] values = [-1e-7, -0.0003, -0.0004, -0.5, -1.5, -2.25, -36d];

        foreach (DisplayUnit unit in units)
        {
            foreach (double value in values)
            {
                string where = FormattableString.Invariant($"{unit} at {value}");

                // Rule 1's arm: no decomposition at all, so step 3 was never reached.
                DateSerial.Decompose(value, unit, date1904: false).Status
                    .ShouldBe(DateSerialStatus.Negative, where);

                // Rule 7's arm: a decomposition, and every field of it a magnitude — the sign is
                // carried by `Negative` alone, which is what leaves step 3 nothing signed to floor.
                DateSerialParts parts = DateSerial.Decompose(value, unit, date1904: true);
                parts.Status.ShouldBe(DateSerialStatus.Mapped, where);
                parts.Negative.ShouldBeTrue(where);
                parts.Year.ShouldBeGreaterThanOrEqualTo(1904, where);
                parts.Month.ShouldBeGreaterThanOrEqualTo(1, where);
                parts.Day.ShouldBeGreaterThanOrEqualTo(1, where);
                parts.Hour24.ShouldBeGreaterThanOrEqualTo(0, where);
                parts.Minute.ShouldBeGreaterThanOrEqualTo(0, where);
                parts.Second.ShouldBeGreaterThanOrEqualTo(0, where);
                parts.SubSecond.ShouldBeGreaterThanOrEqualTo(0L, where);
            }
        }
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
    /// §10.5's sections are a different kind and a different renderer, so an elapsed code does not
    /// fall into this one: <c>[h]</c> absorbs the day the date renderer would have printed, which is
    /// the one difference visible from here. <see cref="ElapsedRenderingTests"/> owns the rest.
    /// </summary>
    [Fact]
    public void An_elapsed_section_does_not_come_through_the_date_renderer()
    {
        Render("[h]:mm", 1.5, date1904: false).Segments.ShouldBe([new OutText("36:00")]);

        // The same value through a date section, where the day is a serial and not 24 more hours.
        Render("hh:mm", 1.5, date1904: false).Segments.ShouldBe([new OutText("12:00")]);
    }

    /// <summary>
    /// §6 step 2 decides which value a date section is <em>applied</em> to, and §10.1 rule 1 reads
    /// that value rather than the cell's. Under a two-or-three-section code step 2.2 hands the
    /// negative branch <c>|v|</c> — "no auto minus; sign must come from section literals" — so the
    /// serial the ladder sees is positive and there is nothing for rule 1 or rule 6 to hash.
    /// </summary>
    /// <remarks>
    /// Every date fixture and every other test here is a one-section code, where §6's value and the
    /// cell's are the same number; this is the only case that can tell them apart. It is asserted
    /// beside <see cref="ElapsedRenderingTests"/>'s twin on purpose — the two renderers must not
    /// disagree about which <c>v</c> §6 hands them.
    /// </remarks>
    /// <param name="code">A multi-section code whose negative branch is a date section.</param>
    /// <param name="date1904">The date system.</param>
    /// <param name="expected">What §6 step 2.2 plus §10.1 render.</param>
    [Theory]
    [InlineData("m/d/yyyy;m/d/yyyy", false, "1/1/1900")]
    [InlineData("m/d/yyyy;m/d/yyyy", true, "1/2/1904")]
    [InlineData("m/d/yyyy;\"was \"m/d/yyyy", false, "was 1/1/1900")]
    [InlineData("m/d/yyyy;m/d/yyyy;m/d/yyyy", false, "1/1/1900")]
    public void A_date_section_renders_the_value_S6_applied_it_to(
        string code,
        bool date1904,
        string expected)
    {
        FormatResult result = Render(code, -1, date1904);

        result.Segments.ShouldBe([new OutText(expected)], code);

        // Silently: no serial was ever negative, so neither rule 1's W2106 nor rule 6's W2111 fires.
        result.Diagnostics.ShouldBeEmpty(code);
    }

    /// <summary>
    /// The control for the theory above: a <b>one</b>-section code is §6 step 2.1, which hands the
    /// section the value as it stands, so the negative serial still reaches §10.1 signed and gets
    /// the rule its own system words. This is the pair that says the fix was to §6's value and not
    /// to §10.1's ladder — and under 1904 the two roads now differ in their <em>output</em> as
    /// well as their diagnostic, because step 2.2's <c>|v|</c> prints no minus and rule 7's does.
    /// </summary>
    [Fact]
    public void A_one_section_date_code_reaches_S10_with_the_sign_on()
    {
        Render("m/d/yyyy", -1, date1904: false).Diagnostics.ShouldHaveSingleItem()
            .Code.ShouldBe(NumberFormatWarnings.NegativeDateUnder1900);

        Render("m/d/yyyy", -1, date1904: true).Segments.ShouldBe([new OutText("-1/2/1904")]);
        Render("m/d/yyyy;m/d/yyyy", -1, date1904: true).Segments.ShouldBe([new OutText("1/2/1904")]);
    }

    /// <summary>
    /// The same rule with the colour §14 carries out of the section §6 selected, on the spelling a
    /// workbook actually writes: <c>m/d/yyyy;[Red]m/d/yyyy</c>. Separate from the theory above
    /// because the assertion is the override rather than the digits — and it is the negative branch
    /// that owns the colour here, so a rendering that reached §10 through <c>S[0]</c> would carry
    /// none.
    /// </summary>
    [Fact]
    public void The_negative_branch_of_a_date_code_keeps_its_own_colour()
    {
        FormatResult result = Render("m/d/yyyy;[Red]m/d/yyyy", -1, date1904: false);

        result.Segments.ShouldBe([new OutText("1/1/1900")]);
        result.ColorOverride.ShouldBe(0xFF0000FFu);
        result.Diagnostics.ShouldBeEmpty();
    }

    /// <summary>
    /// §6 step 2.3's three-way split with a date section on two of its arms, spelled so the arms can be
    /// told apart: the theory above pins <c>k ≥ 3</c> with <c>m/d/yyyy</c> three times, where any
    /// of the three renders the string the case expects. Here <c>S[1]</c> is a different code from
    /// <c>S[0]</c>, so the negative row says both halves of step 2.3's middle arm — the section it
    /// picks <em>and</em> the <c>|v|</c> it hands it.
    /// </summary>
    /// <param name="value">The cell value, one per arm of step 2.3.</param>
    /// <param name="expected">The section step 2.3 selects, applied to the value it hands it.</param>
    [Theory]
    [InlineData(1, "1/1/1900")]
    [InlineData(-1, "Jan-00")]
    [InlineData(0, "zero")]
    public void A_three_section_date_code_splits_the_way_S6_step_2_3_words_it(
        double value,
        string expected)
    {
        FormatResult result = Render("m/d/yyyy;mmm-yy;\"zero\"", value, date1904: false);

        // −1 is `Jan-00` and not `#`: `S[1]` was applied to 1, the serial §10.1 rule 2 maps to
        // 1900-01-01, so the two-digit year is the epoch's own `00`.
        result.Segments.ShouldBe([new OutText(expected)], expected);
        result.Diagnostics.ShouldBeEmpty(expected);
    }

    /// <summary>
    /// The other half of the claim, and the case that says the fix was to read §6's value rather
    /// than to take <c>|v|</c> wherever a date section meets a negative: §6 step 1 is
    /// <b>conditional</b> mode, where "the value is never negated by selection" whatever the
    /// selected section's kind is. So a negative reaches §10 signed even under a two-section code,
    /// and hashes with the diagnostic its own system words — the pair the one-section control above
    /// asserts, now with a second section present to make the mode the only difference.
    /// </summary>
    /// <remarks>
    /// A <c>Math.Abs</c> inside <see cref="DateRenderer"/>, or one applied in the engine on section
    /// count alone, renders <c>1/1/1900</c> here and passes every other case in this file.
    /// </remarks>
    [Fact]
    public void A_conditional_mode_date_code_reaches_S10_sign_preserved()
    {
        FormatResult under1900 = Render("[<0]m/d/yyyy;m/d/yyyy", -1, date1904: false);
        under1900.Segments.ShouldBe([new OutFill('#')]);
        under1900.Diagnostics.ShouldHaveSingleItem()
            .Code.ShouldBe(NumberFormatWarnings.NegativeDateUnder1900);

        // Under 1904 the sign-preserved value renders rather than hashing (rule 7), and the minus
        // it prints is the evidence that §6 step 1 handed §10 a negative: step 2.2's |v| prints
        // `1/2/1904`, the same digits with no sign.
        FormatResult under1904 = Render("[<0]m/d/yyyy;m/d/yyyy", -1, date1904: true);
        under1904.Segments.ShouldBe([new OutText("-1/2/1904")]);
        under1904.Diagnostics.ShouldBeEmpty();

        // And the condition is doing the selecting, not merely making the code hash: the same
        // program on a value `C0` rejects takes step 1.3's unconditional `S[1]`, sign-preserved.
        Render("[<0]m/d/yyyy;m/d/yyyy", 1, date1904: false).Segments
            .ShouldBe([new OutText("1/1/1900")]);
    }

    // ---- the claims the fixture and the tests above still leave unpinned ----

    /// <summary>
    /// §10.1 rule 6 rests on an identity between two modules — "This rule is the remainder of FS-01
    /// §4.4, the normative serial mapping rules 1–4 restate" — so this mapping and
    /// <see cref="Rendlio.Model.DateSerial"/> have to be one function over integer serials: the same
    /// ladder, the same two fictitious dates, the same two bounds, and <c>InvalidDate</c> in exactly
    /// the places this module has a status other than <see cref="DateSerialStatus.Mapped"/> — on the
    /// serial this module actually asks about, which rule 7 makes <c>|S|</c> under 1904.
    /// </summary>
    /// <remarks>
    /// They are two independent implementations of it — Hinnant's shift-to-March arithmetic on a day
    /// count here, <see cref="DateOnly"/> there — and nothing compared them. Moving either 1900
    /// epoch by a day, or either bound by one, leaves both modules' own suites green.
    /// </remarks>
    /// <param name="date1904">The date system.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_two_modules_that_map_a_serial_to_a_date_are_one_function(bool date1904)
    {
        DateSerial.MaxSerial1900.ShouldBe((long)Rendlio.Model.DateSerial.MaxDays1900);
        DateSerial.MaxSerial1904.ShouldBe((long)Rendlio.Model.DateSerial.MaxDays1904);

        DateSystem system = date1904 ? DateSystem.Date1904 : DateSystem.Date1900;
        int compared = 0;
        foreach (long serial in SweptSerials(date1904))
        {
            string where = FormattableString.Invariant($"serial {serial} under {system}");
            DateSerialParts parts = DateSerial.Decompose(serial, DisplayUnit.Day, date1904);

            // §10.1 rule 7 is where the two modules stop being the same function of the same
            // argument and stay the same function: a negative serial under 1904 renders, and what
            // it renders is §4.4's answer for |S|, which is the serial this module asks about. So
            // the sweep asks §4.4 the question rule 7 asks it, and the sign is asserted separately
            // — §4.4 itself still has no date for a negative serial in either system, which is the
            // whole reason its gate did not move.
            bool signed = date1904 && serial < 0;
            parts.Negative.ShouldBe(signed, where);
            DateParts? normative =
                Rendlio.Model.DateSerial.SerialToDateParts(signed ? -serial : serial, system);

            (parts.Status == DateSerialStatus.Mapped).ShouldBe(normative is not null, where);
            if (normative is not DateParts expected)
            {
                continue;
            }

            (parts.Year, parts.Month, parts.Day)
                .ShouldBe((expected.Year, expected.Month, expected.Day), where);
            compared++;
        }

        // A sweep that walked nothing would agree with anything.
        compared.ShouldBeGreaterThan(700);
    }

    /// <summary>
    /// §10.1 rule 5's parenthesis is a claim about the whole range — the 1900 table "coincides with
    /// real weekdays from serial 61 on" — and it is a joint claim about the table and the calendar
    /// arithmetic that produces the date beside it. The fixture pins the table itself: any rotation
    /// of a seven-entry mod-7 lookup moves all five of its weekday cases at once. What no case can
    /// see is the coincidence holding <em>across the range</em>, so a mis-stepped year rule far from
    /// 1900 moves the date and the weekday together and stays green. Below serial 61 the property
    /// holds one day out, because Excel believes 1900-01-01 was a Sunday and it was a Monday: that
    /// is the leap bug's other half, and it is asserted rather than skipped.
    /// </summary>
    /// <remarks>
    /// The comparison is on <see cref="DateSerialParts.Weekday"/>, the index into a Sunday-first
    /// <see cref="CultureSpec.DayNames"/>; that the index is what a <c>dddd</c> token prints is
    /// already pinned by the fixture under 1900 and by
    /// <see cref="The_1904_system_maps_from_its_own_epoch_and_its_own_weekday_table"/> under 1904.
    /// </remarks>
    /// <param name="date1904">The date system.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_weekday_table_is_the_real_weekday_wherever_rule_5_says_it_coincides(bool date1904)
    {
        int real = 0;
        int shifted = 0;
        foreach (long serial in SweptSerials(date1904))
        {
            DateSerialParts parts = DateSerial.Decompose(serial, DisplayUnit.Day, date1904);

            // Serials 0 and 60 under 1900 are the two dates the Gregorian calendar does not have, so
            // there is no real weekday to compare them to; the fixture pins both by name.
            if (parts.Status != DateSerialStatus.Mapped
                || parts.Day == 0
                || (!date1904 && serial == 60))
            {
                continue;
            }

            string where = FormattableString.Invariant($"serial {serial}");
            int calendar = (int)new DateOnly(parts.Year, parts.Month, parts.Day).DayOfWeek;
            if (date1904 || serial > 60)
            {
                parts.Weekday.ShouldBe(calendar, where);
                real++;
            }
            else
            {
                parts.Weekday.ShouldBe((calendar + 6) % 7, where);
                shifted++;
            }
        }

        real.ShouldBeGreaterThan(700);
        shifted.ShouldBe(date1904 ? 0 : 59);
    }

    /// <summary>
    /// §10.2 step 2's own worked sentence: "a date-only code rounds its serial to the nearer day,
    /// and 44927.75 therefore prints 2023-01-02 under yyyy-mm-dd and 1/1/2023 18:00 under
    /// m/d/yyyy h:mm". Plain truncation is already caught one test up, by
    /// <see cref="The_rounding_happens_at_the_finest_displayed_unit"/>'s <c>.99999</c> fraction, and
    /// exactly one case in the module reaches the <em>half</em> — OPEN-20's other pinned site,
    /// <c>NUM/invalid-formats</c> A9's <c>1234.5</c> under <c>mm/dd/yyyy</c> — a positive value
    /// clear of both fictitious dates, asserted in a fixture about dropped <c>B2</c> tokens. What is
    /// added here is the half below zero, the half landing on each fictitious date in turn, and the
    /// FS's own worked value. OPEN-20 is a row about this composition, which is what makes the
    /// shipped reading the thing to pin rather than to leave implied.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="value">The cached value.</param>
    /// <param name="expected">What §10.2 step 2 and §10.1 make of it.</param>
    [Theory]
    // The FS's sentence itself, both halves: one serial, and an unrelated time token in the code
    // moves the displayed calendar day.
    [InlineData("yyyy-mm-dd", 44_927.75, "2023-01-02")]
    [InlineData("m/d/yyyy h:mm", 44_927.75, "1/1/2023 18:00")]
    // roundHalfAway, at the half and either side of it. 44926.5 is the case that tells it from
    // round-half-to-even: away from zero it is 44927, to even it would stay 44926.
    [InlineData("yyyy-mm-dd", 44_927.5, "2023-01-02")]
    [InlineData("yyyy-mm-dd", 44_926.5, "2023-01-01")]
    [InlineData("yyyy-mm-dd", 44_927.4999, "2023-01-01")]
    // The half lands on each of §10.1's fictitious dates in turn: 59.5 rounds up onto the leap day
    // the calendar never had, 60.5 rounds up off it.
    [InlineData("m/d/yyyy", 59.5, "2/29/1900")]
    [InlineData("m/d/yyyy", 60.5, "3/1/1900")]
    // And onto day zero from below, which since RE-864 only a non-negative value can do: the Fact
    // below fixes the boundary at zero, where §10.1 rule 1 now draws it.
    [InlineData("m/d/yyyy", 0.4999, "1/0/1900")]
    [InlineData("m/d/yyyy", 0.5, "1/1/1900")]
    // §10.1 rule 2's day token renders a zero, padded like any other day when the code says so.
    [InlineData("mm/dd/yyyy", 0d, "01/00/1900")]
    public void A_date_only_code_rounds_its_serial_to_the_nearer_day(
        string code,
        double value,
        string expected) =>
        Render(code, value, date1904: false).Segments.ShouldBe([new OutText(expected)], code);

    /// <summary>
    /// Where the theory above stops: §10.1 rule 1 draws its line at <b>zero</b>, and §10.2 step 2's
    /// rounding cannot move it in either direction. Below zero every magnitude hashes, however
    /// small — the two values here bracket the half step 2 rounds at — and at and above zero the
    /// rounding is the only thing deciding the day, which is what is left of <b>OPEN-20</b>.
    /// </summary>
    /// <remarks>
    /// This is the boundary <c>NUM/date-tokens</c> A21–A23 sit on: all three of those cells are now
    /// on the hashing side, so the fixture alone no longer says where the line is and this does.
    /// The negative-zero rows are the sharp end — <c>-0.0 &lt; 0</c> is false, so a rule 1 spelled
    /// with <c>&lt;=</c> or read off a sign bit would hash the 1900 epoch's own day zero.
    /// </remarks>
    [Fact]
    public void Rule_1s_boundary_is_zero_and_step_2_cannot_move_it()
    {
        foreach (double below in new[] { -0.4999, -0.5 })
        {
            string where = FormattableString.Invariant($"{below}");
            FormatResult hashed = Render("m/d/yyyy", below, date1904: false);

            hashed.Segments.ShouldBe([new OutFill('#')], where);
            hashed.Diagnostics.ShouldHaveSingleItem().Code
                .ShouldBe(NumberFormatWarnings.NegativeDateUnder1900, where);
        }

        foreach (double atOrAbove in new[] { -0.0, 0d, 0.4999 })
        {
            string where = FormattableString.Invariant($"{atOrAbove}");
            FormatResult rendered = Render("m/d/yyyy", atOrAbove, date1904: false);

            rendered.Segments.ShouldBe([new OutText("1/0/1900")], where);
            rendered.Diagnostics.ShouldBeEmpty(where);
        }
    }

    /// <summary>
    /// A negative serial reaches §10.1 by one of two roads — the magnitude early-out, which reads
    /// the sign off the decimal triple before any multiply, and rule 1's own gate on <c>v</c>,
    /// which runs after it — and both have to word it the same way. Nothing else crosses them:
    /// −9 999 999 and −10⁷ straddle the early-out's threshold exactly, at
    /// <c>MagnitudeExponent</c> 6 and 7, so this theory is what says the road taken does not decide
    /// whether the answer is W2106 or W2111.
    /// </summary>
    /// <remarks>
    /// Under 1904 the same straddle separates rule 7 from rule 6, which is the sharper half of the
    /// claim: rule 7 takes the sign out and hands the decomposer a <em>magnitude</em>, so the
    /// early-out's own sign branch is unreachable from that arm and what bounds it is the
    /// magnitude gate. −9 999 999 is inside the gate and past 9999-12-31, so it is W2111 by the
    /// serial bound; −10⁷ is W2111 by the gate; −1 renders. An implementation that kept passing
    /// the signed value through would answer <see cref="DateSerialStatus.Negative"/> for the two
    /// large ones and render them.
    /// </remarks>
    /// <param name="value">A negative cached value, either side of the early-out's threshold.</param>
    /// <param name="renders1904">What rule 7 prints for it, or null when rule 6 hashes it.</param>
    [Theory]
    [InlineData(-1d, "-1/2/1904")]
    [InlineData(-0.5, "-1/1/1904")]
    [InlineData(-9_999_999d, null)]
    [InlineData(-1e7, null)]
    [InlineData(-1e300, null)]
    public void A_negative_serial_takes_rule_1_under_1900_and_rule_7_or_6_under_1904(
        double value,
        string? renders1904)
    {
        FormatResult under1900 = Render("m/d/yyyy", value, date1904: false);
        FormatResult under1904 = Render("m/d/yyyy", value, date1904: true);

        under1900.Segments.ShouldBe([new OutFill('#')]);
        FormatDiagnostic rule1 = under1900.Diagnostics.ShouldHaveSingleItem();
        rule1.Code.ShouldBe(NumberFormatWarnings.NegativeDateUnder1900);

        // W2106's template has no hole, so the value would be an argument nothing can print.
        rule1.MessageArgs.ShouldBeEmpty();

        if (renders1904 is string signed)
        {
            under1904.Segments.ShouldBe([new OutText(signed)]);
            under1904.Diagnostics.ShouldBeEmpty();
            return;
        }

        under1904.Segments.ShouldBe([new OutFill('#')]);
        FormatDiagnostic rule6 = under1904.Diagnostics.ShouldHaveSingleItem();
        rule6.Code.ShouldBe(NumberFormatWarnings.DateSerialOutOfRange);

        // The cell's own value, sign and all — W2111 names what the workbook carried, not the
        // magnitude rule 7 handed the decomposer.
        rule6.MessageArgs.ShouldBe(new object?[] { value });
    }

    /// <summary>
    /// Every diagnostic this renderer raises, formatted through the table the report adapter will
    /// build — with the arguments the emitter really supplies rather than a placeholder count's
    /// worth of them. <c>NumberFormatWarningsTests</c> formats each published row against synthetic
    /// arguments, which says the templates are well formed and nothing about the call sites: a
    /// W2111 emitted with no argument throws <see cref="FormatException"/> in the adapter, at
    /// conversion time, and nothing in this module would have moved.
    /// </summary>
    [Fact]
    public void Every_diagnostic_this_renderer_emits_formats_with_the_arguments_it_supplies()
    {
        var table = WarningMessageTable.Create(
            NumberFormatWarnings.Rows.Select(
                static row => new WarningMessageDefinition(row.Code, row.Template)));

        var messages = new List<string>();
        foreach ((double Value, bool Date1904) each in new[]
        {
            (-1d, false),
            (-1e300, false),
            (2_958_466d, false),
            (-1e300, true),
            (2_957_004d, true),
        })
        {
            FormatDiagnostic diagnostic = Render("m/d/yyyy", each.Value, each.Date1904).Diagnostics
                .ShouldHaveSingleItem();

            messages.Add(table.Format(diagnostic.Code, diagnostic.MessageArgs));
        }

        // Both wordings reached, and W2111's hole really filled: an argument that never arrived
        // would have thrown above, and one that is ignored would read the same for two values.
        messages.ShouldContain("Negative date/time value under 1900 date system; cell hashed");
        messages.ShouldContain(static message => message.Contains("2958466", StringComparison.Ordinal));
        messages.ShouldContain(static message => message.Contains("2957004", StringComparison.Ordinal));
    }

    /// <summary>
    /// §10's names and designators come from the section's <see cref="CultureSpec"/>, and until now
    /// nothing could tell: every fixture case and every test above runs under en-US, so a renderer
    /// carrying its own English month, day and designator tables would be green throughout. Six of
    /// <see cref="CultureSpec"/>'s ten fields are reachable only through a date section, and the
    /// §15 locale child's row 27 needs all six wired.
    /// </summary>
    [Fact]
    public void Every_name_a_date_section_prints_comes_from_the_section_culture()
    {
        // 44927 is 2023-01-01 — a Sunday by §10.1 rule 5 — at midnight, and 44927.75 is 18:00 the
        // same day. Every sentinel carries its own index, so a right array read at a wrong index
        // fails here too.
        const string Code = "dddd ddd mmmm mmm mmmmm h AM/PM";

        RenderIn(Sentinels(), Code, 44_927).Segments
            .ShouldBe([new OutText("WEEKDAY0 DAB0 MONTH1 MAB1 M 12 AM-SENTINEL")]);
        RenderIn(Sentinels(), Code, 44_927.75).Segments
            .ShouldBe([new OutText("WEEKDAY0 DAB0 MONTH1 MAB1 M 6 PM-SENTINEL")]);

        // 45000 is 2023-03-15, a Wednesday, so both indices move.
        RenderIn(Sentinels(), "dddd ddd mmmm mmm", 45_000).Segments
            .ShouldBe([new OutText("WEEKDAY3 DAB3 MONTH3 MAB3")]);
    }

    /// <summary>
    /// §18 row 27, rendered today. Its fixture home is <c>NUM/locale-lcid</c> — the §15 child's, per
    /// FS-02's Fixtures table — but everything in it that is not the modifier is this child's, and
    /// the row is what the "a <c>.</c> in a date section is a literal" correction was made for:
    /// de-DE's decimal separator is a comma, so a <c>.</c> read as the decimal point would print
    /// <c>1,</c> here. Asserted through the real §15.4 snapshot rather than a substituted spec,
    /// because that is the half the sentinels above cannot reach.
    /// </summary>
    [Fact]
    public void The_locale_row_S18_already_states_renders_verbatim_through_the_snapshot() =>
        Render("[$-407]dddd, d. mmmm yyyy", 44_927, date1904: false).Segments
            .ShouldBe([new OutText("Sonntag, 1. Januar 2023")]);

    /// <summary>
    /// §10.1 rule 6 tests the serial §10.2 step 2 produced, not the value the cell carries — so the
    /// finest displayed unit decides whether the last day of the range is inside it. One value,
    /// three codes: rounded at the day it lands past 9999-12-31 and hashes, rounded at the minute it
    /// stays on 9999-12-31 and prints.
    /// </summary>
    [Fact]
    public void Rule_6_tests_the_rounded_serial_so_the_displayed_unit_decides_the_bound()
    {
        const double PastTheHalf = DateSerial.MaxSerial1900 + 0.6;

        FormatResult hashed = Render("yyyy-mm-dd", PastTheHalf, date1904: false);

        hashed.Segments.ShouldBe([new OutFill('#')]);
        hashed.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.DateSerialOutOfRange);

        Render("yyyy-mm-dd hh:mm", PastTheHalf, date1904: false).Segments
            .ShouldBe([new OutText("9999-12-31 14:24")]);
        Render("yyyy-mm-dd", DateSerial.MaxSerial1900 + 0.4, date1904: false).Segments
            .ShouldBe([new OutText("9999-12-31")]);

        // The widest count §10.2 step 4 ever divides: the top of the range at the finest unit a date
        // section can display, 2.56 × 10¹⁴ subsecond ticks.
        Render("yyyy-mm-dd hh:mm:ss.000", DateSerial.MaxSerial1900 + 0.5, date1904: false).Segments
            .ShouldBe([new OutText("9999-12-31 12:00:00.000")]);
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

    /// <summary>
    /// The serials the two sweeps walk: every one of the first four hundred — where both fictitious
    /// dates, the epoch switch and the whole of §10.1 rules 2–4 live — then a stride to the top of
    /// the range, then the two serials either side of the system's bound and two negatives. The
    /// stride is coprime with 7 so it does not settle onto one column of the weekday table.
    /// </summary>
    /// <param name="date1904">The date system, which decides where the bound is.</param>
    /// <returns>The serials, ascending within each run.</returns>
    private static IEnumerable<long> SweptSerials(bool date1904)
    {
        long max = date1904 ? DateSerial.MaxSerial1904 : DateSerial.MaxSerial1900;
        for (long serial = 0; serial <= 400; serial++)
        {
            yield return serial;
        }

        for (long serial = 401; serial < max - 1; serial += 4_507)
        {
            yield return serial;
        }

        yield return max - 1;
        yield return max;
        yield return max + 1;
        yield return max + 2;
        yield return -1;
        yield return -2;
    }

    /// <summary>
    /// en-US with every name and designator replaced by a sentinel carrying its own index, so a
    /// renderer reading the right array at the wrong index fails as loudly as one reading a table of
    /// its own. Months are numbered from one and weekdays from zero, matching how §10 indexes them.
    /// </summary>
    /// <returns>The spec.</returns>
    private static CultureSpec Sentinels() => CultureSpec.EnUs with
    {
        MonthNames = [.. Enumerable.Range(1, 12).Select(static month => "MONTH" + Index(month))],
        MonthAbbr = [.. Enumerable.Range(1, 12).Select(static month => "MAB" + Index(month))],
        DayNames = [.. Enumerable.Range(0, 7).Select(static day => "WEEKDAY" + Index(day))],
        DayAbbr = [.. Enumerable.Range(0, 7).Select(static day => "DAB" + Index(day))],
        AmDesignator = "AM-SENTINEL",
        PmDesignator = "PM-SENTINEL",
    };

    private static string Index(int value) => value.ToString(CultureInfo.InvariantCulture);
}
