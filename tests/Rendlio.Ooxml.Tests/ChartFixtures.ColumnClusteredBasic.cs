namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/column-clustered-basic</c> — FS-05 §3.1 steps 1–4 with an explicit <c>gapWidth</c> and
/// <c>overlap</c>, over three series and four categories.
/// </summary>
/// <remarks>
/// <b>What each part of it is for</b> is the fixture README's business; what is here is the markup.
/// The one thing worth saying twice: the series carry <b>no</b> <c>c:spPr</c>, so §7's accent cycle
/// is what colours them and the golden is what pins the cycle.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>The categories every series of this fixture shares.</summary>
    internal static IReadOnlyList<string> ColumnClusteredCategories => ["North", "South", "East", "West"];

    /// <summary>The three series' cached values, in document order.</summary>
    internal static IReadOnlyList<IReadOnlyList<double?>> ColumnClusteredValues =>
    [
        [1200.0, 980.0, 1540.0, 720.0],
        [1500.0, 1100.0, 1320.0, 860.0],
        [900.0, 1250.0, 1600.0, 1040.0],
    ];

    /// <summary>The three series' names, in document order.</summary>
    internal static IReadOnlyList<string> ColumnClusteredSeriesNames => ["2024", "2025", "2026"];

    /// <summary>§3.1's explicit <c>gapWidth</c> for this fixture, as a percentage.</summary>
    internal const int ColumnClusteredGapWidth = 50;

    /// <summary>§3.1's explicit <c>overlap</c> for this fixture, as a percentage.</summary>
    internal const int ColumnClusteredOverlap = -20;

    /// <summary>This fixture's chart title.</summary>
    internal const string ColumnClusteredTitle = "Regional revenue";

    /// <summary>This fixture's value-axis title — §10's turned outline, and W4022.</summary>
    internal const string ColumnClusteredValueAxisTitle = "revenue";

    /// <summary>This fixture's value-axis number format.</summary>
    internal const string ColumnClusteredFormatCode = "#,##0";

    /// <summary>The one sheet, its grid and its one chart.</summary>
    private static IReadOnlyList<RenderSheet> ColumnClusteredBasicSheets =>
    [
        new(
            "Revenue",
            Grid(ColumnClusteredCategories, ColumnClusteredSeriesNames, ColumnClusteredValues),
            [new("xl/charts/chart1.xml", ColumnClusteredBasicChart(), "Revenue 1")]),
    ];

    private static string ColumnClusteredBasicChart()
    {
        var series = new List<string>(ColumnClusteredValues.Count);
        for (int at = 0; at < ColumnClusteredValues.Count; at++)
        {
            series.Add(BarSeries(
                at,
                ColumnClusteredSeriesNames[at],
                ColumnClusteredCategories,
                ColumnClusteredValues[at]));
        }

        return BarChartSpace(
            Title(ColumnClusteredTitle),
            BarPlot("col", series, ColumnClusteredGapWidth, ColumnClusteredOverlap),
            RenderCategoryAxis("b")
                + RenderValueAxis(
                    "l",
                    gridlines: true,
                    title: AxisTitle(ColumnClusteredValueAxisTitle),
                    formatCode: ColumnClusteredFormatCode),
            Legend("r"));
    }

    /// <summary>
    /// The grid a series cache quotes: a header row of series names, then one row per category.
    /// </summary>
    /// <param name="categories">The category labels, one per row.</param>
    /// <param name="names">The series names, one per column after the first.</param>
    /// <param name="values">The values, indexed by series then by category.</param>
    /// <param name="categoryHeader">The first column's header, over the category labels.</param>
    /// <returns>The rows.</returns>
    /// <remarks>
    /// The cached values are what FS-05 §2 renders from — <c>c:f</c> is never evaluated — so this
    /// grid is there to make the package one a person can open and check, not to feed the chart.
    /// That the two agree is what makes the fixture honest rather than what makes it work.
    /// </remarks>
    internal static IReadOnlyList<IReadOnlyList<RenderCell>> Grid(
        IReadOnlyList<string> categories,
        IReadOnlyList<string> names,
        IReadOnlyList<IReadOnlyList<double?>> values,
        string categoryHeader = "region")
    {
        var rows = new List<IReadOnlyList<RenderCell>>(categories.Count + 1);

        var header = new List<RenderCell> { RenderCell.Label(categoryHeader) };
        foreach (string name in names)
        {
            header.Add(RenderCell.Label(name));
        }

        rows.Add(header);

        for (int category = 0; category < categories.Count; category++)
        {
            var row = new List<RenderCell> { RenderCell.Label(categories[category]) };
            foreach (IReadOnlyList<double?> series in values)
            {
                row.Add(category < series.Count && series[category] is { } value
                    ? RenderCell.Value(value)
                    : RenderCell.Label(string.Empty));
            }

            rows.Add(row);
        }

        return rows;
    }
}
