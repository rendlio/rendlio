using System.Globalization;
using System.Security;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The categories every series of one plot shares: strings, or numbers with the format code the
/// cache states for them (FS-05 §2's "<c>numCache</c> → formatted per its formatCode").
/// </summary>
/// <param name="Labels">The string categories, or <see langword="null"/> for numeric ones.</param>
/// <param name="Numbers">The numeric categories, or <see langword="null"/> for string ones.</param>
/// <param name="FormatCode">The numeric cache's <c>c:formatCode</c>, which every point repeats.</param>
internal sealed record CategoryData(
    IReadOnlyList<string>? Labels,
    IReadOnlyList<double>? Numbers = null,
    string? FormatCode = null)
{
    /// <summary>How many categories the cache states.</summary>
    internal int Count => Labels?.Count ?? Numbers?.Count ?? 0;
}

/// <summary>One series of a cross-family render fixture, and the grid column its cache quotes.</summary>
/// <param name="Name">The cached series name.</param>
/// <param name="Values">The cached values, <see langword="null"/> entries being sparse gaps.</param>
/// <param name="FormatCode">
/// The value cache's <c>c:formatCode</c>, or <see langword="null"/> for a cache that states none —
/// FS-05 §5's "else General" arm needs a cache with no format code at all.
/// </param>
/// <param name="PointFormatCodes">
/// Whether every <c>c:pt</c> repeats <paramref name="FormatCode"/> as its own <c>@formatCode</c>.
/// §5 reads "the first cached point that has one" and the renderer reads the cache-level code first;
/// a cache whose points carry the same code as the cache is the one both readings agree on.
/// </param>
internal sealed record SeriesData(
    string Name,
    IReadOnlyList<double?> Values,
    string? FormatCode = "General",
    bool PointFormatCodes = false);

/// <summary>One <c>c:catAx</c>, its children in <c>CT_CatAx</c>'s sequence.</summary>
/// <param name="Id">Its <c>c:axId</c>.</param>
/// <param name="CrossId">The <c>c:crossAx</c> it names.</param>
/// <param name="Position">The <c>c:axPos/@val</c> token.</param>
/// <param name="Deleted">Its <c>c:delete/@val</c>.</param>
/// <param name="Title">A composed <c>c:title</c>, or the empty string.</param>
/// <param name="NumFmt">A composed <c>c:numFmt</c>, or the empty string.</param>
/// <param name="TxPr">A composed <c>c:txPr</c>, or the empty string.</param>
/// <param name="Crosses">The <c>c:crosses/@val</c> token, or <see langword="null"/> for none.</param>
/// <param name="TickLabelSkip">An explicit <c>c:tickLblSkip</c>, or <see langword="null"/>.</param>
/// <param name="TickMarkSkip">An explicit <c>c:tickMarkSkip</c>, or <see langword="null"/>.</param>
internal sealed record CategoryAxisMarkup(
    string Id = ChartFixtures.CategoryAxisId,
    string CrossId = ChartFixtures.ValueAxisId,
    string Position = "b",
    bool Deleted = false,
    string Title = "",
    string NumFmt = "",
    string TxPr = "",
    string? Crosses = "autoZero",
    int? TickLabelSkip = null,
    int? TickMarkSkip = null);

/// <summary>One <c>c:valAx</c>, its children in <c>CT_ValAx</c>'s sequence.</summary>
/// <param name="Id">Its <c>c:axId</c>.</param>
/// <param name="CrossId">The <c>c:crossAx</c> it names.</param>
/// <param name="Position">The <c>c:axPos/@val</c> token.</param>
/// <param name="Scaling">The inside of <c>c:scaling</c>, in <c>CT_Scaling</c>'s own order.</param>
/// <param name="Deleted">Its <c>c:delete/@val</c>.</param>
/// <param name="Gridlines">Whether to write <c>c:majorGridlines</c>.</param>
/// <param name="Title">A composed <c>c:title</c>, or the empty string.</param>
/// <param name="NumFmt">A composed <c>c:numFmt</c>, or the empty string.</param>
/// <param name="TxPr">A composed <c>c:txPr</c>, or the empty string.</param>
/// <param name="Crosses">The <c>c:crosses/@val</c> token.</param>
/// <param name="MajorUnit">An explicit <c>c:majorUnit</c>, or <see langword="null"/>.</param>
internal sealed record ValueAxisMarkup(
    string Id = ChartFixtures.ValueAxisId,
    string CrossId = ChartFixtures.CategoryAxisId,
    string Position = "l",
    string Scaling = """<c:orientation val="minMax"/>""",
    bool Deleted = false,
    bool Gridlines = true,
    string Title = "",
    string NumFmt = "",
    string TxPr = "",
    string Crosses = "autoZero",
    double? MajorUnit = null);

