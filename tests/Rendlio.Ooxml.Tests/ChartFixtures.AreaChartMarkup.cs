using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The ChartML an area render fixture is written from — and the one line plot its combo carries —
/// in <c>CT_*</c> sequence order.
/// </summary>
/// <remarks>
/// <para>
/// <b>Sequence order is load-bearing and nothing here reads it</b>, for the reason
/// <c>ChartFixtures.BarChartMarkup.cs</c> gives: desktop Excel refuses a whole workbook over one
/// out-of-order child. These write the children of <c>CT_AreaChart</c>, <c>CT_AreaSer</c>,
/// <c>CT_LineChart</c> and <c>CT_LineSer</c> in the order those complex types declare them, and
/// the chart space, the axes, the title and the legend come from the bar markup's helpers, which
/// are family-neutral.
/// </para>
/// <para>
/// <b>Every reference names a range that is really there</b> — the sheet's own name, the header
/// row for a series' name and the column under it for its values — so a person who opens the
/// workbook and edits a cell sees the chart follow. Only the caches are rendered from (FS-05 §2).
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>One <c>c:areaChart</c>, its children in <c>CT_AreaChart</c>'s sequence.</summary>
    /// <param name="series">The <c>c:ser</c> elements, already composed.</param>
    /// <returns>The markup.</returns>
    internal static string AreaPlot(IReadOnlyList<string> series)
    {
        var xml = new StringBuilder();
        xml.Append("""<c:areaChart><c:grouping val="standard"/><c:varyColors val="0"/>""");

        foreach (string one in series)
        {
            xml.Append(one);
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:axId val="{CategoryAxisId}"/><c:axId val="{ValueAxisId}"/></c:areaChart>""");
        return xml.ToString();
    }

    /// <summary>One <c>c:ser</c> of an area plot, its children in <c>CT_AreaSer</c>'s sequence.</summary>
    /// <param name="sheet">The sheet whose grid the references quote.</param>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>, and its column after the first.</param>
    /// <param name="name">Its cached name.</param>
    /// <param name="categories">The cached category labels.</param>
    /// <param name="values">The cached values, <see langword="null"/> entries being the blanks §6 reads.</param>
    /// <returns>The markup.</returns>
    internal static string AreaSeries(
        string sheet,
        int index,
        string name,
        IReadOnlyList<string> categories,
        IReadOnlyList<double?> values) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:ser><c:idx val="{index}"/><c:order val="{index}"/>{SeriesTx(sheet, index, name)}{SeriesCatVal(sheet, index, categories, values)}</c:ser>""");

    /// <summary>
    /// The combo's <c>c:lineChart</c>, its children in <c>CT_LineChart</c>'s sequence: a standard
    /// grouping, the series, and the show-markers flag Excel writes beside series that draw none.
    /// </summary>
    /// <param name="series">The <c>c:ser</c> elements, already composed.</param>
    /// <returns>The markup.</returns>
    internal static string ComboLinePlot(IReadOnlyList<string> series)
    {
        var xml = new StringBuilder();
        xml.Append("""<c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>""");

        foreach (string one in series)
        {
            xml.Append(one);
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:marker val="1"/><c:axId val="{CategoryAxisId}"/><c:axId val="{ValueAxisId}"/></c:lineChart>""");
        return xml.ToString();
    }

    /// <summary>
    /// One <c>c:ser</c> of the combo's line plot, its children in <c>CT_LineSer</c>'s sequence:
    /// no marker and no smoothing, so the line is FS-05 §3.2's plain polyline and nothing else.
    /// </summary>
    /// <param name="sheet">The sheet whose grid the references quote.</param>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>, and its column after the first.</param>
    /// <param name="name">Its cached name.</param>
    /// <param name="categories">The cached category labels.</param>
    /// <param name="values">The cached values.</param>
    /// <returns>The markup.</returns>
    internal static string ComboLineSeries(
        string sheet,
        int index,
        string name,
        IReadOnlyList<string> categories,
        IReadOnlyList<double?> values) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:ser><c:idx val="{index}"/><c:order val="{index}"/>{SeriesTx(sheet, index, name)}<c:marker><c:symbol val="none"/></c:marker>{SeriesCatVal(sheet, index, categories, values)}<c:smooth val="0"/></c:ser>""");

    /// <summary>A series' cached name, quoting its header cell.</summary>
    private static string SeriesTx(string sheet, int index, string name) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:tx><c:strRef><c:f>{sheet}!${ColumnName(index + 2)}$1</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>{name}</c:v></c:pt></c:strCache></c:strRef></c:tx>""");

    /// <summary>
    /// A series' cached categories and values, quoting column A and the series' own column. A
    /// <see langword="null"/> value writes no <c>c:pt</c> — the sparse cache FS-05 §2 reads a blank
    /// out of — and the <c>c:ptCount</c> still counts its slot.
    /// </summary>
    private static string SeriesCatVal(
        string sheet,
        int index,
        IReadOnlyList<string> categories,
        IReadOnlyList<double?> values)
    {
        string column = ColumnName(index + 2);
        var xml = new StringBuilder();

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:cat><c:strRef><c:f>{sheet}!$A$2:$A${categories.Count + 1}</c:f><c:strCache><c:ptCount val="{categories.Count}"/>""");
        for (int at = 0; at < categories.Count; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:pt idx="{at}"><c:v>{categories[at]}</c:v></c:pt>""");
        }

        xml.Append("</c:strCache></c:strRef></c:cat>");

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:val><c:numRef><c:f>{sheet}!${column}$2:${column}${values.Count + 1}</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="{values.Count}"/>""");
        for (int at = 0; at < values.Count; at++)
        {
            if (values[at] is { } value)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c:pt idx="{at}"><c:v>{Number(value)}</c:v></c:pt>""");
            }
        }

        xml.Append("</c:numCache></c:numRef></c:val>");
        return xml.ToString();
    }
}
