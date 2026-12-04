using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfTimePeriod"/> — FS-04 §5.7's table at the unit, where a reference date can be moved
/// and a serial can be handed over raw.
/// </summary>
/// <remarks>
/// <para>The fixture asserts the ten windows end to end against one pinned R; this class is what
/// moves R. Three things only a unit test can reach: the boundaries of every window at once, the
/// calendar ends where date arithmetic overflows, and the serials FS-01 §4.4 maps to something other
/// than an ordinary Gregorian date — none of which a workbook can carry into the fixture without
/// making it about something else.</para>
/// <para>Dates are turned into serials by <see cref="DateSerial.SerialFrom"/> where the point is the
/// window, and written as raw serial literals where the point is the mapping — so the cases that
/// exist to pin §4.4's edges do not ask §4.4 what its edges are.</para>
/// </remarks>
public sealed class CfTimePeriodTests
{
    /// <summary>Wednesday 17 January 2024 — the fixture's R, restated so the two agree.</summary>
    private static readonly DateOnly Reference = new(2024, 1, 17);

    /// <summary>The 1900-system serial of <see cref="Reference"/>.</summary>
    private const double ReferenceSerial1900 = 45_308;

    /// <summary>The 1904-system serial of the same day — 1 462 days lower (FS-01 §4.4).</summary>
    private const double ReferenceSerial1904 = 43_846;

    [Theory]
    [InlineData(TimePeriod.Today, "2024-01-17", "2024-01-17")]
    [InlineData(TimePeriod.Yesterday, "2024-01-16", "2024-01-16")]
    [InlineData(TimePeriod.Tomorrow, "2024-01-18", "2024-01-18")]
    [InlineData(TimePeriod.Last7Days, "2024-01-11", "2024-01-17")]
    [InlineData(TimePeriod.ThisWeek, "2024-01-14", "2024-01-20")]
    [InlineData(TimePeriod.LastWeek, "2024-01-07", "2024-01-13")]
    [InlineData(TimePeriod.NextWeek, "2024-01-21", "2024-01-27")]
    [InlineData(TimePeriod.ThisMonth, "2024-01-01", "2024-01-31")]
    [InlineData(TimePeriod.LastMonth, "2023-12-01", "2023-12-31")]
    [InlineData(TimePeriod.NextMonth, "2024-02-01", "2024-02-29")]
    public void Each_window_is_the_closed_span_FS_04_5_7_states(TimePeriod window, string first, string last)
    {
        // Every one of §5.7's ten rows, stated as the inclusive span of days it admits for
        // R = 2024-01-17. Asserted over the whole span and one day past each end, so an
        // implementation off by a day at either boundary — the classic `< end` for `<= end`, or a
        // week counted from Monday — fails on the day it is wrong about rather than on an average.
        DateOnly from = Date(first);
        DateOnly to = Date(last);

        Matches(window, from.AddDays(-1)).ShouldBeFalse(first + " − 1");
        Matches(window, to.AddDays(1)).ShouldBeFalse(last + " + 1");

        for (DateOnly day = from; day <= to; day = day.AddDays(1))
        {
            Matches(window, day).ShouldBeTrue(day.ToString(CfReferenceDate.IsoFormat, CultureInfo.InvariantCulture));
        }
    }

    [Theory]
    [InlineData("2024-01-14")]
    [InlineData("2024-01-15")]
    [InlineData("2024-01-16")]
    [InlineData("2024-01-17")]
    [InlineData("2024-01-18")]
    [InlineData("2024-01-19")]
    [InlineData("2024-01-20")]
    public void The_week_starts_on_Sunday_whatever_weekday_the_reference_date_is(string reference)
    {
        // §5.7: "weeks start Sunday; weekStart(x) = x − dow(x) where dow is 0 for Sunday … 6 for
        // Saturday". These seven reference dates are one Sunday-to-Saturday run, so all seven must
        // produce the *same* window — 14th to 20th. An ISO week (Monday start) would answer
        // 15th–21st for six of them, and a "seven days back from R" reading would answer a
        // different window for every one.
        DateOnly r = Date(reference);

        Matches(TimePeriod.ThisWeek, Date("2024-01-13"), r).ShouldBeFalse(reference);
        Matches(TimePeriod.ThisWeek, Date("2024-01-14"), r).ShouldBeTrue(reference);
        Matches(TimePeriod.ThisWeek, Date("2024-01-20"), r).ShouldBeTrue(reference);
        Matches(TimePeriod.ThisWeek, Date("2024-01-21"), r).ShouldBeFalse(reference);

        // And the boundary does move: the next Sunday starts the next window.
        Matches(TimePeriod.ThisWeek, Date("2024-01-21"), Date("2024-01-21")).ShouldBeTrue();
    }

