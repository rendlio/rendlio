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
/// whole conversion is what produced it.
/// </remarks>
public sealed class ChartRendererTests : IDisposable
{
    private readonly FontResolver _fonts;
    private readonly TextShaper _shaper;
    private readonly ReportBuilder _report;

    /// <summary>Builds one renderer context over the tree's bundled fonts.</summary>
    public ChartRendererTests()
    {
        _report = new ReportBuilder(ChartRun.Messages.Combine(TextWarnings.Messages));
        _fonts = new FontResolver(new FontResolverOptions { UseSystemFonts = false }, _report);
        _shaper = new TextShaper(_fonts, _report);
    }

    /// <inheritdoc/>
    public void Dispose() => _shaper.Dispose();

    /// <summary>A chart with no clustered bar plot is not drawn, and says nothing while not drawing it.</summary>
    [Fact]
    public void A_chart_with_no_bar_plot_is_not_planned_and_reports_nothing()
    {
        ChartSpace pie = Chart(new ChartPlot(
            "pieChart",
            BarDir: null,
            Grouping: null,
            VaryColors: null,
            GapWidth: null,
            Overlap: null,
            ScatterStyle: null,
            FirstSliceAng: null,
            ShowMarker: null,
            Labels: null,
            Series: [],
            AxisIds: []));

        Plan(pie).ShouldBeNull();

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

    /// <summary>§3.1's stacked arm: the frame draws, the series do not, W4003 says so.</summary>
    [Fact]
    public void A_stacked_bar_plot_draws_its_frame_and_reports_its_series_unsupported()
    {
        ChartPlan plan = Plan(Chart(ColumnPlot() with { Grouping = Grouping.Stacked }, Axes()))
            .ShouldNotBeNull();

        // The frame, the axes and their labels are still there.
        plan.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300))
            .OfType<IrFillRectOp>()
            .ShouldNotBeEmpty();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.GroupingNotSupported, StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        Status(report, Features.F_CHT_Stacked).ShouldBe(FeatureStatus.Unsupported);
        report.Features.Any(static entry =>
            string.Equals(entry.Id, Features.F_CHT_ColumnClustered, StringComparison.Ordinal))
            .ShouldBeFalse("a stacked bar plot is not §12's column-clustered row");
    }

    /// <summary>§1's combo rule: a child this milestone does not draw is omitted and reported.</summary>
    [Fact]
    public void A_non_bar_child_beside_a_bar_one_is_omitted_with_W4002_and_its_own_id()
    {
        var chart = new ChartSpace(
            "xl/charts/chart1.xml",
            AreaFill: null,
            AreaLine: null,
            TxPr: null,
            Title: null,
            AutoTitleDeleted: true,
            new PlotArea(
                Layout: null,
                [ColumnPlot(), ColumnPlot() with { Element = "lineChart" }],
                Axes(),
                Fill: null,
                Line: null),
            Legend: null,
            DispBlanksAs: null,
            HasStylePart: false,
            RoundedCorners: false);

        Plan(chart).ShouldNotBeNull();

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning =>
            string.Equals(warning.Code, ChartWarnings.ChartTypeNotSupported, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Message.ShouldContain("lineChart");
        Status(report, Features.F_CHT_Line).ShouldBe(FeatureStatus.Unsupported);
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
        VaryColors: null,
        GapWidth: null,
        Overlap: null,
        ScatterStyle: null,
        FirstSliceAng: null,
        ShowMarker: null,
        Labels: null,
        [Series(0, "first", [10.0, 20.0, 30.0]), Series(1, "second", [15.0, 5.0, 25.0])],
        [1, 2]);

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
        Smooth: null,
        Explosion: null);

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
