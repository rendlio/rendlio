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
        "A scatter series' x values are not a numeric cache — a string cache, a multi-level one, a reference "
        + "with no cache, or no c:xVal at all — so its points are placed at the ordinals 1 to n instead.";

    /// <summary>The detail a scatter on a category or date x axis carries — OPEN-39(g).</summary>
    private const string CategoryXAxisDetail =
        "This scatter plot's horizontal axis is a category or date axis, and no rule is known for that pairing. "
        + "Its points are placed at 1, 2, 3 and so on, and the axis is drawn as a value axis over them.";

    /// <summary>The detail a scatter on a category or date y axis carries — OPEN-39(r).</summary>
    private const string CategoryYAxisDetail =
        "This scatter plot's vertical axis is a category or date axis, and no rule is known for that pairing. "
        + "The y values are plotted on a value scale and the axis is drawn as a value axis.";

    /// <summary>The detail a held scatter vertex carries — OPEN-39(j).</summary>
    private const string ScatterVertexClampedDetail =
        "A plotted value lies more than a million times the plot's size outside its axis, so its point is held "
        + "there; the lines to it leave the plot within a millionth of the plot of where they would have.";

    /// <summary>The detail the substituted-zero marker thinning carries — OPEN-39(l).</summary>
    private const string ScatterZeroMarkersThinnedDetail =
        "Blanks are shown as zero on a scatter whose x is the ordinal 1 to n, and more substituted points share "
        + "the axis than it has points of length, so their markers are drawn at every n-th ordinal — two markers "
        + "closer than a point are one. The cached points' own markers are all drawn.";

    /// <summary>§4 steps 1–8 for §3.5's scatter plots, on one pair of value axes or on two.</summary>
    private void BuildScatter(PlotSelection selection)
    {
        List<ScatterGroup> groups = [];
        foreach (PlotGroup group in selection.Groups)
        {
            ScatterAxes axes = ResolveScatterAxes(group);
            groups.Add(new ScatterGroup(axes, ReadScatterSeries(group, axes)));
        }

        List<ChartAxis?> drawn = [.. groups.SelectMany(static group => new[] { group.Axes.X, group.Axes.Y })];
        ReportSecondaryGroup(drawn);
        RecordAxisFurniture(drawn);

        // §4 steps 1–3 first, as for the other families: the room they leave decides how many labels an
        // axis has.
        IrRect inner = PaintFrameAndInner();
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(inner, ScatterItems([.. groups.SelectMany(static group => group.Plots)], inner));
        if (groups.Any(static group => group.Plots.Any(static plot => plot.Series.Count > 0)))
        {
            PaintScatterPlot(groups, legend?.Remaining ?? inner);
        }

        PaintTitle(inner);
        PaintLegend(legend);
        PaintButtons();
    }

    /// <summary>§9's entries: one a series, or one a point of the one series whose colours vary.</summary>
    private List<LegendItem> ScatterItems(IReadOnlyList<ScatterPlot> plots, IrRect inner)
    {
        var items = new List<LegendItem>();
        foreach (PlottedSeries one in plots.SelectMany(static plot => plot.Series))
        {
            if (one.Varied is { } varied && one.Scatter is { } values)
            {
                // A point of a scatter is named by its x, as its cell shows it.
                int count = (int)Math.Min(values.Count, int.MaxValue);
                items.AddRange(PointItems(
                    count,
                    slot => one.PointNames is { } names ? names[slot] : FormatNumber(slot + 1.0, null),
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

    /// <summary>§4 steps 4–7 for §3.5: the scales, the plot rectangle, and everything in and beside it.</summary>
    private void PaintScatterPlot(List<ScatterGroup> groups, IrRect body)
    {
        // §3.5: "Both axes are value axes scaled per §5 including its step-3 include-zero" — the
        // same steps 1–8 bars take, once per axis, over that axis's own values. An axis of the second pair that is
        // deleted leaves its values to the first pair's, and the other way about (§5.1). Both pairs can name the same x axis:
        // it is one then, over the values of both, with one line and one row of numbers (measured).
        bool shared = groups.Count > 1 && groups[0].Axes.X is not null && ReferenceEquals(groups[0].Axes.X, groups[^1].Axes.X);
        foreach (ScatterGroup group in groups)
        {
            group.X = PlanAxis(group.Axes.X, upright: false);
            group.Y = PlanAxis(group.Axes.Y, upright: true);
        }

        Scale(static group => group.Axes.X, static group => group.X, static group => group.Y, horizontal: true, static (group, scale) => group.XScale = scale);
        Scale(static group => group.Axes.Y, static group => group.Y, static group => group.X, horizontal: false, static (group, scale) => group.YScale = scale);
        if (shared)
        {
            groups[^1].X = null;
        }

        foreach (ScatterGroup group in groups)
        {
            // §5's crossing, read both ways: each axis stands where the other's scale has the value it crosses at.
            (ValueScale x, ValueScale y) = (group.XScale, group.YScale);
            string? xCode = ScatterFormatCode(group.Axes.X, horizontal: true, group.Plots, group.Axes.OrdinalX);
            string? yCode = ScatterFormatCode(group.Axes.Y, horizontal: false, group.Plots, group.Axes.OrdinalX);
            group.X = group.X?.At(y.Position(CrossingValue(group.Axes.X, y)), y.MaxMin);
            group.Y = group.Y?.At(x.Position(CrossingValue(group.Axes.Y, x)), x.MaxMin);
            if (group.X is { } level)
            {
                Number(level, xCode, x, group.Axes.X);
            }

            if (group.Y is { } upright)
            {
                Number(upright, yCode, y, group.Axes.Y);
                upright.Labels = Shown(upright.Labels, yCode, y, group.Axes.Y);
            }
        }

        AxisPlan[] uprights = [.. groups.Select(static group => group.Y).OfType<AxisPlan>()];
        AxisPlan[] levels = [.. groups.Select(static group => group.X).OfType<AxisPlan>()];
        IrRect plotRect = LayOutAxes(body, uprights, levels, default, CategoryLabels.None);
        foreach (ScatterGroup group in groups)
        {
            if (group.X is { } level)
            {
                (group.XScale, string[] labels) = Thinned(group.XScale, level.Labels, group.Axes.X, plotRect.W);
                level.Labels = Shown(labels, ScatterFormatCode(group.Axes.X, horizontal: true, group.Plots, group.Axes.OrdinalX), group.XScale, group.Axes.X);
            }
        }

        if (shared)
        {
            groups[^1].XScale = groups[0].XScale;
        }

        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            ReportNoPlotRoom();
            return;
        }

        // §4 steps 6–8, in §4 step 7's paint order: the points are over the axes, as a line's are.
        PaintPlotFill(plotRect);
        foreach (ScatterGroup group in groups)
        {
            if (group.Axes.X is not null && !(shared && ReferenceEquals(group, groups[^1])))
            {
                PaintValueGridlines(plotRect, horizontalAxis: true, group.Axes.X, group.XScale);
            }

            if (group.Axes.Y is not null)
            {
                PaintValueGridlines(plotRect, horizontalAxis: false, group.Axes.Y, group.YScale);
            }
        }

        PaintPlotBorder(plotRect);
        foreach (ScatterGroup group in Enumerable.Reverse(groups))
        {
            if (group.Y is { } upright)
            {
                PaintValueAxis(plotRect, horizontal: false, upright, group.YScale);
            }
        }

        foreach (ScatterGroup group in groups)
        {
            if (group.X is { } level)
            {
                PaintValueAxis(plotRect, horizontal: true, level, group.XScale);
            }
        }

        foreach (ScatterGroup group in groups)
        {
            double X(double value) => ValuePosition(plotRect, transposed: true, group.XScale, value);
            PaintScatterSeries(
                plotRect,
                [.. group.Plots.SelectMany(static plot => plot.Series)],
                X,
                plotRect.W / (group.XScale.Max - group.XScale.Min),
                value => ValuePosition(plotRect, transposed: false, group.YScale, value));
        }

        foreach (ScatterGroup group in groups)
        {
            PaintScatterLabels(plotRect, group);
        }

        PaintAxisWords();

        void Scale(
            Func<ScatterGroup, ChartAxis?> axis,
            Func<ScatterGroup, AxisPlan?> plan,
            Func<ScatterGroup, AxisPlan?> other,
            bool horizontal,
            Action<ScatterGroup, ValueScale> set)
        {
            ScatterGroup first = groups[0];
            ScatterGroup last = groups[^1];
            bool apart = ReferenceEquals(first, last)
                || (!(horizontal && shared) && ((Drawn(first) && Drawn(last)) || (shared && !Drawn(first) && !Drawn(last))));
            ScatterGroup owner = !Drawn(last) || Drawn(first) ? first : last;
            foreach (ScatterGroup group in groups)
            {
                ScatterGroup of = apart ? group : owner;
                set(group, BuildScale(
                    axis(of),
                    DivisionsIn(body, plan(of), other(of), horizontal),
                    (apart ? [group] : groups).SelectMany(static one => one.Plots)
                        .SelectMany(static plot => plot.Series)
                        .SelectMany(one => (horizontal ? one.Scatter!.PlottedX : one.Scatter!.PlottedY)
                            .Concat(Reach(one, horizontal ? static vertex => vertex.X : static vertex => vertex.Y))),
                    scatter: true));
            }

            bool Drawn(ScatterGroup group) => axis(group) is { Deleted: false };
        }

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

        bool ordinalX = x is { Kind: not AxisKind.Value };
        if (x is not null)
        {
            RecordScatterAxis(x, horizontal: true);
        }

        if (y is not null)
        {
            RecordScatterAxis(y, horizontal: false);
        }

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
                series.Add(ReadOneScatterSeries(member, one, SeriesIndex(one), axes.OrdinalX, onCategories: false) with { Stated = one });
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
        bool ordinalAxis,
        bool onCategories)
    {
        string name = one.Name ?? PlottedData.FallbackName(index);

        // §2's no-data arm: the y cache is the value cache (PlottedData.ScatterPoints' remarks).
        bool hasCache = one.YValues is { HasCache: true };
        if (!hasCache)
        {
            Warn(ChartWarnings.SeriesHasNoCache, [index + 1]);
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, NoCacheDetail);
        }

        ScatterValues values = PlottedData.ScatterPoints(one.XValues, one.YValues, Blanks, ordinalAxis, passOver: !_chart.NotAvailableAsBlank);

        // §3.5's ordinal fallback, W4009 once per series. A series on a category x axis takes the
        // ordinals whatever its cache holds and the axis's own entry says so; W4009 is for x data
        // that is not numbers, which is what its template names. Among categories a text's ordinal is its place.
        if (hasCache && !onCategories && !PlottedData.IsNumericX(one.XValues))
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
            PointNames = PlottedData.IsNumericX(one.XValues)
                ? CategoryLabels.Of([one with { Categories = one.XValues }], (int)Math.Min(values.Count, int.MaxValue), FormatNumber)
                : null,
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
    /// <param name="plotRect">§4 step 5's <c>rect_plot</c>.</param>
    /// <param name="series">The series, plot by plot.</param>
    /// <param name="across">Where an x stands: on a value axis's scale, or among categories.</param>
    /// <param name="unit">How long one step of x is there, in points.</param>
    /// <param name="up">Where a y stands.</param>
    private void PaintScatterSeries(
        IrRect plotRect,
        IReadOnlyList<PlottedSeries> series,
        Func<double, double> across,
        double unit,
        Func<double, double> up)
    {
        bool clamped = false;
        bool thinned = false;

        double X(double value) => Held(across(value), plotRect.X, plotRect.W);

        double Y(double value) => Held(up(value), plotRect.Y, plotRect.H);

        double Held(double at, double start, double extent)
        {
            // A NaN is a value the scale cannot place at all; the span it divides by is finite, so this is
            // the comparison that keeps the guard total.
            double reach = ChartDefaults.ScatterVertexReach * extent;
            double held = double.IsNaN(at) ? start : Math.Clamp(at, start - reach, start + extent + reach);
            clamped |= !held.Equals(at);
            return held;
        }

        // The markers of series without a line come after those with one (measured).
        var bare = new List<IrOp>();
        foreach (PlottedSeries one in series)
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

            int from = _ops.Count;
            foreach ((int idx, double x, double y) in values.Points)
            {
                PaintMarker(plotRect, look.At(idx).Marker, X(x), Y(y));
            }

            if (values.HasOrdinalZeros)
            {
                thinned |= DrawOrdinalZeroMarkers(plotRect, unit, values, look, X, Y);
            }

            if (look.Stroke is null)
            {
                Keep(bare, from);
            }
        }

        _ops.AddRange(bare);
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
        double unit,
        ScatterValues values,
        LineLook look,
        Func<double, double> x,
        Func<double, double> y)
    {
        // One ordinal along the axis, in points: the plot's width over the scale's span. On a long enough
        // axis it takes more ordinals to a point than a long holds, so the step ends at the count: it is
        // held before the cast, because .NET 8 makes a negative number of one that does not fit.
        double pitch = Math.Abs(unit);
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

            if ((cursor < points.Count && points[cursor].Idx == idx) || values.Passed.Has(idx))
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
    /// <c>gap</c> breaks the polyline wherever an <c>idx</c> between two plotted points is blank, which one of
    /// <c>#N/A</c> is not, and a run of one draws no segment — its marker still draws, because §8's markers are per
    /// plotted point. <c>span</c> joins the plotted neighbours across every blank, so a series is one run.
    /// <c>zero</c> makes one run of a series too: over a numeric x its substitutions are in the list; over an ordinal x
    /// every <c>idx</c> is plotted, and a stretch of substituted zeros is a straight line at <c>y(0)</c>
    /// (<see cref="AddZeros"/>, <c>OPEN-39</c>(l)).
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
                Zeros(next, idx - 1L);
                run.Add(new LineVertex(idx, x(px), y(py)));
                next = idx + 1L;
            }

            Zeros(next, values.Count - 1);
            if (run.Count >= 2)
            {
                yield return run;
            }

            yield break;
        }

        bool joined = Blanks != DisplayBlanks.Gap;
        foreach ((int idx, double px, double py) in values.Points)
        {
            if (!joined && run.Count > 0 && !values.Passed.Fill(run[^1].Point, idx))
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

        void Zeros(long from, long to)
        {
            foreach ((long first, long last) in values.Passed.Between(from, to))
            {
                AddZeros(first, last, smooth, Zero);
            }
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

/// <summary>One pair of a scatter chart's axes with what is plotted on it, and what §5 settles about it.</summary>
/// <param name="axes">The axes.</param>
/// <param name="plots">The plots.</param>
internal sealed class ScatterGroup(ScatterAxes axes, IReadOnlyList<ScatterPlot> plots)
{
    /// <summary>The axes, as the file states them.</summary>
    internal ScatterAxes Axes { get; } = axes;

    /// <summary>The plots.</summary>
    internal IReadOnlyList<ScatterPlot> Plots { get; } = plots;

    /// <summary>The horizontal axis's scale.</summary>
    internal ValueScale XScale { get; set; } = ValueScaleFactory.Empty(maxMin: false);

    /// <summary>The vertical axis's.</summary>
    internal ValueScale YScale { get; set; } = ValueScaleFactory.Empty(maxMin: false);

    /// <summary>The horizontal axis as it is laid out, or <see langword="null"/>.</summary>
    internal AxisPlan? X { get; set; }

    /// <summary>The vertical one, or <see langword="null"/>.</summary>
    internal AxisPlan? Y { get; set; }
}

/// <summary>One planned scatter plot and its series, as §3.5 plots them.</summary>
/// <param name="Plot">The model element.</param>
/// <param name="Series">Its series, in document order.</param>
internal sealed record ScatterPlot(ChartPlot Plot, IReadOnlyList<PlottedSeries> Series);
