using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// The month and day names of the calendars that have their own (FS-02 §10.7), read out of Excel for each locale
/// it knows. They stand in <c>excel-calendar-names.tsv</c>, embedded beside this type.
/// </summary>
internal static class CalendarNames
{
    /// <summary>The eras of Japan, as <c>[$-30409]</c> asks for them.</summary>
    internal const int Japanese = 0x03;

    /// <summary>The Muslim calendar by its arithmetic rule. <c>B2</c> asks for the same one.</summary>
    internal const int Hijri = 0x06;

    /// <summary>The Thai calendar.</summary>
    internal const int Thai = 0x07;

    /// <summary>Our own calendar, with English names in every locale.</summary>
    internal const int English = 0x0D;

    /// <summary>The same by another number, Windows's own for the calendar of the United States.</summary>
    internal const int American = 0x02;

    /// <summary>The Muslim calendar of Saudi Arabia.</summary>
    internal const int UmmAlQura = 0x17;

    private const string Resource = "Rendlio.NumberFormats.excel-calendar-names.tsv";

    // How the file writes a code that names no locale Excel knows, and each locale that has no row of its own.
    private const string NoLocale = "-";
    private const string OtherLocale = "*";

    private static readonly Lazy<FrozenDictionary<(int Calendar, string Tag), Row>> Rows = new(Load);

    /// <summary>The names a calendar prints in place of the locale's.</summary>
    /// <param name="calendar">The calendar's number in an LCID.</param>
    /// <param name="locale">The locale the section names, or null.</param>
    /// <param name="engineCulture">The engine culture, for everything that is no name.</param>
    /// <param name="culture">The culture with the calendar's names.</param>
    /// <returns>Whether the calendar has names of its own.</returns>
    internal static bool TryGet(
        int calendar,
        CultureSpec? locale,
        CultureSpec engineCulture,
        [NotNullWhen(true)] out CultureSpec? culture)
    {
        culture = null;
        if (calendar is not (Japanese or Hijri or Thai or English or American or UmmAlQura))
        {
            return false;
        }

        bool english = calendar is English or American;

        // The names of the Japanese calendar are the English ones too, but for Japan itself.
        FrozenDictionary<(int, string), Row> rows = Rows.Value;
        Row row = !english && rows.TryGetValue((calendar, locale?.Bcp47 ?? NoLocale), out Row? own)
            ? own
            : rows[(english ? Japanese : calendar, OtherLocale)];
        culture = (locale ?? engineCulture) with
        {
            MonthNames = row.Months,
            MonthAbbr = row.ShortMonths,
            DayNames = row.Days,
            DayAbbr = row.ShortDays,
        };
        return true;
    }

    private static FrozenDictionary<(int Calendar, string Tag), Row> Load()
    {
        using Stream stream = typeof(CalendarNames).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"The assembly carries no '{Resource}'.");
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var rows = new Dictionary<(int, string), Row>();
        while (reader.ReadLine() is string line)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] cells = line.Split('\t');
            int calendar = int.Parse(cells[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var row = new Row(cells[2].Split('|'), cells[3].Split('|'), cells[4].Split('|'), cells[5].Split('|'));
            foreach (string tag in cells[1].Split(' '))
            {
                rows.Add((calendar, tag), row);
            }
        }

        return rows.ToFrozenDictionary();
    }

    private sealed record Row(string[] Months, string[] ShortMonths, string[] Days, string[] ShortDays);
}
