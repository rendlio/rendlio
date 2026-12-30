using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.5's XY scatter over §4's pipeline: two value axes scaled per §5, points in document
/// <c>idx</c> order, the <c>c:scatterStyle</c> matrix, §6's runs and §8's markers.
/// </summary>
/// <remarks>
/// <para>
/// <b>The same plan/paint split as §3.1's bars.</b> Every report entry a scatter series owes — W4009
/// for an x §3.5 reads as ordinals, W4004 for a smooth style, W4014 for a symbol §8 does not know,
/// the readings <c>OPEN-39</c> records — is written while the series is read, and the paint methods
/// only turn what was decided into ops. The two exceptions are the vertex hold of
/// <c>OPEN-39</c>(j) and the zero-marker thinning of <c>OPEN-39</c>(l), which need the plot
/// rectangle and are recorded where they bite, still inside <see cref="ChartRenderer.Plan"/>.
/// </para>
/// <para>
/// <b>Nothing here needs trigonometry.</b> A point is §3's <c>x(v)</c>/<c>y(v)</c> on two linear
/// scales and §8's markers are axis-aligned polygons and the fixed-<c>k</c> circle
/// (<see cref="MarkerGeometry"/>). The goldens are asserted byte-identical on the Linux leg.
/// </para>
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail §3.5's M1S smooth arm carries for a smooth <c>c:scatterStyle</c>.</summary>
    private const string SmoothStyleDetail =
        "A smooth scatter style (smooth, smoothMarker) is drawn through the same points with straight "
        + "segments at this milestone; FS-05 §3.6's curve is M4 (FS-05 §3.5, W4004).";

    /// <summary>The detail §3.5's M1S smooth arm carries for a series' own <c>c:smooth</c>.</summary>
    private const string SeriesSmoothDetail =
        "A scatter series states c:smooth val=\"1\" and is drawn with straight segments at this "
        + "milestone; FS-05 §3.6's curve is M4 (FS-05 §3.5, W4004).";

    /// <summary>The detail §3.5's ordinal fallback carries.</summary>
    private const string OrdinalXDetail =
        "A scatter series' x values are not a numeric cache — a string cache, a multi-level one, a "
        + "reference with no cache, or no c:xVal at all — so its points are placed at the ordinals "
        + "1 to n instead (FS-05 §3.5, W4009).";

    /// <summary>The detail a scatter on a category or date x axis carries — OPEN-39(g).</summary>
    private const string CategoryXAxisDetail =
        "This scatter plot's horizontal axis is a category or date axis, and FS-05 §3.5 scales a "
        + "scatter's x on a value axis and states no rule for the pairing. Its points are placed at the "
        + "ordinals 1 to n, by analogy with §3.5's rule for a string c:xVal, and the axis is drawn as "
        + "a value axis over them (FS-05 OPEN-39).";

    /// <summary>The detail a scatter on a category or date y axis carries — OPEN-39(r).</summary>
    private const string CategoryYAxisDetail =
        "This scatter plot's vertical axis is a category or date axis, and FS-05 §3.5 scales a "
        + "scatter's y on a value axis and states no rule for the pairing. The y values are plotted on "
        + "a value scale and the axis is drawn as a value axis (FS-05 OPEN-39).";

    /// <summary>The detail an out-of-vocabulary <c>c:scatterStyle</c> carries — OPEN-39(c).</summary>
    private const string UnknownScatterStyleDetail =
        "The plot's c:scatterStyle names a style outside FS-05 §3.5's six, so it is drawn as "
        + "'marker' — the default ECMA-376 gives the attribute — with markers and no line "
        + "(FS-05 OPEN-39).";

    /// <summary>The detail a marker under a style that draws none carries — OPEN-39(d).</summary>
    private const string StyleDrawsNoMarkersDetail =
        "A series states a marker, but its plot's c:scatterStyle (line or smooth) draws none, and "
        + "FS-05 §3.5 lets the style decide; the marker is not drawn (FS-05 OPEN-39).";

    /// <summary>The detail a point's own line styling carries — OPEN-39(n).</summary>
    private const string ScatterPointLineDetail =
        "A data point (c:dPt) restyles the series' line through its own c:spPr. FS-05 states no rule "
        + "for which segment that styles, so the line is drawn in the series' stroke throughout "
        + "(FS-05 OPEN-39).";

    /// <summary>The detail §7's varyColors arm carries on a scatter plot — OPEN-39(m).</summary>
    private const string ScatterVaryColorsDetail =
        "This single-series scatter plot states c:varyColors val=\"1\", for which FS-05 §7 colours "
        + "each point from the cycle and §9 gives the legend one entry per category; a scatter has no "
        + "categories. The series is drawn in its own colour throughout and its legend keeps one "
        + "entry (FS-05 OPEN-39).";

    /// <summary>The detail a held scatter vertex carries — OPEN-39(j).</summary>
    private const string ScatterVertexClampedDetail =
        "A plotted value lies more than a million plot extents outside its axis, so its point is held "
        + "there rather than placed where §3's mapping puts it; the segments to it leave the plot "
        + "within a millionth of the plot of where they would have (FS-05 §3.5, OPEN-39).";

    /// <summary>The detail the substituted-zero marker thinning carries — OPEN-39(l).</summary>
    private const string ScatterZeroMarkersThinnedDetail =
        "Blanks are shown as zero (FS-05 §6) on a scatter whose x is the ordinal 1 to n, and more "
        + "substituted points share the axis than it has points of length, so their markers are drawn "
        + "at every n-th ordinal — two markers closer than a point are one. The cached points' own "
        + "markers are all drawn (FS-05 OPEN-39).";

    /// <summary>§4 steps 1–8 for §3.5's scatter plots.</summary>
    private void BuildScatter(PlotGroup group)
    {
        ScatterAxes axes = ResolveScatterAxes(group);
        IReadOnlyList<ScatterPlot> plots = ReadScatterSeries(group, axes);
        IReadOnlyList<PlottedSeries> series = [.. plots.SelectMany(static plot => plot.Series)];
        var pair = new ChartAxes(axes.Y, axes.X);

        // §3.5: "Both axes are value axes scaled per §5 including its step-3 include-zero" — the
        // same steps 1–8 bars take, once per axis, over that axis's own values.
        ValueScale xScale = BuildScale(axes.X, series.SelectMany(static one => one.Scatter!.PlottedX));
        ValueScale yScale = BuildScale(axes.Y, series.SelectMany(static one => one.Scatter!.PlottedY));
        string[] xLabels = ValueLabels(ScatterFormatCode(axes.X, horizontal: true, plots, axes.OrdinalX), xScale);
        string[] yLabels = ValueLabels(ScatterFormatCode(axes.Y, horizontal: false, plots, axes.OrdinalX), yScale);

        // §4 steps 1–5, as for §3.1 — the scales first, because step 4's bands are the labels' sizes.
        IrRect inner = PaintFrameAndInner();
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(
            inner,
            [.. series.Select(static one => new LegendItem(one.Name, one.Color, one.Line))]);
        IrRect body = legend?.Remaining ?? inner;

        // The pair takes the bands the other families' pair takes: the vertical axis's labels on the
        // left, the horizontal axis's below. A scatter has no category label to measure.
        IrRect plotRect = ReserveAxes(body, transposed: false, pair, CategoryLabels.None, yLabels);
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            ReportNoPlotRoom();
        }

        // §4 steps 6–8, in §4 step 7's paint order. The chart fill and border are already down.
        PaintPlotFill(plotRect);
        PaintScatterGridlines(plotRect, axes, xScale, yScale);
        PaintScatterSeries(plotRect, plots, xScale, yScale);
        PaintScatterAxes(plotRect, axes, xScale, yScale, xLabels, yLabels);
        PaintTitle(inner);
        PaintLegend(legend);
        ReportDataLabels(group.Members.Select(static member => member.Plot));
    }

    // ------------------------------------------------------------------ axes ---

    /// <summary>
    /// The two axes §1 binds the scatter plots to: the first <c>c:axId</c> names the horizontal axis
    /// and the second the vertical — FS-05 <c>OPEN-39</c>(f).
    /// </summary>
    /// <remarks>
    /// <b>Order, not <c>c:axPos</c>.</b> <c>CT_ScatterChart</c> names two axes and neither §3.5 nor
    /// ECMA-376 says which is x. <c>c:axPos</c> would, but a pair can state one position twice, and
    /// §3.1's bars do not consult it either. Every scatter part this project has read writes its x
    /// axis first — beside a category axis's pair, which is always written category-first, that is
    /// the same order.
    /// </remarks>
    private ScatterAxes ResolveScatterAxes(PlotGroup group)
    {
        ChartPlot first = group.Primary.Plot;
        ChartAxis? x = AxisNamed(first, 0);
        ChartAxis? y = AxisNamed(first, 1);

        // A pair that names one axis twice has one axis, and it is the horizontal one.
        if (ReferenceEquals(x, y))
        {
            y = null;
        }

        ReportSecondaryGroup();

        bool ordinalX = x is { Kind: not AxisKind.Value };
        if (x is not null)
        {
            RecordScatterAxis(x, horizontal: true);
        }

        if (y is not null)
        {
            RecordScatterAxis(y, horizontal: false);
        }

        RecordAxisFurniture(x, y);
        return new ScatterAxes(x, y, ordinalX);
    }

    /// <summary>The axis the plot's <paramref name="position"/>-th <c>c:axId</c> names, or <see langword="null"/>.</summary>
    private ChartAxis? AxisNamed(ChartPlot plot, int position)
    {
        if (plot.AxisIds.Count <= position)
        {
            return null;
        }

        uint id = plot.AxisIds[position];
        foreach (ChartAxis axis in _chart.PlotArea.Axes)
        {
            if (axis.Id == id)
            {
                return axis;
            }
        }

        return null;
    }

    /// <summary>One of a scatter's two axes: a value axis as §3.5 means, or the pairing OPEN-39 reads.</summary>
    private void RecordScatterAxis(ChartAxis axis, bool horizontal)
    {
        if (axis.Kind == AxisKind.Value)
        {
            RecordValueAxis(axis);
            return;
        }

        string detail = horizontal ? CategoryXAxisDetail : CategoryYAxisDetail;
        Record(
            axis.Kind == AxisKind.Date ? ChartConstruct.DateAxis : ChartConstruct.AxisCategory,
            FeatureStatus.Approximated,
            detail);
        Record(ChartConstruct.Scatter, FeatureStatus.Approximated, detail);

        if (axis.NumberFormat is not null)
        {
            Record(ChartConstruct.AxisNumberFormat, FeatureStatus.Rendered);
        }

        // §5.2's M1S arm, as §3.1's bars raise it: the date axis is not drawn as a time scale.
        if (axis.Kind == AxisKind.Date)
        {
            Warn(ChartWarnings.DateAxisTreatedAsCategory, []);
        }
    }

    /// <summary>
    /// §5's axis number-format rule for one of a scatter's axes: the x axis reads the drawn series'
    /// <c>c:xVal</c> caches and the y axis their <c>c:yVal</c> — FS-05 <c>OPEN-39</c>(q).
    /// </summary>
    /// <remarks>
    /// A cache whose values §3.5 turned into ordinals plotted none of them, so it contributes no
    /// format: an ordinal x is a count, not the string the cell held.
    /// </remarks>
    private static string? ScatterFormatCode(
        ChartAxis? axis,
        bool horizontal,
        IReadOnlyList<ScatterPlot> plots,
        bool ordinalX)
    {
        IEnumerable<ChartSeries> series = plots.SelectMany(static plot => plot.Plot.Series);
        IEnumerable<DataRef?> caches = horizontal
            ? ordinalX
                ? []
                : series.Select(static one => one.XValues).Where(PlottedData.IsNumericX)
            : series.Select(static one => one.YValues);

        return AxisFormatCode(axis, caches);
    }

    // ---------------------------------------------------------------- series ---

    /// <summary>
    /// §2's extraction, §3.5's style and §7/§8's look, over every planned scatter plot's series in
    /// document order.
    /// </summary>
    /// <remarks>
    /// <b>§7's <c>j</c> counts every <c>c:ser</c> in the plot area, in document order — FS-05
    /// <c>OPEN-39</c>(s).</b> §7 indexes the cycle by "series index" and §8's <c>auto</c> cycle too,
    /// and neither says what the index is across several chart-type children. For a chart with one
    /// <c>c:scatterChart</c> it is the series' position in it.
    /// </remarks>
    private List<ScatterPlot> ReadScatterSeries(PlotGroup group, ScatterAxes axes)
    {
        var positions = new Dictionary<ChartSeries, int>(ReferenceEqualityComparer.Instance);
        foreach (ChartSeries one in _chart.PlotArea.Plots.SelectMany(static plot => plot.Series))
        {
            positions.TryAdd(one, positions.Count);
        }

        var plots = new List<ScatterPlot>(group.Members.Count);
        foreach (PlannedPlot member in group.Members)
        {
            ChartPlot plot = member.Plot;
            ScatterDraws style = StyleOf(plot);

            // §3.5's M1S arm: a smooth style is drawn straight, W4004 once for the plot that asks.
            if (style.Smooth)
            {
                Warn(ChartWarnings.SmoothRenderedStraight, []);
                Record(ChartConstruct.Smooth, FeatureStatus.Approximated, SmoothStyleDetail);
            }

            if (plot.VaryColors == true && plot.Series.Count == 1)
            {
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, ScatterVaryColorsDetail);
            }

            var series = new List<PlottedSeries>(plot.Series.Count);
            foreach (ChartSeries one in plot.Series)
            {
                series.Add(ReadOneScatterSeries(member, style, one, positions[one], axes.OrdinalX));
            }

            plots.Add(new ScatterPlot(plot, series));
        }

        return plots;
    }

    /// <summary>
    /// What one plot's <c>c:scatterStyle</c> draws — §3.5's matrix, with ECMA-376 §21.2.3.40 for
    /// the half of it §3.5 does not spell out.
    /// </summary>
    /// <remarks>
    /// <para>
    /// §3.5: "<c>marker</c>/<c>none</c> → markers only; <c>lineMarker</c> → line + markers; <c>line</c>
    /// → line only; <c>smooth</c>/<c>smoothMarker</c> → the curve of §3.6", which this milestone draws
    /// straight with W4004. <b><c>none</c> is drawn as §3.5 reads</b>, markers and no line — and
    /// ECMA-376 defines it as "not … connected with straight lines and markers shall not be drawn",
    /// which is FS-05 <c>OPEN-39</c>(a): the section is the requirement and the disagreement is a row,
    /// not a fix. <b>Which smooth style draws markers</b> §3.5 does not say; ECMA-376 states markers
    /// for <c>smoothMarker</c> and none for <c>smooth</c>, the same pairing as <c>line</c>/
    /// <c>lineMarker</c> (<c>OPEN-39</c>(b)).
    /// </para>
    /// <para>
    /// <b>An absent style is <c>marker</c>.</b> <c>CT_ScatterChart</c> requires the element and gives
    /// its <c>@val</c> the default <c>marker</c>; the model carries an absent attribute and an absent
    /// element alike, and both read as that default. A token outside the six is drawn as the same
    /// default and reported (<c>OPEN-39</c>(c)).
    /// </para>
    /// </remarks>
    private ScatterDraws StyleOf(ChartPlot plot)
    {
        switch (plot.ScatterStyle)
        {
            case ScatterStyle.Line:
                return new ScatterDraws(Line: true, Markers: false, Smooth: false);
            case ScatterStyle.LineMarker:
                return new ScatterDraws(Line: true, Markers: true, Smooth: false);
            case ScatterStyle.Smooth:
                return new ScatterDraws(Line: true, Markers: false, Smooth: true);
            case ScatterStyle.SmoothMarker:
                return new ScatterDraws(Line: true, Markers: true, Smooth: true);
            case ScatterStyle.Marker or ScatterStyle.None or null:
                return new ScatterDraws(Line: false, Markers: true, Smooth: false);
            default:
                Record(ChartConstruct.Scatter, FeatureStatus.Approximated, UnknownScatterStyleDetail);
                return new ScatterDraws(Line: false, Markers: true, Smooth: false);
        }
    }

    /// <summary>
    /// One scatter series: §2's values, §3.5's x and y, §7's colour, its stroke and its markers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The series colour is the line's.</b> DrawingML draws a line with its <c>a:ln</c>, so a colour
    /// the series' <c>c:spPr/a:ln</c> states is the colour the polyline, its legend sample and — by
    /// §7's "marker fill = line colour" — its markers take. A series that states none falls back to
    /// §7's own "explicit <c>c:spPr</c> solidFill overrides", and then to the cycle.
    /// </para>
    /// <para>
    /// <b>The style decides whether, the series decides how</b> (FS-05 <c>OPEN-39</c>(d)). A style
    /// that draws a line draws it in the series' stroke unless the series' <c>a:ln</c> states
    /// <c>a:noFill</c> — a markers-only scatter is commonly written exactly so, as a line style with
    /// its line switched off. A style that draws markers draws each point's §8 marker unless its
    /// symbol is <c>none</c>, and a series with no <c>c:marker</c> at all draws §8's cycle
    /// (<c>OPEN-39</c>(e)).
    /// </para>
    /// </remarks>
    private PlottedSeries ReadOneScatterSeries(
        PlannedPlot member,
        ScatterDraws style,
        ChartSeries one,
        int index,
        bool ordinalAxis)
    {
        string name = one.Name ?? PlottedData.FallbackName(index);

        // §2's no-data arm: the y cache is the value cache (PlottedData.ScatterPoints' remarks).
        bool hasCache = one.YValues is { HasCache: true };
        if (!hasCache)
        {
            Warn(ChartWarnings.SeriesHasNoCache, [name]);
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, NoCacheDetail);
        }

        ScatterValues values = PlottedData.ScatterPoints(one.XValues, one.YValues, Blanks, ordinalAxis);

        // §3.5's ordinal fallback, W4009 once per series. A series on a category x axis takes the
        // ordinals whatever its cache holds and the axis's own entry says so; W4009 is for x data
        // that is not numbers, which is what its template names.
        if (hasCache && !PlottedData.IsNumericX(one.XValues))
        {
            Warn(ChartWarnings.CategoriesCoercedToOrdinals, []);
            Record(ChartConstruct.Scatter, FeatureStatus.Approximated, OrdinalXDetail);
        }

        Rgba color = one.Line is { NoLine: false, Color: { } stated } ? stated : SeriesColor(index, one.Fill);
        LineStroke? stroke = style.Line && one.Line is not { NoLine: true }
            ? new LineStroke(color, Width(one.Line?.WidthPt, ChartDefaults.SeriesLineWidthPt))
            : null;

        SeriesMarker? marker = null;
        var points = new Dictionary<int, SeriesMarker?>();
        bool restyled = false;

        if (style.Markers)
        {
            WarnUnknownSymbol(one.Marker?.Symbol);
            WarnNonSolidFill(one.Marker?.Fill);
            marker = ResolveMarker(one.Marker, own: null, pointFill: null, index, color, absentDraws: true);
        }

        foreach (DataPoint point in one.Points)
        {
            if (point.Idx is not { } idx || idx < 0)
            {
                continue;
            }

            restyled |= Restyles(point.Line, stroke);

            if (!style.Markers || (point.Marker is null && point.Fill is null))
            {
                continue;
            }

            WarnUnknownSymbol(point.Marker?.Symbol);
            WarnNonSolidFill(point.Marker?.Fill ?? point.Fill);
            points[idx] = ResolveMarker(one.Marker, point.Marker, point.Fill, index, color, absentDraws: true);
        }

        if (marker is not null || points.Values.Any(static point => point is not null))
        {
            Record(ChartConstruct.Markers, FeatureStatus.Rendered);
        }

        if (!style.Markers && StatesMarkers(one))
        {
            Record(ChartConstruct.Markers, FeatureStatus.Approximated, StyleDrawsNoMarkersDetail);
        }

        // §3.5's M1S arm for the series' own flag, once per series, unless the plot's style already
        // said the same thing for every series in it.
        if (one.Smooth == true && !style.Smooth)
        {
            Warn(ChartWarnings.SmoothRenderedStraight, []);
            Record(ChartConstruct.Smooth, FeatureStatus.Approximated, SeriesSmoothDetail);
        }

        if (restyled)
        {
            Record(ChartConstruct.Scatter, FeatureStatus.Approximated, ScatterPointLineDetail);
        }

        ReportSeriesDecorations(member, one);

        return new PlottedSeries(index, name, SeriesValues.None, color, Outline: null, hasCache)
        {
            Line = new LineLook(stroke, marker, points),
            Scatter = values,
        };
    }

    // ------------------------------------------------------------- §4 step 6 ---

    /// <summary>§5's major gridlines on either axis: one line across the plot at every tick.</summary>
    private void PaintScatterGridlines(IrRect plotRect, ScatterAxes axes, ValueScale xScale, ValueScale yScale)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        if (axes.X is { MajorGridlines: true })
        {
            PaintValueGridlines(plotRect, horizontalAxis: true, xScale);
        }

        if (axes.Y is { MajorGridlines: true })
        {
            PaintValueGridlines(plotRect, horizontalAxis: false, yScale);
        }
    }

    // ------------------------------------------------------------- §4 step 7 ---

    /// <summary>
    /// §3.5 for every planned scatter plot: per series in document order, its polylines and then its
    /// markers, all inside §4 step 7's <c>save</c>/<c>clipRect</c>/<c>restore</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Markers after the polyline of the same series</b>, and series in document order, so a later
    /// series' line paints over an earlier series' markers — §4 step 7's "series (document order)".
    /// </para>
    /// <para>
    /// <b>Points in <c>idx</c> order.</b> §3.5's "points sorted by document idx (not by x)" is what a
    /// polyline through x values that double back draws: a line that doubles back with them.
    /// </para>
    /// </remarks>
    private void PaintScatterSeries(
        IrRect plotRect,
        IReadOnlyList<ScatterPlot> plots,
        ValueScale xScale,
        ValueScale yScale)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        bool clamped = false;
        bool thinned = false;
        var body = new List<IrOp>();

        double X(double value) => plotRect.X + (Held(xScale.Position(value)) * plotRect.W);

        double Y(double value) => plotRect.Y + plotRect.H - (Held(yScale.Position(value)) * plotRect.H);

        double Held(double fraction)
        {
            // A NaN fraction is a value the scale cannot place at all; Position() divides by a span
            // Create() guarantees finite, so this is the comparison that keeps the guard total.
            double held = double.IsNaN(fraction)
                ? 0.0
                : Math.Clamp(fraction, -ChartDefaults.ScatterVertexReach, 1.0 + ChartDefaults.ScatterVertexReach);

            clamped |= !held.Equals(fraction);
            return held;
        }

        foreach (ScatterPlot plot in plots)
        {
            foreach (PlottedSeries one in plot.Series)
            {
                if (!one.HasCache || one.Scatter is not { } values || one.Line is not { } look)
                {
                    continue;
                }

                if (look.Stroke is { } stroke)
                {
                    foreach (List<IrPathSeg> run in ScatterRuns(values, X, Y))
                    {
                        body.Add(new IrStrokePathOp(run, stroke.Color.Value, stroke.WidthPt));
                    }
                }

                if (look.Marker is null && look.PointMarkers.Count == 0)
                {
                    continue;
                }

                foreach ((int idx, double x, double y) in values.Points)
                {
                    DrawMarker(look, idx, X(x), Y(y), body);
                }

                if (values.HasOrdinalZeros)
                {
                    thinned |= DrawOrdinalZeroMarkers(plotRect, xScale, values, look, X, Y, body);
                }
            }
        }

        if (clamped)
        {
            Record(ChartConstruct.Scatter, FeatureStatus.Approximated, ScatterVertexClampedDetail);
        }

        if (thinned)
        {
            Record(ChartConstruct.Markers, FeatureStatus.Approximated, ScatterZeroMarkersThinnedDetail);
        }

        if (body.Count == 0)
        {
            return;
        }

        _ops.Add(new IrSaveOp());
        _ops.Add(new IrClipRectOp(plotRect));
        _ops.AddRange(body);
        _ops.Add(new IrRestoreOp());
    }

    /// <summary>The marker one point draws: its <c>c:dPt</c>'s, or the series'.</summary>
    private static void DrawMarker(LineLook look, int idx, double x, double y, List<IrOp> body)
    {
        SeriesMarker? marker = look.PointMarkers.TryGetValue(idx, out SeriesMarker? own) ? own : look.Marker;
        if (marker is not null)
        {
            MarkerGeometry.Draw(marker.Symbol, x, y, marker.SizePt, marker.Paint, body);
        }
    }

    /// <summary>
    /// The markers of §6's substituted zeros over an ordinal x, on every n-th ordinal where n keeps
    /// two of them at least a point apart — FS-05 <c>OPEN-39</c>(l).
    /// </summary>
    /// <returns>Whether the step was coarser than one, so that some substituted point drew no marker.</returns>
    /// <remarks>
    /// Bounded by the plot's width rather than by the declared <c>c:ptCount</c>: the substituted
    /// points are evenly spaced, one ordinal apart, and the walk visits one in every <c>step</c> of
    /// them while the explicit points are skipped by a cursor over the list that holds them.
    /// </remarks>
    private static bool DrawOrdinalZeroMarkers(
        IrRect plotRect,
        ValueScale xScale,
        ScatterValues values,
        LineLook look,
        Func<double, double> x,
        Func<double, double> y,
        List<IrOp> body)
    {
        // One ordinal along the axis, in points: the plot's width over the scale's span.
        double pitch = Math.Abs(plotRect.W / (xScale.Max - xScale.Min));
        long step = double.IsFinite(pitch) && pitch >= 1.0
            ? 1
            : double.IsFinite(pitch) && pitch > 0.0
                ? (long)Math.Ceiling(1.0 / pitch)
                : Math.Max(1L, values.Count);

        IReadOnlyList<(int Idx, double X, double Y)> points = values.Points;
        int cursor = 0;
        double zero = y(0.0);

        for (long idx = 0; idx < values.Count; idx += step)
        {
            while (cursor < points.Count && points[cursor].Idx < idx)
            {
                cursor++;
            }

            if (cursor < points.Count && points[cursor].Idx == idx)
            {
                continue;
            }

            DrawMarker(look, (int)Math.Min(idx, int.MaxValue), x(idx + 1.0), zero, body);
        }

        return step > 1;
    }

    /// <summary>
    /// §6's runs for one scatter series, each already a path: <c>M</c> then one <c>L</c> per further
    /// vertex, and only for runs of two vertices or more.
    /// </summary>
    /// <remarks>
    /// <c>gap</c> breaks the polyline wherever an <c>idx</c> between two plotted points is blank, and
    /// a run of one draws no segment — its marker still draws, because §8's markers are per plotted
    /// point. <c>span</c> joins the plotted neighbours across every blank, so a series is one run.
    /// <c>zero</c> over a numeric x has its substitutions in the list and breaks only where an x is
    /// blank; over an ordinal x every <c>idx</c> is plotted, so a series is one run, and a stretch of
    /// substituted zeros is a straight line at <c>y(0)</c> whose two ends alone are written — the
    /// ones between are collinear with them and change nothing a stroke draws (<c>OPEN-39</c>(l)).
    /// </remarks>
    private IEnumerable<List<IrPathSeg>> ScatterRuns(
        ScatterValues values,
        Func<double, double> x,
        Func<double, double> y)
    {
        IReadOnlyList<(int Idx, double X, double Y)> points = values.Points;

        if (values.HasOrdinalZeros)
        {
            var whole = new List<IrPathSeg>();
            long next = 0;
            foreach ((int idx, double px, double py) in points)
            {
                AddZeros(whole, next, idx - 1L);
                Add(whole, x(px), y(py));
                next = idx + 1L;
            }

            AddZeros(whole, next, values.Count - 1);
            if (whole.Count >= 2)
            {
                yield return whole;
            }

            yield break;
        }

        bool span = Blanks == DisplayBlanks.Span;
        var run = new List<IrPathSeg>();
        int previous = -1;

        foreach ((int idx, double px, double py) in points)
        {
            if (!span && run.Count > 0 && idx != previous + 1)
            {
                if (run.Count >= 2)
                {
                    yield return run;
                }

                run = [];
            }

            Add(run, x(px), y(py));
            previous = idx;
        }

        if (run.Count >= 2)
        {
            yield return run;
        }

        void AddZeros(List<IrPathSeg> path, long from, long to)
        {
            if (to < from)
            {
                return;
            }

            Add(path, x(from + 1.0), y(0.0));
            if (to > from)
            {
                Add(path, x(to + 1.0), y(0.0));
            }
        }

        static void Add(List<IrPathSeg> path, double px, double py) =>
            path.Add(new IrPathSeg(path.Count == 0 ? 'M' : 'L', [px, py]));
    }

    // ------------------------------------------------------- §5's furniture ---

    /// <summary>
    /// §5's two value axes: lines, ticks, labels and titles, after the series — FS-05
    /// <c>OPEN-39</c>(i).
    /// </summary>
    /// <remarks>
    /// §5 places an axis line "at the value-axis zero crossing (crosses autoZero; if 0 outside
    /// [axisMin,axisMax], the edge nearest zero)" for a category axis and states nothing for two value
    /// axes; the same rule is read both ways, which is what clamping zero onto the crossed scale is.
    /// The labels stay in the band §4 step 4 reserved at the plot's edge, as §5 keeps an interior
    /// category axis's labels there.
    /// </remarks>
    private void PaintScatterAxes(
        IrRect plotRect,
        ScatterAxes axes,
        ValueScale xScale,
        ValueScale yScale,
        IReadOnlyList<string> xLabels,
        IReadOnlyList<string> yLabels)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        AxisText title = AxisTitleTextOf();
        if (axes.X is { Deleted: false } horizontal)
        {
            double lineAt = ValuePosition(plotRect, transposed: false, yScale, Clamp(0.0, yScale));
            PaintValueAxis(plotRect, horizontal: true, horizontal, xScale, xLabels, lineAt);
            PaintAxisTitle(plotRect, transposed: false, _categoryTitle, onValueAxis: false, title.Font, title.SizePt, title.Color);
        }

        if (axes.Y is { Deleted: false } vertical)
        {
            double lineAt = ValuePosition(plotRect, transposed: true, xScale, Clamp(0.0, xScale));
            PaintValueAxis(plotRect, horizontal: false, vertical, yScale, yLabels, lineAt);
            PaintAxisTitle(plotRect, transposed: false, _valueTitle, onValueAxis: true, title.Font, title.SizePt, title.Color);
        }
    }
}

