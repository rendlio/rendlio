using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// The names a <c>[$-…]</c> modifier selects (FS-02 §15): months, days and the AM/PM designators, as
/// Excel prints them for each locale it knows.
/// </summary>
/// <remarks>
/// The rows are read out of Excel, not out of a culture database: Excel's names are Windows' own and
/// differ from ICU's in a third of the locales (<c>Mrz</c> and not <c>Mär</c>, <c>Январь</c> and not
/// <c>январь</c>). They stand in <c>excel-locale-names.tsv</c>, embedded beside this type.
/// </remarks>
internal static class LocaleNames
{
    private const string Resource = "Rendlio.NumberFormats.excel-locale-names.tsv";

    /// <summary>The high byte of an LCID that asks for the month in the form it takes in a date.</summary>
    private const int GenitiveBlock = 0xFC00;

    private static readonly Lazy<Table> Rows = new(Load);

    /// <summary>The engine culture with the names of the locale an LCID names.</summary>
    /// <param name="localeId">The LCID's low 16 bits.</param>
    /// <param name="engineCulture">The culture whose separators stay (§15).</param>
    /// <param name="culture">The section culture, or null.</param>
    /// <returns>Whether Excel knows the locale.</returns>
    internal static bool TryGet(int localeId, CultureSpec engineCulture, [NotNullWhen(true)] out CultureSpec? culture)
    {
        Table table = Rows.Value;
        if (!table.ByLocaleId.TryGetValue(localeId, out Row? row))
        {
            // A language without a region is its first region, and a genitive id of a language whose
            // month has one form is that language. 1 and 2 are not languages here: Excel writes them
            // in its two euro formats, `[$€-1]` and `[$€-2]`.
            // The other ids left out here name a region Excel reads differently from the first.
            int language = localeId is > 2 and < 0x0400
                    and not (0x59 or 0x5D or 0x5F or 0x67 or 0x84 or 0x8C) ? localeId
                : (localeId & 0xFF00) == GenitiveBlock ? localeId & 0xFF
                : 0;
            if (language == 0 || !table.ByLocaleId.TryGetValue(0x0400 + language, out row))
            {
                culture = null;
                return false;
            }
        }

        culture = row.Over(engineCulture);
        return true;
    }

    /// <summary>The engine culture with the names of the locale a language tag names, in any letter case.</summary>
    /// <param name="tag">The tag. One with more subtags than Excel's is shortened from the right.</param>
    /// <param name="engineCulture">The culture whose separators stay (§15).</param>
    /// <param name="culture">The section culture, or null.</param>
    /// <returns>Whether the tag's language is one Excel knows.</returns>
    internal static bool TryGet(string tag, CultureSpec engineCulture, [NotNullWhen(true)] out CultureSpec? culture)
    {
        Table table = Rows.Value;
        string part = tag;
        while (true)
        {
            if (table.ByTag.TryGetValue(part, out Row? row) || table.ByLanguage.TryGetValue(part, out row))
            {
                culture = row.Over(engineCulture);
                return true;
            }

            int cut = part.LastIndexOf('-');
            if (cut <= 0)
            {
                culture = null;
                return false;
            }

            part = part[..cut];
        }
    }

    private static Table Load()
    {
        using Stream stream = typeof(LocaleNames).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"The assembly carries no '{Resource}'.");
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var byLocaleId = new Dictionary<int, Row>();
        var byTag = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
        var byLanguage = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is string line)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] cells = line.Split('\t');
            var row = new Row(
                cells[1],
                cells[2].Split('|'),
                cells[3].Split('|'),
                cells[4].Split('|'),
                cells[5].Split('|'),
                cells[6],
                cells[7]);
            byLocaleId.Add(int.Parse(cells[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture), row);
            byTag.Add(row.Tag, row);
            byLanguage.TryAdd(row.Tag.Split('-')[0], row);
        }

        return new Table(
            byLocaleId.ToFrozenDictionary(),
            byTag.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            byLanguage.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
    }

    private sealed record Table(
        FrozenDictionary<int, Row> ByLocaleId,
        FrozenDictionary<string, Row> ByTag,
        FrozenDictionary<string, Row> ByLanguage);

    private sealed record Row(
        string Tag,
        string[] Months,
        string[] ShortMonths,
        string[] Days,
        string[] ShortDays,
        string Am,
        string Pm)
    {
        internal CultureSpec Over(CultureSpec engineCulture) => engineCulture with
        {
            Bcp47 = Tag,
            MonthNames = Months,
            MonthAbbr = ShortMonths,
            DayNames = Days,
            DayAbbr = ShortDays,
            AmDesignator = Am,
            PmDesignator = Pm,
        };
    }
}
