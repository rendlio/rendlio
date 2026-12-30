namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/title-legend-text</c> — FS-05 §7's text overrides on every text a clustered column chart
/// draws: a two-run <c>c:rich</c> title, a <c>c:txPr</c> on each axis's labels and on the legend, a
/// title on both axes (§10's turned text on the value axis), and an <c>a:bodyPr/@rot</c> on the
/// category labels (§10's horizontal fallback).
/// </summary>
/// <remarks>
/// <b>Every override states a size, and three state a weight or a slant</b>, so each one moves a
/// rectangle §4 computes from it and not only the glyphs: the title band is the two-run line's
/// height, the left band is the widest value label at the value axis's own size, the bottom band is
/// one category line at the category axis's, and the legend reserve is its widest entry at the
/// legend's. A renderer that read only the chart-level defaults would draw every one of them at
/// §7's 10 pt and land every band somewhere else.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §7's text overrides and §10's two rotation arms.</summary>
    internal const string TitleLegendText = "CHT/title-legend-text";

    /// <summary>The title's two runs and the <c>a:rPr</c> each carries.</summary>
    internal static IReadOnlyList<(string Text, string RunProperties)> TitleRuns =>
    [
        ("Quarterly ", """<a:rPr lang="en-US" sz="1800" b="1"><a:solidFill><a:srgbClr val="C00000"/></a:solidFill></a:rPr>"""),
        ("results", """<a:rPr lang="en-US" sz="1200" b="0"><a:solidFill><a:srgbClr val="2E75B6"/></a:solidFill></a:rPr>"""),
    ];

    /// <summary>The category axis's title — horizontal, below its labels.</summary>
    internal const string TextCategoryAxisTitle = "quarter";

    /// <summary>The value axis's title, which §10 draws turned.</summary>
    internal const string TextValueAxisTitle = "units";

    /// <summary>
    /// The category labels' <c>a:bodyPr/@rot</c>, in 60 000ths of a degree: −45°, which §10 draws
    /// horizontal.
    /// </summary>
    internal const int CategoryLabelRotation = -2_700_000;

    /// <summary>The four quarters.</summary>
    internal static IReadOnlyList<string> TextCategories => ["Q1", "Q2", "Q3", "Q4"];

    /// <summary>The two series, in document order.</summary>
    internal static IReadOnlyList<SeriesData> TextSeries =>
    [
        new("Plan", [120.0, 135.0, 150.0, 160.0]),
        new("Actual", [110.0, 140.0, 145.0, 170.0]),
    ];

    /// <summary>One sheet, one chart.</summary>
    private static IReadOnlyList<RenderSheet> TitleLegendTextSheets
    {
        get
        {
            const string sheet = "Text";
            var categories = new CategoryData(TextCategories);
            IReadOnlyList<SeriesData> series = TextSeries;

            return
            [
                new(
                    sheet,
                    CrossGrid("quarter", categories, series),
                    [new(PartName(1), TitleLegendTextChart(sheet, categories, series), "Text 1")]),
            ];
        }
    }

    private static string TitleLegendTextChart(
        string sheet,
        CategoryData categories,
        IReadOnlyList<SeriesData> series) =>
        CrossChartSpace(
            RichTitle(TitleRuns),
            CrossBarPlot(
                "col",
                "clustered",
                [
                    CrossSeries(0, sheet, 1, series[0], categories),
                    CrossSeries(1, sheet, 2, series[1], categories),
                ])
                + CrossCategoryAxis(new CategoryAxisMarkup(
                    Title: AxisTitle(TextCategoryAxisTitle),
                    TxPr: TextProperties("sz=\"800\"", "7F6000", CategoryLabelRotation)))
                + CrossValueAxis(new ValueAxisMarkup(
                    Title: AxisTitle(TextValueAxisTitle),
                    TxPr: TextProperties("sz=\"1000\" b=\"1\"", "1F4E79"))),
            CrossLegend("r", txPr: TextProperties("sz=\"1100\" i=\"1\"", "375623")));
}
