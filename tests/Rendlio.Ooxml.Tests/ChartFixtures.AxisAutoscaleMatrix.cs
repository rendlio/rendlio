namespace Rendlio.Ooxml.Tests;

/// <summary>
/// One case of FS-05 §5's value-axis auto scale, as a whole sheet: its data, and what steps 1–8
/// should make of it.
/// </summary>
/// <param name="Sheet">The sheet's name, which is also the case's name.</param>
/// <param name="Values">The one series' cached values.</param>
/// <param name="Scaling">The inside of <c>c:scaling</c>, in <c>CT_Scaling</c>'s own order.</param>
/// <param name="MajorUnit">An explicit <c>c:majorUnit</c>, or <see langword="null"/>.</param>
internal sealed record AutoscaleCase(
    string Sheet,
    IReadOnlyList<double?> Values,
    string Scaling = """<c:orientation val="minMax"/>""",
    double? MajorUnit = null);

/// <summary>
/// <c>CHT/axis-autoscale-matrix</c> — one chart per FS-05 §5 case, each on its own sheet so that
/// each axis is read off a page of its own.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every chart here is the same clustered column plot with the same four categories.</b> Only the
/// values and the <c>c:scaling</c> differ, so a golden that moves says the ladder moved and not that
/// the geometry did — §3.1's own arithmetic is <c>CHT/column-clustered-basic</c>'s subject.
/// </para>
/// <para>
/// <b>The expected <c>axisMin</c>/<c>axisMax</c>/<c>unit</c> table is the README's</b>, computed by
/// hand from §5 steps 1–8 rather than read back off this generator.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>The categories every chart of this fixture shares.</summary>
    internal static IReadOnlyList<string> AutoscaleCategories => ["A", "B", "C"];

    /// <summary>The one series name every chart of this fixture shares.</summary>
    internal const string AutoscaleSeriesName = "measure";

    /// <summary>§5's cases, one chart and one sheet each.</summary>
    /// <remarks>
    /// Named for the step each is about: <c>Single</c> is step 2, <c>Negatives</c> and
    /// <c>Crossing</c> are step 3's two arms, <c>Tiny</c> and <c>Huge</c> are step 5's ladder at
    /// <c>10^-3</c> and <c>10^6</c>, <c>Explicit</c> is step 8's three overrides, <c>Logarithmic</c>
    /// is step 8's <c>c:logBase</c> (W4016), and <c>NoData</c> is step 1 — a cache that states
    /// <c>ptCount 0</c>, which is a cache with no points rather than a series with no cache.
    /// </remarks>
    internal static IReadOnlyList<AutoscaleCase> AutoscaleCases =>
    [
        new("Single", [42.0, null, null]),
        new("Negatives", [-50.0, -20.0, -35.0]),
        new("Crossing", [-15.0, 40.0, 5.0]),
        new("Tiny", [0.001, 0.0025, 0.0018]),
        new("Huge", [1000000.0, 2400000.0, 1800000.0]),
        new(
            "Explicit",
            [20.0, 55.0, 80.0],
            """<c:orientation val="minMax"/><c:max val="90"/><c:min val="10"/>""",
            40.0),
        new(
            "Logarithmic",
            [1.0, 10.0, 100.0],
            """<c:logBase val="10"/><c:orientation val="minMax"/>"""),
        new("NoData", []),
    ];

    /// <summary>One sheet per case, each carrying one chart.</summary>
    private static IReadOnlyList<RenderSheet> AxisAutoscaleMatrixSheets
    {
        get
        {
            var sheets = new List<RenderSheet>(AutoscaleCases.Count);
            for (int at = 0; at < AutoscaleCases.Count; at++)
            {
                AutoscaleCase one = AutoscaleCases[at];
                string part = $"xl/charts/chart{(at + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}.xml";
                sheets.Add(new RenderSheet(
                    one.Sheet,
                    Grid(CategoriesFor(one), [AutoscaleSeriesName], [one.Values]),
                    [new ChartSpec(part, AutoscaleChart(one), one.Sheet + " 1")]));
            }

            return sheets;
        }
    }

    /// <summary>
    /// The categories one case states: as many as it has values, so §2's <c>n</c> is the case's own
    /// point count and the <c>NoData</c> case really does declare none.
    /// </summary>
    private static IReadOnlyList<string> CategoriesFor(AutoscaleCase one) =>
        [.. AutoscaleCategories.Take(one.Values.Count)];

    private static string AutoscaleChart(AutoscaleCase one) => BarChartSpace(
        Title(one.Sheet),
        BarPlot("col", [BarSeries(0, AutoscaleSeriesName, CategoriesFor(one), one.Values)]),
        RenderCategoryAxis("b")
            + RenderValueAxis("l", one.Scaling, gridlines: true, majorUnit: one.MajorUnit));
}
