using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The four FS-04 §9 sparkline fixtures, split out of <see cref="CfFixtures"/>'s own file rather
/// than added to it.
/// </summary>
/// <remarks>
/// <para>Same contract as every other builder there — the committed bytes are what the tests read,
/// and this exists so they can be rebuilt and inspected rather than excavated. A separate file
/// because §9 is a separate section with a separate <c>ext</c>: nothing here shares a helper with
/// the conditional-formatting builders beyond the package shape itself.</para>
/// <para><b>Hand-authored, not Excel-written</b>, like every fixture in this directory. What Excel
/// <em>writes</em> for a sparkline is measured in
/// the unpublished oracle-probe record FS-04-sparklines §3 and is the source of §9.1's element and
/// attribute list; these workbooks then state the shapes that measurement licenses, including the
/// several Excel's own UI will not author — an omitted <c>@type</c>, an omitted
/// <c>@displayEmptyCellsAs</c>, and §9.1's refusals.</para>
/// </remarks>
internal static partial class CfFixtures
{
    /// <summary>
    /// FS-04 §9's <c>line</c> fixture — the marker family, the x axis, and the <c>gap</c>/<c>span</c>
    /// pair over the same data.
    /// </summary>
    internal const string SparklineLine = "CF/sparkline-line";

    /// <summary>The sheet name <see cref="SparklineLine"/> declares.</summary>
    internal const string SparklineLineSheet = "Line";

    /// <summary>
    /// FS-04 §9.4's <c>column</c> fixture — both sign cases, three point counts, and the exact zero
    /// that draws nothing.
    /// </summary>
    internal const string SparklineColumn = "CF/sparkline-column";

    /// <summary>The sheet name <see cref="SparklineColumn"/> declares.</summary>
    internal const string SparklineColumnSheet = "Column";

    /// <summary>FS-04 §9.4's <c>stacked</c> fixture — win, loss and a zero over one group.</summary>
    internal const string SparklineWinLoss = "CF/sparkline-winloss";

    /// <summary>The sheet name <see cref="SparklineWinLoss"/> declares.</summary>
    internal const string SparklineWinLossSheet = "WinLoss";

    /// <summary>
    /// FS-04 §9.1's refusals and §9.6's <c>unsupported</c> status, with one ordinary sparkline
    /// beside them as the control.
    /// </summary>
    internal const string SparklineUnsupported = "CF/sparkline-unsupported";

    /// <summary>The sheet name <see cref="SparklineUnsupported"/> declares.</summary>
    internal const string SparklineUnsupportedSheet = "Refused";

    /// <summary>
    /// The host column of every sparkline fixture — <b>H</b>, four columns clear of the widest
    /// source range, so a host is never mistaken for a data cell in a screenshot.
    /// </summary>
    internal const string SparklineHostColumn = "H";

    /// <summary>
    /// FS-04 §9.1's eight colour children with a distinguishable colour each, in the section's
    /// order. Deliberately <b>not</b> Excel's defaults: a fixture that stated them could not tell a
    /// reader that resolved a colour from one that fell back to §9.5.
    /// </summary>
    private const string SparklineColorChildren =
        """<x14:colorSeries rgb="FF1F77B4"/><x14:colorNegative rgb="FFD62728"/>"""
        + """<x14:colorAxis rgb="FF7F7F7F"/><x14:colorMarkers rgb="FF9467BD"/>"""
        + """<x14:colorFirst rgb="FF2CA02C"/><x14:colorLast rgb="FFFF7F0E"/>"""
        + """<x14:colorHigh rgb="FF17BECF"/><x14:colorLow rgb="FF8C564B"/>""";

    /// <summary>One <c>x14:sparklineGroup</c> of a sparkline fixture.</summary>
    /// <param name="Attributes">
    /// Everything inside the start tag after the element name, leading space included, or the empty
    /// string for a group that states nothing — which is §9.1's line group with every default.
    /// </param>
    /// <param name="Colors">The eight colour children, or the empty string for a group with none.</param>
    /// <param name="Sparklines">
    /// One <c>(xm:f, xm:sqref)</c> pair per sparkline in the group. A group holds more than one
    /// exactly where the fixture is about sharing attributes across them.
    /// </param>
    private sealed record SparkGroup(
        string Attributes,
        string Colors,
        params (string Formula, string Host)[] Sparklines);

