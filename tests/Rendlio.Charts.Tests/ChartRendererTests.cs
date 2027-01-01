using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <see cref="ChartRenderer.Plan"/> and <see cref="ChartPlan.Paint"/> driven directly: the decisions
/// the report carries, and the projection the page applies.
/// </summary>
/// <remarks>
/// <b>Where this is the right instrument and the fixtures are not.</b> FS-09 §6 keeps
/// <c>rendered</c> entries out of a <c>convert</c> report, so a chart that renders leaves no
/// <c>features[]</c> row for <c>ChartRenderFixtureTests</c> to read; the statuses themselves are
/// only visible on an accumulator the renderer was handed. The geometry stays over there, where a
/// whole conversion is what produced it. §3.2's line family is <c>ChartRendererTests.Lines.cs</c>
/// and §3.4's area family is <c>ChartRendererTests.Areas.cs</c>,
/// over the same helpers.
/// </remarks>
public sealed partial class ChartRendererTests : IDisposable
{
    private readonly FontResolver _fonts;
    private readonly TextShaper _shaper;
    private readonly ReportBuilder _report;

    /// <summary>Builds one renderer context over the tree's bundled fonts.</summary>
    public ChartRendererTests()
        : this([])
    {
    }

    private ChartRendererTests(IReadOnlyList<string> fontDirectories)
    {
        _report = new ReportBuilder(ChartRun.Messages.Combine(TextWarnings.Messages));
        _fonts = new FontResolver(new FontResolverOptions { UseSystemFonts = false, FontDirectories = fontDirectories }, _report);
        _shaper = new TextShaper(_fonts, _report);
    }

    /// <inheritdoc/>
    public void Dispose() => _shaper.Dispose();

