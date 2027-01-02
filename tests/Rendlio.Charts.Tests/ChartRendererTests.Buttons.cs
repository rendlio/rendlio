using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §4.10 on hand-built charts: a pivot chart whose fields the workbook does not name says so, and no number of
/// buttons in no room ends the conversion. Where they stand is <see cref="PivotButtonsFixtureTests"/>' business.
/// </summary>
public sealed partial class ChartRendererTests
{
    private static readonly PivotChart AllButtons = new("[a.xlsx]One!p1", Filters: true, Categories: true, Values: true, Series: true, Visible: true);

    [Fact]
    public void Field_buttons_that_nothing_names_are_told_and_not_drawn()
    {
        ChartSpace chart = Chart(ColumnPlot()) with { Legend = RightLegend() };
        int without = Paint(chart).Count;

        Paint(chart with { Pivot = AllButtons with { Visible = false } }).Count.ShouldBe(without);
        Report().Features.ShouldNotContain(static entry => entry.Id == Features.F_CHT_Other);

        Paint(chart with { Pivot = AllButtons }).Count.ShouldBe(without);
        Status(Report(), Features.F_CHT_Other).ShouldBe(FeatureStatus.Approximated);

        IReadOnlyList<IrOp> Paint(ChartSpace one) => Plan(one).ShouldNotBeNull().Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));
    }

    /// <summary>The button and the legend under it both stand in the place that the legend's layout states, also without a size.</summary>
    [Fact]
    public void The_button_over_a_legend_begins_at_the_corner_the_legend_states()
    {
        ChartSpace chart = Chart(ColumnPlot()) with
        {
            Legend = RightLegend() with { Layout = new ManualLayout(null, 0.5, 0.4, null, null, LayoutMode.Edge, LayoutMode.Edge, null, null) },
            Pivot = AllButtons with { Fields = new PivotFieldNames([], [], [new PivotFieldName("Ship", Filtered: false)], []) },
        };

        IrFillRectOp button = Plan(chart).ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300))
            .OfType<IrFillRectOp>()
            .Where(static fill => fill.Rect.H == ChartDefaults.ButtonHeightPt)
            .ShouldHaveSingleItem();

        button.Rect.X.ShouldBe(10.0 + (0.5 * 360.0), 0.01);
        button.Rect.Y.ShouldBe(20.0 + (0.4 * 240.0) + ChartDefaults.ButtonPixelPt, 0.01);
    }

    /// <summary>
    /// The categories of a pivot chart have a level of names for each of its row fields. Where they are shown and have more
    /// levels than are drawn, the report says that the outer ones are missing.
    /// </summary>
    [Theory]
    [InlineData("axis", Features.F_CHT_AxisCategory, FeatureStatus.Approximated)]
    [InlineData("no axis", Features.F_CHT_AxisCategory, FeatureStatus.Rendered)]
    [InlineData("most levels", Features.F_CHT_AxisCategory, FeatureStatus.Rendered)]
    [InlineData("pie", Features.F_CHT_Legend, FeatureStatus.Approximated)]
    public void Names_of_categories_on_outer_levels_are_told_where_they_are_missing(string chart, string feature, FeatureStatus said)
    {
        ChartSeries series = chart == "pie" ? PieSeries(0, "s", [1.0, 2.0]) : Series(0, "s", [1.0, 2.0]);
        int levels = ChartDefaults.MaxOuterLevels + (chart == "most levels" ? 1 : 2);
        series = series with { Categories = Levels(2, [.. Enumerable.Repeat<(int, string)[]>([(0, "one"), (1, "two")], levels)]) };
        ChartAxis[] axes = [Axes()[0] with { Deleted = chart == "no axis" }, Axes()[1]];

        Plan(chart == "pie" ? Chart(PiePlot(series)) with { Legend = RightLegend() } : Chart(ColumnPlot() with { Series = [series] }, axes)).ShouldNotBeNull();

        FeatureEntry? entry = Report().Features.SingleOrDefault(one => one.Id == feature);
        (entry?.Status).ShouldBe(said);
        (entry?.Detail?.Contains(ChartPlanBuilder.OuterLevelsDetail, StringComparison.Ordinal) ?? false).ShouldBe(said == FeatureStatus.Approximated);
    }

    /// <summary>As many buttons as a chart can have, in every kind of chart that has them, down to charts of four points.</summary>
    [Theory]
    [InlineData("column")]
    [InlineData("bar")]
    [InlineData("pie")]
    public void Buttons_in_a_chart_without_room_for_them_end_nothing(string family)
    {
        PivotFieldName[] names = [.. Enumerable.Range(0, 64).Select(static n => new PivotFieldName(n % 3 == 0 ? string.Empty : new string('W', n * 4), n % 2 == 0))];
        ChartPlot plot = family switch
        {
            "bar" => ColumnPlot() with { BarDir = BarDirection.Bar },
            "pie" => PiePlot(PieSeries(0, "s", [1.0, 2.0, 3.0])),
            _ => ColumnPlot(),
        };
        ChartSpace chart = Chart(plot) with
        {
            Legend = RightLegend(),
            Pivot = AllButtons with { Fields = new PivotFieldNames(names, names, names, names) },
        };

        foreach (double size in new[] { 4.0, 20.0, 60.0, 400.0 })
        {
            ChartPlan plan = ChartRenderer.Plan(chart, new IrRect(0, 0, size, size), Context(), ReportLocation.ForObject("Sheet1", "Chart 1")).ShouldNotBeNull();

            foreach (IrFillRectOp fill in plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, size, size)).OfType<IrFillRectOp>())
            {
                double.IsFinite(fill.Rect.X + fill.Rect.Y + fill.Rect.W + fill.Rect.H).ShouldBeTrue();
                fill.Rect.W.ShouldBeGreaterThanOrEqualTo(0.0);
                fill.Rect.H.ShouldBeGreaterThanOrEqualTo(0.0);
            }
        }
    }
}
