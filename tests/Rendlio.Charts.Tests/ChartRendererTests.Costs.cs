using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>FS-05 §5 and §5.3: what names cost that a small file asks for.</summary>
public sealed partial class ChartRendererTests
{
    /// <summary>
    /// A radar names a hundred of its categories, and the names of all their levels are put together for those alone: with
    /// one string for each category that the part declares, a workbook of sixteen such radars ran into the time limit.
    /// </summary>
    [Theory]
    [InlineData(3, "Qtr1")]
    [InlineData(33, "a level's name of some length")]
    public void A_radars_cost_does_not_grow_with_the_categories_that_stand_under_its_levels(int levels, string name)
    {
        Cost(1_000);
        long few = Cost(1_000);
        long many = Cost(1_000_000);

        many.ShouldBeLessThan(few + 20_000_000, "a name takes a hundred bytes at the least");

        long Cost(int declared)
        {
            ChartSeries series = Line(0, "declared", [1.0, 2.0, 3.0]);
            ChartSpace chart = Chart(
                Radar(series with
                {
                    Categories = Levels(declared, [.. Enumerable.Range(0, levels).Select(level => new[] { (0, $"{name} {level}") })]),
                    Values = series.Values! with { PtCount = declared },
                }),
                RadarAxes());
            using var one = new ChartRendererTests();
            long before = GC.GetAllocatedBytesForCurrentThread();
            ChartRenderer.Plan(chart, new IrRect(0.0, 0.0, 700.0, 240.0), one.Context(), ReportLocation.ForObject("Sheet1", "radar")).ShouldNotBeNull();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    /// <summary>A name of thousands of lines costs no more where another sign than a line feed ends them.</summary>
    [Theory]
    [InlineData(0x2028)]
    [InlineData(0x0085)]
    [InlineData(0x000D)]
    public void A_legends_name_of_thousands_of_lines_costs_the_same_whatever_ends_them(int end)
    {
        Cost(0x000A);

        Cost(end).ShouldBeLessThan(2 * Cost(0x000A));

        static long Cost(int end)
        {
            ChartSeries series = Series(0, string.Concat(Enumerable.Repeat($"a b{(char)end}", 8_000)), [1.0, 2.0, 3.0]);
            ChartSpace chart = Chart(ColumnPlot() with { Series = [series] }) with { Legend = RightLegend() };
            using var one = new ChartRendererTests();
            long before = GC.GetAllocatedBytesForCurrentThread();
            one.Paint(chart);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
