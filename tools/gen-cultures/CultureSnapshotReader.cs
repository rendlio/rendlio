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
        NumberFormatInfo numbers = Resolve(target.Bcp47).NumberFormat;
        string[] names = ExcelNames(target);

        return new CultureRow(
            LocaleId: target.LocaleId,
            Bcp47: target.Bcp47,
            DecimalSep: NonEmpty(numbers.NumberDecimalSeparator, target.Bcp47, "NumberDecimalSeparator"),
            GroupSep: NonEmpty(numbers.NumberGroupSeparator, target.Bcp47, "NumberGroupSeparator"),
            GroupSizes: Sizes(numbers.NumberGroupSizes, target.Bcp47),
            MonthNames: Names(names[2], 12, target.Bcp47, "month names"),
            MonthAbbr: Names(names[3], 12, target.Bcp47, "abbreviated month names"),
            DayNames: Names(names[4], 7, target.Bcp47, "day names"),
            DayAbbr: Names(names[5], 7, target.Bcp47, "abbreviated day names"),
            AmDesignator: names[6],
            PmDesignator: names[7]);
    }

    /// <summary>
    /// The locale's row of <c>excel-locale-names.tsv</c>: LCID, tag, months, abbreviated months, days,
    /// abbreviated days, AM, PM. The names are Excel's own; ICU's differ in a third of the locales.
    /// </summary>
    private static string[] ExcelNames(CultureTarget target)
    {
        using Stream stream = typeof(CultureSnapshotReader).Assembly.GetManifestResourceStream("excel-locale-names.tsv")
            ?? throw Failure(target.Bcp47, "the tool carries no excel-locale-names.tsv");
        using var reader = new StreamReader(stream);
        string key = target.LocaleId.ToString("X4", CultureInfo.InvariantCulture) + "\t";
        while (reader.ReadLine() is string line)
        {
            if (line.StartsWith(key, StringComparison.Ordinal))
            {
                return line.Split('\t');
            }
        }

        throw Failure(target.Bcp47, "excel-locale-names.tsv has no row for its LCID");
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

    private static string[] Names(string cell, int count, string tag, string field)
    {
        string[] names = cell.Split('|');
        return names.Length == count && Array.TrueForAll(names, static name => name.Length > 0)
            ? names
            : throw Failure(tag, $"{field} has {names.Length} entries and §1 declares {count}, none of them empty");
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
