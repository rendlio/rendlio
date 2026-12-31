using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-04 §5.10's fixture of the icon rules that stand only in the newer part of the file: stars, triangles,
/// boxes, and sets put together from others.
/// </summary>
internal static partial class CfFixtures
{
    /// <summary>FS-04 §5.10's icon rules of the x14 half.</summary>
    internal const string IconSetsNewer = "CF/icon-sets-newer";

    /// <summary>The sheet name <see cref="IconSetsNewer"/> declares.</summary>
    internal const string IconSetsNewerSheet = "Newer";

    /// <summary>The <c>x14:cfRule</c> of one row of <see cref="IconSetsNewer"/>.</summary>
    /// <param name="Row">The row, whose cells <c>A:E</c> it covers. It is also the end of its <c>@id</c>.</param>
    /// <param name="Priority">Its <c>@priority</c>, or null for a rule that states none.</param>
    /// <param name="IconSet">The attributes of its <c>x14:iconSet</c>.</param>
    /// <param name="Thresholds">
    /// The <c>x14:cfvo</c>, each as its attributes and its value; the first is <see cref="FromTheLowest"/>
    /// where the rule does not say otherwise.
    /// </param>
    /// <param name="Icons">The <c>x14:cfIcon</c> elements, each as the set and the place in it.</param>
    private sealed record NewerRule(
        int Row,
        int? Priority,
        string IconSet,
        (string Attributes, int Value)[] Thresholds,
        params (string Set, int Id)[] Icons)
    {
        /// <summary>The first <c>x14:cfvo</c>.</summary>
        internal string First { get; init; } = FromTheLowest;
    }

    /// <summary>The first threshold as Excel writes it, which every value reaches.</summary>
    private const string FromTheLowest = """<x14:cfvo type="percent"><xm:f>0</xm:f></x14:cfvo>""";

    private static readonly (string Attributes, int Value)[] Thirds =
        [("type=\"percent\"", 33), ("type=\"percent\"", 67)];

    private static readonly NewerRule[] NewerRules =
    [
        new(1, 1, "iconSet=\"3Stars\"", Thirds),
        new(2, 2, "iconSet=\"3Triangles\"", Thirds),
        new(
            3,
            3,
            "iconSet=\"5Boxes\"",
            [("type=\"percent\"", 20), ("type=\"percent\"", 40), ("type=\"percent\"", 60), ("type=\"percent\"", 80)]),

        // Icons of three sets and an empty place among them; the list as the file has it, reversed or not.
        new(4, 4, "iconSet=\"3TrafficLights1\" custom=\"1\"", Thirds, ("3Symbols", 0), ("NoIcons", 0), ("5Boxes", 4)),
        new(
            5,
            5,
            "iconSet=\"3TrafficLights1\" custom=\"1\" reverse=\"1\"",
            Thirds,
            ("3Stars", 0),
            ("3Flags", 1),
            ("3Arrows", 2)),
        new(6, 6, "iconSet=\"3Stars\" showValue=\"0\" reverse=\"1\"", Thirds),

        // Beside a classic rule on the same cells: before it, after it, and with the same priority.
        new(7, 7, "iconSet=\"3Stars\"", Thirds),
        new(8, 108, "iconSet=\"3Stars\"", Thirds),
        new(9, 9, "iconSet=\"3Stars\"", Thirds),

        // Without a priority and without a classic rule of its id, Excel draws nothing.
        new(10, null, "iconSet=\"3Stars\"", Thirds),

        // One icon for three places, and three icons of a set that is not a custom one.
        new(11, 11, "iconSet=\"3Stars\" custom=\"1\"", Thirds, ("3Flags", 0)),
        new(12, 12, "iconSet=\"3Stars\"", Thirds, ("3Flags", 0), ("3Flags", 1), ("3Flags", 2)),

        // Empty places everywhere: the rule has the cells all the same, and the classic arrows stay away.
        new(13, 13, "iconSet=\"3Stars\" custom=\"1\"", Thirds, ("NoIcons", 0), ("NoIcons", 0), ("NoIcons", 0)),
        new(14, 14, "iconSet=\"3Stars\"", Thirds),
        new(15, 15, "iconSet=\"3Stars\"", [("type=\"num\" gte=\"0\"", 33), ("type=\"num\" gte=\"0\"", 67)]),

        // A first threshold that not every value reaches, before a classic rule that would have an icon for
        // them; and one of the type min, which is zero and not the lowest value.
        new(16, 16, "iconSet=\"3Stars\"", [("type=\"num\"", 40), ("type=\"num\"", 60)])
        {
            First = """<x14:cfvo type="num"><xm:f>20</xm:f></x14:cfvo>""",
        },
        new(17, 17, "iconSet=\"3Stars\"", [("type=\"num\"", 40), ("type=\"num\"", 60)])
        {
            First = """<x14:cfvo type="min"/>""",
        },
    ];

