namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/area-basic</c> — FS-05 §3.4's area family: two series with a gap and negatives on one
/// sheet, and an area plot beside a line plot on shared axes on the other.
/// </summary>
/// <remarks>
/// <b>What each part of it is for</b> is the fixture README's business; what is here is the markup.
/// Two things worth saying twice: the series carry <b>no</b> <c>c:spPr</c>, so §7's accent cycle
/// colours them and the golden pins it; and the combo's line values lie inside the area's own
/// range, so the value axis §5 computes is the same whether the line plot is drawn or not.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>The first sheet's categories.</summary>
    internal static IReadOnlyList<string> AreaCategories => ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul"];

    /// <summary>The first sheet's two series names, in document order.</summary>
    internal static IReadOnlyList<string> AreaSeriesNames => ["Plan", "Actual"];

    /// <summary>
    /// The first sheet's two series' cached values, in document order; <see langword="null"/> is a
    /// point the cache does not state — a blank.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<double?>> AreaValues =>
    [
        [30.0, 45.0, 20.0, 35.0, 50.0, 40.0, 25.0],
        [-15.0, 25.0, null, 40.0, -10.0, null, 20.0],
    ];

    /// <summary>The first chart's title.</summary>
    internal const string AreaTitle = "Plan and actual";

    /// <summary>The second sheet's categories.</summary>
    internal static IReadOnlyList<string> AreaComboCategories => ["W1", "W2", "W3", "W4", "W5"];

    /// <summary>The second sheet's series names: the area's, then the line's.</summary>
    internal static IReadOnlyList<string> AreaComboSeriesNames => ["Capacity", "Demand"];

    /// <summary>The second sheet's cached values: the area series, then the line series.</summary>
    internal static IReadOnlyList<IReadOnlyList<double?>> AreaComboValues =>
    [
        [24.0, 30.0, 36.0, 30.0, 33.0],
        [18.0, 27.0, 34.0, 26.0, 31.0],
    ];

    /// <summary>The second chart's title.</summary>
    internal const string AreaComboTitle = "Capacity and demand";

    /// <summary>The first sheet.</summary>
    internal const string AreaSheet = "Regions";

    /// <summary>The second sheet.</summary>
    internal const string AreaComboSheet = "Combo";

    /// <summary>The two sheets, one chart each.</summary>
    private static IReadOnlyList<RenderSheet> AreaBasicSheets =>
    [
        new(
            AreaSheet,
            Grid(AreaCategories, AreaSeriesNames, AreaValues, "month"),
            [new("xl/charts/chart1.xml", AreaBasicChart(), "Regions 1")]),
        new(
            AreaComboSheet,
            Grid(AreaComboCategories, AreaComboSeriesNames, AreaComboValues, "week"),
            [new("xl/charts/chart2.xml", AreaComboChart(), "Combo 1")]),
    ];

    /// <summary>
    /// The area chart: Plan, one unbroken run of positive values, then Actual — two runs either
    /// side of its March gap, crossing zero in both, and a lone July point after the June gap.
    /// </summary>
    private static string AreaBasicChart() => BarChartSpace(
        Title(AreaTitle),
        AreaPlot(
        [
            AreaSeries(AreaSheet, 0, AreaSeriesNames[0], AreaCategories, AreaValues[0]),
            AreaSeries(AreaSheet, 1, AreaSeriesNames[1], AreaCategories, AreaValues[1]),
        ]),
        RenderCategoryAxis("b") + RenderValueAxis("l", gridlines: true),
        Legend("r"));

    /// <summary>
    /// The combo: an area plot and a line plot on one <c>c:catAx</c>/<c>c:valAx</c> pair, the area
    /// first in document order so the line is drawn over it. No legend, so the plot rectangle does
    /// not depend on how many of the two plots draw an entry.
    /// </summary>
    private static string AreaComboChart() => BarChartSpace(
        Title(AreaComboTitle),
        AreaPlot([AreaSeries(AreaComboSheet, 0, AreaComboSeriesNames[0], AreaComboCategories, AreaComboValues[0])])
            + ComboLinePlot(
                [ComboLineSeries(AreaComboSheet, 1, AreaComboSeriesNames[1], AreaComboCategories, AreaComboValues[1])]),
        RenderCategoryAxis("b") + RenderValueAxis("l", gridlines: true));
}
