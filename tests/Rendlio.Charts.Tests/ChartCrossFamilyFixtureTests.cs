using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// What the six cross-family render fixtures are each FOR, beyond §11's shared S1–S8: §5 step 8's
/// overrides, §5's label skipping, §4 step 3 and §9's legend arms, §5's axis number formats, §7's
/// text overrides with §10's rotation fallbacks, and the render-time statuses of what this milestone
/// does not draw (RE-1163).
/// </summary>
/// <remarks>
/// Every number here is the fixture README's, computed by hand from the section that states it; the
/// golden beside each fixture pins the rest. Read through a whole conversion, like every other
/// <c>CHT/</c> row (<see cref="ChartConversionRun"/>).
/// </remarks>
public sealed class ChartCrossFamilyFixtureTests
{
    private static readonly uint Accent1 = Rgba.FromRgb(0x44, 0x72, 0xC4).Value;

    private static readonly uint Accent2 = Rgba.FromRgb(0xED, 0x7D, 0x31).Value;

    // --------------------------------------------------- CHT/axis-explicit ---

    /// <summary>
    /// §5 step 8's <c>c:logBase</c>: W4016, a linear scale, and the one <c>unsupported</c> an M1 id
    /// carries in this workbook.
    /// </summary>
    [Fact]
    public void The_logarithmic_axis_is_the_one_unsupported_occurrence_and_it_is_drawn_linear()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.AxisExplicit);

        ReportWarning warning = run.All(ChartWarnings.LogarithmicAxisUnsupported).ShouldHaveSingleItem();
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe("Furniture 2");

        FeatureEntry unsupported = run.Report.Features
            .Where(static entry => entry.Status == FeatureStatus.Unsupported)
            .ToList()
            .ShouldHaveSingleItem("logBase is the only construct here this milestone does not draw");
        unsupported.Id.ShouldBe(Features.F_CHT_AxisValue);
        unsupported.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Furniture 2");

        // Linear, not logarithmic: 500 is ten times 50 in height, where a log axis would make it two
        // decades over one.
        List<IrRect> bars = Bars(run, ChartFixtureCharts.For(ChartRenderFixtures.AxisExplicit)[7]);
        bars.Count.ShouldBe(3);
        (bars[2].H / bars[1].H).ShouldBe(10.0, 0.001);
        run.Report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    /// <summary>
    /// §5 step 8's "others recomputed around them": a single stated bound or unit is honoured and the
    /// rest of the scale moves to meet it, so every axis still ends on ticks of its own unit.
    /// </summary>
    [Fact]
    public void A_single_stated_bound_or_unit_has_the_others_recomputed_around_it()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.AxisExplicit);
        IReadOnlyList<ChartExpectation> charts = ChartFixtureCharts.For(ChartRenderFixtures.AxisExplicit);

        // c:min −40, c:max 200, c:majorUnit 25 and the c:min/c:max pair each leave a top gridline on
        // the plot's top edge: axisMax is a tick of the recomputed unit. With the data's 0 … 90 at 10
        // kept, three of the four would have ended between ticks or carried 14 and 21 labels.
        foreach (ChartExpectation chart in charts.Take(4))
        {
            List<double> gridlines = HorizontalGridlines(run, chart);
            gridlines.Min().ShouldBe(chart.Plot.Y, 0.5, chart.FrameName);
            gridlines.Max().ShouldBe(chart.Plot.Y + chart.Plot.H, 0.5, chart.FrameName);
            gridlines.Count.ShouldBeLessThanOrEqualTo(11, $"{chart.FrameName}: §5 step 7's ten divisions at most");
        }

        // All three stated: nothing is recomputed, and a unit that does not divide the span leaves the
        // plot's top edge — 95 — between ticks.
        ChartExpectation stated = charts[4];
        HorizontalGridlines(run, stated).Min().ShouldBeGreaterThan(stated.Plot.Y + 1.0);
    }

    /// <summary>§4 step 4: a deleted value axis keeps its scale and its gridlines and drops the rest.</summary>
    [Fact]
    public void A_deleted_value_axis_keeps_its_scale_and_gridlines_and_drops_its_band()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.AxisExplicit);
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.AxisExplicit)[6];

        // The band is gone: the plot starts §4 step 1's 11 pt inside the frame.
        chart.Plot.X.ShouldBe(chart.Frame.X + 11.0, 1e-9);
        HorizontalGridlines(run, chart).Count.ShouldBe(10, "0 … 90 at 10, still drawn");

        // And the bars still stand on that scale: 80 of 90.
        List<IrRect> bars = Bars(run, chart);
        bars[2].H.ShouldBe(80.0 / 90.0 * chart.Plot.H, 0.1);
    }

    /// <summary>§3's preamble: <c>c:orientation maxMin</c> mirrors the mapping, so columns hang from the top.</summary>
    [Fact]
    public void A_maxMin_value_axis_hangs_every_column_from_the_top()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.AxisExplicit);
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.AxisExplicit)[5];

        foreach (IrRect bar in Bars(run, chart))
        {
            bar.Y.ShouldBe(chart.Plot.Y, 0.1, "y(0) is the plot's top edge under maxMin");
        }

        Bars(run, chart)[2].H.ShouldBe(80.0 / 90.0 * chart.Plot.H, 0.1);
    }

    // --------------------------------------------- CHT/category-label-skip ---

    /// <summary>
    /// §5: sixty labels fit neither level nor slanted, so they stand upright, as Excel's do, and every
    /// one the plot's width has a line for is drawn — as an outline, which W4022 says.
    /// </summary>
    [Fact]
    public void Sixty_labels_that_do_not_fit_level_are_turned_and_every_third_one_is_drawn()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.CategoryLabelSkip);
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.CategoryLabelSkip)[0];

        List<(double Left, double Top, double Right, double Bottom)> turned =
        [
            .. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrFillPathOp>()
                .Where(static op => op.Rgba == ChartFixtureExpectations.TextColor.Value)
                .Select(static op => Box(op.Path))
                .Where(box => box.Top > chart.Plot.Y + chart.Plot.H)
                .OrderBy(static box => box.Left),
        ];

        turned.Count.ShouldBe(20, "sixty labels, one in three");
        turned.ShouldAllBe(static box => box.Bottom - box.Top > 3.0 * (box.Right - box.Left), "upright");
        double step = 60.0 / turned.Count * (chart.Plot.W / 60.0);
        for (int at = 1; at < turned.Count; at++)
        {
            (turned[at].Left - turned[at - 1].Left).ShouldBe(step, 1.0);
        }

        run.All(ChartWarnings.TurnedTextOutlined).ShouldNotBeEmpty();
    }

    /// <summary>§5: an explicit <c>c:tickLblSkip</c> and <c>c:tickMarkSkip</c> override the formula.</summary>
    [Fact]
    public void Explicit_label_and_mark_skips_are_taken_literally()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.CategoryLabelSkip);
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.CategoryLabelSkip)[1];

        CategoryLabels(run, chart).Select(static op => op.Unicode)
            .ShouldBe(["Category 01", "Category 16", "Category 31", "Category 46"]);

        // `out` tick marks hang from the category axis line at the plot's bottom edge, one every six
        // slot boundaries: 0, 6, …, 60 — eleven of them.
        double bottom = chart.Plot.Y + chart.Plot.H;
        double slot = chart.Plot.W / 60.0;
        List<double> marks =
        [
            .. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrLineOp>()
                .Where(op => Math.Abs(op.X1 - op.X2) < 1e-9 && Math.Abs(op.Y1 - bottom) < 0.5 && op.Y2 > bottom + 1.0)
                .Select(static op => op.X1),
        ];

        marks.Count.ShouldBe(11);
        for (int at = 0; at < marks.Count; at++)
        {
            marks[at].ShouldBe(chart.Plot.X + (at * 6 * slot), 0.5);
        }
    }

    // ------------------------------------------------- CHT/legend-positions ---

    /// <summary>
    /// §9: a column taller than the band clips after what fits, W4012 says how many, and §4 step 3's
    /// reserve is the one column that holds them.
    /// </summary>
    [Fact]
    public void Sixteen_entries_in_a_column_that_holds_ten_clip_after_ten()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.LegendPositions);

        ReportWarning warning = run.All(ChartWarnings.LegendEntriesClipped).ShouldHaveSingleItem();
        warning.Message.ShouldBe("Legend entries clipped after 10");
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe("Overflow 1");

        // One column of ten, as many as Excel draws in it, all inside the chart area.
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.LegendPositions)[7];
        List<IrFillRectOp> samples = Samples(run, chart);
        samples.Count.ShouldBe(10);
        samples.Select(static op => op.Rect.X).Distinct().ShouldHaveSingleItem();
        samples[^1].Rect.Y.ShouldBeLessThan(chart.Frame.Y + chart.Frame.H);
    }

    /// <summary>§9: an entry wider than the reserve wraps onto further lines and is never shortened.</summary>
    [Fact]
    public void A_name_wider_than_the_reserve_wraps_and_draws_no_ellipsis()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.LegendPositions);
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.LegendPositions)[6];

        List<string> lines =
        [
            .. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrTextOp>()
                .Where(op => op.XPt > chart.Plot.X + chart.Plot.W)
                .Select(static op => op.Unicode),
        ];

        lines.ShouldBe(
        [
            "Northern region, all", "channels",
            "Southern region,", "retail only",
            "Eastern region,", "online and retail",
        ]);
        run.Texts.ShouldAllBe(static text => !text.Contains('…', StringComparison.Ordinal));

        FeatureEntry legend = run.Feature(Features.F_CHT_Legend);
        legend.Status.ShouldBe(FeatureStatus.Approximated);
        legend.Locations.Select(static at => at.ObjectId).Order(StringComparer.Ordinal).ToArray()
            .ShouldBe(["Long 1", "Overflow 1"], ignoreOrder: false, customMessage: "the wrap and the clip are the two deviations");
    }

    /// <summary>
    /// §4 step 3's reserves and §9's placements at <c>r</c>, <c>l</c>, <c>t</c>, <c>b</c>, <c>tr</c> and
    /// overlay — where the first sample of each lands.
    /// </summary>
    [Theory]
    [InlineData(0, 288.4348, 258.0221)]
    [InlineData(1, 61.4, 513.0221)]
    [InlineData(2, 139.2385, 185.9468)]
    [InlineData(3, 139.2385, 621.1615)]
    [InlineData(4, 288.4348, 185.9468)]
    [InlineData(5, 288.4348, 513.0221)]
    public void Each_position_puts_its_first_sample_on_its_own_side(int chart, double x, double y)
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.LegendPositions);
        IrFillRectOp first = Samples(run, ChartFixtureCharts.For(ChartRenderFixtures.LegendPositions)[chart])[0];

        first.Rect.X.ShouldBe(x, ChartFixtureAssertions.Tolerance);
        first.Rect.Y.ShouldBe(y, ChartFixtureAssertions.Tolerance);
    }

    /// <summary>§4 step 3: an overlaid legend takes no reserve and is painted last, over the plot.</summary>
    [Fact]
    public void An_overlaid_legend_takes_no_reserve_and_is_painted_over_the_plot()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.LegendPositions);
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.LegendPositions)[5];

        ChartExpectation beside = ChartFixtureCharts.For(ChartRenderFixtures.LegendPositions)[0];
        chart.Plot.W.ShouldBeGreaterThan(beside.Plot.W + 30.0, "only the value band is taken from the width");
        ChartFixtureAssertions.Block(run, chart).Ops[^1].ShouldBeOfType<IrTextOp>().Unicode.ShouldBe("Gamma");
    }

    // --------------------------------------------- CHT/numfmt-sourcelinked ---

    /// <summary>
    /// §2 and §5's linked arm over date serials: FS-02 through the cache's code, in the workbook's 1900
    /// date system.
    /// </summary>
    [Fact]
    public void Date_serial_categories_are_labelled_through_the_caches_code_in_the_1900_system()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.NumFmtSourceLinked);

        foreach (ChartExpectation chart in ChartFixtureCharts.For(ChartRenderFixtures.NumFmtSourceLinked).Skip(2))
        {
            CategoryLabels(run, chart).Select(static op => op.Unicode)
                .ShouldBe(["Jan 2024", "Feb 2024", "Mar 2024", "Apr 2024"], chart.FrameName);
        }

        // Every arm was drawn as stated, so §5's number-format construct deviated from nothing.
        run.Reports(Features.F_CHT_AxisNumfmt).ShouldBeFalse();
    }

    // ------------------------------------------------ CHT/title-legend-text ---

    /// <summary>§10's two turns on one chart: the value-axis title upright, the category labels at −45°.</summary>
    [Fact]
    public void A_turned_axis_title_and_slanted_category_labels_are_drawn_turned_as_outlines()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.TitleLegendText);
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.TitleLegendText)[0];

        run.All(ChartWarnings.TurnedTextOutlined).ShouldNotBeEmpty();
        run.All(ChartWarnings.RotatedTextApproximated).ShouldBeEmpty();
        run.Reports(Features.F_CHT_Title).ShouldBeFalse("a turned title is drawn as Excel draws it");
        run.Reports(Features.F_CHT_AxisCategory).ShouldBeFalse("and so are turned labels");

        List<IrFillPathOp> outlines = [.. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrFillPathOp>()];

        // The title: upright, left of the plot. The labels: about as wide as they are tall, one under
        // each of the four slots.
        (double left, double top, double right, double bottom) = outlines
            .Select(static op => Box(op.Path))
            .Where(box => box.Right < chart.Plot.X)
            .ToList()
            .ShouldHaveSingleItem();
        (bottom - top).ShouldBeGreaterThan(2.0 * (right - left));

        List<(double Left, double Top, double Right, double Bottom)> labels =
        [
            .. outlines.Where(static op => op.Rgba == 0x7F6000FF).Select(static op => Box(op.Path)),
        ];
        labels.Count.ShouldBe(4);
        labels.ShouldAllBe(box => box.Top > chart.Plot.Y + chart.Plot.H);
        labels.ShouldAllBe(static box => Math.Abs((box.Right - box.Left) - (box.Bottom - box.Top)) < 1.0);
    }

    /// <summary>§7: each axis's labels and the legend's entries are drawn in their own <c>c:txPr</c>.</summary>
    [Fact]
    public void Each_axis_and_the_legend_draw_in_their_own_text_properties()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.TitleLegendText);
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.TitleLegendText)[0];
        List<IrTextOp> block = [.. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrTextOp>()];

        List<IrTextOp> values = [.. block.Where(static op => op.Rgba == Rgba.FromRgb(0x1F, 0x4E, 0x79).Value)];
        values.Count.ShouldBe(10);
        values.ShouldAllBe(op => op.SizePt == 10.0 && run.Document.Fonts[op.FontId].Weight == 700);

        // The category labels are turned, so they are outlines — in their own colour.
        ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrFillPathOp>().Count(static op => op.Rgba == 0x7F6000FF).ShouldBe(4);

        List<IrTextOp> legend = [.. block.Where(static op => op.Unicode is "Plan" or "Actual")];
        legend.Count.ShouldBe(2);
        legend.ShouldAllBe(op => op.SizePt == 11.0 && op.Rgba == 0x375623FF && run.Document.Fonts[op.FontId].Italic);

        // The axis titles take none of the axes' overrides, and no paragraph of theirs states a size:
        // §7's title size and colour.
        block.Where(static op => op.Unicode is "quarter")
            .ShouldHaveSingleItem()
            .ShouldSatisfyAllConditions(
                static op => op.SizePt.ShouldBe(ChartFixtureExpectations.TitleSizePt),
                static op => op.Rgba.ShouldBe(ChartFixtureExpectations.TextColor.Value));
    }

    // ----------------------------------------------- CHT/unsupported-detect ---

    /// <summary>§1: a doughnut beside a drawn column plot is omitted with W4002 and §12's other-family id.</summary>
    [Fact]
    public void A_doughnut_beside_a_drawn_column_plot_is_W4002_and_the_other_family()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.UnsupportedDetect);

        ReportWarning warning = run.All(ChartWarnings.ChartTypeNotSupported).ShouldHaveSingleItem();
        warning.Message.ShouldBe("Chart type doughnutChart not supported; plot omitted");
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe("Combo 1");

        FeatureEntry other = run.Feature(Features.F_CHT_Other);
        other.Status.ShouldBe(FeatureStatus.Unsupported);
        other.Locations.Select(static at => at.ObjectId).ShouldContain("Combo 1");

        // The column plot is drawn, so this frame reports no column-clustered occurrence — FS-09 §6
        // keeps `rendered` out of a convert report. (The workbook's other column-clustered entry is
        // Families 2's, whose second bar plot §1 leaves out: see the secondary-axis row below.)
        run.Report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_ColumnClustered, StringComparison.Ordinal))
            .SelectMany(static entry => entry.Locations)
            .ShouldNotContain(static at => at.ObjectId == "Combo 1");

        // And the doughnut's series has no legend entry: the plot it sits in is omitted (OPEN-36(e)).
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.UnsupportedDetect)[0];
        ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrTextOp>().ShouldNotContain(static op => op.Unicode == "Share");
    }

    /// <summary>§3.1's stacked arm at this milestone: the frame, axes and legend, no series, W4003.</summary>
    [Fact]
    public void A_stacked_bar_draws_its_frame_axes_and_legend_and_no_series()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.UnsupportedDetect);

        ReportWarning warning = run.All(ChartWarnings.GroupingNotSupported).ShouldHaveSingleItem();
        warning.Message.ShouldBe("Grouping 'stacked' not supported; series not rendered");
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe("Combo 2");

        FeatureEntry stacked = run.Feature(Features.F_CHT_Stacked);
        stacked.Status.ShouldBe(FeatureStatus.Unsupported);
        stacked.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Combo 2");

        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.UnsupportedDetect)[1];
        ChartFixtureAssertions.Block(run, chart).PlotClip.ShouldBeNull("no series geometry, so no series clip");

        // §5 scales the union over the RENDERED series on the axis, and none is: step 1's empty
        // scale, labelled below the plot as a horizontal value axis is.
        List<string> labels =
        [
            .. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrTextOp>()
                .Where(op => op.YBaselinePt > chart.Plot.Y + chart.Plot.H)
                .Select(static op => op.Unicode),
        ];
        labels.ShouldBe(ChartFixtureExpectations.EmptyChartLabels);
    }

    /// <summary>
    /// A plot area holding no family this milestone draws keeps §12's sentence: W4021, every construct
    /// <c>unsupported</c>, and nothing painted in the frame — FS-05 OPEN-32(l)'s fallback.
    /// </summary>
    [Fact]
    public void A_lone_three_dimensional_plot_keeps_section_12s_sentence_and_paints_nothing()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.UnsupportedDetect);

        run.All(ChartWarnings.ChartNotRendered).ShouldHaveSingleItem()
            .Message.ShouldBe("Chart 'xl/charts/chart3.xml' (bar3DChart) not rendered.");

        foreach (string id in new[] { Features.F_CHT_Other, Features.F_CHT_AxisCategory, Features.F_CHT_AxisValue, Features.F_CHT_Gridlines, Features.F_CHT_Legend, Features.F_CHT_Title, Features.F_CHT_SeriesColors })
        {
            FeatureEntry entry = run.Feature(id);
            entry.Status.ShouldBe(FeatureStatus.Unsupported, id);
            entry.Locations.ShouldContain(at => string.Equals(at.ObjectId, "xl/charts/chart3.xml", StringComparison.Ordinal), id);
        }

        // No W4002 for it: there is no drawn chart to omit a plot from.
        run.All(ChartWarnings.ChartTypeNotSupported).ShouldAllBe(static warning => !warning.Message.Contains("bar3DChart", StringComparison.Ordinal));
    }

    /// <summary>
    /// §1 and §5.1: a series Excel moved to a second value axis sits in a second <c>c:barChart</c> on
    /// its own <c>c:axId</c> pair, and is W4019's — not W4002's, whose sentence ("Chart type barChart
    /// not supported") would be false of a family this milestone draws.
    /// </summary>
    [Fact]
    public void A_series_on_a_second_value_axis_pair_is_W4019_and_its_plot_is_reported_left_out()
    {
        ChartConversion run = ChartConversionRun.Cached(ChartRenderFixtures.UnsupportedDetect);

        run.All(ChartWarnings.SecondaryAxisSeriesNotRendered).ShouldHaveSingleItem()
            .Location.ShouldNotBeNull().ObjectId.ShouldBe("Families 2");
        run.All(ChartWarnings.ChartTypeNotSupported)
            .ShouldAllBe(static warning => !warning.Message.Contains("barChart", StringComparison.Ordinal));

        FeatureEntry secondary = run.Feature(Features.F_CHT_SecondaryAxis);
        secondary.Status.ShouldBe(FeatureStatus.Unsupported);
        secondary.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Families 2");

        // §1's last clause: "a chart-type element the plan leaves out reports the constructs inside
        // it as well as its own family" — and the second c:barChart IS a column-clustered element,
        // so the chart's one column-clustered occurrence is the worse of the two, unsupported.
        FeatureEntry column = run.Feature(Features.F_CHT_ColumnClustered);
        column.Status.ShouldBe(FeatureStatus.Unsupported);
        column.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Families 2");

        // The moved series — accent2 — draws neither a bar nor a legend sample.
        ChartExpectation chart = ChartFixtureCharts.For(ChartRenderFixtures.UnsupportedDetect)[3];
        ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrFillRectOp>()
            .ShouldNotContain(static op => op.Rgba == Accent2);
        Bars(run, chart).Count.ShouldBe(4);
        run.Report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    /// <summary>
    /// §12's last row at render time: a part whose root is a <c>cx:</c> dialect keeps the sentence,
    /// <c>F-CHT-other</c>, and its frame is left as the sheet beneath it.
    /// </summary>
    [Fact]
    public void A_part_in_a_cx_dialect_keeps_section_12s_sentence_when_converted()
    {
        ChartConversion run = ChartConversionRun.ConvertFile(
            RepoPaths.FixtureFile(ChartRenderFixtures.UnsupportedDetect, "dialect.xlsx"));

        run.All(ChartWarnings.ChartNotRendered).ShouldHaveSingleItem()
            .Message.ShouldBe("Chart 'xl/charts/chart1.xml' (chartSpace) not rendered.");
        run.Report.Features.Where(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem()
            .ShouldSatisfyAllConditions(
                static entry => entry.Id.ShouldBe(Features.F_CHT_Other),
                static entry => entry.Status.ShouldBe(FeatureStatus.Unsupported));
        run.Report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);
        run.Ops.OfType<IrStrokePathOp>().ShouldBeEmpty("no chart area is stroked");
        run.FillsOf(Accent1).ShouldBeEmpty("no series is drawn");
    }

    // ------------------------------------------------------------ helpers ---

    /// <summary>The plotted bars of one chart, left to right.</summary>
    private static List<IrRect> Bars(ChartConversion run, ChartExpectation chart) =>
    [
        .. ChartFixtureAssertions.Block(run, chart).SeriesOps.OfType<IrFillRectOp>()
            .Select(static op => op.Rect)
            .OrderBy(static rect => rect.X),
    ];

    /// <summary>The y of every horizontal value-axis gridline of one chart, distinct and sorted.</summary>
    private static List<double> HorizontalGridlines(ChartConversion run, ChartExpectation chart) =>
    [
        .. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrLineOp>()
            .Where(op => Math.Abs(op.Y1 - op.Y2) < 1e-9
                && Math.Abs(op.X1 - chart.Plot.X) < 0.5
                && Math.Abs(op.X2 - (chart.Plot.X + chart.Plot.W)) < 0.5)
            .Select(static op => op.Y1)
            .Distinct()
            .Order(),
    ];

    /// <summary>One column chart's category labels: the text centred on a slot in the band under the plot.</summary>
    /// <remarks>
    /// Keyed on each op's centre lying inside the plot's width, because that is what §5 centres a
    /// category label on — a slot. The value axis's lowest label is the other text whose baseline is
    /// under the plot's bottom edge (it is centred on the tick there), and it sits wholly left of the
    /// plot; an axis title is under the plot too, a line further down.
    /// </remarks>
    private static List<IrTextOp> CategoryLabels(ChartConversion run, ChartExpectation chart)
    {
        double bottom = chart.Plot.Y + chart.Plot.H;
        List<IrTextOp> below =
        [
            .. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrTextOp>()
                .Where(op => op.YBaselinePt > bottom
                    && op.XPt + (Advance(op) / 2.0) > chart.Plot.X
                    && op.XPt + (Advance(op) / 2.0) < chart.Plot.X + chart.Plot.W),
        ];

        double baseline = below.Min(static op => op.YBaselinePt);
        return [.. below.Where(op => Math.Abs(op.YBaselinePt - baseline) < 1e-6)];
    }

    /// <summary>§9's samples of one chart, in paint order.</summary>
    private static List<IrFillRectOp> Samples(ChartConversion run, ChartExpectation chart) =>
    [
        .. ChartFixtureAssertions.Block(run, chart).Ops.OfType<IrFillRectOp>()
            .Where(static op => Math.Abs(op.Rect.W - ChartFixtureExpectations.LegendSamplePt) < 1e-6
                && Math.Abs(op.Rect.H - ChartFixtureExpectations.LegendSamplePt) < 1e-6),
    ];

    /// <summary>A path's bounding box, over every point it names.</summary>
    private static (double Left, double Top, double Right, double Bottom) Box(IReadOnlyList<IrPathSeg> path)
    {
        double[] xs = [.. path.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 0))];
        double[] ys = [.. path.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 1))];
        return (xs.Min(), ys.Min(), xs.Max(), ys.Max());
    }

    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);
}
