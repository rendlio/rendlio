using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §9.3 and §9.4: the axis a group gives its sparklines — shared ends, stated ends, the date axis,
/// right to left — and what cells without a number and hidden cells come to.
/// </summary>
/// <remarks>
/// Over <c>spec/fixtures/CF/sparkline-axes</c>, which Excel has printed; the cases beside it are read off
/// the sheets <c>SpGroup</c> to <c>SpHide</c> of <c>tools/oracle-probe/fs04-cf-paint-author.py</c>.
/// </remarks>
public sealed class SparklineAxisTests
{
    private const double Tolerance = 1e-9;

    /// <summary>Where the axis of values from 20 to 45 begins that does not take in zero: 1 % of its height below 20.</summary>
    private const double LowWithRoom = 20d - (25d / 99d);

    private static readonly CellValue Na = new CellValue.Error(CellError.NA);

    /// <summary>A group that is there for being the last one of its sheet, with no chart that could be asked about.</summary>
    private static SparklineGroup Follower => SparklineProbe.Group(SparklineType.Line) with { Sparklines = [] };

    private static readonly Rgba Series = Rgba.FromRgb(0x1F, 0x77, 0xB4);
    private static readonly Rgba Negative = Rgba.FromRgb(0xD6, 0x27, 0x28);
    private static readonly Rgba First = Rgba.FromRgb(0x2C, 0xA0, 0x2C);
    private static readonly Rgba Last = Rgba.FromRgb(0xFF, 0x7F, 0x0E);
    private static readonly Rgba High = Rgba.FromRgb(0x17, 0xBE, 0xCF);

    private static readonly IrRect Plot = SparklineBox.PlotArea(SparklineProbe.Box);

    private static readonly Dictionary<string, IReadOnlyList<IrOp>> Fixture =
        SparklineProbe.Drawn(CfFixtureNames.SparklineAxes).ToDictionary(static entry => entry.Host, static entry => entry.Ops);

    [Fact]
    public void A_shared_axis_runs_from_the_lowest_to_the_highest_value_of_the_group()
    {
        // The values are 20 to 80 and -10 to 25, so both charts run from -10 to 80 and both show zero.
        Heights("I1").ShouldBe(Fractions(-10d, 80d, 20d, 40d, 60d, 80d, 50d, 30d), Tolerance);
        Heights("I2").ShouldBe(Fractions(-10d, 80d, -5d, 5d, 10d, 25d, 15d, -10d), Tolerance);
        foreach (string host in new[] { "I1", "I2" })
        {
            Up(Fixture[host].OfType<IrLineOp>().ShouldHaveSingleItem().Y1).ShouldBe(10d / 90d, Tolerance);
        }
    }

    [Fact]
    public void One_end_can_be_shared_and_the_other_the_charts_own()
    {
        // Only the upper end is the group's, 80. The first chart's lower end is its own 20, with the
        // hundredth of the height every own end above zero has, and the second's its own -10.
        IReadOnlyList<IrFillRectOp> upper = Bars("J1");
        upper.Count.ShouldBe(6);
        Tall(upper[0]).ShouldBe(0.01, 1e-6);
        Tall(upper[3]).ShouldBe(1d, Tolerance);

        IReadOnlyList<IrFillRectOp> lower = Bars("J2");
        Up(lower[3].Rect.Y).ShouldBe(35d / 90d, Tolerance);
        Up(lower[5].Rect.Y + lower[5].Rect.H).ShouldBe(0d, Tolerance);
        lower[5].Rgba.ShouldBe(Negative.Value);
    }

    [Fact]
    public void One_shared_end_takes_in_zero_where_the_values_stand_on_a_sheet_behind()
    {
        // Measured: 20 to 80 on another sheet, and blank cells count as zero. Excel's axis runs from 0, and of
        // the same numbers beside the chart it runs from 20.
        Bars("I17").Select(Tall).ShouldBe([0.25, 0.5, 0.75, 1d, 0.625, 0.375], Tolerance);
        Up(Fixture["I17"].OfType<IrLineOp>().ShouldHaveSingleItem().Y1).ShouldBe(0d, Tolerance);
        Tall(Bars("J17")[0]).ShouldBe(0.01, 1e-6);
        Fixture["J17"].OfType<IrLineOp>().ShouldBeEmpty();

        // The mirror of it at the upper end.
        Bars("I18").Select(Tall).ShouldBe([0.25, 0.5, 0.75, 1d, 0.625, 0.375], Tolerance);
        Up(Fixture["I18"].OfType<IrLineOp>().ShouldHaveSingleItem().Y1).ShouldBe(1d, Tolerance);
        Tall(Bars("J18")[0]).ShouldBe(0.01, 1e-6);
        Fixture["J18"].OfType<IrLineOp>().ShouldBeEmpty();

        // A chart without any value draws nothing, and leaves the axis of the others as it is.
        Tall(Bars("K17")[0]).ShouldBe(0.25, Tolerance);
        Fixture["L17"].ShouldBeEmpty();
    }

