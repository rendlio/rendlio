using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §2 and §5 on the names of categories, in every kind of chart that has some: a cell that is empty, a list that is
/// longer or shorter than the values, a line break inside a name, and a stated turn of nothing.
/// </summary>
public sealed partial class ChartRendererTests
{
    private static readonly string[] Kinds = ["columns", "bars", "line", "area", "stock", "radar", "pie", "doughnut"];

    /// <summary>The kinds of chart that name their categories, on an axis or in a legend.</summary>
    public static TheoryData<string> NamingKinds => [.. Kinds];

    /// <summary>The same without the round ones, whose names are in the legend alone.</summary>
    public static TheoryData<string> KindsWithAnAxis => [.. Kinds.Except(["pie", "doughnut"])];

    /// <summary>A chart of one series, whose categories are named where the kind names them.</summary>
    private static ChartSpace OfKind(string kind, ChartSeries series) => kind switch
    {
        "columns" => Chart(ColumnPlot() with { Series = [series] }, Axes()),
        "bars" => Chart(ColumnPlot() with { Series = [series], BarDir = BarDirection.Bar }, Axes()),
        "line" => Chart(LinePlot(series with { Marker = NoMarker() }), Axes()),
        "area" => Chart(AreaPlot(series), Axes()),
        "stock" => Chart(Stock(HighLow, series with { Marker = NoMarker() }), Axes()),
        "radar" => Chart(Radar(series with { Marker = NoMarker() }), RadarAxes()),
        "pie" => Chart(PiePlot(series)) with { Legend = RightLegend() },
        _ => Chart(Doughnut(50, series)) with { Legend = RightLegend() },
    };

    /// <summary>A series over names of which some are empty cells, that is absent from the file's cache.</summary>
    private static ChartSeries Over(string?[] names, params double[] values)
    {
        ChartSeries series = Series(0, "only", values);
        return series with
        {
            Categories = new DataRef(
                true,
                false,
                false,
                names.Length,
                null,
                [.. names.Select(static (name, at) => (name, at)).Where(static one => one.name is not null).Select(static one => new CachePoint(one.at, null, one.name, null))]),
        };
    }

    private static string[] Words(IReadOnlyList<IrOp> ops) => [.. ops.OfType<IrTextOp>().Select(static op => op.Unicode.Trim())];

    // --------------------------------------------------------------- §2's names ---

    /// <summary>
    /// A category whose cell is empty has no name, and neither has one behind a list that is too short. Only a series that
    /// states no categories counts them.
    /// </summary>
    [Theory]
    [MemberData(nameof(NamingKinds))]
    public void A_category_without_a_name_has_none(string kind)
    {
        Words(Paint(OfKind(kind, Over(["Ann", null, "Cid"], 10.0, 20.0, 30.0)))).ShouldNotContain("2");

        using var brief = new ChartRendererTests();
        string[] words = Words(brief.Paint(OfKind(kind, Over(["Ann"], 11.0, 22.0, 33.0))));
        words.ShouldContain("Ann");
        words.ShouldNotContain("2");
        words.ShouldNotContain("3");

        using var bare = new ChartRendererTests();
        words = Words(bare.Paint(OfKind(kind, Series(0, "only", [11.0, 22.0, 33.0]) with { Categories = null })));
        words.ShouldContain("2");
        words.ShouldContain("3");
    }

    /// <summary>There are as many categories as values: a name behind the last of those is that of nothing.</summary>
    [Theory]
    [MemberData(nameof(NamingKinds))]
    public void A_name_without_a_value_makes_no_category(string kind)
    {
        string[] words = Words(Paint(OfKind(kind, Over(["Ann", "Bob", "Cid", "Gus", "Hal"], 10.0, 20.0, 30.0))));

        words.ShouldContain("Cid");
        words.ShouldNotContain("Gus");
        words.ShouldNotContain("Hal");
    }

    /// <summary>Three columns are three columns, however many names stand over them.</summary>
    [Fact]
    public void Names_without_values_take_no_room()
    {
        IReadOnlyList<IrOp> ops = Paint(OfKind("columns", Over(["Ann", "Bob", "Cid", "Gus", "Hal"], 10.0, 20.0, 30.0)));

        IrRect[] bars = Bars(ops);
        (bars[1].X - bars[0].X).ShouldBe(PlotRect(ops).W / 3.0, 0.001);
    }

