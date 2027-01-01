using Rendlio.Ir;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5 on names that are missing — the year written once at its January, the month at its first week, one empty cell
/// among twenty — and on those that a skip leaves out: neither takes room from the names that are drawn. And §5.1 on two
/// plots that name one axis: two scatters over one x axis, and two groups of lying bars.
/// </summary>
public sealed partial class ChartRendererTests
{
    private const string LongWord = "Incomprehensibilities";

    /// <summary>The kinds whose names stand under the plot.</summary>
    public static TheoryData<string> KindsOverTheirNames => ["columns", "line", "area", "stock"];

    /// <summary>A chart of that kind over that many categories, of which only some have a name, and the others none or the same.</summary>
    private static ChartSpace Gapped(string kind, int count, IEnumerable<(int At, string Name)> names, string? between = null)
    {
        string?[] all = [.. Enumerable.Repeat(between, count)];
        foreach ((int at, string name) in names)
        {
            all[at] = name;
        }

        return OfKind(kind, Over(all, [.. all.Select(static _ => 10.0)]));
    }

    private static IEnumerable<(int At, string Name)> Every(int step, params string[] names) => names.Select((name, at) => (at * step, name));

    /// <summary>The same chart with a skip that its file states.</summary>
    private static ChartSpace Skipping(ChartSpace chart, int skip) => chart with
    {
        PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { TickLabelSkip = skip }, chart.PlotArea.Axes[1]] },
    };

    /// <summary>The boxes of what stands turned under a plot: left, top, right and bottom of each line.</summary>
    private static double[][] TurnedUnder(IReadOnlyList<IrOp> ops)
    {
        double floor = PlotOf(ops).Y + PlotOf(ops).H;
        return
        [
            .. ops.OfType<IrFillPathOp>()
                .Where(op => op.Path.All(seg => seg.Cmd == 'Z' || seg.Args[^1] > floor))
                .Select(static op => op.Path.Where(static seg => seg.Cmd != 'Z').ToArray())
                .Select(static path => new[] { path.Min(static seg => seg.Args[^2]), path.Min(static seg => seg.Args[^1]), path.Max(static seg => seg.Args[^2]), path.Max(static seg => seg.Args[^1]) }),
        ];
    }

    /// <summary>The lines under a plot that are written level, from the top down and then from the left.</summary>
    private static string[] LinesUnder(IReadOnlyList<IrOp> ops)
    {
        IrRect plot = PlotOf(ops);
        return
        [
            .. ops.OfType<IrTextOp>()
                .Where(op => op.YBaselinePt > plot.Y + plot.H + 5.0)
                .OrderBy(static op => Math.Round(op.YBaselinePt))
                .ThenBy(static op => op.XPt)
                .Select(static op => op.Unicode),
        ];
    }

    /// <summary>How wide a name is that has all the room there is.</summary>
    private double WidthOf(ChartSpace chart, string name) =>
        PaintIn(900.0, 240.0, chart).OfType<IrTextOp>().Where(op => op.Unicode == name).Max(Advance);

    // ------------------------------------------------ names that are missing ---

    /// <summary>Sixty months whose year stands at the first of each: six names, level, and each in the middle of its slot.</summary>
    [Theory]
    [MemberData(nameof(KindsOverTheirNames))]
    public void A_name_that_is_missing_takes_no_room(string kind)
    {
        ChartSpace chart = Gapped(kind, 60, [(0, "2019"), (9, "2020"), (21, "2021"), (33, "2022"), (45, "2023"), (57, "2024")]);

        IReadOnlyList<IrOp> ops = PaintIn(480.0, 240.0, chart);

        LinesUnder(ops).ShouldBe(["2019", "2020", "2021", "2022", "2023", "2024"]);
        IrRect plot = PlotOf(ops);
        IrTextOp third = Text(ops, "2021");
        (third.XPt + (Advance(third) / 2.0)).ShouldBe(plot.X + (21.5 * plot.W / 60.0), 0.01);
    }

    /// <summary>
    /// The axis is divided by the names that are there. An empty text is none, which is what a formula that returns nothing
    /// leaves in the cache of other programs; one blank is a name.
    /// </summary>
    [Theory]
    [InlineData(null, 4.0)]
    [InlineData("", 4.0)]
    [InlineData(" ", 12.0)]
    public void The_axis_is_shared_by_the_names_that_are_there(string? between, double shares)
    {
        ChartSpace chart = Turned(Gapped("columns", 12, Every(3, Times(4, "Words")), between), 0.0);

        double width = Narrowest(70.0, 600.0, at => LinesUnder(PaintIn(at, 240.0, chart)).Count(static line => line == "Words") == 4);

        AxisIn(width).ShouldBe(shares * (WidthOf(chart, "Words") - 0.05), 0.05);
    }

    /// <summary>One empty cell among twenty takes its own name away and no other.</summary>
    [Fact]
    public void One_missing_name_leaves_the_other_nineteen()
    {
        (int At, string Name)[] names = [.. Enumerable.Range(0, 20).Where(static at => at != 7).Select(static at => (at, $"No {at + 1}"))];

        LinesUnder(PaintIn(640.0, 240.0, Gapped("columns", 20, names))).ShouldBe(names.Select(static one => one.Name));
    }

    /// <summary>The outermost names that are there push the plot as if they stood in the outermost slots, wherever they do.</summary>
    [Theory]
    [InlineData(6, 2, false)]
    [InlineData(5, 9, true)]
    public void The_outermost_names_that_are_there_take_the_room_of_the_outermost_slots(int at, int other, bool first)
    {
        ChartSpace chart = Gapped("columns", 12, [(at, LongWord), (other, "N")]);

        IReadOnlyList<IrOp> ops = PaintIn(360.0, 240.0, chart);

        IrRect plot = PlotOf(ops);
        double reach = (Advance(Text(ops, LongWord)) / 2.0) - ((360.0 - 22.0 + 11.96) / 24.0);
        reach.ShouldBeGreaterThan(18.0);
        (first ? plot.X - 10.0 : 370.0 - plot.X - plot.W).ShouldBe(11.0 + reach, 0.05);
    }

    /// <summary>From right to left the last name stands at the left end of the axis, and the first at its right.</summary>
    [Theory]
    [InlineData(6, true)]
    [InlineData(0, false)]
    public void On_a_reversed_axis_the_outermost_names_change_sides(int at, bool left)
    {
        string[] names = Times(7, "N");
        names[at] = LongWord;
        ChartSpace chart = Columns(names, 0.0);
        ChartAxis[] axes = [chart.PlotArea.Axes[0] with { Scaling = new AxisScaling(null, null, null, true) }, chart.PlotArea.Axes[1] with { Deleted = true }];

        IReadOnlyList<IrOp> ops = PaintIn(360.0, 240.0, chart with { PlotArea = chart.PlotArea with { Axes = axes } });

        IrRect plot = PlotOf(ops);
        double reach = (Advance(Text(ops, LongWord)) / 2.0) - ((360.0 - 22.0 + 11.96) / 14.0);
        reach.ShouldBeGreaterThan(18.0);
        (double toLeft, double toRight) = (plot.X - 10.0, 370.0 - plot.X - plot.W);
        (left ? toLeft : toRight).ShouldBe(11.0 + reach, 0.05);
        (left ? toRight : toLeft).ShouldBe(11.0, 0.05);
    }

    /// <summary>Under a stated skip only the names it draws are counted: four of twelve here, however many stand between them.</summary>
    [Fact]
    public void Under_a_stated_skip_the_names_it_draws_share_the_axis()
    {
        ChartSpace chart = Gapped("columns", 24, [.. Every(6, Times(4, "Indivisible")), (1, "Neighbour"), (7, "Neighbour"), (13, "Neighbour")]);
        chart = Skipping(chart, 2);

        double width = Narrowest(100.0, 400.0, at => LinesUnder(PaintIn(at, 240.0, chart)).Contains("Indivisible"));

        AxisIn(width).ShouldBe(4.0 * (WidthOf(chart, "Indivisible") - 0.05), 0.05);
        LinesUnder(PaintIn(width, 240.0, chart)).ShouldBe(Times(4, "Indivisible"));
    }

    /// <summary>
    /// A name that has no room in its own slot is set in five of them, and broken inside a word if it must be: of ten years of
    /// months each year has five of 120 slots, which three digits fill.
    /// </summary>
    [Fact]
    public void A_name_among_missing_ones_is_as_wide_as_five_slots()
    {
        string[] years = [.. Enumerable.Range(2016, 10).Select(static year => $"{year}")];
        ChartSpace chart = Gapped("columns", 120, Every(12, years));

        LinesUnder(PaintIn(430.0, 240.0, chart)).ShouldBe([.. years.Select(static year => year[..3]), .. years.Select(static year => year[3..])]);

        double width = Narrowest(430.0, 620.0, at => LinesUnder(PaintIn(at, 240.0, chart)).Contains("2016"));
        AxisIn(width).ShouldBe(24.0 * (WidthOf(chart, "2016") - 0.05), 0.05);
    }

    /// <summary>In the room of its own slot a name stays where every piece of it fits, and a hyphen ends one; a longer word takes five.</summary>
    [Theory]
    [InlineData("North-South", new[] { "North-", "South" })]
    [InlineData("North South", new[] { "North", "South" })]
    [InlineData("Northernmost-South", new[] { "Northernmost-South" })]
    public void A_name_whose_pieces_fit_stays_in_its_own_slot(string name, string[] lines)
    {
        ChartSpace chart = Gapped("columns", 12, [(1, "N"), (5, name), (9, "N")]);

        LinesUnder(PaintIn(480.0, 240.0, chart)).Select(static line => line.Trim()).Where(static line => line != "N").ShouldBe(lines);
    }

    /// <summary>A name of more lines than half of the chart holds ends with three dots.</summary>
    [Fact]
    public void A_name_among_missing_ones_is_cut_at_half_of_the_chart()
    {
        ChartSpace chart = Turned(Gapped("columns", 20, [(4, string.Join(' ', Times(30, "words"))), (12, "N")]), 0.0);

        IReadOnlyList<IrOp> ops = PaintIn(300.0, 120.0, chart);

        string[] lines = [.. LinesUnder(ops).Where(static line => line != "N")];
        lines.Length.ShouldBe((int)Math.Floor((120.0 - 22.0) / 2.0 / Line10));
        lines[^1].ShouldEndWith("…");
        PlotOf(ops).H.ShouldBeGreaterThan(30.0);
    }

    /// <summary>Beside lying bars the rows are shared in the same way: six years of sixty months are six names.</summary>
    [Fact]
    public void A_missing_name_beside_lying_bars_takes_no_room()
    {
        string[] years = ["2019", "2020", "2021", "2022", "2023", "2024"];

        string[] words = Words(PaintIn(360.0, 260.0, Gapped("bars", 60, Every(11, years))));

        words.Where(static word => word.StartsWith("20", StringComparison.Ordinal)).Order().ShouldBe(years);
    }

    /// <summary>Beside lying bars a stated skip counts only the names it draws: four of its twelve here, each over the lines of six rows.</summary>
    [Fact]
    public void Beside_lying_bars_a_stated_skip_counts_the_names_it_draws()
    {
        string name = string.Join(' ', Times(40, "words"));
        ChartSpace chart = Skipping(Gapped("bars", 24, Enumerable.Range(0, 24).Where(static at => at % 6 < 2).Select(at => (at, name))), 2);

        IReadOnlyList<IrOp> ops = PaintIn(200.0, 260.0, chart);

        int lines = ops.OfType<IrTextOp>().Count(static op => op.Unicode.StartsWith("words", StringComparison.Ordinal));
        lines.ShouldBe(4 * (int)Math.Floor(6.0 * PlotOf(ops).H / 24.0 / Line10));
    }

    /// <summary>Long names under a stated skip stand aslant where the room they share holds a slanted line, though one slot does not.</summary>
    [Theory]
    [InlineData(150.0, true)]
    [InlineData(70.0, false)]
    public void Names_that_a_skip_keeps_turn_by_the_room_they_share(double width, bool aslant)
    {
        IReadOnlyList<IrOp> ops = PaintIn(width, 240.0, Skipping(Gapped("columns", 12, Every(4, Times(3, LongWord))), 1));

        (PlotOf(ops).W / 12.0).ShouldBeLessThan(Slanted);
        double[][] turned = TurnedUnder(ops);
        turned.Length.ShouldBe(3);
        turned.ShouldAllBe(name => (name[2] - name[0] > 2.0 * Line10) == aslant);
    }

    /// <summary>
    /// A name of several words that has no room on one line is wrapped in the two slots that the skip gives it, and not in all
    /// that is empty beside it.
    /// </summary>
    [Fact]
    public void Under_a_stated_skip_a_name_keeps_to_the_slots_of_its_step()
    {
        string name = string.Join(' ', Times(8, "Words"));

        LinesUnder(PaintIn(480.0, 240.0, Skipping(Gapped("columns", 24, Every(12, name, name)), 2))).Select(static line => line.Trim()).ShouldBe(Times(16, "Words"));
    }

    /// <summary>Aslant three names of twelve are drawn where three lines have room, and not every second category alone.</summary>
    [Fact]
    public void Names_aslant_among_missing_ones_are_all_there()
    {
        IReadOnlyList<IrOp> ops = PaintIn(160.0, 240.0, Turned(Gapped("columns", 12, [(1, "Words"), (5, "Words"), (9, "Words")]), -45.0));

        (PlotOf(ops).W / 12.0).ShouldBeLessThan(Slanted);
        NamesUnder(ops).ShouldBe(3);
    }

    /// <summary>Twelve names on end, one at every second category, are thinned by their own number: eight lines hold every second of them.</summary>
    [Fact]
    public void Names_on_end_among_missing_ones_are_thinned_by_their_own_number()
    {
        ChartSpace chart = Turned(Gapped("columns", 24, Every(2, Times(12, "Words"))), -90.0);
        double width = Narrowest(80.0, 200.0, at => AxisIn(at) >= 8.0 * Line10);

        NamesUnder(PaintIn(width + 1.0, 240.0, chart)).ShouldBe(12);
    }

    /// <summary>Where a stated skip passes every name by, nothing is written and nothing fails.</summary>
    [Theory]
    [MemberData(nameof(KindsOverTheirNames))]
    public void A_skip_that_passes_every_name_by_writes_none(string kind)
    {
        ChartSpace chart = Gapped(kind, 12, Enumerable.Range(0, 6).Select(static at => ((2 * at) + 1, "Words")));

        IReadOnlyList<IrOp> ops = PaintIn(400.0, 240.0, Skipping(chart, 2));

        NamesUnder(ops).ShouldBe(0);
        PlotOf(ops).H.ShouldBe(PlotOf(PaintIn(400.0, 240.0, Gapped(kind, 12, []))).H, 0.01);
    }

    /// <summary>So where the chart itself draws every second, and every second has no name: the gap is left, and no line.</summary>
    [Theory]
    [InlineData(-90.0, 130.0)]
    [InlineData(-45.0, 160.0)]
    [InlineData(0.0, 200.0)]
    public void A_step_that_passes_every_name_by_writes_none(double turn, double width)
    {
        ChartSpace chart = Gapped("columns", 24, Enumerable.Range(0, 12).Select(static at => ((2 * at) + 1, "Words")));

        IReadOnlyList<IrOp> ops = PaintIn(width, 240.0, Turned(chart, turn));

        NamesUnder(ops).ShouldBe(0);
        PlotOf(ops).H.ShouldBe(PlotOf(PaintIn(width, 240.0, Turned(Gapped("columns", 24, []), turn))).H, 0.01);
    }

    /// <summary>Of names that have no room two at a time the first that is there is drawn, and not the first category's alone.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void The_first_name_that_is_there_is_drawn_alone(int at)
    {
        ChartSpace chart = Gapped("columns", 12, [(at, LongWord), (at + 4, LongWord), (at + 8, LongWord)]);

        IReadOnlyList<IrOp> ops = PaintIn(150.0, 240.0, Turned(chart, 0.0));

        LinesUnder(ops).ShouldBe([LongWord]);
        IrTextOp name = ops.OfType<IrTextOp>().Single(static op => op.Unicode == LongWord);
        IrRect plot = PlotOf(ops);
        (name.XPt + (Advance(name) / 2.0)).ShouldBe(plot.X + ((at + 0.5) * plot.W / 12.0), 0.05);
        name.XPt.ShouldBeGreaterThan(10.0);
    }

    /// <summary>The only name of an axis has the slots beside it, and lines in them where it is longer than the axis.</summary>
    [Fact]
    public void The_only_name_of_a_narrow_axis_is_broken_over_lines()
    {
        IReadOnlyList<IrOp> ops = PaintIn(120.0, 240.0, Turned(Gapped("columns", 12, [(5, LongWord)]), 0.0));

        string[] lines = LinesUnder(ops);
        lines.Length.ShouldBeGreaterThan(1);
        string.Concat(lines).ShouldBe(LongWord);
    }

    /// <summary>The last of the numbers of a series without names keeps its half inside the chart, as a name does.</summary>
    [Fact]
    public void The_last_number_that_is_drawn_keeps_its_half()
    {
        ChartSpace chart = Chart(ColumnPlot() with { Series = [Series(0, "only", [.. Enumerable.Repeat(10.0, 100)]) with { Categories = null }] }, Axes());
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0], chart.PlotArea.Axes[1] with { Deleted = true }] } };

        IReadOnlyList<IrOp> ops = PaintIn(200.0, 240.0, Turned(chart, 0.0));

        IrTextOp last = ops.OfType<IrTextOp>().MaxBy(static op => op.XPt).ShouldNotBeNull();
        last.Unicode.Length.ShouldBe(2);
        IrRect plot = PlotOf(ops);
        double reach = (Advance(last) / 2.0) - ((200.0 - 22.0 + 11.96) / 200.0);
        (210.0 - plot.X - plot.W).ShouldBe(11.0 + reach, 0.05);
    }

    /// <summary>
    /// A slanted row is kept inside the chart by the name that leans out of it: turned anticlockwise by the one at the left,
    /// clockwise by the one at the right, wherever in the file that stands.
    /// </summary>
    [Theory]
    [InlineData(45.0, 4, false, true)]
    [InlineData(45.0, 0, false, false)]
    [InlineData(45.0, 0, true, true)]
    [InlineData(-45.0, 0, false, true)]
    [InlineData(-45.0, 4, false, false)]
    public void A_slanted_row_is_kept_inside_by_the_name_that_leans_out(double turn, int at, bool reversed, bool gives)
    {
        string[] names = Times(5, "B");
        double plain = PlotOf(Row(names)).W;
        names[at] = "A much longer name than the others";

        double given = plain - PlotOf(Row(names)).W;

        (given > 10.0).ShouldBe(gives);
        (given == 0.0).ShouldBe(!gives);

        IReadOnlyList<IrOp> Row(string[] of)
        {
            ChartSpace chart = Columns(of, turn);
            ChartAxis axis = chart.PlotArea.Axes[0];
            return PaintIn(360.0, 220.0, chart with
            {
                PlotArea = chart.PlotArea with { Axes = [axis with { Scaling = new AxisScaling(null, null, null, reversed) }, chart.PlotArea.Axes[1]] },
            });
        }
    }

    // ------------------------------------------------ words that are broken ---

    /// <summary>What is left of a word that is longer than a line shares the next with the words behind it.</summary>
    [Theory]
    [InlineData("bars", 30, 110.0)]
    [InlineData("columns", 30, 420.0)]
    [InlineData("radar", 4, 180.0)]
    public void The_rest_of_a_broken_word_goes_on_with_the_words_behind_it(string kind, int count, double width)
    {
        const string name = LongWord + " a b c";

        IReadOnlyList<IrOp> ops = PaintIn(width, 240.0, Gapped(kind, count, [(1, name)]));

        string[] lines = [.. Words(ops).Where(static line => line.Length > 0 && !char.IsDigit(line[0]))];
        lines.Length.ShouldBeGreaterThan(1);
        string.Concat(lines).Replace(" ", string.Empty, StringComparison.Ordinal).ShouldBe(name.Replace(" ", string.Empty, StringComparison.Ordinal));
        lines[^1].ShouldEndWith(" a b c");
        LongWord.ShouldEndWith(lines[^1][..^6]);
    }

    /// <summary>A letter that is wider than a line has one of its own, and leaves no empty line behind it, also where a line ends there.</summary>
    [Theory]
    [InlineData("WW ab", new[] { "W", "W", "a", "b" })]
    [InlineData("WW\u2028a", new[] { "W", "W", "a" })]
    [InlineData("abW a", new[] { "a", "b", "W", "a" })]
    public void A_letter_wider_than_a_line_has_one_of_its_own(string word, string[] lines)
    {
        var text = new ChartText(Context(), ReportLocation.ForObject("Sheet1", "Chart 1"), default);

        text.Wrap(word, new FontKey("Carlito", false, false), 10.0, 5.5, 10, static _ => 1).ShouldBe(lines);
    }

    /// <summary>A name on end with a line break has the room of its longest line, also where that is cut at half of the chart.</summary>
    [Fact]
    public void A_name_on_end_over_several_lines_stays_inside_the_chart()
    {
        IReadOnlyList<IrOp> ops = PaintIn(300.0, 160.0, Columns(Times(3, $"One\n{LongWord} and the {LongWord}"), -90.0));

        double[][] turned = TurnedUnder(ops);
        turned.Length.ShouldBeGreaterThan(5);
        turned.Max(static name => name[3]).ShouldBeInRange(180.0 - 14.0, 180.0 - 5.0);
    }

    // ------------------------------------------------ names that are not drawn ---

    /// <summary>A name that is thinned out keeps no room under the plot, be it ever so long: level over lines, aslant and on end.</summary>
    [Theory]
    [InlineData(0.0, 9)]
    [InlineData(-45.0, 60)]
    [InlineData(-90.0, 60)]
    public void A_name_that_is_thinned_out_keeps_no_room(double turn, int count)
    {
        string[] brief = Times(count, "Words");
        brief[1] = "unusually";
        string[] broad = [.. brief];
        broad[1] = "An unusually long name that no page shows";

        IReadOnlyList<IrOp> expected = PaintIn(260.0, 240.0, Columns(brief, turn));
        IReadOnlyList<IrOp> ops = PaintIn(260.0, 240.0, Columns(broad, turn));

        NamesUnder(ops).ShouldBe(NamesUnder(expected));
        NamesUnder(ops).ShouldBeLessThan(count);
        PlotOf(ops).ShouldBe(PlotOf(expected));
    }

    /// <summary>Nor beside lying bars, whether the chart thins its names out by itself or the file says so.</summary>
    [Theory]
    [InlineData(60, null)]
    [InlineData(12, 2)]
    public void Beside_lying_bars_a_name_that_is_thinned_out_keeps_no_room(int count, int? skip)
    {
        string[] brief = Times(count, "Words");
        string[] broad = [.. brief];
        broad[1] = "An unusually long name that no page shows";

        IReadOnlyList<IrOp> ops = Lying(broad);

        ops.OfType<IrTextOp>().ShouldNotContain(static op => op.Unicode.StartsWith("An", StringComparison.Ordinal));
        PlotOf(ops).ShouldBe(PlotOf(Lying(brief)));

        IReadOnlyList<IrOp> Lying(string[] names)
        {
            ChartSpace chart = Gapped("bars", count, names.Select(static (name, at) => (at, name)));
            return PaintIn(420.0, 260.0, skip is { } every ? Skipping(chart, every) : chart);
        }
    }

    // ------------------------------------------------ two plots that name one axis ---

    /// <summary>
    /// Two scatters can name the same x axis, as openpyxl writes a second axis: it is one then, over the points of both, with
    /// one row of numbers. Where both value axes are deleted each keeps a scale of its own upright.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_scatters_over_one_x_axis_have_it_once(bool deleted)
    {
        ChartPlot near = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [1, 3, 6], [10, 20, 30], Symbol("square")));
        ChartPlot far = ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(1, [10, 40, 70], [1000, 2000, 3000], Symbol("square"))) with { AxisIds = [ScatterX, 6] };
        ChartSpace chart = ScatterChart(
            [near, far],
            [
                ValueAxisOf(ScatterX, ScatterY) with { MajorGridlines = true },
                ValueAxisOf(ScatterY, ScatterX, deleted: deleted),
                ValueAxisOf(6, ScatterX, deleted: deleted) with { Crosses = AxisCrossing.Maximum },
            ]);

        ChartPlan plan = Plan(chart).ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = Ops(plan);
        IrRect plot = PlotRect(ops);
        List<(double X, double Y)> marks = MarkerCentres(plan);
        marks.Select(mark => (mark.X - plot.X) / plot.W * 80.0).ShouldBe([1.0, 3.0, 6.0, 10.0, 40.0, 70.0], 1e-6);
        marks.Select(mark => (plot.Y + plot.H - mark.Y) / plot.H * 35.0).ShouldBe([10.0, 20.0, 30.0, 10.0, 20.0, 30.0], 1e-6);
        LinesUnder(ops).ShouldBe(["0", "10", "20", "30", "40", "50", "60", "70", "80"]);
        ops.OfType<IrLineOp>().Count(op => op.X1 == op.X2 && op.X1 > plot.X + 1.0 && op.X1 < plot.X + plot.W - 1.0 && Math.Abs(op.Y2 - op.Y1) > plot.H - 0.001)
            .ShouldBe(7, "one gridline at each number between the ends");
    }

    /// <summary>Two groups of lying bars over one category axis are on one scale where both value axes are deleted, unlike upright ones.</summary>
    [Theory]
    [InlineData(BarDirection.Bar, 700.0)]
    [InlineData(BarDirection.Column, 35.0)]
    public void Two_groups_of_lying_bars_without_a_value_axis_share_a_scale(BarDirection direction, double top)
    {
        ChartPlot near = ColumnPlot() with { BarDir = direction, Series = [Series(0, "near", [10.0, 20.0, 30.0])] };
        ChartPlot far = ColumnPlot() with { BarDir = direction, Series = [Series(1, "far", [200.0, 400.0, 600.0])], AxisIds = [1, 4] };
        ChartAxis[] axes = [Axes()[0], Axes()[1] with { Deleted = true, MajorGridlines = false }, SecondAxes()[1] with { CrossAxisId = 1, Deleted = true }];
        ChartSpace chart = Chart(near, axes);

        IReadOnlyList<IrOp> ops = Paint(chart with { PlotArea = chart.PlotArea with { Plots = [near, far] } });

        IrRect plot = PlotOf(ops);
        Rects(ops, Accent1).Select(bar => Share(bar) * top).Order().ShouldBe([10.0, 20.0, 30.0], 1e-6);
        Rects(ops, Accent2).Select(bar => Share(bar) * 700.0).Order().ShouldBe([200.0, 400.0, 600.0], 1e-6);

        double Share(IrRect bar) => direction == BarDirection.Bar ? bar.W / plot.W : bar.H / plot.H;
    }
}