/// <summary>
/// The ChartML the six cross-family render fixtures — RE-1163 phase 4's — are written from, in
/// <c>CT_*</c> sequence order.
/// </summary>
/// <remarks>
/// <para>
/// <b>A second writer beside <see cref="BarSeries"/>, not a widening of it.</b> The phase-2 helpers
/// write exactly what §3.1's four fixtures need — string categories, a <c>General</c> cache, one axis
/// pair with fixed ids — and every one of those is a parameter here: a numeric category cache with a
/// date format (<c>CHT/numfmt-sourcelinked</c>), a value cache with no format code at all, an axis
/// <c>c:txPr</c> and <c>c:tickLblSkip</c>, a second axis pair (<c>CT_ValAx</c>'s <c>c:crosses
/// val="max"</c>), and the three chart-type elements §12 reports and §3 does not draw. Widening the
/// phase-2 signatures would move four committed packages' bytes for no reason those fixtures have.
/// </para>
/// <para>
/// <b>Sequence order is load-bearing for the same reason it is there</b>: desktop Excel refuses a
/// whole workbook over one out-of-order child (<see cref="BarSeries"/>' remarks), and FS-05's
/// forward-only readers would not notice. Every writer below emits its element's children in the
/// order its complex type declares them.
/// </para>
/// <para>
/// <b>Each series quotes its own sheet.</b> The <c>c:f</c> beside a cache names the sheet and column
/// the generator writes the same numbers into, so the package is one a person can open and check.
/// FS-05 §2 never evaluates it.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>The <c>c:axId</c> of a secondary pair's category axis — §5.1's deleted one.</summary>
    internal const string SecondaryCategoryAxisId = "333333333";

    /// <summary>The <c>c:axId</c> of a secondary pair's value axis — §5.1's <c>crosses="max"</c> one.</summary>
    internal const string SecondaryValueAxisId = "444444444";

    /// <summary>The namespace of a <c>chartEx</c> part's root, as FS-05 §1 states it (RE-1240).</summary>
    internal const string ChartExNamespace = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    /// <summary>One <c>c:chartSpace</c>, <c>CT_ChartSpace</c> and <c>CT_Chart</c> in order.</summary>
    /// <param name="title">A <c>c:title</c> + <c>c:autoTitleDeleted</c> pair, or a lone one of either.</param>
    /// <param name="plotArea">The plot area's chart-type children followed by its axes.</param>
    /// <param name="legend">A <c>c:legend</c>, or the empty string.</param>
    /// <param name="beforePlotArea">
    /// What <c>CT_Chart</c> puts between <c>c:autoTitleDeleted</c> and <c>c:plotArea</c> —
    /// <c>c:view3D</c>, <c>c:floor</c> and the two walls of a 3-D plot — or the empty string.
    /// </param>
    /// <returns>The part body, prologue excluded.</returns>
    internal static string CrossChartSpace(
        string title,
        string plotArea,
        string legend = "",
        string beforePlotArea = "") =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:chartSpace xmlns:c="{ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><c:chart>{title}{beforePlotArea}<c:plotArea><c:layout/>{plotArea}</c:plotArea>{legend}<c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart></c:chartSpace>""");

    /// <summary>
    /// A <c>c:title</c> whose rich text is several runs, each carrying its own <c>a:rPr</c>, followed
    /// by <c>c:autoTitleDeleted val="0"/</c>.
    /// </summary>
    /// <param name="runs">Each run's text and the inside of its <c>a:rPr</c> start tag and body.</param>
    /// <returns>The markup.</returns>
    internal static string RichTitle(IReadOnlyList<(string Text, string RunProperties)> runs)
    {
        var xml = new StringBuilder();
        xml.Append("<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p>");
        foreach ((string text, string runProperties) in runs)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<a:r>{runProperties}<a:t>{Escape(text)}</a:t></a:r>");
        }

        xml.Append("""</a:p></c:rich></c:tx><c:overlay val="0"/></c:title><c:autoTitleDeleted val="0"/>""");
        return xml.ToString();
    }

    /// <summary>
    /// A <c>c:txPr</c> whose one paragraph's <c>a:defRPr</c> states the given attributes and fill —
    /// the text-properties shape FS-05 §7 reads its overrides from.
    /// </summary>
    /// <param name="defRPrAttributes">The <c>a:defRPr</c> attributes, e.g. <c>sz="1000" b="1"</c>.</param>
    /// <param name="srgb">The text fill's <c>a:srgbClr/@val</c>, or <see langword="null"/>.</param>
    /// <param name="rotation">The <c>a:bodyPr/@rot</c> in 60 000ths of a degree, or <see langword="null"/>.</param>
    /// <returns>The markup.</returns>
    internal static string TextProperties(string defRPrAttributes, string? srgb = null, int? rotation = null)
    {
        string bodyPr = rotation is { } rot
            ? string.Create(CultureInfo.InvariantCulture, $"""<a:bodyPr rot="{rot}" vert="horz"/>""")
            : "<a:bodyPr/>";
        string fill = srgb is null
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"""<a:solidFill><a:srgbClr val="{srgb}"/></a:solidFill>""");
        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:txPr>{bodyPr}<a:lstStyle/><a:p><a:pPr><a:defRPr {defRPrAttributes}>{fill}</a:defRPr></a:pPr><a:endParaRPr lang="en-US"/></a:p></c:txPr>""");
    }

    /// <summary>A <c>c:legend</c>, its children in <c>CT_Legend</c>'s sequence.</summary>
    /// <param name="position">The <c>c:legendPos/@val</c> token.</param>
    /// <param name="overlay">The <c>c:overlay/@val</c>.</param>
    /// <param name="txPr">A composed <c>c:txPr</c>, or the empty string.</param>
    /// <returns>The markup.</returns>
    internal static string CrossLegend(string position, bool overlay = false, string txPr = "") =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:legend><c:legendPos val="{position}"/><c:overlay val="{(overlay ? 1 : 0)}"/>{txPr}</c:legend>""");

    /// <summary>One <c>c:barChart</c>, its children in <c>CT_BarChart</c>'s sequence.</summary>
    /// <param name="direction"><c>col</c> or <c>bar</c>.</param>
    /// <param name="grouping">The <c>c:grouping/@val</c> token.</param>
    /// <param name="series">The <c>c:ser</c> elements, already composed.</param>
    /// <param name="categoryAxisId">The category axis the plot names.</param>
    /// <param name="valueAxisId">The value axis the plot names.</param>
    /// <param name="gapWidth">An explicit <c>c:gapWidth</c>, or <see langword="null"/>.</param>
    /// <param name="overlap">An explicit <c>c:overlap</c>, or <see langword="null"/>.</param>
    /// <returns>The markup.</returns>
    internal static string CrossBarPlot(
        string direction,
        string grouping,
        IReadOnlyList<string> series,
        string categoryAxisId = CategoryAxisId,
        string valueAxisId = ValueAxisId,
        int? gapWidth = 150,
        int? overlap = null)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:barChart><c:barDir val="{direction}"/><c:grouping val="{grouping}"/><c:varyColors val="0"/>""");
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
            $"""<c:axId val="{categoryAxisId}"/><c:axId val="{valueAxisId}"/></c:barChart>""");
        return xml.ToString();
    }

    /// <summary>
    /// One <c>c:doughnutChart</c>, its children in <c>CT_DoughnutChart</c>'s sequence, at the
    /// <c>c:firstSliceAng</c> and <c>c:holeSize</c> Excel writes (<c>CHT/doughnut-ofpie</c>).
    /// </summary>
    /// <param name="series">The <c>c:ser</c> elements, already composed by <see cref="PieFamilySeries"/>.</param>
    /// <returns>The markup.</returns>
    internal static string DoughnutPlot(IReadOnlyList<string> series) =>
        """<c:doughnutChart><c:varyColors val="1"/>"""
        + string.Concat(series)
        + """<c:firstSliceAng val="0"/><c:holeSize val="50"/></c:doughnutChart>""";

    /// <summary>
    /// One <c>c:bar3DChart</c>, its children in <c>CT_Bar3DChart</c>'s sequence — including the third
    /// <c>c:axId</c> of <c>0</c> Excel writes with no <c>c:serAx</c> behind it (<c>CHT/view3d</c>, and
    /// FS-05 §12's axis-count row).
    /// </summary>
    /// <param name="series">The <c>c:ser</c> elements, already composed by <see cref="CrossSeries"/>.</param>
    /// <returns>The markup.</returns>
    internal static string Bar3DPlot(IReadOnlyList<string> series) =>
        """<c:bar3DChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/>"""
        + string.Concat(series)
        + string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:gapWidth val="150"/><c:shape val="box"/><c:axId val="{CategoryAxisId}"/><c:axId val="{ValueAxisId}"/><c:axId val="0"/></c:bar3DChart>""");

    /// <summary>
    /// What <c>CT_Chart</c> carries in front of a 3-D plot area — <c>c:view3D</c>, <c>c:floor</c>
    /// and both walls — as Excel writes them for a default 3-D column (<c>CHT/view3d</c>).
    /// </summary>
    internal const string View3D =
        """<c:view3D><c:rotX val="15"/><c:rotY val="20"/><c:rAngAx val="0"/></c:view3D>"""
        + """<c:floor><c:thickness val="0"/></c:floor><c:sideWall><c:thickness val="0"/></c:sideWall>"""
        + """<c:backWall><c:thickness val="0"/></c:backWall>""";

    /// <summary>One <c>c:ser</c> of a bar-family plot, its children in <c>CT_BarSer</c>'s sequence.</summary>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>.</param>
    /// <param name="sheet">The sheet whose grid the caches quote.</param>
    /// <param name="column">The 0-based grid column holding this series' values.</param>
    /// <param name="data">The series' name and cached values.</param>
    /// <param name="categories">The cached categories every series of the plot shares.</param>
    /// <returns>The markup.</returns>
    internal static string CrossSeries(int index, string sheet, int column, SeriesData data, CategoryData categories) =>
        SeriesBody(index, ColumnRefs(sheet, column, categories.Count), data, categories, barFamily: true);

    /// <summary>
    /// One <c>c:ser</c> of a bar-family plot whose grid runs the other way — a row per series, a
    /// column per category — for a plot with more series than a Letter page has columns.
    /// </summary>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>.</param>
    /// <param name="sheet">The sheet whose grid the caches quote.</param>
    /// <param name="row">The 0-based grid row holding this series' name and values.</param>
    /// <param name="data">The series' name and cached values.</param>
    /// <param name="categories">The cached categories, which the grid's first row holds.</param>
    /// <returns>The markup.</returns>
    internal static string CrossSeriesByRow(int index, string sheet, int row, SeriesData data, CategoryData categories)
    {
        string number = (row + 1).ToString(CultureInfo.InvariantCulture);
        string last = ColumnName(categories.Count + 1);
        var refs = new SeriesRefs(
            $"'{sheet}'!$A${number}",
            $"'{sheet}'!$B$1:${last}$1",
            $"'{sheet}'!$B${number}:${last}${number}");
        return SeriesBody(index, refs, data, categories, barFamily: true);
    }

    /// <summary>One <c>c:ser</c> of a pie-family plot, its children in <c>CT_PieSer</c>'s sequence.</summary>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>.</param>
    /// <param name="sheet">The sheet whose grid the caches quote.</param>
    /// <param name="column">The 0-based grid column holding this series' values.</param>
    /// <param name="data">The series' name and cached values.</param>
    /// <param name="categories">The cached categories.</param>
    /// <returns>The markup.</returns>
    internal static string PieFamilySeries(int index, string sheet, int column, SeriesData data, CategoryData categories) =>
        SeriesBody(index, ColumnRefs(sheet, column, categories.Count), data, categories, barFamily: false);

    /// <summary>One <c>c:catAx</c>.</summary>
    /// <param name="axis">What it states.</param>
    /// <returns>The markup.</returns>
    internal static string CrossCategoryAxis(CategoryAxisMarkup axis)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:catAx><c:axId val="{axis.Id}"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="{(axis.Deleted ? 1 : 0)}"/><c:axPos val="{axis.Position}"/>""");
        xml.Append(axis.Title);
        xml.Append(axis.NumFmt);
        xml.Append("""<c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>""");
        xml.Append(axis.TxPr);
        xml.Append(CultureInfo.InvariantCulture, $"""<c:crossAx val="{axis.CrossId}"/>""");
        if (axis.Crosses is { } crosses)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:crosses val="{crosses}"/>""");
        }

        xml.Append("""<c:auto val="1"/><c:lblAlgn val="ctr"/><c:lblOffset val="100"/>""");
        if (axis.TickLabelSkip is { } labelSkip)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:tickLblSkip val="{labelSkip}"/>""");
        }

        if (axis.TickMarkSkip is { } markSkip)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:tickMarkSkip val="{markSkip}"/>""");
        }

        xml.Append("""<c:noMultiLvlLbl val="0"/></c:catAx>""");
        return xml.ToString();
    }

    /// <summary>One <c>c:valAx</c>.</summary>
    /// <param name="axis">What it states.</param>
    /// <returns>The markup.</returns>
    internal static string CrossValueAxis(ValueAxisMarkup axis)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:valAx><c:axId val="{axis.Id}"/><c:scaling>{axis.Scaling}</c:scaling><c:delete val="{(axis.Deleted ? 1 : 0)}"/><c:axPos val="{axis.Position}"/>""");
        if (axis.Gridlines)
        {
            xml.Append("<c:majorGridlines/>");
        }

        xml.Append(axis.Title);
        xml.Append(axis.NumFmt);
        xml.Append("""<c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>""");
        xml.Append(axis.TxPr);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:crossAx val="{axis.CrossId}"/><c:crosses val="{axis.Crosses}"/><c:crossBetween val="between"/>""");
        if (axis.MajorUnit is { } unit)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:majorUnit val="{Number(unit)}"/>""");
        }

        xml.Append("</c:valAx>");
        return xml.ToString();
    }

    /// <summary>A <c>c:numFmt</c>.</summary>
    /// <param name="formatCode">Its <c>@formatCode</c>.</param>
    /// <param name="sourceLinked">Its <c>@sourceLinked</c>.</param>
    /// <returns>The markup.</returns>
    internal static string NumFmt(string formatCode, bool sourceLinked) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:numFmt formatCode="{Escape(formatCode)}" sourceLinked="{(sourceLinked ? 1 : 0)}"/>""");

    /// <summary>
    /// The grid a cross-family series cache quotes: a header row of series names, then one row per
    /// category — numeric categories written as the serials the cache holds.
    /// </summary>
    /// <param name="header">The first column's header.</param>
    /// <param name="categories">The categories, one per row.</param>
    /// <param name="series">The series, one per column after the first.</param>
    /// <returns>The rows.</returns>
    internal static IReadOnlyList<IReadOnlyList<RenderCell>> CrossGrid(
        string header,
        CategoryData categories,
        IReadOnlyList<SeriesData> series)
    {
        var rows = new List<IReadOnlyList<RenderCell>>(categories.Count + 1);

        var top = new List<RenderCell> { RenderCell.Label(header) };
        foreach (SeriesData one in series)
        {
            top.Add(RenderCell.Label(one.Name));
        }

        rows.Add(top);

        for (int category = 0; category < categories.Count; category++)
        {
            var row = new List<RenderCell>
            {
                categories.Labels is { } labels
                    ? RenderCell.Label(labels[category])
                    : RenderCell.Value(categories.Numbers![category], categories.FormatCode),
            };

            foreach (SeriesData one in series)
            {
                row.Add(category < one.Values.Count && one.Values[category] is { } value
                    ? RenderCell.Value(value, one.FormatCode)
                    : RenderCell.Blank);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// The grid <see cref="CrossSeriesByRow"/> quotes: a header row of categories, then one row per
    /// series — its name, then its values.
    /// </summary>
    /// <param name="header">The first cell's text.</param>
    /// <param name="categories">The string categories, one per column after the first.</param>
    /// <param name="series">The series, one per row after the first.</param>
    /// <returns>The rows.</returns>
    internal static IReadOnlyList<IReadOnlyList<RenderCell>> CrossGridByRow(
        string header,
        IReadOnlyList<string> categories,
        IReadOnlyList<SeriesData> series)
    {
        var rows = new List<IReadOnlyList<RenderCell>>(series.Count + 1);

        var top = new List<RenderCell> { RenderCell.Label(header) };
        foreach (string category in categories)
        {
            top.Add(RenderCell.Label(category));
        }

        rows.Add(top);

        foreach (SeriesData one in series)
        {
            var row = new List<RenderCell> { RenderCell.Label(one.Name) };
            foreach (double? value in one.Values)
            {
                row.Add(value is { } number ? RenderCell.Value(number) : RenderCell.Blank);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>The three <c>c:f</c> references of a series whose grid has a column per series.</summary>
    private static SeriesRefs ColumnRefs(string sheet, int column, int categoryCount)
    {
        string letter = ColumnName(column + 1);
        string last = (categoryCount + 1).ToString(CultureInfo.InvariantCulture);
        return new SeriesRefs(
            $"'{sheet}'!${letter}$1",
            $"'{sheet}'!$A$2:$A${last}",
            $"'{sheet}'!${letter}$2:${letter}${last}");
    }

    private static string SeriesBody(
        int index,
        SeriesRefs refs,
        SeriesData data,
        CategoryData categories,
        bool barFamily)
    {
        var xml = new StringBuilder();

        xml.Append(CultureInfo.InvariantCulture, $"""<c:ser><c:idx val="{index}"/><c:order val="{index}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:tx><c:strRef><c:f>{refs.Name}</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>{Escape(data.Name)}</c:v></c:pt></c:strCache></c:strRef></c:tx>""");

        if (barFamily)
        {
            xml.Append("""<c:invertIfNegative val="0"/>""");
        }

        if (categories.Labels is { } labels)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:cat><c:strRef><c:f>{refs.Categories}</c:f><c:strCache><c:ptCount val="{labels.Count}"/>""");
            for (int at = 0; at < labels.Count; at++)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c:pt idx="{at}"><c:v>{Escape(labels[at])}</c:v></c:pt>""");
            }

            xml.Append("</c:strCache></c:strRef></c:cat>");
        }
        else if (categories.Numbers is { } numbers)
        {
            string code = categories.FormatCode ?? "General";
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c:cat><c:numRef><c:f>{refs.Categories}</c:f><c:numCache><c:formatCode>{Escape(code)}</c:formatCode><c:ptCount val="{numbers.Count}"/>""");
            for (int at = 0; at < numbers.Count; at++)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c:pt idx="{at}" formatCode="{Escape(code)}"><c:v>{Number(numbers[at])}</c:v></c:pt>""");
            }

            xml.Append("</c:numCache></c:numRef></c:cat>");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:val><c:numRef><c:f>{refs.Values}</c:f><c:numCache>""");
        if (data.FormatCode is { } formatCode)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<c:formatCode>{Escape(formatCode)}</c:formatCode>");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<c:ptCount val="{data.Values.Count}"/>""");
        for (int at = 0; at < data.Values.Count; at++)
        {
            if (data.Values[at] is not { } value)
            {
                continue;
            }

            string pointCode = data.PointFormatCodes && data.FormatCode is { } own
                ? " formatCode=\"" + Escape(own) + "\""
                : string.Empty;
            xml.Append(CultureInfo.InvariantCulture, $"""<c:pt idx="{at}"{pointCode}><c:v>{Number(value)}</c:v></c:pt>""");
        }

        xml.Append("</c:numCache></c:numRef></c:val></c:ser>");
        return xml.ToString();
    }

    /// <summary>Text and attribute content, escaped for XML.</summary>
    private static string Escape(string text) => SecurityElement.Escape(text) ?? string.Empty;

    /// <summary>The three <c>c:f</c> references one series' caches quote.</summary>
    /// <param name="Name">The series name's cell.</param>
    /// <param name="Categories">The categories' range.</param>
    /// <param name="Values">The values' range.</param>
    private readonly record struct SeriesRefs(string Name, string Categories, string Values);
}
