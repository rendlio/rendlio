using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The ChartML a <c>c:scatterChart</c> render fixture is written from, in <c>CT_*</c> sequence order.
/// </summary>
/// <remarks>
/// <b>Sequence order is load-bearing and nothing here reads it</b> — the reason
/// <c>ChartFixtures.BarChartMarkup.cs</c> gives for the bar helpers, over <c>CT_ScatterChart</c>,
/// <c>CT_ScatterSer</c>, <c>CT_Marker</c> and <c>CT_ValAx</c>: desktop Excel refuses a whole workbook
/// over one out-of-order series child, and FS-05's readers take any order.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>The <c>c:axId</c> every scatter fixture's horizontal axis carries — the pair's first.</summary>
    internal const string ScatterXAxisId = "333333333";

    /// <summary>The <c>c:axId</c> every scatter fixture's vertical axis carries — the pair's second.</summary>
    internal const string ScatterYAxisId = "444444444";

    /// <summary>One <c>c:chartSpace</c> around a scatter plot.</summary>
    /// <param name="title">A <c>c:title</c> + <c>c:autoTitleDeleted</c> pair.</param>
    /// <param name="plot">The <c>c:scatterChart</c>.</param>
    /// <param name="axes">The two <c>c:valAx</c>, horizontal first.</param>
    /// <param name="legend">A <c>c:legend</c>, or the empty string.</param>
    /// <param name="date1904">
    /// Whether to write <c>c:date1904 val="1"</c>, which Excel writes in every chart part of a workbook
    /// on the 1904 date system — <c>CT_ChartSpace</c>'s first child.
    /// </param>
    /// <returns>The part body, prologue excluded.</returns>
    internal static string ScatterChartSpace(string title, string plot, string axes, string legend, bool date1904 = false) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:chartSpace xmlns:c="{ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}">{(date1904 ? """<c:date1904 val="1"/>""" : string.Empty)}<c:chart>{title}<c:plotArea><c:layout/>{plot}{axes}</c:plotArea>{legend}<c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart></c:chartSpace>""");

    /// <summary>One <c>c:scatterChart</c>, its children in <c>CT_ScatterChart</c>'s sequence.</summary>
    /// <param name="style">The <c>c:scatterStyle/@val</c> token.</param>
    /// <param name="series">The <c>c:ser</c> elements, already composed.</param>
    /// <returns>The markup.</returns>
    internal static string ScatterPlot(string style, IReadOnlyList<string> series)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:scatterChart><c:scatterStyle val="{style}"/><c:varyColors val="0"/>""");

        foreach (string one in series)
        {
            xml.Append(one);
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:axId val="{ScatterXAxisId}"/><c:axId val="{ScatterYAxisId}"/></c:scatterChart>""");
        return xml.ToString();
    }

    /// <summary>One scatter series' x data — a number per point, labels, or no <c>c:xVal</c> at all.</summary>
    /// <param name="Numbers">The cached x numbers, <see langword="null"/> entries being sparse gaps.</param>
    /// <param name="Labels">The cached x strings, for §3.5's ordinal fallback.</param>
    /// <param name="FormatCode">The x cache's <c>c:formatCode</c>.</param>
    internal sealed record ScatterX(
        IReadOnlyList<double?>? Numbers,
        IReadOnlyList<string>? Labels,
        string FormatCode = "General");

    /// <summary>One <c>c:ser</c>, its children in <c>CT_ScatterSer</c>'s sequence.</summary>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>.</param>
    /// <param name="name">Its cached name.</param>
    /// <param name="marker">A <c>c:marker</c>, or the empty string for none.</param>
    /// <param name="points">The <c>c:dPt</c> elements, already composed.</param>
    /// <param name="sheet">The sheet the <c>c:f</c> references name.</param>
    /// <param name="x">The x data, or <see langword="null"/> for a series with no <c>c:xVal</c>.</param>
    /// <param name="y">
    /// The cached y values, <see langword="null"/> entries being sparse gaps — or the whole list
    /// <see langword="null"/> for §2's no-data series, whose <c>c:yVal</c> carries a <c>c:f</c> and
    /// no cache.
    /// </param>
    /// <returns>The markup.</returns>
    internal static string ScatterSeries(
        int index,
        string name,
        string marker,
        IReadOnlyList<string> points,
        string sheet,
        ScatterX? x,
        IReadOnlyList<double?>? y)
    {
        string column = ((char)('A' + (index * 2))).ToString();
        string yColumn = ((char)('B' + (index * 2))).ToString();

        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:ser><c:idx val="{index}"/><c:order val="{index}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:tx><c:strRef><c:f>{sheet}!${yColumn}$1</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>{name}</c:v></c:pt></c:strCache></c:strRef></c:tx>""");
        xml.Append(marker);

        foreach (string point in points)
        {
            xml.Append(point);
        }

        if (x is { Labels: { } labels })
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:xVal><c:strRef><c:f>{sheet}!${column}$2:${column}${labels.Count + 1}</c:f><c:strCache><c:ptCount val="{labels.Count}"/>""");
            for (int at = 0; at < labels.Count; at++)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c:pt idx="{at}"><c:v>{labels[at]}</c:v></c:pt>""");
            }

            xml.Append("</c:strCache></c:strRef></c:xVal>");
        }
        else if (x is { Numbers: { } numbers })
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:xVal><c:numRef><c:f>{sheet}!${column}$2:${column}${numbers.Count + 1}</c:f>""");
            AppendNumbers(xml, x.FormatCode, numbers);
            xml.Append("</c:numRef></c:xVal>");
        }

        if (y is null)
        {
            // §2's no-data series: a reference with no cache behind it. W4001, and it keeps its
            // legend entry and its colour slot.
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:yVal><c:numRef><c:f>{sheet}!${yColumn}$2:${yColumn}$7</c:f></c:numRef></c:yVal>""");
        }
        else
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:yVal><c:numRef><c:f>{sheet}!${yColumn}$2:${yColumn}${y.Count + 1}</c:f>""");
            AppendNumbers(xml, "General", y);
            xml.Append("</c:numRef></c:yVal>");
        }

        xml.Append("""<c:smooth val="0"/></c:ser>""");
        return xml.ToString();
    }

    /// <summary>A <c>c:marker</c>, its children in <c>CT_Marker</c>'s sequence.</summary>
    /// <param name="symbol">The <c>c:symbol/@val</c>, or <see langword="null"/> for no <c>c:symbol</c>.</param>
    /// <param name="size">The <c>c:size/@val</c>, or <see langword="null"/> for none.</param>
    /// <returns>The markup.</returns>
    internal static string ScatterMarker(string? symbol, int? size = null)
    {
        var xml = new StringBuilder("<c:marker>");
        if (symbol is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:symbol val="{symbol}"/>""");
        }

        if (size is { } stated)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:size val="{stated}"/>""");
        }

        xml.Append("</c:marker>");
        return xml.ToString();
    }

    /// <summary>A <c>c:dPt</c> overriding one point's marker, in <c>CT_DPt</c>'s sequence.</summary>
    /// <param name="idx">The point.</param>
    /// <param name="marker">Its <c>c:marker</c>.</param>
    /// <returns>The markup.</returns>
    internal static string ScatterPoint(int idx, string marker) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:dPt><c:idx val="{idx}"/>{marker}</c:dPt>""");

    /// <summary>One scatter <c>c:valAx</c>, its children in <c>CT_ValAx</c>'s sequence.</summary>
    /// <param name="axisId">This axis's id.</param>
    /// <param name="crossId">The axis it crosses.</param>
    /// <param name="position">The <c>c:axPos/@val</c> token.</param>
    /// <param name="gridlines">Whether to write <c>c:majorGridlines</c>.</param>
    /// <param name="title">A <c>c:title</c>, or the empty string.</param>
    /// <param name="formatCode">
    /// A <c>c:numFmt/@formatCode</c> written <c>sourceLinked="1"</c>, or <see langword="null"/> for none.
    /// </param>
    /// <returns>The markup.</returns>
    internal static string ScatterValueAxis(
        string axisId,
        string crossId,
        string position,
        bool gridlines,
        string title = "",
        string? formatCode = null)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:valAx><c:axId val="{axisId}"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="{position}"/>""");

        if (gridlines)
        {
            xml.Append("<c:majorGridlines/>");
        }

        xml.Append(title);

        if (formatCode is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:numFmt formatCode="{formatCode}" sourceLinked="1"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/><c:crossAx val="{crossId}"/><c:crosses val="autoZero"/><c:crossBetween val="midCat"/></c:valAx>""");
        return xml.ToString();
    }

    /// <summary>A numeric cache's <c>c:formatCode</c>, <c>c:ptCount</c> and points.</summary>
    private static void AppendNumbers(StringBuilder xml, string formatCode, IReadOnlyList<double?> values)
    {
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:numCache><c:formatCode>{formatCode}</c:formatCode><c:ptCount val="{values.Count}"/>""");
        for (int at = 0; at < values.Count; at++)
        {
            if (values[at] is { } value)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c:pt idx="{at}"><c:v>{Number(value)}</c:v></c:pt>""");
            }
        }

        xml.Append("</c:numCache>");
    }
}
