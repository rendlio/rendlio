using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.1–§10 for one chart frame: the frame-to-plot pipeline, with the two clustered bar
/// families, the line family, the area family, the pie and the XY scatter as the geometry it draws.
/// </summary>
/// <remarks>
/// <para>
/// <b>Plan decides and reports; paint projects.</b> <see cref="Plan"/> is called once per (selected
/// sheet, chart frame) and writes <em>every</em> report entry the decision to draw owes — FS-00 §3
/// R2, and the reason a chart straddling a page break is still counted once.
/// <see cref="ChartPlan.Paint"/> is pure and knows nothing but a transform.
/// </para>
/// <para>
/// <b>Which charts this renders.</b> A part with at least one <c>c:barChart</c>, <c>c:lineChart</c>
/// or <c>c:areaChart</c> child — §3.1's, §3.2's and §3.4's families, alone or side by side on one
/// axis pair — or a <c>c:scatterChart</c> child (§3.5), whichever of the two kinds comes first in the
/// part; and otherwise a part with at least one <c>c:pieChart</c> child (§3.3). Everything
/// else returns <see langword="null"/>, which means "nothing is painted and §12's sentence
/// stands": its part keeps W4021 and its constructs stay <c>unsupported</c>. A part this renders
/// gets one occurrence per §12-table id at the status the renderer decided and <b>no W4021</b>.
/// </para>
/// <para>
/// <b>Sheet points throughout.</b> Every rectangle, font size and stroke width below is in the
/// chart's own points, at its true size; FS-03 §5.3's page scale is applied at emission (see
/// <see cref="ChartFrameTransform"/>). A renderer that laid out in page points would have to run
/// once per page, and a frame straddling a break would then be laid out twice at two scales.
/// </para>
/// </remarks>
public static class ChartRenderer
{
    /// <summary>
    /// Plans one chart: what it will draw, and every report entry that decision owes.
    /// </summary>
    /// <param name="chart">The chart part, as FS-05 §1–§2's model read built it.</param>
    /// <param name="frameSheetRect">FS-03 §14's <c>frameRect</c>, in sheet points, top-left origin.</param>
    /// <param name="context">The conversion's text pipeline, theme, format engine and accumulator.</param>
    /// <param name="location">FS-09 §2's location for the frame.</param>
    /// <returns>
    /// The plan, or <see langword="null"/> when this milestone draws nothing for the chart — see the
    /// type's remarks for what that means for the report.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="frameSheetRect"/> is not a finite rectangle. A NaN reaching the geometry
    /// below produces a page of NaN coordinates rather than an exception naming the input.
    /// </exception>
    public static ChartPlan? Plan(
        ChartSpace chart,
        IrRect frameSheetRect,
        ChartRenderContext context,
        ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(location);

        if (!double.IsFinite(frameSheetRect.X)
            || !double.IsFinite(frameSheetRect.Y)
            || !double.IsFinite(frameSheetRect.W)
            || !double.IsFinite(frameSheetRect.H))
        {
            throw new ArgumentOutOfRangeException(
                nameof(frameSheetRect),
                frameSheetRect,
                "A chart frame's rectangle must be finite (FS-03 §14).");
        }

        if (frameSheetRect.W <= 0.0 || frameSheetRect.H <= 0.0)
        {
            return null;
        }

        return new ChartPlanBuilder(chart, frameSheetRect, context, location).Build();
    }
}