/// <summary>What one <c>c:scatterStyle</c> draws.</summary>
/// <param name="Line">Whether the points are joined by a polyline.</param>
/// <param name="Markers">Whether each point draws its §8 marker.</param>
/// <param name="Smooth">Whether the line is §3.6's curve — drawn straight at this milestone, W4004.</param>
internal readonly record struct ScatterDraws(bool Line, bool Markers, bool Smooth);

/// <summary>The two axes §1 binds a scatter plot to.</summary>
/// <param name="X">The horizontal axis — the pair's first, or <see langword="null"/>.</param>
/// <param name="Y">The vertical axis — the pair's second, or <see langword="null"/>.</param>
/// <param name="OrdinalX">
/// Whether <paramref name="X"/> is a category or date axis, on which every series' x is the ordinal
/// <c>1 … n</c> (FS-05 <c>OPEN-39</c>(g)).
/// </param>
internal sealed record ScatterAxes(ChartAxis? X, ChartAxis? Y, bool OrdinalX);

/// <summary>One planned scatter plot and its series, as §3.5 plots them.</summary>
/// <param name="Plot">The model element.</param>
/// <param name="Series">Its series, in document order.</param>
internal sealed record ScatterPlot(ChartPlot Plot, IReadOnlyList<PlottedSeries> Series);
