using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5.2: a <c>c:dateAx</c> is a time scale — one slot a day, a month or a year, points where their dates are, and
/// labels at whole steps from the first of them.
/// </summary>
/// <remarks>
/// The table of steps is measured on some six hundred of Excel's own date axes. The serials below are of the 1900 system:
/// 45292 is 1 January 2024. A frame of 405.1 by 261.4 pt is what a chart of 400 by 250 pt has on Excel's page.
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
    /// Whether an axis of days writes days, months or years follows from how many there are for each label that would fit
    /// level, and its step from how many labels it has room for: one, two, then whole weeks, months or years.
    /// </summary>
    [Theory]
    [InlineData(30, 30, 3, 1, TimeUnit.Days)]
    [InlineData(31, 30, 3, 2, TimeUnit.Days)]
    [InlineData(61, 30, 5, 7, TimeUnit.Days)]
    [InlineData(211, 30, 15, 14, TimeUnit.Days)]
    [InlineData(149, 10, 10, 21, TimeUnit.Days)]
    [InlineData(150, 30, 10, 1, TimeUnit.Months)]
    [InlineData(310, 10, 2, 2, TimeUnit.Months)]
    [InlineData(364, 30, 2, 1, TimeUnit.Months)]
    [InlineData(365, 30, 2, 1, TimeUnit.Years)]
    [InlineData(800, 2, 2, 2, TimeUnit.Years)]
    public void An_axis_of_days_steps_by_whole_units(int days, int labels, int words, int count, TimeUnit unit)
    {
        DateAxis axis = DateAxis.Of(Axes()[0], [January2024, January2024 + 1, January2024 + days - 1], [], date1904: false).ShouldNotBeNull();

        axis.StepFor(axis.UnitFor(words), labels).ShouldBe(new DateStep(count, unit));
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
    /// Each step goes from the date before it, and from the last day of a month to a last day: what Excel wrote after an
    /// axis's own first date, years, months and days (31 December 2026, build 16.0.20625).
    /// </summary>
    [Theory]
    [InlineData("2023-01-28", 1, "2023-02-28 2023-03-31 2023-04-30 2023-05-31")]
    [InlineData("2023-01-29", 1, "2023-02-28 2023-03-31")]
    [InlineData("2023-01-30", 1, "2023-02-28 2023-03-31 2023-04-30")]
    [InlineData("2023-11-30", 1, "2023-12-31 2024-01-31 2024-02-29 2024-03-31")]
    [InlineData("2024-02-29", 2, "2024-04-30 2024-06-30 2024-08-31 2024-10-31 2024-12-31 2025-02-28")]
    [InlineData("2023-08-31", 2, "2023-10-31 2023-12-31 2024-02-29 2024-04-30")]
    [InlineData("2023-11-30", 3, "2024-02-29 2024-05-31 2024-08-31")]
    [InlineData("2023-02-28", 12, "2024-02-29 2025-02-28 2026-02-28 2027-02-28 2028-02-29")]
    [InlineData("2016-02-29", 12, "2017-02-28 2018-02-28 2019-02-28 2020-02-29")]
    public void The_last_day_of_a_month_is_followed_by_last_days(string first, int months, string then)
    {
        int begin = SerialOf(first);
        string[] dates = then.Split(' ');
        DateAxis axis = DateAxis.Of(Axes()[0], [begin, begin + 1, SerialOf(dates[^1])], [], date1904: false).ShouldNotBeNull();
        DateStep step = months % 12 == 0 ? new DateStep(months / 12, TimeUnit.Years) : new DateStep(months, TimeUnit.Months);

        axis.Marks(step, axis.Count - 1).Select(static one => (int)one.Serial).ShouldBe([begin, .. dates.Select(SerialOf)]);
    }

    /// <summary>
    /// An axis of months begins on the first of its first month and one of years on 1 January, whatever day the first point
    /// has: month ends are written `1/1`, `2/1`, `3/1`, and year ends `1/1/2015`, `1/1/2016` (measured).
    /// </summary>
    [Theory]
    [InlineData("2024-01-31 2024-02-29 2024-03-31", 1, "2024-01-01 2024-02-01 2024-03-01")]
    [InlineData("2023-01-31 2023-02-28 2023-07-31", 3, "2023-01-01 2023-04-01 2023-07-01")]
    [InlineData("2015-12-31 2016-12-31 2017-12-31", 12, "2015-01-01 2016-01-01 2017-01-01")]
    [InlineData("2005-05-10 2007-05-10 2010-05-10", 24, "2005-01-01 2007-01-01 2009-01-01")]
    public void An_axis_of_months_begins_on_the_first(string points, int months, string printed)
    {
        double[] dates = [.. points.Split(' ').Select(static date => (double)SerialOf(date))];
        DateAxis axis = DateAxis.Of(Axes()[0], dates, [], date1904: false).ShouldNotBeNull();
        DateStep step = months % 12 == 0 ? new DateStep(months / 12, TimeUnit.Years) : new DateStep(months, TimeUnit.Months);

        axis.FirstDay.ShouldBe(SerialOf(printed.Split(' ')[0]));
        axis.Marks(step, axis.Count - 1).Select(static one => (int)one.Serial).ShouldBe(printed.Split(' ').Select(SerialOf));
        axis.SlotOf(dates[0]).ShouldBe(0, "the point stands in the first slot all the same");
    }

    /// <summary>
    /// Twelve points on the fifteenth of their months: Excel writes `1-Jan-24` under the first, and it is that date whose
    /// width is asked — level in 537 pt of chart, slanted in 506.
    /// </summary>
    [Theory]
    [InlineData(506.3, false)]
    [InlineData(536.7, true)]
    public void Dates_in_mid_month_are_written_as_the_first(double width, bool level)
    {
        int[] days = [.. Enumerable.Range(1, 12).Select(static month => SerialOf($"2024-{month:00}-15") - January2024)];

        IReadOnlyList<IrOp> ops = PaintIn(width, 209.1, DatedChart(days, [30, 37, 44, 51, 33, 40, 47, 54, 36, 43, 50, 32], "d-mmm-yy"));

        ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => text.EndsWith("-24", StringComparison.Ordinal))
            .ShouldBe(level ? ["1-Jan-24", "1-Feb-24", "1-Mar-24", "1-Apr-24", "1-May-24", "1-Jun-24", "1-Jul-24", "1-Aug-24", "1-Sep-24", "1-Oct-24", "1-Nov-24", "1-Dec-24"] : []);
    }

    /// <summary>
    /// What Excel wrote under a line over so many days in Calibri of 10 pt: how many marks the axis has, and at what turn
    /// its dates stand (31 December 2026, build 16.0.20625). Shorter dates go on by weeks for longer, and what counts is one
    /// date for every axis, a Tuesday at the end of December: `31-May` and `Wednesday` are wider and settle nothing.
    /// </summary>
    [Theory]
    [InlineData(126, "dd/mm/yy", 19, -90.0)]
    [InlineData(133, "dd/mm/yy", 20, -90.0)]
    [InlineData(140, "dd/mm/yy", 5, 0.0)]
    [InlineData(147, "dd/mm/yy", 5, 0.0)]
    [InlineData(160, "d\\-mmm", 23, -90.0)]
    [InlineData(170, "d\\-mmm", 25, -90.0)]
    [InlineData(180, "d\\-mmm", 6, 0.0)]
    [InlineData(190, "d\\-mmm", 7, 0.0)]
    [InlineData(142, "dddd", 21, -90.0)]
    [InlineData(165, "dddd", 6, 0.0)]
    [InlineData(162, "d mmm", 24, -45.0)]
    [InlineData(175, "d mmm", 26, -45.0)]
    [InlineData(176, "d mmm", 13, 0.0)]
    public void Dates_are_as_far_apart_as_Excel_has_them(int days, string code, int marks, double turn)
    {
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, DatedChart(days, code));

        IrRect plot = PlotOf(ops);
        Marks(ops, plot).ShouldBe(marks);
        TurnUnder(ops, plot).ShouldBe(turn);
        Status(Report(), Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// The same in a chart of 360 by 240 pt: by twos, by weeks where six days would have the room, by months, by two of
    /// them and by years.
    /// </summary>
    [Theory]
    [InlineData(0, 16, 17, -90.0)]
    [InlineData(0, 31, 16, -45.0)]
    [InlineData(0, 85, 13, -45.0)]
    [InlineData(0, 90, 3, 0.0)]
    [InlineData(0, 800, 14, -45.0)]
    [InlineData(0, 900, 15, -45.0)]
    [InlineData(100, 2000, 6, -45.0)]
    public void Dates_in_a_smaller_chart_stand_as_Excel_has_them(int from, int days, int marks, double turn)
    {
        ChartSpace chart = DatedChart([.. Enumerable.Range(from, days)], [.. Enumerable.Repeat(10.0, days)], "yyyy\\-mm\\-dd");

        IReadOnlyList<IrOp> ops = PaintIn(360.0, 240.0, chart);

        IrRect plot = ops.OfType<IrFillRectOp>().First(static op => op.Rect.W != 360.0).Rect;
        Marks(ops, plot).ShouldBe(marks);
        TurnUnder(ops, plot).ShouldBe(turn);
    }

    /// <summary>
    /// Slanted dates want 1.2 × √2 lines each, and Excel gives an axis them where a step of one day less than its own would
    /// have that, or where its own has and the last label has as many days behind it as the others, but for one: over 106
    /// days a week apart, not over 107, again over 111 and 112, and not over 113. Months and years are asked as such,
    /// from the axis's first date on: from the 15th of January 517 days are seventeen months and 518 are eighteen.
    /// </summary>
    [Theory]
    [InlineData(0, 105, -45.0)]
    [InlineData(0, 106, -45.0)]
    [InlineData(0, 107, -90.0)]
    [InlineData(0, 110, -90.0)]
    [InlineData(0, 111, -45.0)]
    [InlineData(0, 112, -45.0)]
    [InlineData(0, 113, -90.0)]
    [InlineData(0, 116, -90.0)]
    [InlineData(0, 119, -45.0)]
    [InlineData(0, 120, -90.0)]
    [InlineData(0, 517, -45.0)]
    [InlineData(0, 520, -90.0)]
    [InlineData(14, 517, -45.0)]
    [InlineData(14, 518, -90.0)]
    [InlineData(30, 515, -45.0)]
    [InlineData(30, 517, -90.0)]
    [InlineData(0, 1060, -45.0)]
    [InlineData(0, 1075, -90.0)]
    [InlineData(0, 6200, -45.0)]
    [InlineData(0, 6215, -90.0)]
    public void Dates_are_slanted_over_as_many_days_as_Excel_slants_them(int from, int days, double turn)
    {
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, DatedChart([.. Enumerable.Range(from, days)], [.. Enumerable.Repeat(10.0, days)], "d\\-mmm"));

        TurnUnder(ops, PlotOf(ops)).ShouldBe(turn);
        Status(Report(), Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A step the file states is asked by the number of its labels alone: over a hundred days a stated week is slanted, and
    /// over thirty-one days two stated days are on end, where two that Excel found itself are slanted.
    /// </summary>
    [Theory]
    [InlineData(31, 2, -90.0)]
    [InlineData(31, null, -45.0)]
    [InlineData(31, 3, -45.0)]
    [InlineData(100, 7, -45.0)]
    [InlineData(110, 7, -90.0)]
    public void Dates_at_a_stated_step_are_turned_by_their_number(int days, int? step, double turn)
    {
        ChartSpace chart = DatedChart(days, "yyyy\\-mm\\-dd");
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { MajorUnit = step, MajorTimeUnit = TimeUnit.Days }, chart.PlotArea.Axes[1]] } };

        IReadOnlyList<IrOp> ops = PaintIn(360.0, 240.0, chart);

        TurnUnder(ops, ops.OfType<IrFillRectOp>().First(static op => op.Rect.W != 360.0).Rect).ShouldBe(turn);
    }

    /// <summary>A value axis that crosses at a number no calendar has stands at the end of the dates that is nearer to it.</summary>
    [Theory]
    [InlineData(-1e300, TimeUnit.Days, 0.0)]
    [InlineData(-1e9, TimeUnit.Months, 0.0)]
    [InlineData(1e300, TimeUnit.Days, 1.0)]
    [InlineData(1e9, TimeUnit.Months, 1.0)]
    public void An_axis_crossing_on_no_date_stands_at_the_nearer_end(double at, TimeUnit unit, double share)
    {
        ChartSpace chart = DatedChart(90, "d");
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { BaseTimeUnit = unit }, chart.PlotArea.Axes[1] with { CrossesAt = at }] } };

        IReadOnlyList<IrOp> ops = Paint(chart);

        IrRect plot = PlotOf(ops);
        IrTextOp zero = Text(ops, "0");
        (zero.XPt < plot.X + (plot.W / 2.0)).ShouldBe(share == 0.0);
    }

    /// <summary>
    /// A label narrower than a line needs no more than its own width: Excel numbered sixty days one by one, though the
    /// longer numbers then touch, and seventy-five every second.
    /// </summary>
    [Theory]
    [InlineData(60, 61)]
    [InlineData(75, 38)]
    public void Short_dates_stand_as_near_as_the_first_one_allows(int days, int marks)
    {
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, DatedChart(days, "d"));

        Marks(ops, PlotOf(ops)).ShouldBe(marks);
        TurnUnder(ops, PlotOf(ops)).ShouldBe(0.0);
    }

    /// <summary>
    /// Where the words of the first date fit a step the dates are level, each over as many lines as its own words need: a
    /// hundred days are written every seventh, "1 Jan" over "2024", and later "29", "Jan" and "2024".
    /// </summary>
    [Fact]
    public void Dates_of_several_words_stand_over_lines()
    {
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, DatedChart(100, "d mmm yyyy"));

        IrRect plot = PlotOf(ops);
        string[][] labels =
        [
            .. ops.OfType<IrTextOp>()
                .Where(op => op.YBaselinePt > plot.Y + plot.H + 5.0 && op.XPt > plot.X - 10.0)
                .GroupBy(op => (int)((op.XPt + (Advance(op) / 2.0) - plot.X) / (7.0 * plot.W / 100.0)))
                .Select(static label => label.OrderBy(static op => op.YBaselinePt).Select(static op => op.Unicode).ToArray()),
        ];
        labels.Length.ShouldBe(15);
        labels[0].ShouldBe(["1 Jan", "2024"]);
        labels[4].ShouldBe(["29", "Jan", "2024"]);
        (281.4 - 6.5 - (plot.Y + plot.H) - UnderGap).ShouldBe(3.0 * Line10, 0.001, "the room of the highest");
        Status(Report(), Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A line of a level date is as long as the axis divided by the number of its labels: over 176 days the thirteenth has
    /// eight days left, so there are 28.3 pt for "12 Feb" and not the 29.3 pt of a fortnight for "11 Mar" (what Excel wrote
    /// in Calibri of 10 pt on 31 December 2026, build 16.0.20625).
    /// </summary>
    [Theory]
    [InlineData(176, "d mmm", null, "1 Jan|15 Jan|29 Jan|12 Feb|26 Feb|11|25|8 Apr|22 Apr|6 May|20|3 Jun|17 Jun")]
    [InlineData(14, "d mmm yyyy", 0.0, "1 Jan|2 Jan|3 Jan|4 Jan|5 Jan|6 Jan|7 Jan|8 Jan|9 Jan|10 Jan|11 Jan|12 Jan|13 Jan|14 Jan")]
    public void Level_dates_share_the_axis_between_them(int days, string code, double? turn, string firstLines)
    {
        ChartSpace chart = DatedChart(days, code);
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, turn is { } stated ? Turned(chart, stated) : chart);

        IrRect plot = PlotOf(ops);
        IrTextOp[] under = [.. ops.OfType<IrTextOp>().Where(op => op.YBaselinePt > plot.Y + plot.H + 5.0)];
        double first = under.Min(static op => op.YBaselinePt);
        string.Join('|', under.Where(op => op.YBaselinePt < first + 1.0).OrderBy(static op => op.XPt).Select(static op => op.Unicode)).ShouldBe(firstLines);
    }

    /// <summary>
    /// Where the first date's words fit a step and another's do not — "May" is wider than "Jan" — Excel prints the dates
    /// over each other. They are set over lines, and the report says so.
    /// </summary>
    [Fact]
    public void Dates_with_a_word_too_long_are_set_over_lines_and_named()
    {
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, DatedChart(150, "d mmm"));

        ops.OfType<IrTextOp>().ShouldContain(static op => op.Unicode == "May");
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Approximated);
        report.Features.Single(static entry => entry.Id == Features.F_CHT_DateAxis).Detail.ShouldNotBeNull().ShouldContain("over each other");
    }

    /// <summary>
    /// A turn the file states is kept, and how far apart the dates stand follows from what one needs at it: what Excel wrote
    /// under a line over so many days in Calibri of 10 pt (31 December 2026, build 16.0.20625). Level it is the widest word
    /// of a date, slanted its line or its first word's box, and on end a line — or one for each of its words, where a day or a
    /// month alone would have room for two or three: over fifteen days in two words every second has a date, over sixteen
    /// each one.
    /// </summary>
    [Theory]
    [InlineData(120, "d\\-mmm", -90.0, 18)]
    [InlineData(150, "d\\-mmm", -90.0, 22)]
    [InlineData(175, "d\\-mmm", -90.0, 26)]
    [InlineData(200, "d\\-mmm", -90.0, 15)]
    [InlineData(440, "d\\-mmm", -90.0, 21)]
    [InlineData(455, "d\\-mmm", -90.0, 15)]
    [InlineData(470, "d\\-mmm", -90.0, 16)]
    [InlineData(104, "d\\-mmm", -45.0, 15)]
    [InlineData(107, "d\\-mmm", -45.0, 8)]
    [InlineData(111, "d\\-mmm", -45.0, 16)]
    [InlineData(113, "d\\-mmm", -45.0, 9)]
    [InlineData(118, "d\\-mmm", -45.0, 17)]
    [InlineData(120, "d\\-mmm", -45.0, 9)]
    [InlineData(120, "d\\-mmm", 0.0, 9)]
    [InlineData(13, "d mmm", -90.0, 7)]
    [InlineData(15, "d mmm", -90.0, 8)]
    [InlineData(16, "d mmm", -90.0, 17)]
    [InlineData(360, "d mmm", -90.0, 12)]
    [InlineData(380, "d mmm", -90.0, 7)]
    [InlineData(440, "d mmm", -90.0, 8)]
    [InlineData(460, "d mmm", -90.0, 16)]
    [InlineData(500, "d mmm", -90.0, 17)]
    [InlineData(170, "d mmm", -45.0, 25)]
    [InlineData(180, "d mmm", -45.0, 13)]
    [InlineData(200, "d mmm", -45.0, 7)]
    [InlineData(8, "d mmm yyyy", -90.0, 9)]
    [InlineData(9, "d mmm yyyy", -90.0, 5)]
    [InlineData(11, "d mmm yyyy", -90.0, 12)]
    [InlineData(13, "d mmm yyyy", -90.0, 7)]
    [InlineData(16, "d mmm yyyy", -90.0, 17)]
    [InlineData(240, "d mmm yyyy", -90.0, 8)]
    [InlineData(270, "d mmm yyyy", -90.0, 5)]
    [InlineData(330, "d mmm yyyy", -90.0, 11)]
    [InlineData(390, "d mmm yyyy", -90.0, 7)]
    [InlineData(14, "d mmm yyyy", 0.0, 15)]
    [InlineData(16, "d mmm yyyy", 0.0, 9)]
    [InlineData(100, "d mmm yyyy", 0.0, 15)]
    [InlineData(120, "d mmm yyyy", 0.0, 9)]
    [InlineData(55, "d", 0.0, 56)]
    [InlineData(75, "d", 0.0, 38)]
    public void A_stated_turn_settles_the_step(int days, string code, double turn, int marks)
    {
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, Turned(DatedChart(days, code), turn));

        Marks(ops, PlotOf(ops)).ShouldBe(marks);
        TurnUnder(ops, PlotOf(ops)).ShouldBe(turn);
        Status(Report(), Features.F_CHT_DateAxis).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>At any other turn the lines stand as much closer as it is steeper, either way round; and a single digit is as narrow as its box.</summary>
    [Theory]
    [InlineData(130, "d\\-mmm", -60.0, 19)]
    [InlineData(135, "d\\-mmm", -60.0, 10)]
    [InlineData(140, "d\\-mmm", -60.0, 21)]
    [InlineData(140, "d\\-mmm", 60.0, 21)]
    [InlineData(35, "d", -45.0, 18)]
    [InlineData(45, "d", -45.0, 23)]
    [InlineData(55, "d", -45.0, 8)]
    public void A_steeper_turn_takes_more_dates(int days, string code, double turn, int marks)
    {
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, Turned(DatedChart(days, code), turn));

        Marks(ops, PlotOf(ops)).ShouldBe(marks);
    }

    /// <summary>The same where every slot is a month or a year: thirteen months in two words, and nine years in three, are written every second.</summary>
    [Theory]
    [InlineData(12, 1, "mmm yy", -90.0, 13)]
    [InlineData(13, 1, "mmm yy", -90.0, 7)]
    [InlineData(15, 1, "mmm yy", -90.0, 8)]
    [InlineData(16, 1, "mmm yy", -90.0, 17)]
    [InlineData(8, 12, "d mmm yyyy", -90.0, 9)]
    [InlineData(9, 12, "d mmm yyyy", -90.0, 5)]
    [InlineData(11, 12, "d mmm yyyy", -90.0, 12)]
    [InlineData(13, 12, "d mmm yyyy", -90.0, 7)]
    [InlineData(16, 12, "d mmm yyyy", -90.0, 17)]
    [InlineData(16, 12, "yyyy", -45.0, 17)]
    [InlineData(18, 12, "yyyy", -45.0, 10)]
    public void Months_and_years_at_a_stated_turn_stand_as_Excel_has_them(int count, int months, string code, double turn, int marks)
    {
        var first = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        int[] days = [.. Enumerable.Range(0, count).Select(at => (first.AddMonths(at * months) - new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)).Days)];
        ChartSpace chart = DatedChart(days, [.. days.Select(static _ => 10.0)], code);

        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, Turned(chart, turn));

        Marks(ops, PlotOf(ops)).ShouldBe(marks);
        TurnUnder(ops, PlotOf(ops)).ShouldBe(turn);
    }

    /// <summary>The date that settles days, months or years is the same day in a workbook of 1904.</summary>
    [Fact]
    public void One_date_settles_the_unit_in_either_calendar()
    {
        double[] days = [January2024, January2024 + 1];
        double sample = DateAxis.Of(Axes()[0], days, [], date1904: false).ShouldNotBeNull().Sample;

        DateTime.FromOADate(sample).ShouldSatisfyAllConditions(
            static day => day.DayOfWeek.ShouldBe(DayOfWeek.Tuesday),
            static day => (day.Month, day.Day).ShouldBe((12, 31)));
        DateAxis.Of(Axes()[0], days, [], date1904: true).ShouldNotBeNull().Sample.ShouldBe(sample - 1462.0);
    }

    /// <summary>
    /// Beside horizontal bars a date counts a line for each of its words when the axis chooses between days and months,
    /// and steps by one line: two weeks, three, or months, as Excel's.
    /// </summary>
    [Theory]
    [InlineData(130, "mmm yy", 10, "May 24")]
    [InlineData(150, "mmm yy", 5, "May 24")]
    [InlineData(245, "d\\-mmm", 12, "19-Aug")]
    [InlineData(275, "d\\-mmm", 10, "1-Oct")]
    public void Dates_beside_bars_step_by_their_lines(int days, string code, int labels, string last)
    {
        ChartSpace chart = DatedChart(days, code);
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = chart.PlotArea.Plots[0].Series };
        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, chart with { PlotArea = chart.PlotArea with { Plots = [bars] } });

        IrRect plot = PlotOf(ops);
        IrTextOp[] dates = [.. ops.OfType<IrTextOp>().Where(op => op.XPt < plot.X && op.YBaselinePt < plot.Y + plot.H + 5.0)];
        dates.Length.ShouldBe(labels);
        dates.MinBy(static op => op.YBaselinePt).ShouldNotBeNull().Unicode.ShouldBe(last);
    }

    /// <summary>
    /// Where the points stand on the marks the last level date keeps its half beside the plot, as Excel's does; between
    /// the marks, and on end, a date keeps nothing there.
    /// </summary>
    [Theory]
    [InlineData(75, CrossBetween.MidCat, true)]
    [InlineData(75, CrossBetween.Between, false)]
    [InlineData(150, CrossBetween.MidCat, false)]
    public void The_last_level_date_on_a_mark_keeps_its_half(int days, CrossBetween between, bool kept)
    {
        ChartSpace chart = DatedChart(days, "d\\-mmm");
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0], chart.PlotArea.Axes[1] with { CrossBetween = between }] } };

        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, chart);

        IrRect plot = PlotOf(ops);
        double half = kept ? Advance(Text(ops, "11-Mar")) / 2.0 : 0.0;
        TurnUnder(ops, plot).ShouldBe(days == 150 ? -90.0 : 0.0);
        (415.1 - 11.0 - half).ShouldBe(plot.X + plot.W, 0.001);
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

    /// <summary><c>c:min</c> and <c>c:max</c> are dates and end the axis, before the first point as after the last.</summary>
    [Theory]
    [InlineData(-3, null, 13, 3)]
    [InlineData(null, 13, 14, 0)]
    [InlineData(-3, 13, 17, 3)]
    public void A_date_axis_ends_where_the_file_says(int? min, int? max, int slots, int first)
    {
        ChartSpace chart = OnDates(
            DatedChart([0, 1, 2, 9], [10.0, 20.0, 30.0, 15.0]),
            axis => axis with { Scaling = new AxisScaling(January2024 + min, January2024 + max, null, false) });

        IReadOnlyList<IrOp> ops = Paint(chart);

        IrRect plot = PlotRect(ops);
        double day = plot.W / slots;
        Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Select(seg => ((seg.Args[0] - plot.X) / day) - first)
            .ShouldBe([0.5, 1.5, 2.5, 9.5], 1e-6);
    }

    /// <summary>A step the file states goes by the unit it states: every month over an axis of days, and not every day.</summary>
    [Theory]
    [InlineData(1.0, TimeUnit.Months, "1-Jan 1-Feb 1-Mar")]
    [InlineData(2.0, TimeUnit.Months, "1-Jan 1-Mar")]
    [InlineData(45.0, TimeUnit.Days, "1-Jan 15-Feb 31-Mar")]
    public void A_stated_step_goes_by_its_own_unit(double count, TimeUnit unit, string printed)
    {
        ChartSpace chart = OnDates(DatedChart(91, "d-mmm"), axis => axis with { MajorUnit = count, MajorTimeUnit = unit });

        IReadOnlyList<IrOp> ops = PaintIn(405.1, 261.4, chart);

        ops.OfType<IrTextOp>().Where(static op => op.Unicode.Contains('-', StringComparison.Ordinal)).OrderBy(static op => op.XPt).Select(static op => op.Unicode)
            .ShouldBe(printed.Split(' '));
    }

    /// <summary>
    /// A step so short that its marks are nearer than a point has no more marks than the axis has points: a day over
    /// thirty years.
    /// </summary>
    [Fact]
    public void Marks_nearer_than_a_point_are_one()
    {
        ChartSpace chart = OnDates(DatedChart([0, 1, 10_957], [10.0, 20.0, 30.0]), static axis => axis with { MajorUnit = 1.0, MajorTimeUnit = TimeUnit.Days });

        IReadOnlyList<IrOp> ops = Paint(chart);

        IrRect plot = PlotRect(ops);
        Marks(ops, plot).ShouldBeInRange((int)(plot.W / 2.0), (int)plot.W + 1);
    }

    /// <summary>What the file says of one point goes with it to the place of its date: its colour, and the text of its cell.</summary>
    [Fact]
    public void A_points_own_look_and_words_go_with_its_date()
    {
        ChartSpace chart = DatedChart([2, 0, 1], [30.0, 10.0, 20.0]);
        ChartSeries series = chart.PlotArea.Plots[0].Series[0] with
        {
            Marker = null,
            Points = [new DataPoint(0, Solid(Rgba.FromRgb(1, 2, 3)), Line: null, Marker: null, Explosion: null)],
            Labels = Off with { ShowRange = true },
            LabelRange = Texts("last", "first", "middle"),
        };
        chart = chart with { PlotArea = chart.PlotArea with { Plots = [ColumnPlot() with { Series = [series] }] } };

        IReadOnlyList<IrOp> ops = Paint(chart);

        IrRect own = Rects(ops, 0x010203FFu).ShouldHaveSingleItem();
        IrRect[] others = Rects(ops, Accent1);
        others.Length.ShouldBe(2);
        others.ShouldAllBe(other => other.X < own.X && other.H < own.H, "the first cell's bar is the last by date, and the highest");
        ops.OfType<IrTextOp>().Where(static op => op.Unicode is "first" or "middle" or "last").OrderBy(static op => op.XPt).Select(static op => op.Unicode)
            .ShouldBe(["first", "middle", "last"]);
    }

    /// <summary>§3.5: on a date axis a scatter's x is a date, and the axis goes on for one past the last category.</summary>
    [Fact]
    public void A_scatters_x_is_a_date_on_a_date_axis()
    {
        ChartSpace chart = DatedChart([0, 1, 2, 3], [10.0, 20.0, 30.0, 15.0]);
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(1, [January2024 + 1, January2024 + 7], [12, 18], Symbol("square"))) with { AxisIds = [1, 2] };
        chart = chart with { PlotArea = chart.PlotArea with { Plots = [chart.PlotArea.Plots[0], scatter] } };

        ChartPlan plan = Plan(chart).ShouldNotBeNull();

        IrRect plot = PlotRect(Ops(plan));
        double day = plot.W / 8.0;
        MarkerCentres(plan).Select(static centre => centre.X).ShouldBe([plot.X + (1.5 * day), plot.X + (7.5 * day)], 0.001);
    }

    /// <summary>The chart with something else on its date axis.</summary>
    private static ChartSpace OnDates(ChartSpace chart, Func<ChartAxis, ChartAxis> change) => chart with
    {
        PlotArea = chart.PlotArea with { Axes = [change(chart.PlotArea.Axes[0]), chart.PlotArea.Axes[1]] },
    };

    /// <summary>A date's number in the 1900 system.</summary>
    private static int SerialOf(string date) =>
        DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber - new DateOnly(1899, 12, 30).DayNumber;

    /// <summary>How many tick marks the axis under the plot has.</summary>
    private static int Marks(IReadOnlyList<IrOp> ops, IrRect plot) =>
        ops.OfType<IrLineOp>().Count(op => op.X1 == op.X2 && Math.Abs(op.Y2 - op.Y1) < 10.0 && Math.Abs(Math.Min(op.Y1, op.Y2) - plot.Y - plot.H) < 0.001);

    /// <summary>How the dates under the plot are turned, from the first of them: an outline is as wide as high at 45°.</summary>
    private static double TurnUnder(IReadOnlyList<IrOp> ops, IrRect plot)
    {
        IrFillPathOp[] turned = [.. ops.OfType<IrFillPathOp>().Where(op => op.Path.All(seg => seg.Cmd == 'Z' || seg.Args[^1] > plot.Y + plot.H))];
        if (turned.Length == 0)
        {
            return 0.0;
        }

        double[] xs = [.. turned[0].Path.Where(static seg => seg.Cmd != 'Z').Select(static seg => seg.Args[^2])];
        double[] ys = [.. turned[0].Path.Where(static seg => seg.Cmd != 'Z').Select(static seg => seg.Args[^1])];
        return xs.Max() - xs.Min() < 0.7 * (ys.Max() - ys.Min()) ? -90.0 : -45.0;
    }

    /// <summary>The chart with the labels under it at a turn that the file states.</summary>
    private static ChartSpace Turned(ChartSpace chart, double turn) => chart with
    {
        PlotArea = chart.PlotArea with
        {
            Axes = [chart.PlotArea.Axes[0] with { TxPr = new TextProps(null, null, null, null, null, turn, false, false) }, chart.PlotArea.Axes[1]],
        },
    };

    /// <summary>A line over so many days on end.</summary>
    private static ChartSpace DatedChart(int days, string code) =>
        DatedChart([.. Enumerable.Range(0, days)], [.. Enumerable.Repeat(10.0, days)], code);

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
