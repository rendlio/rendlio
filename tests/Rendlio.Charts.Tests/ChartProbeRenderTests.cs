using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The chart workbooks desktop Excel wrote for the stacked, two-axis, dated, labelled and exploded charts of FS-05,
/// each through a whole conversion: the numbers on their axes are the ones Excel printed, and the report has nothing
/// to say but what it should.
/// </summary>
/// <remarks>
/// The numbers are read off Excel's own PDF of the same bytes (30 December 2026, build 16.0.20625), one sheet a page.
/// How a page looks beside Excel's is measured outside the tests; what they hold is what a change could break without
/// anybody looking: a scale, a missing label, a sentence in the report that is no longer true.
/// </remarks>
public sealed class ChartProbeRenderTests
{
    private const string Stacked = "CHT/stacked-groupings";
    private const string SecondAxis = "CHT/secondary-axis";
    private const string Dates = "CHT/date-axis";
    private const string Labels = "CHT/data-labels-defaults";
    private const string Explosion = "CHT/pie-explosion";

    /// <summary>The five workbooks.</summary>
    internal static IReadOnlyList<string> Workbooks => [Stacked, SecondAxis, Dates, Labels, Explosion];

    /// <summary>The value axis of every chart in the two workbooks, sheet by sheet, from its low end up.</summary>
    [Theory]
    [InlineData(Stacked, 0, "0 10 20 30 40 50 60 70 80 90")]
    [InlineData(Stacked, 1, "0% 10% 20% 30% 40% 50% 60% 70% 80% 90% 100%")]
    [InlineData(Stacked, 2, "0 20 40 60 80 100")]
    [InlineData(Stacked, 3, "0% 20% 40% 60% 80% 100%")]
    [InlineData(Stacked, 4, "0 10 20 30 40 50 60 70 80 90")]
    [InlineData(Stacked, 5, "0% 10% 20% 30% 40% 50% 60% 70% 80% 90% 100%")]
    [InlineData(Stacked, 6, "0 10 20 30 40 50 60 70 80 90")]
    [InlineData(Stacked, 7, "0% 10% 20% 30% 40% 50% 60% 70% 80% 90% 100%")]
    [InlineData(Stacked, 8, "-30 -20 -10 0 10 20 30 40 50")]
    [InlineData(Stacked, 9, "-30 -20 -10 0 10 20 30 40")]
    [InlineData(Stacked, 10, "0 10 20 30 40 50 60 70 80 90")]
    [InlineData(Stacked, 11, "0 10 20 30 40 50 60 70 80 90")]
    [InlineData(Stacked, 13, "0 5 10 15 20 25 30 35 40 45")]
    [InlineData(SecondAxis, 0, "0 2 4 6 8 10 12 14 16 18 20", "0 500 1000 1500 2000 2500")]
    [InlineData(SecondAxis, 1, "0 2 4 6 8 10 12 14 16 18 20", "0 500 1000 1500 2000 2500")]
    [InlineData(SecondAxis, 2, "0 500 1000 1500 2000 2500")]
    public void An_axis_has_the_numbers_Excel_printed(string fixture, int page, string first, string? second = null)
    {
        // A level axis's numbers stand on one line and an upright one's end at one place; a second axis's start there.
        IrTextOp[] numbers = [.. ChartTexts(fixture, page).Where(static op => op.Unicode.TrimEnd('%').All(static c => c is '-' or (>= '0' and <= '9')))];
        string[] Read(IEnumerable<IrTextOp> axis) => [.. axis.OrderByDescending(static op => op.YBaselinePt).ThenBy(static op => op.XPt).Select(static op => op.Unicode)];

        double middle = ChartTexts(fixture, page).Where(static op => op.Unicode.StartsWith('Q')).Average(static op => op.XPt);
        if (second is null)
        {
            Read(numbers).ShouldBe(first.Split(' '));
            return;
        }

        Read(numbers.Where(op => op.XPt < middle)).ShouldBe(first.Split(' '));
        Read(numbers.Where(op => op.XPt > middle)).ShouldBe(second.Split(' '));
    }

    /// <summary>Stacks, second axes, dates and explosions are drawn, and the report says nothing against them.</summary>
    [Theory]
    [InlineData(Stacked)]
    [InlineData(SecondAxis)]
    [InlineData(Dates)]
    [InlineData(Explosion)]
    public void Nothing_about_these_charts_is_reported(string fixture)
    {
        ChartConversion run = ChartConversionRun.Cached(fixture);

        run.Report.Features.ShouldNotContain(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal));

