using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>One chart of <c>CHT/legend-positions</c>: its title and its <c>c:legend</c>.</summary>
/// <param name="Title">The chart's title, which names the case.</param>
/// <param name="Position">The <c>c:legendPos/@val</c> token.</param>
/// <param name="Overlay">The <c>c:overlay/@val</c>.</param>
internal sealed record LegendCase(string Title, string Position, bool Overlay = false);

/// <summary>
/// <c>CHT/legend-positions</c> — FS-05 §4 step 3's reserve and §9's two layouts at every
/// <c>c:legendPos</c>, <c>c:overlay val="1"</c>, names too wide for the reserve, and more entries
/// than the reserve holds (W4012).
/// </summary>
/// <remarks>
/// <para>
/// <b>Six of the eight charts plot one data set</b> — three series over four categories, names short
/// enough that no entry wraps — so between them only the legend moves. The other two are the
/// overflow arms, each the smallest change that reaches one: the same data under names too wide for
/// §4 step 3's 0.30 cap, and sixteen series in one column that holds twelve.
/// </para>
/// <para>
/// <b>The sixteen-series grid runs the other way</b>, a row per series, because seventeen columns
/// would carry the grid onto a second page across and the chart would no longer be the page's
/// only subject. <see cref="CrossSeriesByRow"/> quotes it.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §4 step 3 and §9.</summary>
    internal const string LegendPositions = "CHT/legend-positions";

    /// <summary>The categories every chart of this fixture plots.</summary>
    internal static IReadOnlyList<string> LegendCategories => ["North", "South", "East", "West"];

    /// <summary>The three series the six position charts plot, in document order.</summary>
    internal static IReadOnlyList<SeriesData> LegendSeries =>
    [
        new("Alpha", [30.0, 45.0, 25.0, 50.0]),
        new("Beta", [40.0, 20.0, 35.0, 30.0]),
        new("Gamma", [15.0, 30.0, 45.0, 40.0]),
    ];

    /// <summary>The same three series' values under names too wide for the reserve.</summary>
    internal static IReadOnlyList<SeriesData> LongNameSeries =>
    [
        new("Northern region, all channels", [30.0, 45.0, 25.0, 50.0]),
        new("Southern region, retail only", [40.0, 20.0, 35.0, 30.0]),
        new("Eastern region, online and retail", [15.0, 30.0, 45.0, 40.0]),
    ];

    /// <summary>
    /// Sixteen series, <c>10 + 3·s + 5·c</c> for series <c>s</c> in category <c>c</c> — more entries
    /// than one legend column of this frame holds.
    /// </summary>
    internal static IReadOnlyList<SeriesData> OverflowSeries =>
    [
        .. Enumerable.Range(0, 16).Select(static s => new SeriesData(
            "Store number " + (s + 1).ToString("00", CultureInfo.InvariantCulture),
            [.. Enumerable.Range(0, 4).Select(c => (double?)(10 + (3 * s) + (5 * c)))])),
    ];

    /// <summary>The six position cases, two to a sheet, in workbook order.</summary>
    internal static IReadOnlyList<(string Sheet, LegendCase First, LegendCase Second)> LegendPositionSheets =>
    [
        ("Sides", new("legend r", "r"), new("legend l", "l")),
        ("Rows", new("legend t", "t"), new("legend b", "b")),
        ("Corner", new("legend tr", "tr"), new("legend r, overlay", "r", Overlay: true)),
    ];

    /// <summary>Five sheets: the three pairs above, then the two overflow arms on one sheet each.</summary>
    private static IReadOnlyList<RenderSheet> LegendPositionsSheets
    {
        get
        {
            var categories = new CategoryData(LegendCategories);
            var sheets = new List<RenderSheet>();
            int part = 0;

            foreach ((string sheet, LegendCase first, LegendCase second) in LegendPositionSheets)
            {
                sheets.Add(new RenderSheet(
                    sheet,
                    CrossGrid("region", categories, LegendSeries),
                    [
                        new(PartName(++part), LegendChart(sheet, first, LegendSeries, categories), sheet + " 1"),
                        new(PartName(++part), LegendChart(sheet, second, LegendSeries, categories), sheet + " 2"),
                    ]));
            }

            sheets.Add(new RenderSheet(
                "Long",
                CrossGrid("region", categories, LongNameSeries),
                [new(PartName(++part), LegendChart("Long", new("long names", "r"), LongNameSeries, categories), "Long 1")]));

            sheets.Add(new RenderSheet(
                "Overflow",
                CrossGridByRow("store", LegendCategories, OverflowSeries),
                [new(PartName(++part), OverflowChart(categories), "Overflow 1")]));

            return sheets;
        }
    }

    private static string LegendChart(
        string sheet,
        LegendCase one,
        IReadOnlyList<SeriesData> series,
        CategoryData categories)
    {
        var composed = new List<string>(series.Count);
        for (int at = 0; at < series.Count; at++)
        {
            composed.Add(CrossSeries(at, sheet, at + 1, series[at], categories));
        }

        return CrossChartSpace(
            Title(one.Title),
            CrossBarPlot("col", "clustered", composed)
                + CrossCategoryAxis(new CategoryAxisMarkup())
                + CrossValueAxis(new ValueAxisMarkup()),
            CrossLegend(one.Position, one.Overlay));
    }

    private static string OverflowChart(CategoryData categories)
    {
        IReadOnlyList<SeriesData> series = OverflowSeries;
        var composed = new List<string>(series.Count);
        for (int at = 0; at < series.Count; at++)
        {
            composed.Add(CrossSeriesByRow(at, "Overflow", at + 1, series[at], categories));
        }

        return CrossChartSpace(
            Title("sixteen entries"),
            CrossBarPlot("col", "clustered", composed)
                + CrossCategoryAxis(new CategoryAxisMarkup())
                + CrossValueAxis(new ValueAxisMarkup()),
            CrossLegend("r"));
    }
}
