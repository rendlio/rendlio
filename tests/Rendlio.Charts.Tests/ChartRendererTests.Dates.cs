using System.Globalization;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5.2: a <c>c:dateAx</c> is a time scale — one slot a day, a month or a year, points where their dates are, and
/// labels at whole steps from the first of them.
/// </summary>
/// <remarks>
/// The table of steps is measured on more than a hundred of Excel's own date axes. The serials below are of the 1900 system:
/// 45292 is 1 January 2024.
/// </remarks>
public sealed partial class ChartRendererTests
{
    private const int January2024 = 45292;

    /// <summary>A point stands in the slot of its day, and the days without one keep their room.</summary>
    [Fact]
    public void Points_stand_where_their_dates_are()
    {
        IReadOnlyList<IrOp> ops = Paint(DatedChart([0, 1, 2, 9], [10.0, 20.0, 30.0, 15.0]));

        IrRect plot = PlotRect(ops);
        double day = plot.W / 10.0;
        Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Select(static seg => seg.Args[0])
            .ShouldBe([plot.X + (0.5 * day), plot.X + (1.5 * day), plot.X + (2.5 * day), plot.X + (9.5 * day)], 1e-6);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal));
    }

    /// <summary>Points are joined in the order of their dates, whatever order the cells have, and a label goes with its point.</summary>
    [Fact]
    public void Points_are_joined_in_the_order_of_their_dates()
    {
        ChartSpace chart = DatedChart([2, 0, 1], [30.0, 10.0, 20.0]);
        ChartSeries series = chart.PlotArea.Plots[0].Series[0] with
        {
            Labels = Off with { Points = [new PointLabel(0, Values)] },
        };
        chart = chart with { PlotArea = chart.PlotArea with { Plots = [chart.PlotArea.Plots[0] with { Series = [series] }] } };

        IReadOnlyList<IrOp> ops = Paint(chart);

        IrStrokePathOp line = Polylines(ops, Accent1).ShouldHaveSingleItem();
        line.Path.Select(static seg => seg.Args[0]).ShouldBeInOrder();
        line.Path.Select(static seg => seg.Args[1]).ShouldBeInOrder(SortDirection.Descending, "10, 20, 30 up the page");
        Text(ops, "30.00").XPt.ShouldBeGreaterThan(line.Path[2].Args[0], "the first cell's point is the last by date");
    }

    /// <summary>
    /// The axis counts in the widest unit that keeps its two nearest dates apart: days, months from 28 days on, years
    /// from 365 — or in what <c>c:baseTimeUnit</c> says.
    /// </summary>
    [Theory]
    [InlineData(new[] { 0, 27 }, null, 28)]
    [InlineData(new[] { 0, 31, 60 }, null, 3)]
    [InlineData(new[] { 0, 366, 1461 }, null, 5)]
    [InlineData(new[] { 0, 1, 40 }, TimeUnit.Months, 2)]
    public void A_date_axis_counts_in_the_unit_its_nearest_dates_leave(int[] days, TimeUnit? stated, int slots)
    {
        ChartSpace chart = DatedChart(days, [.. days.Select(static _ => 10.0)]);
        chart = chart with
        {
            PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { BaseTimeUnit = stated }, chart.PlotArea.Axes[1]] },
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        IrRect plot = PlotRect(ops);
        double[] xs = [.. Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Select(static seg => seg.Args[0])];
        (xs[0] - plot.X).ShouldBe(plot.W / slots / 2.0, 1e-6);
        (plot.X + plot.W - xs[^1]).ShouldBe(plot.W / slots / 2.0, 1e-6);
    }

    /// <summary>
    /// How far apart the labels stand follows from how many slots one of them set on end needs: a day, two, a week, a
    /// month, two months, then whole years.
    /// </summary>
    [Theory]
    [InlineData(1.0, 1, TimeUnit.Days)]
    [InlineData(1.1, 2, TimeUnit.Days)]
    [InlineData(2.1, 7, TimeUnit.Days)]
    [InlineData(4.1, 1, TimeUnit.Months)]
    [InlineData(30.0, 1, TimeUnit.Months)]
    [InlineData(30.1, 2, TimeUnit.Months)]
    [InlineData(47.1, 1, TimeUnit.Years)]
    [InlineData(366.0, 2, TimeUnit.Years)]
    public void An_axis_of_days_steps_by_whole_units(double needed, int count, TimeUnit unit)
    {
        DateAxis axis = DateAxis.Of(Axes()[0], [January2024, January2024 + 1], [], date1904: false).ShouldNotBeNull();

        axis.StepFor(needed).ShouldBe(new DateStep(count, unit));
    }

    /// <summary>Labels go on from the axis's own first date: the tenth of a month is followed by the tenth of the next.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Steps_go_from_the_axiss_own_first_date(bool date1904)
    {
        int tenth = January2024 + 9 - (date1904 ? 1462 : 0);
        DateAxis axis = DateAxis.Of(Axes()[0], [tenth, tenth + 1, tenth + 95], [], date1904).ShouldNotBeNull();

        axis.Marks(new DateStep(1, TimeUnit.Months), axis.Count - 1).Select(one => one.Serial - tenth)
            .ShouldBe([0.0, 31.0, 60.0, 91.0], "February 2024 has 29 days");
        axis.Marks(new DateStep(1, TimeUnit.Months), axis.Count - 1).Select(static one => one.Slot).ShouldBe([0, 31, 60, 91]);
    }

    /// <summary>
    /// Labels are level where 1.2 times the first one fits a step, slanted where 1.2 lines do, and on end otherwise; a
    /// step the file states is kept, and one label a step is drawn.
    /// </summary>
    [Theory]
    [InlineData(4, "d", 4, 0.0)]
    [InlineData(7, "yyyy\\-mm\\-dd", 7, -45.0)]
    [InlineData(20, "yyyy\\-mm\\-dd", 20, -90.0)]
    [InlineData(30, "yyyy\\-mm\\-dd", 15, -90.0)]
    public void Dates_are_turned_and_thinned_as_their_step_leaves_room(int days, string code, int labels, double turn)
    {
        IReadOnlyList<IrOp> ops = PaintIn(330.0, 240.0, DatedChart([.. Enumerable.Range(0, days)], [.. Enumerable.Repeat(10.0, days)], code));

        // A turned label is an outline: its glyphs are fills in the text's colour under the plot.
        IrRect plot = ops.OfType<IrFillRectOp>().First(static op => op.Rect.W != 330.0).Rect;
        int level = ops.OfType<IrTextOp>().Count(op => op.YBaselinePt > plot.Y + plot.H && op.XPt > plot.X);
        level.ShouldBe(turn == 0.0 ? labels : 0);
        double room = 240.0 + 20.0 - 6.5 - (plot.Y + plot.H) - UnderGap;
        if (turn == 0.0)
        {
            room.ShouldBe(Line10, 0.001);
            return;
        }

        const double widest = 46.67;
        double expected = turn == -90.0 ? widest : (widest + Line10) * Math.Sqrt(0.5);
        room.ShouldBe(expected, 1.0);
        Marks(ops, plot).ShouldBe(labels + 1);
    }

    /// <summary>§5.2's fallback: a date axis over names is an ordinary category axis, and W4017 says so.</summary>
    [Fact]
    public void A_date_axis_over_names_is_a_category_axis()
    {
        IReadOnlyList<ChartAxis> axes = [Axes()[0] with { Kind = AxisKind.Date }, Axes()[1]];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), axes));

        Text(ops, "cat1").ShouldNotBeNull();
        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.DateAxisTreatedAsCategory).ShouldBe(1);
        Status(report, Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>Two points of one date stand in one slot, and a date past the calendar's end is no point.</summary>
    [Fact]
    public void Two_points_of_one_date_share_its_slot()
    {
        IReadOnlyList<IrOp> ops = Paint(DatedChart([0, 0, 1, 3_000_000], [10.0, 20.0, 30.0, 40.0]));

        double[] xs = [.. Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Select(static seg => seg.Args[0])];
        xs.Length.ShouldBe(3);
        xs[1].ShouldBe(xs[0], 1e-9);
    }

    /// <summary>A few points over years of days have a label each: it is the points that must not stand closer than a point.</summary>
    [Fact]
    public void A_few_points_of_a_long_time_are_labelled_each()
    {
        ChartSpace chart = DatedChart([0, 1, 400, 800, 1200], [10.0, 20.0, 30.0, 15.0, 25.0]);
        ChartPlot plot = chart.PlotArea.Plots[0] with { Labels = Values };

        IReadOnlyList<IrOp> ops = Paint(chart with { PlotArea = chart.PlotArea with { Plots = [plot] } });

        ops.OfType<IrTextOp>().Count(static op => op.Unicode.EndsWith(".00", StringComparison.Ordinal)).ShouldBe(5);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>How many tick marks the axis under the plot has.</summary>
    private static int Marks(IReadOnlyList<IrOp> ops, IrRect plot) =>
        ops.OfType<IrLineOp>().Count(op => op.X1 == op.X2 && Math.Abs(op.Y2 - op.Y1) < 10.0 && Math.Abs(Math.Min(op.Y1, op.Y2) - plot.Y - plot.H) < 0.001);

    /// <summary>A line over dates, each so many days after 1 January 2024.</summary>
    private static ChartSpace DatedChart(int[] days, double[] values, string code = "d")
    {
        ChartSeries series = Series(0, "dated", values) with
        {
            Marker = NoMarker(),
            Categories = new DataRef(
                true,
                true,
                false,
                days.Length,
                code,
                [.. days.Select(static (day, at) => new CachePoint(at, January2024 + day, (January2024 + day).ToString(CultureInfo.InvariantCulture), null))]),
        };
        return Chart(LinePlot(series), [Axes()[0] with { Kind = AxisKind.Date }, Axes()[1]]);
    }
}
