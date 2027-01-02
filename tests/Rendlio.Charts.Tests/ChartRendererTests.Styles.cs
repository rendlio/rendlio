using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §4.9 and §7 on hand-built charts: what an element a file leaves out means, what a <c>c:style</c>
/// gives, and what is named in the report because it is not drawn.
/// </summary>
public sealed partial class ChartRendererTests
{
    // -------------------------------------------------- what is left out (§4.9) ---

    /// <summary>
    /// §4.9: an element the part leaves out is what Excel 2007 meant by it in a workbook Excel 2007 saved last,
    /// and something else in any other; one the part states is what it states.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_a_part_leaves_out_depends_on_who_saved_the_workbook(bool excel2007)
    {
        ChartTitle title = StyledTitle("title") with { OverlayUnstated = true };
        ChartAxis axis = Axes()[0] with { DeletedUnstated = true, MajorTickMark = null, MinorTickMark = null, Title = title };
        DataLabels labels = new(false, null, null, null, null, null, null, null, null, null, null);
        ChartSeries series = Series(0, "only", [1.0]) with { Smooth = null, Labels = labels };
        ChartPlot plot = LinePlot(series) with { VaryColors = null, Labels = labels with { Deleted = true } };
        ChartSpace unstated = Chart(plot, [axis]) with
        {
            LastEditedByExcel2007 = excel2007,
            RoundedCornersUnstated = true,
            AutoTitleDeleted = false,
            AutoTitleUnstated = true,
            Title = title,
            Legend = RightLegend() with { OverlayUnstated = true },
        };

        ChartSpace complete = ChartUnstated.Complete(unstated);

        complete.RoundedCorners.ShouldBe(!excel2007);
        complete.AutoTitleDeleted.ShouldBe(!excel2007);
        complete.Title!.Overlay.ShouldBe(!excel2007);
        ChartAxis drawn = complete.PlotArea.Axes[0];
        drawn.Deleted.ShouldBe(!excel2007);
        drawn.Title!.Overlay.ShouldBe(!excel2007);
        drawn.MajorTickMark.ShouldBe(excel2007 ? TickMark.Outside : TickMark.Cross);
        drawn.MinorTickMark.ShouldBe(excel2007 ? TickMark.None : TickMark.Cross);
        drawn.NoMultiLevelLabels.ShouldBe(!excel2007);
        complete.PlotArea.Plots[0].VaryColors.ShouldBe(!excel2007);
        complete.PlotArea.Plots[0].Series[0].Smooth.ShouldBe(!excel2007);
        complete.PlotArea.Plots[0].Series[0].InvertIfNegative.ShouldBe(!excel2007);
        DataLabels shown = complete.PlotArea.Plots[0].Series[0].Labels!;
        new[] { shown.ShowValue, shown.ShowCategoryName, shown.ShowSeriesName, shown.ShowLegendKey, shown.ShowPercent, shown.ShowBubbleSize }
            .ShouldAllBe(flag => flag == !excel2007);
        shown.ShowLeaderLines.ShouldBeNull("a line's are asked for in an extension");
        complete.PlotArea.Plots[0].Labels!.Requested.ShouldBeFalse("they are deleted");

        // A pie varies whoever wrote it, and nothing stated is changed.
        ChartUnstated.Complete(unstated with { PlotArea = unstated.PlotArea with { Plots = [PiePlot(series) with { VaryColors = null }] } })
            .PlotArea.Plots[0].VaryColors.ShouldBeNull();
        ChartAxis[] statedAxes = [.. Axes().Select(one => one with { NoMultiLevelLabels = excel2007 })];
        ChartSpace stated = Chart(ColumnPlot(), statedAxes) with { LastEditedByExcel2007 = excel2007 };
        ChartUnstated.Complete(stated).PlotArea.Axes.ShouldBe(stated.PlotArea.Axes);
    }