    /// <summary>
    /// Where every name is empty the plot keeps the distance that names would have from it, and no line for them; a radar
    /// keeps nothing.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Names_that_are_all_empty_keep_their_distance_and_no_line(string? nothing)
    {
        string?[] none = [nothing, nothing, nothing];
        double[] values = [10.0, 20.0, 30.0];

        IrRect under = PlotRect(Paint(OfKind("columns", Over(none, values))));
        (under.Y + under.H).ShouldBe(FrameBottom - UnderBand + Line10, 0.001);

        using var lying = new ChartRendererTests();
        IReadOnlyList<IrOp> named = lying.Paint(OfKind("bars", Over(["Ann", "Ann", "Ann"], values)));
        using var blank = new ChartRendererTests();
        PlotRect(blank.Paint(OfKind("bars", Over(none, values)))).X
            .ShouldBe(PlotRect(named).X - named.OfType<IrTextOp>().Where(static op => op.Unicode == "Ann").Max(Advance), 0.001);

        using var round = new ChartRendererTests();
        Spokes(round.Paint(OfKind("radar", Over(none, values)))).ShouldAllBe(static spoke => Math.Abs(Length(spoke) - BareRadius) < 0.001);
    }

    // ----------------------------------------------------- line breaks in a name ---

    /// <summary>A name with a line break is two lines, and its words are not glued together, in every kind of chart.</summary>
    [Theory]
    [MemberData(nameof(KindsWithAnAxis))]
    public void A_line_break_in_a_name_begins_a_line(string kind)
    {
        IReadOnlyList<IrOp> ops = Paint(OfKind(kind, Over(["Ann", "Speed\nof work", "Cid"], 10.0, 20.0, 30.0)));

        string[] words = Words(ops);
        words.ShouldContain("Speed");
        words.ShouldContain("of work");
        words.ShouldNotContain(static text => text.StartsWith("Speedo", StringComparison.Ordinal));
        IrTextOp[] lines = [Text(ops, "Speed"), Text(ops, "of work")];
        (lines[1].YBaselinePt - lines[0].YBaselinePt).ShouldBe(Line10, 0.02);
    }

    /// <summary>Under the plot a break before the first word, after the last or beside another one is a line without words.</summary>
    [Theory]
    [InlineData("Speed", 1)]
    [InlineData("Speed\nof work", 2)]
    [InlineData("Speed\n", 2)]
    [InlineData("\nSpeed", 2)]
    [InlineData("Speed\n\nof work", 3)]
    public void Every_break_in_a_name_is_a_line(string name, int lines)
    {
        IrRect plot = PlotRect(Paint(OfKind("columns", Over(["Ann", name, "Cid"], 10.0, 20.0, 30.0))));

        (plot.Y + plot.H).ShouldBe(FrameBottom - UnderBand - ((lines - 1) * Line10), 0.01);
    }

    /// <summary>
    /// A name can have a line break in every second of its thirty thousand characters. It is read as far as the chart is
    /// high, and not once for each of them.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public void A_name_of_thousands_of_lines_is_read_as_far_as_the_chart_is_high(int? skip)
    {
        ChartSpace chart = Columns(Times(20, string.Concat(Enumerable.Repeat("a\n", 15_000))), 0.0, skip);
        long before = GC.GetAllocatedBytesForCurrentThread();

        string[] words = Words(Paint(chart));

        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(150_000_000, "line by line they take more than ten times that");
        words.Count(static word => word == "a").ShouldBe(20 * 20, "240 pt are not quite twenty lines");
    }

    /// <summary>
    /// A name on end has its lines beside each other, each in the middle of the longest; one aslant has the first alone, and
    /// what says that there is more.
    /// </summary>
    [Fact]
    public void The_lines_of_a_turned_name_stand_beside_each_other_or_are_one()
    {
        double[] onEnd = Across(-90.0, "HHHH\nHHHH");
        (onEnd[1] - onEnd[0]).ShouldBe(Across(-90.0, "HHHH")[1] - Across(-90.0, "HHHH")[0] + Line10, 0.02, "two lines");
        onEnd.Average().ShouldBe(Across(-90.0, "HHHH").Average(), 0.02, "about the middle of the slot");

        // Aslant it is as long as its first line with three dots, which the one without a break has not got.
        double[] aslant = Across(-45.0, "HHHH\nHHHH");
        double single = Across(-45.0, "HHHH")[1] - Across(-45.0, "HHHH")[0];
        double written = Across(-45.0, "HHHH…")[1] - Across(-45.0, "HHHH…")[0];
        (aslant[1] - aslant[0]).ShouldBe(written, 0.02);
        written.ShouldBeGreaterThan(single + 2.0);

        double[] Across(double turn, string name)
        {
            using var one = new ChartRendererTests();
            IReadOnlyList<IrOp> ops = one.Paint(Turned(OfKind("columns", Over([null, name, null], 10.0, 20.0, 30.0)), turn));
            double floor = PlotRect(ops).Y + PlotRect(ops).H;
            double[] xs =
            [
                .. ops.OfType<IrFillPathOp>()
                    .Where(op => op.Path.All(seg => seg.Cmd == 'Z' || seg.Args[^1] > floor))
                    .SelectMany(static op => op.Path.Where(static seg => seg.Cmd != 'Z').Select(static seg => seg.Args[^2])),
            ];
            return [xs.Min(), xs.Max()];
        }
    }

