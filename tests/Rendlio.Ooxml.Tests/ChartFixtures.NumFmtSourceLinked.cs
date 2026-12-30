namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/numfmt-sourcelinked</c> — FS-05 §5's axis-number-format paragraph, one arm per chart: a
/// linked axis over a cache that states a code, an explicit <c>@formatCode</c>, an absent
/// <c>c:numFmt</c> over a cache that states none, and a date code over serial categories.
/// </summary>
/// <remarks>
/// <para>
/// <b>Each arm is built so the other arms would draw something else.</b> The linked axis states
/// <c>formatCode="General"</c> beside <c>sourceLinked="1"</c> while its cache states a currency
/// code, so reading the attribute instead of the cache would draw <c>3500</c> where §5 draws
/// <c>$3,500.00</c>. The explicit axis states a percentage over a <c>General</c> cache, so linking
/// would draw <c>0.9</c> where §5 draws <c>90.0%</c>. The absent case's cache states no code at all,
/// which is the only way to reach §5's "else General" — a cache that said <c>General</c> would be the
/// linked arm reaching the same string by another route.
/// </para>
/// <para>
/// <b>The dates are categories, the way a producer writes a date column it was told is text</b> —
/// a <c>c:catAx</c> over a <c>c:numCache</c> of serials. §2 formats them through the cache's code and
/// §5's linked arm names the same code, and FS-02 turns 45292 into January 2024 by the workbook's
/// 1900 date system: the package states no <c>date1904</c>.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §5's axis number formats through FS-02.</summary>
    internal const string NumFmtSourceLinked = "CHT/numfmt-sourcelinked";

    /// <summary>The currency code the linked chart's cache states, on the cache and on every point.</summary>
    internal const string LinkedFormatCode = "\"$\"#,##0.00";

    /// <summary>The explicit chart's axis code.</summary>
    internal const string ExplicitFormatCode = "0.0%";

    /// <summary>The date code the date chart's category cache states.</summary>
    internal const string DateFormatCode = "mmm yyyy";

    /// <summary>The string categories the first sheet's two charts share.</summary>
    internal static IReadOnlyList<string> NumFmtCategories => ["North", "South", "East"];

    /// <summary>
    /// The first day of January to April 2024 as 1900-system serials — the categories the second
    /// sheet's two charts share.
    /// </summary>
    internal static IReadOnlyList<double> NumFmtSerials => [45292.0, 45323.0, 45352.0, 45383.0];

    /// <summary>The linked chart's series: its cache and every point state the currency code.</summary>
    internal static SeriesData LinkedSeries { get; } =
        new("revenue", [1250.5, 2875.25, 1980.75], LinkedFormatCode, PointFormatCodes: true);

    /// <summary>The explicit chart's series, over a <c>General</c> cache.</summary>
    internal static SeriesData ExplicitSeries { get; } = new("share", [0.12, 0.45, 0.83]);

    /// <summary>The absent chart's series, whose cache states no format code at all.</summary>
    internal static SeriesData AbsentSeries { get; } = new("ratio", [0.35, 1.2, 0.8, 0.65], FormatCode: null);

    /// <summary>The date chart's series.</summary>
    internal static SeriesData DatedSeries { get; } = new("orders", [120.0, 95.0, 140.0, 110.0]);

    /// <summary>Two sheets of two charts.</summary>
    private static IReadOnlyList<RenderSheet> NumFmtSourceLinkedSheets
    {
        get
        {
            var strings = new CategoryData(NumFmtCategories);
            var dates = new CategoryData(null, NumFmtSerials, DateFormatCode);

            return
            [
                new(
                    "Linked",
                    CrossGrid("region", strings, [LinkedSeries, ExplicitSeries]),
                    [
                        new(
                            PartName(1),
                            NumFmtChart(
                                "linked to the cache",
                                CrossSeries(0, "Linked", 1, LinkedSeries, strings),
                                new CategoryAxisMarkup(),
                                new ValueAxisMarkup(NumFmt: NumFmt("General", sourceLinked: true))),
                            "Linked 1"),
                        new(
                            PartName(2),
                            NumFmtChart(
                                "explicit 0.0%",
                                CrossSeries(0, "Linked", 2, ExplicitSeries, strings),
                                new CategoryAxisMarkup(),
                                new ValueAxisMarkup(NumFmt: NumFmt(ExplicitFormatCode, sourceLinked: false))),
                            "Linked 2"),
                    ]),
                new(
                    "Dates",
                    CrossGrid("month", dates, [AbsentSeries, DatedSeries]),
                    [
                        new(
                            PartName(3),
                            NumFmtChart(
                                "no numFmt anywhere",
                                CrossSeries(0, "Dates", 1, AbsentSeries, dates),
                                new CategoryAxisMarkup(),
                                new ValueAxisMarkup()),
                            "Dates 1"),
                        new(
                            PartName(4),
                            NumFmtChart(
                                "dates on the category axis",
                                CrossSeries(0, "Dates", 2, DatedSeries, dates),
                                new CategoryAxisMarkup(NumFmt: NumFmt(DateFormatCode, sourceLinked: true)),
                                new ValueAxisMarkup()),
                            "Dates 2"),
                    ]),
            ];
        }
    }

    private static string NumFmtChart(
        string title,
        string series,
        CategoryAxisMarkup categoryAxis,
        ValueAxisMarkup valueAxis) =>
        CrossChartSpace(
            Title(title),
            CrossBarPlot("col", "clustered", [series])
                + CrossCategoryAxis(categoryAxis)
                + CrossValueAxis(valueAxis));
}
