using System.Globalization;

namespace Rendlio.Tools.GenCultures;

/// <summary>
/// Reads the ten <c>CultureSpec</c> fields out of the running .NET runtime, once per FS-02 §15.4
/// culture. This is the only place in the repository that is allowed to consult
/// <see cref="CultureInfo"/> for rendering data — everything downstream reads the committed
/// snapshot instead (FS-02 §1).
/// </summary>
/// <remarks>
/// <para><b>Month and day names come from the Gregorian calendar, forced.</b> FS-02 §10.1
/// decomposes serials as proleptic Gregorian in both date systems, so a name array taken from a
/// culture's <i>default</i> calendar would be indexed by a Gregorian month number and answered
/// from a different calendar's month list. That is not hypothetical: fa-IR's default is
/// <c>PersianCalendar</c>, whose month 1 is فروردین, while §10 asks for January (ar-SA's was
/// <c>UmAlQuraCalendar</c> before newer CLDR data made it Gregorian). Forcing the
/// calendar is therefore FS-mandated by §10, not a preference.</para>
/// <para><b>Digit shaping is not read.</b> §15.4 keeps ar-SA numerals Latin in M1, so
/// <c>NumberFormatInfo.NativeDigits</c> and <c>DigitSubstitution</c> are outside the ten fields
/// and outside the snapshot. The separators ARE read verbatim, ar-SA's included (U+066B / U+066C):
/// they are two of the ten fields, and substituting ASCII ones would be an invention.</para>
/// <para><b>Every failure is fatal.</b> A culture that will not yield Gregorian names, or a field
/// that comes back the wrong shape, throws with the culture named. Emitting the row anyway would
/// bake a wrong value into a file whose whole purpose is to be trusted without re-derivation.</para>
/// </remarks>
internal static class CultureSnapshotReader
{
    /// <summary>Reads every FS-02 §15.4 culture, in the FS's order.</summary>
    /// <returns>One row per §15.4 pair.</returns>
    /// <exception cref="InvalidOperationException">
    /// A culture is unavailable on this runtime, will not yield Gregorian names, or returns a
    /// field in a shape FS-02 §1's <c>CultureSpec</c> cannot hold.
    /// </exception>
    internal static IReadOnlyList<CultureRow> ReadAll() =>
        [.. CultureTargets.All.Select(target => Read(target))];

    /// <summary>Reads one culture.</summary>
    /// <param name="target">The §15.4 pair to snapshot.</param>
    /// <returns>The snapshotted row.</returns>
    /// <exception cref="InvalidOperationException">See <see cref="ReadAll"/>.</exception>
    internal static CultureRow Read(CultureTarget target)
    {
        CultureInfo basis = Resolve(target.Bcp47);
        DateTimeFormatInfo dates = GregorianDateNames(basis, target.Bcp47);
        NumberFormatInfo numbers = basis.NumberFormat;

        // MonthNames is 13 long for a 12-month calendar: the trailing slot is the leap month a
        // lunisolar calendar would use, empty under Gregorian. Asserting that rather than
        // silently taking the first twelve is what proves the forcing above actually took.
        if (dates.MonthNames.Length != 13 || dates.MonthNames[12].Length != 0)
        {
            throw Failure(
                target.Bcp47,
                $"MonthNames has {dates.MonthNames.Length} entries with a "
                + $"'{dates.MonthNames[^1]}' thirteenth — not the 12 + empty of a Gregorian year");
        }

        return new CultureRow(
            LocaleId: target.LocaleId,
            Bcp47: target.Bcp47,
            DecimalSep: NonEmpty(numbers.NumberDecimalSeparator, target.Bcp47, "NumberDecimalSeparator"),
            GroupSep: NonEmpty(numbers.NumberGroupSeparator, target.Bcp47, "NumberGroupSeparator"),
            GroupSizes: Sizes(numbers.NumberGroupSizes, target.Bcp47),
            MonthNames: Names(dates.MonthNames, 12, target.Bcp47, "MonthNames"),
            MonthAbbr: Names(dates.AbbreviatedMonthNames, 12, target.Bcp47, "AbbreviatedMonthNames"),
            DayNames: Names(dates.DayNames, 7, target.Bcp47, "DayNames"),
            DayAbbr: Names(dates.AbbreviatedDayNames, 7, target.Bcp47, "AbbreviatedDayNames"),

            // Designators are checked for null-ness by the type system and for nothing else:
            // CLDR carries an empty AM or PM designator for some locales, so an emptiness check
            // here would reject data the engine is required to reproduce faithfully.
            AmDesignator: dates.AMDesignator,
            PmDesignator: dates.PMDesignator);
    }

    /// <summary>
    /// The culture's date-name data with the Gregorian calendar forced, whatever its default is.
    /// </summary>
    /// <param name="basis">The culture as the runtime supplies it.</param>
    /// <param name="tag">The BCP-47 tag, for the failure message.</param>
    /// <returns>Date-name data whose calendar is Gregorian.</returns>
    /// <exception cref="InvalidOperationException">The culture will not accept the calendar.</exception>
    internal static DateTimeFormatInfo GregorianDateNames(CultureInfo basis, string tag)
    {
        ArgumentNullException.ThrowIfNull(basis);

        // Clone: GetCultureInfo hands back a cached read-only instance, and mutating the cache
        // would leak this calendar into every later lookup in the process.
        var writable = (CultureInfo)basis.Clone();
        try
        {
            // Localized, not USEnglish: §10 renders `mmmm` in the section culture's own language,
            // so the Gregorian months have to arrive translated, not in English.
            writable.DateTimeFormat.Calendar = new GregorianCalendar(GregorianCalendarTypes.Localized);
        }
        catch (ArgumentException ex)
        {
            throw Failure(tag, $"the Gregorian calendar is not among its OptionalCalendars ({ex.Message})");
        }

        if (writable.DateTimeFormat.Calendar is not GregorianCalendar)
        {
            throw Failure(
                tag,
                $"its calendar stayed {writable.DateTimeFormat.Calendar.GetType().Name} after the assignment");
        }

        return writable.DateTimeFormat;
    }

    private static CultureInfo Resolve(string tag)
    {
        try
        {
            return CultureInfo.GetCultureInfo(tag);
        }
        catch (CultureNotFoundException ex)
        {
            throw Failure(
                tag,
                "this runtime does not know the culture. Run the tool on a machine with full "
                + $"ICU data and with InvariantGlobalization off ({ex.Message})");
        }
    }

    private static string[] Names(string[] source, int count, string tag, string field)
    {
        if (source.Length < count)
        {
            throw Failure(tag, $"{field} has {source.Length} entries, fewer than the {count} §1 declares");
        }

        string[] taken = [.. source.Take(count)];
        for (int index = 0; index < taken.Length; index++)
        {
            if (taken[index].Length == 0)
            {
                throw Failure(tag, $"{field}[{index}] is empty");
            }
        }

        return taken;
    }

    private static int[] Sizes(int[] source, string tag)
    {
        if (source.Length == 0)
        {
            throw Failure(tag, "NumberGroupSizes is empty; §1 declares at least one size");
        }

        return [.. source];
    }

    private static string NonEmpty(string value, string tag, string field) =>
        value.Length > 0 ? value : throw Failure(tag, $"{field} is empty");

    private static InvalidOperationException Failure(string tag, string reason) =>
        new($"Culture '{tag}' cannot be snapshotted: {reason}.");
}
