using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-04 §9.4's fixture of the axes a group gives its small charts: shared and stated ends, the date axis,
/// right to left, and what the values and the hidden rows between them come to.
/// </summary>
/// <remarks>
/// The data stands in <c>A:G</c> and the charts in <c>I:L</c>, one page in all, so that one export shows
/// every rule. A second sheet holds the values of the charts for which it matters that they are elsewhere.
/// </remarks>
internal static partial class CfFixtures
{
    /// <summary>FS-04 §9.4's axes.</summary>
    internal const string SparklineAxes = "CF/sparkline-axes";

    /// <summary>The sheet name <see cref="SparklineAxes"/> declares.</summary>
    internal const string SparklineAxesSheet = "Axes";

    /// <summary>The sheet beside it, whose cells some of the charts read.</summary>
    internal const string SparklineAxesSecondSheet = "Elsewhere";

    /// <summary>One group of <see cref="SparklineAxes"/>.</summary>
    /// <param name="Attributes">The attributes of its start tag.</param>
    /// <param name="Dates">The range its <c>xm:f</c> names, or null for a group without one.</param>
    /// <param name="Sparklines">The range and the host of each sparkline; a range may name its sheet.</param>
    private sealed record AxisGroup(
        string Attributes,
        string? Dates,
        params (string Source, string Host)[] Sparklines);

    /// <summary>The rows of <see cref="SparklineAxes"/>; row 12 and column G are hidden.</summary>
    private static readonly (int Row, string[] Cells)[] AxisRows =
    [
        (1, ["20", "40", "60", "80", "50", "30"]),
        (2, ["-5", "5", "10", "25", "15", "-10"]),

        // Days: 1, 2, 5, 6, 12 and 3 January 2026, so the last point stands third.
        (3, ["46023", "46024", "46027", "46028", "46034", "46025"]),
        (4, ["10", "30", "20", "40", "35", "25"]),

        // The last days of January, February, March, June and July 2026, and a point without a date.
        (5, ["46053", "46081", "46112", "46203", "46234", string.Empty]),

        // The last days of 2025, 2026, 2027, 2029, 2030 and 2031.
        (6, ["46022", "46387", "46752", "47483", "47848", "48213"]),
        (7, ["10", "text", "TRUE", "#N/A", "20", "#DIV/0!"]),
        (8, [string.Empty, "5", "8", "3", "6", string.Empty]),
        (9, ["0", "0", "0", "0", "0", "0"]),
        (10, ["10"]),
        (11, ["50"]),
        (12, ["90"]),
        (13, ["30"]),
        (14, ["20"]),
        (15, ["40"]),
        (16, ["10", "50", "30", "20", "40", "25", "90"]),
        (17, ["20", "40", "60", "80", "50", "30"]),
        (18, ["-20", "-40", "-60", "-80", "-50", "-30"]),
    ];

    /// <summary>The rows of <see cref="SparklineAxesSecondSheet"/>.</summary>
    private static readonly (int Row, string[] Cells)[] ElsewhereRows =
    [
        (1, ["20", "40", "60", "80", "50", "30"]),
        (2, ["-20", "-40", "-60", "-80", "-50", "-30"]),
        (3, ["#N/A", "#N/A", "#N/A", "#N/A", "#N/A", "#N/A"]),
    ];

