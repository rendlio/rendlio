using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// The value of a <c>t="d"</c> cell as a serial (FS-01 §4.4): a date with or without a time, a time
/// alone, or a duration. A strict workbook that Excel saved writes every date cell this way.
/// </summary>
/// <remarks>
/// Every rule is Excel's own answer to a small workbook, FS-01 §4.4 has the table. Pure and without a
/// culture (§7). Arithmetic is decimal up to the last step, so that the seventeen decimals Excel
/// writes give back the number the cell held.
/// </remarks>
internal static class IsoDateText
{
    private const decimal SecondsPerDay = 86_400m;

    /// <summary>What is left of a time before the epoch in a strict workbook: see <see cref="BeforeTheEpoch"/>.</summary>
    private const decimal Remainder = 1m / 128m;

    /// <summary>The decimals of a second that are read. Excel writes three or seventeen.</summary>
    private const int MaxDecimals = 20;

    /// <summary>The day a time alone stands on in a strict workbook, whichever its date system.</summary>
    private static readonly DateOnly DayZero = new(1899, 12, 30);

    /// <summary>The day that 1900 did not have. A pivot cache may hold it, and it counts as the day after it.</summary>
    private const string LeapDayText = "1900-02-29";

    private const int LeapDay = 61;

    /// <summary>The serial a <c>t="d"</c> value names.</summary>
    /// <param name="text">The value, without the blanks around it.</param>
    /// <param name="system">The workbook's date system.</param>
    /// <returns>The serial, or <see langword="null"/> when the text names none (§4.3's W1022).</returns>
    internal static double? Serial(ReadOnlySpan<char> text, DateSystem system)
    {
        if (text is ['P', .. ReadOnlySpan<char> duration])
        {
            return Duration(duration) switch
            {
                null => null,

                // Excel puts a duration of a 1904 workbook 1,462 days on and leaves its whole days out. It
                // writes one that way too, so its own workbooks lose nothing below a day.
                { } days when system.Is1904() => (double)(DateSerial.EpochOffsetDays + (days % 1m)),
                { } days => (double)days,
            };
        }

        // The Z of a time in UTC is read past. An offset in digits is not: Excel refuses the workbook.
        if (text is [.. ReadOnlySpan<char> local, 'Z'])
        {
            text = local;
        }

        if (text.Length < 10 || text[4] != '-')
        {
            if (Clock(text, alone: true) is not { } time)
            {
                return null;
            }

            // In a strict workbook a time alone stands on a day, and the day may lie before the epoch.
            return system.IsStrict() ? Serial(DayZero, time, system) : (double)time.Share;
        }

        if (!DateOnly.TryParseExact(text[..10], "yyyy'-'MM'-'dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
        {
            return null;
        }

        return ClockAfter(text[10..]) is { } clock ? Serial(date, clock, system) : null;
    }

    /// <summary>The serial that a date in a pivot cache names: the <c>@v</c> of a <c>d</c> (FS-01 §4.14).</summary>
    /// <param name="text">The value.</param>
    /// <param name="system">The workbook's date system.</param>
    /// <returns>The serial, or <see langword="null"/> when the text names none: Excel does not open such a file.</returns>
    /// <remarks>
    /// Other than in a cell. The days are counted from 30 December 1899, so that those of January and February 1900 have
    /// the serial of the day after them, and the 29th of that February is read. A time alone stands on the 1st of January
    /// 1900 or 1904. An empty text is 0.
    /// </remarks>
    internal static double? PivotSerial(ReadOnlySpan<char> text, DateSystem system)
    {
        if (text.IsEmpty)
        {
            return 0.0;
        }

        if (text is [.. ReadOnlySpan<char> local, 'Z'])
        {
            text = local;
        }

        if (text.Length < 10 || text[4] != '-')
        {
            return Clock(text, alone: true) is { } time ? At(system.Is1904() ? 0 : 1, time.Share) : null;
        }

        int day;
        if (text[..10] is LeapDayText)
        {
            day = LeapDay;
        }
        else if (DateOnly.TryParseExact(text[..10], "yyyy'-'MM'-'dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
        {
            day = date.DayNumber - DayZero.DayNumber;
        }
        else
        {
            return null;
        }

        day -= system.Is1904() ? DateSerial.EpochOffsetDays : 0;
        return day >= 0 && ClockAfter(text[10..]) is { } clock ? At(day, clock.Share) : null;

        // What a time has below a second is left out: 23:59:59.9 does not become the next day.
        static double At(int day, decimal share) =>
            (double)(((day * SecondsPerDay) + Math.Floor(Math.Round(share * SecondsPerDay, 9))) / SecondsPerDay);
    }

    /// <summary>What stands behind a date: nothing, or a time.</summary>
    private static (decimal Share, bool Fine)? ClockAfter(ReadOnlySpan<char> text) => text switch
    {
        [] => (0m, false),
        ['T', .. ReadOnlySpan<char> hours] => Clock(hours, alone: false),
        _ => null,
    };

    private static double? Serial(DateOnly date, (decimal Share, bool Fine) time, DateSystem system)
    {
        if (DateSerial.SerialFrom(date.ToDateTime(TimeOnly.MinValue), system) is { } day)
        {
            return (double)((decimal)day + time.Share);
        }

        return system.IsStrict() ? (double)BeforeTheEpoch(time) : null;
    }

    /// <summary>
    /// What Excel makes of a date before the epoch of a strict workbook: 0, but a time written with more
    /// than three decimals of a second leaves what it has beyond a whole 128th of a day.
    /// </summary>
    /// <remarks>
    /// Seen where a 1904 workbook holds a time alone, which is a time of the 30th of December 1899. The
    /// remainder is Excel's arithmetic showing, and its own strict workbooks hold such times: a
    /// calculated minute and a half still prints as one, noon prints as midnight.
    /// </remarks>
    private static decimal BeforeTheEpoch((decimal Share, bool Fine) time) => time.Fine ? time.Share % Remainder : 0m;

    /// <summary>
    /// A time of day as its share of the day, and whether it has more than three decimals of a second.
    /// </summary>
    /// <param name="text"><c>HH:mm:ss</c> with decimals or without. After a date <c>HH:mm</c> and <c>HH</c> are times too.</param>
    /// <param name="alone">Whether no date stands before it.</param>
    private static (decimal Share, bool Fine)? Clock(ReadOnlySpan<char> text, bool alone)
    {
        if (TwoDigits(text) is not { } hour || hour > 24)
        {
            return null;
        }

        text = text[2..];
        if (text.IsEmpty)
        {
            return alone ? null : Share(hour, 0, 0m);
        }

        if (text[0] != ':' || TwoDigits(text[1..]) is not { } minute || minute > 59)
        {
            return null;
        }

        text = text[3..];
        if (text.IsEmpty)
        {
            return alone ? null : Share(hour, minute, 0m);
        }

        if (text[0] != ':' || TwoDigits(text[1..]) is not { } second || second > 59)
        {
            return null;
        }

        text = text[3..];
        return text.IsEmpty
            ? Share(hour, minute, second)
            : text[0] == '.' && Decimals(text[1..]) is { } decimals
                ? Share(hour, minute, second + decimals, fine: text.Length > 4)
                : null;

        // 24:00:00 is the end of the day; a time past it is none.
        static (decimal, bool)? Share(int hour, int minute, decimal second, bool fine = false)
        {
            decimal seconds = (hour * 3600) + (minute * 60) + second;
            return seconds > SecondsPerDay ? null : (seconds / SecondsPerDay, fine);
        }
    }

    /// <summary>
    /// A duration in days, from what stands behind its <c>P</c>: <c>nDTnHnMnS</c>, any of the four left
    /// out, decimals in the seconds alone. Excel takes no years, months or weeks and no sign.
    /// </summary>
    private static decimal? Duration(ReadOnlySpan<char> text)
    {
        decimal days = 0m;
        if (Part(ref text, 'D') is { } whole)
        {
            days = whole;
            if (text.IsEmpty)
            {
                return days;
            }
        }

        if (text is not ['T', .. { IsEmpty: false } time])
        {
            return null;
        }

        decimal seconds = ((Part(ref time, 'H') ?? 0m) * 3600m) + ((Part(ref time, 'M') ?? 0m) * 60m);
        if (!time.IsEmpty)
        {
            decimal fraction = 0m;
            int point = time.IndexOf('.');
            if (point >= 0)
            {
                ReadOnlySpan<char> digits = time[^1] == 'S' ? time[(point + 1)..^1] : default;
                if (Decimals(digits) is not { } decimals)
                {
                    return null;
                }

                // Up to three digits count the thousandths, so that 1.5 is 1.005; more are rounded to them.
                fraction = digits.Length <= 3
                    ? (Number(digits) ?? 0m) / 1000m
                    : Math.Round(decimals, 3, MidpointRounding.AwayFromZero);
            }

            if (Number(point >= 0 ? time[..point] : time[^1] == 'S' ? time[..^1] : default) is not { } second)
            {
                return null;
            }

            seconds += second + fraction;
        }

        return days + (seconds / SecondsPerDay);

        static decimal? Part(ref ReadOnlySpan<char> text, char unit)
        {
            int end = text.IndexOf(unit);
            if (end < 0 || Number(text[..end]) is not { } number)
            {
                return null;
            }

            text = text[(end + 1)..];
            return number;
        }
    }

    private static int? TwoDigits(ReadOnlySpan<char> text) =>
        text.Length >= 2 && char.IsAsciiDigit(text[0]) && char.IsAsciiDigit(text[1])
            ? ((text[0] - '0') * 10) + text[1] - '0'
            : null;

    /// <summary>One number of a duration. Excel takes 99,999,999 and refuses 2,147,483,648, and so do we.</summary>
    private static decimal? Number(ReadOnlySpan<char> digits) =>
        int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? number
            : null;

    /// <summary>The digits behind a decimal point, as the fraction they are.</summary>
    private static decimal? Decimals(ReadOnlySpan<char> digits)
    {
        if (digits.IsEmpty || digits.ContainsAnyExceptInRange('0', '9'))
        {
            return null;
        }

        decimal fraction = 0m;
        decimal place = 1m;
        foreach (char digit in digits[..Math.Min(digits.Length, MaxDecimals)])
        {
            place /= 10m;
            fraction += (digit - '0') * place;
        }

        return fraction;
    }
}