    [Theory]

    // * marks a chart whose values stand on its own sheet, N holds #N/A alone. Read off Excel's own export, of
    // groups that another one follows on their sheet.
    [InlineData("P", true)]
    [InlineData("P*", false)]
    [InlineData("P,P*", true)]
    [InlineData("P*,P", true)]
    [InlineData("N,P", true)]
    [InlineData("P,N", true)]
    public void One_chart_with_values_of_another_sheet_is_enough_for_its_group(string charts, bool zero)
    {
        Sheet own = CfSheet.Of(("A1", new CellValue.Number(20d)), ("B1", new CellValue.Number(45d)), ("A2", Na), ("B2", Na));
        Sheet other = own with { Name = "Other" };
        SparklineGroup group = SparklineProbe.Group(SparklineType.Column) with
        {
            EmptyCells = SparklineEmptyCells.Zero,
            MinAxis = SparklineAxisEnd.Group,
            Sparklines =
            [
                .. charts.Split(',').Select(static (chart, at) => new Sparkline(
                    new CellRef(at + 1, 8),
                    chart.EndsWith('*') ? null : "Other",
                    chart[0] == 'P' ? Range(1, 1, 1, 2) : Range(2, 1, 2, 2),
                    "A1:B1")),
            ],
        };
        Low(group).ShouldBe(zero ? 0d : LowWithRoom, Tolerance);

        // Not where both ends are shared, nor where a blank cell is no value; and as well where the other end is stated.
        Low(group with { MaxAxis = SparklineAxisEnd.Group }).ShouldBe(LowWithRoom, Tolerance);
        Low(group with { EmptyCells = SparklineEmptyCells.Gap }).ShouldBe(LowWithRoom, Tolerance);
        Low(group with { EmptyCells = SparklineEmptyCells.Span }).ShouldBe(LowWithRoom, Tolerance);
        Low(group with { MaxAxis = SparklineAxisEnd.Custom, ManualMax = 45d }).ShouldBe(zero ? 0d : LowWithRoom, Tolerance);

        double Low(SparklineGroup of) => SparklineLayer
            .Plan(own with { SparklineGroups = [of, Follower] }, [own, other], new ReportBuilder(CfRun.Messages))
            .First(static cell => cell.Series.Extent is not null)
            .Scale.ShouldNotBeNull().Low;
    }

    [Theory]

    // The tabs from left to right, + where one has a group of its own, * at the active one; the sheet that each
    // group of K takes its values from; and whether each axis takes in zero. As Excel printed such workbooks.
    [InlineData("K* V", "V", "0")]
    [InlineData("V K*", "V", "0")]
    [InlineData("K* V", "V V V", "110")]
    [InlineData("K V*", "V V V", "000")]
    [InlineData("V K*", "V V V", "110")]
    [InlineData("V* K", "V V V", "000")]
    [InlineData("V K* W", "V W V W K", "11110")]
    [InlineData("V* K W", "V W V W K", "01010")]
    [InlineData("V K W*", "V W V W K", "00000")]
    [InlineData("K* V", "V K", "10")]
    [InlineData("K* V", "K V", "00")]
    [InlineData("K* V J+", "V", "0")]
    [InlineData("J+ V K*", "V V", "11")]
    [InlineData("J+* V K", "V V", "00")]
    [InlineData("J+* K V", "V", "0")]
    [InlineData("J+* K V", "V V", "10")]
    [InlineData("J+ K* V", "V", "1")]

