namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/bar-clustered-negative</c> — FS-05 §3.1's transposed half: <c>barDir=bar</c>, values on
/// both sides of zero, a <c>maxMin</c> value axis and §9's row legend.
/// </summary>
/// <remarks>
/// <b>No <c>c:gapWidth</c> and no <c>c:overlap</c>.</b> The column fixture states both, so between
/// the two every arm of §3.1 step 1 is exercised: this one is what pins the defaults 150 and 0 that
/// FS-05 <b>Open 1</b> is about, and a change to either constant moves this fixture's golden and not
/// the other's.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>The categories, in document order — §3's "first category at the BOTTOM".</summary>
    internal static IReadOnlyList<string> BarClusteredCategories => ["Q1", "Q2", "Q3", "Q4"];

    /// <summary>The two series' names, in document order.</summary>
    internal static IReadOnlyList<string> BarClusteredSeriesNames => ["Plan", "Actual"];

    /// <summary>The two series' cached values, in document order.</summary>
    internal static IReadOnlyList<IReadOnlyList<double?>> BarClusteredValues =>
    [
        [-400.0, 250.0, 600.0, -120.0],
        [300.0, -150.0, 520.0, -380.0],
    ];

    /// <summary>This fixture's chart title.</summary>
    internal const string BarClusteredTitle = "Quarterly variance";

    /// <summary>
    /// This fixture's category-axis title. On a <c>barDir=bar</c> chart the category axis is the
    /// vertical one, so it is this title that is drawn turned, as §10's outline, with W4022 — the
    /// transposition of the column fixture, where the value-axis title does.
    /// </summary>
    internal const string BarClusteredCategoryAxisTitle = "quarter";

    /// <summary>The one sheet, its grid and its one chart.</summary>
    private static IReadOnlyList<RenderSheet> BarClusteredNegativeSheets =>
    [
        new(
            "Variance",
            Grid(BarClusteredCategories, BarClusteredSeriesNames, BarClusteredValues),
            [new("xl/charts/chart1.xml", BarClusteredNegativeChart(), "Variance 1")]),
    ];

    private static string BarClusteredNegativeChart()
    {
        var series = new List<string>(BarClusteredValues.Count);
        for (int at = 0; at < BarClusteredValues.Count; at++)
        {
            series.Add(BarSeries(
                at,
                BarClusteredSeriesNames[at],
                BarClusteredCategories,
                BarClusteredValues[at]));
        }

        return BarChartSpace(
            Title(BarClusteredTitle),
            BarPlot("bar", series),
            RenderCategoryAxis("l", AxisTitle(BarClusteredCategoryAxisTitle))
                + RenderValueAxis("b", MaxMin),
            Legend("b"));
    }

    /// <summary>
    /// <c>CT_Scaling</c>'s <c>c:orientation val="maxMin"</c>, which §3's preamble says mirrors the
    /// value-to-position mapping.
    /// </summary>
    internal const string MaxMin = """<c:orientation val="maxMin"/>""";
}
