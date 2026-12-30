using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The ChartML a <c>c:barChart</c> render fixture is written from, in <c>CT_*</c> sequence order.
/// </summary>
/// <remarks>
/// <b>Sequence order is load-bearing and nothing here reads it.</b> FS-05's readers are forward-only
/// and take a chart part's children in any order; desktop Excel refuses a whole workbook over a
/// single out-of-order series child, measured when <c>CHT/detect-families</c>'s first draft was
/// refused for exactly that (<c>spec/fixtures/CHT/detect-families/README.md</c> §Provenance). These
/// helpers exist so the four render fixtures cannot get it wrong one at a time: each writes the
/// children of <c>CT_BarChart</c>, <c>CT_BarSer</c>, <c>CT_CatAx</c>, <c>CT_ValAx</c> and
/// <c>CT_Scaling</c> in the order those complex types declare them.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>One <c>c:chartSpace</c> around a bar plot.</summary>
    /// <param name="title">A <c>c:title</c> + <c>c:autoTitleDeleted</c> pair, or a lone one of either.</param>
    /// <param name="plot">The <c>c:barChart</c>.</param>
    /// <param name="axes">The <c>c:catAx</c> and <c>c:valAx</c>, in that order.</param>
    /// <param name="legend">A <c>c:legend</c>, or the empty string.</param>
    /// <returns>The part body, prologue excluded.</returns>
    internal static string BarChartSpace(string title, string plot, string axes, string legend = "") =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:chartSpace xmlns:c="{ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}"><c:chart>{title}<c:plotArea><c:layout/>{plot}{axes}</c:plotArea>{legend}<c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart></c:chartSpace>""");

    /// <summary>A <c>c:title</c> carrying one rich run, followed by <c>c:autoTitleDeleted val="0"</c>.</summary>
    /// <param name="text">The title's text.</param>
    /// <returns>The markup.</returns>
    internal static string Title(string text) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>{text}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title><c:autoTitleDeleted val="0"/>""");

    /// <summary>The <c>c:autoTitleDeleted val="1"</c> a chart with no title carries.</summary>
    internal const string NoTitle = """<c:autoTitleDeleted val="1"/>""";

    /// <summary>A <c>c:legend</c> at one of §4.3's positions, never overlaid.</summary>
    /// <param name="position">The <c>c:legendPos/@val</c> token.</param>
    /// <returns>The markup.</returns>
    internal static string Legend(string position) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:legend><c:legendPos val="{position}"/><c:overlay val="0"/></c:legend>""");

    /// <summary>One <c>c:barChart</c>, its children in <c>CT_BarChart</c>'s sequence.</summary>
    /// <param name="direction"><c>col</c> or <c>bar</c>.</param>
    /// <param name="series">The <c>c:ser</c> elements, already composed.</param>
    /// <param name="gapWidth">An explicit <c>c:gapWidth</c>, or <see langword="null"/> for §3.1's default.</param>
    /// <param name="overlap">An explicit <c>c:overlap</c>, or <see langword="null"/> for §3.1's default.</param>
    /// <returns>The markup.</returns>
    internal static string BarPlot(
        string direction,
        IReadOnlyList<string> series,
        int? gapWidth = null,
        int? overlap = null)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:barChart><c:barDir val="{direction}"/><c:grouping val="clustered"/><c:varyColors val="0"/>""");

        foreach (string one in series)
        {
            xml.Append(one);
        }

        if (gapWidth is { } gap)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:gapWidth val="{gap}"/>""");
        }

        if (overlap is { } lap)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:overlap val="{lap}"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:axId val="{CategoryAxisId}"/><c:axId val="{ValueAxisId}"/></c:barChart>""");
        return xml.ToString();
    }

    /// <summary>The <c>c:axId</c> every render fixture's category axis carries.</summary>
    internal const string CategoryAxisId = "111111111";

    /// <summary>The <c>c:axId</c> every render fixture's value axis carries.</summary>
    internal const string ValueAxisId = "222222222";

    /// <summary>One <c>c:ser</c>, its children in <c>CT_BarSer</c>'s sequence.</summary>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>.</param>
    /// <param name="name">Its cached name, or <see langword="null"/> for a series with no <c>c:tx</c>.</param>
    /// <param name="categories">The cached category labels, or <see langword="null"/> for no <c>c:cat</c>.</param>
    /// <param name="values">
    /// The cached values, <see langword="null"/> entries being the sparse points §2 leaves out — or
    /// the whole list <see langword="null"/> for §2's no-data series, whose <c>c:val</c> carries a
    /// <c>c:f</c> and no cache at all.
    /// </param>
    /// <returns>The markup.</returns>
    internal static string BarSeries(
        int index,
        string? name,
        IReadOnlyList<string>? categories,
        IReadOnlyList<double?>? values)
    {
        // The grid's layout: the categories in column A from row 2, series j's name and values in the
        // j-th column after it.
        char column = (char)('B' + index);
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:ser><c:idx val="{index}"/><c:order val="{index}"/>""");

        if (name is not null)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:tx><c:strRef><c:f>Data!${column}$1</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>{name}</c:v></c:pt></c:strCache></c:strRef></c:tx>""");
        }

        if (categories is not null)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:cat><c:strRef><c:f>Data!$A$2:$A${LastRow(categories.Count)}</c:f><c:strCache><c:ptCount val="{categories.Count}"/>""");
            for (int at = 0; at < categories.Count; at++)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c:pt idx="{at}"><c:v>{categories[at]}</c:v></c:pt>""");
            }

            xml.Append("</c:strCache></c:strRef></c:cat>");
        }

        if (values is null)
        {
            // §2's no-data series: a reference with no cache behind it. W4001, and it keeps its
            // legend entry and its colour slot.
            xml.Append(CultureInfo.InvariantCulture, $"""<c:val><c:numRef><c:f>Data!${column}$2:${column}${LastRow(categories?.Count ?? 0)}</c:f></c:numRef></c:val>""");
        }
        else
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:val><c:numRef><c:f>Data!${column}$2:${column}${LastRow(values.Count)}</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="{values.Count}"/>""");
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
        }

        xml.Append("</c:ser>");
        return xml.ToString();

        // Why: a range of no rows would run backwards, and desktop Excel then reads the header above it
        // as a category. The first row under the header is there, and empty.
        static int LastRow(int points) => Math.Max(points, 1) + 1;
    }

    /// <summary>One <c>c:catAx</c>, its children in <c>CT_CatAx</c>'s sequence.</summary>
    /// <param name="position">The <c>c:axPos/@val</c> token — <c>b</c> for a column chart, <c>l</c> for a bar one.</param>
    /// <param name="title">A <c>c:title</c>, or the empty string.</param>
    /// <returns>The markup.</returns>
    internal static string RenderCategoryAxis(string position, string title = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:catAx><c:axId val="{CategoryAxisId}"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="{position}"/>{title}<c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/><c:crossAx val="{ValueAxisId}"/><c:crosses val="autoZero"/><c:auto val="1"/><c:lblAlgn val="ctr"/><c:lblOffset val="100"/><c:noMultiLvlLbl val="0"/></c:catAx>""");

    /// <summary>One <c>c:valAx</c>, its children in <c>CT_ValAx</c>'s sequence.</summary>
    /// <param name="position">The <c>c:axPos/@val</c> token — <c>l</c> for a column chart, <c>b</c> for a bar one.</param>
    /// <param name="scaling">
    /// The inside of <c>c:scaling</c>, in <c>CT_Scaling</c>'s own order (<c>c:logBase</c>,
    /// <c>c:orientation</c>, <c>c:max</c>, <c>c:min</c>).
    /// </param>
    /// <param name="gridlines">Whether to write <c>c:majorGridlines</c>.</param>
    /// <param name="title">A <c>c:title</c>, or the empty string.</param>
    /// <param name="formatCode">An explicit <c>c:numFmt/@formatCode</c>, or <see langword="null"/>.</param>
    /// <param name="majorUnit">An explicit <c>c:majorUnit</c>, or <see langword="null"/>.</param>
    /// <returns>The markup.</returns>
    internal static string RenderValueAxis(
        string position,
        string scaling = """<c:orientation val="minMax"/>""",
        bool gridlines = false,
        string title = "",
        string? formatCode = null,
        double? majorUnit = null)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:valAx><c:axId val="{ValueAxisId}"/><c:scaling>{scaling}</c:scaling><c:delete val="0"/><c:axPos val="{position}"/>""");

        if (gridlines)
        {
            xml.Append("<c:majorGridlines/>");
        }

        xml.Append(title);

        if (formatCode is not null)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:numFmt formatCode="{formatCode}" sourceLinked="0"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/><c:crossAx val="{CategoryAxisId}"/><c:crosses val="autoZero"/><c:crossBetween val="between"/>""");

        if (majorUnit is { } unit)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:majorUnit val="{Number(unit)}"/>""");
        }

        xml.Append("</c:valAx>");
        return xml.ToString();
    }

    /// <summary>An axis <c>c:title</c> carrying one rich run.</summary>
    /// <param name="text">The title's text.</param>
    /// <returns>The markup.</returns>
    internal static string AxisTitle(string text) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>{text}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title>""");
}