    // The next sheet with a group is the one with the values: they are there by the time that group is met.
    [InlineData("K* V+", "V", "0")]
    [InlineData("K* V+ W+", "V", "0")]
    [InlineData("J+* W+ K V+", "V", "0")]
    public void Zero_is_taken_in_where_another_group_is_loaded_before_the_values(string tabs, string groups, string zero)
    {
        Sheet numbers = CfSheet.OfNumbers(("A1", 20d), ("B1", 45d));
        Sheet[] sheets =
        [
            .. tabs.Split(' ').Select((tab, at) => numbers with
            {
                Name = tab[..1],
                Index = at,
                SparklineGroups = tab.Contains('+', StringComparison.Ordinal) ? [Follower] : [],
            }),
        ];
        int active = Array.FindIndex(tabs.Split(' '), static tab => tab.EndsWith('*'));
        Sheet own = sheets.Single(static sheet => sheet.Name == "K") with
        {
            SparklineGroups =
            [
                .. groups.Split(' ').Select(static values => SparklineProbe.Group(SparklineType.Column) with
                {
                    EmptyCells = SparklineEmptyCells.Zero,
                    MinAxis = SparklineAxisEnd.Group,
                    Sparklines = [new Sparkline(new CellRef(1, 8), values, Range(1, 1, 1, 2), "A1:B1")],
                }),
            ],
        };

        string.Concat(SparklineLayer.Plan(own, sheets, new ReportBuilder(CfRun.Messages), active)
            .Select(static cell => cell.Scale.ShouldNotBeNull().Low == 0d ? '1' : '0')).ShouldBe(zero);
    }

    [Theory]
    [InlineData("Other", "Other", false)]
    [InlineData("Other", null, true)]
    [InlineData("Other", "First", true)]
    [InlineData(null, "Other", false)]
    public void At_dates_zero_is_taken_in_only_where_the_dates_are_loaded_before_the_values(string? values, string? dates, bool zero)
    {
        Sheet own = CfSheet.OfNumbers(("A1", 20d), ("B1", 45d), ("A2", 46000d), ("B2", 46001d));
        SparklineGroup group = SparklineProbe.Group(SparklineType.Column) with
        {
            EmptyCells = SparklineEmptyCells.Zero,
            MinAxis = SparklineAxisEnd.Group,
            DateAxis = true,
            Dates = new SparklineDates(dates, Range(2, 1, 2, 2)),
            Sparklines = [new Sparkline(new CellRef(1, 8), values, Range(1, 1, 1, 2), "A1:B1")],
        };

        // The active sheet is the one that is loaded first.
        Sheet[] sheets = [own, own with { Name = "Other", Index = 1 }, own with { Name = "First", Index = 2 }];
        SparklineLayer.Plan(own with { SparklineGroups = [group, Follower] }, sheets, new ReportBuilder(CfRun.Messages), activeTab: 2)
            .ShouldHaveSingleItem().Scale.ShouldNotBeNull().Low.ShouldBe(zero ? 0d : LowWithRoom, Tolerance);
    }

    [Fact]
    public void The_negative_points_of_a_line_are_marked()
    {
        // -5, 5, 10, 25, 15, -10: the first and the last, and beside them the highest where that is asked for.
        Marks("K18").ShouldBe([(0, Negative.Value), (5, Negative.Value)]);
        Marks("L18").ShouldBe([(0, Negative.Value), (3, High.Value), (5, Negative.Value)]);

        // A zero is not below zero, and a group without that colour marks nothing.
        SparklineGroup line = SparklineProbe.Group(SparklineType.Line) with { ShowNegative = true };
        SparklineProbe.Build(line, [10d, 0d, -5d, 0d, 5d], SparklineProbe.Box).OfType<IrFillPathOp>().ShouldBeEmpty();
        line = line with { Colors = line.Colors with { Negative = Negative } };
        SparklineProbe.Build(line, [10d, 0d, -5d, 0d, 5d], SparklineProbe.Box).OfType<IrFillPathOp>().Count().ShouldBe(1);

        IReadOnlyList<(int Slot, uint Colour)> Marks(string host) =>
        [
            .. Fixture[host].OfType<IrFillPathOp>()
                .Select(static mark => ((int)((mark.Path[0].Args[0] - Plot.X) / (Plot.W / 6d)), mark.Rgba)),
        ];
    }

    [Fact]
    public void A_stated_end_stays_where_it_is_and_a_value_past_it_is_cut()
    {
        Heights("K1").ShouldBe(Fractions(0d, 100d, 20d, 40d, 60d, 80d, 50d, 30d), Tolerance);

        // From 0 to 20 over -5, 5, 10, 25, 15, -10: what is below the end has no column, 25 ends at the top.
        IReadOnlyList<IrFillRectOp> bars = Bars("K2");
        Slots(bars, 6).ShouldBe([1, 2, 3, 4]);
        bars.Select(Tall).ShouldBe([0.25, 0.5, 1d, 0.75], Tolerance);
    }