        // The dates are set slantwise, which W4022 says of every turned text.
        run.Report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldAllBe(static warning => warning.Code == ChartWarnings.TurnedTextOutlined);
    }

    /// <summary>
    /// A stacked chart lists its series from the top of the stack down, the clustered one beside it as they are written.
    /// </summary>
    [Theory]
    [InlineData(12, "Gamma Beta Alpha")]
    [InlineData(13, "Alpha Beta Gamma")]
    public void A_stacked_charts_legend_runs_down_the_stack(int page, string expected)
    {
        ChartTexts(Stacked, page)
            .Where(static op => op.Unicode is "Alpha" or "Beta" or "Gamma")
            .OrderBy(static op => op.YBaselinePt)
            .Select(static op => op.Unicode)
            .ShouldBe(expected.Split(' '));
    }

    /// <summary>
    /// Points one, two, three, ten, eleven and twelve days into a month: twelve slots, thirteen marks, and the fourth
    /// point seven slots after the third.
    /// </summary>
    [Fact]
    public void A_gap_in_the_dates_is_drawn_to_scale()
    {
        IReadOnlyList<IrOp> ops = ChartConversionRun.Cached(Dates).Page(0);

        double[] xs = [.. ops.OfType<IrStrokePathOp>().Single(static op => op.Path.Count == 6 && op.Path.All(static seg => seg.Cmd is 'M' or 'L')).Path.Select(static seg => seg.Args[0])];
        double day = xs[1] - xs[0];

        // Points are written to four decimals, and a day here is some 20 of them wide.
        xs.Select(x => (x - xs[0]) / day).ShouldBe([0.0, 1.0, 2.0, 9.0, 10.0, 11.0], 1e-4);

        double left = xs[0] - (day / 2.0);
        ops.OfType<IrLineOp>()
            .Where(static op => op.X1 == op.X2 && op.Y2 - op.Y1 < 10.0)
            .Select(op => Math.Round((op.X1 - left) / day, 3))
            .ShouldBe(Enumerable.Range(0, 13).Select(static at => (double)at), ignoreOrder: true);
    }

    /// <summary>Every chart has the values its cells hold written beside its points, through their own format.</summary>
    [Fact]
    public void Every_chart_has_its_values_on_it()
    {
        ChartConversion run = ChartConversionRun.Cached(Labels);

        string[][] printed =
        [
            .. Enumerable.Repeat<string[]>(["42", "17.5", "63", "28.25"], 3),
            ["12", "30", "21", "45", "38"],
            ["35", "25", "22", "18"],
            .. Enumerable.Repeat<string[]>(["42", "17.5", "63", "28.25"], 9),
            ["35", "25", "22", "18"],
            ["30", "26", "20", "16", "8"],
            ["94", "112", "101", "111", "103", "110", "105", "109", "106", "108", "107", "102"],
            ["$1,234.50", "$987.25", "$2,500.00", "$410.75"],
        ];
        printed.Length.ShouldBe(18);
        for (int page = 0; page < printed.Length; page++)
        {
            string[] texts = [.. ChartTexts(Labels, page).Select(static op => op.Unicode)];
            foreach (string value in printed[page])
            {
                texts.ShouldContain(value, $"page {page + 1}");
            }
        }

        // Only the three pies have something left to say: their labels stand by best fit.
        run.All(ChartWarnings.DataLabelsApproximated).Select(static warning => warning.Location?.Sheet)
            .ShouldBe(["pie-default", "pie-bestFit", "pie-leaders"], ignoreOrder: true);
    }

    /// <summary>A labelled pie is as large as Excel printed it, 85.28 pt from its centre to its edge — but for the title's other face.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(14)]
    [InlineData(15)]
    public void A_labelled_pie_has_the_radius_Excel_printed(int page)
    {
        IReadOnlyList<IrPathSeg> slice = ChartConversionRun.Cached(Labels).Page(page).OfType<IrFillPathOp>().First().Path;

        Math.Sqrt(Math.Pow(slice[1].Args[0] - slice[0].Args[0], 2) + Math.Pow(slice[1].Args[1] - slice[0].Args[1], 2)).ShouldBe(85.28, 0.2);
    }

    /// <summary>A chart's own texts on one page: 10 pt, where the cells' are 11.</summary>
    private static IReadOnlyList<IrTextOp> ChartTexts(string fixture, int page) =>
        [.. ChartConversionRun.Cached(fixture).Page(page).OfType<IrTextOp>().Where(static op => op.SizePt == 10.0)];
}
