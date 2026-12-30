using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// §3.2's line family: the series' stroke and markers decided at plan time, and the polylines §6's
/// blank rules cut them into.
/// </summary>
/// <remarks>
/// <para>
/// <b>The same plan/paint split as §3.1's bars.</b> Every report entry a line series owes — W4004 for
/// a smoothed one, W4014 for a symbol §8 does not know, the deviations <c>OPEN-33</c>–<c>OPEN-35</c>
/// record — is written by <see cref="ReadLineSeries"/> while the series is read, and
/// <see cref="PaintLines"/> only turns what was decided into ops. The one exception is the vertex
/// clamp of <c>OPEN-35</c>(i), which needs the plot rectangle and is recorded where it bites, still
/// inside <see cref="ChartRenderer.Plan"/>.
/// </para>
/// <para>
/// <b>Nothing here needs trigonometry.</b> A vertex is §3.2's <c>x_i = P.left + (i + 0.5)·S</c> and
/// §3's <c>y(v)</c>; §8's markers are axis-aligned polygons and the fixed-<c>k</c> circle
/// (<see cref="MarkerGeometry"/>). The goldens are asserted byte-identical on the Linux leg.
/// </para>
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail §8's unknown-symbol arm carries.</summary>
    private const string UnknownSymbolDetail =
        "A marker names a symbol outside FS-05 §8's vocabulary, so it is drawn as a circle "
        + "(FS-05 §8, W4014).";

    /// <summary>The detail a point's own line styling carries — OPEN-35(e).</summary>
    private const string PointLineDetail =
        "A data point (c:dPt) restyles the line through its own c:spPr. FS-05 states no rule for "
        + "which segment that styles, so the line is drawn in the series' stroke throughout "
        + "(FS-05 OPEN-35).";

    /// <summary>The detail §7's varyColors arm carries on a line plot — OPEN-35(k).</summary>
    private const string LineVaryColorsDetail =
        "This single-series line plot states c:varyColors val=\"1\", for which FS-05 §7 colours "
        + "each point from the cycle and §9 gives the legend one entry per category. FS-05 states no "
        + "rule for the line's segments under it, so the series is drawn in its own colour "
        + "throughout and its legend keeps one entry (FS-05 OPEN-35).";

    /// <summary>The detail the substituted-zero marker thinning carries — OPEN-35(h).</summary>
    private const string ZeroMarkersThinnedDetail =
        "Blanks are shown as zero (FS-05 §6) on an axis with more category slots than it has "
        + "points of length, so the markers of the substituted zeros are drawn at every n-th slot "
        + "rather than at every one — two markers closer than a point are one. The cached points' "
        + "own markers are all drawn (FS-05 OPEN-35).";

    /// <summary>The detail a clamped line vertex carries — OPEN-35(i).</summary>
    private const string VertexClampedDetail =
        "A plotted value lies more than a million plot heights outside the value axis, so its "
        + "vertex is held there rather than placed where y(v) puts it; the segments to it leave the "
        + "plot within a ten-thousandth of a point of where they would have (FS-05 §3.2, OPEN-35).";

    /// <summary>
    /// One line series: §2's values, §7's colour, §3.2's stroke and smooth arm, §8's markers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The series colour is the line's.</b> DrawingML draws a line with its <c>a:ln</c>, so a colour
    /// the series' <c>c:spPr/a:ln</c> states is the colour the polyline, its legend sample and — by
    /// §7's "marker fill = line colour" — its markers take. A series that states none falls back to
    /// §7's own "explicit <c>c:spPr</c> solidFill overrides", and then to the cycle. The
    /// <c>a:ln</c>'s width and its <c>a:noFill</c> are honoured the way §3.1 honours a bar's explicit
    /// outline; FS-05 <c>OPEN-35</c>(d) records that §3.2 does not state it.
    /// </para>
    /// <para>
    /// <b>A marker draws where a <c>c:marker</c> is present</b> — on the series, or on the
    /// <c>c:dPt</c> of the point — or where the plot's own show-markers flag is set, which is how Excel
    /// 2007 and Excel's object model write a line chart with markers (measured, FS-05 §3.2). A point's own
    /// <c>c:marker</c> overrides the series' field by field: a symbol, a size or a paint it does not state
    /// is the series' (FS-05 <c>OPEN-35</c>(e)).
    /// </para>
    /// </remarks>
    private PlottedSeries ReadLineSeries(PlannedPlot member, ChartSeries one, int index, int categoryCount)
    {
        bool hasCache = ReadCache(one, index);
        Rgba color = LineSeriesColor(index, one);

        LineStroke? stroke = one.Line is { NoLine: true }
            ? null
            : new LineStroke(color, Width(one.Line?.WidthPt, SeriesLineWidthPt));

        WarnUnknownSymbol(one.Marker?.Symbol);
        WarnNonSolidFill(one.Marker?.Fill);

        // The plot's show-markers flag draws §8's cycle on every series that states no marker of its own.
        bool flagged = member.Plot.ShowMarker == true;
        SeriesMarker? marker = ResolveMarker(one.Marker, own: null, pointFill: null, index, color, absentDraws: flagged);

        var points = new Dictionary<int, SeriesMarker?>();
        bool restyled = false;
        foreach (DataPoint point in one.Points)
        {
            if (point.Idx is not { } slot || slot < 0 || slot >= categoryCount)
            {
                continue;
            }

            restyled |= Restyles(point.Line, stroke);

            if (point.Marker is null && point.Fill is null)
            {
                continue;
            }

            WarnUnknownSymbol(point.Marker?.Symbol);
            WarnNonSolidFill(point.Marker?.Fill ?? point.Fill);
            points[slot] = ResolveMarker(one.Marker, point.Marker, point.Fill, index, color, absentDraws: flagged);
        }

        bool anyMarker = marker is not null || points.Values.Any(static point => point is not null);
        if (member.Stacked)
        {
            // §3.2's stacked arm: the series are not drawn, so neither is anything that rides on
            // them, and the stacked entry W4003 came with is the sentence.
            if (anyMarker)
            {
                Record(ChartConstruct.Markers, FeatureStatus.Unsupported, StackedDetail);
            }

            if (one.Smooth == true)
            {
                Record(ChartConstruct.Smooth, FeatureStatus.Unsupported, StackedDetail);
            }
        }
        else
        {
            if (anyMarker)
            {
                Record(ChartConstruct.Markers, FeatureStatus.Rendered);
            }

            if (Smoothed(member, one))
            {
                Record(ChartConstruct.Smooth, FeatureStatus.Rendered);
            }

            if (restyled)
            {
                Record(ChartConstruct.Line, FeatureStatus.Approximated, PointLineDetail);
            }

            if (member.Plot.VaryColors == true && member.Plot.Series.Count == 1)
            {
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, LineVaryColorsDetail);
            }
        }

        ReportSeriesDecorations(member, one);

        return new PlottedSeries(
            index,
            one.Name ?? PlottedData.FallbackName(index),
            PlottedData.Values(one.Values, categoryCount, Blanks),
            color,
            Outline: null,
            hasCache)
        {
            Line = new LineLook(stroke, marker, points) { Smooth = Smoothed(member, one) },
        };
    }

    /// <summary>
    /// Whether a line series is drawn as §3.6's curve: its own <c>c:smooth</c>, or the plot's where the
    /// series states none (FS-05 <c>OPEN-35</c>(g)).
    /// </summary>
    private static bool Smoothed(PlannedPlot member, ChartSeries one) => one.Smooth ?? member.Plot.Smooth == true;

    /// <summary>A stacked line plot's own <c>c:smooth</c>, which is not drawn any more than its series are.</summary>
    private void ReportPlotSmooth(PlannedPlot member)
    {
        if (member.Plot.Smooth == true && member.Stacked)
        {
            Record(ChartConstruct.Smooth, FeatureStatus.Unsupported, StackedDetail);
        }
    }

    /// <summary>
    /// §3.6: a run of straight segments as the uniform Catmull-Rom curve through the same points, one
    /// cubic Bézier per interval, the ends closed by reflection.
    /// </summary>
    /// <param name="run">The run, <c>M</c> then <c>L</c>s.</param>
    /// <returns>The curve; a run of two points is the straight line it already is.</returns>
    private static List<IrPathSeg> Curve(List<IrPathSeg> run)
    {
        if (run.Count < 3)
        {
            return run;
        }

        var curve = new List<IrPathSeg>(run.Count) { run[0] };
        for (int at = 0; at + 1 < run.Count; at++)
        {
            double[] from = run[at].Args;
            double[] to = run[at + 1].Args;
            double[] before = at > 0 ? run[at - 1].Args : [(2.0 * from[0]) - to[0], (2.0 * from[1]) - to[1]];
            double[] after = at + 2 < run.Count ? run[at + 2].Args : [(2.0 * to[0]) - from[0], (2.0 * to[1]) - from[1]];
            curve.Add(new IrPathSeg(
                'C',
                [
                    from[0] + ((to[0] - before[0]) / 6.0),
                    from[1] + ((to[1] - before[1]) / 6.0),
                    to[0] - ((after[0] - from[0]) / 6.0),
                    to[1] - ((after[1] - from[1]) / 6.0),
                    to[0],
                    to[1],
                ]));
        }

        return curve;
    }

    /// <summary>§8: a marker's side when nothing states one, from the theme's line width.</summary>
    private double AutomaticMarkerSizePt =>
        ChartDefaults.MarkerSizeBasePt + (ChartDefaults.MarkerSizePerLineWidth * LineWidthPt);

    /// <summary>§7's colour for one line series — see <see cref="ReadLineSeries"/>'s remarks.</summary>
    private Rgba LineSeriesColor(int index, ChartSeries one) =>
        one.Line is { NoLine: false, Color: { } stroke } ? stroke : SeriesColor(index, one.Fill);

    /// <summary>
    /// A width the file states, when it is one: finite and not negative. Anything else is read as
    /// absent and §3.2's or §8's own width is used, the reading <c>ChartXml</c> gives every value
    /// outside its type — and a negative width is one the IR validator refuses outright.
    /// </summary>
    private static double Width(double? stated, double fallback) =>
        stated is { } width && double.IsFinite(width) && width >= 0.0 ? width : fallback;

    /// <summary>
    /// §8's side/diameter from <c>c:size</c>, when it is one <c>ST_MarkerSize</c> admits — FS-05
    /// <c>OPEN-35</c>(n).
    /// </summary>
    private static double? Size(int? stated) =>
        stated is { } size && size >= ChartDefaults.MarkerSizeMin && size <= ChartDefaults.MarkerSizeMax
            ? size
            : null;

    /// <summary>
    /// Whether a point's own <c>a:ln</c> asks for a stroke the series' is not — the <c>OPEN-35</c>(e)
    /// arm. A point that restates the series' stroke deviates from nothing, and Excel writes exactly
    /// that on every <c>c:dPt</c> it emits for a line chart.
    /// </summary>
    private static bool Restyles(LineStyle? point, LineStroke? series)
    {
        if (point is null)
        {
            return false;
        }

        if (point.NoLine)
        {
            return series is not null;
        }

        if (series is not { } drawn)
        {
            return true;
        }

        return (point.Color is { } color && color != drawn.Color)
            || (point.WidthPt is { } width && double.IsFinite(width) && width >= 0.0 && width != drawn.WidthPt);
    }

    /// <summary>W4014 for one stated symbol §8 does not know — raised where it is stated, once.</summary>
    private void WarnUnknownSymbol(string? token)
    {
        if (token is not null && MarkerGeometry.Resolve(token, 0).Unknown)
        {
            Warn(ChartWarnings.UnknownMarkerSymbol, [token]);
            Record(ChartConstruct.Markers, FeatureStatus.Approximated, UnknownSymbolDetail);
        }
    }

    /// <summary>§7's W4015 arm for a marker's own fill — raised where the fill is stated, once.</summary>
    private void WarnNonSolidFill(FillStyle? fill)
    {
        if (fill is { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture })
        {
            Warn(ChartWarnings.FillApproximatedAsSolid, []);
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, SolidFillDetail);
        }
    }

    /// <summary>
    /// §8's marker for one point: its own <c>c:marker</c> field by field over the series', then the
    /// symbol, the size and the paint.
    /// </summary>
    /// <param name="series">The series' <c>c:marker</c>, or <see langword="null"/>.</param>
    /// <param name="own">The point's own <c>c:marker</c>, or <see langword="null"/>.</param>
    /// <param name="pointFill">The point's <c>c:dPt/c:spPr</c> fill — §7's "c:dPt/c:spPr solidFill overrides".</param>
    /// <param name="index">§8's series index, for the <c>auto</c> cycle.</param>
    /// <param name="color">§7's series colour — the marker's fill unless something overrides it.</param>
    /// <param name="absentDraws">
    /// Whether a series and point that state no <c>c:marker</c> at all still draw one: §3.5 takes the
    /// <c>auto</c> cycle for a scatter series "whose symbol is auto/absent" (FS-05 <c>OPEN-39</c>(e)),
    /// where §3.2's line family draws nothing "unless element present".
    /// </param>
    /// <returns>The marker, or <see langword="null"/> when the point draws none.</returns>
    private SeriesMarker? ResolveMarker(
        Marker? series,
        Marker? own,
        FillStyle? pointFill,
        int index,
        Rgba color,
        bool absentDraws)
    {
        if (series is null && own is null && !absentDraws)
        {
            return null;
        }

        (MarkerSymbol symbol, _) = MarkerGeometry.Resolve(own?.Symbol ?? series?.Symbol, index);
        if (symbol == MarkerSymbol.None)
        {
            return null;
        }

        double size = Size(own?.SizePt) ?? Size(series?.SizePt) ?? AutomaticMarkerSizePt;
        FillStyle? fill = own?.Fill ?? pointFill ?? series?.Fill;
        LineStyle? line = own?.Line ?? series?.Line;

        Rgba? fillColor = fill switch
        {
            null => color,
            { Kind: FillKind.None } => null,
            { Kind: FillKind.Solid, Solid: { } solid } => solid,
            { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture } => fill.FirstStopOrForeground ?? color,
            _ => color,
        };

        // Excel edges every marker in its series' colour. A marker that states its own fill or outline is
        // drawn as stated.
        Rgba? outline = line switch
        {
            null => own?.Fill is null && pointFill is null && series?.Fill is null ? color : null,
            { NoLine: true } => null,
            _ => line.Color ?? fillColor ?? color,
        };

        return new SeriesMarker(
            symbol,
            size,
            new MarkerPaint(fillColor, outline, Width(line?.WidthPt, LineWidthPt)));
    }

    /// <summary>
    /// §3.2 for one planned line plot: per series in document order, its polylines and then its
    /// markers, appended to the plot's clipped body.
    /// </summary>
    /// <param name="plotRect">§4 step 5's <c>rect_plot</c>.</param>
    /// <param name="slots">
    /// The category axis's slots, which the group shares: a vertex's x is
    /// <see cref="CategorySlots.Centre"/>, so a <c>c:orientation</c> of <c>maxMin</c> mirrors the line
    /// with the bars, the areas and the axis's own marks.
    /// </param>
    /// <param name="plot">The line plot and its series.</param>
    /// <param name="scale">The value axis's scale.</param>
    /// <param name="body">The ops §4 step 7 wraps in the plot's clip.</param>
    /// <remarks>
    /// <para>
    /// <b>Markers after the polyline of the same series</b>, and series in document order, so a later
    /// series' line paints over an earlier series' markers — §4 step 7's "series (document order)".
    /// </para>
    /// <para>
    /// <b>§6, run by run.</b> <c>gap</c> breaks the polyline wherever a slot is blank and draws one
    /// <c>strokePath</c> per run of two or more numeric points; a run of one draws no segment, and its
    /// marker still draws, because §8's markers are per numeric point (FS-05 <c>OPEN-35</c>(b)).
    /// <c>span</c> joins the numeric neighbours across a blank with one straight segment, so a series
    /// is one run. <c>zero</c> substitutes 0 for every blank, so a series is one run over every slot;
    /// a stretch of blanks is a straight line at <c>y(0)</c>, and only its two ends are written as
    /// vertices — the ones between are collinear with them and change nothing a stroke draws, while a
    /// declared <c>c:ptCount</c> nothing in the part pays for would otherwise be one vertex each
    /// (FS-05 <c>OPEN-35</c>(h), the reasoning <see cref="SeriesValues"/>'s remarks give).
    /// </para>
    /// </remarks>
    private void PaintLines(
        IrRect plotRect,
        CategorySlots slots,
        PlotSeries plot,
        ValueScale scale,
        List<IrOp> body)
    {
        int categoryCount = slots.Count;
        if (plot.Plot.Stacked || categoryCount == 0)
        {
            return;
        }

        int markerStep = BoundarySkip(slots);
        bool clamped = false;
        bool thinned = false;

        double X(int index) => slots.Centre(index);

        double Y(double value)
        {
            double fraction = scale.Position(value);
            double held = Math.Clamp(
                fraction,
                -ChartDefaults.LineVertexReach,
                1.0 + ChartDefaults.LineVertexReach);

            // A NaN fraction is a value the scale cannot place at all; Position() divides by a span
            // Create() guarantees finite, so this is the comparison that keeps the guard total.
            if (double.IsNaN(fraction))
            {
                held = 0.0;
            }

            clamped |= held != fraction;
            return plotRect.Y + plotRect.H - (held * plotRect.H);
        }

        foreach (PlottedSeries one in plot.Series)
        {
            if (!one.HasCache || one.Line is not { } look)
            {
                continue;
            }

            if (look.Stroke is { } stroke)
            {
                foreach (List<IrPathSeg> run in Runs(one.Values, categoryCount, X, Y))
                {
                    body.Add(new IrStrokePathOp(look.Smooth ? Curve(run) : run, stroke.Color.Value, stroke.WidthPt));
                }
            }

            if (look.Marker is null && look.PointMarkers.Count == 0)
            {
                continue;
            }

            int substituted = 0;
            foreach ((int index, double value, bool zero) in MarkerPoints(one.Values, categoryCount, markerStep))
            {
                substituted += zero ? 1 : 0;
                SeriesMarker? marker = look.PointMarkers.TryGetValue(index, out SeriesMarker? own)
                    ? own
                    : look.Marker;

                if (marker is not null)
                {
                    MarkerGeometry.Draw(marker.Symbol, X(index), Y(value), marker.SizePt, marker.Paint, body);
                }
            }

            thinned |= one.Values.BlanksAreZero
                && substituted < one.Values.SlotCount - one.Values.Points.Count;
        }

        if (clamped)
        {
            Record(ChartConstruct.Line, FeatureStatus.Approximated, VertexClampedDetail);
        }

        if (thinned)
        {
            Record(ChartConstruct.Markers, FeatureStatus.Approximated, ZeroMarkersThinnedDetail);
        }
    }

    /// <summary>
    /// §6's runs for one series, each already a path: <c>M</c> then one <c>L</c> per further vertex,
    /// and only for runs of two vertices or more.
    /// </summary>
    private IEnumerable<List<IrPathSeg>> Runs(
        SeriesValues values,
        int categoryCount,
        Func<int, double> x,
        Func<double, double> y)
    {
        IReadOnlyList<(int Slot, double Value)> points = values.Points;
        var vertices = new List<(int Slot, double Value)>();

        if (values.BlanksAreZero)
        {
            // §6's `zero`: every slot has a value. Only the ends of a stretch of blanks are written —
            // see PaintLines' remarks — so the run's length is bounded by the points the cache holds.
            int next = 0;
            foreach ((int slot, double value) in points)
            {
                AddZeros(vertices, next, slot - 1);
                vertices.Add((slot, value));
                next = slot + 1;
            }

            AddZeros(vertices, next, categoryCount - 1);
            if (Path(vertices) is { } whole)
            {
                yield return whole;
            }

            yield break;
        }

        bool span = Blanks == DisplayBlanks.Span;
        foreach ((int slot, double value) in points)
        {
            if (!span && vertices.Count > 0 && slot != vertices[^1].Slot + 1)
            {
                if (Path(vertices) is { } run)
                {
                    yield return run;
                }

                vertices.Clear();
            }

            vertices.Add((slot, value));
        }

        if (Path(vertices) is { } last)
        {
            yield return last;
        }

        List<IrPathSeg>? Path(List<(int Slot, double Value)> run)
        {
            if (run.Count < 2)
            {
                return null;
            }

            var path = new List<IrPathSeg>(run.Count);
            foreach ((int slot, double value) in run)
            {
                path.Add(new IrPathSeg(path.Count == 0 ? 'M' : 'L', [x(slot), y(value)]));
            }

            return path;
        }

        static void AddZeros(List<(int Slot, double Value)> vertices, int from, int to)
        {
            if (to < from)
            {
                return;
            }

            vertices.Add((from, 0.0));
            if (to > from)
            {
                vertices.Add((to, 0.0));
            }
        }
    }

    /// <summary>
    /// The points one series' markers are drawn at, in slot order: every cached point, and under §6's
    /// <c>zero</c> the substituted blanks on every <paramref name="step"/>-th slot.
    /// </summary>
    /// <remarks>
    /// A substituted zero is a point with value 0 — §6's "value 0 substituted" — so it takes the
    /// marker any numeric point takes. The step is the one <see cref="BoundarySkip(double, int)"/>
    /// gives the category axis's own marks: 1 wherever slots are a point or more apart, which is every chart
    /// drawn at a readable density, and coarser only where they are not (FS-05 <c>OPEN-35</c>(h)).
    /// </remarks>
    private static IEnumerable<(int Slot, double Value, bool Zero)> MarkerPoints(
        SeriesValues values,
        int categoryCount,
        int step)
    {
        IReadOnlyList<(int Slot, double Value)> points = values.Points;
        if (!values.BlanksAreZero)
        {
            foreach ((int slot, double value) in points)
            {
                yield return (slot, value, false);
            }

            yield break;
        }

        int at = 0;
        for (int slot = 0; slot < categoryCount; slot += step)
        {
            while (at < points.Count && points[at].Slot < slot)
            {
                yield return (points[at].Slot, points[at].Value, false);
                at++;
            }

            if (at < points.Count && points[at].Slot == slot)
            {
                yield return (slot, points[at].Value, false);
                at++;
                continue;
            }

            yield return (slot, 0.0, true);
        }

        for (; at < points.Count; at++)
        {
            yield return (points[at].Slot, points[at].Value, false);
        }
    }
}
