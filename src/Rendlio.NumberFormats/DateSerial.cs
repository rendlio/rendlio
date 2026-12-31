namespace Rendlio.NumberFormats;

/// <summary>A serial taken apart: the calendar day, the time of day and the elapsed whole.</summary>
/// <param name="Serial">The whole days.</param>
/// <param name="Year">The year.</param>
/// <param name="Month">The month, 1–12.</param>
/// <param name="Day">The day of the month; 0 for the 1900 system's serial 0.</param>
/// <param name="Weekday">The weekday, Sunday = 0.</param>
/// <param name="SecondOfDay">The whole seconds into the day.</param>
/// <param name="SubSecond">What is left of the second, in units of 10⁻ⁿ s.</param>
internal readonly record struct DateParts(
    long Serial,
    int Year,
    int Month,
    int Day,
    int Weekday,
    int SecondOfDay,
    int SubSecond)
{
    /// <summary>The seconds since serial 0, which is what the bracketed fields count (§10.5).</summary>
    internal long ElapsedSeconds => (Serial * DateSerial.SecondsPerDay) + SecondOfDay;
}

/// <summary>
/// FS-02 §10.1–§10.2: from a serial to a date and a time. The value is rounded to a whole second — or
/// to the subseconds the section shows — and every field is then a plain cut of that: a date at 18:00
/// is that day, and 23:59:59 under <c>h:mm</c> is <c>23:59</c>.
/// </summary>
internal static class DateSerial
{
    /// <summary>The last day the 1900 system has, 9999-12-31.</summary>
    internal const long MaxSerial1900 = 2_958_465;

    /// <summary>The last day the 1904 system has, 9999-12-31.</summary>
    internal const long MaxSerial1904 = 2_957_003;

    /// <summary>The seconds of a day.</summary>
    internal const int SecondsPerDay = 86_400;

    /// <summary>
    /// The largest number of days an elapsed count without a calendar is read for. Excel sets no
    /// limit; this one keeps the seconds inside a <see cref="long"/>.
    /// </summary>
    internal const double MaxElapsedDays = 1e14;

    /// <summary>Weekdays by serial modulo 7, 1900 system: serial 0 is a Saturday, and so on through the leap bug.</summary>
    private static readonly int[] Weekday1900 = [6, 0, 1, 2, 3, 4, 5];

    /// <summary>Weekdays by serial modulo 7, 1904 system: 1904-01-01 was a Friday.</summary>
    private static readonly int[] Weekday1904 = [5, 6, 0, 1, 2, 3, 4];

    private static readonly long Epoch1900Early = DaysFromCivil(1899, 12, 31);

    private static readonly long Epoch1900Late = DaysFromCivil(1899, 12, 30);

    private static readonly long Epoch1904 = DaysFromCivil(1904, 1, 1);

    /// <summary>What serial 0 of the 1904 system is in the 1900 one.</summary>
    private static readonly long DaysTo1904 = Epoch1904 - Epoch1900Late;

    /// <summary>Takes a serial apart.</summary>
    /// <param name="magnitude">The serial without its sign.</param>
    /// <param name="subSecondDigits">How many digits of the second the section shows, 0–3.</param>
    /// <param name="date1904">The workbook's date system.</param>
    /// <param name="strict">Whether the workbook is a strict one, which counts its first days otherwise (§10.1 rule 8).</param>
    /// <param name="calendar">
    /// The calendar the day is named in, or null for a section that shows one elapsed count alone: that needs no day
    /// the system has.
    /// </param>
    /// <param name="parts">The parts.</param>
    /// <returns>Whether the system has the day.</returns>
    internal static bool TryRead(
        double magnitude,
        int subSecondDigits,
        bool date1904,
        bool strict,
        DateCalendar? calendar,
        out DateParts parts)
    {
        parts = default;
        long last = date1904 ? MaxSerial1904 : MaxSerial1900;
        if (!(magnitude < (calendar.HasValue ? last + 1 : MaxElapsedDays)))
        {
            return false;
        }

        int unitsPerSecond = subSecondDigits switch { 0 => 1, 1 => 10, 2 => 100, _ => 1000 };
        double days = Math.Floor(magnitude);
        long serial = (long)days;
        long units = (long)Math.Floor(((magnitude - days) * SecondsPerDay * unitsPerSecond) + 0.5);
        if (units >= (long)SecondsPerDay * unitsPerSecond)
        {
            serial++;
            units = 0;
        }

        if (calendar is not DateCalendar counted)
        {
            parts = new DateParts(serial, 0, 0, 0, 0, (int)(units / unitsPerSecond), (int)(units % unitsPerSecond));
            return true;
        }

        if (serial > last)
        {
            return false;
        }

        long weekday = serial;
        (int Year, int Month, int Day) date = default;
        if (counted == DateCalendar.Gregorian)
        {
            date = Civil(serial, date1904, strict);
        }
        else if (!MuslimCalendar.TryRead(date1904 ? serial + DaysTo1904 : serial, strict, counted, out date))
        {
            return false;
        }
        else if (counted == DateCalendar.HijriOfB2 && !date1904 && !strict)
        {
            weekday = MuslimCalendar.RealDay(serial);
        }

        parts = new DateParts(
            serial,
            date.Year,
            date.Month,
            date.Day,
            (date1904 ? Weekday1904 : Weekday1900)[(int)(weekday % 7)],
            (int)(units / unitsPerSecond),
            (int)(units % unitsPerSecond));
        return true;
    }

