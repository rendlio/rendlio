using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.7 to §3.9 where the file states more than Excel's own charts do: looks of a radar's rings, spokes, marks and
/// numbers, a stock chart's dashes and edges, what the legend calls several rings, and what the report says of each.
/// </summary>
public sealed partial class ChartRendererTests
{
    // --------------------------------------------------------- how large it is ---

    /// <summary>
    /// A second pair of axes takes a third of its ascent from the circle also where its names are deleted: Excel prints a
    /// radius of 95.82 pt here, and 98.9 without the second pair.
    /// </summary>
    [Fact]
    public void A_second_pair_without_names_makes_a_radar_smaller()
    {
        Spokes(Paint(TwoRadars())).ShouldAllBe(static spoke => Math.Abs(Length(spoke) - (NamedRadius - (Ascent10 / 3.0))) < 0.001);
        (NamedRadius - (Ascent10 / 3.0)).ShouldBe(95.82, 0.15);
    }

    /// <summary>A stated outer rectangle keeps 6 pt beside the names too, where it is their width that leaves less.</summary>
    [Fact]
    public void A_radars_names_keep_their_distance_inside_a_stated_rectangle()
    {
        ManualLayout layout = new(LayoutTarget.Outer, 0.375, 0.25, 0.25, 0.5, LayoutMode.Edge, LayoutMode.Edge, null, null);

        IReadOnlyList<IrOp> ops = Paint(WithPlotLayout(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0])), RadarAxes()), layout));

        double radius = 45.0 - Advance(Text(ops, "cat1")) - 0.1 - 6.0;
        radius.ShouldBeLessThan(40.0, "the height would leave 43.9");
        Spokes(ops).Length.ShouldBe(4);
        Spokes(ops).ShouldAllBe(spoke => Math.Abs(Length(spoke) - radius) < 0.001);
    }

    /// <summary>The label of the display units takes nothing from a plot whose rectangle the file states.</summary>
    [Fact]
    public void Display_units_move_no_radar_that_is_laid_out()
    {
        ManualLayout layout = new(LayoutTarget.Inner, 0.25, 0.25, 0.5, 0.5, LayoutMode.Edge, LayoutMode.Edge, null, null);
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { DisplayUnits = new DisplayUnits(10.0, "Tens", new ChartTitle(null, false, null, null)) };

        IReadOnlyList<IrOp> ops = Paint(WithPlotLayout(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0])), axes), layout));

        Text(ops, "Tens").ShouldNotBeNull();
        Spokes(ops).Length.ShouldBe(4, "round the middle of the stated rectangle");
        Spokes(ops).ShouldAllBe(static spoke => Math.Abs(Length(spoke) - 60.0) < 0.001);
    }

    /// <summary>It is the lines of its own numbers that the axis has room for: of 20 pt there are half as many.</summary>
    [Theory]
    [InlineData(10.0, "20")]
    [InlineData(20.0, "50")]
    public void A_radar_has_fewer_rings_where_its_numbers_are_larger(double sizePt, string second)
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = Axes()[1] with { TxPr = Sized(sizePt) };

        IReadOnlyList<IrOp> ops = PaintIn(281.0, 281.0, Chart(Radar(Line(0, "only", [10.0, 35.0, 60.0, 100.0])), axes));

        ValueLabelsOf(ops)[1].ShouldBe(second);
    }

    /// <summary>A frame without room for a radar has none, and the report says so.</summary>
    [Fact]
    public void A_radar_without_room_is_named_in_the_report()
    {
        IReadOnlyList<IrOp> ops = PaintIn(30.0, 12.0, Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0])), RadarAxes()));

        Polylines(ops, Accent1).ShouldBeEmpty();
        Status(Report(), Features.F_CHT_Radar).ShouldBe(FeatureStatus.Approximated);
    }

    // ------------------------------------------------------- what it looks like ---

    /// <summary>The lines of a name beside the plot stand on each other's middle, and together on the height of their point.</summary>
    [Fact]
    public void The_lines_of_a_name_beside_a_radar_stand_round_their_point()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Named(["N", "Received\nlate", "S", "W"], [10.0, 20.0, 30.0, 40.0])), RadarAxes()));

        (IrTextOp first, IrTextOp last) = (Text(ops, "Received"), Text(ops, "late"));
        ((first.YBaselinePt + last.YBaselinePt) / 2.0).ShouldBe(Text(ops, "W").YBaselinePt, 0.001);
        last.YBaselinePt.ShouldBeGreaterThan(first.YBaselinePt + 10.0);
        (last.XPt + (Advance(last) / 2.0)).ShouldBe(first.XPt + (Advance(first) / 2.0), 0.001);
    }

    /// <summary>Rings that state nothing have the greys of every other chart's gridlines, and the minor ones another than the major ones.</summary>
    [Fact]
    public void A_radars_rings_have_the_greys_of_other_gridlines()
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { MinorGridlines = true, MinorUnit = 5.0 };

        uint[] rings = [.. Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0])), axes)).OfType<IrStrokePathOp>()
            .Where(static op => op.Path.Count == 4 && op.Path[3].Cmd == 'Z').Select(static op => op.Rgba).Distinct()];

        using var columns = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = columns.Paint(Chart(ColumnPlot(), [Axes()[0] with { MajorTickMark = TickMark.None }, axes[1] with { MajorTickMark = TickMark.None }]));
        double right = PlotRect(ops).X + PlotRect(ops).W;
        uint[] across = [.. ops.OfType<IrLineOp>().Where(line => line.Y1 == line.Y2 && Math.Abs(line.X2 - right) < 0.001 && line.Y1 < PlotRect(ops).Y + PlotRect(ops).H - 1.0)
            .Select(static line => line.Rgba).Distinct()];

        rings.Length.ShouldBe(2);
        rings.ShouldBe(across);
    }

    /// <summary>A ring and a spoke have the width, the colour and the dashes that the file states for them.</summary>
    [Fact]
    public void A_radars_rings_and_spokes_have_the_lines_the_file_states()
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with
        {
            MajorGridlineLine = RedLine(2.0) with { Dash = [4.0, 3.0] },
            Line = new LineStyle(Rgba.FromRgb(0, 255, 0), 3.0, false, false, false) { Dash = [1.0, 2.0] },
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0])), axes));

        RedStrokes(ops).Count.ShouldBe(4);
        RedStrokes(ops).ShouldAllBe(static ring => ring.WidthPt == 2.0 && Pattern(ring.Dash) == "8 6");
        Spokes(ops).ShouldAllBe(static spoke => spoke.Rgba == 0x00FF00FF && spoke.WidthPt == 3.0 && Pattern(spoke.Dash) == "3 6");
    }

    /// <summary>A mark inwards stands right of the first spoke, and a minor one is shorter than a major one.</summary>
    [Fact]
    public void A_radars_marks_go_to_the_side_the_file_states()
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { MajorGridlines = false, MinorUnit = 5.0, MajorTickMark = TickMark.Inside, MinorTickMark = TickMark.Outside };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0])), axes));

        IrLineOp[] first = [.. ops.OfType<IrLineOp>().Except(Spokes(ops)).Where(static mark => mark.Y1 == mark.Y2 && mark.Y1 < RoundY - 5.0)];
        (double From, double To)[] reach = [.. first.Select(static mark => (Math.Min(mark.X1, mark.X2) - RoundX, Math.Max(mark.X1, mark.X2) - RoundX))];
        reach.Count(static mark => Math.Abs(mark.From) < 0.001 && Math.Abs(mark.To - 3.15) < 0.001).ShouldBe(4, "the major ones");
        reach.Count(static mark => Math.Abs(mark.From + 2.35) < 0.001 && Math.Abs(mark.To) < 0.001).ShouldBeGreaterThanOrEqualTo(4, "the minor ones");
        reach.ShouldAllBe(static mark => mark.From > -2.36 && mark.To < 3.16);
    }

    /// <summary>A number whose format has a colour of its own is drawn in that, as on any value axis (§5).</summary>
    [Fact]
    public void A_radars_negative_numbers_are_red_where_their_format_says_so()
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { Scaling = new AxisScaling(-20.0, 20.0, null, false), NumberFormat = new NumberFormat("0;[Red]-0", SourceLinked: false) };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, -10.0, 20.0])), axes));

        Text(ops, "-20").Rgba.ShouldBe(Red.Value);
        Text(ops, "20").Rgba.ShouldNotBe(Red.Value);
    }

    // ------------------------------------------------------------- its series ---

    /// <summary>A filled series that states no fill has none, and its edge where it states one.</summary>
    [Fact]
    public void A_filled_radar_without_a_fill_has_its_edge_alone()
    {
        ChartSeries series = Line(0, "only", [10.0, 20.0, 30.0]) with { Fill = Hidden, Line = RedLine(1.0) };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series) with { RadarStyle = RadarStyle.Filled }, RadarAxes()));

        ops.OfType<IrFillPathOp>().ShouldBeEmpty();
        RedStrokes(ops).ShouldHaveSingleItem().Path.Count.ShouldBe(4);
    }

    /// <summary>A filled series goes past the rim with a value over the axis's end, and is cut at the plot: its edges keep their direction.</summary>
    [Fact]
    public void A_filled_radar_runs_out_of_its_scale()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 50.0, 30.0, 30.0])) with { RadarStyle = RadarStyle.Filled }, RadarAxes()));

        ops.OfType<IrFillPathOp>().ShouldHaveSingleItem().Path[1].Args.ShouldBe([RoundX + (1.25 * NamedRadius), RoundY], 0.001);
        IrRect cut = ops.OfType<IrClipRectOp>().Last().Rect;
        new[] { cut.X, cut.W }.ShouldBe([RoundX - NamedRadius, 2.0 * NamedRadius], 0.001);
    }

    /// <summary>Where the chart takes <c>#N/A</c> for a blank, a filled series has it in its middle with the other zeros.</summary>
    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 4)]
    public void A_filled_radar_takes_what_is_not_available_for_a_blank_where_the_chart_does(bool asBlank, int corners)
    {
        ChartPlot plot = Radar(Missing(Line(0, "only", [40.0, null, 30.0, 20.0]), 1)) with { RadarStyle = RadarStyle.Filled };

        Paint(Chart(plot, RadarAxes()) with { DispBlanksAs = DisplayBlanks.Zero, NotAvailableAsBlank = asBlank })
            .OfType<IrFillPathOp>().ShouldHaveSingleItem().Path.Count(static at => at.Cmd != 'Z').ShouldBe(corners);
    }

    /// <summary>A value that no page could place is held, and the report says so.</summary>
    [Theory]
    [InlineData(RadarStyle.Marker)]
    [InlineData(RadarStyle.Filled)]
    public void A_radars_value_far_past_its_scale_is_named_in_the_report(RadarStyle style)
    {
        Paint(Chart(Radar(Line(0, "only", [10.0, 1e300, 30.0], NoMarker())) with { RadarStyle = style }, RadarAxes()));

        Status(Report(), Features.F_CHT_Radar).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>A label counts in the axis's display units, and has a line to its point where it was moved away (§4.8).</summary>
    [Fact]
    public void A_radars_labels_count_in_display_units_and_are_led_to_their_points()
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { DisplayUnits = new DisplayUnits(10.0, "Tens", null) };
        DataLabels moved = Values with { Layout = new ManualLayout(null, 0.2, 0.2, null, null, null, null, null, null) };
        ChartSeries series = Line(0, "only", [10.0, 20.0, 30.0, 20.0], NoMarker()) with
        {
            Labels = Values with { ShowLeaderLines = true, LeaderLine = RedLine(1.0), Points = [new PointLabel(1, moved)] },
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), axes));

        Words(ops).Where(static text => text.EndsWith(".00", StringComparison.Ordinal)).ShouldBe(["1.00", "2.00", "3.00", "2.00"]);
        RedStrokes(ops).ShouldHaveSingleItem().Path[0].Args.ShouldBe([RoundX + (NamedRadius / 2.0), RoundY], 0.001);
    }

    /// <summary>A third pair of axes, which Excel has not, is left out of a radar too, and the report names it (§5.1).</summary>
    [Fact]
    public void A_radar_on_a_third_pair_of_axes_is_left_out_and_named()
    {
        ChartSpace chart = TwoRadars();
        ChartPlot third = Radar(Line(2, "third", [1.0, 2.0, 3.0, 4.0])) with { AxisIds = [5, 6] };

        IReadOnlyList<IrOp> ops = Paint(chart with
        {
            PlotArea = chart.PlotArea with
            {
                Plots = [.. chart.PlotArea.Plots, third],
                Axes = [.. chart.PlotArea.Axes, SecondAxes()[0] with { Id = 5, CrossAxisId = 6 }, SecondAxes()[1] with { Id = 6, CrossAxisId = 5 }],
            },
        });

        Polylines(ops, Accent1).Count.ShouldBe(1);
        Polylines(ops, Accent2).Count.ShouldBe(1);
        Polylines(ops, Accent3).ShouldBeEmpty();
        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.SecondaryAxisSeriesNotRendered).ShouldBe(1);
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Unsupported);
    }

    // --------------------------------------------------------- the stock chart ---

    /// <summary>The lines between the series have the dashes the file states, and so has an edge that states no colour.</summary>
    [Fact]
    public void The_lines_and_edges_of_a_stock_chart_have_their_dashes()
    {
        LineStyle dashed = new(null, 2.0, false, false, false) { FillUnstated = true, Dash = [4.0, 3.0] };
        ChartPlot plot = Stock([.. HighLow, .. Drop, .. UpDown], Quotes) with
        {
            HighLowLine = RedLine(2.0) with { Dash = [4.0, 3.0] },
            DropLine = RedLine(3.0) with { Dash = [1.0, 2.0] },
            UpDownBars = new UpDownBars(null, null, dashed, null, dashed),
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        IrLineOp[] lines = [.. ops.OfType<IrLineOp>().Where(static line => line.Rgba == Red.Value)];
        lines.Select(static line => Pattern(line.Dash)).ShouldBe(["3 6", "3 6", "3 6", "8 6", "8 6", "8 6"], "the drop lines come first");
        IrStrokePathOp[] edges = [.. ops.OfType<IrStrokePathOp>().Where(static op => op.Path.Count == 5 && op.WidthPt == 2.0)];
        edges.Length.ShouldBe(3);
        edges.ShouldAllBe(static edge => Pattern(edge.Dash) == "8 6");
    }

    /// <summary>What stands between the series is cut at the plot, where the axis ends before the greatest value.</summary>
    [Fact]
    public void The_lines_of_a_stock_chart_end_with_its_plot()
    {
        ChartAxis[] axes = [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(0.0, 20.0, null, false) }];

        IReadOnlyList<IrOp> ops = Paint(Chart(Stock(HighLow, Quotes) with { HighLowLine = RedLine(1.0) }, axes));

        IrRect plot = PlotRect(ops);
        int line = FirstIndex(ops, static op => op is IrLineOp { Rgba: 0xFF0000FF });
        ((IrLineOp)ops[line]).Y1.ShouldBeLessThan(plot.Y - 50.0, "40 on an axis that ends at 20");
        IrRect cut = ops.Take(line).OfType<IrClipRectOp>().Last().Rect;
        new[] { cut.X, cut.Y, cut.W, cut.H }.ShouldBe([plot.X, plot.Y, plot.W, plot.H], 0.001);
        ops.Take(line).Count(static op => op is IrSaveOp).ShouldBe(ops.Take(line).Count(static op => op is IrRestoreOp) + 1, "the cut still holds there");
    }

    /// <summary>A day that ends where it began has no height to fill, and no gradient that the page would miss.</summary>
    [Fact]
    public void A_bar_without_a_height_misses_no_gradient()
    {
        ChartPlot plot = Stock(UpDown, Quote(0, "open", [20.0]), Quote(1, "close", [20.0])) with
        {
            UpDownBars = new UpDownBars(150, Banded(Down, RedGoldBlue), RedLine(1.0), null, null),
        };

        RedStrokes(Paint(Chart(plot, Axes()))).ShouldHaveSingleItem();

        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>A bar that states its effects and no fill still has its fill from the chart's style, gradient and all (§7).</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_bar_that_leaves_its_fill_to_the_style_is_named(bool filled, bool named)
    {
        ChartSeries[] quotes = [Quote(0, "open", [10.0]) with { StatesEffectList = true }, Quote(1, "close", [20.0]) with { StatesEffectList = true }];
        ChartPlot plot = Stock(UpDown, quotes) with
        {
            UpDownBars = new UpDownBars(150, filled ? Solid(0x00FF00) : null, NoEdge, null, NoEdge) { UpStatesEffectList = true },
        };

        Paint(Chart(plot, Axes()) with { Style = 26 });

        Report().Features.Any(static entry => entry.Id == Features.F_CHT_SeriesColors && entry.Status == FeatureStatus.Approximated).ShouldBe(named);
    }

    // ------------------------------------------------------------ the doughnut ---

    /// <summary>
    /// Of several rings that are listed each has the look of its first point, its own colour otherwise, and the name that
    /// Excel gives a series without one.
    /// </summary>
    [Fact]
    public void Several_rings_are_listed_under_their_names_in_the_look_of_their_first_points()
    {
        ChartSeries own = PieSeries(2, "own", [50.0, 50.0]) with { Points = [new DataPoint(0, Solid(0x00FF00), RedLine(1.5), null, null)] };
        ChartPlot[] plots = [Doughnut(50, PieSeries(0, "first", [50.0, 50.0]), PieSeries(1, "gone", [1.0, 1.0]) with { Name = null }), PiePlot(own)];

        IReadOnlyList<IrOp> ops = Paint(Combo([], plots) with { Legend = RightLegend() });

        Words(ops).ShouldBe(["first", "Series2", "own"]);
        IrRect[] samples = [.. ops.OfType<IrFillRectOp>().Skip(1).Select(static op => op.Rect)];
        ops.OfType<IrFillRectOp>().Skip(1).Select(static op => op.Rgba).ShouldBe([Accent1, Accent2, 0x00FF00FF]);
        RedStrokes(ops).Count.ShouldBe(2, "the slice and the sample");
        RedStrokes(ops)[1].Path[0].Args[0].ShouldBe(samples[2].X, 1.0);
    }

    /// <summary>In a style that gives every shape an edge, a ring of one colour has the shade of its own (§7).</summary>
    [Fact]
    public void A_ring_of_one_colour_has_the_edge_of_its_series()
    {
        ChartPlot plot = Doughnut(50, PieSeries(0, "inner", [50.0, 50.0]), PieSeries(1, "outer", [50.0, 50.0])) with { VaryColors = false };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot) with { Style = 34 });

        uint[] shades = [DrawingMlColorTransforms.Shade(ThemeAccent1, 50_000).Value, DrawingMlColorTransforms.Shade(ThemeAccent2, 50_000).Value];
        ops.OfType<IrStrokePathOp>().Select(static op => op.Rgba).Where(shades.Contains).ShouldBe([shades[0], shades[0], shades[1], shades[1]]);
    }

    /// <summary>A ring whose file holds no values is called by its own number.</summary>
    [Fact]
    public void A_ring_without_values_is_named_by_its_number()
    {
        ChartSeries empty = PieSeries(1, "outer", [1.0]) with { Values = new DataRef(false, true, false, 0, null, []) };

        Paint(Chart(Doughnut(50, PieSeries(0, "inner", [50.0, 50.0]), empty)));

        Report().Warnings.Single(static warning => warning.Code == ChartWarnings.SeriesHasNoCache).Message.ShouldStartWith("Series 2 ");
    }

    /// <summary>A pull that is drawn is said to be, and one of an inner ring, which changes nothing, is not.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Only_the_pull_of_the_outermost_ring_is_reported(bool inside, bool said)
    {
        ChartSeries[] rings = [PieSeries(0, "inner", [50.0, 50.0]), PieSeries(1, "outer", [50.0, 50.0])];
        rings[inside ? 0 : 1] = rings[inside ? 0 : 1] with { Explosion = 25 };

        Paint(Chart(Doughnut(50, rings)));

        Report().Features.Any(static entry => entry.Id == Features.F_CHT_PieExplosion).ShouldBe(said);
    }

    // -------------------------------------------------------- what is said of it ---

    /// <summary>Drop lines are drawn on lines and areas alone, and where Excel writes them on nothing else they are missed on columns.</summary>
    [Fact]
    public void Drop_lines_are_missed_on_columns_and_not_on_areas()
    {
        Said(AreaPlot(Sparse(0, "area", [10.0, 20.0, 30.0])), Features.F_CHT_Area).ShouldBe(FeatureStatus.Rendered);
        Said(ColumnPlot(), Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Approximated);

        static FeatureStatus Said(ChartPlot plot, string id)
        {
            using var one = new ChartRendererTests();
            one.Paint(Chart(plot with { Decorations = Drop }, Axes()));
            return Status(one.Report(), id);
        }
    }

    /// <summary>
    /// A stock chart or a radar that is left out beside another chart leaves out the markers too that its series have without
    /// saying so, and the report has both.
    /// </summary>
    [Theory]
    [InlineData("stock", Features.F_CHT_Stock)]
    [InlineData("radar", Features.F_CHT_Radar)]
    public void The_markers_of_a_chart_that_is_left_out_are_missed(string kind, string id)
    {
        ChartSeries series = Line(5, "only", [10.0, 20.0, 30.0]) with { Marker = null };
        ChartPlot[] plots = kind == "stock"
            ? [Radar(Line(0, "round", [10.0, 20.0, 30.0], NoMarker())), Stock(HighLow, series)]
            : [ColumnPlot(), Radar(series)];

        Paint(Combo(RadarAxes(), plots));

        CompatibilityReport report = Report();
        Status(report, id).ShouldBe(FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_Markers).ShouldBe(FeatureStatus.Unsupported);
    }

    // ----------------------------------------------------------------- helpers ---

    /// <summary>A radar on each of two pairs of axes, the second one's categories deleted as Excel writes them.</summary>
    private static ChartSpace TwoRadars()
    {
        ChartPlot first = Radar(Line(0, "first", [10.0, 20.0, 30.0, 40.0]));
        ChartPlot second = Radar(Line(1, "second", [400.0, 100.0, 200.0, 300.0])) with { AxisIds = [3, 4] };
        return Chart(first, RadarAxes()) with
        {
            PlotArea = new PlotArea(Layout: null, [first, second], [.. RadarAxes(), .. SecondAxes()], Fill: null, Line: null),
        };
    }
}