    [Fact]
    public void From_right_to_left_the_first_point_stands_at_the_right()
    {
        IReadOnlyList<IrPathSeg> line = Fixture["L1"].OfType<IrStrokePathOp>().ShouldHaveSingleItem().Path;
        line.Select(static segment => (int)((segment.Args[0] - Plot.X) / (Plot.W / 6d))).ShouldBe([5, 4, 3, 2, 1, 0]);

        IReadOnlyList<IrFillPathOp> marks = [.. Fixture["L1"].OfType<IrFillPathOp>()];
        marks.Count.ShouldBe(2);
        marks[0].Rgba.ShouldBe(First.Value);
        marks[0].Path[0].Args[0].ShouldBeGreaterThan(marks[1].Path[0].Args[0]);
        marks[1].Rgba.ShouldBe(Last.Value);

        // -5, 5, 10, 25, 15, -10: the negative ones stay the negative ones, at the other side.
        Slots(Bars("L2"), 6).ShouldBe([5, 4, 3, 2, 1, 0]);
        Bars("L2").Select(static bar => bar.Rgba == Negative.Value).ShouldBe([true, false, false, false, false, true]);
        Slots(Bars("L3"), 6).ShouldBe([5, 4, 3, 2, 1, 0]);
    }

    [Theory]
    [InlineData("I3")] // the lower end above the upper one
    [InlineData("J3")] // a date axis without a range of dates
    [InlineData("K3")] // an end that is said to be stated and is not
    public void Excel_draws_nothing_and_so_do_we(string host) => Fixture[host].ShouldBeEmpty();