    /// <summary>
    /// The proleptic-Gregorian date a day count names, days measured from 1970-01-01. Howard
    /// Hinnant's shift-the-year-to-March algorithm, which is exact over the whole
    /// <see cref="long"/> range and needs no leap-year special cases.
    /// </summary>
    /// <param name="days">Days since 1970-01-01.</param>
    /// <returns>The date.</returns>
    internal static (int Year, int Month, int Day) CivilFromDays(long days)
    {
        long shifted = days + 719_468;
        long era = (shifted >= 0 ? shifted : shifted - 146_096) / 146_097;
        long dayOfEra = shifted - (era * 146_097);
        long yearOfEra =
            (dayOfEra - (dayOfEra / 1460) + (dayOfEra / 36_524) - (dayOfEra / 146_096)) / 365;
        long year = yearOfEra + (era * 400);
        long dayOfYear = dayOfEra - ((365 * yearOfEra) + (yearOfEra / 4) - (yearOfEra / 100));
        long marchMonth = ((5 * dayOfYear) + 2) / 153;
        long day = dayOfYear - (((153 * marchMonth) + 2) / 5) + 1;
        long month = marchMonth < 10 ? marchMonth + 3 : marchMonth - 9;
        return ((int)(year + (month <= 2 ? 1 : 0)), (int)month, (int)day);
    }

    /// <summary>
    /// The inverse of <see cref="CivilFromDays(long)"/>: the day count of a calendar date. The
    /// three epochs §10.1 names are derived through it rather than written as constants, so the
    /// dates in the FS text are the dates in the code.
    /// </summary>
    /// <param name="year">The proleptic-Gregorian year.</param>
    /// <param name="month">The month, 1–12.</param>
    /// <param name="day">The day of the month.</param>
    /// <returns>Days since 1970-01-01.</returns>
    internal static long DaysFromCivil(int year, int month, int day)
    {
        long shiftedYear = year - (month <= 2 ? 1 : 0);
        long era = (shiftedYear >= 0 ? shiftedYear : shiftedYear - 399) / 400;
        long yearOfEra = shiftedYear - (era * 400);
        long dayOfYear = (((153 * (month > 2 ? month - 3 : month + 9)) + 2) / 5) + day - 1;
        long dayOfEra = (yearOfEra * 365) + (yearOfEra / 4) - (yearOfEra / 100) + dayOfYear;
        return (era * 146_097) + dayOfEra - 719_468;
    }

    /// <summary>§10.1's ladder: the calendar date a non-negative, in-range serial names.</summary>
    private static (int Year, int Month, int Day) Civil(long serial, bool date1904, bool strict)
    {
        if (date1904)
        {
            return CivilFromDays(Epoch1904 + serial);
        }

        if (strict)
        {
            return CivilFromDays(Epoch1900Late + serial);
        }

        return serial switch
        {
            // Rule 2's day zero: year 1900, month 1, and a day token that renders `0`. It is not
            // 1899-12-31 — Excel shows it as the 0th of January — so it is named here rather than
            // reached through the epoch.
            0 => (1900, 1, 0),

            // Rule 3's fictitious 1900-02-29, the leap day 1900 never had.
            60 => (1900, 2, 29),

            // Rule 2 for 1–59 (1900-01-01 … 1900-02-28) and rule 4 past 60, where the one-day-later
            // epoch is exactly the leap bug: everything from 1900-03-01 on is the real Gregorian
            // date one behind the naive count.
            < 60 => CivilFromDays(Epoch1900Early + serial),
            _ => CivilFromDays(Epoch1900Late + serial),
        };
    }
}
