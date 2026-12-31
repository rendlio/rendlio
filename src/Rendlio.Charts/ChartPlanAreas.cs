using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// §3.4's area family: one filled polygon per contiguous run of numeric points, closed down to the
/// category axis, the series painted over one another in document order.
/// </summary>
/// <remarks>
/// <para>
/// <b>The same plan/paint split as §3.1's bars.</b> Every report entry an area series owes — the
/// deviations FS-05 <c>OPEN-37</c> records, the error bars and trendlines <c>OPEN-33</c> and
/// <c>OPEN-34</c> record for every family, and §7's and §2's own arms through the shared readers —
/// is written by <see cref="ReadAreaSeries"/> while the series is read, and
/// <see cref="PaintAreas"/> only turns what was decided into ops. The one exception is the vertex
/// hold of <c>OPEN-37</c>(d), which needs the plot rectangle and is recorded where it bites, still
/// inside <see cref="ChartRenderer.Plan"/>.
/// </para>
/// <para>
/// <b>Nothing here needs trigonometry.</b> A vertex is §3.4's <c>x_i = P.left + (i + 0.5)·S</c>
/// (<see cref="CategorySlots.Centre"/>) and §3's <c>y(v)</c>, and the baseline is
/// <c>y</c> of the value the category axis crosses at; the polygon is straight segments between them.
/// </para>
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail a data point's own styling on an area series carries — OPEN-37(f).</summary>
    private const string AreaPointStyleDetail =
        "A data point (c:dPt) on an area series states a fill or an outline of its own. FS-05 §3.4 "
        + "draws one polygon per run of points and states no rule for what one point's styling "
        + "colours, so the series is drawn in its own colour throughout (FS-05 OPEN-37).";

    /// <summary>The detail a held area vertex carries — OPEN-37(d).</summary>
    private const string AreaVertexHeldDetail =
        "A plotted value lies more than a million plot heights outside the value axis, so its "
        + "polygon vertex is held there rather than placed where y(v) puts it; the polygon's edges "
        + "to it leave the plot within a ten-thousandth of a point of where they would have "
        + "(FS-05 §3.4, OPEN-37).";

    /// <summary>The detail a marker, smoothing flag or explosion on an area series carries.</summary>
    private const string AreaForeignConstructDetail =
        "An area series carries a marker, a smoothing flag or an explosion. FS-05 §3.4's area "
        + "geometry draws none of them — an area series declares none in the schema — so it is not "
        + "drawn; the series' polygons are.";

    /// <summary>
    /// One area series: §2's values, §7's colour, and the entries §3.4's silences owe.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>§6's <c>span</c> is a gap here.</b> §6 states <c>span</c> for the line and scatter families
    /// and says the others treat it as <c>gap</c>; <see cref="PlottedData.Values"/> reads only
    /// <c>zero</c> out of the rule, and <see cref="AreaRuns"/> splits at every blank otherwise, so
    /// nothing here has to say it twice.
    /// </para>
    /// <para>
    /// <b>One series in one colour</b>, whatever the plot's <c>c:varyColors</c> says: Excel varies nothing in
    /// an area chart, and its legend keeps one entry (measured, FS-05 §7).
    /// </para>
    /// <para>
    /// <b>A fill of <c>a:noFill</c> paints nothing.</b> §7 states a solid fill's override and the
    /// solid a gradient, pattern or picture is drawn as, and nothing for <c>a:noFill</c>; FS-19 §4
    /// states it for the same DrawingML fill on a shape — nothing is painted, <c>rendered</c> — and
    /// that is the reading: the series draws no polygon, and §9's square, which it would fill, is not
    /// painted either (FS-05 <c>OPEN-37</c>(i)). Nothing the file asked for is left out, so nothing is
    /// reported — where painting §7's cycle colour instead would cover every series before it and
    /// owe an entry for doing so.
    /// </para>
    /// </remarks>
    private PlottedSeries ReadAreaSeries(PlannedPlot member, ChartSeries one, int index, int categoryCount)
    {
        bool hasCache = ReadCache(one, index);

        if (StatesMarkers(one))
        {
            Record(ChartConstruct.Markers, FeatureStatus.Unsupported, AreaForeignConstructDetail);
        }

        if (one.Smooth == true)
        {
            Record(ChartConstruct.Smooth, FeatureStatus.Unsupported, AreaForeignConstructDetail);
        }

        if (StatesExplosion(one))
        {
            Record(ChartConstruct.PieExplosion, FeatureStatus.Unsupported, AreaForeignConstructDetail);
        }

        if (one.Points.Any(static point => point.Fill is not null || point.Line is not null))
        {
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, AreaPointStyleDetail);
        }

        ReportSeriesDecorations(member, one);

        return new PlottedSeries(
            index,
            one.Name ?? PlottedData.FallbackName(index),
            PlottedData.Values(one.Values, categoryCount, Blanks),
            SeriesColor(index, one.Fill),
            OutlineOf(one.Line, index),
            hasCache)
        {
            NoFill = one.Fill is { Kind: FillKind.None },
        };
    }

    /// <summary>
    /// §3.4 for one area plot: per series, in document order, one <c>fillPath</c> per run of numeric
    /// points, appended to <paramref name="body"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The polygon is §3.4's, vertex for vertex:</b> <c>(x_first, yb) → (x_i, y(v_i))… →
    /// (x_last, yb) → close</c>. A run that crosses the baseline makes a figure of two lobes on
    /// either side of it; each lobe is enclosed once, so the non-zero and even-odd rules fill the
    /// same area and the op carries the IR's ordinary non-zero rule.
    /// </para>
    /// <para>
    /// <b>A polygon that encloses nothing is not emitted.</b> A run of one numeric point — a point
    /// with a blank on each side under §6's <c>gap</c> — is <c>(x, yb) → (x, y) → (x, yb)</c>, which
    /// has no area, so §3.4's rule draws nothing for it; and a run whose every vertex lies on the
    /// baseline is the same polygon one dimension up. Either would be an op that paints nothing,
    /// which is noise in the IR rather than geometry, so neither is written. This is §3.4 applied, not
    /// a deviation from it, and it owes no entry.
    /// </para>
    /// <para>
    /// <b>A vertex is held a million plot heights beyond the axis</b> — FS-05 <c>OPEN-37</c>(d).
    /// §3.4 places <c>(x_i, y(v_i))</c> and §4 step 7 clips, and neither clamps a value onto the
    /// scale the way §3.1 step 4 clamps a bar's: a cached value far outside an explicit
    /// <c>c:min</c>/<c>c:max</c>, or on <c>OPEN-32</c>(q)'s empty scale, maps to a coordinate
    /// millions of points off the page — and at ±1e308 to one that is not a number at all. Held at
    /// <see cref="ChartDefaults.AreaVertexReach"/>, an edge from inside the plot to the vertex
    /// crosses the plot's border within <c>S / 10⁶</c> of where the unheld edge would, and the
    /// occurrence is reported when the hold bites.
    /// </para>
    /// </remarks>
    private void PaintAreas(IrRect plotRect, AxisGroup group, PlotSeries plot, List<IrOp> body)
    {
        // SelectPlots never plans an area plot on a barDir=bar pair (OPEN-37(g)), so its value axis
        // is the vertical one and the slots run along x.
        CategorySlots slots = group.Slots;
        ValueScale scale = group.Scale;
        double baseline = ValuePosition(plotRect, transposed: false, scale, group.Baseline);
        bool held = false;

        foreach (PlottedSeries one in plot.Series)
        {
            // A series with neither a fill nor an outline paints nothing, so it has no vertex to hold either
            // (OPEN-37(i)).
            if (!one.HasCache || (one.NoFill && one.Outline is null))
            {
                continue;
            }

            // One of a stack reaches from its own curve back along the one it stands on, in one piece.
            IEnumerable<List<IrPathSeg>?> paths = one.Stack is { } stack
                ? [Band(AreaRuns(stack.Tops).First(), AreaRuns(stack.Bottoms).First())]
                : AreaRuns(one.Values).Select(Polygon);
            foreach (List<IrPathSeg>? shape in paths)
            {
                if (shape is not { } path)
                {
                    continue;
                }

                if (!one.NoFill)
                {
                    body.Add(new IrFillPathOp(path, one.Color.Value, IrFillRule.Nonzero));
                }

                // An outline goes round the whole polygon, down to the axis and along it.
                if (one.Outline is { } outline)
                {
                    body.Add(Outlined(path, outline, one.Color));
                }
            }
        }

        if (held)
        {
            Record(FamilyConstruct(plot.Plot), FeatureStatus.Approximated, AreaVertexHeldDetail);
        }

        List<IrPathSeg>? Band(List<(int Slot, double Value)> top, List<(int Slot, double Value)> bottom)
        {
            if (top.Count < 2 || top.SequenceEqual(bottom))
            {
                return null;
            }

            var path = new List<IrPathSeg>(top.Count + bottom.Count + 1);
            foreach ((int slot, double value) in top.Concat(Enumerable.Reverse(bottom)))
            {
                path.Add(new IrPathSeg(path.Count == 0 ? 'M' : 'L', [slots.Centre(slot), Y(value)]));
            }

            path.Add(new IrPathSeg('Z', []));
            return path;
        }

        List<IrPathSeg>? Polygon(List<(int Slot, double Value)> run)
        {
            if (run.Count < 2)
            {
                return null;
            }

            double[] ys = new double[run.Count];
            bool enclosesArea = false;
            for (int at = 0; at < run.Count; at++)
            {
                ys[at] = Y(run[at].Value);

                // Exact comparison on purpose: y(0) and the baseline are the one expression over the
                // one value, so a run lying on the baseline compares equal to the bit.
                enclosesArea |= ys[at] != baseline;
            }

            if (!enclosesArea)
            {
                return null;
            }

            double first = slots.Centre(run[0].Slot);
            double last = slots.Centre(run[^1].Slot);

            var path = new List<IrPathSeg>(run.Count + 3)
            {
                new('M', [first, baseline]),
            };

            for (int at = 0; at < run.Count; at++)
            {
                path.Add(new IrPathSeg('L', [slots.Centre(run[at].Slot), ys[at]]));
            }

            path.Add(new IrPathSeg('L', [last, baseline]));
            path.Add(new IrPathSeg('Z', []));
            return path;
        }

        double Y(double value)
        {
            double fraction = scale.Position(value);
            double kept = double.IsNaN(fraction)
                ? 0.0
                : Math.Clamp(fraction, -ChartDefaults.AreaVertexReach, 1.0 + ChartDefaults.AreaVertexReach);

            held |= kept != fraction;
            return plotRect.Y + plotRect.H - (kept * plotRect.H);
        }
    }

    /// <summary>
    /// §6's runs for one area series: the contiguous stretches of numeric points, ascending by slot.
    /// </summary>
    /// <param name="values">The series' values.</param>
    /// <returns>
    /// One list per run. Under <c>gap</c> — and <c>span</c>, which §6 makes a gap for this family —
    /// a blank slot ends a run; under <c>zero</c> every slot holds a value and the series is one run.
    /// </returns>
    /// <remarks>
    /// <b>Under <c>zero</c>, a stretch of blanks contributes its two ends.</b> The vertices between
    /// them are the substituted zeros, collinear at <c>y(0)</c>, so they change nothing the polygon
    /// encloses — while a declared <c>c:ptCount</c> nothing in the part pays for would otherwise be
    /// one vertex each (the reasoning <see cref="SeriesValues"/>'s remarks give). The run's length is
    /// therefore bounded by the points the cache holds, whatever the axis declares.
    /// </remarks>
    private static IEnumerable<List<(int Slot, double Value)>> AreaRuns(SeriesValues values)
    {
        IReadOnlyList<(int Slot, double Value)> points = values.Points;

        if (values.BlanksAreZero)
        {
            var whole = new List<(int Slot, double Value)>();
            int next = 0;
            foreach ((int slot, double value) in points)
            {
                AddZeros(whole, next, slot - 1);
                whole.Add((slot, value));
                next = slot + 1;
            }

            AddZeros(whole, next, values.SlotCount - 1);
            yield return whole;
            yield break;
        }

        var run = new List<(int Slot, double Value)>();
        foreach ((int slot, double value) in points)
        {
            if (run.Count > 0 && slot != run[^1].Slot + 1)
            {
                yield return run;
                run = [];
            }

            run.Add((slot, value));
        }

        if (run.Count > 0)
        {
            yield return run;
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
}
