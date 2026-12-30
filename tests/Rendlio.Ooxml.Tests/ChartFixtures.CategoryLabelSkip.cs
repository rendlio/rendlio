using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/category-label-skip</c> — FS-05 §5's category-label skipping over sixty long labels: the
/// computed <c>N</c>, and an explicit <c>c:tickLblSkip</c>/<c>c:tickMarkSkip</c> pair taken
/// literally.
/// </summary>
/// <remarks>
/// <b>Beside the grid, not below it.</b> Sixty categories are sixty-one grid rows, more than a Letter
/// page holds, so the two frames are anchored from column E down the first page — the one
/// <see cref="RenderSheet.FrameColumn"/> exists for. The grid runs on to a second page, which is
/// sheet content and not the subject.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §5's label skipping, computed and explicit.</summary>
    internal const string CategoryLabelSkip = "CHT/category-label-skip";

    /// <summary>The column the frames are anchored at — E, one column clear of the grid.</summary>
    internal const int LabelSkipFrameColumn = 4;

    /// <summary>The explicit <c>c:tickLblSkip</c> on the second chart.</summary>
    internal const int ExplicitTickLabelSkip = 15;

    /// <summary>The explicit <c>c:tickMarkSkip</c> on the second chart.</summary>
    internal const int ExplicitTickMarkSkip = 6;

    /// <summary>The sixty category labels — "Category 01" to "Category 60".</summary>
    internal static IReadOnlyList<string> LabelSkipCategories =>
    [
        .. Enumerable.Range(1, 60).Select(static at => "Category " + at.ToString("00", CultureInfo.InvariantCulture)),
    ];

    /// <summary>
    /// The one series' values: <c>5 + (7·i mod 45)</c> for category <c>i</c>, which visits every
    /// residue of 45 in a scrambled order, so neighbouring bars differ and the axis spans 5 … 49.
    /// </summary>
    internal static IReadOnlyList<double?> LabelSkipValues =>
    [
        .. Enumerable.Range(0, 60).Select(static at => (double?)(5 + (7 * at % 45))),
    ];

    /// <summary>One sheet: the grid, and both charts beside it.</summary>
    private static IReadOnlyList<RenderSheet> CategoryLabelSkipSheets
    {
        get
        {
            const string sheet = "Labels";
            var categories = new CategoryData(LabelSkipCategories);
            var data = new SeriesData("units", LabelSkipValues);

            return
            [
                new(
                    sheet,
                    CrossGrid("category", categories, [data]),
                    [
                        new(PartName(1), LabelSkipChart(sheet, "computed skip", data, categories, null, null), sheet + " 1"),
                        new(
                            PartName(2),
                            LabelSkipChart(sheet, "tickLblSkip 15, tickMarkSkip 6", data, categories, ExplicitTickLabelSkip, ExplicitTickMarkSkip),
                            sheet + " 2"),
                    ],
                    FrameColumn: LabelSkipFrameColumn,
                    FrameTopRow: FrameGapRows),
            ];
        }
    }

    private static string LabelSkipChart(
        string sheet,
        string title,
        SeriesData data,
        CategoryData categories,
        int? labelSkip,
        int? markSkip) =>
        CrossChartSpace(
            Title(title),
            CrossBarPlot("col", "clustered", [CrossSeries(0, sheet, 1, data, categories)])
                + CrossCategoryAxis(new CategoryAxisMarkup(TickLabelSkip: labelSkip, TickMarkSkip: markSkip))
                + CrossValueAxis(new ValueAxisMarkup()));
}