    /// <summary>Builds one of the four sparkline fixtures.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not a sparkline fixture.</exception>
    private static byte[] BuildSparkline(string fixture) => fixture switch
    {
        SparklineLine => Package(
            SparklineLineSheet,
            SparklineSheetXml(SparklineLineSheet, "A1:H5", LineRows, LineGroups(SparklineLineSheet)),
            MinimalStyles()),
        SparklineColumn => Package(
            SparklineColumnSheet,
            SparklineSheetXml(SparklineColumnSheet, "A1:H4", ColumnRows, ColumnGroups(SparklineColumnSheet)),
            MinimalStyles()),
        SparklineWinLoss => Package(
            SparklineWinLossSheet,
            SparklineSheetXml(SparklineWinLossSheet, "A1:H2", WinLossRows, WinLossGroups(SparklineWinLossSheet)),
            MinimalStyles()),
        SparklineUnsupported => Package(
            SparklineUnsupportedSheet,
            SparklineSheetXml(
                SparklineUnsupportedSheet,
                "A1:H5",
                UnsupportedRows,
                UnsupportedGroups(SparklineUnsupportedSheet)),
            MinimalStyles()),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown sparkline fixture."),
    };

    // --- CF/sparkline-line -------------------------------------------------------------------
    //
    // Row 1 spans zero so the axis has somewhere to be; rows 2 and 3 hold the SAME data with one
    // blank in the middle, under `gap` and `span`, which is the only way to see that the two arms
    // differ; rows 4 and 5 are one group's two sparklines.
    private static (int Row, double?[] Values)[] LineRows =>
    [
        (1, [-40d, 10d, 55d, 100d, 25d, -15d]),
        (2, [10d, null, 30d, 40d, null, 60d]),
        (3, [10d, null, 30d, 40d, null, 60d]),
        (4, [5d, 15d, 10d, 20d, 12d, 25d]),
        (5, [25d, 12d, 20d, 10d, 15d, 5d]),
    ];

    private static SparkGroup[] LineGroups(string sheet) =>
    [
        // Every optional flag at once, so §9.5's ladder has a point that is several marks — A1 is
        // the first point AND negative, F1 is the last point AND negative, D1 is the high point.
        new(
            """ lineWeight="1.75" markers="1" high="1" low="1" first="1" last="1" negative="1" displayXAxis="1" """.TrimEnd(),
            SparklineColorChildren,
            (sheet + "!A1:F1", SparklineHostColumn + "1")),

        // The `gap`/`span` pair. Neither states a colour, so both also exercise §9.5's fallbacks.
        new(""" displayEmptyCellsAs="gap" """.TrimEnd(), string.Empty, (sheet + "!A2:F2", SparklineHostColumn + "2")),
        new(""" displayEmptyCellsAs="span" """.TrimEnd(), string.Empty, (sheet + "!A3:F3", SparklineHostColumn + "3")),

        // One group, two sparklines: §9.1's "the group's attributes and colours are shared by every
        // sparkline in it", and §9.6's "one occurrence per sparkline" — this group owes two.
        // States no @type at all, which is §9.1's measured default and the shape Excel itself writes.
        new(
            """ markers="1" """.TrimEnd(),
            SparklineColorChildren,
            (sheet + "!A4:F4", SparklineHostColumn + "4"),
            (sheet + "!A5:F5", SparklineHostColumn + "5")),
    ];

    // --- CF/sparkline-column -----------------------------------------------------------------
    //
    // Four rows, one per branch of §9.4's vertical rule: all-positive with min > 0 (the floor and
    // the compression), a second point count over the same branch, data spanning zero with two
    // exact zeros in it, and all-negative (the top baseline).
    private static (int Row, double?[] Values)[] ColumnRows =>
    [
        (1, [25d, 50d, 75d, 100d]),
        (2, [10d, 20d, 30d]),
        (3, [-100d, -50d, 0d, 50d, 100d, 0d]),
        (4, [-100d, -50d, -30d, -20d, -15d, -10d]),
    ];

    private static SparkGroup[] ColumnGroups(string sheet) =>
    [
        new(""" type="column" """.TrimEnd(), SparklineColorChildren, (sheet + "!A1:D1", SparklineHostColumn + "1")),
        new(""" type="column" """.TrimEnd(), string.Empty, (sheet + "!A2:C2", SparklineHostColumn + "2")),

        // @negative recolours the sub-zero marks; @displayXAxis puts the axis at zero, which on this
        // row is neither edge of the plot area.
        new(
            """ type="column" negative="1" displayXAxis="1" """.TrimEnd(),
            SparklineColorChildren,
            (sheet + "!A3:F3", SparklineHostColumn + "3")),
        new(""" type="column" """.TrimEnd(), SparklineColorChildren, (sheet + "!A4:F4", SparklineHostColumn + "4")),
    ];

    // --- CF/sparkline-winloss ----------------------------------------------------------------
    //
    // One row, because §9.4's `stacked` reads only each value's sign: magnitudes of 5 and 100 draw
    // the same block, which is the whole point, and a zero draws none.
    private static (int Row, double?[] Values)[] WinLossRows =>
    [
        (1, [5d, -3d, 100d, 0d, -0.5d, 1d]),
    ];