    /// <summary>
    /// The shorter of two lines beside each other stands in the middle of the longer, and not at the axis: on its right where
    /// the name reads upwards, and on its left where it reads downwards.
    /// </summary>
    [Theory]
    [InlineData(-90.0)]
    [InlineData(90.0)]
    public void A_short_line_of_a_name_on_end_stands_in_the_middle_of_the_long_one(double turn)
    {
        IReadOnlyList<IrOp> ops = Paint(Turned(OfKind("columns", Over([null, "HHHHHH\nHH", null], 10.0, 20.0, 30.0)), turn));

        double floor = PlotRect(ops).Y + PlotRect(ops).H;
        IrPathSeg[][] outlines =
        [
            .. ops.OfType<IrFillPathOp>()
                .Select(static op => op.Path.Where(static seg => seg.Cmd != 'Z').ToArray())
                .Where(path => path.Min(static seg => seg.Args[^1]) > floor),
        ];
        outlines.Length.ShouldBe(2);
        double[][] lines = [.. outlines.Select(static path => path.Select(static seg => seg.Args[^1]).ToArray())];
        (lines[0].Min() + lines[0].Max()).ShouldBe(lines[1].Min() + lines[1].Max(), 0.02);
        (lines[1].Min() - lines[0].Min()).ShouldBeGreaterThan(5.0);
        (outlines[1].Min(static seg => seg.Args[^2]) - outlines[0].Min(static seg => seg.Args[^2])).ShouldBe(turn < 0.0 ? Line10 : -Line10, 0.02);
    }

    /// <summary>A name of blanks alone is a name, which has a line and nothing on it.</summary>
    [Theory]
    [MemberData(nameof(NamingKinds))]
    public void A_name_of_blanks_is_drawn(string kind)
    {
        foreach (string blank in (string[])[" ", "    ", "\n", " \n "])
        {
            using var one = new ChartRendererTests();
            Words(one.Paint(OfKind(kind, Over([blank, "Bob", blank], 10.0, 20.0, 30.0)))).ShouldContain("Bob");
        }
    }

    /// <summary>A name that is empty, or blanks alone, stands first and last among others that are set over two lines each.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_name_of_nothing_stands_among_names_of_two_lines(string nothing)
    {
        string[] words = Words(Paint(Columns([nothing, .. Times(4, "Indivisible words"), nothing], 0.0)));

        words.Count(static text => text == "Indivisible").ShouldBe(4);
        words.Count(static text => text == "words").ShouldBe(4);
    }

    // ---------------------------------------------------- a stated turn of nothing ---

    /// <summary>
    /// Names that the file keeps level are never set aslant: they are broken into lines, and where a word is wider than one
    /// slot every n-th is named. Without the turn the same names stand aslant.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public void Names_with_a_stated_turn_of_nothing_stay_level(int? skip)
    {
        string[] names = [.. Enumerable.Repeat("Indivisible words", 12)];
        ChartSpace chart = OfKind("columns", Over(names, [.. Enumerable.Repeat(10.0, 12)]));
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { TickLabelSkip = skip }, chart.PlotArea.Axes[1]] } };

        IReadOnlyList<IrOp> aslant = Paint(chart);
        Words(aslant).ShouldNotContain("words", "drawn as outlines");

        using var level = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = level.Paint(Turned(chart, 0.0));
        string[] words = Words(ops);

        // A slot is 27 pt and the longer word 45: every second category has the room for it. A stated skip is kept, and the
        // names stand whole on one line, each over its neighbours, as Excel has them.
        words.Count(static text => text == "words").ShouldBe(skip is null ? 6 : 0);
        words.Count(static text => text == "Indivisible").ShouldBe(skip is null ? 6 : 0);
        words.Count(static text => text == "Indivisible words").ShouldBe(skip is null ? 0 : 12);
        level.Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.TurnedTextOutlined);
    }

    /// <summary>The last name that is drawn ends inside the chart, and it is not always the last there is.</summary>
    [Fact]
    public void The_last_level_name_that_is_drawn_is_kept_inside_the_chart()
    {
        // Eight slots and every third named: the seventh is the last that has a name on the page, and the eighth has a long one.
        string[] names = [.. Enumerable.Range(0, 8).Select(static at => at == 7 ? "An unusually long last name of a category" : at == 6 ? "Broad and wide" : "N")];
        ChartSpace chart = OfKind("columns", Over(names, [.. Enumerable.Repeat(10.0, 8)]));
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { TickLabelSkip = 3 }, chart.PlotArea.Axes[1]] } };

        IrRect with = PlotRect(Paint(Turned(chart, 0.0)));

        names[7] = "N";
        using var plain = new ChartRendererTests();
        ChartSpace brief = OfKind("columns", Over(names, [.. Enumerable.Repeat(10.0, 8)]));
        brief = brief with { PlotArea = brief.PlotArea with { Axes = [brief.PlotArea.Axes[0] with { TickLabelSkip = 3 }, brief.PlotArea.Axes[1]] } };
        PlotRect(plain.Paint(Turned(brief, 0.0))).W.ShouldBe(with.W, 0.001);
    }
}
