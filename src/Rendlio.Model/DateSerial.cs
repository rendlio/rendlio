namespace Rendlio.Model;

/// <summary>
/// A date serial's calendar meaning (FS-01 §4.4): the year, month and day it names, plus the
/// fraction of the day left over.
/// </summary>
/// <param name="Year">The proleptic Gregorian year, 1900–9999.</param>
/// <param name="Month">The month, 1–12.</param>
/// <param name="Day">
/// The day of the month, 1–31 — or <b>0</b> for the 1900 system's serial 0, which §4.4 calls
/// "day zero" and renders as day 0 of January 1900. That value is why this is a plain
/// <see cref="int"/> quadruple and not a <see cref="DateTime"/>: two of §4.4's outputs
/// (1900-01-00 and 1900-02-29) are dates the Gregorian calendar does not have.
/// </param>
/// <param name="DayFraction">
/// The part of the serial below the day, <c>0 ≤ f &lt; 1</c>. FS-01 delivers it raw; FS-02 §10
/// owns hour/minute/second derivation and every display rounding.
/// </param>
public readonly record struct DateParts(int Year, int Month, int Day, double DayFraction);

/// <summary>
/// The normative serial ↔ calendar mapping of FS-01 §4.4, as pure functions over
/// <see cref="DateSystem"/>. Consumed by FS-02 §10.1 and by the conditional-formatting module.
/// </summary>
/// <remarks>
/// <para>Pure, allocation-free and locale-free: no clock, no culture, no state (FS-01 §7). The
/// model stores raw doubles and this type is the only place that says what they mean, so a
/// module that needs a calendar date asks here rather than re-deriving the epoch — getting the
/// epoch wrong shifts every date in a workbook by 1 462 days.</para>
/// <para>The two anomalies are deliberate and normative, not bugs to be tidied away later:
/// serial 60 in the 1900 system is <b>29 February 1900</b>, a date that never existed, and serial
/// 0 is <b>day zero</b> of January 1900. Serials ≥ 61 align with the real Gregorian calendar. A strict
/// workbook (<see cref="DateSystem.Strict1900"/>) has neither: its serials 0 to 60 are real dates, from
/// 30 December 1899 on.</para>
/// <para><b>Frozen contract.</b> FS-02 §10.1 builds directly on these signatures and edge rules;
/// changing either is an FS-01 §4.4 amendment, not a refactor.</para>
/// </remarks>
public static class DateSerial
{
    /// <summary>
    /// The largest whole serial the 1900 system maps to a date: 9999-12-31 (FS-01 §4.4). Above
    /// this the answer is <c>InvalidDate</c>.
    /// </summary>
    public const int MaxDays1900 = 2_958_465;

    /// <summary>The same bound for the 1904 system: 9999-12-31 is serial 2 957 003.</summary>
    public const int MaxDays1904 = 2_957_003;

    /// <summary>
    /// How far apart the two epochs are. A workbook re-saved under the other date system shifts
    /// every serial by exactly this many days — which is why <see cref="DateSystem"/> is read
    /// before any date is interpreted.
    /// </summary>
    public const int EpochOffsetDays = MaxDays1900 - MaxDays1904;

    // 1900 system, serials 61 and up: "gregorian(1899-12-30 + days)". The epoch is two days
    // before 1900-01-01 because Excel's calendar contains a day the Gregorian one does not.
    private static readonly int Epoch1900 = new DateOnly(1899, 12, 30).DayNumber;

    // 1900 system, serials 1..59: "gregorian(1899-12-31 + days)" — the run before the fictitious
    // leap day, where the off-by-one has not yet been introduced.
    private static readonly int PreLeapEpoch1900 = new DateOnly(1899, 12, 31).DayNumber;

    // 1904 system: serial 0 is 1904-01-01 and there is no anomaly anywhere in the range.
    private static readonly int Epoch1904 = new DateOnly(1904, 1, 1).DayNumber;

