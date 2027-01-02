using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.1–§10 for one chart frame: the frame-to-plot pipeline, with the bar families, the line family,
/// the area family, the pie and the XY scatter as the geometry it draws.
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
/// or <c>c:areaChart</c> child — §3.1's, §3.2's and §3.4's families, alone or side by side on one pair of
/// axes or two (§5.1) — or a <c>c:scatterChart</c> child (§3.5), alone or beside them; and otherwise a part
/// with at least one <c>c:pieChart</c> child (§3.3). Everything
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
/// Split across eleven files: this one is §4's frame, title and reporting; <c>ChartPlanGroups.cs</c> is §1's plot
/// selection and §5.1's two pairs of axes, with what is painted in which order; <c>ChartPlanLegend.cs</c> is §9's
/// legend and <c>ChartPlanAxes.cs</c> §5's axes with the bands they take; <c>ChartPlanLabels.cs</c> is §4.8's labels;
/// <c>ChartPlanGeometry.cs</c> is the plot's own fill and gridlines and §3.1's bars; <c>ChartPlanLines.cs</c>
/// is §3.2's polylines and §8's markers; <c>ChartPlanAreas.cs</c> is §3.4's area polygons;
/// <c>ChartPlanPie.cs</c> is §3.3's pie, which takes §4 steps 1–3 and 7–8 and skips the axis steps;
/// <c>ChartPlanScatter.cs</c> is §3.5's scatter, on two value axes the others' axis code draws; and
/// <c>ChartPlanFills.cs</c> is §7.1's gradients, patterns and pictures, wherever they are.
/// One class rather than eleven because every step reads the rectangle the step before it left, and a
/// seam between them would be a rectangle handed over rather than a pipeline.
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail every occurrence a family this milestone does not draw carries.</summary>
    internal const string FamilyNotDrawnDetail =
        "This chart type is not drawn yet; the chart's frame, axes and legend are drawn and the plot is missing.";

    /// <summary>The detail a plot's drop lines, high-low lines or up/down bars carry, and series lines between bars that do not stack.</summary>
    private const string PlotDecorationsDetail =
        "The plot carries drop lines, high-low lines, up/down bars or series lines that Excel writes on no plot of "
        + "its family: series lines stand between stacked bars, and the others between the series of a line or a "
        + "stock plot, an area's drop lines excepted. They are not drawn; everything else in the plot is.";

    /// <summary>The detail a series' error bars carry — FS-05 OPEN-33.</summary>
    private const string ErrorBarsDetail =
        "The series carries error bars (c:errBars), which are not drawn; the series itself is.";

    /// <summary>The detail a series' trendline carries — FS-05 OPEN-34.</summary>
    private const string TrendlineDetail =
        "The series carries a trendline (c:trendline), which is not drawn; the series itself is.";

    /// <summary>The detail a fill colour carrying a transform FS-01 §6.7 does not apply carries.</summary>
    private const string ColorTransformDetail =
        "A fill or a line of this chart carries a colour transform that is not reproduced (a:satMod, say), or a "
        + "system colour that is replaced by a fixed one; it is drawn in the colour without the transform.";

    /// <summary>The detail §4.5's manual-layout arm carries.</summary>
    private const string ManualLayoutDetail =
        "The plot area's c:manualLayout states no width or no height, so it gives no rectangle; the automatic "
        + "layout is used.";

    /// <summary>The detail a theme with no accents carries — FS-05 OPEN-32.</summary>
    private const string NoAccentsDetail =
        "This workbook's theme declares no accent colours to take the series' colours from; the series are drawn "
        + "in grey.";

    /// <summary>The detail a style of gradients and shadows carries.</summary>
    private const string StyleSimplifiedDetail =
        "This chart's c:style is one whose bars, slices and lines have gradients and shadows; they are drawn "
        + "flat, in the colours the gradients are made from.";

    /// <summary>The detail a line that states more than a colour, a width and a dash carries.</summary>
    private const string LineSimplifiedDetail =
        "A line of this chart is a double one, is coloured by a gradient or a pattern, or ends in an arrow; it "
        + "is drawn as one line of one colour without the arrow.";

    /// <summary>The detail a text that states more than a face, a size, a weight and a colour carries.</summary>
    private const string TextDecorationDetail =
        "Text of this chart is underlined, struck through, in capitals, raised, spaced out, outlined or filled "
        + "with more than one colour; it is drawn without that.";

    /// <summary>The detail a title turned otherwise than it is drawn carries.</summary>
    private const string TitleTurnDetail =
        "This title states a turn that is not drawn: a title over the chart or under it is level, and one beside "
        + "an axis reads upwards.";

    /// <summary>The detail a stated shadow, glow or bevel carries.</summary>
    private const string EffectsDetail =
        "A shape of this chart states an effect — a shadow, a glow or a bevel — which is not drawn.";

    /// <summary>The detail a data table carries.</summary>
    private const string DataTableDetail =
        "This chart has a data table under its plot (c:dTable), which is not drawn; the axis labels are in its "
        + "place.";

    /// <summary>The detail shapes drawn inside the chart carry.</summary>
    private const string UserShapesDetail =
        "This chart has shapes of its own drawn over it (c:userShapes), which are not drawn.";

    /// <summary>The detail categories with several levels of names carry, on an axis and in a legend.</summary>
    internal const string OuterLevelsDetail =
        "The categories of this chart have names in several levels, and only the innermost of them are drawn.";

    /// <summary>The detail §9's overflow arm carries.</summary>
    private const string LegendClippedDetail =
        "The legend has more entries than the chart has room for, and the ones past it are not drawn.";

    /// <summary>The detail §9's wrapping arm carries — a name folded, not an entry dropped.</summary>
    private const string LegendWrappedDetail =
        "A legend entry is wider than a legend at the side holds, so it is wrapped onto further lines. Every "
        + "entry is drawn whole; a line may break a word away from where Excel breaks it.";

    /// <summary>The detail §5's dense-category arm carries — FS-05 OPEN-32(p).</summary>
    private const string DenseCategoryAxisDetail =
        "This axis has more categories than it has points of length, so the tick marks and gridlines it asks for "
        + "are drawn at every n-th category rather than at every one: two lines closer than a point are one line. "
        + "The category labels are thinned in any case.";

    /// <summary>The detail §10's upright-stack arm carries.</summary>
    private const string RotatedTextDetail =
        "Turned chart text is drawn as outlines, and this text is not: its face has no outlines to turn, or it "
        + "labels a vertical axis, whose labels are drawn level. A title is then an upright stack of glyphs and a "
        + "label is horizontal.";

    /// <summary>The detail §5 step 8's logarithmic arm carries.</summary>
    private const string LogarithmicDetail =
        "A logarithmic value axis is not supported; a linear scale over the same bounds is used, so every "
        + "plotted position is wrong.";

    /// <summary>The detail a construct on an axis outside the drawn pairs carries.</summary>
    private const string UnboundAxisDetail =
        "This construct belongs to an axis no drawn chart-type element names in its c:axId pair, so it is part "
        + "of a group of axes that is not drawn.";

    /// <summary>The detail every construct a frame with no room for a plot carries.</summary>
    private const string NoPlotRoomDetail =
        "The title, the legend and the axis labels leave this frame no room for the plot, so the series, the "
        + "axes and the gridlines are not drawn. The chart area, its border and its title are.";

    /// <summary>The detail §5's coarsened-unit arm carries — FS-05 OPEN-32(m).</summary>
    private const string MajorUnitCoarsenedDetail =
        "The c:min, c:max and c:majorUnit of this axis ask for more major ticks than this frame can draw apart: "
        + "two ticks closer than a point are one tick. A larger unit (1, 2 or 5 times a power of ten) is used, so "
        + "the gridlines and labels are coarser than the file asked for.";

    /// <summary>The detail §5's non-finite-span arm carries — FS-05 OPEN-32(q).</summary>
    private const string SpanNotFiniteDetail =
        "The lowest and the highest value of this axis lie so far apart that their difference is not a finite "
        + "number. The axis is drawn from 0 to 1 in their place, and every plotted value is held inside it.";

    /// <summary>The detail §2's clamped-count arm carries — FS-05 OPEN-32(n).</summary>
    private const string CategoryCountClampedDetail =
        "A series declares more points than a range of a worksheet can hold (more than a column has rows), so "
        + "the categories past that are not laid out.";

    /// <summary>The detail a patterned series carries in black and white (§7.2).</summary>
    private const string BlackPatternDetail =
        "On a sheet in black and white Excel fills the third and every later series that states no fill, and the boxes of "
        + "its data labels, with a pattern of black dots; it is drawn in the grey those dots come to.";

    /// <summary>The detail a chart with a colour set of its own carries in black and white (§7.2).</summary>
    private const string ColorSetDetail =
        "The chart has a style, and a series or a slice states a fill other than the colour the theme gives it. On a sheet "
        + "in black and white Excel fills it with a pattern when that fill comes from the style's own set, which is not "
        + "read; it is drawn in grey.";

    /// <summary>The detail §2's no-cache arm carries.</summary>
    private const string NoCacheDetail =
        "A series carries no cached values, so nothing could be plotted for it; it keeps its legend entry and "
        + "its colour slot.";

    private readonly ChartSpace _chart;
    private readonly IrRect _frame;
    private readonly ChartRenderContext _context;
    private readonly ReportLocation _location;
    private readonly ChartText _text;
    private readonly ChartStyleLook _style;
    private readonly bool _isBlackAndWhite;
    private readonly Dictionary<ChartConstruct, Occurrence> _occurrences = [];
    private readonly List<IrOp> _ops = [];

    /// <summary>How wide the line round the chart is, half of which lies inside the frame.</summary>
    private double _borderPt;

    internal ChartPlanBuilder(
        ChartSpace chart,
        IrRect frame,
        ChartRenderContext context,
        ReportLocation location)
    {
        _chart = ChartUnstated.Complete(chart);
        _isBlackAndWhite = context.InBlackAndWhite;
        _frame = frame;
        _location = location;

        // A workbook that was read has a theme (FS-01 §6.7.3). A caller that passes none gets the same.
        ResolvedTheme theme = context.Theme ?? ChartDefaults.ExcelTheme;
        _context = context with { Theme = theme };
        if (_isBlackAndWhite)
        {
            _chart = ChartBlackAndWhite.Unstyled(_chart, theme);
        }

        _style = new ChartStyleLook(_chart, theme, _isBlackAndWhite);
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
        // every other child that they had before the pie landed (FS-05 OPEN-38(h)). A radar that stands first is the
        // chart, whatever comes after it, and one that does not is left out beside the others (measured, §3.8).
        if (_chart.PlotArea.Plots.FirstOrDefault(static plot => plot.Element is RadarElement || IsPie(plot) || FamilyOf(plot) is not null) is { Element: RadarElement })
        {
            return BuildRadar();
        }

        PlotSelection? selection = SelectPlots();
        if (selection is null)
        {
            return _chart.PlotArea.Plots.FirstOrDefault(IsPie) is { } first ? BuildPie(first) : null;
        }

        // Every construct the model carries, at the status this renderer will have decided by the
        // time the plan is returned. Recorded as the pipeline runs and flushed once at the end,
        // because ReportBuilder.Add aggregates by (id, status) and a construct recorded twice at two
        // statuses would be two entries for one chart.
        ReportLook();
        if (selection.First.Members.All(static member => member.Family == PlotFamily.Scatter))
        {
            BuildScatter(selection);
            return Finished();
        }

        List<AxisGroup> groups = ReadGroups(selection, out CategoryLabels categories, out DateAxis? dates);

        // §4 steps 1–3 first: how many labels the value axis has room for depends on what the title and
        // the legend leave.
        IrRect inner = PaintFrameAndInner(selection.First.Transposed);
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(inner, SeriesItems(groups, categories, inner));
        if (groups.Any(static group => group.All.Any()))
        {
            PaintPlot(groups, categories, dates, legend?.Remaining ?? inner);
        }

        // A chart with no series at all has no plot and no axes in Excel either (measured).
        PaintTitle(inner);
        PaintLegend(legend);
        PaintButtons();
        return Finished();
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

        // In black and white such a series is patterned whatever the look.
        if (_style.IsSimplified
            && !_isBlackAndWhite
            && _chart.PlotArea.Plots.Any(static plot => plot.Series.Any(one => IsOfStyle(plot, one))))
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, StyleSimplifiedDetail);
        }

        if (_isBlackAndWhite
            && ChartBlackAndWhite.IsStyled(_chart)
            && _chart.PlotArea.Plots.Any(static plot => plot.Series.Any(static one =>
                IsPainted(one.Fill) || one.Points.Any(static point => IsPainted(point.Fill)))))
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, ColorSetDetail);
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

        static bool IsPainted(FillStyle? fill) => fill is { Kind: not FillKind.None };
    }

    /// <summary>
    /// Whether a series takes something from the chart's style beside its colour. A fill of its own ends the style's
    /// gradient alone: shadow and bevel go only where the shape says which effects it has, and a marker is a shape of its
    /// own (measured, FS-05 §7).
    /// </summary>
    private static bool IsOfStyle(ChartPlot plot, ChartSeries one) =>
        (one.Fill is null && one.Line is null)
        || !one.StatesEffectList
        || ((FamilyOf(plot) is PlotFamily.Line or PlotFamily.Scatter || plot.Element is RadarElement)
            && one.Marker is not ({ Symbol: "none" } or { StatesEffectList: true }));

    /// <summary>What a place that names the categories owes where they have more levels than the one drawn (§2).</summary>
    private void ReportLevels(CategoryLabels categories, ChartConstruct place)
    {
        if (categories.HasOuterLevels)
        {
            Record(place, FeatureStatus.Approximated, OuterLevelsDetail);
        }
    }

    /// <summary>
    /// §5 step 7's ceiling for one value axis: ten divisions, or as many as keep its labels readable — and along the plot
    /// how many digits of them stand beside each other.
    /// </summary>
    /// <param name="body">What the title and the legend left of the chart area.</param>
    /// <param name="axis">The value axis.</param>
    /// <param name="other">The axis it is paired with, whose labels and title shorten it.</param>
    /// <param name="horizontal">Whether the axis runs along the plot's bottom.</param>
    /// <remarks>
    /// Excel decides this before it knows how much room the other axis's labels take: it counts one line for
    /// those under the plot and nothing for those beside it, and beside long names it draws a value axis with
    /// labels as near as 17 pt (measured, FS-05 §5). An axis that shows no labels is counted as if it did.
    /// </remarks>
    private (int Most, double Digits) DivisionsIn(IrRect body, AxisPlan? axis, AxisPlan? other, bool horizontal)
    {
        if (axis is null)
        {
            return (ChartDefaults.MaxDivisions, double.PositiveInfinity);
        }

        // Up the plot every label needs a line, and there is one more of them than divisions; along it a division
        // needs the width of the greatest value's digits and a quarter of it (measured on some three hundred charts).
        double length = (horizontal ? body.W : body.H - (other?.Text ?? axis.Text).LineHeightPt)
            - (other?.TitleLinesPt ?? 0.0);
        double fits = horizontal
            ? length / (ChartDefaults.ZerosADigit * _text.Measure("0", axis.Text.Font, axis.Text.SizePt))
            : Math.Floor(length / axis.Text.LineHeightPt) - 1.0;
        return !double.IsFinite(fits) ? (ChartDefaults.MaxDivisions, double.PositiveInfinity)
            : horizontal ? (ChartDefaults.MaxDivisions, fits)
            : ((int)Math.Clamp(fits, 1.0, ChartDefaults.MaxDivisions), double.PositiveInfinity);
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

        // A stock plot is a line plot with lines and bars between its series (§3.9).
        "lineChart" or "stockChart" => PlotFamily.Line,
        "areaChart" => PlotFamily.Area,
        "scatterChart" => PlotFamily.Scatter,
        _ => null,
    };

    /// <summary>The §12 row a drawn plot's own occurrence is recorded under: its family's, or the one of all stacked ones.</summary>
    private static ChartConstruct FamilyConstruct(PlannedPlot plot) => plot.Family switch
    {
        _ when plot.Stacked => ChartConstruct.Stacked,
        _ when plot.Plot.Element is RadarElement => ChartConstruct.Radar,
        PlotFamily.Line when plot.Plot.Element is "stockChart" => ChartConstruct.Stock,
        PlotFamily.Line => ChartConstruct.Line,
        PlotFamily.Area => ChartConstruct.Area,
        PlotFamily.Scatter => ChartConstruct.Scatter,
        _ => plot.Plot.BarDir == BarDirection.Bar
            ? ChartConstruct.BarClustered
            : ChartConstruct.ColumnClustered,
    };

    /// <summary>§12's table, read off the model: which feature id a chart-type child is.</summary>
    /// <remarks>
    /// <para>
    /// The grouping is asked first, as §12's own pass asks it: its table gives a stacked or
    /// percentStacked bar, line or area plot the <c>F-CHT-stacked</c> row rather than its family's.
    /// </para>
    /// <para>
    /// A kind §3.10 refuses is its family's own row, from the map the pass reads — so a surface plot
    /// beside a drawn column plot is <c>F-CHT-surface</c>, never one id shared by every family. The
    /// last arm is unreachable: <c>ChartReader</c> calls a child a plot only when §12's table names
    /// its element, and the eight above and the map cover all of them.
    /// </para>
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
            "doughnutChart" => ChartConstruct.Doughnut,
            "areaChart" => ChartConstruct.Area,
            "scatterChart" => ChartConstruct.Scatter,
            "radarChart" => ChartConstruct.Radar,
            "stockChart" => ChartConstruct.Stock,
            _ when ChartParts.RefusedFamilies.TryGetValue(plot.Element, out ChartConstruct family) => family,
            _ => ChartConstruct.Other,
        };
    }

    /// <summary>
    /// The plot-level lines and bars a drawn plot carries and nothing here draws — FS-05
    /// <c>OPEN-35</c>(l) — owed an entry on the plot's own family id.
    /// </summary>
    /// <remarks>The series lines of stacked bars are the one of them that is drawn (§3.1).</remarks>
    private void ReportDecorations(PlannedPlot member)
    {
        if (!member.Plot.Decorations.All(name => name switch
        {
            "serLines" => member is { Family: PlotFamily.Bar, Stacked: true },
            "dropLines" => member.Family is PlotFamily.Line or PlotFamily.Area,
            _ => member.Family is PlotFamily.Line,
        }))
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
    /// <c>none</c>, a curve (§3.6), a <c>c:dLbls</c> that asks for a label (§4.8), a <c>c:explosion</c>
    /// above 0. Nothing is drawn, so no rendering code (W4013)
    /// is raised: the plot's own W4002 or W4019 is the sentence, and these are its rows.
    /// </remarks>
    private void ReportOmittedConstructs(ChartPlot plot, string detail)
    {
        bool markers = false;
        bool smooth = false;
        bool labels = false;
        bool explosion = false;

        foreach (ChartSeries one in plot.Series)
        {
            markers |= StatesMarkers(one) || (one.Marker is null && plot.Element is "lineChart" or "scatterChart" or "stockChart" or "radarChart");
            smooth |= one.Smooth == true;
            labels |= LabelsRequested(one.Labels ?? plot.Labels);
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
    /// The gridlines and titles of every axis in the plot area, split on whether the axis is one the drawn
    /// plots' pairs name.
    /// </summary>
    /// <param name="drawn">The axes of the drawn pairs.</param>
    private void RecordAxisFurniture(IReadOnlyList<ChartAxis?> drawn)
    {
        // An axis outside the drawn pairs carries its gridlines and its title into a group that is not drawn,
        // and recording those `rendered` would claim geometry the paint never emits — which, since FS-09 §6
        // keeps `rendered` out of a convert report, would be an omission with no entry at all rather than a
        // wrong one.
        foreach (ChartAxis axis in _chart.PlotArea.Axes)
        {
            bool bound = drawn.Any(one => ReferenceEquals(one, axis));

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

    /// <summary>How many series the chart has, across every chart-type child — what §7's cycle is spread over.</summary>
    private int SeriesCount => _chart.PlotArea.Plots.Sum(static plot => plot.Series.Count);

    /// <summary>§7's colour at one step of the cycle.</summary>
    private Rgba CycleColor(int index, int count) => _style.Color(index, count);

    /// <summary>The same as the fill of what is drawn: in black and white a pattern, of which the grey is drawn (§7.2).</summary>
    private Rgba CycleFill(int index, int count)
    {
        if (_isBlackAndWhite && ChartBlackAndWhite.IsPattern(index))
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, BlackPatternDetail);
        }

        return CycleColor(index, count);
    }

    /// <summary>The same for a line and its markers, which are black in black and white.</summary>
    private Rgba CycleLine(int index, int count) => _isBlackAndWhite ? Rgba.Black : CycleColor(index, count);

    /// <summary>
    /// What a bar, an area or a slice is edged with: the file's own line — when that has a colour or another
    /// fill; a width alone is no outline (measured, FS-05 §7) — or the one its style gives it.
    /// </summary>
    private LineStyle? OutlineOf(LineStyle? stated, int index) => stated switch
    {
        { NoLine: true } => null,
        { FillUnstated: false } => stated,
        _ => _style.Outline(index) is { } color
            ? new LineStyle(color, stated?.WidthPt ?? (_style.OutlinesByTheme ? LineWidthPt : ChartDefaults.OutlineWidthPt), false, false, false) { Dash = stated?.Dash }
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
        if (Rich(one.InvertFill) is { } turned)
        {
            // Its bars are drawn in one colour (§3.1).
            Simplified(turned);
        }

        Dictionary<NumberKey, PointLook>? points = PointLooks(one, index);
        return new PlottedSeries(
            index,
            one.Name ?? PlottedData.FallbackName(index),
            PlottedData.Values(one.Values, categoryCount, Blanks),
            SeriesColor(index, one.Fill),
            OutlineOf(one.Line, index),
            hasCache)
        {
            NoFill = one.Fill is { Kind: FillKind.None },
            RichFill = Rich(one.Fill),
            InvertNegative = one.InvertIfNegative == true,
            Inverted = one.InvertFill is { Kind: not FillKind.None } inverted ? SeriesColor(index, inverted) : null,
            InvertedOutline = OutlineOf(one.InvertLine, index),
            StatedLine = one.Line,
            NegativeFill = _isBlackAndWhite && one.Fill is null ? ChartBlackAndWhite.Inverted(index) : Rgba.White,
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
                        _ => Varies(member.Plot) && one.Fill is null ? CycleFill(slot, categoryCount) : SeriesColor(index, one.Fill),
                    },
                    Line: null)
                {
                    Outline = points?.GetValueOrDefault(slot)?.Line ?? OutlineOf(one.Line, Varies(member.Plot) ? slot : index),
                    RichFill = points?.GetValueOrDefault(slot) is { NoFill: not null } look ? look.RichFill : Rich(one.Fill),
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
    private bool HasOwnPoints(ChartSeries one) => SeriesCount == 1 && ChartUnstated.GivesAPointALook(one);

    /// <summary>What each <c>c:dPt</c> of a bar series states for its own bar.</summary>
    private Dictionary<NumberKey, PointLook>? PointLooks(ChartSeries one, int index)
    {
        Dictionary<NumberKey, PointLook>? looks = null;
        foreach (DataPoint point in one.Points)
        {
            if (point.Idx is not { } at)
            {
                continue;
            }

            looks ??= [];
            looks[at] = new PointLook(
                point.Fill is null or { Kind: FillKind.None } ? null : SeriesColor(index, point.Fill),
                point.Fill is null ? null : point.Fill.Kind == FillKind.None,
                point.Line is { FillUnstated: true } ? null : point.Line)
            {
                RichFill = Rich(point.Fill),
                InvertNegative = point.InvertIfNegative == true,
                StatedLine = point.Line,
            };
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

        Warn(ChartWarnings.SeriesHasNoCache, [index + 1]);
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
    /// what the deviation owes.
    /// </remarks>
    private void ReportSeriesDecorations(PlannedPlot member, ChartSeries one)
    {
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

            // The one colour of a gradient, a pattern or a picture (§7.1), for what is drawn in one: the first
            // stop, the foreground, or the cycle's where the colour ladder resolves neither.
            case { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture }:
                ReportColorTransforms(fill);
                return fill.FirstStopOrForeground ?? CycleColor(index, SeriesCount);

            case { Kind: FillKind.None }:
                return CycleColor(index, SeriesCount);

            default:
                return CycleFill(index, SeriesCount);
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

    // ----------------------------------------------------------------- scale ---

    /// <summary>§5 steps 1–8 over the values plotted on one value axis.</summary>
    /// <param name="axis">The axis, or <see langword="null"/> when the part declares none.</param>
    /// <param name="room">How many divisions the axis has room for, and digits beside each other.</param>
    /// <param name="plotted">Every number its series have for it; where there is none at all, §5 step 1 answers.</param>
    /// <param name="scatter">Whether it is one of a scatter's two.</param>
    /// <param name="shares">Whether what is plotted are shares of a whole, which end at the whole.</param>
    /// <param name="radar">Whether it is a radar's.</param>
    /// <remarks>
    /// The scale steps 1–8 produce is held to what the frame can draw: see <see cref="DrawableTicks"/>, and FS-05
    /// <c>OPEN-32</c>(m) for why §5 needed a bound it does not state.
    /// </remarks>
    private ValueScale BuildScale(
        ChartAxis? axis,
        (int Most, double Digits) room,
        IEnumerable<double> plotted,
        bool scatter = false,
        bool shares = false,
        bool radar = false)
    {
        (ValueScale scale, bool spanNotFinite) = ValueScaleFactory.Create(
            ValueRange.Of(plotted),
            axis?.Scaling,
            axis?.MajorUnit,
            room.Most,
            scatter,
            shares,
            radar,
            room.Digits);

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
            labels[index] = FormatNumber(scale.Tick(index) / divisor, code);
        }

        return labels;
    }

    /// <summary>Gives a value axis its labels, and what its two ends would say undivided, which is what it keeps free for them (measured).</summary>
    private void Number(AxisPlan plan, string? code, ValueScale scale, ChartAxis? axis)
    {
        plan.Code = code;
        plan.Labels = ValueLabels(code, scale, axis);
        plan.Ends = (FormatNumber(scale.Min, code), FormatNumber(scale.Max, code));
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

    /// <summary>A value in that unit, or itself where it is so far past the axis's ends that the unit leaves no number of it.</summary>
    private static double InUnit(double value, double unit) => value / unit is var part && double.IsFinite(part) ? part : value;

    /// <summary>
    /// §5: <c>@sourceLinked=1</c> or no <c>c:numFmt</c> at all → the <c>formatCode</c> of the first cached point
    /// whose value the axis carries, in document order, else General; an explicit <c>@formatCode</c> is used
    /// directly.
    /// </summary>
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
    /// One number as a chart writes it: FS-02's engine, with what a chart makes of a cell's alignment (measured, FS-05
    /// §5).
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="formatCode">The format code, or <see langword="null"/> for General.</param>
    /// <returns>The label.</returns>
    /// <remarks>
    /// A <c>_</c> that leaves the width of a character free in a cell is a blank, whatever the character; and a
    /// <c>*</c> that fills a cell fills nothing. The colour a section states is <see cref="FormatColor"/>'s.
    /// </remarks>
    private string FormatNumber(double value, string? formatCode)
    {
        var text = new System.Text.StringBuilder();
        foreach (OutSegment segment in Formatted(value, formatCode).Segments)
        {
            text.Append(segment switch
            {
                OutText literal => literal.Text,
                OutSkip => " ",
                _ => string.Empty,
            });
        }

        return text.ToString();
    }

    /// <summary>The colour the format's section for that number states, or <see langword="null"/>.</summary>
    private Rgba? FormatColor(double value, string? formatCode) =>
        formatCode?.Contains('[', StringComparison.Ordinal) == true && Formatted(value, formatCode).ColorOverride is { } color
            ? new Rgba(color)
            : null;

    private FormatResult Formatted(double value, string? formatCode) => _context.NumberFormats.Format(
        NumberFormats.CellValue.ForNumber(value),
        _context.NumberFormats.Compile(
            formatCode ?? BuiltInFormatCodes.General,
            _context.Culture,
            _context.Date1904,
            _context.Palette,
            _context.StrictDates));

    // --------------------------------------------------------------- §4 step 1 ---

    /// <summary>§4 step 1: the chart-area fill and border, and the inner rect they and the field buttons leave.</summary>
    /// <param name="transposed">Whether the categories stand on the left.</param>
    /// <param name="listed">Whether the legend lists them.</param>
    private IrRect PaintFrameAndInner(bool transposed = false, bool listed = false)
    {
        // "default theme bg1" — FS-01 §6.7.2's lt1 slot, or what the chart's style says. An explicit c:spPr
        // on the chart space overrides either way.
        Rgba? fill = _chart.AreaFill is { } stated ? AreaFill(stated) : _style.AreaFill;

        bool rounded = _chart.RoundedCorners;
        IReadOnlyList<IrPathSeg> outline = rounded ? RoundedRectangle(_frame) : Rectangle(_frame);
        if (rounded)
        {
            Paint(_ops, outline, fill, Rich(_chart.AreaFill));
        }
        else
        {
            Paint(_ops, _frame, fill, Rich(_chart.AreaFill));
        }

        // §4 step 1's border. One closed strokePath rather than four line ops: a rectangle's corners
        // then join rather than overlap, which is what keeps a 0.75 pt frame one pixel wide at every
        // corner in the PNG raster. The choice is the fixture READMEs' and the goldens pin it.
        if (_chart.AreaLine is { NoLine: false } || (_chart.AreaLine is null && _style.HasBorder))
        {
            double width = Width(_chart.AreaLine?.WidthPt, LineWidthPt);
            Rgba color = LineColorOf(_chart.AreaLine, BorderColor, ChartConstruct.SeriesColors);
            _ops.Add(new IrStrokePathOp(outline, color.Value, width, DashOf(_chart.AreaLine?.Dash, width)));
            _borderPt = width;
        }

        if (_chart.HasStylePart)
        {
            // W4018 is an info sentence about the whole chart and §12's table gives it no id, so it
            // is a warning and no occurrence — the one code here that records nothing.
            Warn(ChartWarnings.ChartStylePartIgnored, []);
        }

        ReserveButtons(transposed, listed);
        return Deflate(_room, ChartDefaults.InnerInsetPt);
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
            double sizePt = ChartText.Size(props, StyledTitleSizePt);
            return
            [
                new TextSegment(
                    text,
                    _text.Key(props, bold: true),
                    sizePt,
                    _text.Color(props),
                    ChartText.Kerned(props?.KerningPt, sizePt)),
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
        double sizePt = own?.SizePt is { } stated && double.IsFinite(stated) && stated > 0.0
            ? stated
            : ChartText.Size(props, styled ? defaultSizePt : ChartDefaults.TitleSizePt);
        return new TextSegment(
            run.Text,
            new FontKey(
                _text.FamilyOf(own?.Family) ?? (styled ? _text.Key(props).Family : ChartDefaults.UnstyledRunFamily),
                own?.Bold ?? props?.Bold ?? styled,
                own?.Italic ?? props?.Italic ?? false),
            sizePt,
            own?.Color ?? _text.Color(props),
            ChartText.Kerned(own?.KerningPt ?? props?.KerningPt, sizePt));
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
        // A chart without a series is its area and nothing else in Excel, whatever its title says.
        if (SeriesCount == 0)
        {
            return null;
        }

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
        var place = new IrRect(inner.X + ((inner.W - width) / 2.0), _room.Y + ChartDefaults.TitleTopPadPt, width, _titleHeightPt);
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

/// <summary>One planned plot and the series §2 read out of it, in document order.</summary>
/// <param name="Plot">The plot.</param>
/// <param name="Series">Its series, each with its place in the stack when they stand on each other.</param>
internal sealed record PlotSeries(PlannedPlot Plot, IReadOnlyList<PlottedSeries> Series);

/// <summary>The axis pair §1 binds a plot to.</summary>
/// <param name="Value">The value axis, or <see langword="null"/> when the part declares none.</param>
/// <param name="Category">The category (or date) axis, or <see langword="null"/>.</param>
internal sealed record ChartAxes(ChartAxis? Value, ChartAxis? Category);
