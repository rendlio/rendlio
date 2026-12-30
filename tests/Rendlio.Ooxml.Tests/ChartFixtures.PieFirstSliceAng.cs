using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/pie-firstsliceang</c> — FS-05 §3.3's pie over the §4 pipeline, three charts on three
/// sheets: a rotated pie with point colours and an exploded point, a pie whose values are a
/// negative, a zero, an error and two positives beside a second series, and a pie of one value.
/// </summary>
/// <remarks>
/// <b>What each chart is for</b> is the fixture README's business; what is here is the markup,
/// written in <c>CT_PieChart</c>, <c>CT_PieSer</c> and <c>CT_DPt</c> sequence order because desktop
/// Excel refuses a whole workbook over one out-of-order child. No series carries a fill of its own,
/// so §7's per-point cycle is what colours every slice the two <c>c:dPt</c> fills do not.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §3.3: sweeps, start angle, point colours, the M1S explosion arm, the full circle.</summary>
    internal const string PieFirstSliceAng = "CHT/pie-firstsliceang";

    // ------------------------------------------------------------- chart A ---

    /// <summary>Chart A's categories, in point order.</summary>
    internal static IReadOnlyList<string> PieAngleCategories => ["North", "East", "South", "West"];

    /// <summary>Chart A's cached values: 40, 20, 25, 15 of 100 — sweeps of 144°, 72°, 90° and 54°.</summary>
    internal static IReadOnlyList<double> PieAngleValues => [40.0, 20.0, 25.0, 15.0];

    /// <summary>Chart A's <c>c:firstSliceAng</c>, in degrees.</summary>
    internal const int PieAngleFirstSlice = 90;

    /// <summary>Chart A's title.</summary>
    internal const string PieAngleTitle = "Share by region";

    /// <summary>The <c>a:srgbClr</c> chart A's <c>c:dPt</c> gives point 1 (East).</summary>
    internal const string PieAngleOverrideEast = "7030A0";

    /// <summary>The <c>a:srgbClr</c> chart A's <c>c:dPt</c> gives point 3 (West).</summary>
    internal const string PieAngleOverrideWest = "00B050";

    /// <summary>The point chart A's third <c>c:dPt</c> explodes — South — and by how much.</summary>
    internal const int PieAngleExplodedPoint = 2;

    /// <summary>Chart A's per-point <c>c:explosion</c>, as a percentage of the radius.</summary>
    internal const int PieAngleExplosion = 25;

    // ------------------------------------------------------------- chart B ---

    /// <summary>Chart B's categories, in point order.</summary>
    internal static IReadOnlyList<string> PieSignCategories => ["Alpha", "Beta", "Gamma", "Delta", "Epsilon"];

    /// <summary>
    /// Chart B's first series as its cache writes it: a positive, a <b>negative</b>, a <b>zero</b>,
    /// an <b>error</b> and a positive — <c>c:v</c> text, verbatim.
    /// </summary>
    internal static IReadOnlyList<string> PieSignCachedValues => ["30", "-20", "0", "#N/A", "50"];

    /// <summary>Chart B's second series — §3.3's "extra series → W4006, skipped".</summary>
    internal static IReadOnlyList<string> PieSignBudgetValues => ["10", "10", "10", "10", "10"];

    /// <summary>Chart B's two series names, in document order.</summary>
    internal static IReadOnlyList<string> PieSignSeriesNames => ["net", "budget"];

    // ------------------------------------------------------------- chart C ---

    /// <summary>Chart C's one value — a pie that is one 360° slice.</summary>
    internal const double PieWholeValue = 42.0;

    /// <summary>The three sheets, one chart each.</summary>
    private static IReadOnlyList<RenderSheet> PieFirstSliceAngSheets =>
    [
        new(
            "Angles",
            PieGrid(
                "region",
                ["share"],
                PieAngleCategories,
                [[.. PieAngleValues.Select(static value => RenderCell.Value(value))]]),
            [new("xl/charts/chart1.xml", PieAngleChart(), "Angles 1")]),
        new(
            "Signs",
            PieGrid(
                "item",
                PieSignSeriesNames,
                PieSignCategories,
                [[.. PieSignCachedValues.Select(CachedCell)], [.. PieSignBudgetValues.Select(CachedCell)]]),
            [new("xl/charts/chart2.xml", PieSignChart(), "Signs 1")]),
        new(
            "Whole",
            PieGrid("item", ["value"], ["Only"], [[RenderCell.Value(PieWholeValue)]]),
            [new("xl/charts/chart3.xml", PieWholeChart(), "Whole 1")]),
    ];

    /// <summary>
    /// Chart A: <c>c:firstSliceAng</c> 90, two <c>c:dPt</c> colour overrides, one per-point
    /// <c>c:explosion</c>, a title and a legend at <c>r</c>.
    /// </summary>
    private static string PieAngleChart()
    {
        string points =
            DataPoint(1, explosion: null, SolidFill(PieAngleOverrideEast))
            + DataPoint(PieAngleExplodedPoint, PieAngleExplosion, spPr: null)
            + DataPoint(3, explosion: null, SolidFill(PieAngleOverrideWest));

        return BarChartSpace(
            Title(PieAngleTitle),
            PiePlot(
                [
                    PieSeries(
                        0,
                        "share",
                        points,
                        PieAngleCategories,
                        [.. PieAngleValues.Select(static value => (string?)Number(value))]),
                ],
                PieAngleFirstSlice),
            axes: string.Empty,
            Legend("r"));
    }

    /// <summary>
    /// Chart B: a negative, a zero and an error among positives, a second series, no title, a
    /// legend at <c>b</c>, and no <c>c:firstSliceAng</c> — §3.3's default 0.
    /// </summary>
    private static string PieSignChart() => BarChartSpace(
        NoTitle,
        PiePlot(
            [
                PieSeries(0, PieSignSeriesNames[0], points: string.Empty, PieSignCategories, PieSignCachedValues),
                PieSeries(1, PieSignSeriesNames[1], points: string.Empty, PieSignCategories, PieSignBudgetValues),
            ],
            firstSliceAng: null),
        axes: string.Empty,
        Legend("b"));

    /// <summary>Chart C: one value, an explicit <c>c:firstSliceAng</c> of 0, no title, no legend.</summary>
    private static string PieWholeChart() => BarChartSpace(
        NoTitle,
        PiePlot(
            [PieSeries(0, "value", points: string.Empty, ["Only"], [Number(PieWholeValue)])],
            firstSliceAng: 0),
        axes: string.Empty);

    /// <summary>One <c>c:pieChart</c>, its children in <c>CT_PieChart</c>'s sequence.</summary>
    /// <param name="series">The <c>c:ser</c> elements, already composed.</param>
    /// <param name="firstSliceAng">An explicit <c>c:firstSliceAng</c>, or <see langword="null"/> for none.</param>
    /// <returns>The markup.</returns>
    private static string PiePlot(IReadOnlyList<string> series, int? firstSliceAng)
    {
        var xml = new StringBuilder();
        xml.Append("""<c:pieChart><c:varyColors val="1"/>""");

        foreach (string one in series)
        {
            xml.Append(one);
        }

        if (firstSliceAng is { } angle)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:firstSliceAng val="{angle}"/>""");
        }

        xml.Append("</c:pieChart>");
        return xml.ToString();
    }

    /// <summary>One <c>c:ser</c> of a pie, its children in <c>CT_PieSer</c>'s sequence.</summary>
    /// <param name="index">The series' <c>c:idx</c> and <c>c:order</c>.</param>
    /// <param name="name">Its cached name.</param>
    /// <param name="points">Its <c>c:dPt</c> elements, already composed, or the empty string.</param>
    /// <param name="categories">The cached category labels.</param>
    /// <param name="values">
    /// Each point's cached <c>c:v</c> text verbatim — a number, or an error such as <c>#N/A</c>,
    /// which is what a cache quoting an error cell holds — or <see langword="null"/> for a point the
    /// cache leaves out.
    /// </param>
    /// <returns>The markup.</returns>
    private static string PieSeries(
        int index,
        string name,
        string points,
        IReadOnlyList<string> categories,
        IReadOnlyList<string?> values)
    {
        string column = ColumnLetter(index + 1);
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:ser><c:idx val="{index}"/><c:order val="{index}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:tx><c:strRef><c:f>Data!${column}$1</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>{name}</c:v></c:pt></c:strCache></c:strRef></c:tx>""");
        xml.Append(points);

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:cat><c:strRef><c:f>Data!$A$2:$A${categories.Count + 1}</c:f><c:strCache><c:ptCount val="{categories.Count}"/>""");
        for (int at = 0; at < categories.Count; at++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:pt idx="{at}"><c:v>{categories[at]}</c:v></c:pt>""");
        }

        xml.Append("</c:strCache></c:strRef></c:cat>");

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:val><c:numRef><c:f>Data!${column}$2:${column}${values.Count + 1}</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="{values.Count}"/>""");
        for (int at = 0; at < values.Count; at++)
        {
            if (values[at] is { } value)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c:pt idx="{at}"><c:v>{value}</c:v></c:pt>""");
            }
        }

        xml.Append("</c:numCache></c:numRef></c:val></c:ser>");
        return xml.ToString();
    }

    /// <summary>One <c>c:dPt</c>, its children in <c>CT_DPt</c>'s sequence.</summary>
    /// <param name="index">The point it overrides — its <c>c:idx</c>.</param>
    /// <param name="explosion">A <c>c:explosion</c> percentage, or <see langword="null"/> for none.</param>
    /// <param name="spPr">A <c>c:spPr</c>, or <see langword="null"/> for none.</param>
    /// <returns>The markup.</returns>
    private static string DataPoint(int index, int? explosion, string? spPr)
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<c:dPt><c:idx val="{index}"/><c:bubble3D val="0"/>""");

        if (explosion is { } percent)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<c:explosion val="{percent}"/>""");
        }

        xml.Append(spPr);
        xml.Append("</c:dPt>");
        return xml.ToString();
    }

    /// <summary>A <c>c:spPr</c> holding one <c>a:solidFill</c> of an explicit sRGB colour.</summary>
    private static string SolidFill(string rgb) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:spPr><a:solidFill><a:srgbClr val="{rgb}"/></a:solidFill></c:spPr>""");

    /// <summary>
    /// A pie fixture's grid: a header row, then one row per category with one cell per series.
    /// </summary>
    private static List<IReadOnlyList<RenderCell>> PieGrid(
        string header,
        IReadOnlyList<string> names,
        IReadOnlyList<string> categories,
        IReadOnlyList<IReadOnlyList<RenderCell>> series)
    {
        var rows = new List<IReadOnlyList<RenderCell>>(categories.Count + 1);

        var top = new List<RenderCell> { RenderCell.Label(header) };
        foreach (string name in names)
        {
            top.Add(RenderCell.Label(name));
        }

        rows.Add(top);

        for (int category = 0; category < categories.Count; category++)
        {
            var row = new List<RenderCell> { RenderCell.Label(categories[category]) };
            foreach (IReadOnlyList<RenderCell> one in series)
            {
                row.Add(one[category]);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>The grid cell a cached <c>c:v</c> quotes: an error stays an error, a number a number.</summary>
    private static RenderCell CachedCell(string cached) =>
        cached.StartsWith('#')
            ? RenderCell.ErrorValue(cached)
            : RenderCell.Value(double.Parse(cached, CultureInfo.InvariantCulture));

    /// <summary>The A1 letter of a 1-based column, for the one or two columns a pie series uses.</summary>
    private static string ColumnLetter(int index1) =>
        ((char)('A' + index1)).ToString(CultureInfo.InvariantCulture);
}
