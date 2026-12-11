using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>One <c>c:marker</c> as a line render fixture writes it.</summary>
/// <param name="Symbol">
/// <c>c:symbol/@val</c>, or <see langword="null"/> for a <c>c:marker</c> with no <c>c:symbol</c>
/// child — FS-05 §8's measured second arm, which takes the per-series cycle.
/// </param>
/// <param name="Size"><c>c:size/@val</c>, or <see langword="null"/> for none.</param>
internal sealed record LineMarkerSpec(string? Symbol, int? Size);

/// <summary>One <c>c:dPt</c> overriding a single point's marker.</summary>
/// <param name="Index">The point's <c>c:idx</c>.</param>
/// <param name="Marker">Its own <c>c:marker</c>.</param>
internal sealed record LinePointSpec(int Index, LineMarkerSpec Marker);

/// <summary>
/// The ChartML a <c>c:lineChart</c> render fixture is written from, in <c>CT_*</c> sequence order.
/// </summary>
/// <remarks>
/// <b>Sequence order is load-bearing, and the reason is the bar markup's.</b> Desktop Excel refuses a
/// whole workbook over a single out-of-order series child (<c>ChartFixtures.BarChartMarkup.cs</c>), so
/// these helpers write the children of <c>CT_LineChart</c>, <c>CT_LineSer</c>, <c>CT_Marker</c> and
/// <c>CT_DPt</c> in the order those complex types declare them: a series is <c>c:idx</c>,
/// <c>c:order</c>, <c>c:tx</c>, <c>c:marker</c>, <c>c:dPt</c>*, <c>c:cat</c>, <c>c:val</c>,
/// <c>c:smooth</c>; a plot is <c>c:grouping</c>, <c>c:varyColors</c>, the series, <c>c:marker</c>
/// (the show-markers flag), the two <c>c:axId</c>. The axes are the bar markup's, unchanged — a
/// line chart's <c>c:catAx</c>/<c>c:valAx</c> pair is the same <c>CT_CatAx</c>/<c>CT_ValAx</c>.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>One <c>c:chartSpace</c> around a line plot.</summary>
    /// <param name="title">A <c>c:title</c> + <c>c:autoTitleDeleted</c> pair, or a lone one of either.</param>
    /// <param name="plot">The <c>c:lineChart</c>.</param>
    /// <param name="axes">The <c>c:catAx</c> and <c>c:valAx</c>, in that order.</param>
    /// <param name="legend">A <c>c:legend</c>, or the empty string.</param>
    /// <param name="blanks">The <c>c:dispBlanksAs/@val</c> token — FS-05 §6's rule.</param>
    /// <returns>The part body, prologue excluded.</returns>
    internal static string LineChartSpace(string title, string plot, string axes, string legend, string blanks) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:chartSpace xmlns:c="{ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}"><c:chart>{title}<c:plotArea><c:layout/>{plot}{axes}</c:plotArea>{legend}<c:plotVisOnly val="1"/><c:dispBlanksAs val="{blanks}"/></c:chart></c:chartSpace>""");

    /// <summary>One <c>c:lineChart</c>, its children in <c>CT_LineChart</c>'s sequence.</summary>
    /// <param name="series">The <c>c:ser</c> elements, already composed.</param>
    /// <param name="showMarkers">
    /// The plot-level show-markers flag, <c>&lt;c:marker val="1"/&gt;</c> — what Excel writes beside
    /// a line-with-markers chart's per-series symbols.
    /// </param>
    /// <returns>The markup.</returns>
    internal static string LinePlot(IReadOnlyList<string> series, bool showMarkers)
    {
        var xml = new StringBuilder();
        xml.Append("""<c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>""");

        foreach (string one in series)
        {
            xml.Append(one);
        }

        if (showMarkers)
        {
            xml.Append("""<c:marker val="1"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:axId val="{CategoryAxisId}"/><c:axId val="{ValueAxisId}"/></c:lineChart>""");
        return xml.ToString();
    }

    /// <summary>One <c>c:ser</c>, its children in <c>CT_LineSer</c>'s sequence.</summary>
    /// <param name="sheet">
    /// The sheet whose grid the caches quote — FS-05 §2 renders from the caches and never evaluates
    /// the <c>c:f</c>, so the reference is there to make the package one a person can check.
    /// </param>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>.</param>
    /// <param name="name">Its cached name.</param>
    /// <param name="categories">The cached category labels.</param>
    /// <param name="values">
    /// The cached values, <see langword="null"/> entries being the sparse points FS-05 §2 leaves out
    /// — the blanks §6's rule is about.
    /// </param>
    /// <param name="marker">The series' <c>c:marker</c>, or <see langword="null"/> for none.</param>
    /// <param name="points">The <c>c:dPt</c> overrides, in index order.</param>
    /// <param name="smooth">The series' <c>c:smooth/@val</c>.</param>
    /// <returns>The markup.</returns>
    internal static string LineSeries(
        string sheet,
        int index,
        string name,
        IReadOnlyList<string> categories,
        IReadOnlyList<double?> values,
        LineMarkerSpec? marker,
        IReadOnlyList<LinePointSpec> points,
        bool smooth)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:ser><c:idx val="{index}"/><c:order val="{index}"/>""");

        string column = ColumnName(index + 2);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:tx><c:strRef><c:f>{sheet}!${column}$1</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>{name}</c:v></c:pt></c:strCache></c:strRef></c:tx>""");

        if (marker is not null)
        {
            xml.Append(Marker(marker));
        }

        foreach (LinePointSpec point in points)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:dPt><c:idx val="{point.Index}"/>{Marker(point.Marker)}<c:bubble3D val="0"/></c:dPt>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:cat><c:strRef><c:f>{sheet}!$A$2:$A${categories.Count + 1}</c:f><c:strCache><c:ptCount val="{categories.Count}"/>""");
        for (int at = 0; at < categories.Count; at++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:pt idx="{at}"><c:v>{categories[at]}</c:v></c:pt>""");
        }

        xml.Append("</c:strCache></c:strRef></c:cat>");

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:val><c:numRef><c:f>{sheet}!${column}$2:${column}${values.Count + 1}</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="{values.Count}"/>""");
        for (int at = 0; at < values.Count; at++)
        {
            if (values[at] is { } value)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c:pt idx="{at}"><c:v>{Number(value)}</c:v></c:pt>""");
            }
        }

        xml.Append("</c:numCache></c:numRef></c:val>");
        xml.Append(CultureInfo.InvariantCulture, $"""<c:smooth val="{(smooth ? 1 : 0)}"/></c:ser>""");
        return xml.ToString();
    }

    /// <summary>One <c>c:marker</c>, its children in <c>CT_Marker</c>'s sequence.</summary>
    private static string Marker(LineMarkerSpec marker)
    {
        var xml = new StringBuilder("<c:marker>");
        if (marker.Symbol is { } symbol)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:symbol val="{symbol}"/>""");
        }

        if (marker.Size is { } size)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:size val="{size}"/>""");
        }

        xml.Append("</c:marker>");
        return xml.ToString();
    }
}
