namespace Rendlio.Ooxml.Tests;

/// <summary>
/// One chart of <c>CHT/axis-explicit</c>: what its value axis states, and the grid column its one
/// series quotes.
/// </summary>
/// <param name="Title">The chart's title, which names the case.</param>
/// <param name="Scaling">The inside of <c>c:scaling</c>, in <c>CT_Scaling</c>'s own order.</param>
/// <param name="MajorUnit">An explicit <c>c:majorUnit</c>, or <see langword="null"/>.</param>
/// <param name="Deleted">Whether the value axis carries <c>c:delete val="1"</c>.</param>
/// <param name="Logarithmic">Whether the series is the log case's, which quotes the second column.</param>
internal sealed record ExplicitAxisCase(
    string Title,
    string Scaling,
    double? MajorUnit = null,
    bool Deleted = false,
    bool Logarithmic = false);

/// <summary>
/// <c>CHT/axis-explicit</c> — FS-05 §5 step 8 one override at a time and all together, step 8's
/// <c>c:orientation maxMin</c>, §4 step 4's deleted value axis, and step 8's <c>c:logBase</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every chart plots the same three values</b>, 20, 55 and 80, so the computed scale under every
/// case is the one §5 steps 1–7 give that data — 0 … 90 at 10 — and a golden that moves says what
/// the override did to it. The one exception is the <c>c:logBase</c> chart, whose decades are what
/// make a logarithmic axis worth stating at all.
/// </para>
/// <para>
/// <b>The single overrides are chosen to need §5 step 8's "others recomputed around them"</b>: a
/// <c>c:min</c>, a <c>c:max</c> or a <c>c:majorUnit</c> whose computed companions do not survive it.
/// The README derives each by hand and says where FS-05 states no rule for the recomputation.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §5 step 8, §4 step 4's deleted axis and W4016.</summary>
    internal const string AxisExplicit = "CHT/axis-explicit";

    /// <summary>The three categories every chart of this fixture shares.</summary>
    internal static IReadOnlyList<string> ExplicitCategories => ["A", "B", "C"];

    /// <summary>The values every chart but the logarithmic one plots.</summary>
    internal static IReadOnlyList<double?> ExplicitValues => [20.0, 55.0, 80.0];

    /// <summary>The logarithmic chart's values — three decades.</summary>
    internal static IReadOnlyList<double?> LogarithmicValues => [5.0, 50.0, 500.0];

    /// <summary>The cases, two to a sheet, in workbook order.</summary>
    internal static IReadOnlyList<(string Sheet, ExplicitAxisCase First, ExplicitAxisCase Second)> ExplicitAxisSheets =>
    [
        (
            "Bounds",
            new("min -40", """<c:orientation val="minMax"/><c:min val="-40"/>"""),
            new("max 200", """<c:orientation val="minMax"/><c:max val="200"/>""")),
        (
            "Units",
            new("majorUnit 25", """<c:orientation val="minMax"/>""", MajorUnit: 25.0),
            new("min -100, max 150", """<c:orientation val="minMax"/><c:max val="150"/><c:min val="-100"/>""")),
        (
            "Stated",
            new("min 10, max 95, majorUnit 15", """<c:orientation val="minMax"/><c:max val="95"/><c:min val="10"/>""", MajorUnit: 15.0),
            new("maxMin", MaxMin)),
        (
            "Furniture",
            new("deleted value axis", """<c:orientation val="minMax"/>""", Deleted: true),
            new("logBase 10", """<c:logBase val="10"/><c:orientation val="minMax"/>""", Logarithmic: true)),
    ];

    /// <summary>Four sheets of two charts, the charts numbered in workbook order.</summary>
    private static IReadOnlyList<RenderSheet> AxisExplicitSheets
    {
        get
        {
            var categories = new CategoryData(ExplicitCategories);
            var sheets = new List<RenderSheet>();
            int part = 0;

            foreach ((string sheet, ExplicitAxisCase first, ExplicitAxisCase second) in ExplicitAxisSheets)
            {
                List<SeriesData> columns = [new("value", ExplicitValues)];
                if (first.Logarithmic || second.Logarithmic)
                {
                    columns.Add(new SeriesData("log value", LogarithmicValues));
                }

                sheets.Add(new RenderSheet(
                    sheet,
                    CrossGrid("case", categories, columns),
                    [
                        new(PartName(++part), ExplicitAxisChart(sheet, first, categories), sheet + " 1"),
                        new(PartName(++part), ExplicitAxisChart(sheet, second, categories), sheet + " 2"),
                    ]));
            }

            return sheets;
        }
    }

    private static string ExplicitAxisChart(string sheet, ExplicitAxisCase one, CategoryData categories)
    {
        SeriesData data = one.Logarithmic
            ? new("log value", LogarithmicValues)
            : new("value", ExplicitValues);

        return CrossChartSpace(
            Title(one.Title),
            CrossBarPlot("col", "clustered", [CrossSeries(0, sheet, one.Logarithmic ? 2 : 1, data, categories)])
                + CrossCategoryAxis(new CategoryAxisMarkup())
                + CrossValueAxis(new ValueAxisMarkup(Scaling: one.Scaling, Deleted: one.Deleted, MajorUnit: one.MajorUnit)));
    }

    /// <summary>The conventional name of the <paramref name="number"/>-th chart part, 1-based.</summary>
    private static string PartName(int number) =>
        $"xl/charts/chart{number.ToString(System.Globalization.CultureInfo.InvariantCulture)}.xml";
}
