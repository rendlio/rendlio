using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/unsupported-detect</c> — what a <em>conversion</em> reports for the chart constructs this
/// milestone does not draw, one part per case: a doughnut in a combo beside a drawn column plot
/// (W4002), a 3-D column with no drawn plot beside it, and — in a workbook of its own — a part whose
/// root is a <c>cx:</c> dialect. A stacked bar and a series on a second value-axis pair were here for the
/// same reason, and are drawn now.
/// </summary>
/// <remarks>
/// <para>
/// <b>These are render-time statuses, which <c>CHT/detect-families</c> cannot show.</b> That package
/// is §12's detection read, where every construct of every part is <c>unsupported</c> because nothing
/// is drawn. Here a conversion draws what it can and reports the rest, so a combo's column plot is
/// drawn while its doughnut is W4002, and the same <c>c:bar3DChart</c> that would be W4002 beside a
/// column plot keeps §12's W4021 when nothing in its plot area is drawn at all.
/// </para>
/// <para>
/// <b>The dialect part is a second workbook</b>, for the reason <c>CHT/detect-families</c> gives
/// for its own: a chart part whose root is outside ChartML is something desktop Excel is entitled
/// to refuse, and the four ChartML cases must not be refused with it. Its root is the real
/// <c>cx:chartSpace</c> FS-05 §1 states (RE-1240), reached by an ordinary <c>chart</c>
/// relationship — §12 decides the row from the root, not from the relationship.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §1's combo rule, §3.1's stacked arm, §12 and §5.1 at render time.</summary>
    internal const string UnsupportedDetect = "CHT/unsupported-detect";

    /// <summary>The first sheet's four categories.</summary>
    internal static IReadOnlyList<string> UnsupportedCategories => ["North", "South", "East", "West"];

    /// <summary>The first sheet's three series: two for the column plot, one for the doughnut.</summary>
    internal static IReadOnlyList<SeriesData> UnsupportedSeries =>
    [
        new("Plan", [30.0, 45.0, 25.0, 50.0]),
        new("Actual", [40.0, 20.0, 35.0, 30.0]),
        new("Share", [35.0, 25.0, 22.0, 18.0]),
    ];

    /// <summary>The second sheet's four quarters.</summary>
    internal static IReadOnlyList<string> FamilyCategories => ["Q1", "Q2", "Q3", "Q4"];

    /// <summary>The second sheet's two series, an order of magnitude apart as a secondary axis's are.</summary>
    internal static IReadOnlyList<SeriesData> FamilySeries =>
    [
        new("Units", [12.0, 19.0, 7.0, 15.0]),
        new("Revenue", [1400.0, 2100.0, 800.0, 1750.0]),
    ];

    /// <summary>The dialect workbook's one chart part: a <c>cx:chartSpace</c> root.</summary>
    internal static ChartSpec UnsupportedDialectChart => new(
        "xl/charts/chart1.xml",
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cx:chartSpace xmlns:cx="{ChartExNamespace}"><cx:chartData/><cx:chart><cx:plotArea><cx:plotAreaRegion><cx:series layoutId="treemap"/></cx:plotAreaRegion></cx:plotArea></cx:chart></cx:chartSpace>"""),
        "Dialect 1");

    /// <summary><c>input.xlsx</c>: two sheets of two charts.</summary>
    private static IReadOnlyList<RenderSheet> UnsupportedDetectSheets
    {
        get
        {
            var regions = new CategoryData(UnsupportedCategories);
            var quarters = new CategoryData(FamilyCategories);
            IReadOnlyList<SeriesData> combo = UnsupportedSeries;
            IReadOnlyList<SeriesData> family = FamilySeries;

            return
            [
                new(
                    "Combo",
                    CrossGrid("region", regions, combo),
                    [
                        new(PartName(1), ColumnDoughnutCombo(regions, combo), "Combo 1"),
                        new(PartName(2), StackedBar(regions, combo), "Combo 2"),
                    ]),
                new(
                    "Families",
                    CrossGrid("quarter", quarters, family),
                    [
                        new(PartName(3), Column3D(quarters, family), "Families 1"),
                        new(PartName(4), SecondaryAxisCombo(quarters, family), "Families 2"),
                    ]),
            ];
        }
    }

    /// <summary><c>dialect.xlsx</c>: one sheet, one chart part in a dialect.</summary>
    private static IReadOnlyList<RenderSheet> UnsupportedDialectSheets =>
    [
        new(
            "Dialect",
            CrossGrid("region", new CategoryData(UnsupportedCategories), [UnsupportedSeries[0]]),
            [UnsupportedDialectChart]),
    ];

    /// <summary>§1's combo: a clustered column plot drawn, a doughnut beside it omitted (W4002).</summary>
    private static string ColumnDoughnutCombo(CategoryData categories, IReadOnlyList<SeriesData> series) =>
        CrossChartSpace(
            Title("column + doughnut"),
            CrossBarPlot(
                "col",
                "clustered",
                [
                    CrossSeries(0, "Combo", 1, series[0], categories),
                    CrossSeries(1, "Combo", 2, series[1], categories),
                ])
                + DoughnutPlot([PieFamilySeries(2, "Combo", 3, series[2], categories)])
                + CrossCategoryAxis(new CategoryAxisMarkup())
                + CrossValueAxis(new ValueAxisMarkup()),
            CrossLegend("r"));

    /// <summary>
    /// §3.1's stacked arm, transposed: <c>c:overlap val="100"</c> is what Excel writes for one
    /// (FS-05 §3.1, measured).
    /// </summary>
    private static string StackedBar(CategoryData categories, IReadOnlyList<SeriesData> series) =>
        CrossChartSpace(
            Title("stacked bar"),
            CrossBarPlot(
                "bar",
                "stacked",
                [
                    CrossSeries(0, "Combo", 1, series[0], categories),
                    CrossSeries(1, "Combo", 2, series[1], categories),
                    CrossSeries(2, "Combo", 3, series[2], categories),
                ],
                overlap: 100)
                + CrossCategoryAxis(new CategoryAxisMarkup(Position: "l"))
                + CrossValueAxis(new ValueAxisMarkup(Position: "b")),
            CrossLegend("r"));

    /// <summary>A lone <c>c:bar3DChart</c>: no plot in the part is one this milestone draws.</summary>
    private static string Column3D(CategoryData categories, IReadOnlyList<SeriesData> series) =>
        CrossChartSpace(
            Title("3-D column"),
            Bar3DPlot(
                [
                    CrossSeries(0, "Families", 1, series[0], categories),
                    CrossSeries(1, "Families", 2, series[1], categories),
                ])
                + CrossCategoryAxis(new CategoryAxisMarkup())
                + CrossValueAxis(new ValueAxisMarkup()),
            CrossLegend("r"),
            View3D);

    /// <summary>
    /// §5.1's shape, as Excel writes it: the moved series in a second <c>c:barChart</c> on its own
    /// <c>c:axId</c> pair — a value axis crossing at <c>max</c> and a deleted category axis
    /// (<c>CHT/secondary-axis</c>).
    /// </summary>
    private static string SecondaryAxisCombo(CategoryData categories, IReadOnlyList<SeriesData> series) =>
        CrossChartSpace(
            Title("secondary axis"),
            CrossBarPlot("col", "clustered", [CrossSeries(0, "Families", 1, series[0], categories)])
                + CrossBarPlot(
                    "col",
                    "clustered",
                    [CrossSeries(1, "Families", 2, series[1], categories)],
                    SecondaryCategoryAxisId,
                    SecondaryValueAxisId)
                + CrossCategoryAxis(new CategoryAxisMarkup())
                + CrossValueAxis(new ValueAxisMarkup())
                + CrossValueAxis(new ValueAxisMarkup(
                    Id: SecondaryValueAxisId,
                    CrossId: SecondaryCategoryAxisId,
                    Position: "r",
                    Gridlines: false,
                    Crosses: "max"))
                + CrossCategoryAxis(new CategoryAxisMarkup(
                    Id: SecondaryCategoryAxisId,
                    CrossId: SecondaryValueAxisId,
                    Deleted: true,
                    Crosses: null)),
            CrossLegend("r"));
}
