using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5 and §5.3: where a name under a chart ends a line — at the line break in its cell, whatever turn the axis states,
/// and a name round others at the signs Excel ends one at. The rules are read off Excel's own prints of such charts.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>A turn of nothing keeps the line break of a name, and a name that is empty is one of no line.</summary>
    [Theory]
    [InlineData("2026")]
    [InlineData("")]
    public void A_name_at_a_turn_of_nothing_keeps_its_second_line(string last)
    {
        string[] names = ["Q1\n2025", "Q2\n2025", "Q3\n2025", "Q4\n2025", "Q1\n2026", "Q2\n2026", "Q3\n2026", last.Length == 0 ? last : "Q4\n" + last];

        IReadOnlyList<IrOp> ops = PaintIn(200.0, 160.0, Turned(Under(names), 0.0));

        IrTextOp[][] rows = RowsUnder(ops);
        rows.Length.ShouldBe(2);
        rows[0].Select(static text => text.Unicode).ShouldBe(names.Where(static name => name.Length > 0).Select(static name => name[..2]));
        rows[1].Select(static text => text.Unicode).ShouldBe(names.Where(static name => name.Length > 0).Select(static name => name[3..]));
        PathsUnder(ops).ShouldBeEmpty();
    }

    /// <summary>Names whose words have no room in one slot are turned only where the axis states no turn; where it states one of nothing they are level at every second category.</summary>
    [Theory]
    [InlineData(0.0, true)]
    [InlineData(0.4, true)]
    [InlineData(null, false)]
    public void Names_at_a_turn_of_nothing_are_never_turned(double? turn, bool level)
    {
        ChartSpace chart = Under(["Kiln Lane", "Hollow Spring", "Upper Lock", "Abbey Mill", "Dyke Road", "Weir House", "Kiln Lane", "Hollow Spring"]);

        IReadOnlyList<IrOp> ops = PaintIn(160.0, 160.0, turn is { } stated ? Turned(chart, stated) : chart);

        if (level)
        {
            string.Join('|', RowsUnder(ops).Select(static row => string.Join(' ', row.Select(static text => text.Unicode)))).ShouldBe("Kiln Upper Dyke Kiln|Lane Lock Road Lane");
            PathsUnder(ops).ShouldBeEmpty();
        }
        else
        {
            RowsUnder(ops).ShouldBeEmpty();
            PathsUnder(ops).Length.ShouldBe(8);
        }
    }

    /// <summary>Where the axis has room for one name alone, that name keeps the lines of its cell.</summary>
    [Fact]
    public void The_one_name_an_axis_has_room_for_keeps_its_lines()
    {
        ChartSpace chart = Turned(Under(["Donaudampfschifffahrt\nElbe", "Rheinschifffahrt\nMain", "Oderschifffahrt\nSpree"]), 0.0);

        IReadOnlyList<IrOp> ops = PaintIn(160.0, 160.0, chart);

        RowsUnder(ops).Select(static row => row.ShouldHaveSingleItem().Unicode).ShouldBe(["Donaudampfschifffahrt", "Elbe"]);
    }

    /// <summary>
    /// Under a step the file states, a name at a turn of nothing is wrapped to the step where each of its words has the room,
    /// and has five times as much where one has not: whole beside each other, and broken inside where a word is longer still.
    /// </summary>
    [Theory]
    [InlineData("Kiln Lane", 160.0, "Kiln Upper Kiln Upper|Lane Lock Lane Lock")]
    [InlineData("Kiln Lane", 120.0, "Kiln Lane Upper Lock Kiln Lane Upper Lock")]
    [InlineData("Dyke Road and Mill Lane", 90.0, "Dyke Road and Upper Lock Dyke Road and Upper Lock|Mill Lane Mill Lane")]
    [InlineData("Donaudampfschifffahrt", 90.0, "Donaudampfsc Upper Lock Donaudampfsc Upper Lock|hifffahrt hifffahrt")]
    public void A_stated_step_gives_a_level_name_five_times_its_room(string name, double width, string expected)
    {
        ChartSpace chart = Turned(Under([name, "Upper Lock", name, "Upper Lock"]), 0.0);
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { TickLabelSkip = 1 }, chart.PlotArea.Axes[1]] } };

        IReadOnlyList<IrOp> ops = PaintIn(width, 160.0, chart);

        string.Join('|', RowsUnder(ops).Select(static row => string.Join(' ', row.Select(static text => text.Unicode)))).ShouldBe(expected);
    }

    /// <summary>
    /// On end the lines of a name stand side by side, read from the left at −90° and from the right at 90°, each in the middle
    /// of the longest: as many as one category is wide, whatever step the file states, and one at least.
    /// </summary>
    [Theory]
    [InlineData(-90.0, 260.0, 1, 2)]
    [InlineData(90.0, 260.0, 1, 2)]
    [InlineData(-90.0, 260.0, 3, 2)]
    [InlineData(-90.0, 150.0, 1, 1)]
    [InlineData(-90.0, 150.0, 3, 1)]
    [InlineData(-45.0, 260.0, 1, 1)]
    public void A_name_on_end_has_as_many_lines_as_one_category_is_wide(double turn, double width, int step, int lines)
    {
        ChartSpace chart = Turned(Under([.. Enumerable.Repeat("Northern\nRow", 6)]), turn);
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { TickLabelSkip = step }, chart.PlotArea.Axes[1]] } };

        IReadOnlyList<IrOp> ops = PaintIn(width, 160.0, chart);

        IrRect[] drawn = PathsUnder(ops);
        drawn.Length.ShouldBe(6 / step * lines);
        if (lines == 2)
        {
            (IrRect longer, IrRect shorter) = turn < 0.0 ? (drawn[0], drawn[1]) : (drawn[1], drawn[0]);
            longer.H.ShouldBeGreaterThan(1.5 * shorter.H);
            (shorter.Y + (shorter.H / 2.0)).ShouldBe(longer.Y + (longer.H / 2.0), 1.5);
        }
    }

    /// <summary>What names take from the plot is the length of the lines that are drawn, not of one that is left out.</summary>
    [Theory]
    [InlineData(-90.0, "Northern")]
    [InlineData(-45.0, "Northern")]
    [InlineData(-90.0, "Donaudampfschifffahrt")]
    public void A_line_that_is_not_drawn_takes_nothing_from_the_plot(double turn, string left)
    {
        double Height(string name)
        {
            using var one = new ChartRendererTests();
            return PlotOf(one.PaintIn(150.0, 160.0, Turned(Under([.. Enumerable.Repeat(name, 6)]), turn))).H;
        }

        Height("Q1\n" + left).ShouldBe(Height("Q1\nx"), 1e-9);
        Height(left + "\nQ1").ShouldBeLessThan(Height("Q1\nx") - 10.0);
    }

    /// <summary>
    /// The places where a line of a name round others may end, one chart a sign: behind a blank, a hyphen and a dash whatever
    /// follows, beside a Chinese or Japanese character, and nowhere else.
    /// </summary>
    [Theory]
    [InlineData("2024-2025", "2024-|2025", 95.0)]
    [InlineData("Nordrhein-Westfalen", "Nordrhein-|Westfalen", 145.0)]
    [InlineData("Alpha Bravo", "Alpha|Bravo", 105.0)]
    [InlineData("Alpha Bravo", "Alpha|Bravo", 105.0)]
    [InlineData("Alpha Bravo", "Alpha|Bravo", 105.0)]
    [InlineData("Alpha　Bravo", "Alpha|Bravo", 105.0)]
    [InlineData("Alpha–Bravo", "Alpha–|Bravo", 105.0)]
    [InlineData("Alpha—Bravo", "Alpha—|Bravo", 105.0)]
    [InlineData("Alpha/Bravo", "Alpha/Bravo", 105.0)]
    [InlineData("Alpha.Bravo", "Alpha.Bravo", 105.0)]
    [InlineData("Alpha Bravo", "Alpha Bravo", 105.0)]
    [InlineData("Alpha Bravo", "Alpha Bravo", 105.0)]
    [InlineData("Alpha‐Bravo", "Alpha‐Bravo", 105.0)]
    [InlineData("Alpha​Bravo", "Alpha​Bravo", 105.0)]
    [InlineData("東京都大阪府", "東京都大|阪府", 85.0)]
    [InlineData("서울특별시부산", "서울특별시부산", 95.0)]
    [InlineData("東京서울시청", "東京|서울시청", 85.0)]
    public void A_name_round_others_ends_a_line_where_Excel_ends_one(string name, string expected, double width)
    {
        ChartSeries series = Series(0, "s", [1.0, 2.0, 3.0, 4.0]) with { Categories = Levels(4, [(0, "a"), (1, "b"), (2, "c"), (3, "d")], [(0, name), (2, "Plan")]) };
        ChartSpace chart = Chart(ColumnPlot() with { Series = [series] }, [Axes()[0] with { NoMultiLevelLabels = false }, Axes()[1]]);

        // Two categories have room for the widest piece, and not for the name.
        IReadOnlyList<IrOp> ops = PaintIn(width, 200.0, chart);

        string.Join('|', RowsUnder(ops).Skip(1).Select(static row => string.Concat(row.Select(static text => text.Unicode).Where(static text => text != "Plan")))).ShouldBe(expected);
    }

    /// <summary>Beside lying bars the same places end a line: a slash ends none, and the name is broken inside instead, over fewer lines.</summary>
    [Theory]
    [InlineData("Actual/Budget/Forecast", 2)]
    [InlineData("Actual-Budget-Forecast", 3)]
    public void A_name_round_others_beside_bars_ends_its_lines_at_the_same_places(string name, int lines)
    {
        ChartSeries series = Series(0, "s", [1.0, 2.0, 3.0, 4.0]) with { Categories = Levels(4, [(0, "a"), (1, "b"), (2, "c"), (3, "d")], [(0, name), (2, "Plan")]) };
        ChartSpace chart = Chart(ColumnPlot() with { BarDir = BarDirection.Bar, Series = [series] }, [Axes()[0] with { NoMultiLevelLabels = false }, Axes()[1]]);

        IReadOnlyList<IrOp> ops = PaintIn(300.0, 145.0, chart);

        IrRect plot = PlotOf(ops);
        ops.OfType<IrFillPathOp>().Select(BoxOf).Count(box => box.X + box.W < plot.X && box.Y > plot.Y + (plot.H / 2.0)).ShouldBe(lines);
    }

    /// <summary>A name of blanks alone is an empty line, also where a low chart has no room for as much as one blank.</summary>
    [Theory]
    [InlineData(0x0020)]
    [InlineData(0x00A0)]
    [InlineData(0x0009)]
    [InlineData(0x2002)]
    [InlineData(0x3000)]
    public void A_name_of_a_blank_ends_nothing_in_a_low_chart(int blank)
    {
        string[] names = [.. Enumerable.Range(0, 31).Select(at => at == 15 ? ((char)blank).ToString() : $"N{at}")];

        PaintIn(200.0, 20.0, Under(names)).ShouldNotBeEmpty();
    }

    /// <summary>So is one of its lines: what stands under it keeps its place beside lying bars that leave a name no room for a blank.</summary>
    [Fact]
    public void A_blank_between_two_line_breaks_is_an_empty_line()
    {
        string Drawn(string between)
        {
            using var one = new ChartRendererTests();
            ChartSeries series = Named(["K", $"N\n{between}\nM"], [1.0, 2.0]);
            return string.Join(';', one.PaintIn(30.0, 216.0, Chart(ColumnPlot() with { BarDir = BarDirection.Bar, Series = [series] }, Axes()))
                .Select(static op => op is IrTextOp text ? $"{text.Unicode} {text.XPt} {text.YBaselinePt}" : op.ToString()));
        }

        Drawn("\u00A0").ShouldBe(Drawn(string.Empty));
        Drawn("x").ShouldNotBe(Drawn(string.Empty));
    }

    /// <summary>Columns over these names.</summary>
    private static ChartSpace Under(string[] names) =>
        Chart(ColumnPlot() with { Series = [Named(names, [.. Enumerable.Range(1, names.Length).Select(static at => (double)at)])] }, Axes());

    /// <summary>The level texts under the plot, a row for each line they stand on, from the plot downwards.</summary>
    private static IrTextOp[][] RowsUnder(IReadOnlyList<IrOp> ops)
    {
        IrRect plot = PlotOf(ops);
        return [.. ops.OfType<IrTextOp>()
            .Where(text => text.YBaselinePt > plot.Y + plot.H + 5.0)
            .GroupBy(static text => Math.Round(text.YBaselinePt, 1))
            .OrderBy(static row => row.Key)
            .Select(static row => row.OrderBy(static text => text.XPt).ToArray())];
    }

    /// <summary>The boxes of the turned texts under the plot, from the left; an ellipsis may reach over the axis.</summary>
    private static IrRect[] PathsUnder(IReadOnlyList<IrOp> ops)
    {
        IrRect plot = PlotOf(ops);
        return [.. ops.OfType<IrFillPathOp>().Select(BoxOf).Where(box => box.Y + (box.H / 2.0) >= plot.Y + plot.H).OrderBy(static box => box.X)];
    }

    /// <summary>The box round a path.</summary>
    private static IrRect BoxOf(IrFillPathOp path)
    {
        double[][] points = [.. path.Path.Where(static seg => seg.Cmd != 'Z').Select(static seg => seg.Args)];
        (double left, double top) = (points.Min(static at => at[^2]), points.Min(static at => at[^1]));
        return new IrRect(left, top, points.Max(static at => at[^2]) - left, points.Max(static at => at[^1]) - top);
    }
}