    [Fact]
    public void The_week_is_anchored_at_the_reference_date_and_never_at_the_cells_own_weekday()
    {
        // The one substitution the theory above cannot see, because there R and the cell share a
        // week: `weekStart` applied to the cell's date would make lastWeek "the week before the
        // cell", which is true of every date in the calendar. Two dates seven weeks apart, both
        // Wednesdays, so a cell-anchored reading answers true for both.
        Matches(TimePeriod.LastWeek, Date("2024-01-10")).ShouldBeTrue();
        Matches(TimePeriod.LastWeek, Date("2023-11-22")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("2024-01-15", TimePeriod.LastMonth, "2023-12-01", "2023-12-31", "2023-11-30", "2024-01-01")]
    [InlineData("2024-12-15", TimePeriod.NextMonth, "2025-01-01", "2025-01-31", "2024-12-31", "2025-02-01")]
    [InlineData("2024-01-31", TimePeriod.NextMonth, "2024-02-01", "2024-02-29", "2024-01-31", "2024-03-01")]
    [InlineData("2024-03-31", TimePeriod.LastMonth, "2024-02-01", "2024-02-29", "2024-01-31", "2024-03-01")]
    public void The_month_rows_roll_over_the_year_and_take_the_neighbouring_months_own_length(
        string reference,
        TimePeriod window,
        string first,
        string last,
        string before,
        string after)
    {
        // Two failure modes at once. January's lastMonth is December of the *previous* year and
        // December's nextMonth is January of the next, which a month-only comparison gets wrong;
        // and the 31st of a month has no counterpart in a 29-day February, which a
        // shift-the-date-then-take-its-month reading has to clamp. §5.7 says "the calendar month of
        // R plus/minus one month", so the answer is a month and never a day.
        DateOnly r = Date(reference);

        Matches(window, Date(before), r).ShouldBeFalse(before);
        Matches(window, Date(first), r).ShouldBeTrue(first);
        Matches(window, Date(last), r).ShouldBeTrue(last);
        Matches(window, Date(after), r).ShouldBeFalse(after);
    }

    [Fact]
    public void A_serial_is_read_through_the_workbooks_own_date_system()
    {
        // FS-01 §4.4's two epochs are 1 462 days apart, so the same serial names two dates four
        // years apart and the same date is two serials. A matcher that assumed 1900 would highlight
        // the wrong rows of every 1904 workbook and report nothing about it.
        MatchesSerial(TimePeriod.Today, ReferenceSerial1900, DateSystem.Date1900).ShouldBeTrue();
        MatchesSerial(TimePeriod.Today, ReferenceSerial1900, DateSystem.Date1904).ShouldBeFalse();

        MatchesSerial(TimePeriod.Today, ReferenceSerial1904, DateSystem.Date1904).ShouldBeTrue();
        MatchesSerial(TimePeriod.Today, ReferenceSerial1904, DateSystem.Date1900).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(0.5d)]
    [InlineData(0.999_999d)]
    public void Only_the_whole_day_part_of_a_serial_is_read(double fraction)
    {
        // §5.7: "d = floor(serial)". A serial carrying a time of day is the same day as its floor,
        // and the day below it is the previous one right up to the last instant.
        MatchesSerial(TimePeriod.Today, ReferenceSerial1900 + fraction, DateSystem.Date1900).ShouldBeTrue();
        MatchesSerial(TimePeriod.Yesterday, ReferenceSerial1900 - 1 + fraction, DateSystem.Date1900).ShouldBeTrue();
        MatchesSerial(TimePeriod.Today, ReferenceSerial1900 - 1 + fraction, DateSystem.Date1900).ShouldBeFalse();
    }

    [Fact]
    public void A_cell_that_is_not_a_number_never_matches_any_window()
    {
        // §5.7: "Cell matches when it is numeric and …". Text that reads as a date is the case
        // worth naming — dates are Numbers in this model (FS-04 §2), and a workbook holding
        // "2024-01-17" as text carries no serial at all.
        foreach (CellValue value in NonNumeric())
        {
            foreach (TimePeriod window in Enum.GetValues<TimePeriod>())
            {
                CfTimePeriod.Matches(window, value, Context()).ShouldBeFalse($"{window} / {value}");
            }
        }
    }

    [Fact]
    public void A_rule_stating_no_window_matches_nothing()
    {
        // FS-04 OPEN 21 (c). An absent @timePeriod, and one outside ST_TimePeriod's ten values,
        // both reach the model as null (FS-01's parse reports the second as W2010). §5.7's table is
        // keyed on that attribute and names no default, so the rule states no window — and the
        // documented fallback is that it matches nothing. It is still reported: W2503 fires for
        // "every timePeriod rule", which CfRuleCollection raises without consulting this.
        foreach (double serial in new[] { 0d, 60d, ReferenceSerial1900, ReferenceSerial1900 + 100 })
        {
            CfTimePeriod.Matches(period: null, new CellValue.Number(serial), Context()).ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData(-1d)]
    [InlineData(-0.5d)]
    [InlineData(-1_000_000_000d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_serial_with_no_calendar_date_at_all_matches_nothing(double serial)
    {
        // FS-04 OPEN 21 (a): FS-01 §4.4's InvalidDate. §5.7 presumes a d and states no rule for a
        // serial that has none, so the documented fallback is that the rule does not match — and it
        // has to be all ten windows, because "no date" cannot be inside any of them.
        foreach (DateSystem system in Enum.GetValues<DateSystem>())
        {
            foreach (TimePeriod window in Enum.GetValues<TimePeriod>())
            {
                MatchesSerial(window, serial, system).ShouldBeFalse($"{window} / {system} / {serial}");
            }
        }
    }

    [Theory]
    [InlineData(DateSystem.Date1900, DateSerial.MaxDays1900)]
    [InlineData(DateSystem.Date1904, DateSerial.MaxDays1904)]
    public void The_last_serial_each_system_maps_matches_and_the_next_one_does_not(DateSystem system, int last)
    {
        // The other end of OPEN 21 (a), and the sharper half: the boundary is a real one, so the
        // cell one serial below it is an ordinary match. 9999-12-31 is what both of these name.
        var end = new DateOnly(9999, 12, 31);

        MatchesSerial(TimePeriod.Today, last, system, end).ShouldBeTrue();
        MatchesSerial(TimePeriod.Today, last + 1, system, end).ShouldBeFalse();
        MatchesSerial(TimePeriod.ThisMonth, last + 1, system, end).ShouldBeFalse();
    }

    [Fact]
    public void FS_01s_day_zero_is_in_January_1900_and_on_no_run_of_days()
    {
        // FS-04 OPEN 21 (b), first half. FS-01 §4.4 maps 1900-system serial 0 to "day zero" of
        // January 1900 — a DateParts whose Day is 0 and which the Gregorian calendar does not have.
        // §5.7's three month rows compare calendar months and this serial has one, so they answer
        // from it; its seven day rows are runs of Gregorian dates and this is not one of those, so
        // no window of consecutive days can hold it.
        MatchesSerial(TimePeriod.ThisMonth, 0, DateSystem.Date1900, Date("1900-01-15")).ShouldBeTrue();
        MatchesSerial(TimePeriod.NextMonth, 0, DateSystem.Date1900, Date("1899-12-15")).ShouldBeTrue();
        MatchesSerial(TimePeriod.LastMonth, 0, DateSystem.Date1900, Date("1900-02-15")).ShouldBeTrue();

        foreach (DateOnly reference in new[] { Date("1900-01-01"), Date("1900-01-02"), Date("1900-01-15") })
        {
            foreach (TimePeriod window in DayWindows())
            {
                MatchesSerial(window, 0, DateSystem.Date1900, reference).ShouldBeFalse($"{window} / {reference}");
            }
        }

        // The contrast that shows this is about §4.4's mapping and not about the number 0: the same
        // serial in the 1904 system is 1904-01-01, an ordinary date, and matches ordinarily.
        MatchesSerial(TimePeriod.Today, 0, DateSystem.Date1904, Date("1904-01-01")).ShouldBeTrue();
    }

    [Fact]
    public void FS_01s_fictitious_1900_leap_day_is_in_February_1900_and_on_no_run_of_days()
    {
        // OPEN 21 (b), second half — the same reading applied to the other anomaly. 1900-system
        // serial 60 is 29 February 1900, which §4.4 calls "a date that never existed"; the real
        // calendar's 1900 has no leap day, so 1900-02-28 is serial 59 and 1900-03-01 is serial 61.
        MatchesSerial(TimePeriod.ThisMonth, 60, DateSystem.Date1900, Date("1900-02-15")).ShouldBeTrue();
        MatchesSerial(TimePeriod.LastMonth, 60, DateSystem.Date1900, Date("1900-03-15")).ShouldBeTrue();
        MatchesSerial(TimePeriod.NextMonth, 60, DateSystem.Date1900, Date("1900-01-15")).ShouldBeTrue();

        foreach (DateOnly reference in new[] { Date("1900-02-28"), Date("1900-03-01"), Date("1900-02-15") })
        {
            foreach (TimePeriod window in DayWindows())
            {
                MatchesSerial(window, 60, DateSystem.Date1900, reference).ShouldBeFalse($"{window} / {reference}");
            }
        }

        // Its neighbours are ordinary, so the hole is exactly one serial wide.
        MatchesSerial(TimePeriod.Today, 59, DateSystem.Date1900, Date("1900-02-28")).ShouldBeTrue();
        MatchesSerial(TimePeriod.Today, 61, DateSystem.Date1900, Date("1900-03-01")).ShouldBeTrue();

        // And the 1904 system has no anomaly at all: there, serial 60 is 1904-03-01.
        MatchesSerial(TimePeriod.Today, 60, DateSystem.Date1904, Date("1904-03-01")).ShouldBeTrue();
    }

    [Fact]
    public void A_reference_date_at_either_end_of_the_calendar_answers_instead_of_throwing()
    {
        // R comes from `--reference-date`, so it can be any date a user can type — including the
        // first and last the calendar has. DateOnly.AddDays and AddMonths throw off either end, so
        // the window arithmetic runs on day numbers and month indices instead; nothing here should
        // be reachable by an exception.
        foreach (TimePeriod window in Enum.GetValues<TimePeriod>())
        {
            MatchesSerial(window, 1, DateSystem.Date1900, DateOnly.MinValue).ShouldBeFalse(window.ToString());
            Should.NotThrow(() => MatchesSerial(window, DateSerial.MaxDays1900, DateSystem.Date1900, DateOnly.MaxValue));
        }

        // 9999-12-31 is the last day both the calendar and the 1900 system have, so at that R the
        // three "this" windows still hold it and the three forward ones cannot hold anything.
        var end = new DateOnly(9999, 12, 31);
        MatchesSerial(TimePeriod.Today, DateSerial.MaxDays1900, DateSystem.Date1900, end).ShouldBeTrue();
        MatchesSerial(TimePeriod.ThisWeek, DateSerial.MaxDays1900, DateSystem.Date1900, end).ShouldBeTrue();
        MatchesSerial(TimePeriod.ThisMonth, DateSerial.MaxDays1900, DateSystem.Date1900, end).ShouldBeTrue();
        MatchesSerial(TimePeriod.Tomorrow, DateSerial.MaxDays1900, DateSystem.Date1900, end).ShouldBeFalse();
        MatchesSerial(TimePeriod.NextWeek, DateSerial.MaxDays1900, DateSystem.Date1900, end).ShouldBeFalse();
        MatchesSerial(TimePeriod.NextMonth, DateSerial.MaxDays1900, DateSystem.Date1900, end).ShouldBeFalse();
    }

    [Fact]
    public void All_ten_of_FS_04_5_7s_windows_are_answered()
    {
        // The census: §5.7's table has ten rows and the model's enum has ten values, so a value
        // that fell through to a default arm would come back as an exception rather than an answer.
        foreach (TimePeriod window in Enum.GetValues<TimePeriod>())
        {
            Should.NotThrow(() => Matches(window, Reference));
        }

        Enum.GetValues<TimePeriod>().Length.ShouldBe(10);
    }

    [Fact]
    public void The_matcher_routes_a_timePeriod_rule_here_rather_than_declining_it()
    {
        // The seam CfMatcher owns: §5.7's dispatch arm, exercised through the rule shape the
        // evaluator hands it. Before this child landed the same call named §5.7 and threw.
        CfRule rule = TimePeriodRule(TimePeriod.Today);

        Match(rule, Serial(ReferenceSerial1900)).ShouldBeTrue();
        Match(rule, Serial(ReferenceSerial1900 + 1)).ShouldBeFalse();
        Match(TimePeriodRule(TimePeriod.Tomorrow), Serial(ReferenceSerial1900 + 1)).ShouldBeTrue();
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () =>
            CfTimePeriod.Matches(TimePeriod.Today, null!, CfRun.Context));
        Should.Throw<ArgumentNullException>(static () =>
            CfTimePeriod.Matches(TimePeriod.Today, CellValue.Blank.Instance, null!));
    }

    /// <summary>§5.7's seven rows that are runs of consecutive days, as opposed to its three months.</summary>
    private static IEnumerable<TimePeriod> DayWindows() =>
    [
        TimePeriod.Today,
        TimePeriod.Yesterday,
        TimePeriod.Tomorrow,
        TimePeriod.Last7Days,
        TimePeriod.ThisWeek,
        TimePeriod.LastWeek,
        TimePeriod.NextWeek,
    ];

    private static IEnumerable<CellValue> NonNumeric() =>
    [
        CellValue.Blank.Instance,
        new CellValue.Text(RichText.Plain("2024-01-17")),
        new CellValue.Text(RichText.Plain("45308")),
        new CellValue.Text(RichText.Plain(string.Empty)),
        new CellValue.Boolean(true),
        new CellValue.Boolean(false),
        new CellValue.Error(CellError.NA),
        new CellValue.Error(CellError.Value),
    ];

    private static DateOnly Date(string iso) =>
        DateOnly.ParseExact(iso, CfReferenceDate.IsoFormat, CultureInfo.InvariantCulture);

    private static CellValue.Number Serial(double serial) => new(serial);

    private static CfEvaluationContext Context(DateOnly? reference = null, DateSystem system = DateSystem.Date1900) =>
        new(reference ?? Reference, system);

    /// <summary>Whether a window holds a calendar date, through the 1900 system's serial for it.</summary>
    private static bool Matches(TimePeriod window, DateOnly date, DateOnly? reference = null)
    {
        double serial = DateSerial.SerialFrom(date.ToDateTime(TimeOnly.MinValue), DateSystem.Date1900)
            ?? throw new InvalidOperationException("The date precedes the 1900 epoch.");

        return CfTimePeriod.Matches(window, Serial(serial), Context(reference));
    }

    /// <summary>Whether a window holds a raw serial, with no calendar conversion on the way in.</summary>
    private static bool MatchesSerial(
        TimePeriod window,
        double serial,
        DateSystem system,
        DateOnly? reference = null) =>
        CfTimePeriod.Matches(window, Serial(serial), Context(reference, system));

    /// <summary>
    /// §5's dispatch at one address of an empty grid — §5.7 reads neither the address nor the
    /// grid, which are §5.1's alone (<see cref="CfCellIsTests"/>), and not §5.2's cell text either.
    /// </summary>
    /// <remarks>
    /// The per-sheet services became one <see cref="CfMatchContext"/> when §5.2 landed beside §5.7,
    /// so this seam composes one where it used to pass two arguments. Every call site below is
    /// unchanged: the merge moved the helper, not the tests that read it.
    /// </remarks>
    private static bool Match(CfRule rule, CellValue value) =>
        CfMatcher.Matches(
            new CfCompiledRule(
                rule,
                Dxf: null,
                Duplicates: null,
                Refused: false,
                NoStatistics(),
                Scale: null,
                new CfPreparedRule()),
            value,
            new CellRef(1, 1),
            new CfMatchContext(CfSheetValues.Empty, new CfCellText(), Context(), new ReportBuilder(CfRun.Messages), "s"));

    /// <summary>
    /// The §7 slot for a rule handed straight to the matcher. Neither section here reads a
    /// statistic, so it is never forced, and the rules below state no range, so it is empty.
    /// </summary>
    private static Lazy<CfRangeStatistics> NoStatistics() =>
        new(() => CfSheet.Over(CfSheet.Of()));

    private static CfRule TimePeriodRule(TimePeriod window) => new(
        Priority: 1,
        Type: CfRuleType.TimePeriod,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [],
        Operator: null,
        Text: null,
        TimePeriod: window,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: true,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);
}