    /// <summary>
    /// A chart with no plot of a family that is drawn is not drawn, and says nothing while not
    /// drawing it.
    /// </summary>
    [Fact]
    public void A_chart_with_no_family_that_is_drawn_is_not_planned_and_reports_nothing()
    {
        ChartSpace bubbles = Chart(new ChartPlot(
            "bubbleChart",
            BarDir: null,
            Grouping: null,
            VaryColors: false,
            GapWidth: null,
            Overlap: null,
            ScatterStyle: null,
            FirstSliceAng: null,
            ShowMarker: null,
            Labels: null,
            Series: [],
            AxisIds: [],
            Decorations: [],
            Smooth: null));

        Plan(bubbles).ShouldBeNull();

        CompatibilityReport report = Report();
        report.Warnings.ShouldBeEmpty("§12's sentence is the whole of what an undrawn chart gets");
        report.Features.Where(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    /// <summary>A clustered column chart draws, and every construct it carries is <c>rendered</c>.</summary>
    [Fact]
    public void A_clustered_column_chart_reports_each_construct_at_the_status_it_was_drawn_at()
    {
        ChartPlan plan = Plan(Chart(ColumnPlot(), Axes())).ShouldNotBeNull();
        plan.OpCount.ShouldBeGreaterThan(0);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);

        // Nothing was approximated or omitted, so no code fired.
        report.Warnings.Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .ShouldBeEmpty();

        // And a construct the chart does not carry gets no entry at all — an occurrence per §12 row
        // would be an entry for something the file never stated.
        report.Features.Any(static entry =>
            string.Equals(entry.Id, Features.F_CHT_Legend, StringComparison.Ordinal)).ShouldBeFalse();
    }

    /// <summary>§1's combo rule: a child that is not drawn is omitted and reported, each on the row of its own kind.</summary>
    /// <param name="element">The child beside the bars.</param>
    /// <param name="id">The row §12 gives it.</param>
    [Theory]
    [InlineData("bubbleChart", Features.F_CHT_Bubble)]
    [InlineData("surfaceChart", Features.F_CHT_Surface)]
    [InlineData("surface3DChart", Features.F_CHT_Surface)]
    [InlineData("ofPieChart", Features.F_CHT_Ofpie)]
    [InlineData("bar3DChart", Features.F_CHT_3d)]
    [InlineData("line3DChart", Features.F_CHT_3d)]
    [InlineData("area3DChart", Features.F_CHT_3d)]
    [InlineData("pie3DChart", Features.F_CHT_3d)]
    [InlineData("pieChart", Features.F_CHT_Pie)]
    [InlineData("doughnutChart", Features.F_CHT_Doughnut)]
    [InlineData("radarChart", Features.F_CHT_Radar)]
    public void A_child_no_family_draws_beside_a_bar_one_is_omitted_with_W4002_and_its_own_id(string element, string id)
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [ColumnPlot(), ColumnPlot() with { Element = element }],
                Axes(),
                Fill: null,
                Line: null),
        };

        Plan(chart).ShouldNotBeNull();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.ChartTypeNotSupported, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldContain(element);
        Status(report, id).ShouldBe(FeatureStatus.Unsupported);
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_CHT_Other);
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>A frame with no area is not a chart the page can hold.</summary>
    [Theory]
    [InlineData(0.0, 100.0)]
    [InlineData(100.0, 0.0)]
    public void A_frame_with_no_extent_on_either_axis_is_not_planned(double width, double height) =>
        ChartRenderer.Plan(
            Chart(ColumnPlot(), Axes()),
            new IrRect(10.0, 20.0, width, height),
            Context(),
            ReportLocation.ForObject("Sheet1", "Chart 1"))
            .ShouldBeNull();

    /// <summary>A non-finite rectangle is refused rather than propagated into the page.</summary>
    [Fact]
    public void A_non_finite_frame_rectangle_is_refused() =>
        Should.Throw<ArgumentOutOfRangeException>(() => ChartRenderer.Plan(
            Chart(ColumnPlot(), Axes()),
            new IrRect(double.NaN, 0.0, 100.0, 100.0),
            Context(),
            ReportLocation.ForObject("Sheet1", "Chart 1")));

    /// <summary>
    /// <see cref="ChartPlan.Paint"/> is FS-03 §5.3: a position takes the origin and the scale, a
    /// length takes the scale alone.
    /// </summary>
    [Fact]
    public void Paint_applies_the_origin_to_positions_and_the_scale_to_lengths()
    {
        ChartPlan plan = Plan(Chart(ColumnPlot(), Axes())).ShouldNotBeNull();

        var unit = new ChartFrameTransform(0.0, 0.0, 1.0);
        var scaled = new ChartFrameTransform(50.0, 30.0, 0.5);
        var clip = new IrRect(0.0, 0.0, 1000.0, 1000.0);

        IReadOnlyList<IrOp> before = plan.Paint(unit, clip);
        IReadOnlyList<IrOp> after = plan.Paint(scaled, clip);
        after.Count.ShouldBe(before.Count);

        IrFillRectOp first = before.OfType<IrFillRectOp>().First();
        IrFillRectOp mapped = after.OfType<IrFillRectOp>().First();

        mapped.Rect.X.ShouldBe(50.0 + (0.5 * first.Rect.X), 1e-9);
        mapped.Rect.Y.ShouldBe(30.0 + (0.5 * first.Rect.Y), 1e-9);
        mapped.Rect.W.ShouldBe(0.5 * first.Rect.W, 1e-9);
        mapped.Rect.H.ShouldBe(0.5 * first.Rect.H, 1e-9);

        IrTextOp text = before.OfType<IrTextOp>().First();
        IrTextOp mappedText = after.OfType<IrTextOp>().First();
        mappedText.SizePt.ShouldBe(0.5 * text.SizePt, 1e-9);
        mappedText.XPt.ShouldBe(50.0 + (0.5 * text.XPt), 1e-9);
        mappedText.Glyphs[0].AdvPt.ShouldBe(0.5 * text.Glyphs[0].AdvPt, 1e-9);
    }

    /// <summary>A clip with no area holds no part of the frame, so nothing is emitted for it.</summary>
    [Fact]
    public void Paint_emits_nothing_for_a_clip_with_no_area() =>
        Plan(Chart(ColumnPlot(), Axes()))
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0.0, 0.0, 0.0, 10.0))
            .ShouldBeEmpty();

    /// <summary>
    /// A chart over a page break is painted on both pages, and each page has only the texts that stand on it: a word
    /// on a page that does not show it would be found there.
    /// </summary>
    [Fact]
    public void A_page_holds_only_the_texts_of_its_part_of_the_chart()
    {
        ChartPlan plan = Plan(Chart(ColumnPlot(), Axes())).ShouldNotBeNull();
        var unit = new ChartFrameTransform(0.0, 0.0, 1.0);

        string[] Texts(IrRect clip) => [.. plan.Paint(unit, clip).OfType<IrTextOp>().Select(static op => op.Unicode)];

        string[] left = Texts(new IrRect(0.0, 0.0, 150.0, 300.0));
        string[] right = Texts(new IrRect(250.0, 0.0, 150.0, 300.0));
        left.ShouldContain("cat0");
        left.ShouldNotContain("cat2");
        right.ShouldBe(["cat2"]);
    }

    /// <summary>§4 step 7: the series geometry is wrapped in a clip to the plot rectangle.</summary>
    [Fact]
    public void The_series_geometry_is_clipped_to_the_plot_rectangle()
    {
        IReadOnlyList<IrOp> ops = Plan(Chart(ColumnPlot(), Axes()))
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));

        int save = ops.Select(static (op, at) => (op, at)).First(static pair => pair.op is IrSaveOp).at;
        ops[save + 1].ShouldBeOfType<IrClipRectOp>();
        ops.OfType<IrRestoreOp>().Count().ShouldBe(ops.OfType<IrSaveOp>().Count());
    }

    /// <summary>
    /// §4 step 4: a deleted axis has no line, no marks and no labels, and keeps its title and the title's
    /// room (measured).
    /// </summary>
    [Fact]
    public void A_deleted_axis_keeps_its_title()
    {
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { Deleted = true, Title = AxisTitleOf("quarter") },
            Axes()[1],
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), axes));

        IrTextOp title = Text(ops, "quarter");
        IrRect plot = PlotRect(ops);
        ops.OfType<IrTextOp>().ShouldNotContain(static op => op.Unicode.StartsWith("cat", StringComparison.Ordinal));
        title.YBaselinePt.ShouldBeGreaterThan(plot.Y + plot.H, "its band is under the plot");
        (plot.Y + plot.H).ShouldBeLessThan(260.0 - 11.0 - 10.0, "which gives way for it");
        Status(Report(), Features.F_CHT_Title).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>A construct on an axis outside the drawn pair is reported, not claimed drawn.</summary>
    [Fact]
    public void A_construct_on_an_unbound_axis_is_reported_rather_than_claimed_drawn()
    {
        // A four-axis plot area whose plot names only the first pair: nothing stands on the second.
        IReadOnlyList<ChartAxis> axes =
        [
            .. Axes(),
            Axes()[0] with { Id = 3, CrossAxisId = 4, Title = AxisTitleOf("quarter") },
            Axes()[1] with { Id = 4, CrossAxisId = 3, MajorGridlines = true },
        ];

        Plan(Chart(ColumnPlot(), axes)).ShouldNotBeNull();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Title).ShouldBe(FeatureStatus.Approximated);
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Unsupported);

        // The BOUND value axis carries gridlines too and they ARE drawn, so the worse status is what
        // the aggregate keeps and the unbound pair is what put it there.
        Status(report, Features.F_CHT_Gridlines).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// §5 step 8's <c>c:majorUnit</c> is the file's number, and a small enough one asks for more
    /// gridlines than any page can carry.
    /// </summary>
    /// <remarks>
    /// Measured before the fix: <c>majorUnit="1e-9"</c> over a span of 100 made
    /// <c>(int)Math.Floor(1e11) + 1</c> wrap to −2 147 483 648, <c>new string[…]</c> threw, and
    /// <c>rendlio sheets convert</c> exited 5 with no report at all — out of one attribute in a
    /// five-kilobyte workbook. FS-05 OPEN-32(m) carries the bound.
    /// </remarks>
    [Theory]
    [InlineData(1e-9)]
    [InlineData(0.00001)]
    [InlineData(double.Epsilon)]
    public void An_explicit_major_unit_below_what_the_frame_can_draw_is_coarsened_and_reported(double unit)
    {
        IReadOnlyList<ChartAxis> axes = [Axes()[0], Axes()[1] with { MajorUnit = unit }];

        ChartPlan plan = Plan(Chart(ColumnPlot(), axes)).ShouldNotBeNull();

        // The frame is 360 × 240 pt, so no more than 361 ticks can be drawn apart. Every op the
        // gridlines, the tick marks and the labels produce is bounded by that, three ops per tick
        // being generous.
        plan.OpCount.ShouldBeLessThan(3 * 362);
        Status(Report(), Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// §2's <c>c:ptCount</c> is a count the file DECLARES, and nothing in the part pays for it.
    /// </summary>
    /// <remarks>
    /// Measured before the fix: a <c>c:ptCount</c> of two hundred million beside three <c>c:pt</c>
    /// children asked for a 3.2 GB <c>double?[]</c> and a 200-million-entry <c>string[]</c> per
    /// series, out of two kilobytes of markup. FS-05 Open 15 records that FS-12 §5 caps no part of a
    /// chart's cached data; OPEN-32(n) is the bound this takes meanwhile.
    /// </remarks>
    [Fact]
    public void A_declared_point_count_nothing_in_the_part_pays_for_is_clamped_and_reported()
    {
        ChartSeries huge = Series(0, "declared", [10.0, 20.0, 30.0]) with
        {
            Values = new DataRef(
                true,
                true,
                false,
                200_000_000,
                null,
                [.. Enumerable.Range(0, 3).Select(at => new CachePoint(at, at + 1.0, null, null))]),
        };

        ChartPlan plan = Plan(Chart(ColumnPlot() with { Series = [huge] }, Axes())).ShouldNotBeNull();

        // Three points and a frame 360 pt wide: the ops are the frame, the axes, their ticks and
        // labels, and three bars. A slot-per-category renderer could not have got here at all.
        plan.OpCount.ShouldBeLessThan(2000);
        Status(Report(), Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// A value-axis span that is not a finite number is drawn on the scale of zeros, and the
    /// report is what says so — by either of the two routes that reach it.
    /// </summary>
    /// <remarks>
    /// Measured before this guard, on the shipped CLI over <c>CHT/column-clustered-basic</c>: two
    /// <c>c:v</c> values at ±1e308, with no axis attribute touched, and a <c>c:min</c>/<c>c:max</c>
    /// pair of the same two numbers, each ended the conversion at exit 5 with zero pages and a
    /// report carrying no <c>F-CHT-</c> row at all — the differentiator is exactly what a chart that
    /// takes the converter out loses. Every finiteness test in §5 was over one number at a time, and
    /// the infinity is made by the subtraction. FS-05 OPEN-32(q).
    /// </remarks>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_value_axis_span_that_is_not_finite_is_drawn_on_the_empty_scale_and_reported(
        bool fromTheCache)
    {
        ChartPlot plot = fromTheCache
            ? ColumnPlot() with { Series = [Series(0, "wide", [-1e308, 1e308, 0.0])] }
            : ColumnPlot();

        IReadOnlyList<ChartAxis> axes = fromTheCache
            ? Axes()
            : [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(-1e308, 1e308, null, false) }];

        ChartPlan plan = Plan(Chart(plot, axes)).ShouldNotBeNull();

        // The scale of zeros is 0..1 by 0.1, so eleven ticks — not the int.MaxValue the saturated
        // count named, and not the 361 a bound taken from the frame would have formatted past
        // axisMax.
        plan.OpCount.ShouldBeLessThan(3 * 362);

        FeatureEntry axis = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_AxisValue, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        axis.Status.ShouldBe(FeatureStatus.Approximated);
        axis.Detail.ShouldNotBeNull();
        axis.Detail.ShouldContain("drawn from 0 to 1 in their place");
    }

    /// <summary>
    /// §5's density floor thins the gridlines of a <em>deleted</em> category axis too, and the entry
    /// that owes for it is written where the thinning happens.
    /// </summary>
    /// <remarks>
    /// <c>c:delete val="1"</c> drops an axis's line, ticks and labels (§4 step 4) — and not the
    /// gridlines its own <c>c:majorGridlines</c> asks for. The record used to sit beside the tick
    /// marks, in a method <c>PaintAxes</c> does not call for a deleted axis, so the lines were
    /// thinned in silence. FS-05 OPEN-32(p).
    /// </remarks>
    [Fact]
    public void A_deleted_category_axis_reports_the_gridlines_its_density_thinned()
    {
        ChartSeries dense = Series(0, "dense", [10.0, 20.0, 30.0]) with
        {
            Values = new DataRef(
                true,
                true,
                false,
                2000,
                null,
                [.. Enumerable.Range(0, 3).Select(at => new CachePoint(at, at + 1.0, null, null))]),
        };

        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { Deleted = true, MajorGridlines = true },
            Axes()[1],
        ];

        Plan(Chart(ColumnPlot() with { Series = [dense] }, axes)).ShouldNotBeNull();

        FeatureEntry category = Report().Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_AxisCategory, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        category.Status.ShouldBe(FeatureStatus.Approximated);
        category.Detail.ShouldNotBeNull();
        category.Detail.ShouldContain("every n-th category");
    }

    /// <summary>§6's <c>zero</c> does not reach a series that has no cache to hold a blank.</summary>
    /// <remarks>
    /// §2 says a no-cache series "occupies a legend entry and a colour slot but <b>plots
    /// nothing</b>", and §11's S7 asserts it. Zero-filling one put a degenerate bar in every slot.
    /// </remarks>
    [Fact]
    public void Blanks_as_zero_does_not_make_a_no_cache_series_plot_a_row_of_zeros()
    {
        ChartPlot plot = ColumnPlot() with
        {
            Series =
            [
                Series(0, "measured", [10.0, 20.0, 30.0]),
                Series(1, "forecast", [0.0]) with { Values = null },
            ],
        };

        IReadOnlyList<IrOp> ops = Plan(Chart(plot, Axes()) with { DispBlanksAs = DisplayBlanks.Zero })
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));

        // §7's cycle gives the second series accent 2. Not one rectangle carries it: no bar, and this
        // chart has no legend to put a sample in.
        ops.OfType<IrFillRectOp>()
            .Count(static op => op.Rgba == 0xED7D31FFu)
            .ShouldBe(0);
    }

    /// <summary>
    /// A frame whose §4 bands leave no plot rectangle draws its chart area and reports what it did
    /// not draw.
    /// </summary>
    [Fact]
    public void A_frame_with_no_room_for_a_plot_reports_the_constructs_it_could_not_draw()
    {
        // 12 × 12 pt: §4 step 1's 6 pt inset alone takes the whole of it.
        ChartRenderer.Plan(
            Chart(ColumnPlot(), Axes()),
            new IrRect(10.0, 20.0, 12.0, 12.0),
            Context(),
            ReportLocation.ForObject("Sheet1", "Chart 1"))
            .ShouldNotBeNull();

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(FeatureStatus.Approximated);
        Status(report, Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Approximated);
        Status(report, Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// §9's wrapping arm and its clipping arm are different deviations, and the detail a reader
    /// filters on says which one happened.
    /// </summary>
    /// <remarks>
    /// Wrapping folds a name over more lines and draws every entry; clipping drops entries and
    /// raises W4012. Both report <c>F-CHT-legend</c> <c>approximated</c>, so the <c>detail</c> is
    /// the only thing that tells them apart — and it used to say entries had gone missing when one
    /// had merely been reshaped.
    /// </remarks>
    [Fact]
    public void A_legend_entry_wider_than_its_reserve_is_wrapped_and_says_that_rather_than_clipped()
    {
        ChartPlot plot = ColumnPlot() with
        {
            Series = [Series(0, string.Join(' ', Enumerable.Repeat("wide", 20)), [10.0, 20.0, 30.0])],
        };

        ChartSpace chart = Chart(plot, Axes()) with
        {
            Legend = new ChartLegend(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
        };

        IReadOnlyList<IrOp> ops = Plan(chart)
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));

        // The one entry IS drawn — one sample square, §9's 5.5 pt — and its name is on several
        // lines rather than shortened onto one.
        ops.OfType<IrFillRectOp>()
            .Count(static op => Math.Abs(op.Rect.W - 5.5) < 0.001 && Math.Abs(op.Rect.H - 5.5) < 0.001)
            .ShouldBe(1, "§9 draws every entry it did not clip");

        List<IrTextOp> lines =
        [
            .. ops.OfType<IrTextOp>().Where(static op => op.Unicode.Contains("wide", StringComparison.Ordinal)),
        ];

        lines.Count.ShouldBeGreaterThan(1, "§9 wraps an over-wide entry onto further lines");
        lines.Select(static op => op.XPt).Distinct().Count()
            .ShouldBe(1, "the lines of one entry share the x its sample set");
        lines.ShouldAllBe(static op => !op.Unicode.Contains('\u2026'));

        // Every word survives: §9's "rather than being truncated" is the load-bearing half, and a
        // count of the pieces is what says none of them was thrown away.
        lines.Sum(static op => op.Unicode.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length)
            .ShouldBe(20, "no word of the name was dropped");

        CompatibilityReport report = Report();

        // No W4012: §9 attaches that code to the clipping arms, and nothing was clipped.
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.LegendEntriesClipped, StringComparison.Ordinal))
            .ShouldBeEmpty();

        FeatureEntry legend = report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_Legend, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        legend.Status.ShouldBe(FeatureStatus.Approximated);
        legend.Detail.ShouldNotBeNull();
        legend.Detail.ShouldContain("wrapped onto further lines");
        legend.Detail.ShouldNotContain(
            "are not drawn",
            Case.Sensitive,
            "that is the CLIPPING arm's sentence, and nothing was clipped here");
    }

    /// <summary>
    /// A name with no break opportunity in it is still drawn whole, on one line of its own.
    /// </summary>
    /// <remarks>
    /// The hardest input §9's "rather than being truncated" has: one 80-character word has exactly
    /// one wrap unit, so there is nowhere to fold it and the old arm would have cut it to an
    /// ellipsis. FS-03 §8.5's fill — which §9's wrap cites rather than re-deriving — gives a unit
    /// that fits on no line a line of its own, and that is what leaves the name readable and the
    /// legend one entry tall. It overhangs its reserve and is clipped by the chart area, which is
    /// the same consequence §5's outermost value label has (<c>OPEN-32</c>(e)).
    /// </remarks>
    [Fact]
    public void A_legend_entry_with_no_break_opportunity_is_drawn_whole_on_one_line()
    {
        ChartSpace chart = Chart(
            ColumnPlot() with { Series = [Series(0, new string('W', 80), [10.0, 20.0, 30.0])] },
            Axes()) with
        {
            Legend = new ChartLegend(LegendPosition.Right, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
        };

        IReadOnlyList<IrOp> ops = Plan(chart)
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));

        ops.OfType<IrTextOp>()
            .Select(static op => op.Unicode)
            .Where(static text => text.StartsWith('W'))
            .ToList()
            .ShouldHaveSingleItem()
            .ShouldBe(new string('W', 80));
    }

    /// <summary>
    /// §9 at <c>l</c> and <c>t</c>: the <c>l</c> column's samples start 11 pt inside the chart area's
    /// left edge, and the <c>t</c> row — with no title over it — 5.86 pt under its top one, centred on
    /// the chart 1.95 pt right of its middle.
    /// </summary>
    /// <remarks>
    /// <c>Fs05Section9MeasuredLegendTests</c> pins <c>r</c> and <c>b</c> off the two fixtures that have
    /// them. The numbers are transcribed from §9's table, not read from <c>ChartDefaults</c>: an
    /// assertion that takes its expectation from the constant it is pinning passes whatever the constant
    /// becomes.
    /// </remarks>
    [Fact]
    public void The_l_and_t_legends_stand_the_measured_distance_off_their_own_edges()
    {
        const double Sample = 5.5;
        const double Pitch = 18.077;

        IReadOnlyList<IrOp> PaintAt(LegendPosition position) => Plan(Chart(ColumnPlot(), Axes()) with
        {
            Legend = new ChartLegend(position, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null),
        }).ShouldNotBeNull().Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));

        static List<IrRect> Samples(IReadOnlyList<IrOp> ops) =>
        [
            .. ops.OfType<IrFillRectOp>()
                .Select(static op => op.Rect)
                .Where(static rect => Math.Abs(rect.W - Sample) < 1e-9 && Math.Abs(rect.H - Sample) < 1e-9),
        ];

        // Plan's frame is (10, 20) 360 × 240.
        List<IrRect> left = Samples(PaintAt(LegendPosition.Left));
        left.Count.ShouldBe(2);
        left.ShouldAllBe(static rect => Math.Abs(rect.X - 21.0) < 1e-9);

        IReadOnlyList<IrOp> top = PaintAt(LegendPosition.Top);
        List<IrRect> row = Samples(top);
        row.Count.ShouldBe(2);

        // The row's band begins 5.14 pt above the plot's own inset, and the sample is centred in it.
        (row[0].Y + (Sample / 2.0) - (Pitch / 2.0)).ShouldBe(20.0 + 11.0 - 5.14, 0.001);
        double right = Text(top, "second").XPt + Text(top, "second").Glyphs.Sum(static glyph => glyph.AdvPt);
        ((row[0].X + right) / 2.0).ShouldBe(190.0 + 1.95, 0.001);
    }

    /// <summary>
    /// FS-02 §10.1 rule 8 on an axis: Excel 16.0.20625 writes the first days of the calendar beside a
    /// chart of a strict workbook as it does in its cells (31 December 2026).
    /// </summary>
    [Theory]
    [InlineData(false, "0 Jan 1900", "20 Jan 1900", "29 Feb 1900")]
    [InlineData(true, "30 Dec 1899", "19 Jan 1900", "28 Feb 1900")]
    public void An_axis_of_dates_has_the_calendar_of_its_workbook(bool strict, string nought, string twenty, string sixty)
    {
        IReadOnlyList<ChartAxis> axes = Axes();
        ChartSpace chart = Chart(ColumnPlot(), [axes[0], axes[1] with
        {
            Scaling = new AxisScaling(0, 60, null, false),
            MajorUnit = 20,
            NumberFormat = new NumberFormat("d mmm yyyy", SourceLinked: false),
        }]);

        IReadOnlyList<IrOp> ops = ChartRenderer.Plan(
            chart,
            new IrRect(10.0, 20.0, 360.0, 240.0),
            Context() with { StrictDates = strict },
            ReportLocation.ForObject("Sheet1", "Chart 1"))
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));

        foreach (string label in (string[])[nought, twenty, sixty])
        {
            Text(ops, label).ShouldNotBeNull();
        }
    }

    /// <summary>One axis <c>c:title</c> carrying one run.</summary>
    private static ChartTitle AxisTitleOf(string text) =>
        new([new ChartTextRun(text, null)], Overlay: false, Layout: null, TxPr: null);

    private ChartPlan? Plan(ChartSpace chart) => ChartRenderer.Plan(
        chart,
        new IrRect(10.0, 20.0, 360.0, 240.0),
        Context(),
        ReportLocation.ForObject("Sheet1", "Chart 1"));

    private ChartRenderContext Context() => new(
        _fonts,
        _shaper,
        Theme,
        new NumberFormatEngine(),
        CultureSpec.EnUs,
        Date1904: false,
        IndexedPalette.Default.LegacyValues,
        _report);

    /// <summary>
    /// The accumulator's contents, built under a <b>diagnose</b> envelope.
    /// </summary>
    /// <remarks>
    /// FS-09 §6 keeps <c>rendered</c> entries only for that mode, and what these tests read is what
    /// the renderer <em>recorded</em>; a convert envelope would filter out the very statuses under
    /// test. Which of the two a shipped run uses is <c>ChartRenderFixtureTests</c>' business.
    /// </remarks>
    private CompatibilityReport Report() => _report.Build(new ReportEnvelope(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo("0", 0, "input.xlsx"),
        new System.Text.Json.Nodes.JsonObject { ["deterministic"] = true },
        ReportMode.Diagnose,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None));

    private static FeatureStatus Status(CompatibilityReport report, string id) =>
        report.Features.Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem($"no single {id} entry")
            .Status;

    /// <summary>A theme with six accents, so §7's cycle has a base to take.</summary>
    private static ResolvedTheme Theme { get; } = new(
        [
            Rgba.Black,
            Rgba.White,
            Rgba.FromRgb(0x44, 0x54, 0x6A),
            Rgba.FromRgb(0xE7, 0xE6, 0xE6),
            Rgba.FromRgb(0x44, 0x72, 0xC4),
            Rgba.FromRgb(0xED, 0x7D, 0x31),
            Rgba.FromRgb(0xA5, 0xA5, 0xA5),
            Rgba.FromRgb(0xFF, 0xC0, 0x00),
            Rgba.FromRgb(0x5B, 0x9B, 0xD5),
            Rgba.FromRgb(0x70, 0xAD, 0x47),
            Rgba.FromRgb(0x05, 0x63, 0xC1),
            Rgba.FromRgb(0x95, 0x4F, 0x72),
        ],
        "Calibri Light",
        "Calibri");

    private static ChartSpace Chart(ChartPlot plot, IReadOnlyList<ChartAxis>? axes = null) => new(
        "xl/charts/chart1.xml",
        AreaFill: null,
        AreaLine: null,
        TxPr: null,
        Title: null,
        AutoTitleDeleted: true,
        new PlotArea(Layout: null, [plot], axes ?? [], Fill: null, Line: null),
        Legend: null,
        DispBlanksAs: null,
        HasStylePart: false,
        RoundedCorners: false);

    private static ChartPlot ColumnPlot() => new(
        "barChart",
        BarDirection.Column,
        Grouping.Clustered,
        VaryColors: false,
        GapWidth: null,
        Overlap: null,
        ScatterStyle: null,
        FirstSliceAng: null,
        ShowMarker: null,
        Labels: null,
        [Series(0, "first", [10.0, 20.0, 30.0]), Series(1, "second", [15.0, 5.0, 25.0])],
        [1, 2],
        Decorations: [],
        Smooth: null);

    private static ChartSeries Series(int index, string name, IReadOnlyList<double> values) => new(
        index,
        index,
        name,
        Fill: null,
        Line: null,
        Marker: null,
        Points: [],
        Labels: null,
        Categories: new DataRef(
            true,
            false,
            false,
            values.Count,
            null,
            [.. values.Select((_, at) => new CachePoint(at, null, $"cat{at}", null))]),
        Values: new DataRef(
            true,
            true,
            false,
            values.Count,
            null,
            [.. values.Select((value, at) => new CachePoint(at, value, null, null))]),
        XValues: null,
        YValues: null,
        Smooth: false,
        Explosion: null,
        Decorations: []);

    /// <summary>
    /// An axis label loses nothing of its number format (FS-05 §5): a skip is a blank, a fill fills nothing in Excel
    /// either, and a section's colour is drawn on a value axis and nowhere else (measured). The columns go from 5 to 30
    /// or, turned over, from -30 to -5.
    /// </summary>
    /// <param name="categories">The format of the categories, which are numbers here.</param>
    /// <param name="values">The value axis's own format.</param>
    /// <param name="turned">Whether the columns hang down.</param>
    [Theory]
    [InlineData("[Color10]0", "0", false)]
    [InlineData("0_)", "0", false)]
    [InlineData("0", "0_)", false)]
    [InlineData("0", "0;[Red]-0", true)]
    [InlineData("0", "* 0_);[Red]-0", true)]
    public void An_axis_label_loses_nothing_of_its_format(string categories, string values, bool turned)
    {
        ChartPlot plot = ColumnPlot();
        double sign = turned ? -1.0 : 1.0;
        ChartSeries[] series =
        [
            .. plot.Series.Select((one, at) => Series(at, one.Name!, [.. one.Values!.Points.Select(point => sign * point.Number!.Value)]) with
            {
                Categories = new DataRef(
                    true, true, false, 3, categories, [.. Enumerable.Range(0, 3).Select(static slot => new CachePoint(slot, slot + 1.0, null, null))]),
            }),
        ];

        Plan(Chart(
            plot with { Series = series },
            [Axes()[0], Axes()[1] with { NumberFormat = new NumberFormat(values, SourceLinked: false) }]))
            .ShouldNotBeNull();

        Status(Report(), Features.F_CHT_AxisNumfmt).ShouldBe(FeatureStatus.Rendered);
    }

    private static IReadOnlyList<ChartAxis> Axes() =>
    [
        new(
            AxisKind.Category,
            1,
            2,
            AxisPosition.Bottom,
            Deleted: false,
            new AxisScaling(null, null, null, false),
            MajorGridlines: false,
            MinorGridlines: false,
            Title: null,
            NumberFormat: null,
            TickMark.Outside,
            TickMark.None,
            TickLabelPosition.NextTo,
            CrossBetween.Between,
            MajorUnit: null,
            MinorUnit: null,
            TickLabelSkip: null,
            TickMarkSkip: null,
            Line: null,
            TxPr: null),
        new(
            AxisKind.Value,
            2,
            1,
            AxisPosition.Left,
            Deleted: false,
            new AxisScaling(null, null, null, false),
            MajorGridlines: true,
            MinorGridlines: false,
            Title: null,
            NumberFormat: null,
            TickMark.Outside,
            TickMark.None,
            TickLabelPosition.NextTo,
            CrossBetween.Between,
            MajorUnit: null,
            MinorUnit: null,
            TickLabelSkip: null,
            TickMarkSkip: null,
            Line: null,
            TxPr: null),
    ];
}