    /// <summary>
    /// What a date serial names on the calendar (FS-01 §4.4).
    /// </summary>
    /// <param name="serial">The raw value the cell carries.</param>
    /// <param name="system">The workbook's date system.</param>
    /// <returns>
    /// The date parts, or <see langword="null"/> for §4.4's <c>InvalidDate</c> — a negative
    /// serial, or one past 9999-12-31.
    /// </returns>
    /// <remarks>
    /// <para>Negative serials are <c>InvalidDate</c> here whatever the system. FS-02 renders
    /// <c>#</c>-fill for a negative value under a date format, and negative <em>elapsed-time</em>
    /// formats are FS-02's duration path, which reads the raw double rather than this function.
    /// The 1904 system's negative-elapsed display is FS-01 <b>OPEN-10</b>; until that discovery
    /// lands, this rule is what both systems get.</para>
    /// <para>A non-finite <paramref name="serial"/> is <c>InvalidDate</c> too. That is not a rule
    /// about Excel: FS-01 §4.3's numeric row rejects a <c>v</c> that does not round-trip as a
    /// finite number, so no workbook can put NaN or ±∞ in a cell. The branch exists because this
    /// is a public function over a raw <see cref="double"/> and <see cref="Math.Floor(double)"/>
    /// of NaN would otherwise be cast to a day count of zero — a wrong answer where there is no
    /// right one.</para>
    /// </remarks>
    public static DateParts? SerialToDateParts(double serial, DateSystem system)
    {
        if (!double.IsFinite(serial) || serial < 0)
        {
            return null;
        }

        double floor = Math.Floor(serial);
        double fraction = serial - floor;

        if (system.Is1904())
        {
            return floor > MaxDays1904 ? null : Gregorian(Epoch1904 + (int)floor, fraction);
        }

        if (floor > MaxDays1900)
        {
            return null;
        }

        int days = (int)floor;
        if (system.IsStrict())
        {
            return Gregorian(Epoch1900 + days, fraction);
        }

        return days switch
        {
            // §4.4: "day zero", which renders as day 0 of January 1900. No Gregorian date exists
            // for it, which is what DateParts.Day being an int rather than a calendar type is for.
            0 => new DateParts(1900, 1, 0, fraction),

            // 1900-01-01 .. 1900-02-28, before the fictitious leap day shifts the epoch.
            <= 59 => Gregorian(PreLeapEpoch1900 + days, fraction),

            // The fictitious 1900 leap day, rendered as-is.
            60 => new DateParts(1900, 2, 29, fraction),

            // 1900-03-01 onwards: the real Gregorian calendar.
            _ => Gregorian(Epoch1900 + days, fraction),
        };
    }

    /// <summary>
    /// §4.4's inverse, for a cell carrying <c>t="d"</c>: the serial an ISO 8601 date-time maps to.
    /// </summary>
    /// <param name="dateTime">The date and time of day, with no offset applied.</param>
    /// <param name="system">The workbook's date system.</param>
    /// <returns>
    /// The serial, or <see langword="null"/> when the date falls before the system's epoch —
    /// FS-01 §4.3's "date before the system epoch … kept as <c>Text</c> + W1022".
    /// </returns>
    /// <remarks>
    /// <b>Serial 60 is never produced</b> outside a strict workbook, where it is 28 February 1900.
    /// §4.4's inverse splits the 1900 system at 1900-03-01 precisely so that the fictitious leap day has
    /// no pre-image: no real date maps onto it, and 1900-02-28 maps to 59 rather than to 60. Round-tripping a serial 60 through
    /// <see cref="SerialToDateParts"/> and back is therefore not possible, and that asymmetry is
    /// the specified behaviour.
    /// </remarks>
    public static double? SerialFrom(DateTime dateTime, DateSystem system)
    {
        int dayNumber = DateOnly.FromDateTime(dateTime).DayNumber;

        // "serial = days + secondsOfDay/86400", computed from ticks so the division happens once:
        // TimeSpan.TotalSeconds is itself a double derived from the same ticks, and going through
        // it would round twice.
        double fraction = dateTime.TimeOfDay.Ticks / (double)TimeSpan.TicksPerDay;

        if (system.Is1904())
        {
            int days1904 = dayNumber - Epoch1904;
            return days1904 < 0 ? null : days1904 + fraction;
        }

        // 1900-03-01 onwards. Written as a day-number comparison rather than a date comparison so
        // the two branches share one subtraction each.
        int days = dayNumber - Epoch1900;
        if (system.IsStrict())
        {
            return days < 0 ? null : days + fraction;
        }

        if (days > 60)
        {
            return days + fraction;
        }

        // 1900-01-01 .. 1900-02-28: one day less, because the fictitious leap day is not yet in
        // the count. days == 60 here means 1900-02-29, which no DateTime can hold, and days == 0
        // or below means the date precedes 1900-01-01.
        int preLeap = dayNumber - PreLeapEpoch1900;
        return preLeap < 1 ? null : preLeap + fraction;
    }

    private static DateParts Gregorian(int dayNumber, double fraction)
    {
        var date = DateOnly.FromDayNumber(dayNumber);
        return new DateParts(date.Year, date.Month, date.Day, fraction);
    }
}
