using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §4.8 where a data label meets the rest of its chart: the unit and the ends of its axis, the value the
/// categories cross at, a slice of nothing, and the shape, the size and the direction the file gives its box.
/// </summary>
/// <remarks>The texts are Excel's own for the same numbers; the distances are transcribed from §4.8's table.</remarks>
public sealed partial class ChartRendererTests
{
    /// <summary>What a label is filled with where a test looks for its box.</summary>
    private const uint BoxColour = 0x010203FFu;

    private static DataLabels Boxed => Values with { Fill = Solid(Rgba.FromRgb(1, 2, 3)) };

    // -------------------------------------------------------------------- what it says ---

    /// <summary>
    /// A flag that a part leaves out is on, but in a workbook that Excel 2007 saved last (measured on thirty-one parts): a
    /// program that writes <c>c:showVal</c> alone gets every other part of the label with it, the key of the legend too.
    /// </summary>
    [Theory]
    [InlineData(false, false, false, false, "Alpha, North, 30", true)]
    [InlineData(false, true, false, false, "Alpha, North, 30", true)]
    [InlineData(false, false, true, false, "Alpha, North, 30, 40%", true)]
    [InlineData(false, false, false, true, "Alpha, North, 30", true)]
    [InlineData(false, false, true, true, "Alpha, North, 30, 40%", true)]
    [InlineData(true, false, false, false, "30", false)]
    [InlineData(true, true, false, false, null, false)]
    [InlineData(true, false, true, false, "30", false)]
    [InlineData(true, false, false, true, "30", false)]
    public void A_flag_that_is_left_out_is_on(bool excel2007, bool empty, bool pie, bool onThePlot, string? expected, bool key)
    {
        DataLabels labels = new(false, null, empty ? null : true, null, null, null, null, null, null, null, null) { Fill = Boxed.Fill };
        ChartSeries series = Named(["North", "South"], [30.0, 45.0]) with { Name = "Alpha", Labels = onThePlot ? null : labels };
        ChartPlot plot = (pie ? PiePlot(series) : ColumnPlot() with { Series = [series] }) with { Labels = onThePlot ? labels : null };
        ChartSpace chart = pie ? Chart(plot) : Chart(plot, Axes());

        IReadOnlyList<IrOp> ops = PaintIn(480.0, 300.0, chart with { LastEditedByExcel2007 = excel2007 });

        // A box to each label, and the key a square beside it.
        ops.OfType<IrFillRectOp>().Count(static op => op.Rgba == BoxColour).ShouldBe(expected is null ? 0 : 2);
        ops.OfType<IrFillRectOp>().Count(static op => Math.Abs(op.Rect.W - 5.5) < 1e-9).ShouldBe(key ? 2 : 0);
        if (expected is not null)
        {
            string.Join(' ', ops.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldContain(expected);
        }
    }

    /// <summary>
    /// A point's own label without a flag shows everything too, and beside its own words the key; for Excel 2007 one that has
    /// no words either is not there, and the point has the label of the others.
    /// </summary>
    [Theory]
    [InlineData(false, null, "Alpha, North, 31", 1, true)]
    [InlineData(true, null, "31", 0, false)]
    [InlineData(false, "Own words", "Own words", 1, true)]
    [InlineData(true, "Own words", "Own words", 0, true)]
    public void A_points_label_without_flags_is_everything_or_nothing(bool excel2007, string? words, string expected, int keys, bool moved)
    {
        DataLabels own = new(false, null, null, null, null, null, null, null, null, null, null)
        {
            Runs = words is null ? null : [new ChartTextRun(words, null)],
            Layout = new ManualLayout(null, 0.1, -0.1, null, null, null, null, null, null),
        };
        ChartSeries series = Named(["North", "South"], [31.0, 45.0]) with { Name = "Alpha", Labels = Off with { ShowValue = true, Points = [new PointLabel(0, own)] } };
        IReadOnlyList<IrOp> Drawn(ChartSeries one)
        {
            using var fresh = new ChartRendererTests();
            return fresh.PaintIn(480.0, 300.0, Chart(ColumnPlot() with { Series = [one] }, Axes()) with { LastEditedByExcel2007 = excel2007 });
        }

        IReadOnlyList<IrOp> ops = Drawn(series);

        double plain = Text(Drawn(series with { Labels = Off with { ShowValue = true } }), "31").YBaselinePt;
        (Math.Abs(Text(ops, expected).YBaselinePt - plain) > 1.0).ShouldBe(moved);
        ops.OfType<IrFillRectOp>().Count(static op => Math.Abs(op.Rect.W - 5.5) < 1e-9).ShouldBe(keys);
    }

    /// <summary>
    /// A point's own words are printed whatever its flags say, on a series without another label too, and so are those of the
    /// cells it is linked to (measured).
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Own_words_need_no_flag(bool excel2007, bool ofCells)
    {
        DataLabels bare = new(false, null, null, null, null, null, null, null, null, null, null);
        DataLabels own = ofCells ? bare with { Link = Texts("Own words") } : Off with { Runs = [new ChartTextRun("Own words", null)] };
        ChartSeries series = Named(["North", "South"], [30.0, 45.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        IReadOnlyList<IrOp> ops = PaintIn(480.0, 300.0, Chart(ColumnPlot() with { Series = [series] }, Axes()) with { LastEditedByExcel2007 = excel2007 });

        Text(ops, "Own words");
    }

    /// <summary>§7: a label is kerned from the size its <c>@kern</c> states, from 12 pt where none does, and by no sign.</summary>
    [Theory]
    [InlineData(14.0, null, null, true)]
    [InlineData(12.0, null, null, true)]
    [InlineData(11.0, null, null, false)]
    [InlineData(14.0, 0.0, null, false)]
    [InlineData(14.0, 18.0, null, false)]
    [InlineData(10.0, 10.0, null, true)]
    [InlineData(10.0, null, 10.0, true)]
    [InlineData(14.0, null, 0.0, false)]
    public void A_label_is_kerned_from_twelve_points_on(double sizePt, double? kern, double? run, bool kerned)
    {
        const string Words = "AVx\u2192";
        DataLabels labels = Off with { ShowSeriesName = true, TxPr = Sized(sizePt) with { KerningPt = kern } };
        if (run is not null)
        {
            labels = labels with { ShowSeriesName = false, Points = [new PointLabel(0, Off with { Runs = [new ChartTextRun(Words, Sized(sizePt) with { KerningPt = run })] })] };
        }

        ChartSeries series = Named(["North"], [30.0]) with { Name = Words, Labels = labels };

        double drawn = Text(PaintIn(480.0, 300.0, Chart(ColumnPlot() with { Series = [series] }, Axes())), Words).Glyphs[0].AdvPt;

        drawn.ShouldBe(FirstOf(bold: false, kerned) * sizePt / 14.0, 1e-9);
    }

    /// <summary>A pie's lines to labels that are moved away are drawn where the part does not say, but for Excel 2007.</summary>
    [Theory]
    [InlineData(false, null, true)]
    [InlineData(true, null, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    public void A_pies_leader_lines_that_are_left_out_are_drawn(bool excel2007, bool? stated, bool drawn)
    {
        DataLabels moved = Off with { ShowValue = true, Layout = new ManualLayout(null, 0.2, -0.15, null, null, null, null, null, null) };
        ChartSeries series = Named(["North", "South"], [30.0, 45.0]) with
        {
            Labels = Off with { ShowValue = true, ShowLeaderLines = stated, Points = [new PointLabel(0, moved)] },
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(series)) with { LastEditedByExcel2007 = excel2007 });

        ops.OfType<IrStrokePathOp>().Any(static op => op.Path.Count == 3).ShouldBe(drawn);
    }

    /// <summary>
    /// Beside a percentage the label's own format is the percentage's alone: the value keeps its cell's. Without one the
    /// format is the value's.
    /// </summary>
    [Theory]
    [InlineData(true, null, "30, 21.4%")]
    [InlineData(true, "#,##0 \"EUR\"", "30 EUR, 21.4%")]
    [InlineData(false, "#,##0 \"EUR\"", "3000.0%")]
    public void A_percentages_format_is_not_the_values(bool share, string? cells, string expected)
    {
        ChartSeries series = PieSeries(0, "share", [30.0, 20.0, 50.0, 40.0]);
        series = (cells is null ? series : Coded(series, cells)) with
        {
            Labels = Off with { ShowValue = true, ShowPercent = share, NumberFormat = new NumberFormat("0.0%", SourceLinked: false), Position = "outEnd" },
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(series)));

        string.Join(' ', ops.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldStartWith(expected);
    }

    /// <summary>A label's value is in the unit its axis shows, whether the axis is drawn or not.</summary>
    [Theory]
    [InlineData(1000.0, false, "1200.5")]
    [InlineData(1000.0, true, "1200.5")]
    [InlineData(1_000_000.0, false, "1.2005")]
    [InlineData(null, false, "1200500")]
    public void A_labels_value_is_in_its_axiss_unit(double? unit, bool deleted, string expected)
    {
        ChartAxis upright = Axes()[1] with { Deleted = deleted, DisplayUnits = unit is { } divisor ? new DisplayUnits(divisor, "Units", null) : null };
        ChartPlot[] plots =
        [
            ColumnPlot() with { Series = [Series(0, "one", [1_200_500.0]) with { Labels = Off with { ShowValue = true } }] },
            LinePlot(Line(0, "one", [1_200_500.0, 300_000.0]) with { Labels = Off with { ShowValue = true } }),
            AreaPlot(Sparse(0, "one", [1_200_500.0, 300_000.0]) with { Labels = Off with { ShowValue = true } }),
        ];

        foreach (ChartPlot plot in plots)
        {
            using var one = new ChartRendererTests();
            Text(one.Paint(Chart(plot, [Axes()[0], upright])), expected).ShouldNotBeNull(plot.Element);
        }
    }

    /// <summary>A unit that leaves the axis's own ends numbers, but none of a value far past them, is left off that value.</summary>
    [Fact]
    public void A_value_its_axiss_unit_leaves_no_number_of_is_written_as_it_is()
    {
        ChartSeries series = Series(0, "one", [3e40]) with { Labels = Off with { ShowValue = true } };
        ChartAxis upright = Axes()[1] with { Scaling = new AxisScaling(null, 10.0, null, false), DisplayUnits = new DisplayUnits(1e-300, "Units", null) };

        Text(Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], upright])), "3E+40").ShouldNotBeNull();
    }