    private static SparkGroup[] WinLossGroups(string sheet) =>
    [
        new(
            """ type="stacked" negative="1" """.TrimEnd(),
            SparklineColorChildren,
            (sheet + "!A1:F1", SparklineHostColumn + "1")),
    ];

    // --- CF/sparkline-unsupported ------------------------------------------------------------
    private static (int Row, double?[] Values)[] UnsupportedRows =>
    [
        (1, [1d, 2d, 3d, 4d, 5d, 6d]),
    ];

    private static SparkGroup[] UnsupportedGroups(string sheet) =>
    [
        // §9.6's control: an ordinary sparkline in the same sheet as the two refusals, so a test
        // that asserts "unsupported" can also assert the neighbour is still approximated.
        new(string.Empty, string.Empty, (sheet + "!A1:F1", SparklineHostColumn + "1")),

        // §9.1's grammar: a defined name is a reference this module does not resolve.
        //
        // A FUNCTION — `SUM(Refused!A1:F1)` — is deliberately NOT here, and its absence is measured
        // rather than assumed: desktop Excel refuses to load a package whose `xm:f` is one, on its
        // own, with every other group in this file removed
        // (the unpublished oracle-probe record FS-04-sparklines §7). A committed workbook under spec/
        // states an expected Excel verdict (FS-00 §11), and "refuses-by-design" would be a claim
        // about this fixture's intent that is false: the fixture is about Rendlio's refusal, not
        // Excel's. So that arm is pinned by SparklineFormulaTests over the text alone, which is
        // where a grammar belongs anyway.
        new(string.Empty, string.Empty, ("SparkRange", SparklineHostColumn + "2")),

        // A rectangle on a sheet this workbook does not hold — §9.3's own refusal, and a different
        // one from the one above: the text IS a reference, and it resolves to nothing.
        new(string.Empty, string.Empty, ("Absent!A1:F1", SparklineHostColumn + "3")),

        // §9.4's axis options, which refuse nothing: from right to left, and dates without a range of them,
        // for which Excel draws nothing.
        new(""" rightToLeft="1" """.TrimEnd(), string.Empty, (sheet + "!A1:F1", SparklineHostColumn + "4")),
        new(
            """ type="column" dateAxis="1" minAxisType="custom" manualMin="0" """.TrimEnd(),
            string.Empty,
            (sheet + "!A1:F1", SparklineHostColumn + "5")),
    ];

    /// <summary>
    /// A sparkline fixture's worksheet part: the source rows, then the <c>extLst</c> carrying
    /// §9.1's groups.
    /// </summary>
    /// <remarks>
    /// <c>CT_Worksheet</c>'s sequence is fixed and these files are opened by desktop Excel, so the
    /// order is dimension, sheetViews, sheetFormatPr, cols, sheetData, extLst — with <c>extLst</c>
    /// last, where the schema puts it.
    /// </remarks>
    private static string SparklineSheetXml(
        string sheet,
        string dimension,
        (int Row, double?[] Values)[] rows,
        SparkGroup[] groups)
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpenX14(dimension));

        // A stated host geometry, so a golden assertion is about §9.4's arithmetic rather than about
        // a default nobody wrote down. 24 characters wide and 48 pt tall is a host big enough that
        // the 1.08 pt floor and the 2.4 pt marker are both a legible fraction of it.
        xml.Append("""<cols><col min="1" max="6" width="8" customWidth="1"/><col min="8" max="8" width="24" customWidth="1"/></cols>""");

        xml.Append("<sheetData>");
        foreach ((int row, double?[] values) in rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}" ht="48" customHeight="1">""");
            for (int at = 0; at < values.Length; at++)
            {
                // A blank source cell is an ABSENT <c>, not an empty one: FS-01 §4.1 makes the two
                // the same thing, and the absent spelling is what a producer writes.
                if (values[at] is not double value)
                {
                    continue;
                }

                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{ColumnName(at + 1)}{row}"><v>{value.ToString("R", CultureInfo.InvariantCulture)}</v></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        xml.Append("<extLst>");
        // Both prefixes are already bound on the root by SheetOpenX14, for the reason that helper
        // gives, so the ext declares neither.
        xml.Append(CultureInfo.InvariantCulture, $"""<ext uri="{SparklineReader.X14SparklineUri}">""");
        xml.Append("<x14:sparklineGroups>");
        foreach (SparkGroup group in groups)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<x14:sparklineGroup{group.Attributes}>");
            xml.Append(group.Colors);
            xml.Append("<x14:sparklines>");
            foreach ((string formula, string host) in group.Sparklines)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"<x14:sparkline><xm:f>{formula}</xm:f><xm:sqref>{host}</xm:sqref></x14:sparkline>");
            }

            xml.Append("</x14:sparklines>");
            xml.Append("</x14:sparklineGroup>");
        }

        xml.Append("</x14:sparklineGroups></ext></extLst>");
        xml.Append("</worksheet>");
        return xml.ToString();
    }
}