/// <summary>The §4 pipeline for one chart, and the state it carries between its eight steps.</summary>
/// <remarks>
/// Split across eight files: this one is §1's plot selection, §4's frame, title and reporting;
/// <c>ChartPlanLegend.cs</c> is §9's legend and <c>ChartPlanAxes.cs</c> §5's axes with the bands they take;
/// <c>ChartPlanGeometry.cs</c> is the plot's own fill and gridlines and §3.1's bars; <c>ChartPlanLines.cs</c>
/// is §3.2's polylines and §8's markers; <c>ChartPlanAreas.cs</c> is §3.4's area polygons;
/// <c>ChartPlanPie.cs</c> is §3.3's pie, which takes §4 steps 1–3 and 7–8 and skips the axis steps;
/// and <c>ChartPlanScatter.cs</c> is §3.5's scatter, on two value axes the others' axis code draws.
/// One class rather than eight because every step reads the rectangle the step before it left, and a
/// seam between them would be a rectangle handed over rather than a pipeline.
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail every occurrence a family this milestone does not draw carries.</summary>
    internal const string FamilyNotDrawnDetail =
        "This chart type is not drawn at this milestone; the chart's frame, axes and legend are "
        + "rendered and the plot this construct belongs to is omitted (FS-05 §1, W4002).";

    /// <summary>The detail §3.1's, §3.2's and §3.4's stacked arms carry.</summary>
    private const string StackedDetail =
        "A stacked or percent-stacked grouping is not rendered (FS-05 §3.1, §3.2, §3.4); the chart's "
        + "frame, axes and legend are drawn and the series are omitted.";

    /// <summary>The detail §5.1's M1S arm carries.</summary>
    private const string SecondaryAxisDetail =
        "A series bound to a second value axis is not rendered at this milestone (FS-05 §5.1); "
        + "only the primary axis group is drawn.";

    /// <summary>The detail a drawable plot bound to a second axis pair carries.</summary>
    private const string SecondaryGroupDetail =
        "This plot is bound to a second c:axId pair, which makes it a secondary axis group, and "
        + "that group is not drawn at this milestone (FS-05 §1, §5.1, W4019); the plots on the "
        + "first pair are.";

    /// <summary>The detail a scatter plot and a category-axis plot on one axis pair carry — OPEN-39(h).</summary>
    private const string OtherFamilyDetail =
        "This plot shares its c:axId pair with a plot of the other kind — an XY scatter, whose two axes "
        + "are both value axes, beside a bar, line or area plot, whose points sit in category slots. "
        + "FS-05 states no rule for the two on one pair, so the chart draws the kind of its first plot "
        + "and this one is not drawn (FS-05 OPEN-39).";

    /// <summary>The detail a line plot sharing a horizontal bar plot's axes carries — OPEN-35(m).</summary>
    private const string LineOnBarAxesDetail =
        "This line plot shares its axes with a barDir=\"bar\" plot, whose category axis runs up "
        + "the plot; FS-05 §3.2 places a line's points along a horizontal category axis and states "
        + "no rule for the pairing, so the line is not drawn (FS-05 OPEN-35).";

    /// <summary>The detail an area plot sharing a horizontal bar plot's axes carries — OPEN-37(g).</summary>
    private const string AreaOnBarAxesDetail =
        "This area plot shares its axes with a barDir=\"bar\" plot, whose category axis runs up the "
        + "plot; FS-05 §3.4 places an area's points along a horizontal category axis and states no "
        + "rule for the pairing, so the area is not drawn (FS-05 OPEN-37).";

    /// <summary>The detail a plot's drop lines, high-low lines, up/down bars or series lines carry.</summary>
    private const string PlotDecorationsDetail =
        "The plot carries drop lines, high-low lines, up/down bars or series lines. FS-05 states "
        + "their geometry for the stock family alone (§3.9), so on this plot they are not drawn and "
        + "everything else in it is (FS-05 OPEN-35).";

    /// <summary>The detail a series' error bars carry — FS-05 OPEN-33.</summary>
    private const string ErrorBarsDetail =
        "The series carries error bars (c:errBars), which FS-05 states no rule for, so they are not "
        + "drawn; the series itself is (FS-05 OPEN-33).";

    /// <summary>The detail a series' trendline carries — FS-05 OPEN-34.</summary>
    private const string TrendlineDetail =
        "The series carries a trendline (c:trendline), which FS-05 states no rule for, so it is not "
        + "drawn; the series itself is (FS-05 OPEN-34).";

    /// <summary>The detail a fill colour carrying a transform FS-01 §6.7 does not apply carries.</summary>
    private const string ColorTransformDetail =
        "A fill or a line this chart states carries a "
        + "DrawingML colour transform FS-01 §6.7 states no formula for (a:satMod, say), "
        + "or a system colour FS-01 §6.7.2 substitutes; it is drawn in the colour without the "
        + "transform (FS-05 §7).";

    /// <summary>The detail §4 step 8's data-label arm carries.</summary>
    private const string DataLabelsDetail =
        "Data labels are not drawn at this milestone (FS-05 §4.8).";

    /// <summary>The detail §4.5's manual-layout arm carries.</summary>
    private const string ManualLayoutDetail =
        "The plot area's c:manualLayout states no width or no height, and FS-05 §4.5 gives no rectangle for "
        + "that; the automatic layout is used.";

    /// <summary>The detail §5.2's M1S date-axis arm carries.</summary>
    private const string DateAxisDetail =
        "A date axis is drawn as a category axis at this milestone (FS-05 §5.2), so the dates are "
        + "evenly spaced rather than placed on a time scale.";

    /// <summary>The detail §7's gradient/pattern/picture arm carries.</summary>
    private const string SolidFillDetail =
        "A gradient, pattern or picture fill is drawn as a solid of its first stop or foreground "
        + "colour (FS-05 §7).";

    /// <summary>The detail a theme with no accents carries — FS-05 OPEN-32.</summary>
    private const string NoAccentsDetail =
        "This workbook's theme declares no accent colours, so FS-05 §7's cycle has none to take a base "
        + "from; the series are drawn in grey (FS-05 OPEN-32).";

    /// <summary>The detail a style of gradients and shadows carries.</summary>
    private const string StyleSimplifiedDetail =
        "This chart's c:style is one whose bars, slices and lines have gradients and shadows; they are drawn "
        + "flat, in the colours the gradients are made from (FS-05 §7).";

    /// <summary>The detail a line that states more than a colour, a width and a dash carries.</summary>
    private const string LineSimplifiedDetail =
        "A line of this chart is a double one, is coloured by a gradient or a pattern, or ends in an arrow; it is "
        + "drawn as one line of one colour without the arrow (FS-05 §7).";

    /// <summary>The detail a text that states more than a face, a size, a weight and a colour carries.</summary>
    private const string TextDecorationDetail =
        "Text of this chart is underlined, struck through, in capitals, raised, spaced out, outlined or filled "
        + "with more than one colour; it is drawn without that (FS-05 §7).";

    /// <summary>The detail a title turned otherwise than it is drawn carries.</summary>
    private const string TitleTurnDetail =
        "This title states a turn that is not drawn: a title over the chart or under it is level, and one beside "
        + "an axis reads upwards (FS-05 §10).";

    /// <summary>The detail a stated shadow, glow or bevel carries.</summary>
    private const string EffectsDetail =
        "A shape of this chart states an effect — a shadow, a glow or a bevel — which is not drawn "
        + "(FS-05 §7).";

    /// <summary>The detail a data table carries.</summary>
    private const string DataTableDetail =
        "This chart has a data table under its plot (c:dTable), which is not drawn; the axis labels are in "
        + "its place (FS-05 §4).";

    /// <summary>The detail shapes drawn inside the chart carry.</summary>
    private const string UserShapesDetail =
        "This chart has shapes of its own drawn over it (c:userShapes), which are not drawn (FS-05 §4).";

    /// <summary>The detail §9's overflow arm carries.</summary>
    private const string LegendClippedDetail =
        "The legend has more entries than the chart has room for, and the ones past it are not drawn "
        + "(FS-05 §9).";

    /// <summary>The detail §9's wrapping arm carries — a name folded, not an entry dropped.</summary>
    private const string LegendWrappedDetail =
        "A legend entry is wider than a side legend holds, so FS-05 §9 wraps it onto further lines. Every "
        + "entry is drawn whole; a line may break a word away from where Excel breaks it (OPEN-40).";

    /// <summary>The detail §5's dense-category arm carries — FS-05 OPEN-32(p).</summary>
    private const string DenseCategoryAxisDetail =
        "This axis has more category slots than it has points of length, so the tick marks and "
        + "gridlines it asks for are drawn at every n-th slot boundary rather than at every one — "
        + "two boundaries closer than a point are one boundary. §5 states the marks and no bound "
        + "on how many (OPEN-32); the category labels are thinned by §5's own formula either way.";

    /// <summary>The detail §10's upright-stack arm carries.</summary>
    private const string RotatedTextDetail =
        "Turned chart text is drawn as outlines (FS-05 §10), and this text is not: its face has no "
        + "outlines to turn, or it labels a vertical axis, whose labels are drawn level. A title is then "
        + "an upright stack of glyphs and a label is horizontal.";

    /// <summary>The detail §5 step 8's logarithmic arm carries.</summary>
    private const string LogarithmicDetail =
        "A logarithmic value axis is not supported (FS-05 §5 step 8); a linear scale over the same "
        + "bounds is used, so every plotted position is wrong.";

    /// <summary>The detail a construct on an axis outside the drawn pair carries.</summary>
    private const string UnboundAxisDetail =
        "This construct belongs to an axis no chart-type element in this plot names in its c:axId "
        + "pair, so it is part of a second axis group that is not drawn at this milestone (FS-05 "
        + "§5.1, W4019).";

    /// <summary>The detail every construct a frame with no room for a plot carries.</summary>
    private const string NoPlotRoomDetail =
        "§4 steps 1-4's bands — the title, the legend reserve and the axis label bands — leave this "
        + "frame no rectangle for the plot, so the series, the axes and the gridlines are not drawn. "
        + "The chart area, its border and its title are.";

    /// <summary>The detail §5's coarsened-unit arm carries — FS-05 OPEN-32(m).</summary>
    private const string MajorUnitCoarsenedDetail =
        "§5 step 8's explicit c:min, c:max and c:majorUnit ask for more major ticks than this frame "
        + "can draw apart — two ticks closer than a point are one tick. The unit was stepped up §5's "
        + "own {1,2,5} ladder until the axis fits, so the gridlines and labels are coarser than the "
        + "file asked for. FS-05 states no bound on these three (OPEN-32).";

    /// <summary>The detail §5's non-finite-span arm carries — FS-05 OPEN-32(q).</summary>
    private const string SpanNotFiniteDetail =
        "The bounds FS-05 §5 arrived at for this axis are a pair whose difference is not a finite "
        + "number — two cached values at opposite ends of the double range are enough, as is a "
        + "c:min/c:max pair — and §3's mapping divides by that span. They were dropped and §5 step "
        + "1's empty scale, 0 to 1 by 0.1, drawn in their place, so the axis is labelled 0 to 1 and "
        + "every plotted value is clamped onto it. FS-05 states no rule for this (OPEN-32).";

    /// <summary>The detail §2's clamped-count arm carries — FS-05 OPEN-32(n).</summary>
    private const string CategoryCountClampedDetail =
        "A series cache declares more points than a c:numRef range can address — more than a "
        + "worksheet column has rows — so the categories past that are not laid out. §2 states no "
        + "bound on c:ptCount and FS-05 Open 15 records that FS-12 §5 caps no part of a chart's "
        + "cached data; this is the documented fallback (OPEN-32).";

    /// <summary>The detail §2's no-cache arm carries.</summary>
    private const string NoCacheDetail =
        "A series carries no cached values, so nothing could be plotted for it (FS-05 §2); it keeps "
        + "its legend entry and its colour slot.";

    private readonly ChartSpace _chart;
    private readonly IrRect _frame;
    private readonly ChartRenderContext _context;
    private readonly ReportLocation _location;
    private readonly ChartText _text;
    private readonly ChartStyleLook _style;
    private readonly Dictionary<ChartConstruct, Occurrence> _occurrences = [];
    private readonly List<IrOp> _ops = [];

    /// <summary>Whether <see cref="SelectPlots"/> left a drawable plot out for naming another axis pair.</summary>
    private bool _secondaryPlot;

    internal ChartPlanBuilder(
        ChartSpace chart,
        IrRect frame,
        ChartRenderContext context,
        ReportLocation location)
    {
        _chart = ChartUnstated.Complete(chart);
        _frame = frame;
        _location = location;

        // Excel gives a workbook that declares no theme its own, so nothing below has to ask.
        ResolvedTheme theme = context.Theme ?? ChartDefaults.ExcelTheme;
        _context = context with { Theme = theme };
        _style = new ChartStyleLook(_chart, theme);
        _text = new ChartText(_context, location, _style.Text);
    }

    /// <summary>§7: the width of a border, an axis or a gridline that states none — the theme's first line style.</summary>
    private double LineWidthPt =>
        _context.Theme?.FormatScheme?.LineStyles is { Count: > 0 } styles && styles[0].Width is { } emu && emu > 0
            ? emu / EmuPerPoint
            : ChartDefaults.ThemelessLineWidthPt;

    /// <summary>§7: a series line's width when it states none.</summary>
    private double SeriesLineWidthPt => _style.SeriesLineFactor * LineWidthPt;

    /// <summary>
    /// §7: the colour of an axis or a gridline that states none — the border's in a part Excel wrote
    /// (<see cref="WrittenByExcel"/>), and the theme's dk1 itself in any other writer's.
    /// </summary>
    private Rgba LineColor => WrittenByExcel ? BorderColor : _style.Dark;

    /// <summary>
    /// §4.9: whether the title's size and the axes' colour are Excel's own — in a workbook Excel 2007 saved
    /// last, and in any part that states a <c>c14:style</c>.
    /// </summary>
    private bool WrittenByExcel => _chart.LastEditedByExcel2007 || _chart.StatesStyle2010;

    /// <summary>
    /// §7: the colour of a border that states none — the theme's dk1 at three quarters tint, through the
    /// shade the theme's first line style puts on it.
    /// </summary>
    private Rgba BorderColor => Tinted(ChartDefaults.LineTint);

    /// <summary>§7: the colour of a minor gridline that states none — half tint, whoever wrote the part.</summary>
    private Rgba MinorLineColor => Tinted(ChartDefaults.MinorLineTint);

    private Rgba Tinted(int tint)
    {
        Rgba color = DrawingMlColorTransforms.Tint(_style.Dark, tint);
        if (_context.Theme?.FormatScheme?.LineStyles is { Count: > 0 } styles
            && styles[0].Fill is ShapeFill.Solid { Color: { } stated })
        {
            foreach (ColorTransform transform in stated.PendingTransforms)
            {
                if (string.Equals(transform.Element, "shade", StringComparison.Ordinal)
                    && transform.Value is { } value and >= 0 and <= DrawingMlColorTransforms.PercentageScale)
                {
                    color = DrawingMlColorTransforms.Shade(color, value);
                }
            }
        }

        return color;
    }

    /// <summary>English Metric Units in a point.</summary>
    private const double EmuPerPoint = 12_700.0;

    /// <summary>Runs §4 steps 1–8, or answers that this milestone draws nothing for the chart.</summary>
    internal ChartPlan? Build()
    {
        // §3.1's, §3.2's and §3.4's axis families first, and the pie only for a part that carries none:
        // a pie beside a bar plot is §1's combo, and the axis families keep the axes and the W4002 for
        // every other child that they had before the pie landed (FS-05 OPEN-38(h)).
        PlotGroup? group = SelectPlots();
        if (group is null)
        {
            return BuildPie();
        }

        // Every construct the model carries, at the status this renderer will have decided by the
        // time the plan is returned. Recorded as the pipeline runs and flushed once at the end,
        // because ReportBuilder.Add aggregates by (id, status) and a construct recorded twice at two
        // statuses would be two entries for one chart.
        ReportLook();
        if (group.Primary.Family == PlotFamily.Scatter)
        {
            BuildScatter(group);
            Flush();
            return new ChartPlan(_ops);
        }

        ChartAxes axes = ResolveAxes(group);
        IReadOnlyList<PlotSeries> plots = ReadSeries(group);
        CategoryLabels categories = ReadCategories(group, axes.Category);

        // §4 steps 1–3 first: how many labels the value axis has room for depends on what the title and
        // the legend leave.
        IrRect inner = PaintFrameAndInner();
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(inner, SeriesItems(group, plots, axes, categories, inner));
        if (plots.Any(static plot => plot.Series.Count > 0))
        {
            PaintPlot(group, axes, plots, categories, legend?.Remaining ?? inner);
        }

        // A chart with no series at all has no plot and no axes in Excel either (measured).
        PaintTitle(inner);
        PaintLegend(legend);
        ReportDataLabels(group.Members.Select(static member => member.Plot));

        Flush();
        return new ChartPlan(_ops);
    }

    /// <summary>§4 steps 4–7 for the families on a category axis: the scale, the plot rectangle and everything in and beside it.</summary>
    /// <param name="group">The planned plots.</param>
    /// <param name="axes">Their two axes.</param>
    /// <param name="plots">Their series.</param>
    /// <param name="categories">The categories' labels.</param>
    /// <param name="body">What the title and the legend left.</param>
    private void PaintPlot(PlotGroup group, ChartAxes axes, IReadOnlyList<PlotSeries> plots, CategoryLabels categories, IrRect body)
    {
        // Excel stands an area alone on the axes' own ends when the part does not say where (measured).
        bool areas = group.Members.All(static member => member.Family == PlotFamily.Area);
        bool onTicks = axes.Value?.CrossBetween is { } stated
            ? stated == CrossBetween.MidCat && group.Members.All(static member => member.Family != PlotFamily.Bar)
            : areas;
        CategorySlots slots = new(
            default,
            group.Transposed,
            axes.Category?.Scaling.MaxMin == true,
            categories.Count,
            onTicks);

        AxisPlan? value = PlanAxis(axes.Value, upright: !group.Transposed);
        AxisPlan? category = PlanAxis(axes.Category, upright: group.Transposed);
        ValueScale scale = BuildScale(axes, plots, DivisionsIn(body, value, category, group.Transposed));
        string? code = AxisFormatCode(axes.Value);
        string[] labels = ValueLabels(code, scale, axes.Value);
        labels = group.Transposed ? labels : Shown(labels, code, scale, axes.Value);
        double baseline = CrossingValue(axes.Category, scale);
        value = value?.At(CategoryCrossing(axes.Value, axes.Category, slots), slots.Reversed);
        category = category?.At(scale.Position(baseline), scale.MaxMin);
        IrRect plotRect = group.Transposed
            ? LayOutAxes(body, category, value, slots, categories, [], labels)
            : LayOutAxes(body, value, category, slots, categories, labels, []);
        if (group.Transposed)
        {
            (scale, labels) = Thinned(scale, labels, axes.Value, plotRect.W);
            labels = Shown(labels, code, scale, axes.Value);
        }

        // §4 steps 1-4's bands can take the whole inner rect — a small frame with wide value labels,
        // a title that wraps to several lines, a legend of many rows. Every paint below then
        // returns early, and the constructs SelectPlots and ResolveAxes recorded `rendered` would
        // claim geometry no op carries. Recorded here, where the rectangle is known and before
        // anything reads it, because Record keeps the worse status and this is the worse one.
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            foreach (PlannedPlot member in group.Members)
            {
                if (!member.Stacked)
                {
                    Record(FamilyConstruct(member), FeatureStatus.Approximated, NoPlotRoomDetail);
                }
            }

            ReportNoPlotRoom();
            return;
        }

        // §4 steps 6–8, in §4 step 7's paint order. The chart fill and border are already down.
        slots = slots with { Plot = plotRect };
        PaintPlotFill(plotRect);
        PaintGridlines(plotRect, slots, axes, scale);
        PaintPlotBorder(plotRect);
        PaintSeriesAndAxes(plotRect, slots, plots, scale, baseline, () =>
        {
            if (value is not null)
            {
                PaintValueAxis(plotRect, slots.Transposed, value, scale, labels);
            }

            if (category is not null)
            {
                PaintCategoryAxis(plotRect, slots, category, categories);
            }
        });
    }

    /// <summary>
    /// The entries a drawn chart owes for how it looks: its colours, and what it states that nothing here
    /// draws (FS-05 §7).
    /// </summary>
    private void ReportLook()
    {
        Record(ChartConstruct.SeriesColors, FeatureStatus.Rendered);
        if (!SeriesPalette.HasAccents(_context.Theme))
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, NoAccentsDetail);
        }

        if (_style.IsSimplified
            && _chart.PlotArea.Plots.Any(static plot => plot.Series.Any(static one => one.Fill is null && one.Line is null)))
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, StyleSimplifiedDetail);
        }

        if (_chart.StatesEffects)
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, EffectsDetail);
        }

        if (_chart.PlotArea.StatesDataTable)
        {
            Record(ChartConstruct.Other, FeatureStatus.Approximated, DataTableDetail);
        }

        if (_chart.StatesUserShapes)
        {
            Record(ChartConstruct.Other, FeatureStatus.Approximated, UserShapesDetail);
        }
    }

    /// <summary>
    /// §5 step 7's ceiling for one value axis: ten divisions, or as many as keep its labels readable.
    /// </summary>
    /// <param name="body">What the title and the legend left of the chart area.</param>
    /// <param name="axis">The value axis.</param>
    /// <param name="other">The axis it is paired with, whose labels and title shorten it.</param>
    /// <param name="horizontal">Whether the axis runs along the plot's bottom.</param>
    /// <remarks>
    /// Excel decides this before it knows how much room the other axis's labels take: it counts one line for
    /// those under the plot and nothing for those beside it, and beside long names it draws a value axis with
    /// labels as near as 17 pt (measured, FS-05 §5).
    /// </remarks>
    private static int DivisionsIn(IrRect body, AxisPlan? axis, AxisPlan? other, bool horizontal)
    {
        if (axis is not { Labelled: true })
        {
            return ChartDefaults.MaxDivisions;
        }

        double length = (horizontal ? body.W : body.H - (other is { Labelled: true } ? other.Text.LineHeightPt : 0.0))
            - (other?.TitleLinesPt ?? 0.0);
        double pitch = axis.Text.SizePt * (horizontal ? ChartDefaults.SideBySideLabelPitchFactor : ChartDefaults.LabelPitchFactor);
        return (int)Math.Clamp(Math.Floor(length / pitch), 1.0, ChartDefaults.MaxDivisions);
    }

    /// <summary>
    /// The entries §4 steps 1–4 owe when they leave no plot rectangle: every construct already claimed
    /// drawn that only the plot could have held, and none the chart does not carry.
    /// </summary>
    private void ReportNoPlotRoom()
    {
        foreach (ChartConstruct claimed in new[]
        {
            ChartConstruct.Scatter,
            ChartConstruct.Markers,
            ChartConstruct.AxisValue,
            ChartConstruct.AxisCategory,
            ChartConstruct.DateAxis,
            ChartConstruct.Gridlines,
        })
        {
            if (_occurrences.ContainsKey(claimed))
            {
                Record(claimed, FeatureStatus.Approximated, NoPlotRoomDetail);
            }
        }
    }

    // ------------------------------------------------------------- selection ---

    /// <summary>
    /// §1's combo rule over the part's chart-type children: every plot of an axis family this
    /// milestone draws that is bound to the first such plot's <c>c:axId</c> pair, in document order;
    /// every other child is reported and omitted. A part with no such plot is
    /// <see cref="BuildPie"/>'s to answer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>One axis pair.</b> §1 binds a plot to "that pair's axes" and calls a plot whose children
    /// resolve to more than one value axis a secondary-axis plot, which §5.1 draws at M4. So the pair
    /// the first drawable plot names is the one drawn, and a drawable plot on any other pair is
    /// reported rather than drawn — W4019's arm, which <see cref="ResolveAxes"/> raises.
    /// </para>
    /// <para>
    /// <b>One bar plot, any number of line and area plots.</b> §3.1 gives one bar plot one set of
    /// slots, and two bar plots on one pair would have to share them, which §3.1 states no rule for —
    /// so the first is drawn and a second is reported like any other omission rather than merged
    /// silently. Line and area plots share nothing but the slot centres §3.2 and §3.4 put their points
    /// at, so each one on the pair is drawn: bars and areas in document order, and every line over them,
    /// wherever the file writes it (§4 step 7). The combo the corpus census found on real files (a clustered
    /// column plot and a line plot on one <c>c:catAx</c>/<c>c:valAx</c> pair) is that rule.
    /// </para>
    /// <para>
    /// <b>A scatter plot and a category-axis plot do not share a pair</b> (FS-05 <c>OPEN-39</c>(h)). A
    /// scatter scales both of its axes as values and the other families slot one of theirs, and FS-05
    /// states no rule for the two on one pair — so the kind of the first drawable plot is what the
    /// chart draws, every plot of that kind on its pair with it, and a plot of the other kind is
    /// reported with the constructs inside it.
    /// </para>
    /// <para>
    /// <b>A line or area plot on a <c>barDir="bar"</c> pair is not drawn.</b> That pair's category axis
    /// runs up the plot, and §3.2 and §3.4 place their points along a horizontal one; FS-05 states no
    /// rule for either pairing, so the plot is reported (FS-05 <c>OPEN-35</c>(m), <c>OPEN-37</c>(g)).
    /// </para>
    /// </remarks>
    private PlotGroup? SelectPlots()
    {
        // Two passes, and the order is load-bearing: nothing may be reported until it is settled
        // that this chart renders at all. A part whose only plot is a radar draws nothing, keeps
        // §12's whole sentence, and must not also collect a W4002 saying its radar was omitted from a
        // chart that was never drawn.
        ChartPlot? first = null;
        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (FamilyOf(plot) is not null)
            {
                first = plot;
                break;
            }
        }

        if (first is null)
        {
            return null;
        }

        var members = new List<PlannedPlot>();
        PlannedPlot? bars = null;

        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (FamilyOf(plot) is not { } family)
            {
                ReportOmittedPlot(plot);
                continue;
            }

            if (!SameAxisPair(plot, first))
            {
                _secondaryPlot = true;
                Record(ConstructOf(plot), FeatureStatus.Unsupported, SecondaryGroupDetail);
                ReportOmittedConstructs(plot, SecondaryGroupDetail);
                continue;
            }

            if ((family == PlotFamily.Scatter) != (FamilyOf(first) == PlotFamily.Scatter))
            {
                Record(ConstructOf(plot), FeatureStatus.Unsupported, OtherFamilyDetail);
                ReportOmittedConstructs(plot, OtherFamilyDetail);
                continue;
            }

            var planned = new PlannedPlot(
                plot,
                family,
                plot.Grouping is Grouping.Stacked or Grouping.PercentStacked);

            if (family == PlotFamily.Bar)
            {
                if (bars is not null)
                {
                    ReportOmittedPlot(plot);
                    continue;
                }

                bars = planned;
            }

            members.Add(planned);
        }

        bool transposed = bars?.Plot.BarDir == BarDirection.Bar;
        if (transposed)
        {
            foreach (PlannedPlot line in members.Where(static member => member.Family == PlotFamily.Line))
            {
                Record(ConstructOf(line.Plot), FeatureStatus.Unsupported, LineOnBarAxesDetail);
                ReportOmittedConstructs(line.Plot, LineOnBarAxesDetail);
            }

            foreach (PlannedPlot area in members.Where(static member => member.Family == PlotFamily.Area))
            {
                Record(ConstructOf(area.Plot), FeatureStatus.Unsupported, AreaOnBarAxesDetail);
                ReportOmittedConstructs(area.Plot, AreaOnBarAxesDetail);
            }

            members.RemoveAll(static member => member.Family is PlotFamily.Line or PlotFamily.Area);
        }

        foreach (PlannedPlot member in members)
        {
            // §3.1's, §3.2's and §3.4's stacked arms. A stacked plot still has a frame, axes and a legend —
            // what it has not got is series geometry, which is exactly what W4003 says.
            if (member.Stacked)
            {
                Warn(
                    ChartWarnings.GroupingNotSupported,
                    [member.Plot.Grouping is Grouping.Stacked ? "stacked" : "percentStacked"]);
                Record(ChartConstruct.Stacked, FeatureStatus.Unsupported, StackedDetail);
            }
            else
            {
                Record(FamilyConstruct(member), FeatureStatus.Rendered);
            }

            ReportDecorations(member);
        }

        // §2's n over every plot the group draws, because they share one category axis and so one
        // set of slots.
        (int categories, bool clamped) = PlottedData.CategoryCount(
            [.. members.SelectMany(static member => member.Plot.Series)]);
        if (clamped)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, CategoryCountClampedDetail);
        }

        return new PlotGroup(members, transposed, categories);
    }

    /// <summary>
    /// §1's "unsupported children → W4002" for every chart-type child but the pie this plan draws.
    /// </summary>
    /// <param name="chosen">The child that is drawn.</param>
    /// <remarks>
    /// Called only once it is settled that the chart renders at all: a part whose only plot is a
    /// family this milestone does not draw keeps §12's whole sentence, and must not also collect a
    /// W4002 saying its plot was omitted from a chart that was never drawn.
    /// </remarks>
    private void ReportOtherPlots(ChartPlot chosen)
    {
        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (!ReferenceEquals(plot, chosen))
            {
                ReportOmittedPlot(plot);
            }
        }
    }

    /// <summary>
    /// One chart-type child the plan leaves out for its family: W4002, §12's own id for it so a report
    /// read on ids alone still names the family that went missing, and the constructs inside it.
    /// </summary>
    private void ReportOmittedPlot(ChartPlot plot)
    {
        Warn(ChartWarnings.ChartTypeNotSupported, [plot.Element]);
        Record(ConstructOf(plot), FeatureStatus.Unsupported, FamilyNotDrawnDetail);
        ReportOmittedConstructs(plot, FamilyNotDrawnDetail);
    }

    /// <summary>Which §3 family this milestone draws a chart-type child with, if any.</summary>
    private static PlotFamily? FamilyOf(ChartPlot plot) => plot.Element switch
    {
        "barChart" => PlotFamily.Bar,
        "lineChart" => PlotFamily.Line,
        "areaChart" => PlotFamily.Area,
        "scatterChart" => PlotFamily.Scatter,
        _ => null,
    };

    /// <summary>
    /// Whether two plots name the same <c>c:axId</c> pair — the binding §1 makes, in either order.
    /// </summary>
    private static bool SameAxisPair(ChartPlot left, ChartPlot right) =>
        left.AxisIds.Count == right.AxisIds.Count
        && left.AxisIds.All(id => right.AxisIds.Contains(id));

    /// <summary>The §12 row a drawn, unstacked plot's own occurrence is recorded under.</summary>
    private static ChartConstruct FamilyConstruct(PlannedPlot plot) => plot.Family switch
    {
        PlotFamily.Line => ChartConstruct.Line,
        PlotFamily.Area => ChartConstruct.Area,
        PlotFamily.Scatter => ChartConstruct.Scatter,
        _ => plot.Plot.BarDir == BarDirection.Bar
            ? ChartConstruct.BarClustered
            : ChartConstruct.ColumnClustered,
    };

    /// <summary>§12's table, read off the model: which feature id a chart-type child is.</summary>
    /// <remarks>
    /// The grouping is asked first, as §12's own pass asks it: its table gives a stacked or
    /// percentStacked bar, line or area plot the <c>F-CHT-stacked</c> row rather than its family's.
    /// </remarks>
    private static ChartConstruct ConstructOf(ChartPlot plot)
    {
        bool stacked = plot.Grouping is Grouping.Stacked or Grouping.PercentStacked;
        return plot.Element switch
        {
            "barChart" or "lineChart" or "areaChart" when stacked => ChartConstruct.Stacked,
            "barChart" => plot.BarDir == BarDirection.Bar
                ? ChartConstruct.BarClustered
                : ChartConstruct.ColumnClustered,
            "lineChart" => ChartConstruct.Line,
            "pieChart" => ChartConstruct.Pie,
            "areaChart" => ChartConstruct.Area,
            "scatterChart" => ChartConstruct.Scatter,
            _ => ChartConstruct.Other,
        };
    }

    /// <summary>
    /// The plot-level lines and bars a drawn plot carries and nothing here draws — FS-05
    /// <c>OPEN-35</c>(l) — owed an entry on the plot's own family id.
    /// </summary>
    /// <remarks>
    /// A stacked plot owes nothing more: its series are not drawn either, and the
    /// <c>F-CHT-stacked</c> entry W4003 came with already says so for everything that rides on them.
    /// </remarks>
    private void ReportDecorations(PlannedPlot member)
    {
        if (!member.Stacked && member.Plot.Decorations.Count > 0)
        {
            Record(FamilyConstruct(member), FeatureStatus.Approximated, PlotDecorationsDetail);
        }
    }

    /// <summary>
    /// The §12 constructs a chart-type element the plan leaves out carries inside it, each at
    /// <c>unsupported</c> with the omission's own detail.
    /// </summary>
    /// <remarks>
    /// §1's fourth bullet reports a drawn chart's constructs "at the status the renderer decided",
    /// and for a plot left out of the plan that status is the plot's: its markers, its smooth flag,
    /// its labels and its explosion are drawn by nothing either. Recording the family id alone lets
    /// them vanish with the §12 sentence the plan retired — a chart whose only markers sit on a line
    /// plot bound to a second axis pair would carry no <c>F-CHT-markers</c> entry at all. The tests
    /// are §12's own rows, read off the model rather than the markup: a series' <c>c:marker</c> whose
    /// symbol is not <c>none</c> (a symbol-less one included, and one that a line or a scatter does not state at
    /// all, which Excel draws too), a point's <c>c:symbol</c> that is not
    /// <c>none</c>, a <c>c:smooth</c> of 1 or a smooth <c>c:scatterStyle</c>, a <c>c:dLbls</c> that is
    /// not deleted, a <c>c:explosion</c> above 0. Nothing is drawn, so no rendering code (W4004, W4013,
    /// W4007) is raised: the plot's own W4002 or W4019 is the sentence, and these are its rows.
    /// </remarks>
    private void ReportOmittedConstructs(ChartPlot plot, string detail)
    {
        bool markers = false;
        bool smooth = plot.Smooth == true
            || plot.ScatterStyle is ScatterStyle.Smooth or ScatterStyle.SmoothMarker;
        bool labels = LabelsRequested(plot.Labels);
        bool explosion = false;

        foreach (ChartSeries one in plot.Series)
        {
            markers |= StatesMarkers(one) || (one.Marker is null && plot.Element is "lineChart" or "scatterChart");
            smooth |= one.Smooth == true;
            labels |= LabelsRequested(one.Labels);
            explosion |= StatesExplosion(one);
        }

        if (markers)
        {
            Record(ChartConstruct.Markers, FeatureStatus.Unsupported, detail);
        }

        if (smooth)
        {
            Record(ChartConstruct.Smooth, FeatureStatus.Unsupported, detail);
        }

        if (labels)
        {
            Record(ChartConstruct.DataLabels, FeatureStatus.Unsupported, detail);
        }

        if (explosion)
        {
            Record(ChartConstruct.PieExplosion, FeatureStatus.Unsupported, detail);
        }
    }

    /// <summary>§4.8: whether a <c>c:dLbls</c> asks for labels (<see cref="DataLabels.Requested"/>).</summary>
    private static bool LabelsRequested(DataLabels? labels) => labels is { Requested: true };

    /// <summary>
    /// §12's markers row, read off one series: its own <c>c:marker</c> whose symbol is not
    /// <c>none</c> — a symbol-less one included, the row's measured second arm — or a point's
    /// <c>c:symbol</c> that is not <c>none</c>.
    /// </summary>
    private static bool StatesMarkers(ChartSeries one) =>
        (one.Marker is { } marker && !IsNone(marker.Symbol))
        || one.Points.Any(static point => point.Marker?.Symbol is { } symbol && !IsNone(symbol));

    /// <summary>§12's explosion row, read off one series: a <c>c:explosion</c> above 0 on it or on a point.</summary>
    private static bool StatesExplosion(ChartSeries one) =>
        one.Explosion > 0 || one.Points.Any(static point => point.Explosion > 0);

    private static bool IsNone(string? symbol) => string.Equals(symbol, "none", StringComparison.Ordinal);

    // ------------------------------------------------------------------ axes ---

    /// <summary>
    /// The axis pair §1 binds the drawn plots to, found through <c>c:axId</c> and never by document
    /// order.
    /// </summary>
    private ChartAxes ResolveAxes(PlotGroup group)
    {
        ChartAxis? value = null;
        ChartAxis? category = null;

        foreach (uint id in group.Primary.Plot.AxisIds)
        {
            foreach (ChartAxis axis in _chart.PlotArea.Axes)
            {
                if (axis.Id != id)
                {
                    continue;
                }

                if (axis.Kind == AxisKind.Value)
                {
                    value ??= axis;
                }
                else
                {
                    category ??= axis;
                }
            }
        }

        ReportSecondaryGroup();
        if (value is not null)
        {
            RecordValueAxis(value);
        }

        if (category is not null)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Rendered);
            if (category.NumberFormat is not null)
            {
                Record(ChartConstruct.AxisNumberFormat, FeatureStatus.Rendered);
            }

            // §5.2's M1S arm: a c:dateAx is drawn as a category axis, so the dates are evenly
            // spaced. The construct is F-CHT-date-axis, which is an M4 id — approximated, not
            // rendered, because the axis the file asked for is not the axis that was drawn.
            if (category.Kind == AxisKind.Date)
            {
                Warn(ChartWarnings.DateAxisTreatedAsCategory, []);
                Record(ChartConstruct.DateAxis, FeatureStatus.Approximated, DateAxisDetail);
            }
        }

        RecordAxisFurniture(value, category);
        return new ChartAxes(value, category);
    }

    /// <summary>
    /// §12's own proxy for a secondary group, and the plot-side fact that reaches the same sentence:
    /// W4019 and <c>F-CHT-secondary-axis</c> at <c>unsupported</c>.
    /// </summary>
    /// <remarks>
    /// "More than two axis elements in one <c>c:plotArea</c>", Open 9 — so this renderer and the
    /// detection pass agree on which charts have one. At M1S §5.1 is not implemented, so the second
    /// group's series are not drawn and W4019 says so. A drawable plot <see cref="SelectPlots"/>
    /// found on a second pair is the same fact reached from the plot's side, and it owes the same
    /// sentence however few axis elements the part declares.
    /// </remarks>
    private void ReportSecondaryGroup()
    {
        if (_chart.PlotArea.Axes.Count > 2 || _secondaryPlot)
        {
            Warn(ChartWarnings.SecondaryAxisSeriesNotRendered, []);
            Record(ChartConstruct.SecondaryAxis, FeatureStatus.Unsupported, SecondaryAxisDetail);
        }
    }

    /// <summary>
    /// One drawn <c>c:valAx</c>'s occurrences: the axis, its number format, and §5 step 8's
    /// logarithmic arm (W4016).
    /// </summary>
    private void RecordValueAxis(ChartAxis value)
    {
        Record(ChartConstruct.AxisValue, FeatureStatus.Rendered);
        if (value.NumberFormat is not null)
        {
            Record(ChartConstruct.AxisNumberFormat, FeatureStatus.Rendered);
        }

        if (value.Scaling.LogBase is { } logBase && logBase > 0.0)
        {
            Warn(ChartWarnings.LogarithmicAxisUnsupported, []);
            Record(ChartConstruct.AxisValue, FeatureStatus.Unsupported, LogarithmicDetail);
        }
    }

    /// <summary>
    /// The gridlines and titles of every axis in the plot area, split on whether the axis is one of
    /// the two the drawn plots' pair names.
    /// </summary>
    /// <param name="first">One axis of the drawn pair, or <see langword="null"/>.</param>
    /// <param name="second">The other, or <see langword="null"/>.</param>
    private void RecordAxisFurniture(ChartAxis? first, ChartAxis? second)
    {
        // The two loops below are split on whether the axis is one this plot's c:axId pair names,
        // because only that pair is painted. An axis outside it carries its gridlines and its title
        // into a group §5.1 does not draw at this milestone, and recording those `rendered` would
        // claim geometry the paint never emits — which, since FS-09 §6 keeps `rendered` out of a
        // convert report, would be an omission with no entry at all rather than a wrong one.
        foreach (ChartAxis axis in _chart.PlotArea.Axes)
        {
            bool bound = ReferenceEquals(axis, first) || ReferenceEquals(axis, second);

            if (!bound)
            {
                if (axis.MajorGridlines || axis.MinorGridlines)
                {
                    Record(ChartConstruct.Gridlines, FeatureStatus.Approximated, UnboundAxisDetail);
                }

                if (axis.Title is not null)
                {
                    Record(ChartConstruct.Title, FeatureStatus.Approximated, UnboundAxisDetail);
                }

                // A date axis is its own §12 row, and the bound pair cannot speak for it the way a
                // bound value or category axis speaks for an unbound one: a chart whose c:dateAx sits
                // on the group that is not drawn would otherwise carry its F-CHT-date-axis nowhere —
                // the area half of a combo whose line half is drawn is that shape.
                if (axis.Kind == AxisKind.Date)
                {
                    Record(ChartConstruct.DateAxis, FeatureStatus.Approximated, UnboundAxisDetail);
                }

                continue;
            }

            if (axis.MajorGridlines || axis.MinorGridlines)
            {
                Record(ChartConstruct.Gridlines, FeatureStatus.Rendered);
            }

            if (axis.Title is not null)
            {
                Record(ChartConstruct.Title, FeatureStatus.Rendered);
            }
        }
    }

    // --------------------------------------------------------------- series ---

    /// <summary>§6's blank rule, chart-level, with its <c>gap</c> default applied.</summary>
    private DisplayBlanks Blanks =>
        _chart.DispBlanksAs is DisplayBlanks.Zero or DisplayBlanks.Span
            ? _chart.DispBlanksAs.Value
            : DisplayBlanks.Gap;

    /// <summary>
    /// §2's extraction and §7's colours, over every planned plot's series in document order.
    /// </summary>
    /// <remarks>
    /// <b>§7's <c>j</c> is the series' own <c>c:idx</c>.</b> Excel numbers a chart's series once, across
    /// every chart-type child, and colours and names them by that number whatever order they are written
    /// in: an area chart whose first <c>c:ser</c> states <c>c:idx val="1"</c> is drawn in the second
    /// accent (measured, FS-05 §7).
    /// </remarks>
    private List<PlotSeries> ReadSeries(PlotGroup group)
    {
        var plots = new List<PlotSeries>(group.Members.Count);
        foreach (PlannedPlot member in group.Members)
        {
            var series = new List<PlottedSeries>(member.Plot.Series.Count);
            foreach (ChartSeries one in member.Plot.Series)
            {
                int index = SeriesIndex(one);
                series.Add(member.Family switch
                {
                    PlotFamily.Line => ReadLineSeries(member, one, index, group.CategoryCount),
                    PlotFamily.Area => ReadAreaSeries(member, one, index, group.CategoryCount),
                    _ => ReadBarSeries(member, one, index, group.CategoryCount),
                });
            }

            plots.Add(new PlotSeries(member, series));
        }

        return plots;
    }

    /// <summary>How many series the chart has, across every chart-type child — what §7's cycle is spread over.</summary>
    private int SeriesCount => _chart.PlotArea.Plots.Sum(static plot => plot.Series.Count);

    /// <summary>§7's colour at one step of the cycle.</summary>
    private Rgba CycleColor(int index, int count) => _style.Color(index, count);

    /// <summary>
    /// What a bar, an area or a slice is edged with: the file's own line — when that has a colour or another
    /// fill; a width alone is no outline (measured, FS-05 §7) — or the one its style gives it.
    /// </summary>
    private LineStyle? OutlineOf(LineStyle? stated, int index) => stated switch
    {
        { NoLine: true } => null,
        { FillUnstated: false } => stated,
        _ => _style.Outline(index) is { } color
            ? new LineStyle(color, stated?.WidthPt ?? LineWidthPt, false, false, false) { Dash = stated?.Dash }
            : null,
    };

    /// <summary>§7's index for one series — its <c>c:idx</c>, held to a number the cycle can take.</summary>
    private static int SeriesIndex(ChartSeries one) => Math.Max(0, one.Idx);

    /// <summary>One bar series: §2's values, §7's colour, §3.1's explicit outline.</summary>
    private PlottedSeries ReadBarSeries(PlannedPlot member, ChartSeries one, int index, int categoryCount)
    {
        bool hasCache = ReadCache(one, index);

        if (one.Marker?.Symbol is { } symbol && !string.Equals(symbol, "none", StringComparison.Ordinal))
        {
            Record(ChartConstruct.Markers, FeatureStatus.Unsupported, FamilyNotDrawnDetail);
        }

        if (one.Smooth == true)
        {
            Record(ChartConstruct.Smooth, FeatureStatus.Unsupported, FamilyNotDrawnDetail);
        }

        if (one.Explosion is { } explosion && explosion > 0)
        {
            Record(ChartConstruct.PieExplosion, FeatureStatus.Unsupported, FamilyNotDrawnDetail);
        }

        ReportSeriesDecorations(member, one);

        Dictionary<int, PointLook>? points = PointLooks(one, index);
        return new PlottedSeries(
            index,
            one.Name ?? PlottedData.FallbackName(index),
            PlottedData.Values(one.Values, categoryCount, Blanks),
            SeriesColor(index, one.Fill),
            OutlineOf(one.Line, index),
            hasCache)
        {
            NoFill = one.Fill is { Kind: FillKind.None },
            InvertNegative = one.InvertIfNegative == true,
            PointLooks = points,

            // §7: the one series of a chart whose colours vary takes the cycle point by point, and in §9's legend
            // it is listed point by point even when its own fill leaves them all alike (measured). So is one with
            // a point of its own look, for whatever reason.
            Varied = Varies(member.Plot) || HasOwnPoints(one)
                ? slot => new LegendItem(
                    string.Empty,
                    points?.GetValueOrDefault(slot) switch
                    {
                        { NoFill: true } => null,
                        { Color: { } own } => own,
                        _ when one.Fill is { Kind: FillKind.None } => null,
                        _ => Varies(member.Plot) && one.Fill is null ? CycleColor(slot, categoryCount) : SeriesColor(index, one.Fill),
                    },
                    Line: null)
                {
                    Outline = points?.GetValueOrDefault(slot)?.Line ?? OutlineOf(one.Line, Varies(member.Plot) ? slot : index),
                }
                : null,
        };
    }

    /// <summary>
    /// §7: whether a bar, line or scatter plot colours its points one by one: it says so, and its series is the
    /// chart's only one — a second plot beside it brings the series' own colours back (measured).
    /// </summary>
    private bool Varies(ChartPlot plot) => plot.VaryColors == true && SeriesCount == 1;

    /// <summary>§9: whether a series is the chart's only one and a <c>c:dPt</c> gives one of its points a look, whatever it is.</summary>
    private bool HasOwnPoints(ChartSeries one) => SeriesCount == 1
        && one.Points.Any(static point => point.Fill is not null || point.Line is not null || point.Marker is not null);

    /// <summary>What each <c>c:dPt</c> of a bar series states for its own bar.</summary>
    private Dictionary<int, PointLook>? PointLooks(ChartSeries one, int index)
    {
        Dictionary<int, PointLook>? looks = null;
        foreach (DataPoint point in one.Points)
        {
            if (point.Idx is not { } at || (point.Fill is null && point.Line is null))
            {
                continue;
            }

            looks ??= [];
            looks[at] = new PointLook(
                point.Fill is null or { Kind: FillKind.None } ? null : SeriesColor(index, point.Fill),
                point.Fill is null ? null : point.Fill.Kind == FillKind.None,
                point.Line is { FillUnstated: true } ? null : point.Line);
        }

        return looks;
    }

    /// <summary>§2's no-data arm: W4001, and the colour slot and legend entry kept.</summary>
    /// <returns>Whether the series has a value cache to plot.</returns>
    private bool ReadCache(ChartSeries one, int index)
    {
        if (one.Values is { HasCache: true })
        {
            return true;
        }

        Warn(ChartWarnings.SeriesHasNoCache, [one.Name ?? PlottedData.FallbackName(index)]);
        Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, NoCacheDetail);
        return false;
    }

    /// <summary>
    /// A series' error bars and trendlines — FS-05 <c>OPEN-33</c> and <c>OPEN-34</c> — each owed an
    /// entry on the series' own family id.
    /// </summary>
    /// <remarks>
    /// No warning code: FS-05's table has no row for either, and FS-00 §15 rule 2 bans inventing one
    /// — the occurrence, at <c>approximated</c> with the row named in its detail, is the whole of
    /// what the deviation owes. A stacked plot owes nothing more: its series are not drawn either,
    /// and W4003's <c>F-CHT-stacked</c> entry already says so.
    /// </remarks>
    private void ReportSeriesDecorations(PlannedPlot member, ChartSeries one)
    {
        if (member.Stacked)
        {
            return;
        }

        foreach (string decoration in one.Decorations)
        {
            Record(
                FamilyConstruct(member),
                FeatureStatus.Approximated,
                string.Equals(decoration, "trendline", StringComparison.Ordinal)
                    ? TrendlineDetail
                    : ErrorBarsDetail);
        }
    }

    /// <summary>§7's colour for one series: its own <c>c:spPr</c> solidFill, else the accent cycle.</summary>
    /// <remarks>
    /// <para>
    /// <b>A colour the file states is drawn as FS-01 §6.7 resolves it, and what that resolution could
    /// not apply is said.</b> <see cref="FillStyle"/> carries two flags for exactly this — a transform
    /// §6.7 names without a formula (<c>a:satMod</c>) and a system colour §6.7.2
    /// substitutes — and its own remarks make the renderer that paints the colour the one that owes
    /// the entry. Both arms below take a colour out of the fill, so both read the flags.
    /// </para>
    /// <para>
    /// <b>An <c>a:noFill</c> is answered with the cycle, and the cycle is not painted as its fill.</b>
    /// The colour is the series' slot — what a bar's explicit outline with no colour of its own takes,
    /// and a line's stroke when its <c>a:ln</c> states none — while the bar and area readers mark the
    /// series <see cref="PlottedSeries.NoFill"/>, so neither its geometry nor its square sample is
    /// drawn (FS-05 <c>OPEN-37</c>(i)).
    /// </para>
    /// </remarks>
    private Rgba SeriesColor(int index, FillStyle? fill)
    {
        switch (fill)
        {
            case { Kind: FillKind.Solid, Solid: { } solid }:
                ReportColorTransforms(fill);
                return solid;

            // §7: "gradient/pattern/picture fills → solid of first stop/foreground, W4015,
            // approximated". The cycle is what answers a fill whose first stop the colour ladder
            // could not resolve either — something was asked for and something has to be drawn.
            case { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture }:
                Warn(ChartWarnings.FillApproximatedAsSolid, []);
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, SolidFillDetail);
                ReportColorTransforms(fill);
                return fill.FirstStopOrForeground ?? CycleColor(index, SeriesCount);

            default:
                return CycleColor(index, SeriesCount);
        }
    }

    /// <summary>
    /// The entry a fill colour owes when FS-01 §6.7 resolved it without a transform it carries, or
    /// by substituting a system colour.
    /// </summary>
    private void ReportColorTransforms(FillStyle fill)
    {
        if (fill.UnappliedTransforms || fill.SubstitutedSystemColor)
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, ColorTransformDetail);
        }
    }

    /// <summary>
    /// §2's category labels, formatted through FS-02 where the cache holds numbers — over every
    /// planned plot's series, because the plots of a combo share one category axis.
    /// </summary>
    private CategoryLabels ReadCategories(PlotGroup group, ChartAxis? axis) =>
        CategoryLabels.Of(
            [.. group.Members.SelectMany(static member => member.Plot.Series)],
            group.CategoryCount,
            (value, formatCode) =>
            {
                // A category's label has no colour of its format in Excel either.
                string text = FormatText(value, formatCode, out bool dropped, out _);
                RecordAxisLabel(axis, dropped, uncoloured: false);
                return text;
            });

    // ----------------------------------------------------------------- scale ---

    /// <summary>§5 steps 1–8 over the plotted data on this plot's value axis.</summary>
    /// <remarks>
    /// <para>
    /// <b>Over the series that are drawn, and only those.</b> §5 scales "plotted numeric data (union
    /// over all rendered series on the axis)", and a stacked plot's series are not rendered at this
    /// milestone — W4003's own sentence is "series not rendered". So a stacked plot contributes
    /// nothing to the union, and a chart whose only plot is stacked takes step 1's empty scale, the
    /// one §2 also gives a chart whose series carry no data. Measured before this:
    /// <c>CHT/unsupported-detect</c>'s stacked bar labelled its axis 0 … 60 from values no op on the
    /// page draws.
    /// </para>
    /// <para>
    /// A curve counts with everything it passes through, not with its points alone (measured, FS-05 §3.6): one
    /// that swings below zero between two points takes the axis below zero.
    /// </para>
    /// <para>
    /// The scale steps 1–8 produce is then held to what the frame can draw: see
    /// <see cref="DrawableTicks"/>, and FS-05 <c>OPEN-32</c>(m) for why §5 needed a bound it does
    /// not state.
    /// </para>
    /// </remarks>
    private ValueScale BuildScale(ChartAxes axes, IReadOnlyList<PlotSeries> plots, int maxDivisions) => BuildScale(
        axes.Value,
        maxDivisions,
        plots.Where(static plot => !plot.Plot.Stacked)
            .SelectMany(static plot => plot.Series)
            .SelectMany(one => one.Line is { Smooth: true, Stroke: not null }
                ? one.Values.Plotted.Concat(CurveReach(
                    Runs(one.Values, one.Values.SlotCount, smooth: true, static slot => slot, static value => value),
                    static vertex => vertex.Y))
                : one.Values.Plotted));

    /// <summary>§5 steps 1–8 over the values plotted on one value axis.</summary>
    /// <param name="axis">The axis, or <see langword="null"/> when the part declares none.</param>
    /// <param name="maxDivisions">How many divisions the axis has room for.</param>
    /// <param name="plotted">Every number the drawn series plot on it.</param>
    /// <param name="scatter">Whether it is one of a scatter's two.</param>
    private ValueScale BuildScale(ChartAxis? axis, int maxDivisions, IEnumerable<double> plotted, bool scatter = false)
    {
        (ValueScale scale, bool spanNotFinite) = ValueScaleFactory.Create(
            ValueRange.Of(plotted),
            axis?.Scaling,
            axis?.MajorUnit,
            maxDivisions,
            scatter);

        // Recorded before the coarsening below, because Record keeps the FIRST of two equally bad
        // statuses and this is the stronger claim: the file's bounds were dropped, not stepped.
        if (spanNotFinite)
        {
            Record(ChartConstruct.AxisValue, FeatureStatus.Approximated, SpanNotFiniteDetail);
        }

        ValueScale drawable = ValueScaleFactory.Coarsen(scale, DrawableTicks);
        if (drawable.Unit != scale.Unit)
        {
            Record(ChartConstruct.AxisValue, FeatureStatus.Approximated, MajorUnitCoarsenedDetail);
        }

        return drawable;
    }

    /// <summary>
    /// The most major ticks this frame can draw apart — one per point of its longer side.
    /// </summary>
    /// <remarks>
    /// Two ticks closer together than a point are one tick, so a count above this is geometry no
    /// page can show and an allocation no markup paid for: <c>c:majorUnit val="1e-9"</c> over a span
    /// of 100 is 10<sup>11</sup> labels to format, measure and emit, out of one attribute. The frame
    /// is the bound rather than the plot rectangle because the scale is settled before §4 step 4's
    /// bands are — step 4 needs the formatted labels — and the plot is never larger than the frame.
    /// </remarks>
    private int DrawableTicks =>
        Math.Max(2, (int)Math.Ceiling(Math.Max(_frame.W, _frame.H)) + 1);

    /// <summary>
    /// §5's axis number-format paragraph: one label per major tick, through FS-02's engine.
    /// </summary>
    /// <param name="code">The format code, or <see langword="null"/> for General.</param>
    /// <param name="scale">The axis's scale.</param>
    /// <param name="axis">The axis, whose <c>c:dispUnits</c> the values are divided by.</param>
    private string[] ValueLabels(string? code, ValueScale scale, ChartAxis? axis)
    {
        // One label per tick the axis HAS. That is not the frame's capacity and may not be replaced
        // by it: Tick(i) past the last tick is axisMin + i·u beyond axisMax, which for a scale at
        // the top of the double range is an infinity FS-02 rejects by contract — a crash reached by
        // taking the smaller of the two counts rather than avoided by it. The count is bounded
        // because BuildScale's scale has a finite span (ValueScaleFactory.Create) and a unit
        // coarsened until its ticks fit the frame (Coarsen); that pair is the invariant every tick
        // loop in this plan — these labels, the gridlines, the marks — is bounded by.
        double divisor = LabelDivisor(scale, axis);
        string[] labels = new string[scale.TickCount];
        for (int index = 0; index < labels.Length; index++)
        {
            labels[index] = FormatText(scale.Tick(index) / divisor, code, out bool dropped, out bool coloured);
            RecordAxisLabel(axis, dropped, coloured);
        }

        return labels;
    }

    /// <summary>
    /// §5: the same labels as they are drawn. The General format has room for nine digits before the point on a
    /// chart's axis and not for the eleven of a cell: a billion is <c>1E+09</c> (measured).
    /// </summary>
    /// <param name="labels"><see cref="ValueLabels"/>', which a level axis still keeps its room for.</param>
    /// <param name="code">The format code, or <see langword="null"/> for General.</param>
    /// <param name="scale">The axis's scale.</param>
    /// <param name="axis">The axis.</param>
    private string[] Shown(string[] labels, string? code, ValueScale scale, ChartAxis? axis)
    {
        if (code is { Length: > 0 } && !string.Equals(code, BuiltInFormatCodes.General, StringComparison.OrdinalIgnoreCase))
        {
            return labels;
        }

        double divisor = LabelDivisor(scale, axis);
        return
        [
            .. labels.Select((label, index) => scale.Tick(index) / divisor is var value && Math.Abs(value) >= ChartDefaults.GeneralAxisLimit
                ? value.ToString("0.#########E+00", System.Globalization.CultureInfo.InvariantCulture)
                    .Replace(".", _context.Culture.DecimalSep, StringComparison.Ordinal)
                : label),
        ];
    }

    /// <summary>What <c>c:dispUnits</c> divides an axis's labels by, when that leaves numbers.</summary>
    private static double LabelDivisor(ValueScale scale, ChartAxis? axis) => axis?.DisplayUnits?.Divisor is { } unit
        && double.IsFinite(scale.Min / unit) && double.IsFinite(scale.Max / unit) ? unit : 1.0;

    /// <summary>
    /// §5: <c>@sourceLinked=1</c> or no <c>c:numFmt</c> at all → the first cached point's
    /// <c>formatCode</c>, else General; an explicit <c>@formatCode</c> is used directly.
    /// </summary>
    private string? AxisFormatCode(ChartAxis? axis) => AxisFormatCode(
        axis,
        _chart.PlotArea.Plots.SelectMany(static plot => plot.Series).Select(static series => series.Values));

    /// <summary>§5's rule over the caches whose values the axis carries, in document order.</summary>
    /// <remarks>
    /// "The first cached point that has one": a point's own <c>@formatCode</c> is asked before the
    /// cache's <c>c:formatCode</c>, which is what a point that states none inherits.
    /// </remarks>
    private static string? AxisFormatCode(ChartAxis? axis, IEnumerable<DataRef?> caches)
    {
        if (axis?.NumberFormat is { SourceLinked: false, FormatCode: { Length: > 0 } stated })
        {
            return stated;
        }

        foreach (DataRef? cache in caches)
        {
            if (cache is not { HasCache: true } values)
            {
                continue;
            }

            foreach (CachePoint point in values.Points)
            {
                if ((point.FormatCode ?? values.FormatCode) is { Length: > 0 } code)
                {
                    return code;
                }
            }

            if (values.FormatCode is { Length: > 0 } cacheCode)
            {
                return cacheCode;
            }
        }

        return null;
    }

    /// <summary>
    /// What an axis label lost of its number format, reported <c>approximated</c> on
    /// <c>F-CHT-axis-numfmt</c>: the fill and the skip, for which an axis has no cell and no column, and
    /// the section's colour, which Excel prints on a value axis. An axis without labels lost nothing.
    /// FS-05 <c>OPEN-32</c> carries the question.
    /// </summary>
    private void RecordAxisLabel(ChartAxis? axis, bool dropped, bool uncoloured)
    {
        if (!LabelsShown(axis))
        {
            return;
        }

        if (dropped)
        {
            Record(ChartConstruct.AxisNumberFormat, FeatureStatus.Approximated, AxisFormatDetail);
        }

        if (uncoloured)
        {
            Record(ChartConstruct.AxisNumberFormat, FeatureStatus.Approximated, AxisColourDetail);
        }
    }

    /// <summary>
    /// One number as a chart's label: FS-02's engine, the literal text segments only. What is left out
    /// is the caller's to report, who knows whose label it is.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="formatCode">The format code, or <see langword="null"/> for General.</param>
    /// <param name="dropped">Whether the format asked for a <c>*</c> fill or a <c>_</c> skip.</param>
    /// <param name="coloured">Whether the number's section has a colour (FS-02 §14).</param>
    /// <returns>The label.</returns>
    private string FormatText(double value, string? formatCode, out bool dropped, out bool coloured)
    {
        CompiledFormat compiled = _context.NumberFormats.Compile(
            formatCode ?? BuiltInFormatCodes.General,
            _context.Culture,
            _context.Date1904,
            _context.Palette);

        FormatResult result = _context.NumberFormats.Format(NumberFormats.CellValue.ForNumber(value), compiled);

        var text = new System.Text.StringBuilder();
        dropped = false;
        foreach (OutSegment segment in result.Segments)
        {
            switch (segment)
            {
                case OutText literal:
                    text.Append(literal.Text);
                    break;
                default:
                    dropped = true;
                    break;
            }
        }

        coloured = result.ColorOverride is not null;
        return text.ToString();
    }

    /// <summary>The detail of a label without its format's fill or skip.</summary>
    private const string AxisFormatDetail =
        "This axis's number format asks for a cell-width fill or an alignment skip, and neither is "
        + "drawn on an axis label (FS-05 §5, OPEN-32): the label carries the format's literal text.";

    /// <summary>The detail of a value axis's label without its section's colour.</summary>
    private const string AxisColourDetail =
        "This value axis's number format gives some of its labels a colour, as [Red] does, and Excel "
        + "prints them in it; here they have the axis's own text colour (FS-05 §5, OPEN-32).";

    // --------------------------------------------------------------- §4 step 1 ---

    /// <summary>§4 step 1: the chart-area fill and border, and the inner rect they leave.</summary>
    private IrRect PaintFrameAndInner()
    {
        // "default theme bg1" — FS-01 §6.7.2's lt1 slot, or what the chart's style says. An explicit c:spPr
        // on the chart space overrides either way.
        Rgba? fill = _chart.AreaFill is { } stated ? AreaFill(stated) : _style.AreaFill;

        bool rounded = _chart.RoundedCorners;
        IReadOnlyList<IrPathSeg> outline = rounded ? RoundedRectangle(_frame) : Rectangle(_frame);
        if (fill is { } background)
        {
            _ops.Add(rounded
                ? new IrFillPathOp(outline, background.Value, IrFillRule.Nonzero)
                : new IrFillRectOp(_frame, background.Value));
        }

        // §4 step 1's border. One closed strokePath rather than four line ops: a rectangle's corners
        // then join rather than overlap, which is what keeps a 0.75 pt frame one pixel wide at every
        // corner in the PNG raster. The choice is the fixture READMEs' and the goldens pin it.
        if (_chart.AreaLine is { NoLine: false } || (_chart.AreaLine is null && _style.HasBorder))
        {
            double width = Width(_chart.AreaLine?.WidthPt, LineWidthPt);
            Rgba color = LineColorOf(_chart.AreaLine, BorderColor, ChartConstruct.SeriesColors);
            _ops.Add(new IrStrokePathOp(outline, color.Value, width, DashOf(_chart.AreaLine?.Dash, width)));
        }

        if (_chart.HasStylePart)
        {
            // W4018 is an info sentence about the whole chart and §12's table gives it no id, so it
            // is a warning and no occurrence — the one code here that records nothing.
            Warn(ChartWarnings.ChartStylePartIgnored, []);
        }

        return Deflate(_frame, ChartDefaults.InnerInsetPt);
    }

    /// <summary>§4 step 1's chart area with its corners rounded, as Excel's own four arcs draw it.</summary>
    private static List<IrPathSeg> RoundedRectangle(IrRect rect)
    {
        double r = Math.Min(ChartDefaults.CornerRadiusPt, Math.Min(rect.W, rect.H) / 2.0);
        double k = r * (1.0 - ChartDefaults.MarkerCircleKappa);
        double right = rect.X + rect.W;
        double bottom = rect.Y + rect.H;
        return
        [
            new('M', [rect.X, rect.Y + r]),
            new('C', [rect.X, rect.Y + k, rect.X + k, rect.Y, rect.X + r, rect.Y]),
            new('L', [right - r, rect.Y]),
            new('C', [right - k, rect.Y, right, rect.Y + k, right, rect.Y + r]),
            new('L', [right, bottom - r]),
            new('C', [right, bottom - k, right - k, bottom, right - r, bottom]),
            new('L', [rect.X + r, bottom]),
            new('C', [rect.X + k, bottom, rect.X, bottom - k, rect.X, bottom - r]),
            new('Z', []),
        ];
    }

    // --------------------------------------------------------------- §4 step 2 ---

    private string? _titleText;
    private IReadOnlyList<TextSegment> _titleSegments = [];
    private IReadOnlyList<(int Start, int End)> _titleLines = [];
    private List<TextSegment> _titleLineLeads = [];

    /// <summary>The title's lines' height, or 0 when the chart draws none.</summary>
    private double _titleHeightPt;

    /// <summary>§4 step 2: the title's text, its band, and what the band leaves.</summary>
    /// <remarks>
    /// <para>
    /// <b>Each run keeps its own properties.</b> §7 makes the text defaults "overridable by
    /// <c>c:txPr</c>/<c>c:title/c:tx/c:rich</c> run properties", so a run's <c>a:rPr</c> is applied
    /// over the title's — its size, weight, slant, face and colour each where the run states it and
    /// the title's where it does not (FS-05 <c>OPEN-36</c>(c) records the attribute-by-attribute
    /// reading).
    /// </para>
    /// <para>
    /// <b>A line is as tall as its tallest run.</b> §4 step 2's band is the title's lines and 20.1 pt
    /// and §4 step 4 defines a font line height as 1.2 × size; a line carrying two sizes takes the
    /// larger, and every run on it sits on that run's baseline (OPEN-36(b)). A title of one run —
    /// every title before this change — is one segment, wraps and measures exactly as it did, and
    /// draws on the page where it did.
    /// </para>
    /// </remarks>
    private IrRect ReserveTitle(IrRect inner)
    {
        _titleText = TitleText();
        if (_titleText is null)
        {
            return inner;
        }

        Record(ChartConstruct.Title, FeatureStatus.Rendered);
        ReportTurn(_chart.Title, drawnDeg: 0.0);
        TextProps? props = OverChart(_chart.Title?.TxPr);
        _titleSegments = TitleSegments(_titleText, props);
        _titleLines = _text.WrapSegments(_titleSegments, inner.W);

        var leads = new List<TextSegment>(_titleLines.Count);
        foreach ((int start, int end) in _titleLines)
        {
            TextSegment lead = Tallest(_titleSegments, start, end);
            leads.Add(lead);
            _titleHeightPt += _text.LineHeight(lead.Font, lead.SizePt);
        }

        _titleLineLeads = leads;

        // A title laid over the plot keeps nothing free for itself.
        double band = _chart.Title is { Overlay: true }
            ? 0.0
            : _titleHeightPt + ChartDefaults.TitleBandPadPt - ChartDefaults.InnerInsetPt;
        return new IrRect(inner.X, inner.Y + band, inner.W, Math.Max(0.0, inner.H - band));
    }

    /// <summary>
    /// The title's runs with §7's defaults and each run's own <c>a:rPr</c> applied — or the whole
    /// text as one segment, for §4 step 2's automatic title and for runs that state nothing.
    /// </summary>
    private List<TextSegment> TitleSegments(string text, TextProps? props)
    {
        if (_chart.Title?.Runs is not { Count: > 0 } runs)
        {
            ReportDecorated(props, ChartConstruct.Title);
            return
            [
                new TextSegment(
                    text,
                    _text.Key(props, bold: true),
                    ChartText.Size(props, StyledTitleSizePt),
                    _text.Color(props)),
            ];
        }

        return
        [
            .. runs.Where(static run => run.Text.Length > 0)
                .Select(run => TitleRunLook(run, props, StyledTitleSizePt)),
        ];
    }

    /// <summary>
    /// §7: a chart title's size when nothing states one — 18 pt in a part Excel wrote, and every other
    /// text's 10 pt in any other writer's.
    /// </summary>
    private double StyledTitleSizePt => WrittenByExcel ? ChartDefaults.TitleSizePt : ChartDefaults.TextSizePt;

    /// <summary>One title run in the look §7 gives it, for a chart's title and an axis's alike.</summary>
    /// <param name="run">The run.</param>
    /// <param name="props">What the title's <c>c:txPr</c>, or the chart's, states.</param>
    /// <param name="defaultSizePt">The size when nothing states one: 18 pt for a chart title, 10 for an axis's.</param>
    /// <remarks>
    /// Measured (FS-05 §4.9): a run whose paragraph has no <c>a:defRPr</c> is outside the chart's own look —
    /// whatever it leaves unstated is DrawingML's default, 18 pt regular Arial — while an empty
    /// <c>a:defRPr</c> is enough to bring the chart's bold title in the theme's face.
    /// </remarks>
    private TextSegment TitleRunLook(ChartTextRun run, TextProps? props, double defaultSizePt)
    {
        TextProps? own = run.Props;
        bool styled = run.HasParagraphDefaults;
        props = styled ? props : null;
        ReportDecorated(own?.Decorated is null ? props : own, ChartConstruct.Title);
        return new TextSegment(
            run.Text,
            new FontKey(
                _text.FamilyOf(own?.Family) ?? (styled ? _text.Key(props).Family : ChartDefaults.UnstyledRunFamily),
                own?.Bold ?? props?.Bold ?? styled,
                own?.Italic ?? props?.Italic ?? false),
            own?.SizePt is { } stated && double.IsFinite(stated) && stated > 0.0
                ? stated
                : ChartText.Size(props, styled ? defaultSizePt : ChartDefaults.TitleSizePt),
            own?.Color ?? _text.Color(props));
    }

    /// <summary>The largest-size run a title line carries — the one its height and baseline are taken from.</summary>
    private static TextSegment Tallest(IReadOnlyList<TextSegment> segments, int start, int end)
    {
        TextSegment? tallest = null;
        int offset = 0;
        foreach (TextSegment segment in segments)
        {
            bool on = Math.Min(end, offset + segment.Text.Length) > Math.Max(start, offset);
            if (on && (tallest is null || segment.SizePt > tallest.Value.SizePt))
            {
                tallest = segment;
            }

            offset += segment.Text.Length;
        }

        return tallest ?? segments[0];
    }

    /// <summary>
    /// §4 step 2's title rule: the file's own title, or the auto-title a single named series gives.
    /// </summary>
    private string? TitleText()
    {
        if (_chart.Title?.Runs is { Count: > 0 } runs)
        {
            var text = new System.Text.StringBuilder();
            foreach (ChartTextRun run in runs)
            {
                text.Append(run.Text);
            }

            return text.Length > 0 ? text.ToString() : null;
        }

        if (_chart.AutoTitleDeleted && _chart.Title is null)
        {
            return null;
        }

        // "autoTitleDeleted=0 and exactly one series with a name (title = that name)" — counted over
        // the whole plot area, because the rule is about the chart having one thing to be named
        // after and a combo's second plot is another series.
        string? only = null;
        int named = 0;
        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            foreach (ChartSeries series in plot.Series)
            {
                if (series.Name is { Length: > 0 } name)
                {
                    named++;
                    only = name;
                }
            }
        }

        // A c:title that states no text is a title all the same: the one series' name, or Excel's own
        // words where there is no one series to name the chart after.
        return named == 1 ? only : _chart.Title is not null ? ChartDefaults.UntitledChart : null;
    }

    /// <summary>§4 step 7's title, painted after the axes and before the legend.</summary>
    private void PaintTitle(IrRect inner)
    {
        if (_titleText is null)
        {
            return;
        }

        // The lines are centred on each other: over the chart, or in the box the file puts the title at.
        IReadOnlyList<StyledRun>[] lines =
            [.. _titleLines.Select(line => ChartText.Slice(_titleSegments, line.Start, line.End))];
        double width = lines.Select(_text.MeasureRuns).Max();
        var place = new IrRect(inner.X + ((inner.W - width) / 2.0), _frame.Y + ChartDefaults.TitleTopPadPt, width, _titleHeightPt);
        if (_chart.Title is { } own)
        {
            place = PaintTitleBox(own, place, ChartDefaults.TitleBoxPadPt, ChartDefaults.TitleBoxRisePt);
        }

        double top = place.Y;
        double middle = place.X + (width / 2.0);
        for (int index = 0; index < lines.Length; index++)
        {
            TextSegment lead = _titleLineLeads[index];
            double x = middle - (_text.MeasureRuns(lines[index]) / 2.0);
            _ops.AddRange(_text.DrawRuns(lines[index], x, _text.BaselineFromTop(lead.Font, lead.SizePt, top)));
            top += _text.LineHeight(lead.Font, lead.SizePt);
        }
    }

    // --------------------------------------------------------- report plumbing ---

    /// <summary>§7: the entry a text owes that asks for more than is drawn of it.</summary>
    private void ReportDecorated(TextProps? props, ChartConstruct construct)
    {
        if (props is { Decorated: true })
        {
            Record(construct, FeatureStatus.Approximated, TextDecorationDetail);
        }
    }

    /// <summary>§10: the entry a title owes whose stated turn is not the one it is drawn at.</summary>
    /// <param name="title">The title.</param>
    /// <param name="drawnDeg">The turn it is drawn at.</param>
    private void ReportTurn(ChartTitle? title, double drawnDeg)
    {
        if (title?.TurnDeg is { } stated && !stated.Equals(drawnDeg))
        {
            Warn(ChartWarnings.RotatedTextApproximated, []);
            Record(ChartConstruct.Title, FeatureStatus.Approximated, TitleTurnDetail);
        }
    }

    /// <summary>§4 step 8's data-label arm: nothing is drawn and the file asked for something.</summary>
    private void ReportDataLabels(IEnumerable<ChartPlot> plots)
    {
        foreach (ChartPlot plot in plots)
        {
            if (LabelsRequested(plot.Labels)
                || plot.Series.Any(static series => LabelsRequested(series.Labels)))
            {
                RecordDataLabels();
                return;
            }
        }
    }

    private void RecordDataLabels()
    {
        Warn(ChartWarnings.DataLabelsNotRendered, []);
        Record(ChartConstruct.DataLabels, FeatureStatus.Approximated, DataLabelsDetail);
    }

    /// <summary>
    /// Records one construct at one status, keeping the <em>worst</em> status decided for it.
    /// </summary>
    /// <remarks>
    /// A construct can be reached twice — an axis number format on both axes, a series colour once
    /// for the cycle and again for a gradient — and <c>ReportBuilder.Add</c> aggregates by
    /// <c>(id, status)</c>, so recording both would put one chart's one construct in two
    /// <c>features[]</c> entries. The rank below is FS-01 §7's own order of badness, so the entry a
    /// reader sees is the strongest claim the renderer made about that construct — and two different
    /// reasons for one status are both in it, one after the other.
    /// </remarks>
    private void Record(ChartConstruct construct, FeatureStatus status, string? detail = null)
    {
        if (!_occurrences.TryGetValue(construct, out Occurrence existing) || Rank(existing.Status) < Rank(status))
        {
            _occurrences[construct] = new Occurrence(status, detail);
        }
        else if (Rank(existing.Status) == Rank(status)
            && detail is not null
            && existing.Detail?.Contains(detail, StringComparison.Ordinal) != true)
        {
            _occurrences[construct] = new Occurrence(status, existing.Detail is null ? detail : existing.Detail + " " + detail);
        }
    }

    private static int Rank(FeatureStatus status) => status switch
    {
        FeatureStatus.Rendered => 0,
        FeatureStatus.Skipped => 1,
        FeatureStatus.Approximated => 2,
        _ => 3,
    };

    /// <summary>Writes every recorded construct once, in §12's table order.</summary>
    private void Flush()
    {
        foreach (ChartConstruct construct in Enum.GetValues<ChartConstruct>())
        {
            if (_occurrences.TryGetValue(construct, out Occurrence occurrence))
            {
                ChartParts.Add(_context.Report, _location, construct, occurrence.Status, occurrence.Detail);
            }
        }
    }

    /// <summary>One code from FS-05's table, at the severity that table gives it.</summary>
    private void Warn(string code, IReadOnlyList<object?> args) =>
        _context.Report.Warn(code, ChartWarnings.Severity(code), args, _location);

    /// <summary>A rectangle inset by the same amount on all sides, never to a negative extent.</summary>
    private static IrRect Deflate(IrRect rect, double inset) => new(
        rect.X + inset,
        rect.Y + inset,
        Math.Max(0.0, rect.W - (2.0 * inset)),
        Math.Max(0.0, rect.H - (2.0 * inset)));

    private readonly record struct Occurrence(FeatureStatus Status, string? Detail);
}

