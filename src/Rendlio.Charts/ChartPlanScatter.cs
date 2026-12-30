using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.5's XY scatter over §4's pipeline: two value axes scaled per §5, points in document
/// <c>idx</c> order, the <c>c:scatterStyle</c> matrix, §6's runs and §8's markers.
/// </summary>
/// <remarks>
/// <para>
/// <b>The same plan/paint split as §3.1's bars.</b> Every report entry a scatter series owes — W4009
/// for an x §3.5 reads as ordinals, W4014 for a symbol §8 does not know,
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

        // §4 steps 1–3 first, as for the other families: the room they leave decides how many labels an
        // axis has.
        IrRect inner = PaintFrameAndInner();
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(inner, ScatterItems(plots, inner));
        if (plots.Any(static plot => plot.Series.Count > 0))
        {
            PaintScatterPlot(plots, axes, legend?.Remaining ?? inner);
        }

        PaintTitle(inner);
        PaintLegend(legend);
        ReportDataLabels(group.Members.Select(static member => member.Plot));
    }

    /// <summary>§9's entries: one a series, or one a point of the one series whose colours vary.</summary>
    private List<LegendItem> ScatterItems(IReadOnlyList<ScatterPlot> plots, IrRect inner)
    {
        var items = new List<LegendItem>();
        foreach (PlottedSeries one in plots.SelectMany(static plot => plot.Series))
        {
            if (one.Varied is { } varied && one.Scatter is { } values)
            {
                // A point of a scatter is named by its x.
                int count = (int)Math.Min(values.Count, int.MaxValue);
                var xs = values.Points.ToDictionary(static point => point.Idx, static point => point.X);
                items.AddRange(PointItems(
                    count,
                    slot => FormatPointLabel(xs.TryGetValue(slot, out double x) ? x : slot + 1.0, null),
                    inner,
                    varied));
            }
            else
            {
                items.Add(new LegendItem(one.Name, one.Color, one.Line));
            }
        }

        return items;
    }

    /// <summary>§4 steps 4–7 for §3.5: both scales, the plot rectangle, and everything in and beside it.</summary>
    private void PaintScatterPlot(IReadOnlyList<ScatterPlot> plots, ScatterAxes axes, IrRect body)
    {
        List<PlottedSeries> series = [.. plots.SelectMany(static plot => plot.Series)];

        // §3.5: "Both axes are value axes scaled per §5 including its step-3 include-zero" — the
        // same steps 1–8 bars take, once per axis, over that axis's own values.
        AxisPlan? x = PlanAxis(axes.X, upright: false);
        AxisPlan? y = PlanAxis(axes.Y, upright: true);
        ValueScale xScale = BuildScale(
            axes.X,
            DivisionsIn(body, x, y, horizontal: true),
            series.SelectMany(one => one.Scatter!.PlottedX.Concat(Reach(one, static vertex => vertex.X))),
            scatter: true);
        ValueScale yScale = BuildScale(
            axes.Y,
            DivisionsIn(body, y, x, horizontal: false),
            series.SelectMany(one => one.Scatter!.PlottedY.Concat(Reach(one, static vertex => vertex.Y))),
            scatter: true);
        string? xCode = ScatterFormatCode(axes.X, horizontal: true, plots, axes.OrdinalX);
        string? yCode = ScatterFormatCode(axes.Y, horizontal: false, plots, axes.OrdinalX);
        string[] xLabels = ValueLabels(xCode, xScale, axes.X);
        string[] yLabels = Shown(ValueLabels(yCode, yScale, axes.Y), yCode, yScale, axes.Y);

        // §5's crossing, read both ways: each axis stands where the other's scale has the value it crosses at.
        x = x?.At(yScale.Position(CrossingValue(axes.X, yScale)), yScale.MaxMin);
        y = y?.At(xScale.Position(CrossingValue(axes.Y, xScale)), xScale.MaxMin);
        IrRect plotRect = LayOutAxes(body, y, x, default, CategoryLabels.None, yLabels, xLabels);
        (xScale, xLabels) = Thinned(xScale, xLabels, axes.X, plotRect.W);
        xLabels = Shown(xLabels, xCode, xScale, axes.X);
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            ReportNoPlotRoom();
            return;
        }

        // §4 steps 6–8, in §4 step 7's paint order: the points are over the axes, as a line's are.
        PaintPlotFill(plotRect);
        if (axes.X is not null)
        {
            PaintValueGridlines(plotRect, horizontalAxis: true, axes.X, xScale);
        }

        if (axes.Y is not null)
        {
            PaintValueGridlines(plotRect, horizontalAxis: false, axes.Y, yScale);
        }

        PaintPlotBorder(plotRect);
        if (y is not null)
        {
            PaintValueAxis(plotRect, horizontal: false, y, yScale, yLabels);
        }

        if (x is not null)
        {
            PaintValueAxis(plotRect, horizontal: true, x, xScale, xLabels);
        }

        PaintScatterSeries(plotRect, plots, xScale, yScale);

        // A curve counts with everything it passes through, as a line chart's does.
        IEnumerable<double> Reach(PlottedSeries one, Func<LineVertex, double> of) =>
            one is { Line: { Smooth: true, Stroke: not null }, Scatter: { } values }
                ? CurveReach(ScatterRuns(values, smooth: true, static x => x, static y => y), of)
                : [];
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
        var plots = new List<ScatterPlot>(group.Members.Count);
        foreach (PlannedPlot member in group.Members)
        {
            ChartPlot plot = member.Plot;
            var series = new List<PlottedSeries>(plot.Series.Count);
            foreach (ChartSeries one in plot.Series)
            {
                series.Add(ReadOneScatterSeries(member, one, SeriesIndex(one), axes.OrdinalX));
            }

            plots.Add(new ScatterPlot(plot, series));
        }

        return plots;
    }

    /// <summary>
    /// One scatter series: §2's values, §3.5's x and y, §7's colour, its stroke and its markers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The series decides, and <c>c:scatterStyle</c> does not</b> (FS-05 §3.5, measured): the line is
    /// drawn unless the series' <c>a:ln</c> states <c>a:noFill</c>, which is how Excel writes a scatter of
    /// markers alone, and each point's §8 marker unless its symbol is <c>none</c>; a series with no
    /// <c>c:marker</c> at all takes §8's cycle.
    /// </para>
    /// </remarks>
    private PlottedSeries ReadOneScatterSeries(
        PlannedPlot member,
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

        LineLook look = ReadLook(one, index, (int)Math.Min(values.Count, int.MaxValue), Varies(member.Plot)) with
        {
            Smooth = one.Smooth == true,
        };
        if (look.HasMarkers)
        {
            Record(ChartConstruct.Markers, FeatureStatus.Rendered);
        }

        if (look.Smooth)
        {
            Record(ChartConstruct.Smooth, FeatureStatus.Rendered);
        }

        ReportSeriesDecorations(member, one);

        return new PlottedSeries(index, name, SeriesValues.None, LineSeriesColor(index, one), Outline: null, hasCache)
        {
            Line = look,
            Varied = PointsListed(look, one),
            Scatter = values,
        };
    }

    // ------------------------------------------------------------- §4 step 7 ---

    /// <summary>
    /// §3.5 for every planned scatter plot: per series in document order, its polylines inside §4 step 7's
    /// clip and then its markers.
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
        bool clamped = false;
        bool thinned = false;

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

                var strokes = new List<IrOp>();
                foreach (List<LineVertex> run in ScatterRuns(values, look.Smooth, X, Y))
                {
                    StrokeRun(run, look, strokes);
                }

                Clipped(plotRect, strokes);
                if (!look.HasMarkers)
                {
                    continue;
                }

                foreach ((int idx, double x, double y) in values.Points)
                {
                    PaintMarker(plotRect, look.At(idx).Marker, X(x), Y(y));
                }

                if (values.HasOrdinalZeros)
                {
                    thinned |= DrawOrdinalZeroMarkers(plotRect, xScale, values, look, X, Y);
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
    private bool DrawOrdinalZeroMarkers(
        IrRect plotRect,
        ValueScale xScale,
        ScatterValues values,
        LineLook look,
        Func<double, double> x,
        Func<double, double> y)
    {
        // One ordinal along the axis, in points: the plot's width over the scale's span. On a long enough
        // axis it takes more ordinals to a point than a long holds, so the step ends at the count: it is
        // held before the cast, because .NET 8 makes a negative number of one that does not fit.
        double pitch = Math.Abs(plotRect.W / (xScale.Max - xScale.Min));
        long step = double.IsFinite(pitch) && pitch >= 1.0
            ? 1
            : double.IsFinite(pitch) && pitch > 0.0
                ? (long)Math.Min(Math.Ceiling(1.0 / pitch), Math.Max(1L, values.Count))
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

            PaintMarker(plotRect, look.At((int)Math.Min(idx, int.MaxValue)).Marker, x(idx + 1.0), zero);
        }

        return step > 1;
    }

    /// <summary>
    /// §6's runs for one scatter series, each the vertices of one polyline, and only runs of two vertices or
    /// more.
    /// </summary>
    /// <remarks>
    /// <c>gap</c> breaks the polyline wherever an <c>idx</c> between two plotted points is blank, and
    /// a run of one draws no segment — its marker still draws, because §8's markers are per plotted
    /// point. <c>span</c> joins the plotted neighbours across every blank, so a series is one run.
    /// <c>zero</c> over a numeric x has its substitutions in the list and breaks only where an x is
    /// blank; over an ordinal x every <c>idx</c> is plotted, so a series is one run, and a stretch of
    /// substituted zeros is a straight line at <c>y(0)</c> (<see cref="AddZeros"/>, <c>OPEN-39</c>(l)).
    /// </remarks>
    private IEnumerable<List<LineVertex>> ScatterRuns(
        ScatterValues values,
        bool smooth,
        Func<double, double> x,
        Func<double, double> y)
    {
        var run = new List<LineVertex>();
        if (values.HasOrdinalZeros)
        {
            long next = 0;
            foreach ((int idx, double px, double py) in values.Points)
            {
                AddZeros(next, idx - 1L, smooth, Zero);
                run.Add(new LineVertex(idx, x(px), y(py)));
                next = idx + 1L;
            }

            AddZeros(next, values.Count - 1, smooth, Zero);
            if (run.Count >= 2)
            {
                yield return run;
            }

            yield break;
        }

        bool span = Blanks == DisplayBlanks.Span;
        foreach ((int idx, double px, double py) in values.Points)
        {
            if (!span && run.Count > 0 && idx != run[^1].Point + 1)
            {
                if (run.Count >= 2)
                {
                    yield return run;
                }

                run = [];
            }

            run.Add(new LineVertex(idx, x(px), y(py)));
        }

        if (run.Count >= 2)
        {
            yield return run;
        }

        void Zero(long idx) => run.Add(new LineVertex((int)Math.Min(idx, int.MaxValue), x(idx + 1.0), y(0.0)));
    }
}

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
