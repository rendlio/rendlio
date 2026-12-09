using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.1–§10 for one chart frame: the frame-to-plot pipeline, with the two clustered bar
/// families as the geometry it draws.
/// </summary>
/// <remarks>
/// <para>
/// <b>Plan decides and reports; paint projects.</b> <see cref="Plan"/> is called once per (selected
/// sheet, chart frame) and writes <em>every</em> report entry the decision to draw owes — FS-00 §3
/// R2, and the reason a chart straddling a page break is still counted once.
/// <see cref="ChartPlan.Paint"/> is pure and knows nothing but a transform.
/// </para>
/// <para>
/// <b>Which charts this renders.</b> A part with at least one <c>c:barChart</c> child. Everything
/// else returns <see langword="null"/>, which means "nothing is painted and §12's sentence stands" —
/// a pie, a line, a scatter and an area chart are each their own sibling of this change, and until
/// one lands its part keeps W4021 and its constructs stay <c>unsupported</c>. A part this renders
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
/// Split across two files: this one is §4's frame, title and reporting; <c>ChartPlanGeometry.cs</c>
/// is §3.1's bars, §5's axes and §9's legend. One class rather than two because every step reads the
/// rectangle the step before it left, and a seam between them would be a rectangle handed over
/// rather than a pipeline.
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail every occurrence a family this milestone does not draw carries.</summary>
    internal const string FamilyNotDrawnDetail =
        "This chart type is not drawn at this milestone; the chart's frame, axes and legend are "
        + "rendered and the plot this construct belongs to is omitted (FS-05 §1, W4002).";

    /// <summary>The detail §3.1's stacked arm carries.</summary>
    private const string StackedDetail =
        "A stacked or percent-stacked grouping is not rendered (FS-05 §3.1); the chart's frame, "
        + "axes and legend are drawn and the series are omitted.";

    /// <summary>The detail §5.1's M1S arm carries.</summary>
    private const string SecondaryAxisDetail =
        "A series bound to a second value axis is not rendered at this milestone (FS-05 §5.1); "
        + "only the primary axis group is drawn.";

    /// <summary>The detail §4 step 8's data-label arm carries.</summary>
    private const string DataLabelsDetail =
        "Data labels are not drawn at this milestone (FS-05 §4.8); everything else the chart asks "
        + "for is rendered.";

    /// <summary>The detail §4.5's manual-layout arm carries.</summary>
    private const string ManualLayoutDetail =
        "A manual plot-area layout is not honoured at this milestone (FS-05 §4.5); the automatic "
        + "layout of §4 steps 1-5 is used instead.";

    /// <summary>The detail §5.2's M1S date-axis arm carries.</summary>
    private const string DateAxisDetail =
        "A date axis is drawn as a category axis at this milestone (FS-05 §5.2), so the dates are "
        + "evenly spaced rather than placed on a time scale.";

    /// <summary>The detail §7's gradient/pattern/picture arm carries.</summary>
    private const string SolidFillDetail =
        "A gradient, pattern or picture fill is drawn as a solid of its first stop or foreground "
        + "colour (FS-05 §7).";

    /// <summary>The detail §7's no-theme arm carries — FS-05 OPEN-32.</summary>
    private const string NoThemeDetail =
        "This workbook declares no theme, so FS-05 §7's accent cycle has no colours to take a base "
        + "from; the series are drawn in the chart text colour with §7's darker and lighter "
        + "luminance variants (FS-05 OPEN-32).";

    /// <summary>The detail §9's overflow arm carries.</summary>
    private const string LegendClippedDetail =
        "The legend does not fit the reserve FS-05 §4 step 3 caps at 0.30 of the chart's inner "
        + "rectangle, and the entries past it are not drawn (FS-05 §9).";

    /// <summary>The detail §9's wrapping arm carries — a name folded, not an entry dropped.</summary>
    private const string LegendWrappedDetail =
        "A legend entry's text is wider than the reserve FS-05 §4 step 3 caps at 0.30 of the chart's "
        + "inner rectangle, so §9 wraps it onto further lines rather than shortening it. Every entry "
        + "is drawn whole; what moves is the entries after it, and the plot, because the legend is "
        + "taller than one line per series. §9 states the wrap and not the pitch of the lines it "
        + "makes (FS-05 OPEN-32).";

    /// <summary>The detail §5's dense-category arm carries — FS-05 OPEN-32(p).</summary>
    private const string DenseCategoryAxisDetail =
        "This axis has more category slots than it has points of length, so the tick marks and "
        + "gridlines it asks for are drawn at every n-th slot boundary rather than at every one — "
        + "two boundaries closer than a point are one boundary. §5 states the marks and no bound "
        + "on how many (OPEN-32); the category labels are thinned by §5's own formula either way.";

    /// <summary>The detail §10's upright-stack arm carries.</summary>
    private const string RotatedTextDetail =
        "The IR carries no rotation op at this milestone (FS-05 §10), so a value-axis title is "
        + "drawn as an upright stack of glyphs and a rotated label is drawn horizontally.";

    /// <summary>The detail §5's minor-tick arm carries.</summary>
    private const string MinorGridlinesDetail =
        "Minor gridlines and minor tick marks are not drawn (FS-05 §5); the major ones are.";

    /// <summary>The detail §5 step 8's logarithmic arm carries.</summary>
    private const string LogarithmicDetail =
        "A logarithmic value axis is not supported (FS-05 §5 step 8); a linear scale over the same "
        + "bounds is used, so every plotted position is wrong.";

    /// <summary>The detail §4 step 4's deleted-axis arm carries — FS-05 OPEN-32(o).</summary>
    private const string DeletedAxisTitleDetail =
        "This axis states c:delete val=\"1\", so §4 step 4 drops its line, its ticks, its labels and "
        + "its reserve — and with the reserve, the band its title would have been drawn in. FS-05 "
        + "names only the first three, so whether a deleted axis keeps its title is a silence "
        + "(OPEN-32); the title is not drawn, and this entry is what says so.";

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
    private readonly Dictionary<ChartConstruct, Occurrence> _occurrences = [];
    private readonly List<IrOp> _ops = [];

    internal ChartPlanBuilder(
        ChartSpace chart,
        IrRect frame,
        ChartRenderContext context,
        ReportLocation location)
    {
        _chart = chart;
        _frame = frame;
        _context = context;
        _location = location;
        _text = new ChartText(context, location);
    }

    /// <summary>Runs §4 steps 1–8, or answers that this milestone draws nothing for the chart.</summary>
    internal ChartPlan? Build()
    {
        BarPlot? plot = SelectPlot();
        if (plot is null)
        {
            return null;
        }

        // Every construct the model carries, at the status this renderer will have decided by the
        // time the plan is returned. Recorded as the pipeline runs and flushed once at the end,
        // because ReportBuilder.Add aggregates by (id, status) and a construct recorded twice at two
        // statuses would be two entries for one chart.
        Record(ChartConstruct.SeriesColors, FeatureStatus.Rendered);
        if (!SeriesPalette.HasAccents(_context.Theme))
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, NoThemeDetail);
        }

        ChartAxes axes = ResolveAxes(plot);
        IReadOnlyList<PlottedSeries> series = ReadSeries(plot);
        CategoryLabels categories = ReadCategories(plot);

        ValueScale scale = BuildScale(axes, series);
        IReadOnlyList<string> valueLabels = ValueLabels(axes, scale);

        // §4 steps 1–5. The scale is settled first because step 4's left band is "max formatted
        // value-label width" and a label cannot be formatted before its tick value exists; §5's
        // algorithm reads the data and not the rectangle, so nothing is circular.
        IrRect inner = PaintFrameAndInner();
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(inner, series);
        IrRect body = legend?.Remaining ?? inner;
        IrRect plotRect = ReserveAxes(body, plot, axes, categories, valueLabels);

        // §4 steps 1-4's bands can take the whole inner rect — a small frame with wide value labels,
        // a title that wraps to several lines, a legend at its 0.30 cap. Every paint below then
        // returns early, and the constructs SelectPlot and ResolveAxes recorded `rendered` would
        // claim geometry no op carries. Recorded here, where the rectangle is known and before
        // anything reads it, because Record keeps the worse status and this is the worse one.
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            Record(
                plot.Transposed ? ChartConstruct.BarClustered : ChartConstruct.ColumnClustered,
                FeatureStatus.Approximated,
                NoPlotRoomDetail);
            Record(ChartConstruct.AxisValue, FeatureStatus.Approximated, NoPlotRoomDetail);
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, NoPlotRoomDetail);
            Record(ChartConstruct.Gridlines, FeatureStatus.Approximated, NoPlotRoomDetail);
        }

        // §4 steps 6–8, in §4 step 7's paint order. The chart fill and border are already down.
        PaintPlotFill(plotRect);
        PaintGridlines(plotRect, plot, axes, scale, categories.Count);
        PaintSeries(plotRect, plot, series, scale, categories.Count);
        PaintAxes(plotRect, plot, axes, scale, categories, valueLabels);
        PaintTitle(inner);
        PaintLegend(legend);
        ReportDataLabels(plot);

        Flush();
        return new ChartPlan(_ops);
    }

    // ------------------------------------------------------------- selection ---

    /// <summary>
    /// §1's combo rule over the part's chart-type children: the first <c>c:barChart</c> is what this
    /// milestone draws, and every other child is reported and omitted.
    /// </summary>
    /// <remarks>
    /// <b>The first, not the union.</b> §1 renders every supported child in document order and §3.1
    /// gives one bar plot one set of slots; two bar plots on one axis pair would have to share them,
    /// which §3.1 states no rule for. Reported like any other omission rather than merged silently.
    /// </remarks>
    private BarPlot? SelectPlot()
    {
        // Two passes, and the order is load-bearing: nothing may be reported until it is settled
        // that this chart renders at all. A part whose only plot is a pie draws nothing, keeps
        // §12's whole sentence, and must not also collect a W4002 saying its pie was omitted from a
        // chart that was never drawn.
        ChartPlot? chosen = null;
        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (string.Equals(plot.Element, "barChart", StringComparison.Ordinal))
            {
                chosen = plot;
                break;
            }
        }

        if (chosen is null)
        {
            return null;
        }

        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (ReferenceEquals(plot, chosen))
            {
                continue;
            }

            // Every other child: §1's "Unsupported children → W4002", and §12's own id for it so a
            // report read on ids alone still names the family that went missing.
            Warn(ChartWarnings.ChartTypeNotSupported, [plot.Element]);
            Record(ConstructOf(plot), FeatureStatus.Unsupported, FamilyNotDrawnDetail);
        }

        // §3.1's last line. A stacked bar plot still has a frame, axes and a legend — what it has
        // not got is series geometry, which is exactly what W4003 says.
        bool stacked = chosen.Grouping is Grouping.Stacked or Grouping.PercentStacked;
        if (stacked)
        {
            Warn(ChartWarnings.GroupingNotSupported, [chosen.Grouping is Grouping.Stacked ? "stacked" : "percentStacked"]);
            Record(ChartConstruct.Stacked, FeatureStatus.Unsupported, StackedDetail);
        }
        else
        {
            Record(
                chosen.BarDir == BarDirection.Bar
                    ? ChartConstruct.BarClustered
                    : ChartConstruct.ColumnClustered,
                FeatureStatus.Rendered);
        }

        (int categories, bool clamped) = PlottedData.CategoryCount(chosen.Series);
        if (clamped)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, CategoryCountClampedDetail);
        }

        return new BarPlot(
            chosen,
            chosen.BarDir == BarDirection.Bar,
            stacked,
            categories);
    }

    /// <summary>§12's table, read off the model: which feature id a chart-type child is.</summary>
    private static ChartConstruct ConstructOf(ChartPlot plot) => plot.Element switch
    {
        "barChart" => plot.BarDir == BarDirection.Bar
            ? ChartConstruct.BarClustered
            : ChartConstruct.ColumnClustered,
        "lineChart" => ChartConstruct.Line,
        "pieChart" => ChartConstruct.Pie,
        "areaChart" => ChartConstruct.Area,
        "scatterChart" => ChartConstruct.Scatter,
        _ => ChartConstruct.Other,
    };

    // ------------------------------------------------------------------ axes ---

    /// <summary>
    /// The axis pair §1 binds this plot to, found through <c>c:axId</c> and never by document order.
    /// </summary>
    private ChartAxes ResolveAxes(BarPlot plot)
    {
        ChartAxis? value = null;
        ChartAxis? category = null;

        foreach (uint id in plot.Plot.AxisIds)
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

        // §12's own proxy for a secondary group — "more than two axis elements in one c:plotArea",
        // Open 9 — so this renderer and the detection pass agree on which charts have one. At M1S
        // §5.1 is not implemented, so the second group's series are not drawn and W4019 says so.
        if (_chart.PlotArea.Axes.Count > 2)
        {
            Warn(ChartWarnings.SecondaryAxisSeriesNotRendered, []);
            Record(ChartConstruct.SecondaryAxis, FeatureStatus.Unsupported, SecondaryAxisDetail);
        }

        if (value is not null)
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

        // The two loops below are split on whether the axis is one this plot's c:axId pair names,
        // because only that pair is painted. An axis outside it carries its gridlines and its title
        // into a group §5.1 does not draw at this milestone, and recording those `rendered` would
        // claim geometry the paint never emits — which, since FS-09 §6 keeps `rendered` out of a
        // convert report, would be an omission with no entry at all rather than a wrong one.
        foreach (ChartAxis axis in _chart.PlotArea.Axes)
        {
            bool bound = ReferenceEquals(axis, value) || ReferenceEquals(axis, category);

            if (axis.MinorGridlines)
            {
                // Minor gridlines are not drawn on any axis, bound or not, so this arm does not
                // depend on the split.
                Warn(ChartWarnings.MinorGridlinesNotRendered, []);
                Record(ChartConstruct.Gridlines, FeatureStatus.Approximated, MinorGridlinesDetail);
            }

            if (!bound)
            {
                if (axis.MajorGridlines)
                {
                    Record(ChartConstruct.Gridlines, FeatureStatus.Approximated, UnboundAxisDetail);
                }

                if (axis.Title is not null)
                {
                    Record(ChartConstruct.Title, FeatureStatus.Approximated, UnboundAxisDetail);
                }

                continue;
            }

            if (axis.MajorGridlines)
            {
                Record(ChartConstruct.Gridlines, FeatureStatus.Rendered);
            }

            if (axis.Title is not null)
            {
                // §4 step 4: a deleted axis drops its reserve, and the title's band is part of that
                // reserve — so the title the file states is not drawn. ReserveAxes reserves nothing
                // for it either; AxisTitleOf is the one place that decides, and this is the entry it
                // owes (FS-05 OPEN-32(o)).
                Record(
                    ChartConstruct.Title,
                    axis.Deleted ? FeatureStatus.Approximated : FeatureStatus.Rendered,
                    axis.Deleted ? DeletedAxisTitleDetail : null);
            }
        }

        return new ChartAxes(value, category);
    }

    // --------------------------------------------------------------- series ---

    /// <summary>§2's extraction and §7's colours, over the chosen plot's series in document order.</summary>
    private List<PlottedSeries> ReadSeries(BarPlot plot)
    {
        DisplayBlanks blanks = _chart.DispBlanksAs is DisplayBlanks.Zero or DisplayBlanks.Span
            ? _chart.DispBlanksAs.Value
            : DisplayBlanks.Gap;

        var series = new List<PlottedSeries>(plot.Plot.Series.Count);
        for (int index = 0; index < plot.Plot.Series.Count; index++)
        {
            ChartSeries one = plot.Plot.Series[index];
            bool hasCache = one.Values is { HasCache: true };
            if (!hasCache)
            {
                Warn(ChartWarnings.SeriesHasNoCache, [one.Name ?? PlottedData.FallbackName(index)]);
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, NoCacheDetail);
            }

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

            series.Add(new PlottedSeries(
                index,
                one.Name ?? PlottedData.FallbackName(index),
                PlottedData.Values(one.Values, plot.CategoryCount, blanks),
                SeriesColor(index, one.Fill),
                one.Line is { NoLine: false } line ? line : null,
                hasCache));
        }

        return series;
    }

    /// <summary>§7's colour for one series: its own <c>c:spPr</c> solidFill, else the accent cycle.</summary>
    private Rgba SeriesColor(int index, FillStyle? fill)
    {
        switch (fill)
        {
            case { Kind: FillKind.Solid, Solid: { } solid }:
                return solid;

            // §7: "gradient/pattern/picture fills → solid of first stop/foreground, W4015,
            // approximated". The cycle is what answers a fill whose first stop the colour ladder
            // could not resolve either — something was asked for and something has to be drawn.
            case { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture }:
                Warn(ChartWarnings.FillApproximatedAsSolid, []);
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, SolidFillDetail);
                return fill.FirstStopOrForeground ?? SeriesPalette.Color(index, _context.Theme);

            default:
                return SeriesPalette.Color(index, _context.Theme);
        }
    }

    /// <summary>§2's category labels, formatted through FS-02 where the cache holds numbers.</summary>
    private CategoryLabels ReadCategories(BarPlot plot) =>
        CategoryLabels.Of(plot.Plot.Series, plot.CategoryCount, FormatNumber);

    // ----------------------------------------------------------------- scale ---

    /// <summary>§5 steps 1–8 over the plotted data on this plot's value axis.</summary>
    /// <remarks>
    /// The scale steps 1–8 produce is then held to what the frame can draw: see
    /// <see cref="DrawableTicks"/>, and FS-05 <c>OPEN-32</c>(m) for why §5 needed a bound it does
    /// not state.
    /// </remarks>
    private ValueScale BuildScale(ChartAxes axes, IReadOnlyList<PlottedSeries> series)
    {
        var plotted = new List<double>();
        foreach (PlottedSeries one in series)
        {
            plotted.AddRange(one.Values.Plotted);
        }

        // §5 step 3's include-zero applies on every family, so there is no family argument to pass
        // it: the measurement that struck the bar/column/area-only reading is in ValueScaleFactory's
        // own comment, where the next family will read it.
        (ValueScale scale, bool spanNotFinite) = ValueScaleFactory.Create(
            ValueRange.Of(plotted),
            axes.Value?.Scaling,
            axes.Value?.MajorUnit);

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
    private string[] ValueLabels(ChartAxes axes, ValueScale scale)
    {
        string? code = AxisFormatCode(axes.Value);

        // One label per tick the axis HAS. That is not the frame's capacity and may not be replaced
        // by it: Tick(i) past the last tick is axisMin + i·u beyond axisMax, which for a scale at
        // the top of the double range is an infinity FS-02 rejects by contract — a crash reached by
        // taking the smaller of the two counts rather than avoided by it. The count is bounded
        // because BuildScale's scale has a finite span (ValueScaleFactory.Create) and a unit
        // coarsened until its ticks fit the frame (Coarsen); that pair is the invariant every tick
        // loop in this plan — these labels, the gridlines, the marks — is bounded by.
        string[] labels = new string[scale.TickCount];
        for (int index = 0; index < labels.Length; index++)
        {
            labels[index] = FormatNumber(scale.Tick(index), code);
        }

        return labels;
    }

    /// <summary>
    /// §5: <c>@sourceLinked=1</c> or no <c>c:numFmt</c> at all → the first cached point's
    /// <c>formatCode</c>, else General; an explicit <c>@formatCode</c> is used directly.
    /// </summary>
    private string? AxisFormatCode(ChartAxis? axis)
    {
        if (axis?.NumberFormat is { SourceLinked: false, FormatCode: { Length: > 0 } stated })
        {
            return stated;
        }

        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            foreach (ChartSeries series in plot.Series)
            {
                if (series.Values is not { HasCache: true } values)
                {
                    continue;
                }

                if (values.FormatCode is { Length: > 0 } cacheCode)
                {
                    return cacheCode;
                }

                foreach (CachePoint point in values.Points)
                {
                    if (point.FormatCode is { Length: > 0 } pointCode)
                    {
                        return pointCode;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// One number as an axis or category label: FS-02's engine, text segments only.
    /// </summary>
    /// <remarks>
    /// <b>Three of FS-02's answers have no place on an axis, and FS-05 states none of them.</b> A
    /// <c>*</c> fill repeats a character to the width of a <em>cell</em>, a <c>_</c> skip advances by
    /// one character's width to keep a column of parentheses aligned, and a section's colour
    /// override is a cell's foreground. An axis label has no cell, no column and — per §7 — its own
    /// colour. Implemented: the literal text segments are the label, the two spacing segments
    /// contribute nothing, and the colour override is not applied; the occurrence is reported
    /// <c>approximated</c> on <c>F-CHT-axis-numfmt</c> where a format code asks for one. FS-05
    /// <c>OPEN-32</c> carries the question.
    /// </remarks>
    private string FormatNumber(double value, string? formatCode)
    {
        CompiledFormat compiled = _context.NumberFormats.Compile(
            formatCode ?? BuiltInFormatCodes.General,
            _context.Culture,
            _context.Date1904,
            _context.Palette);

        FormatResult result = _context.NumberFormats.Format(NumberFormats.CellValue.ForNumber(value), compiled);

        var text = new System.Text.StringBuilder();
        bool dropped = false;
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

        if (dropped || result.ColorOverride is not null)
        {
            Record(ChartConstruct.AxisNumberFormat, FeatureStatus.Approximated, AxisFormatDetail);
        }

        return text.ToString();
    }

    /// <summary>The detail <see cref="FormatNumber"/>'s dropped-segment arm carries.</summary>
    private const string AxisFormatDetail =
        "This axis's number format asks for a cell-width fill, an alignment skip or a section "
        + "colour, none of which an axis label has (FS-05 §5, OPEN-32); the label carries the "
        + "format's literal text at FS-05 §7's colour.";

    // --------------------------------------------------------------- §4 step 1 ---

    /// <summary>§4 step 1: the chart-area fill and border, and the inner rect they leave.</summary>
    private IrRect PaintFrameAndInner()
    {
        // "default theme bg1" — FS-01 §6.7.2's lt1 slot. A workbook with no theme has no bg1 and no
        // fill is painted, which is OPEN-32's first arm: the sheet beneath shows through rather than
        // a colour this module invented. An explicit c:spPr on the chart space overrides either way.
        Rgba? fill = _chart.AreaFill switch
        {
            { Kind: FillKind.None } => null,
            { Kind: FillKind.Solid, Solid: { } solid } => solid,
            { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture } area =>
                ApproximatedAreaFill(area),
            _ => _context.Theme?.Color(ThemeColorSlot.Light1),
        };

        if (fill is { } background)
        {
            _ops.Add(new IrFillRectOp(_frame, background.Value));
        }

        // §4 step 1's border. One closed strokePath rather than four line ops: a rectangle's corners
        // then join rather than overlap, which is what keeps a 0.75 pt frame one pixel wide at every
        // corner in the PNG raster. The choice is the fixture READMEs' and the goldens pin it.
        if (_chart.AreaLine is not { NoLine: true })
        {
            double width = _chart.AreaLine?.WidthPt ?? ChartDefaults.FrameBorderWidthPt;
            Rgba color = _chart.AreaLine?.Color ?? ChartDefaults.FrameBorder;
            _ops.Add(new IrStrokePathOp(Rectangle(_frame), color.Value, width));
        }

        if (_chart.HasStylePart)
        {
            // W4018 is an info sentence about the whole chart and §12's table gives it no id, so it
            // is a warning and no occurrence — the one code here that records nothing.
            Warn(ChartWarnings.ChartStylePartIgnored, []);
        }

        return Deflate(_frame, ChartDefaults.InnerInsetPt);
    }

    /// <summary>§7's non-solid chart-area fill: the first stop, reported.</summary>
    private Rgba? ApproximatedAreaFill(FillStyle fill)
    {
        Warn(ChartWarnings.FillApproximatedAsSolid, []);
        Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, SolidFillDetail);
        return fill.FirstStopOrForeground;
    }

    // --------------------------------------------------------------- §4 step 2 ---

    private string? _titleText;
    private IReadOnlyList<string> _titleLines = [];
    private double _titleBandTop;
    private FontKey? _titleFont;
    private double _titleSizePt;
    private Rgba _titleColor;

    /// <summary>§4 step 2: the title's text, its band, and what the band leaves.</summary>
    private IrRect ReserveTitle(IrRect inner)
    {
        _titleText = TitleText();
        if (_titleText is null)
        {
            return inner;
        }

        Record(ChartConstruct.Title, FeatureStatus.Rendered);

        TextProps? props = _chart.Title?.TxPr ?? _chart.TxPr;
        _titleFont = _text.Key(props);
        _titleSizePt = ChartText.Size(props, ChartDefaults.TitleSizePt);
        _titleColor = ChartText.Color(props);
        _titleLines = _text.Wrap(_titleText, _titleFont, _titleSizePt, inner.W);

        double band = (_titleLines.Count * ChartDefaults.LineHeightFactor * _titleSizePt)
            + ChartDefaults.TitleBandPadPt;
        _titleBandTop = inner.Y;
        return new IrRect(inner.X, inner.Y + band, inner.W, Math.Max(0.0, inner.H - band));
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

        if (_chart.AutoTitleDeleted)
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

        return named == 1 ? only : null;
    }

    /// <summary>§4 step 7's title, painted after the axes and before the legend.</summary>
    private void PaintTitle(IrRect inner)
    {
        if (_titleText is null || _titleFont is not { } font)
        {
            return;
        }

        double lineHeight = ChartDefaults.LineHeightFactor * _titleSizePt;
        for (int index = 0; index < _titleLines.Count; index++)
        {
            string line = _titleLines[index];
            double width = _text.Measure(line, font, _titleSizePt);
            double x = inner.X + ((inner.W - width) / 2.0);
            double centre = _titleBandTop + (index * lineHeight) + (lineHeight / 2.0);
            _ops.AddRange(_text.Draw(
                line,
                font,
                _titleSizePt,
                _titleColor,
                x,
                _text.CentredBaseline(font, _titleSizePt, centre)));
        }
    }

    // --------------------------------------------------------- report plumbing ---

    /// <summary>§4 step 8's data-label arm: nothing is drawn and the file asked for something.</summary>
    private void ReportDataLabels(BarPlot plot)
    {
        if (Requested(plot.Plot.Labels))
        {
            RecordDataLabels();
            return;
        }

        foreach (ChartSeries series in plot.Plot.Series)
        {
            if (Requested(series.Labels))
            {
                RecordDataLabels();
                return;
            }
        }

        static bool Requested(DataLabels? labels) => labels is { Deleted: false };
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
    /// reader sees is the strongest claim the renderer made about that construct.
    /// </remarks>
    private void Record(ChartConstruct construct, FeatureStatus status, string? detail = null)
    {
        if (_occurrences.TryGetValue(construct, out Occurrence existing) && Rank(existing.Status) >= Rank(status))
        {
            return;
        }

        _occurrences[construct] = new Occurrence(status, detail);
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

/// <summary>The chosen plot, as §3.1 needs it.</summary>
/// <param name="Plot">The model element.</param>
/// <param name="Transposed"><c>barDir=bar</c>: §3.1's identical maths on the transposed axes.</param>
/// <param name="Stacked">§3.1's stacked arm — the frame draws and the series do not.</param>
/// <param name="CategoryCount">§2's <c>n</c>.</param>
internal sealed record BarPlot(ChartPlot Plot, bool Transposed, bool Stacked, int CategoryCount);

/// <summary>The axis pair §1 binds a plot to.</summary>
/// <param name="Value">The value axis, or <see langword="null"/> when the part declares none.</param>
/// <param name="Category">The category (or date) axis, or <see langword="null"/>.</param>
internal sealed record ChartAxes(ChartAxis? Value, ChartAxis? Category);
