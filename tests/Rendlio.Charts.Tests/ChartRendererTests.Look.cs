using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The rules FS-05 §4.9's measurement added that no <c>CHT</c> test workbook isolates, each on the smallest
/// chart that shows it.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>
    /// §5: an <c>a:bodyPr/@rot</c> outside ±90° — Excel writes <c>-60000000</c> for "automatic" into every
    /// axis — states no turn, so labels that fit are level and nothing is reported.
    /// </summary>
    [Theory]
    [InlineData(-1000.0, false)]
    [InlineData(-45.0, true)]
    public void A_rotation_outside_a_quarter_turn_states_none(double rotation, bool turned)
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { TxPr = new TextProps(null, null, null, null, null, rotation, false, false) },
            Axes()[1],
        ];

        IReadOnlyList<IrOp> ops = Plan(Chart(ColumnPlot(), axes)).ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));

        ops.OfType<IrTextOp>().Count(static op => op.Unicode.StartsWith("cat", StringComparison.Ordinal)).ShouldBe(turned ? 0 : 3);
        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.TurnedTextOutlined).ShouldBe(turned ? 1 : 0);
        report.Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.RotatedTextApproximated);
        Status(report, Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §5 step 7 on an axis with room for one label or none: it keeps two divisions, one either side of
    /// zero, and the plan ends however small the frame is.
    /// </summary>
    [Theory]
    [InlineData(200.0, 70.0)]
    [InlineData(70.0, 200.0)]
    [InlineData(40.0, 40.0)]
    [InlineData(12.0, 9.0)]
    public void A_short_axis_with_zero_inside_it_keeps_two_divisions(double width, double height)
    {
        ChartPlot columns = ColumnPlot() with { Series = [Series(0, "only", [-5.0, 7.0])] };
        foreach (ChartSpace chart in new[]
        {
            Chart(columns, Axes()),
            Chart(columns with { BarDir = BarDirection.Bar }, Axes()),
            ScatterChart([ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [-5, 7], [-5, 7], null))]),
        })
        {
            ChartRenderer.Plan(chart, new IrRect(10.0, 20.0, width, height), Context(), ReportLocation.ForObject("Sheet1", "Chart 1"))
                .ShouldNotBeNull();
        }
    }

    /// <summary>§7: <c>+mn-lt</c> and <c>+mj-lt</c> are the theme's two faces, not families of those names.</summary>
    [Fact]
    public void A_theme_font_reference_is_the_themes_own_face()
    {
        IReadOnlyList<ChartAxis> named =
        [
            Axes()[0],
            Axes()[1] with { TxPr = new TextProps("+mn-lt", null, null, null, null, null, false, false) },
        ];

        IReadOnlyList<IrOp> plain = Paint(Chart(ColumnPlot(), Axes()));
        IReadOnlyList<IrOp> stated = Paint(Chart(ColumnPlot(), named));

        Face(Text(stated, "30")).ShouldBe(Face(Text(plain, "30")));
        Report().Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W41", StringComparison.Ordinal));
    }

    /// <summary>
    /// §4.8: the <c>c:dLbls</c> Excel saves with every chart has all its <c>c:show…</c> flags at 0 and asks
    /// for nothing; one flag at 1 is what W4013 answers.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Data_labels_are_reported_only_when_a_flag_asks_for_one(bool value)
    {
        var labels = new DataLabels(false, false, value, false, false, false, false, null, null, null, null);
        Plan(Chart(ColumnPlot() with { Labels = labels }, Axes())).ShouldNotBeNull();

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.DataLabelsNotRendered).ShouldBe(value ? 1 : 0);
        report.Features.Any(static entry => entry.Id == Features.F_CHT_DataLabels).ShouldBe(value);
    }

    /// <summary>§3.3: a <c>c:pie3DChart</c> is the flat pie of the same slices, and the report says it was drawn so.</summary>
    [Fact]
    public void A_three_dimensional_pie_is_drawn_flat_and_named()
    {
        ChartPlot flat = PiePlot(PieSeries(0, "share", [30.0, 20.0, 50.0]));
        double[] Geometry(IReadOnlyList<IrOp> ops) =>
            [.. ops.OfType<IrFillPathOp>().SelectMany(static op => op.Path).SelectMany(static segment => segment.Args)];

        double[] expected = Geometry(Paint(Chart(flat)));
        using var solid = new ChartRendererTests();
        Geometry(solid.Paint(Chart(flat with { Element = "pie3DChart" }))).ShouldBe(expected);

        CompatibilityReport report = solid.Report();
        Status(report, Features.F_CHT_Other).ShouldBe(FeatureStatus.Approximated);
        report.Features.Single(static entry => entry.Id == Features.F_CHT_Other).Detail.ShouldNotBeNull().ShouldContain("flat");
        report.Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.ChartTypeNotSupported);
    }

    /// <summary>
    /// §3.1 (5): a negative bar is hollow when its series says so, or says nothing in a workbook that Excel
    /// 2007 did not save last — which is what its <c>fileVersion/@lastEdited</c> tells (§4.9).
    /// </summary>
    [Theory]
    [InlineData(null, false, true)]
    [InlineData(null, true, false)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    public void A_negative_bar_is_hollow_when_the_part_says_so(bool? stated, bool excel2007, bool hollow)
    {
        ChartSeries series = Series(0, "only", [10.0, -20.0]) with { InvertIfNegative = stated };
        ChartSpace chart = Chart(ColumnPlot() with { Series = [series] }, Axes()) with { LastEditedByExcel2007 = excel2007 };

        List<uint> bars =
        [
            .. Paint(chart).OfType<IrFillRectOp>().Where(static op => op.Rect.W < 300.0).Select(static op => op.Rgba),
        ];

        bars.ShouldBe([Accent1, hollow ? Rgba.White.Value : Accent1]);
    }

    /// <summary>§7: a bar's own <c>c:dPt</c> fill, no-fill and outline are that bar's alone.</summary>
    [Fact]
    public void A_points_own_fill_recolours_its_bar_and_no_other()
    {
        var red = Rgba.FromRgb(0xC0, 0x00, 0x00);
        ChartSeries series = Series(0, "only", [10.0, 20.0, 30.0]) with
        {
            Points =
            [
                new DataPoint(1, Solid(red), new LineStyle(red, 1.0, false, false, false), null, null),
                new DataPoint(2, new FillStyle(FillKind.None, null, null, false, false), null, null, null),
            ],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        ops.OfType<IrFillRectOp>().Where(static op => op.Rect.W < 300.0).Select(static op => op.Rgba).ShouldBe([Accent1, red.Value]);
        ops.OfType<IrStrokePathOp>().Count(op => op.Rgba == red.Value).ShouldBe(1);
    }

    /// <summary>§7: <c>c:varyColors</c> on a bar plot of one series gives each bar the cycle's next colour.</summary>
    [Fact]
    public void Varied_colours_on_one_bar_series_run_the_cycle_over_its_points()
    {
        ChartPlot plot = ColumnPlot() with { VaryColors = true, Series = [Series(0, "only", [10.0, 20.0, 30.0])] };

        Paint(Chart(plot, Axes())).OfType<IrFillRectOp>().Where(static op => op.Rect.W < 300.0).Select(static op => op.Rgba)
            .ShouldBe([Accent1, Accent2, Accent3]);

        using var two = new ChartRendererTests();
        two.Paint(Chart(plot with { Series = [Series(0, "a", [10.0]), Series(1, "b", [20.0])] }, Axes()))
            .OfType<IrFillRectOp>().Where(static op => op.Rect.W < 300.0).Select(static op => op.Rgba)
            .ShouldBe([Accent1, Accent2], "two series keep their own colours");
    }

    /// <summary>§7: an axis that states a size alone keeps the face and the colour the chart states.</summary>
    [Fact]
    public void An_axis_takes_what_it_does_not_state_from_the_charts_own_text()
    {
        var navy = Rgba.FromRgb(0x1F, 0x38, 0x64);
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0],
            Axes()[1] with { TxPr = Sized(9.0) },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), axes) with
        {
            TxPr = new TextProps("Caladea", 12.0, null, null, navy, null, false, false),
        });

        IrTextOp value = Text(ops, "30");
        value.SizePt.ShouldBe(9.0);
        value.Rgba.ShouldBe(navy.Value);
        Face(value).UsedFamily.ShouldBe("Caladea");
    }

    /// <summary>§5: <c>c:crosses val="max"</c> on the category axis takes the value axis to the plot's right.</summary>
    [Fact]
    public void An_axis_that_crosses_at_the_far_end_moves_the_other_one_there()
    {
        IReadOnlyList<ChartAxis> axes = [Axes()[0], Axes()[1] with { Crosses = AxisCrossing.Maximum }];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), axes));
        IrRect plot = PlotRect(ops);

        // Its labels, and the band they need, go with it.
        ops.OfType<IrTextOp>().Where(static op => IsNumber(op.Unicode)).ShouldAllBe(op => op.XPt > plot.X + plot.W);
        plot.X.ShouldBe(21.0, 1e-9, "nothing is left beside the plot's left edge");
    }

    /// <summary>
    /// §7: an axis and a gridline that state no colour take the border's grey in a workbook Excel 2007 saved
    /// last and in a part that states a <c>c14:style</c>, and the theme's dk1 in any other.
    /// </summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void A_line_that_states_no_colour_depends_on_who_wrote_the_part(bool excel2007, bool style2010, bool grey)
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), Axes()) with { LastEditedByExcel2007 = excel2007, StatesStyle2010 = style2010 });

        uint border = ops.OfType<IrStrokePathOp>().First().Rgba;
        border.ShouldNotBe(Rgba.Black.Value);
        ops.OfType<IrLineOp>().Select(static op => op.Rgba).Distinct()
            .ShouldHaveSingleItem()
            .ShouldBe(grey ? border : Rgba.Black.Value);
    }

    /// <summary>
    /// §7: a run takes what its paragraph's <c>a:defRPr</c> states, two paragraphs are two lines, and a run
    /// with no <c>a:defRPr</c> over it is marked as outside the chart's own look.
    /// </summary>
    [Fact]
    public void A_title_run_carries_its_paragraphs_defaults()
    {
        const string Head = "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" "
            + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><c:chart><c:title><c:tx><c:rich><a:bodyPr/>";
        const string Tail = "</c:rich></c:tx></c:title><c:plotArea/></c:chart></c:chartSpace>";

        IReadOnlyList<ChartTextRun> styled = ChartRun.Model(
            Head
            + "<a:p><a:pPr><a:defRPr sz=\"1600\" b=\"1\"/></a:pPr><a:r><a:rPr b=\"0\"/><a:t>One</a:t></a:r></a:p>"
            + "<a:p><a:r><a:t>Two</a:t></a:r></a:p>"
            + Tail).ShouldNotBeNull().Title.ShouldNotBeNull().Runs.ShouldNotBeNull();

        ChartTextRun one = styled.Single(static run => run.Text.Contains("One", StringComparison.Ordinal));
        one.HasParagraphDefaults.ShouldBeTrue();
        one.Props.ShouldNotBeNull().SizePt.ShouldBe(16.0);
        one.Props.Bold.ShouldBe(false, "the run's own a:rPr wins");
        styled.Single(static run => run.Text.Contains("Two", StringComparison.Ordinal)).HasParagraphDefaults.ShouldBeFalse();
        string.Concat(styled.Select(static run => run.Text)).ShouldBe("One\nTwo");
    }
}
