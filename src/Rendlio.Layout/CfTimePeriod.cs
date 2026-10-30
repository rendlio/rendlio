using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.7's table: does a cell's cached serial fall in one of the ten windows a
/// <c>timePeriod</c> rule can name, anchored at the run's reference date?
/// </summary>
/// <remarks>
/// <para><b>Every window is anchored at R and only at R.</b> §5.7 derives all ten from the reference
/// date — <c>weekStart</c> is applied to R, never to the cell's date — so this type reads the cell
/// for one thing only: which day, and which calendar month, its serial names.</para>
/// <para><b>The serial → date mapping is FS-01 §4.4's</b>, through
/// <see cref="DateSerial.SerialToDateParts"/>. Deriving a date here instead would be a second epoch
/// in the tree, and the two anomalies §4.4 is normative about — serial 0 and, in the 1900 system,
/// serial 60 — are exactly the values a re-derivation gets wrong.</para>
/// <para><b>Day arithmetic runs on day numbers, month arithmetic on month indices</b>, rather than
/// on <see cref="DateOnly.AddDays"/> and <see cref="DateOnly.AddMonths"/>. Both of those throw at
/// the ends of the calendar, and R comes from a command-line option, so
/// <c>--reference-date 0001-01-01</c> with a <c>yesterday</c> rule would otherwise be an exception
/// rather than the empty answer §5.7 gives it. Integer arithmetic is total and cannot overflow at
/// these magnitudes.</para>
/// </remarks>
internal static class CfTimePeriod
{
    /// <summary>Whether §5.7's table matches a cell holding <paramref name="value"/>.</summary>
    /// <param name="period">The rule's <c>@timePeriod</c>, or <see langword="null"/> when it states none.</param>
    /// <param name="value">The cell's cached value.</param>
    /// <param name="context">The run's reference date and date system.</param>
    /// <returns>Whether the rule matches.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="value"/> or <paramref name="context"/> is null.
    /// </exception>
    internal static bool Matches(TimePeriod? period, CellValue value, CfEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(context);

        // FS-04 OPEN 21 (c): a `timePeriod` rule whose @timePeriod is absent, or outside
        // ST_TimePeriod's ten values, reaches the model as null (FS-01's parse reports the second
        // as W2010 and keeps the rule). §5.7's table is keyed on that attribute and names no
        // default, so the rule states no window and matches nothing. W2503 is still raised for it,
        // because §5.7's cadence is "every timePeriod rule".
        if (period is not TimePeriod window)
        {
            return false;
        }

        // §5.7: "Cell matches when it is numeric and …". A text cell holding what a human reads as
        // a date is not numeric and never matches — dates are Numbers in this model (§2).
        if (CfMatcher.AsNumber(value) is not double serial)
        {
            return false;
        }

        // §5.7's `d = floor(serial)`. SerialToDateParts takes the floor itself for the calendar
        // part, so this is the FS sentence made visible rather than a second truncation.
        if (DateSerial.SerialToDateParts(Math.Floor(serial), context.DateSystem) is not DateParts date)
        {
            // FS-04 OPEN 21 (a): §4.4's InvalidDate — a negative serial, or one past 9999-12-31.
            // §5.7 presumes a d and states no rule for a serial that has none, so the documented
            // fallback is that the rule does not match this cell.
            return false;
        }

        return window switch
        {
            // §5.7's three month rows compare calendar months, and every DateParts §4.4 produces
            // names one — including the two that are not Gregorian dates. So these are answered
            // from the parts directly, which is also FS-04 OPEN 21 (b)'s documented reading.
            TimePeriod.ThisMonth => InMonth(date, context.ReferenceDate, offset: 0),
            TimePeriod.LastMonth => InMonth(date, context.ReferenceDate, offset: -1),
            TimePeriod.NextMonth => InMonth(date, context.ReferenceDate, offset: 1),

            // The other seven are windows of consecutive calendar days. OPEN 21 (b) again: §4.4's
            // day zero and its fictitious 1900 leap day are on no such window, because every day
            // of one is a date the Gregorian calendar has and neither of those two is.
            _ => Gregorian(date) is DateOnly day && InDayWindow(window, context.ReferenceDate, day),
        };
    }

    /// <summary>§5.7's seven day-window rows, in day-number space.</summary>
    /// <param name="period">One of the seven.</param>
    /// <param name="reference">§5.7's R.</param>
    /// <param name="date">The cell's date.</param>
    /// <returns>Whether the window contains it.</returns>
    private static bool InDayWindow(TimePeriod period, DateOnly reference, DateOnly date)
    {
        int r = reference.DayNumber;
        int d = date.DayNumber;

        // §5.7: "weeks start Sunday; weekStart(x) = x − dow(x) where dow is 0 for Sunday … 6 for
        // Saturday". That is System.DayOfWeek's own numbering, so the cast is the definition and
        // not a coincidence to be re-mapped. Note it is dow(R), never dow(d) — the window is
        // anchored at the reference date and the cell's own weekday never enters.
        int weekStart = r - (int)reference.DayOfWeek;

        return period switch
        {
            TimePeriod.Today => d == r,
            TimePeriod.Yesterday => d == r - 1,
            TimePeriod.Tomorrow => d == r + 1,
            TimePeriod.Last7Days => d >= r - 6 && d <= r,
            TimePeriod.ThisWeek => InWeek(d, weekStart),
            TimePeriod.LastWeek => InWeek(d, weekStart - 7),
            TimePeriod.NextWeek => InWeek(d, weekStart + 7),
            _ => throw new ArgumentOutOfRangeException(
                nameof(period),
                period,
                "Not one of FS-04 §5.7's day-window rows."),
        };

        static bool InWeek(int day, int start) => day >= start && day <= start + 6;
    }

    /// <summary>
    /// §5.7's month rows: <c>d</c> is in the calendar month of R shifted by
    /// <paramref name="offset"/> months.
    /// </summary>
    /// <param name="date">The cell's date parts.</param>
    /// <param name="reference">§5.7's R.</param>
    /// <param name="offset">−1, 0 or +1 month.</param>
    /// <returns>Whether the month contains it.</returns>
    /// <remarks>
    /// Compared as a month index rather than by shifting a date, so January and December roll over
    /// into the neighbouring year by arithmetic — and so R in the first or last month the calendar
    /// has answers "no month contains it" instead of throwing.
    /// </remarks>
    private static bool InMonth(DateParts date, DateOnly reference, int offset) =>
        MonthIndex(date.Year, date.Month) == MonthIndex(reference.Year, reference.Month) + offset;

    /// <summary>A calendar month as one number, so month arithmetic is integer arithmetic.</summary>
    private static int MonthIndex(int year, int month) => (year * 12) + month - 1;

    /// <summary>
    /// The Gregorian date §4.4's parts name, or <see langword="null"/> for the two they name that
    /// the Gregorian calendar does not have: day zero of January 1900, and 29 February 1900.
    /// </summary>
    /// <param name="date">The parts.</param>
    /// <returns>The date, or <see langword="null"/>.</returns>
    /// <remarks>
    /// Tested by day-of-month range rather than by catching what <see cref="DateOnly"/>'s
    /// constructor throws: §4.4 says outright that <c>DateParts.Day</c> may be 0 and that serial 60
    /// is a date "that never existed", so this is reading a documented output, not probing for a
    /// failure.
    /// </remarks>
    private static DateOnly? Gregorian(DateParts date) =>
        date.Day >= 1 && date.Day <= DateTime.DaysInMonth(date.Year, date.Month)
            ? new DateOnly(date.Year, date.Month, date.Day)
            : null;
}