/// <summary>Which of §3's families draws a planned plot.</summary>
internal enum PlotFamily
{
    /// <summary>§3.1 — <c>c:barChart</c>, clustered.</summary>
    Bar,

    /// <summary>§3.2 — <c>c:lineChart</c>, standard grouping.</summary>
    Line,

    /// <summary>§3.4 — <c>c:areaChart</c>, standard grouping.</summary>
    Area,

    /// <summary>§3.5 — <c>c:scatterChart</c>, on two value axes.</summary>
    Scatter,
}

/// <summary>One chart-type child §1 plans, as its family needs it.</summary>
/// <param name="Plot">The model element.</param>
/// <param name="Family">Which §3 family draws it.</param>
/// <param name="Stacked">§3.1's, §3.2's and §3.4's stacked arm — the frame draws and the series do not (W4003).</param>
internal sealed record PlannedPlot(ChartPlot Plot, PlotFamily Family, bool Stacked);

/// <summary>The plots §1 draws on one axis pair, and what they share.</summary>
/// <param name="Members">Every planned plot, in document order.</param>
/// <param name="Transposed"><c>barDir=bar</c>: §3.1's identical maths on the transposed axes.</param>
/// <param name="CategoryCount">§2's <c>n</c> over every member's series — the slots they share.</param>
internal sealed record PlotGroup(IReadOnlyList<PlannedPlot> Members, bool Transposed, int CategoryCount)
{
    /// <summary>The first planned plot, whose <c>c:axId</c> pair is the group's (§1).</summary>
    internal PlannedPlot Primary => Members[0];
}

/// <summary>One planned plot and the series §2 read out of it, in document order.</summary>
/// <param name="Plot">The plot.</param>
/// <param name="Series">Its series.</param>
internal sealed record PlotSeries(PlannedPlot Plot, IReadOnlyList<PlottedSeries> Series);

/// <summary>The axis pair §1 binds a plot to.</summary>
/// <param name="Value">The value axis, or <see langword="null"/> when the part declares none.</param>
/// <param name="Category">The category (or date) axis, or <see langword="null"/>.</param>
internal sealed record ChartAxes(ChartAxis? Value, ChartAxis? Category);
