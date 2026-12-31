namespace Rendlio.NumberFormats;

/// <summary>Which calendar a section counts its years, months and days in (FS-02 §10.7).</summary>
internal enum DateCalendar
{
    /// <summary>Ours. The Thai calendar and the eras of Japan have its months and days, and other years.</summary>
    Gregorian,

    /// <summary>The Muslim calendar by its arithmetic rule: calendar <c>06</c>.</summary>
    Hijri,

    /// <summary>The same one as <c>B2</c> asks for it: with the weekday a day of early 1900 really had.</summary>
    HijriOfB2,

    /// <summary>The Muslim calendar of Saudi Arabia: calendar <c>17</c>.</summary>
    UmmAlQura,
}

/// <summary>
/// The two Muslim calendars, as Excel counts them (FS-02 §10.7): read out of it for each day from 0 to 109,999
/// and for every 97th day from there to the end of the year 9999.
/// </summary>
internal static class MuslimCalendar
{
    // The days from 1 Muharram of the year 1 to serial 0 of the 1900 system.
    private const long DaysBeforeSerialZero = 466_580;

    private const int YearsInCycle = 30;
    private const int DaysInCycle = 10_631;
    private const int DaysInShortYear = 354;

    // The 29 February 1900 that never was: Excel has no Muslim date for it.
    private const long NoDay = 60;

    // 1 January 1900 in a strict workbook. Excel has no Muslim date for the two days before it.
    private const long FirstStrictDay = 2;

    // The leap years of a cycle, one bit each: 2, 5, 7, 10, 13, 15, 18, 21, 24, 26 and 29.
    private const int LeapYears = 0x2524_A4A4;

    private const int FirstTableYear = 1318;
    private const long FirstTableSerial = 121;

    /// <summary>
    /// The months of the years 1318 to 1450 in the calendar of Saudi Arabia, one bit each from Muharram on: set
    /// for a month of thirty days. Before and after these years Excel counts by the arithmetic rule.
    /// </summary>
    private static readonly short[] MonthsOfThirty =
    [
        0x2EA, 0x6E9, 0xED2, 0xEA4, 0xD4A, 0xA96, 0x536, 0xAB5, 0xDAA, 0xBA4, 0xB49, 0xA93,
        0x52B, 0xA57, 0x4B6, 0xAB5, 0x5AA, 0xD55, 0xD2A, 0xA56, 0x4AE, 0x95D, 0x2EC, 0x6D5,
        0x6AA, 0x555, 0x4AB, 0x95B, 0x2BA, 0x575, 0xBB2, 0x764, 0x749, 0x655, 0x2AB, 0x55B,
        0xADA, 0x6D4, 0xEC9, 0xD92, 0xD25, 0xA4D, 0x2AD, 0x56D, 0xB6A, 0xB52, 0xAA5, 0xA4B,
        0x497, 0x937, 0x2B6, 0x575, 0xD6A, 0xD52, 0xA96, 0x92D, 0x25D, 0x4DD, 0xADA, 0x5D4,
        0xDA9, 0xD52, 0xAAA, 0x4D6, 0x9B6, 0x374, 0x769, 0x752, 0x6A5, 0x54B, 0xAAB, 0x55A,
        0xAD5, 0xDD2, 0xDA4, 0xD49, 0xA95, 0x52D, 0xA5D, 0x55A, 0xAD5, 0x6AA, 0x695, 0x52B,
        0xA57, 0x4AE, 0x976, 0x56C, 0xB55, 0xAAA, 0xA55, 0x4AD, 0x95D, 0x2DA, 0x5D9, 0xDB2,
        0xBA4, 0xB4A, 0xA55, 0x2B5, 0x575, 0xB6A, 0xBD2, 0xBC4, 0xB89, 0xA95, 0x52D, 0x5AD,
        0xB6A, 0x6D4, 0xDC9, 0xD92, 0xAA6, 0x956, 0x2AE, 0x56D, 0x36A, 0xB55, 0xAAA, 0x94D,
        0x49D, 0x95D, 0x2BA, 0x5B5, 0x5AA, 0xD55, 0xA9A, 0x92E, 0x26E, 0x55D, 0xADA, 0x6D4,
        0x6A5,
    ];

    /// <summary>The days from the first of those years to the first day of each, and to the end of the last one.</summary>
    private static readonly int[] YearStarts = Starts();

    /// <summary>A day of the 1900 system counted as if 29 February 1900 had never been, as serials from 61 on are.</summary>
    /// <param name="serial">The day in the 1900 system.</param>
    /// <returns>The day. Excel takes 0 for 1 here.</returns>
    internal static long RealDay(long serial) => serial > NoDay ? serial : Math.Max(serial, 1) + 1;

    /// <summary>The Muslim date of a day.</summary>
    /// <param name="serial">The day in the 1900 system.</param>
    /// <param name="strict">Whether the workbook is a strict one, whose first days are other dates (§10.1 rule 8).</param>
    /// <param name="calendar">Which of the two calendars.</param>
    /// <param name="date">The year, the month and the day.</param>
    /// <returns>Whether the day has a date: serial 60 has none, and in a strict workbook 0 and 1.</returns>
    internal static bool TryRead(long serial, bool strict, DateCalendar calendar, out (int Year, int Month, int Day) date)
    {
        date = default;
        if (strict ? serial < FirstStrictDay : serial == NoDay)
        {
            return false;
        }

        long day = strict ? serial : RealDay(serial);
        date = (calendar == DateCalendar.UmmAlQura ? FromTable(day - FirstTableSerial) : null)
            ?? FromCycle(day + DaysBeforeSerialZero);
        return true;
    }

    private static (int Year, int Month, int Day)? FromTable(long day)
    {
        if (day < 0 || day >= YearStarts[^1])
        {
            return null;
        }

        int found = Array.BinarySearch(YearStarts, (int)day);
        int year = found >= 0 ? found : ~found - 1;
        int left = (int)day - YearStarts[year];
        int month = 0;
        while (left >= LengthOf(year, month))
        {
            left -= LengthOf(year, month);
            month++;
        }

        return (FirstTableYear + year, month + 1, left + 1);
    }

    private static int LengthOf(int tableYear, int month) => 29 + ((MonthsOfThirty[tableYear] >> month) & 1);

    private static int[] Starts()
    {
        int[] starts = new int[MonthsOfThirty.Length + 1];
        for (int year = 0; year < MonthsOfThirty.Length; year++)
        {
            starts[year + 1] = starts[year] + (12 * 29) + System.Numerics.BitOperations.PopCount((uint)MonthsOfThirty[year]);
        }

        return starts;
    }

    private static (int Year, int Month, int Day) FromCycle(long day)
    {
        int year = 1;
        int left = (int)(day % DaysInCycle);
        while (left >= LengthOf(year))
        {
            left -= LengthOf(year);
            year++;
        }

        // Months of thirty days and of twenty-nine by turns, and in a leap year a thirtieth day in the twelfth.
        int month = Math.Min((left * 2 / 59) + 1, 12);
        int before = ((month - 1) * 59 + 1) / 2;
        return ((int)(day / DaysInCycle * YearsInCycle) + year, month, left - before + 1);
    }

    private static int LengthOf(int yearOfCycle) =>
        DaysInShortYear + ((LeapYears >> yearOfCycle) & 1);
}