    /// <summary>
    /// §4.9: a legend that says nothing of an overlay is laid over the plot, and one that lists the points of bars, a
    /// line or a scatter keeps its room: colours that vary, stated or not, or one point with a look of its own.
    /// </summary>
    [Fact]
    public void A_legend_that_lists_points_keeps_its_room()
    {
        ChartSeries one = Series(0, "only", [1.0, 2.0]);
        ChartSeries another = Series(1, "another", [3.0, 4.0]);
        ChartSeries withAPoint = one with { Points = [new DataPoint(1, Solid(ThemeAccent2), null, null, null)] };
        ChartPlot bars = ColumnPlot() with { Series = [one], VaryColors = null };
        ChartPlot scatter = ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [1.0], [2.0], null));

        IsLaidOver(bars).ShouldBeFalse("colours that vary, as nothing is said of them");
        IsLaidOver(bars with { VaryColors = false }).ShouldBeTrue("one name, the series'");
        IsLaidOver(bars with { VaryColors = false, Series = [withAPoint] }).ShouldBeFalse("a point of its own look");
        IsLaidOver(bars with { Series = [one, another] }).ShouldBeTrue("two series have a colour each");
        IsLaidOver(bars, LinePlot(another) with { VaryColors = null }).ShouldBeTrue("two series in two plots");
        IsLaidOver(LinePlot(one) with { VaryColors = null }).ShouldBeFalse("a line");
        IsLaidOver(scatter with { VaryColors = null }).ShouldBeFalse("a scatter");
        IsLaidOver(AreaPlot(one) with { VaryColors = null }).ShouldBeTrue("an area is one name");
        IsLaidOver(PiePlot(one)).ShouldBeTrue("a pie, whose legend lists points as well");

        ChartUnstated.Complete(Unstated(bars) with { Legend = RightLegend() with { Overlay = true } })
            .Legend!.Overlay.ShouldBeTrue("what the part states is what it states");
        ChartUnstated.Complete(Unstated(bars with { Series = [one, another] }) with { LastEditedByExcel2007 = true })
            .Legend!.Overlay.ShouldBeFalse("Excel 2007 lays none over the plot");

        static bool IsLaidOver(params ChartPlot[] plots) => ChartUnstated.Complete(Unstated(plots)).Legend!.Overlay;

        static ChartSpace Unstated(params ChartPlot[] plots)
        {
            ChartSpace chart = Chart(plots[0], Axes());
            return chart with
            {
                PlotArea = chart.PlotArea with { Plots = plots },
                Legend = RightLegend() with { OverlayUnstated = true },
            };
        }
    }

    // ------------------------------------------------------------- c:style (§7) ---

    /// <summary>
    /// §7: a <c>c:style</c> is one of six looks in one of eight colourings: greys, the accents, or one accent
    /// from dark to light.
    /// </summary>
    [Theory]
    [InlineData(null, 0x4472C4, 0xED7D31)]
    [InlineData(2, 0x4472C4, 0xED7D31)]
    [InlineData(1, 0x5F5F5F, 0xB3B3B3)]
    [InlineData(4, 0xD36E2A, 0xF1A88B)]
    public void A_style_colours_the_series(int? style, int first, int second)
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), Axes()) with { Style = style });

        uint[] bars = [.. ops.OfType<IrFillRectOp>().Skip(2).Select(static op => op.Rgba).Distinct()];
        bars.ShouldBe([Rgba.FromRgb((uint)first).Value, Rgba.FromRgb((uint)second).Value]);
        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §7: the look is the outline, the plot area, the width of a line and the size of its marker — and in the
    /// last row a black chart with white text and no border.
    /// </summary>
    [Fact]
    public void A_style_gives_outlines_backgrounds_and_wider_lines()
    {
        IReadOnlyList<IrOp> white = Paint(Chart(ColumnPlot(), Axes()) with { Style = 10 });
        white.OfType<IrStrokePathOp>().Count(static op => op.Rgba == Rgba.White.Value).ShouldBe(6, "an edge round every bar");

        using var dark = new ChartRendererTests();
        IReadOnlyList<IrOp> grey = dark.Paint(Chart(ColumnPlot(), Axes()) with { Style = 34 });
        grey.OfType<IrFillRectOp>().Skip(1).First().Rgba.ShouldBe(Rgba.FromRgb(231, 231, 231).Value);
        grey.OfType<IrStrokePathOp>().Count(static op => op.Rgba == Rgba.FromRgb(0x2F, 0x52, 0x8F).Value).ShouldBe(3, "the accent at half shade");

        using var one = new ChartRendererTests();
        one.Paint(Chart(ColumnPlot(), Axes()) with { Style = 36 }).OfType<IrFillRectOp>().Skip(1).First().Rgba.ShouldBe(Accent2);

        using var night = new ChartRendererTests();
        IReadOnlyList<IrOp> black = night.Paint(Chart(ColumnPlot(), Axes()) with { Style = 42 });
        black.OfType<IrFillRectOp>().First().Rgba.ShouldBe(Rgba.Black.Value);
        black.OfType<IrStrokePathOp>().ShouldBeEmpty("no border");
        Text(black, "cat0").Rgba.ShouldBe(Rgba.White.Value);
        FeatureEntry colours = night.Report().Features.Single(static entry => entry.Id == Features.F_CHT_SeriesColors);
        colours.Status.ShouldBe(FeatureStatus.Approximated, "its bars are gradients");
        colours.Detail.ShouldNotBeNull().ShouldContain("c:style");

        using var line = new ChartRendererTests();
        ChartSeries series = Line(0, "line", [10.0, 20.0]);
        IReadOnlyList<IrOp> wide = line.Paint(Chart(LinePlot(series), Axes()) with { Style = 26, Legend = RightLegend() });
        List<IrStrokePathOp> strokes = Polylines(wide, Accent1);
        strokes[0].WidthPt.ShouldBe(7.0 * 0.75, "seven times the theme's first line");
        strokes[1].WidthPt.ShouldBe(4.0, "and at most 4 pt in the legend");
        IrFillPathOp marker = Markers(wide, Accent1)[0];
        (marker.Path[1].Args[0] - marker.Path[3].Args[0]).ShouldBe(13.0, 1e-9, "§8: twice the line and three points, in whole ones");
    }

    /// <summary>§7: a workbook with no theme is drawn in Excel's own: its accents, its face and its line of 1 pt.</summary>
    [Fact]
    public void A_workbook_without_a_theme_is_drawn_in_Excels_own()
    {
        ChartRenderContext context = Context() with { Theme = null };
        ChartPlan plan = ChartRenderer.Plan(
            Chart(ColumnPlot(), Axes()),
            new IrRect(10.0, 20.0, 360.0, 240.0),
            context,
            ReportLocation.ForObject("Sheet1", "Chart 1")).ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));

        ops.OfType<IrFillRectOp>().First().Rgba.ShouldBe(Rgba.White.Value, "the chart area");
        ops.OfType<IrFillRectOp>().Skip(2).Select(static op => op.Rgba).Distinct().ShouldBe([0x156082FFu, 0xE97132FFu]);
        ops.OfType<IrStrokePathOp>().First().WidthPt.ShouldBe(1.0);
        CompatibilityReport report = Report();
        report.Fonts.Substitutions.ShouldContain(static one => one.Requested == "Aptos Narrow");
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §7 and FS-01 §6.7.3: a workbook without a theme brings Excel's own along when it is read, and a caller of the
    /// renderer that has none gets it here. The two are written down apart, and a chart is drawn alike in both.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(26)]
    [InlineData(34)]
    [InlineData(42)]
    public void A_chart_without_a_theme_is_drawn_as_in_a_workbook_that_was_read_without_one(int? style)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureFile("STY/workbook-themes", "no-styles.xlsx"), governor);
        ResolvedTheme read = WorkbookIntakeReader.ReadWithoutReport(package, governor).Theme;

        List<string> themeless = Drawn(null);

        themeless.Count.ShouldBeGreaterThan(20, "bars, a line, axes and texts");
        themeless.ShouldBe(Drawn(read));

        List<string> Drawn(ResolvedTheme? theme)
        {
            using var one = new ChartRendererTests();
            List<string> ops = [];
            foreach (ChartSpace chart in (ChartSpace[])[Chart(ColumnPlot(), Axes()), Chart(LinePlot(Line(0, "line", [10.0, 20.0])), Axes())])
            {
                ops.AddRange(ChartRenderer.Plan(
                        chart with { Style = style, Legend = RightLegend() },
                        new IrRect(10.0, 20.0, 360.0, 240.0),
                        one.Context() with { Theme = theme },
                        ReportLocation.ForObject("Sheet1", "Chart 1"))
                    .ShouldNotBeNull()
                    .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000))
                    .Select(static op => System.Text.Json.JsonSerializer.Serialize(op, op.GetType())));
            }

            // Two faces can have one stand-in, and the page is the same then: the report says which was asked for.
            ops.AddRange(one.Report().Fonts.Substitutions.Select(static font => font.Requested));
            return ops;
        }
    }

    // --------------------------------------------------- what is only named (§7) ---

    /// <summary>What a drawn chart states and is not drawn is in the report, each with its reason.</summary>
    [Fact]
    public void What_is_not_drawn_is_named()
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes());
        Plan(chart with
        {
            StatesEffects = true,
            StatesUserShapes = true,
            PlotArea = chart.PlotArea with { StatesDataTable = true },
        }).ShouldNotBeNull();

        CompatibilityReport report = Report();
        report.Features.Single(static entry => entry.Id == Features.F_CHT_SeriesColors).Detail.ShouldNotBeNull().ShouldContain("shadow");
        string other = report.Features.Single(static entry => entry.Id == Features.F_CHT_Other).Detail.ShouldNotBeNull();
        other.ShouldContain("c:dTable");
        other.ShouldContain("c:userShapes");
    }

    /// <summary>
    /// §7: a style of gradients, shadows and bevels is named wherever a shape takes one of them. A fill of its own ends the
    /// gradient alone; the rest is gone only where the shape says which effects it has. A marker is a shape by itself.
    /// </summary>
    [Theory]
    [InlineData(26, false, false, null, true)]
    [InlineData(26, true, false, null, true)]
    [InlineData(26, false, true, null, true)]
    [InlineData(26, true, true, null, false)]
    [InlineData(26, true, true, "none", false)]
    [InlineData(26, true, true, "circle", true)]
    [InlineData(10, false, false, null, false)]
    public void Effects_of_a_style_are_named_until_the_file_says_otherwise(int style, bool filled, bool listed, string? marker, bool named)
    {
        ChartSeries series = Series(0, "only", [10.0, 20.0, 30.0]) with { Fill = filled ? Solid(Red) : null, StatesEffectList = listed };
        ChartPlot plot = marker is null
            ? ColumnPlot() with { Series = [series] }
            : LinePlot(series with { Line = RedLine(1.0), Marker = new Marker(marker, null, null, null) });

        Named(Chart(plot, Axes())).ShouldBe(named);
        if (marker is null)
        {
            Named(Chart(PiePlot(series))).ShouldBe(named, "a pie");
            Named(Chart(Doughnut(50, series))).ShouldBe(named, "a doughnut");
        }
        else
        {
            Named(Chart(Radar(plot.Series[0]), RadarAxes())).ShouldBe(named, "a radar");
            ChartPlot listedToo = plot with { Series = [plot.Series[0] with { Marker = plot.Series[0].Marker! with { StatesEffectList = true } }] };
            Named(Chart(listedToo, Axes())).ShouldBeFalse("a marker that says it has none");
        }

        bool Named(ChartSpace chart)
        {
            using var one = new ChartRendererTests();
            one.Plan(chart with { Style = style }).ShouldNotBeNull();
            return one.Report().Features.Single(static entry => entry.Id == Features.F_CHT_SeriesColors).Status == FeatureStatus.Approximated;
        }
    }

    /// <summary>§3.9's bars are shapes like those: each direction is asked for itself.</summary>
    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public void Effects_of_a_style_on_up_and_down_bars_are_named(bool up, bool down, bool named)
    {
        ChartSeries[] quotes = [.. Quotes.Select(static one => one with { StatesEffectList = true })];
        ChartPlot plot = Stock(UpDown, quotes) with
        {
            UpDownBars = new UpDownBars(150, Solid(0x00FF00), NoEdge, Solid(0x0000FF), NoEdge) { UpStatesEffectList = up, DownStatesEffectList = down },
        };

        Plan(Chart(plot, Axes()) with { Style = 26 }).ShouldNotBeNull();

        Report().Features.Any(static entry => entry.Id == Features.F_CHT_SeriesColors && entry.Status == FeatureStatus.Approximated).ShouldBe(named);
    }

    /// <summary>A day that closes higher has an up bar and asks for that one's effects alone, and the other way round.</summary>
    [Theory]
    [InlineData(30.0, true, false)]
    [InlineData(30.0, false, true)]
    [InlineData(10.0, true, true)]
    [InlineData(10.0, false, false)]
    public void A_bar_is_asked_for_the_effects_of_its_own_direction(double close, bool up, bool named)
    {
        ChartSeries[] quotes = [Quote(0, "open", [20.0]) with { StatesEffectList = true }, Quote(1, "close", [close]) with { StatesEffectList = true }];
        ChartPlot plot = Stock(UpDown, quotes) with
        {
            UpDownBars = new UpDownBars(150, Solid(0x00FF00), NoEdge, Solid(0x0000FF), NoEdge) { UpStatesEffectList = up, DownStatesEffectList = !up },
        };

        Plan(Chart(plot, Axes()) with { Style = 26 }).ShouldNotBeNull();

        Report().Features.Any(static entry => entry.Id == Features.F_CHT_SeriesColors && entry.Status == FeatureStatus.Approximated).ShouldBe(named);
    }

    /// <summary>
    /// §5.3: of names in more levels than are drawn the innermost alone is, and the axis or the legend that shows it says so.
    /// Where neither shows names, nothing is left out.
    /// </summary>
    [Fact]
    public void Levels_of_names_that_are_not_drawn_are_named()
    {
        DataRef names = Levels(2, [.. Enumerable.Repeat<(int, string)[]>([(0, "one"), (1, "two")], ChartDefaults.MaxOuterLevels + 2)]);
        ChartSeries series = Series(0, "sales", [10.0, 20.0]) with { Categories = names };
        ChartPlot columns = ColumnPlot() with { Series = [series] };

        Of(Chart(columns, Axes()), Features.F_CHT_AxisCategory).ShouldNotBeNull().ShouldContain("several levels");
        Of(Chart(PiePlot(series)) with { Legend = RightLegend() }, Features.F_CHT_Legend).ShouldNotBeNull().ShouldContain("several levels");
        Of(Chart(Doughnut(50, series)) with { Legend = RightLegend() }, Features.F_CHT_Legend).ShouldNotBeNull().ShouldContain("several levels");
        Of(Chart(Radar(series), RadarAxes()), Features.F_CHT_AxisCategory).ShouldNotBeNull().ShouldContain("several levels");
        Of(Chart(Radar(series), [RadarAxes()[0] with { Deleted = true }, RadarAxes()[1]]), Features.F_CHT_AxisCategory).ShouldBeNull();
        Of(Chart(PiePlot(series)), Features.F_CHT_Legend).ShouldBeNull();
        Of(Chart(columns, [Axes()[0] with { Deleted = true }, Axes()[1]]), Features.F_CHT_AxisCategory).ShouldBeNull();

        static string? Of(ChartSpace chart, string feature)
        {
            using var one = new ChartRendererTests();
            one.Plan(chart).ShouldNotBeNull();
            return one.Report().Features.SingleOrDefault(entry => entry.Id == feature)?.Detail;
        }
    }

    /// <summary>
    /// §7: a colour's <c>a:alpha</c> is drawn, each such shape in a graphics state of its own, since a page gives
    /// an opacity back no other way (FS-07 §4).
    /// </summary>
    [Fact]
    public void A_translucent_colour_is_drawn_translucent_and_leaves_nothing_behind()
    {
        var glass = new Rgba(0xFF00_0066u);
        ChartSeries series = Series(0, "glass", [10.0, 20.0]) with { Fill = new FillStyle(FillKind.Solid, glass, null, false, false) };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series, Series(1, "solid", [5.0, 5.0])] }, Axes()));

        int[] bars = [.. Enumerable.Range(0, ops.Count).Where(at => ops[at] is IrFillRectOp fill && fill.Rgba == glass.Value)];
        bars.Length.ShouldBe(2);
        bars.ShouldAllBe(at => ops[at - 1] is IrSaveOp && ops[at + 1] is IrRestoreOp);
    }

    // ------------------------------------------------------------- the pie (§3.3) ---

    /// <summary>§3.3: an exploded pie's slices are smaller by what they are moved, so the whole of it fills the same circle.</summary>
    [Fact]
    public void An_exploded_pies_radius_gives_way_for_its_offset()
    {
        ChartSeries series = PieSeries(0, "share", [50.0, 50.0]) with { Explosion = 25 };

        List<IrFillPathOp> slices = [.. Paint(Chart(PiePlot(series))).OfType<IrFillPathOp>()];

        // The plot is 218 pt high: r · 1.25 = 109, and each half's apex stands r / 4 from the middle.
        double radius = 109.0 / 1.25;
        double apexRight = slices[0].Path[0].Args[0];
        double apexLeft = slices[1].Path[0].Args[0];
        (apexRight - apexLeft).ShouldBe(radius / 2.0, 0.001);
        slices[0].Path.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 0)).Max()
            .ShouldBe(190.0 + 109.0, 0.001);
    }

    /// <summary>§3.10: a 3-D pie is turned by its view's <c>c:rotY</c>, and everything said about it is on the row of the 3-D charts.</summary>
    [Fact]
    public void A_3D_pie_starts_where_its_view_is_turned_to()
    {
        ChartPlot pie = PiePlot(PieSeries(0, "share", [30.0, 70.0])) with { Element = "pie3DChart" };

        double[] turned = [.. Paint(Chart(pie) with { RotationY = 90.0 }).OfType<IrFillPathOp>().First().Path[1].Args];
        using var flat = new ChartRendererTests();
        double[] stated = [.. flat.Paint(Chart(pie with { Element = "pieChart", FirstSliceAng = 90 })).OfType<IrFillPathOp>().First().Path[1].Args];
        turned.ShouldBe(stated);

        using var empty = new ChartRendererTests();
        empty.Plan(Chart(pie with { Series = [PieSeries(0, "none", [0.0])] })).ShouldNotBeNull();
        CompatibilityReport report = empty.Report();
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_CHT_Pie);
        report.Features.Single(static entry => entry.Id == Features.F_CHT_3d).Detail.ShouldNotBeNull().ShouldContain("no slice");
    }
}