    [Fact]
    public void Every_chart_of_the_workbook_is_told_as_drawn_and_none_as_missing()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.SparklineAxes);
        IReadOnlyList<SparklineCell> plan = SparklineLayer.Plan(
            run.Sheet,
            SparklineProbe.Sheets(CfFixtureNames.SparklineAxes, run.Sheet),
            run.Builder);
        IReadOnlyList<FeatureEntry> entries =
        [
            .. run.Resealed().Features.Where(static entry =>
                entry.Id == Features.F_CF_SparklineLine
                || entry.Id == Features.F_CF_SparklineColumn
                || entry.Id == Features.F_CF_SparklineWinloss),
        ];

        plan.Count.ShouldBe(35);
        entries.ShouldAllBe(static entry => entry.Status == FeatureStatus.Approximated);
        entries.Sum(static entry => entry.Count).ShouldBe(35);
    }

    [Fact]
    public void A_date_axis_puts_every_point_at_its_date()
    {
        // 1, 2, 5, 6, 12 and 3 January with 10, 30, 20, 40, 35, 25: twelve days, in the order of the dates.
        IReadOnlyList<IrPathSeg> line = Fixture["I4"].OfType<IrStrokePathOp>().ShouldHaveSingleItem().Path;
        line.Select(static segment => (int)((segment.Args[0] - Plot.X) / (Plot.W / 12d))).ShouldBe([0, 1, 2, 4, 5, 11]);
        Heights("I4").Select(static height => Math.Round(10d + (height * 30d))).ShouldBe([10d, 30d, 25d, 20d, 40d, 35d]);
        Fixture["I4"].OfType<IrFillPathOp>().Select(static mark => mark.Rgba).ShouldBe([First.Value, Last.Value]);

        Slots(Bars("J4"), 12).ShouldBe([0, 1, 2, 4, 5, 11]);
        Bars("J4").ShouldAllBe(static bar => bar.Rect.W < Plot.W / 12d);
    }

    [Fact]
    public void Dates_a_month_or_a_year_apart_stand_a_month_or_a_year_apart()
    {
        // The last days of January, February, March, June and July: seven months, and the sixth value has
        // no date and no column.
        Slots(Bars("K4"), 7).ShouldBe([0, 1, 2, 5, 6]);

        // The last days of 2025, 2026, 2027, 2029, 2030 and 2031, from right to left.
        Slots(Bars("L4"), 7).ShouldBe([6, 5, 4, 2, 1, 0]);
    }

    [Theory]
    [InlineData(27.9, 112)] // 28 days less some hours are still days
    [InlineData(28d, 4)]
    [InlineData(364d, 48)]
    [InlineData(365d, 4)]
    public void The_smallest_distance_of_two_dates_decides_the_unit(double gap, int slots) =>
        SparklineSeries
            .ByDate(
                SparklineProbe.Group(SparklineType.Column),
                [.. Enumerable.Range(0, 5).Select(at => (new SparklineValue(1d), (double?)(45658d + (at * gap))))])
            .ShouldNotBeNull()
            .Slots.ShouldBe(slots);

    [Fact]
    public void A_text_is_zero_a_truth_value_one_or_zero_and_a_line_runs_on_over_na()
    {
        // 10, a text, TRUE, #N/A, 20 and #DIV/0!.
        IReadOnlyList<IrPathSeg> line = Fixture["I7"].OfType<IrStrokePathOp>().ShouldHaveSingleItem().Path;
        line.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'L']);
        line.Select(static segment => (int)((segment.Args[0] - Plot.X) / (Plot.W / 6d))).ShouldBe([0, 1, 2, 4, 5]);
        Heights("I7").ShouldBe(Fractions(0d, 20d, 10d, 0d, 1d, 20d, 0d), Tolerance);
        Fixture["I7"].OfType<IrFillPathOp>().Count().ShouldBe(5);

        Slots(Bars("J7"), 6).ShouldBe([0, 2, 4]);
        Slots(Bars("K7"), 6).ShouldBe([0, 2, 4]);
    }

    [Fact]
    public void An_empty_first_or_last_cell_does_not_pass_its_mark_on()
    {
        Fixture["I8"].OfType<IrStrokePathOp>().ShouldHaveSingleItem();
        Fixture["I8"].OfType<IrFillPathOp>().ShouldBeEmpty();
    }

    [Fact]
    public void Markers_are_a_lines_and_leave_a_column_in_its_colour()
    {
        // 5, 8, 3 and 6 with markers and the highest point switched on.
        Bars("J8").Select(static bar => bar.Rgba).ShouldBe([Series.Value, High.Value, Series.Value, Series.Value]);
    }

    [Fact]
    public void Zeros_alone_stand_at_the_end_that_is_stated()
    {
        Heights("I9").ShouldAllBe(static height => height == 0d);
        Heights("J9").ShouldAllBe(static height => height == 1d);
    }

    [Fact]
    public void Hidden_rows_and_columns_give_no_point_unless_the_group_wants_them()
    {
        Heights("I10").Count.ShouldBe(5);
        Heights("J10").Count.ShouldBe(6);
        Heights("I16").Count.ShouldBe(6);
        Heights("J16").Count.ShouldBe(7);

        // The slots are divided anew: five points fill the width.
        Fixture["I10"].OfType<IrStrokePathOp>().ShouldHaveSingleItem().Path[^1].Args[0]
            .ShouldBe(Plot.X + (Plot.W * 0.9), Tolerance);
    }

    [Fact]
    public void Under_a_date_axis_a_hidden_value_and_a_hidden_date_each_leave_the_point_out()
    {
        Sheet Data(int hidden) => CfSheet.Of(
            [.. Enumerable.Range(1, 6).SelectMany(static row => new (string, CellValue)[]
            {
                ($"A{row}", new CellValue.Number(row)),
                ($"B{row}", new CellValue.Number(46000 + row)),
            })]) is { } sheet
            ? sheet with { Rows = [.. sheet.Rows.Select(row => row.Index1 == hidden ? row with { Hidden = true } : row)] }
            : throw new InvalidOperationException();

        Sheet values = Data(hidden: 3) with { Name = "Values" };
        Sheet dates = Data(hidden: 5) with { Name = "Dates" };
        SparklineGroup group = Dated("Values", "Dates");
        Sheet host = CfSheet.OfNumbers(("A1", 1d));

        SparklineCell cell = Only(host with { SparklineGroups = [group] }, values, dates);
        cell.Series.Points.Select(static point => point.Slot).ShouldBe([0, 1, 3, 5]);
        SparklineProbe.Values(cell).ShouldBe([1d, 2d, 4d, 6d]);

        cell = Only(host with { SparklineGroups = [group with { DisplayHidden = true }] }, values, dates);
        SparklineProbe.Values(cell).ShouldBe([1d, 2d, 3d, 4d, 5d, 6d]);
    }

    [Fact]
    public void Only_a_hidden_cell_hides_its_value_and_neither_a_hidden_sheet_nor_a_chart_in_a_hidden_row()
    {
        Sheet data = CfSheet.OfNumbers(("A1", 1d), ("B1", 2d), ("A2", 5d), ("B2", 10d)) with
        {
            Name = "Values",
            Visibility = SheetVisibility.Hidden,
        };
        Sheet host = CfSheet.OfNumbers(("A1", 1d), ("A2", 1d));
        host = host with
        {
            Rows = [.. host.Rows.Select(static row => row.Index1 == 2 ? row with { Hidden = true } : row)],
            SparklineGroups =
            [
                SparklineProbe.Group(SparklineType.Column) with
                {
                    MaxAxis = SparklineAxisEnd.Group,
                    Sparklines =
                    [
                        new Sparkline(new CellRef(1, 8), "Values", Range(1, 1, 1, 2), "Values!A1:B1"),
                        new Sparkline(new CellRef(2, 8), "Values", Range(2, 1, 2, 2), "Values!A2:B2"),
                    ],
                },
            ],
        };

        SparklineCell shown = SparklineLayer.Plan(host, [host, data], new ReportBuilder(CfRun.Messages))[0];
        SparklineProbe.Values(shown).ShouldBe([1d, 2d]);
        shown.Scale.ShouldNotBeNull().High.ShouldBe(10d);
    }

    [Fact]
    public void A_point_that_is_the_first_and_the_last_at_once_is_the_first()
    {
        SparklineGroup group = SparklineProbe.Group(SparklineType.Column) with
        {
            ShowFirst = true,
            ShowLast = true,
            Colors = SparklineColors.None with { Series = Series, First = First, Last = Last },
        };

        SparklineProbe.Build(group, [7d], SparklineProbe.Box).OfType<IrFillRectOp>()
            .ShouldHaveSingleItem().Rgba.ShouldBe(First.Value);
    }

    [Fact]
    public void Na_puts_zero_among_the_extremes_where_empty_cells_count_as_zero()
    {
        // Measured: the lowest of 20, 30, #N/A and 40 is then the zero nobody draws, so no point is marked.
        SparklineGroup group = SparklineProbe.Group(SparklineType.Line) with
        {
            ShowLow = true,
            Colors = SparklineColors.None with { Series = Series, Low = Last },
        };
        SparklineValue[] values = [new(20d), new(30d), new(null, NotAvailable: true), new(40d)];

        Marks(group).ShouldBe(0);
        Marks(group with { EmptyCells = SparklineEmptyCells.Gap }).ShouldBe(1);

        int Marks(SparklineGroup of)
        {
            var series = SparklineSeries.InOrder(of, values);
            return SparklinePlot
                .Build(of, series, SparklineScale.Of(of, series.Extent, shared: null), SparklineProbe.Box)
                .OfType<IrFillPathOp>()
                .Count();
        }
    }

    [Fact]
    public void A_stated_end_has_no_room_past_it_and_the_other_end_has()
    {
        // Measured: the 1 % under the lowest value, or over the highest one below zero, is the data's own end.
        SparklineGroup group = SparklineProbe.Group(SparklineType.Column);

        SparklineScale up = Scale(group with { MinAxis = SparklineAxisEnd.Custom, ManualMin = 5d }, 10d, 104d);
        (up.Low, up.High).ShouldBe((5d, 104d));
        up = Scale(group with { MaxAxis = SparklineAxisEnd.Custom, ManualMax = 109d }, 10d, 60d);
        (up.Low, up.High).ShouldBe((9d, 109d));

        SparklineScale down = Scale(group with { MaxAxis = SparklineAxisEnd.Custom, ManualMax = -5d }, -104d, -10d);
        (down.Low, down.High).ShouldBe((-104d, -5d));
        down = Scale(group with { MinAxis = SparklineAxisEnd.Custom, ManualMin = -109d }, -60d, -10d);
        (down.Low, down.High).ShouldBe((-109d, -9d));

        static SparklineScale Scale(SparklineGroup of, double low, double high) =>
            SparklineScale.Of(of, (low, high), shared: null).ShouldNotBeNull();
    }

    [Theory]
    [InlineData(20d, 60d, false)]
    [InlineData(-60d, -20d, false)]
    [InlineData(-20d, 60d, true)]
    [InlineData(20d, 20d, true)]

    // Measured: the highest value is more than a hundred times the lowest, so the 1 % reaches past zero.
    [InlineData(1d, 150d, true)]
    public void The_axis_line_stands_where_zero_is_and_nowhere_else(double first, double second, bool there)
    {
        SparklineGroup group = SparklineProbe.Group(SparklineType.Column) with
        {
            DisplayXAxis = true,
            Colors = SparklineColors.None with { Series = Series, Axis = Last },
        };

        SparklineProbe.Build(group, [first, second], SparklineProbe.Box).OfType<IrLineOp>().Count().ShouldBe(there ? 1 : 0);
    }

    [Fact]
    public void Values_too_far_apart_for_an_axis_are_told()
    {
        SparklineGroup group = SparklineProbe.Group(SparklineType.Line) with
        {
            Sparklines = [new Sparkline(new CellRef(1, 8), null, Range(1, 1, 1, 2), "A1:B1")],
        };

        Refused(CfSheet.OfNumbers(("A1", -1e308), ("B1", 1e308)), group).ShouldBe(SparklineLayer.SpanOverflowDetail);
    }

    [Fact]
    public void The_months_of_1900_are_those_of_its_calendar()
    {
        // The first days of January, February and March: serial 60 is a day that never was.
        IReadOnlyList<(SparklineValue, double?)> values = [(new(1d), 1d), (new(2d), 32d), (new(3d), 61d)];

        SparklineSeries.ByDate(SparklineProbe.Group(SparklineType.Column), values).ShouldNotBeNull()
            .Points.Select(static point => point.Slot).ShouldBe([0, 1, 2]);
    }

    [Fact]
    public void Two_stated_zeros_give_an_axis_a_little_past_the_highest_value()
    {
        SparklineGroup group = SparklineProbe.Group(SparklineType.Column) with
        {
            MinAxis = SparklineAxisEnd.Custom,
            MaxAxis = SparklineAxisEnd.Custom,
            ManualMin = 0d,
            ManualMax = 0d,
        };

        SparklineProbe.Build(group, [10d, 60d], SparklineProbe.Box).OfType<IrFillRectOp>().Select(Tall)
            .ShouldBe([10d / 63d, 60d / 63d], Tolerance);
    }

    [Fact]
    public void A_win_loss_group_asks_no_axis()
    {
        SparklineGroup group = SparklineProbe.Group(SparklineType.Stacked) with
        {
            MinAxis = SparklineAxisEnd.Custom,
            MaxAxis = SparklineAxisEnd.Group,
            ManualMin = 50d,
        };

        SparklineProbe.Build(group, [5d, -5d], SparklineProbe.Box).OfType<IrFillRectOp>().Count().ShouldBe(2);
    }

    [Fact]
    public void Dates_out_of_the_calendar_and_ranges_of_dates_nobody_finds_are_told()
    {
        Sheet data = CfSheet.OfNumbers(("A1", 1d), ("A2", 2d), ("B1", 46000d), ("B2", 3_000_000d));
        Refused(data, Dated(null, null, Range(1, 1, 2, 1), Range(1, 2, 2, 2))).ShouldBe(SparklineLayer.DateRangeDetail);
        Refused(data, Dated(null, "Absent")).ShouldBe(SparklineLayer.UnresolvedDatesDetail);
        Refused(data, Dated(null, null, Range(1, 1, 2, 1), Range(1, 1, 2, 2))).ShouldBe(SparklineLayer.UnresolvedDatesDetail);
        Refused(data, Dated(null, null) with { Dates = new SparklineDates(null, null) }).ShouldBe(SparklineLayer.UnresolvedDatesDetail);

        foreach (double far in new[] { -1e6, 1e300, -1e300 })
        {
            Refused(
                CfSheet.OfNumbers(("A1", 1d), ("A2", 2d), ("B1", 46000d), ("B2", far)),
                Dated(null, null, Range(1, 1, 2, 1), Range(1, 2, 2, 2))).ShouldBe(SparklineLayer.DateRangeDetail);
        }
    }

    [Fact]
    public void A_shared_axis_is_not_guessed_when_one_of_its_charts_cannot_be_read()
    {
        Sheet data = CfSheet.OfNumbers(("A1", 1d), ("B1", 2d));
        SparklineGroup group = SparklineProbe.Group(SparklineType.Column) with
        {
            MaxAxis = SparklineAxisEnd.Group,
            Sparklines =
            [
                new Sparkline(new CellRef(1, 8), null, Range(1, 1, 1, 2), "A1:B1"),
                new Sparkline(new CellRef(2, 8), "Absent", Range(1, 1, 1, 2), "Absent!A1:B1"),
            ],
        };
        var builder = new ReportBuilder(CfRun.Messages);
        SparklineLayer.Plan(data with { SparklineGroups = [group] }, [data], builder).ShouldBeEmpty();
        CfRun.Seal(builder).Features.Single(static entry => entry.Status == FeatureStatus.Unsupported).Count.ShouldBe(2);

        // Measured: a broken reference adds nothing to the axis, and the others are drawn.
        SparklineGroup broken = group with
        {
            Sparklines = [group.Sparklines[0], new Sparkline(new CellRef(2, 8), null, null, "#REF!")],
        };
        SparklineLayer.Plan(data with { SparklineGroups = [broken] }, [data], new ReportBuilder(CfRun.Messages))
            .ShouldHaveSingleItem().Host.ShouldBe(new CellRef(1, 8));

        // And where nothing is shared, the readable one does not care.
        SparklineGroup own = group with { MaxAxis = SparklineAxisEnd.Individual };
        SparklineLayer.Plan(data with { SparklineGroups = [own] }, [data], new ReportBuilder(CfRun.Messages))
            .ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(0d, 1d)]
    [InlineData(-1d, 1e-300)]
    [InlineData(1e299, 1e300)]
    [InlineData(-1.7e308, 0d)]
    public void The_largest_numbers_on_a_small_axis_stay_on_the_page(double low, double high)
    {
        foreach (SparklineType type in Enum.GetValues<SparklineType>())
        {
            SparklineGroup group = SparklineProbe.Group(type) with
            {
                ShowMarkers = true,
                DisplayXAxis = true,
                Colors = SparklineColors.None with { Series = Series, Markers = Last, Axis = Last },
                MinAxis = SparklineAxisEnd.Custom,
                MaxAxis = SparklineAxisEnd.Custom,
                ManualMin = low,
                ManualMax = high,
            };
            IReadOnlyList<IrOp> ops = SparklineProbe.Build(
                group,
                [1e300, -1.7e308, 1.7e308, 0.5, -1e300, 1e-300],
                SparklineProbe.Box);

            IrProbe.Validate(ops).ShouldBeEmpty($"{type} from {low} to {high}");
        }
    }

    [Fact]
    public void A_line_is_ended_where_it_leaves_the_plot_area()
    {
        // From 0 to 10 over 5, 1000 and 5: the two pieces end a stroke's width above the top.
        SparklineGroup group = SparklineProbe.Group(SparklineType.Line) with
        {
            MaxAxis = SparklineAxisEnd.Custom,
            MinAxis = SparklineAxisEnd.Custom,
            ManualMin = 0d,
            ManualMax = 10d,
        };
        IReadOnlyList<IrPathSeg> path = SparklineProbe.Build(group, [5d, 1000d, 5d], SparklineProbe.Box)
            .OfType<IrStrokePathOp>().ShouldHaveSingleItem().Path;

        path.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'M', 'L']);
        path[1].Args[1].ShouldBe(Plot.Y - SparklineGroup.DefaultLineWeightPt, Tolerance);
        path[2].Args[1].ShouldBe(path[1].Args[1], Tolerance);
        path[1].Args[0].ShouldBeInRange(path[0].Args[0], path[2].Args[0]);
    }

    /// <summary>How high a page coordinate lies in the plot area, 0 at its bottom edge and 1 at its top.</summary>
    private static double Up(double y) => (Plot.Y + Plot.H - y) / Plot.H;

    private static double Tall(IrFillRectOp bar) => bar.Rect.H / Plot.H;

    /// <summary>Which of so many slots each column stands in.</summary>
    private static IEnumerable<int> Slots(IReadOnlyList<IrFillRectOp> bars, int slots) =>
        bars.Select(bar => (int)((bar.Rect.X - Plot.X) / (Plot.W / slots)));

    private static IReadOnlyList<IrFillRectOp> Bars(string host) => [.. Fixture[host].OfType<IrFillRectOp>()];

    /// <summary>The heights of the points of a fixture's line.</summary>
    private static IReadOnlyList<double> Heights(string host) =>
    [
        .. Fixture[host].OfType<IrStrokePathOp>().ShouldHaveSingleItem().Path
            .Select(static segment => Math.Round(Up(segment.Args[1]), 12)),
    ];

    private static IReadOnlyList<double> Fractions(double low, double high, params double[] values) =>
        [.. values.Select(value => (value - low) / (high - low))];

    private static CellRange Range(int fromRow, int fromColumn, int toRow, int toColumn) =>
        new(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn));

    private static SparklineGroup Dated(string? values, string? dates) =>
        Dated(values, dates, Range(1, 1, 6, 1), Range(1, 2, 6, 2));

    private static SparklineGroup Dated(string? values, string? dates, CellRange source, CellRange days) =>
        SparklineProbe.Group(SparklineType.Column) with
        {
            DateAxis = true,
            Dates = new SparklineDates(dates, days),
            Sparklines = [new Sparkline(new CellRef(1, 8), values, source, "data")],
        };

    private static SparklineCell Only(Sheet sheet, params Sheet[] others) =>
        SparklineLayer.Plan(sheet, [sheet, .. others], new ReportBuilder(CfRun.Messages)).ShouldHaveSingleItem();

    private static string? Refused(Sheet sheet, SparklineGroup group)
    {
        var builder = new ReportBuilder(CfRun.Messages);
        SparklineLayer.Plan(sheet with { SparklineGroups = [group] }, [sheet], builder).ShouldBeEmpty();
        FeatureEntry entry = CfRun.Seal(builder).Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        return entry.Detail;
    }
}