    private static readonly AxisGroup[] AxisGroups =
    [
        new("""displayEmptyCellsAs="gap" markers="1" displayXAxis="1" minAxisType="group" maxAxisType="group" """, null, ("A1:F1", "I1"), ("A2:F2", "I2")),
        new("""type="column" displayEmptyCellsAs="gap" negative="1" maxAxisType="group" """, null, ("A1:F1", "J1"), ("A2:F2", "J2")),
        new("""displayEmptyCellsAs="gap" minAxisType="custom" maxAxisType="custom" manualMin="0" manualMax="100" """, null, ("A1:F1", "K1")),
        new("""type="column" displayEmptyCellsAs="gap" minAxisType="custom" maxAxisType="custom" manualMin="0" manualMax="20" """, null, ("A2:F2", "K2")),
        new("""displayEmptyCellsAs="gap" first="1" last="1" rightToLeft="1" """, null, ("A1:F1", "L1")),
        new("""type="column" displayEmptyCellsAs="gap" negative="1" displayXAxis="1" rightToLeft="1" """, null, ("A2:F2", "L2")),

        // Nothing is drawn: the lower end above the upper one, dates without a range, an end without a number.
        new("""displayEmptyCellsAs="gap" markers="1" minAxisType="custom" maxAxisType="custom" manualMin="50" manualMax="10" """, null, ("A1:F1", "I3")),
        new("""displayEmptyCellsAs="gap" markers="1" dateAxis="1" """, null, ("A1:F1", "J3")),
        new("""displayEmptyCellsAs="gap" markers="1" maxAxisType="custom" """, null, ("A1:F1", "K3")),
        new("""type="stacked" displayEmptyCellsAs="gap" negative="1" rightToLeft="1" """, null, ("A2:F2", "L3")),

        // Days, months and years; the first and the last point are those of the lowest and the highest date.
        new("""displayEmptyCellsAs="gap" first="1" last="1" dateAxis="1" """, "A3:F3", ("A4:F4", "I4")),
        new("""type="column" displayEmptyCellsAs="gap" dateAxis="1" """, "A3:F3", ("A4:F4", "J4")),
        new("""type="column" displayEmptyCellsAs="gap" dateAxis="1" """, "A5:F5", ("A4:F4", "K4")),
        new("""type="column" displayEmptyCellsAs="gap" dateAxis="1" rightToLeft="1" """, "A6:F6", ("A4:F4", "L4")),

        new("""displayEmptyCellsAs="gap" markers="1" """, null, ("A7:F7", "I7")),
        new("""type="column" displayEmptyCellsAs="gap" """, null, ("A7:F7", "J7")),
        new("""type="stacked" displayEmptyCellsAs="gap" """, null, ("A7:F7", "K7")),

        new("""displayEmptyCellsAs="gap" first="1" last="1" """, null, ("A8:F8", "I8")),
        new("""type="column" displayEmptyCellsAs="gap" markers="1" high="1" """, null, ("A8:F8", "J8")),

        // Zeros alone: at the bottom under a stated lower end, at the top under a stated upper one.
        new("""displayEmptyCellsAs="gap" minAxisType="custom" manualMin="0" """, null, ("A9:F9", "I9")),
        new("""displayEmptyCellsAs="gap" maxAxisType="custom" manualMax="0" """, null, ("A9:F9", "J9")),

        new("""displayEmptyCellsAs="gap" markers="1" """, null, ("A10:A15", "I10"), ("A16:G16", "I16")),
        new("""displayEmptyCellsAs="gap" markers="1" displayHidden="1" """, null, ("A10:A15", "J10"), ("A16:G16", "J16")),

        // One shared end, blank cells as zero: values of the sheet behind bring zero in where another group
        // follows, those beside the chart do not, and a chart of #N/A alone changes nothing.
        new("""type="column" displayXAxis="1" minAxisType="group" """, null, ("Elsewhere!A1:F1", "I17")),
        new("""type="column" displayXAxis="1" minAxisType="group" """, null, ("A17:F17", "J17")),
        new("""type="column" minAxisType="group" """, null, ("Elsewhere!A1:F1", "K17"), ("Elsewhere!A3:F3", "L17")),
        new("""type="column" displayXAxis="1" maxAxisType="group" """, null, ("Elsewhere!A2:F2", "I18")),
        new("""type="column" displayXAxis="1" maxAxisType="group" """, null, ("A18:F18", "J18")),

        // The negative points of a line, alone and beside the highest.
        new("""displayEmptyCellsAs="gap" negative="1" """, null, ("A2:F2", "K18")),
        new("""displayEmptyCellsAs="gap" negative="1" high="1" """, null, ("A2:F2", "L18")),
    ];

    /// <summary>Builds <see cref="SparklineAxes"/>.</summary>
    /// <returns>The container bytes.</returns>
    private static byte[] BuildSparklineAxes()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpenX14("A1:L18"));
        xml.Append("""<cols><col min="1" max="6" width="6" customWidth="1"/><col min="7" max="7" width="6" hidden="1" customWidth="1"/><col min="8" max="8" width="2" customWidth="1"/><col min="9" max="12" width="10" customWidth="1"/></cols>""");
        AppendAxisRows(xml, AxisRows, hidden: 12);
        xml.Append(CultureInfo.InvariantCulture, $"""<extLst><ext uri="{SparklineReader.X14SparklineUri}"><x14:sparklineGroups>""");
        foreach (AxisGroup group in AxisGroups)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<x14:sparklineGroup {group.Attributes.TrimEnd()}>{SparklineColorChildren}");
            if (group.Dates is string dates)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<xm:f>{SparklineAxesSheet}!{dates}</xm:f>");
            }

            xml.Append("<x14:sparklines>");
            foreach ((string source, string host) in group.Sparklines)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"<x14:sparkline><xm:f>{(source.Contains('!', StringComparison.Ordinal) ? source : $"{SparklineAxesSheet}!{source}")}</xm:f><xm:sqref>{host}</xm:sqref></x14:sparkline>");
            }

            xml.Append("</x14:sparklines></x14:sparklineGroup>");
        }

        xml.Append("</x14:sparklineGroups></ext></extLst></worksheet>");

        var elsewhere = new StringBuilder(SheetOpen("A1:F3"));
        AppendAxisRows(elsewhere, ElsewhereRows, hidden: null);
        elsewhere.Append("</worksheet>");
        return TwoSheetPackage(
            SparklineAxesSheet,
            xml.ToString(),
            SparklineAxesSecondSheet,
            elsewhere.ToString(),
            MinimalStyles());
    }

    /// <summary>The <c>sheetData</c> of one of the two sheets.</summary>
    private static void AppendAxisRows(StringBuilder xml, IEnumerable<(int Row, string[] Cells)> rows, int? hidden)
    {
        xml.Append("<sheetData>");
        foreach ((int row, string[] cells) in rows)
        {
            string flag = row == hidden ? " hidden=\"1\"" : string.Empty;
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}" ht="36" customHeight="1"{flag}>""");
            for (int at = 0; at < cells.Length; at++)
            {
                xml.Append(AxisCell(ColumnName(at + 1) + row.ToString(CultureInfo.InvariantCulture), cells[at]));
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
    }

    /// <summary>One cell: a number, a text, a truth value, an error, or none for the empty string.</summary>
    private static string AxisCell(string reference, string content) => content switch
    {
        "" => string.Empty,
        "TRUE" => $"""<c r="{reference}" t="b"><v>1</v></c>""",
        ['#', ..] => $"""<c r="{reference}" t="e"><v>{content}</v></c>""",
        "text" => $"""<c r="{reference}" t="inlineStr"><is><t>{content}</t></is></c>""",
        _ => $"""<c r="{reference}"><v>{content}</v></c>""",
    };
}