    /// <summary>In a scatter's label x follows the unit of its own axis, and y that of the other.</summary>
    [Fact]
    public void A_scatters_label_has_the_unit_of_each_axis()
    {
        ChartSeries series = ScatterSeriesOf(0, [1500.0, 2500.0], [1_200_500.0, 900_000.0], Symbol("square")) with { Labels = Off with { ShowValue = true, ShowCategoryName = true } };
        ChartAxis[] axes =
        [
            ValueAxisOf(ScatterX, ScatterY) with { DisplayUnits = new DisplayUnits(100.0, "Hundreds", null) },
            ValueAxisOf(ScatterY, ScatterX) with { DisplayUnits = new DisplayUnits(1000.0, "Thousands", null) },
        ];

        IReadOnlyList<IrOp> ops = Paint(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, series)], axes));

        string.Concat(ops.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldContain("25, 900");
    }

    // -------------------------------------------------------------------- past the axis ---

    /// <summary>
    /// On an axis from 12 to 22 a chart that says so labels neither the bar under it nor the one over it; one that leaves
    /// the word out labels all four, and moves what would leave the chart back inside.
    /// </summary>
    [Theory]
    [InlineData(false, "20.00 15.00")]
    [InlineData(true, "10.00 20.00 15.00 25.00")]
    public void Values_past_a_stated_axis_have_a_label_only_where_the_chart_allows_it(bool over, string expected)
    {
        ChartSeries series = Series(0, "one", [10.0, 20.0, 15.0, 25.0]) with { Labels = Values };
        ChartAxis[] axes = [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(12.0, 22.0, null, false) }];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, axes) with { LabelsOverMax = over });

        IrTextOp[] labels = [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode.EndsWith(".00", StringComparison.Ordinal))];
        labels.Select(static op => op.Unicode).ShouldBe(expected.Split(' '), ignoreOrder: true);
        if (over)
        {
            Text(ops, "25.00").YBaselinePt.ShouldBe(FrameTop + (LabelHeight / 2.0) + LabelBaseline, 0.001);
        }
    }

    /// <summary>
    /// The label in the middle of a bar that is cut at the top stands in the middle of the whole bar, and has one as long
    /// as that is on the axis; the one inside its end has none.
    /// </summary>
    [Theory]
    [InlineData("ctr", 25.0, true)]
    [InlineData("ctr", 40.0, false)]
    [InlineData("inBase", 40.0, true)]
    [InlineData("inEnd", 25.0, false)]
    public void A_cut_bars_label_goes_by_its_own_place(string place, double value, bool drawn)
    {
        ChartSeries series = Series(0, "one", [value]) with { Labels = Values with { Position = place } };
        ChartAxis[] axes = [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(0.0, 19.0, null, false), MajorUnit = 1.0 }];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, axes) with { LabelsOverMax = false });

        IrTextOp? label = ops.OfType<IrTextOp>().SingleOrDefault(static op => op.Unicode.EndsWith(".00", StringComparison.Ordinal));
        (label is not null).ShouldBe(drawn);
        if (label is not null && place == "ctr")
        {
            IrRect plot = PlotRect(ops);
            (label.YBaselinePt - LabelBaseline).ShouldBe(plot.Y + plot.H - (value / 2.0 / 19.0 * plot.H), 0.001);
        }
    }

    /// <summary>
    /// A point of a line and the curve of an area past the axis have no label either; an area's first band is labelled
    /// from the axis up, and a band that begins on the axis's own values in the middle of all of it.
    /// </summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Points_past_a_stated_axis_go_by_the_same_word(bool over, int labels)
    {
        ChartAxis[] axes = [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(null, 19.0, null, false) }];
        ChartPlot[] plots =
        [
            LinePlot(Line(0, "one", [10.0, 25.0]) with { Labels = Values }),
            AreaPlot(Sparse(0, "one", [10.0, 25.0]) with { Labels = Values }),
            AreaPlot(Sparse(0, "one", [5.0, 5.0]), Sparse(1, "two", [10.0, 25.0]) with { Labels = Values }) with { Grouping = Grouping.Stacked },
        ];

        foreach (ChartPlot plot in plots)
        {
            using var one = new ChartRendererTests();
            IReadOnlyList<IrOp> ops = one.Paint(Chart(plot, axes) with { LabelsOverMax = over });
            ops.OfType<IrTextOp>().Count(static op => op.Unicode is "10.00" or "25.00").ShouldBe(labels, plot.Element + plot.Series.Count);
        }
    }

    // -------------------------------------------------------------------- the crossing ---

    /// <summary>
    /// Where the categories cross at fifty a bar of thirty hangs under the line and has its label under its end, though
    /// thirty is no negative number; one of exactly fifty has no height, and its label stands above the line.
    /// </summary>
    [Fact]
    public void A_bars_label_goes_by_the_side_of_the_crossing()
    {
        ChartSeries series = Series(0, "one", [30.0, 70.0, 50.0, 90.0]) with { Labels = Values };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0] with { CrossesAt = 50.0 }, Axes()[1]]));

        double off = 3.0 + (LabelHeight / 2.0);
        IrRect[] bars = Rects(ops, Accent1);
        double line = bars[0].Y;
        (Text(ops, "30.00").YBaselinePt - LabelBaseline).ShouldBe(bars[0].Y + bars[0].H + off, 0.001);
        (Text(ops, "70.00").YBaselinePt - LabelBaseline).ShouldBe(bars[1].Y - off, 0.001);
        (Text(ops, "50.00").YBaselinePt - LabelBaseline).ShouldBe(line - off, 0.001);
        (Text(ops, "90.00").YBaselinePt - LabelBaseline).ShouldBe(bars[^1].Y - off, 0.001);
    }

    /// <summary>The same beside horizontal bars that all hang from the axis's far end: every label is left of its bar.</summary>
    [Fact]
    public void Bars_from_the_far_end_have_their_labels_left_of_them()
    {
        ChartSeries series = Series(0, "one", [30.0, 70.0]) with { Labels = Values };
        ChartPlot plot = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [series] };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, [Axes()[0] with { Crosses = AxisCrossing.Maximum }, Axes()[1]]));

        IrTextOp label = Text(ops, "30.00");
        (label.XPt + Advance(label) + 3.0 + 3.0).ShouldBe(Rects(ops, Accent1).Min(static bar => bar.X), 0.001);
    }

    // -------------------------------------------------------------------- slices ---

    /// <summary>
    /// A slice of zero is not drawn and has its label where it would be, 1.05 radii out; an empty cell has none. A pie of
    /// nothing but zeros has no labels either.
    /// </summary>
    [Fact]
    public void A_slice_of_zero_has_its_label()
    {
        DataLabels named = Off with { ShowCategoryName = true, ShowPercent = true, Position = "outEnd" };
        ChartSeries series = PieSeries(0, "share", [30.0, 0.0, 30.0, 0.0, 0.0]) with { Labels = named, Values = Sparse(0, "share", [30.0, 0.0, 30.0, 0.0, null]).Values };

        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(series)));

        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "0%").ShouldBe(2);
        ops.OfType<IrTextOp>().ShouldNotContain(static op => op.Unicode == "cat4");
        ops.OfType<IrFillPathOp>().Count().ShouldBe(2, "the two slices");
        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.PieValueSkipped).ShouldBe(2, "the slices are still named");

        // The second begins and ends at the foot of the pie, half-way round.
        double[] centre = ops.OfType<IrFillPathOp>().First().Path[0].Args;
        IrTextOp below = Text(ops, "cat1");
        (below.XPt + (Advance(below) / 2.0)).ShouldBe(centre[0], 0.001);
        below.YBaselinePt.ShouldBeGreaterThan(centre[1] + RadiusOf(ops));

        using var empty = new ChartRendererTests();
        ops = empty.Paint(Chart(PiePlot(PieSeries(0, "share", [0.0, 0.0]) with { Labels = named })));
        ops.OfType<IrTextOp>().ShouldBeEmpty();
    }

    /// <summary>The ring round a labelled pie is a sixteenth of what the title leaves of the chart, not of all of it.</summary>
    [Fact]
    public void Labels_round_a_pie_take_a_part_of_what_the_title_leaves()
    {
        ChartSpace titled = Chart(PiePlot(PieSeries(0, "share", [30.0, 20.0, 50.0]))) with { Title = StyledTitle("Shares of the year") };
        double plain = RadiusOf(Paint(titled));

        using var labelled = new ChartRendererTests();
        ChartPlot plot = PiePlot(PieSeries(0, "share", [30.0, 20.0, 50.0]) with { Labels = Values });
        double radius = RadiusOf(labelled.Paint(titled with { PlotArea = titled.PlotArea with { Plots = [plot] } }));

        plain.ShouldBeLessThan(100.0, "the title takes some of the height");
        (plain - radius).ShouldBe(((2.0 * plain) + 22.0) / 16.0, 0.001);
    }

    // -------------------------------------------------------------------- the box ---

    /// <summary>
    /// A data callout is drawn with its pointer 14.4 pt inside its bar's end, and in a shorter bar at the end itself. Its
    /// foot is a quarter of the side.
    /// </summary>
    [Theory]
    [InlineData(30.0, 14.4)]
    [InlineData(1.0, 0.0)]
    public void A_callout_points_into_its_bar(double value, double reach)
    {
        ChartSeries series = Series(0, "one", [value, 30.0]) with { Labels = Boxed with { Shape = "wedgeRectCallout", Position = "outEnd" } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrRect bar = Rects(ops, Accent1)[0];
        IrTextOp label = ops.OfType<IrTextOp>().First(static op => op.Unicode.EndsWith(".00", StringComparison.Ordinal));
        double[][] points = [.. ops.OfType<IrFillPathOp>().First(static op => op.Rgba == BoxColour).Path.Where(static seg => seg.Cmd != 'Z').Select(static seg => seg.Args)];
        (double X, double Y)[] corners = Corners(label);
        double wide = corners[1].X - corners[0].X;
        points.Length.ShouldBe(7);
        points[0].ShouldBe([corners[0].X, corners[0].Y], 0.001);
        points[2].ShouldBe([corners[3].X, corners[3].Y], 0.001);
        points[4].ShouldBe([bar.X + (bar.W / 2.0), bar.Y + reach], 0.001);
        (points[3][0] - points[5][0]).ShouldBe(wide / 4.0, 0.001);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// The outlines are the presets' own: the pointer leaves the side its tip is off, from the half the tip is over — 7
    /// to 10 twelfths or 2 to 5 —, a tip inside the box makes none, and a name we do not know makes no outline.
    /// </summary>
    [Fact]
    public void Label_shapes_are_the_presets_own()
    {
        var box = new IrRect(100.0, 100.0, 48.0, 24.0);

        double[] Line(string preset, (double X, double Y)? tip) =>
            [.. LabelShape.Of(preset, box, tip).ShouldNotBeNull().Where(static seg => seg.Cmd != 'Z').SelectMany(static seg => seg.Args)];

        Line("wedgeRectCallout", (160.0, 90.0)).ShouldBe([100, 100, 128, 100, 160, 90, 140, 100, 148, 100, 148, 124, 100, 124], 1e-9);
        Line("wedgeRectCallout", (110.0, 150.0)).ShouldBe([100, 100, 148, 100, 148, 124, 120, 124, 110, 150, 108, 124, 100, 124], 1e-9);
        Line("wedgeRectCallout", (60.0, 120.0)).ShouldBe([100, 100, 148, 100, 148, 124, 100, 124, 100, 120, 60, 120, 100, 114], 1e-9);
        Line("wedgeRectCallout", (200.0, 104.0)).ShouldBe([100, 100, 148, 100, 148, 104, 200, 104, 148, 110, 148, 124, 100, 124], 1e-9);
        Line("wedgeRectCallout", (120.0, 110.0)).ShouldBe([100, 100, 148, 100, 148, 124, 100, 124], 1e-9);
        Line("wedgeRoundRectCallout", null).ShouldBe(Line("roundRect", null));

        // A round corner is a sixth of the shorter side.
        LabelShape.Of("roundRect", box, null).ShouldNotBeNull()[0].Args.ShouldBe([100.0 + (24.0 * 0.16667), 100.0], 1e-9);

        // The oval of a callout is open for 22 degrees, on the circle it is a flattened picture of.
        IReadOnlyList<IrPathSeg> oval = LabelShape.Of("wedgeEllipseCallout", box, (124.0, 200.0)).ShouldNotBeNull();
        oval.Select(static seg => seg.Cmd).ShouldBe("MCCCCLZ".ToCharArray());
        oval[0].Args.ShouldBe([124.0 - (24.0 * Math.Sin(Math.PI * 11.0 / 180.0)), 112.0 + (12.0 * Math.Cos(Math.PI * 11.0 / 180.0))], 1e-6);
        oval[4].Args[4..].ShouldBe([124.0 + (24.0 * Math.Sin(Math.PI * 11.0 / 180.0)), 112.0 + (12.0 * Math.Cos(Math.PI * 11.0 / 180.0))], 1e-6);
        oval[5].Args.ShouldBe([124.0, 200.0]);
        LabelShape.Of("ellipse", box, (124.0, 200.0)).ShouldNotBeNull().Count.ShouldBe(6);

        LabelShape.Of("star5", box, null).ShouldBeNull();
    }

    /// <summary>An oval keeps the text's rectangle inside it: its box is √2 times as large each way, and a rounded one a little larger.</summary>
    [Theory]
    [InlineData("ellipse", 1.41421, 0.0)]
    [InlineData("roundRect", 1.0, 0.10822)]
    public void A_shape_is_as_large_as_keeps_its_text_inside(string shape, double times, double more)
    {
        ChartSeries series = Series(0, "one", [30.0]) with { Labels = Boxed with { Shape = shape, Position = "ctr" } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrTextOp label = Text(ops, "30.00");
        double[][] points = [.. ops.OfType<IrFillPathOp>().Single(static op => op.Rgba == BoxColour).Path.Where(static seg => seg.Cmd != 'Z').Select(static seg => seg.Args)];
        double high = points.Max(static at => at[^1]) - points.Min(static at => at[^1]);
        double wide = points.Max(static at => at[^2]) - points.Min(static at => at[^2]);
        high.ShouldBe((LabelHeight * times) + (LabelHeight * more), 0.01);
        wide.ShouldBe(((Advance(label) + 6.0) * times) + (LabelHeight * more), 0.01);
        IrRect bar = Rects(ops, Accent1).ShouldHaveSingleItem();
        label.YBaselinePt.ShouldBe(bar.Y + (bar.H / 2.0) + LabelBaseline, 0.001, "the text stands in the middle");
    }

    /// <summary>A box of another shape is drawn as a rectangle, and the report says so.</summary>
    [Fact]
    public void A_shape_without_a_rule_is_a_rectangle_and_named()
    {
        ChartSeries series = Series(0, "one", [30.0]) with { Labels = Boxed with { Shape = "star5" } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        Rects(ops, BoxColour).ShouldHaveSingleItem().H.ShouldBe(LabelHeight, 0.001);
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Approximated);
        report.Warnings.ShouldContain(static warning => warning.Code == ChartWarnings.DataLabelsApproximated);
        report.Features.Single(static entry => entry.Id == Features.F_CHT_DataLabels).Detail.ShouldNotBeNull().ShouldContain("rectangle");
    }

    /// <summary>A box of a size of its own keeps it, and its text wraps in it; one that says nothing about wrapping is set on one line.</summary>
    [Fact]
    public void A_labels_own_size_and_wrap_are_kept()
    {
        const string Words = "a name of several words that goes on";
        DataLabels named = Boxed with { ShowValue = false, ShowSeriesName = true, Position = "ctr" };
        DataLabels sized = named with { Size = new ManualLayout(null, null, null, 0.3, 0.25, null, null, null, null) };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [Series(0, Words, [30.0]) with { Labels = Off with { Points = [new PointLabel(0, sized)] } }] }, Axes()));

        IrRect box = Rects(ops, BoxColour).ShouldHaveSingleItem();
        (box.W, box.H).ShouldBe((0.3 * 360.0, 0.25 * 240.0));
        ops.OfType<IrTextOp>().Count(static op => op.Unicode.Length > 5).ShouldBe(2, "36 letters in 102 pt");

        using var unwrapped = new ChartRendererTests();
        ops = unwrapped.Paint(Chart(ColumnPlot() with { Series = [Series(0, Words, [30.0]) with { Labels = named with { Body = new TextBody(null, null, NoWrap: true) } }] }, Axes()));
        Text(ops, Words).ShouldNotBeNull();
        Rects(ops, BoxColour).ShouldHaveSingleItem().W.ShouldBe(Advance(Text(ops, Words)) + 6.0, 0.001);
    }

    /// <summary>
    /// Text that runs down or up the page is turned a quarter, in the East Asian directions too; letters that stand
    /// upright under each other are not drawn so, and the report says it.
    /// </summary>
    [Theory]
    [InlineData("vert", "one", true, false)]
    [InlineData("vert270", "one", true, false)]
    [InlineData("eaVert", "one", true, false)]
    [InlineData("eaVert", "一", true, true)]
    [InlineData("wordArtVert", "one", false, true)]
    [InlineData("horz", "one", false, false)]
    public void Text_down_the_page_is_turned_and_upright_letters_are_named(string way, string name, bool turned, bool reported)
    {
        DataLabels labels = Boxed with { ShowValue = false, ShowSeriesName = true, Position = "ctr", Body = new TextBody(null, way, NoWrap: false) };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [Series(0, name + name + name, [30.0]) with { Labels = labels }] }, Axes()));

        IrRect box = Rects(ops, BoxColour).ShouldHaveSingleItem();
        (turned ? box.W : box.H).ShouldBeLessThan(turned ? box.H : box.W);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(reported ? FeatureStatus.Approximated : FeatureStatus.Rendered);
    }

    // ------------------------------------------------------- what is left unsaid ---

    /// <summary>
    /// What a <c>c:dLbl</c> shows it says for itself. Its place, its separator, its text, its box and the shape and direction
    /// of that it takes from the series where it is silent: every point silent is drawn as the series alone.
    /// </summary>
    [Theory]
    [InlineData("place")]
    [InlineData("separator")]
    [InlineData("text")]
    [InlineData("fill")]
    [InlineData("edge")]
    [InlineData("shape")]
    [InlineData("direction")]
    public void What_a_points_label_leaves_unsaid_is_the_series(string which)
    {
        DataLabels silent = Off with { ShowValue = true, ShowSeriesName = true };
        DataLabels boxed = silent with { Fill = Boxed.Fill };
        (DataLabels stated, DataLabels without) = which switch
        {
            "place" => (silent with { Position = "inBase" }, silent),
            "separator" => (silent with { Separator = "; " }, silent),
            "text" => (silent with { TxPr = Sized(14.0) }, silent),
            "fill" => (boxed, silent),
            "edge" => (silent with { Line = new LineStyle(Rgba.Black, 0.75, NoLine: false, UnappliedTransforms: false, SubstitutedSystemColor: false) }, silent),
            "shape" => (boxed with { Shape = "ellipse" }, boxed),
            _ => (silent with { Body = new TextBody(null, "vert", NoWrap: false) }, silent),
        };

        string[] all = Drawn(stated);

        Drawn(stated with { Points = [new PointLabel(0, silent), new PointLabel(1, silent)] }).ShouldBe(all);
        Drawn(without).ShouldNotBe(all, "else the row holds nothing");

        static string[] Drawn(DataLabels labels)
        {
            using var one = new ChartRendererTests();
            ChartSeries series = Series(0, "one", [30.0, 45.0]) with { Labels = labels };
            return [.. one.PaintIn(700.0, 300.0, Chart(ColumnPlot() with { Series = [series] }, Axes())).Select(static op => Written(op) + op)];
        }
    }

    /// <summary>A label's number goes through the format of its own cell, where the cache states one for that point alone.</summary>
    [Fact]
    public void A_labels_number_takes_its_own_cells_format()
    {
        ChartSeries series = Coded(Series(0, "one", [10.0, 20.0]), "0.0") with { Labels = Off with { ShowValue = true } };
        series = series with { Values = series.Values! with { Points = [series.Values.Points[0], series.Values.Points[1] with { FormatCode = "0.000" }] } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        Text(ops, "10.0").ShouldNotBeNull();
        Text(ops, "20.000").ShouldNotBeNull();
    }

    /// <summary>Every field of a label's own text is filled in, and the text that a program left in it is not printed.</summary>
    [Theory]
    [InlineData("SERIESNAME", false, "share")]
    [InlineData("CATEGORYNAME", false, "cat1")]
    [InlineData("VALUE", false, "30")]
    [InlineData("PERCENTAGE", false, "60%")]
    [InlineData("XVALUE", true, "2.5")]
    [InlineData("YVALUE", true, "4")]
    public void A_field_of_a_labels_own_text_is_filled_in(string field, bool scatter, string expected)
    {
        DataLabels own = Off with { Runs = [new ChartTextRun("is ", null), new ChartTextRun("[STALE]", null) { Field = field }] };
        DataLabels labels = Off with { Points = [new PointLabel(1, own)] };
        ChartSpace chart = scatter
            ? ScatterChart([ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [1.5, 2.5], [3, 4], Symbol("square")) with { Labels = labels })])
            : Chart(PiePlot(PieSeries(0, "share", [20.0, 30.0]) with { Labels = labels }));

        string.Concat(Paint(chart).OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldContain("is " + expected);
    }

    /// <summary>A scatter whose x cells hold words has them for its categories, in its labels too.</summary>
    [Fact]
    public void A_scatter_over_words_has_them_in_its_labels()
    {
        ChartSeries series = ScatterSeriesOf(0, [1, 2], [3, 4], Symbol("square")) with { XValues = Texts("north", "south"), Labels = Off with { ShowCategoryName = true } };

        string[] texts = [.. Paint(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, series)])).OfType<IrTextOp>().Select(static op => op.Unicode)];

        texts.ShouldContain("north");
        texts.ShouldContain("south");
    }

    /// <summary>
    /// The half marker that a label keeps off its point is that of the point's own marker; without a <c>c:marker</c> it is
    /// §8's automatic size, 7 pt on a line of 2.25.
    /// </summary>
    [Theory]
    [InlineData(8, 20, 20.0)]
    [InlineData(8, null, 8.0)]
    [InlineData(null, null, 7.0)]
    public void A_label_keeps_off_its_points_own_marker(int? size, int? own, double counted)
    {
        ChartSeries series = Line(0, "one", [10.0, 20.0, 30.0], size is null ? null : new Marker("square", size, null, null)) with
        {
            Labels = Values,
            Points = own is null ? [] : [new DataPoint(1, Fill: null, Line: null, new Marker("square", own, null, null), Explosion: null)],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()));

        double point = PlotRect(ops).X + (PlotRect(ops).W / 2.0);
        Text(ops, "20.00").XPt.ShouldBe(point + 3.0 + (counted / 2.0) + 3.0, 0.001);
    }

    /// <summary>A label inside the end of a bar that is lower than the label stands 3 pt from the bar's foot, over its end.</summary>
    [Fact]
    public void A_label_inside_the_end_is_no_nearer_to_the_foot_than_three_points()
    {
        ChartSeries series = Series(0, "one", [1.0, 30.0]) with { Labels = Values with { Position = "inEnd" } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrRect low = Rects(ops, Accent1)[0];
        low.H.ShouldBeLessThan(LabelHeight);
        Text(ops, "1.00").YBaselinePt.ShouldBe(low.Y + low.H - 3.0 - (LabelHeight / 2.0) + LabelBaseline, 0.001);
    }

    /// <summary>
    /// The part of a stacked area that begins under a stated end of the axis has its label in the middle of the whole part:
    /// from 10 to 40 at 25, though the plot begins at 20.
    /// </summary>
    [Fact]
    public void A_cut_part_of_an_area_is_labelled_in_the_middle_of_all_of_it()
    {
        ChartPlot plot = AreaPlot(Sparse(0, "under", [10.0, 10.0, 10.0]), Sparse(1, "over", [30.0, 30.0, 30.0]) with { Labels = Values }) with { Grouping = Grouping.Stacked };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(20.0, 50.0, null, false), CrossBetween = CrossBetween.Between }]));

        IrTextOp[] labels = [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode == "30.00")];
        labels.Select(op => ValueAt(ops, op.YBaselinePt - LabelBaseline)).ShouldBe([25.0, 25.0, 25.0], 0.01);
    }

    /// <summary>The one name of an area whose middle is between two points stands in the middle of the area there.</summary>
    [Fact]
    public void An_areas_one_name_stands_in_the_middle_of_the_area_between_two_points()
    {
        ChartSpace chart = Chart(AreaPlot(Sparse(0, "alone", [10.0, 30.0]) with { Labels = Off with { ShowSeriesName = true } }), Axes());

        IReadOnlyList<IrOp> ops = Paint(chart);

        ValueAt(ops, Text(ops, "alone").YBaselinePt - LabelBaseline).ShouldBe(10.0, 0.01, "half of the 20 between 10 and 30");
    }

    /// <summary>
    /// A word that is broken for its length is not broken inside a character that takes two code units, though the first of
    /// them would still have had its place: so in a chart too narrow for one such character.
    /// </summary>
    [Theory]
    [InlineData(360.0)]
    [InlineData(60.0)]
    public void A_broken_word_keeps_its_characters_whole(double width)
    {
        string word = string.Concat(Enumerable.Repeat("\U0001D400", 60));
        ChartSeries series = Series(0, word, [30.0]) with { Labels = Off with { ShowSeriesName = true, Position = "ctr", TxPr = Sized(18.0) } };

        IrTextOp[] lines =
            [.. PaintIn(width, 240.0, Chart(ColumnPlot() with { Series = [series] }, Axes())).OfType<IrTextOp>().Where(static op => op.Unicode.Any(char.IsSurrogate))];

        lines.Length.ShouldBeGreaterThan(1);
        lines.Select(static line => line.Unicode.TrimEnd('…')).ShouldAllBe(static line => line.Length % 2 == 0 && char.IsHighSurrogate(line[0]));
    }

    /// <summary>A format that leaves the width of a character free leaves a blank there, after the number of an axis too (§5).</summary>
    [Fact]
    public void The_room_a_format_leaves_for_a_bracket_is_a_blank()
    {
        ChartSeries series = Coded(Series(0, "one", [10.0, 20.0]), "0.0_);(0.0)") with
        {
            Labels = Off with { Points = [new PointLabel(0, Off with { Runs = [new ChartTextRun("[VALUE]", null) { Field = "VALUE" }, new ChartTextRun("each", null)] })] },
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        ops.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldContain("5.0 ", "the axis has the format of the cells");
        string.Concat(ops.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldContain("10.0 each");
    }
}