    /// <summary>
    /// The last row's rule, which is a classic one. Its lowest threshold in effect is the third, a <c>max</c>,
    /// which is zero; the values below that have no icon and are hidden all the same.
    /// </summary>
    private const string ClassicFromTwenty =
        """<conditionalFormatting sqref="A18:E18"><cfRule type="iconSet" priority="18"><iconSet iconSet="3Arrows" showValue="0"><cfvo type="num" val="20"/><cfvo type="num" val="40"/><cfvo type="max"/></iconSet></cfRule></conditionalFormatting>""";

    /// <summary>The classic <c>3Arrows</c> rules of <see cref="IconSetsNewer"/>: their rows and priorities.</summary>
    private static readonly (int Row, int Priority)[] NewerClassicRules = [(7, 107), (8, 8), (9, 9), (13, 113), (16, 116)];

    /// <summary>Builds <see cref="IconSetsNewer"/>.</summary>
    /// <returns>The container bytes.</returns>
    private static byte[] BuildIconSetsNewer()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpenX14("A1:E18"));
        xml.Append("<sheetData>");
        for (int row = 1; row <= NewerRules.Length + 1; row++)
        {
            string[] values = row switch
            {
                14 => ["0", "100", "text", "TRUE", "#N/A"],
                15 => ["0", "33", "50", "67", "100"],
                16 => ["0", "10", "20", "40", "60"],
                17 => ["-20", "-10", "0", "40", "60"],
                18 => ["-20", "-10", "0", "20", "60"],
                _ => ["0", "25", "50", "75", "100"],
            };
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}" ht="24" customHeight="1">""");
            for (int at = 0; at < values.Length; at++)
            {
                xml.Append(AxisCell(ColumnName(at + 1) + row.ToString(CultureInfo.InvariantCulture), values[at]));
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        foreach ((int row, int priority) in NewerClassicRules)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<conditionalFormatting sqref="A{row}:E{row}"><cfRule type="iconSet" priority="{priority}">{IconSetElement(new IconRule(row, "3Arrows", [33, 67]))}</cfRule></conditionalFormatting>""");
        }

        xml.Append(ClassicFromTwenty);
        xml.Append(CultureInfo.InvariantCulture, $"""<extLst><ext uri="{ConditionalFormattingReader.X14ConditionalFormattingUri}"><x14:conditionalFormattings>""");
        foreach (NewerRule rule in NewerRules)
        {
            string priority = rule.Priority is int stated
                ? string.Create(CultureInfo.InvariantCulture, $" priority=\"{stated}\"")
                : string.Empty;
            xml.Append(
                CultureInfo.InvariantCulture,
                $$"""<x14:conditionalFormatting><x14:cfRule type="iconSet"{{priority}} id="{5C0D1E2F-0000-4000-8000-0000000000{{rule.Row:D2}}}"><x14:iconSet {{rule.IconSet}}>""");
            xml.Append(rule.First);
            foreach ((string attributes, int value) in rule.Thresholds)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<x14:cfvo {attributes}><xm:f>{value}</xm:f></x14:cfvo>");
            }

            foreach ((string set, int id) in rule.Icons)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<x14:cfIcon iconSet="{set}" iconId="{id}"/>""");
            }

            xml.Append(
                CultureInfo.InvariantCulture,
                $"</x14:iconSet></x14:cfRule><xm:sqref>A{rule.Row}:E{rule.Row}</xm:sqref></x14:conditionalFormatting>");
        }

        xml.Append("</x14:conditionalFormattings></ext></extLst></worksheet>");
        return Package(IconSetsNewerSheet, xml.ToString(), MinimalStyles());
    }
}
