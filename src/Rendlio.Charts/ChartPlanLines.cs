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
/// <b>The same plan/paint split as §3.1's bars.</b> Every report entry a line series owes — W4014 for a symbol §8 does not know, the deviations <c>OPEN-33</c>–<c>OPEN-35</c>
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
        "A marker names a symbol that is not known, so it is drawn as a circle.";

    /// <summary>The detail the substituted-zero marker thinning carries — OPEN-35(h).</summary>
    private const string ZeroMarkersThinnedDetail =
        "Blanks are shown as zero on an axis with more category slots than it has points of length, so the "
        + "markers of the substituted zeros are drawn at every n-th slot rather than at every one — two markers "
        + "closer than a point are one. The cached points' own markers are all drawn.";

    /// <summary>The detail a clamped line vertex carries — OPEN-35(i).</summary>
    private const string VertexClampedDetail =
        "A plotted value lies more than a million plot heights outside the value axis, so its vertex is held "
        + "there rather than placed where y(v) puts it; the segments to it leave the plot within a ten-thousandth "
        + "of a point of where they would have.";

    /// <summary>
    /// One line series: §2's values, §7's colour, §3.2's stroke and smooth arm, §8's markers.
    /// </summary>
    /// <remarks>
    /// <b>Every line has §8's markers unless its symbol is <c>none</c></b>, as a scatter's has: Excel draws them
    /// without a <c>c:marker</c> on the series, and whatever the plot's own show-markers flag says — 1, 0 or
    /// nothing (measured, FS-05 §3.2).
    /// </remarks>
    private PlottedSeries ReadLineSeries(PlannedPlot member, ChartSeries one, int index, int categoryCount)
    {
        bool hasCache = ReadCache(one, index);
        LineLook look = ReadLook(one, index, categoryCount, Varies(member.Plot)) with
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

        return new PlottedSeries(
            index,
            one.Name ?? PlottedData.FallbackName(index),
            PlottedData.Values(one.Values, categoryCount, Blanks, passOver: !_chart.NotAvailableAsBlank),
            LineSeriesColor(index, one),
            Outline: null,
            hasCache)
        {
            Line = look,
            Varied = PointsListed(look, one),
        };
    }

    /// <summary>
    /// §9: the legend's entry for a point of a chart's one series where the points are not all alike, or
    /// <see langword="null"/> for any other line.
    /// </summary>
    private Func<int, LegendItem>? PointsListed(LineLook look, ChartSeries one) => look.Varied is null && !HasOwnPoints(one)
        ? null
        : slot => look.At(slot) is var point
            ? new LegendItem(string.Empty, null, look with { Stroke = point.Stroke, Marker = point.Marker })
            : default;

    /// <summary>
    /// What a line or scatter series is drawn with: its stroke, its markers, and what its points change.
    /// </summary>
    /// <param name="one">The series.</param>
    /// <param name="index">§7's and §8's series index.</param>
    /// <param name="count">How many points it has room for; a <c>c:dPt</c> past them is no point's.</param>
    /// <param name="vary">Whether its points take the colours of §7's cycle one by one.</param>
    /// <remarks>
    /// <para>
    /// <b>The line's colour is its <c>a:ln</c>'s, and the markers' is not.</b> DrawingML draws a line with its
    /// <c>a:ln</c>, so a colour that states is the polyline's and its legend sample's, and one that states none
    /// takes the cycle's: an <c>a:solidFill</c> beside the <c>a:ln</c> fills nothing a line has. The markers keep
    /// the cycle's colour beside a line of any other — a red line through blue diamonds — until a
    /// <c>c:marker/c:spPr</c> of their own says otherwise (all measured, FS-05 §7).
    /// </para>
    /// <para>
    /// <b>A point's line is the segment that leads to it</b> (measured, FS-05 §7): so a <c>c:dPt</c>'s
    /// <c>a:ln</c> restyles that one segment, and in a series whose colours vary each segment has the colour
    /// of the point it ends at. A point's own <c>c:marker</c> overrides the series' field by field: a
    /// symbol, a size or a paint it does not state is the series'. The fill beside that <c>a:ln</c> is
    /// nobody's: Excel leaves the marker as it is.
    /// </para>
    /// </remarks>
    private LineLook ReadLook(ChartSeries one, int index, int count, bool vary)
    {
        Rgba cycle = CycleLine(index, SeriesCount);
        Rgba color = LineSeriesColor(index, one);
        LineStroke? stroke = StrokeOf(one.Line, color, SeriesLineWidthPt);

        // §8: where nothing states a marker at all, its size goes by the line it stands on.
        double automatic = AutomaticMarkerPt(one.Line);

        WarnUnknownSymbol(one.Marker?.Symbol);
        ReportMarkerPaint(one.Marker?.Fill, one.Marker?.Line);
        SeriesMarker? marker = ResolveMarker(one.Marker, own: null, index, cycle, automatic);

        // A line that states its own colour keeps it; its markers vary all the same.
        Func<int, LinePointLook>? varied = null;
        if (vary)
        {
            varied = point =>
            {
                Rgba own = CycleLine(point, count);
                return new LinePointLook(
                    StrokeOf(one.Line, one.Line?.Color is null ? own : color, SeriesLineWidthPt),
                    ResolveMarker(one.Marker, own: null, point, own, automatic));
            };
        }

        var points = new Dictionary<NumberKey, LinePointLook>();
        foreach (DataPoint point in one.Points)
        {
            if (point.Idx is not { } slot || slot < 0 || slot >= count
                || (point.Marker is null && point.Line is null))
            {
                continue;
            }

            WarnUnknownSymbol(point.Marker?.Symbol);
            ReportMarkerPaint(point.Marker?.Fill, point.Marker?.Line);
            LinePointLook series = varied?.Invoke(slot) ?? new LinePointLook(stroke, marker);
            Rgba inherited = varied is null ? cycle : CycleLine(slot, count);
            points[slot] = new LinePointLook(
                point.Line is { } line
                    ? StrokeOf(line, LineColorOf(line, series.Stroke?.Color ?? inherited, ChartConstruct.SeriesColors), series.Stroke?.WidthPt ?? SeriesLineWidthPt)
                    : series.Stroke,
                point.Marker is null
                    ? series.Marker
                    : ResolveMarker(one.Marker, point.Marker, varied is null ? index : slot, inherited, automatic));
        }

        return new LineLook(stroke, marker, points) { Varied = varied };
    }

    /// <summary>§8: the size of a marker nothing states, on a line of that width.</summary>
    private double AutomaticMarkerPt(LineStyle? line) =>
        Math.Floor((2.0 * Width(line?.WidthPt, SeriesLineWidthPt)) + ChartDefaults.MarkerSizeBasePt);

    /// <summary>The stroke an <c>a:ln</c> asks for, over a colour and a width of the series' own; <see langword="null"/> for <c>a:noFill</c>.</summary>
    private static LineStroke? StrokeOf(LineStyle? line, Rgba color, double widthPt) => line is { NoLine: true }
        ? null
        : new LineStroke(color, Width(line?.WidthPt, widthPt))
        {
            Dash = line?.Dash,
            PresetDash = line is { PresetDash: true },
            FlatEnds = line is { FlatCap: true },
        };

    /// <summary>A line's path in its stroke: with round ends and joins, as Excel draws one that does not state <c>cap="flat"</c> (measured).</summary>
    /// <param name="path">The path.</param>
    /// <param name="pen">The stroke.</param>
    /// <param name="widthPt">The width it is drawn at, which a legend caps.</param>
    private static IrStrokePathOp Stroked(IReadOnlyList<IrPathSeg> path, LineStroke pen, double widthPt) => new(
        path,
        pen.Color.Value,
        widthPt,
        DashOf(pen.Dash, widthPt, roundEnds: !pen.FlatEnds),
        pen.FlatEnds ? IrLineCap.Butt : IrLineCap.Round,
        IrLineJoin.Round);

    /// <summary>§7's colour for one line series — see <see cref="ReadLook"/>'s remarks.</summary>
    private Rgba LineSeriesColor(int index, ChartSeries one) => one.Line is { NoLine: true }
        ? CycleLine(index, SeriesCount)
        : LineColorOf(one.Line, CycleLine(index, SeriesCount), ChartConstruct.SeriesColors);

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

    /// <summary>W4014 for one stated symbol §8 does not know — raised where it is stated, once.</summary>
    private void WarnUnknownSymbol(string? token)
    {
        if (token is not null && MarkerGeometry.Resolve(token, 0).Unknown)
        {
            Warn(ChartWarnings.UnknownMarkerSymbol, [token]);
            Record(ChartConstruct.Markers, FeatureStatus.Approximated, UnknownSymbolDetail);
        }
    }

    /// <summary>§7's entries for a marker's own fill and outline — raised where they are stated, once.</summary>
    private void ReportMarkerPaint(FillStyle? fill, LineStyle? line)
    {
        if (fill is { } stated)
        {
            ReportColorTransforms(stated);
        }

        LineColorOf(line, default, ChartConstruct.SeriesColors);
    }

    /// <summary>
    /// §8's marker for one point: its own <c>c:marker</c> field by field over the series', then the
    /// symbol, the size and the paint.
    /// </summary>
    /// <param name="series">The series' <c>c:marker</c>, or <see langword="null"/>.</param>
    /// <param name="own">The point's own <c>c:marker</c>, or <see langword="null"/>.</param>
    /// <param name="index">§8's series index, for the <c>auto</c> cycle.</param>
    /// <param name="color">§7's colour of the series, or of the point — the marker's fill unless something overrides it.</param>
    /// <param name="automaticPt">Its side when there is no <c>c:marker</c> at all.</param>
    /// <returns>The marker, or <see langword="null"/> when the point draws none.</returns>
    private SeriesMarker? ResolveMarker(Marker? series, Marker? own, int index, Rgba color, double automaticPt)
    {
        (MarkerSymbol symbol, _) = MarkerGeometry.Resolve(own?.Symbol ?? series?.Symbol, index);
        if (symbol == MarkerSymbol.None)
        {
            return null;
        }

        double size = Size(own?.SizePt) ?? Size(series?.SizePt)
            ?? (own is null && series is null ? automaticPt : ChartDefaults.MarkerSizePt);
        FillStyle? fill = own?.Fill ?? series?.Fill;
        LineStyle? line = own?.Line ?? series?.Line;

        Rgba? fillColor = fill switch
        {
            null => color,
            { Kind: FillKind.None } => null,
            { Kind: FillKind.Solid, Solid: { } solid } => solid,
            { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture } => fill.FirstStopOrForeground ?? color,
            _ => color,
        };

        // Excel edges every marker in its series' colour, one with a fill of its own too, unless the marker
        // states its outline.
        Rgba? outline = line switch
        {
            null => color,
            { NoLine: true } => null,
            _ => line.Color ?? fillColor ?? color,
        };

        double width = Width(line?.WidthPt, LineWidthPt);
        if (outline is null && Rich(fill) is { } rich && !MarkerGeometry.IsFilled(symbol))
        {
            // Lines that take the colour of the fill for want of one of their own.
            Simplified(rich);
        }

        return new SeriesMarker(symbol, size, new MarkerPaint(fillColor, outline, width)
        {
            Dash = DashOf(line?.Dash, width),
            RichFill = Rich(fill),
        })
        {
            // §7.2: black in the plot, and in the legend what a bar of the series would be filled with.
            SampleFill = _isBlackAndWhite && fill is null ? ChartBlackAndWhite.Paint(index) : null,
        };
    }

    /// <summary>How a marker's shape is filled that has more than one colour, or <see langword="null"/> for one that has not.</summary>
    private Action<IReadOnlyList<IrPathSeg>>? Filled(SeriesMarker marker) => marker.Paint.RichFill is { } rich
        ? path => Paint(_ops, path, marker.Paint.Fill, rich)
        : null;

    /// <summary>
    /// §3.2 for one planned line plot: per series in document order, its polylines and then its markers.
    /// </summary>
    /// <param name="plotRect">§4 step 5's <c>rect_plot</c>.</param>
    /// <param name="slots">
    /// The category axis's slots, which the group shares: a vertex's x is
    /// <see cref="CategorySlots.Centre"/>, so a <c>c:orientation</c> of <c>maxMin</c> mirrors the line
    /// with the bars, the areas and the axis's own marks.
    /// </param>
    /// <param name="plot">The line plot and its series.</param>
    /// <param name="scale">The value axis's scale.</param>
    /// <param name="bare">Takes the markers of series without a line, which Excel paints after those with one (measured).</param>
    /// <remarks>
    /// <para>
    /// <b>Markers after the polyline of the same series</b>, and series in document order, so a later
    /// series' line paints over an earlier series' markers — §4 step 7's "series (document order)".
    /// </para>
    /// <para>
    /// <b>§6, run by run.</b> <c>gap</c> breaks the polyline wherever a slot is blank and draws a run of two
    /// or more numeric points; a run of one draws no segment, and its marker still draws, because §8's
    /// markers are per numeric point (FS-05 <c>OPEN-35</c>(b)). <c>span</c> joins the numeric neighbours
    /// across a blank with one straight segment, so a series is one run. <c>zero</c> substitutes 0 for every
    /// blank, so a series is one run over every slot; a stretch of blanks is a straight line at <c>y(0)</c>,
    /// and only the vertices that shape it are written — see <see cref="AddZeros"/>.
    /// </para>
    /// </remarks>
    private void PaintLines(
        IrRect plotRect,
        CategorySlots slots,
        PlotSeries plot,
        ValueScale scale,
        List<IrOp> bare)
    {
        ChartConstruct family = FamilyConstruct(plot.Plot);
        bool clamped = false;
        bool thinned = false;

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

            // A stacked line runs through the tops of its stack, and on through a blank (measured).
            SeriesValues drawn = one.Drawn;
            int categoryCount = drawn.SlotCount;
            var strokes = new List<IrOp>();
            foreach (List<LineVertex> run in Runs(drawn, categoryCount, look.Smooth, slots.Centre, Y))
            {
                StrokeRun(run, look, strokes);
            }

            Clipped(plotRect, strokes);
            if (!look.HasMarkers)
            {
                continue;
            }

            int substituted = 0;
            int from = _ops.Count;
            foreach ((int index, double value, bool zero) in MarkerPoints(drawn, categoryCount, BoundarySkip(slots.Length, categoryCount)))
            {
                substituted += zero ? 1 : 0;
                PaintMarker(plotRect, look.At(index).Marker, slots.Centre(index), Y(value));
            }

            if (look.Stroke is null)
            {
                Keep(bare, from);
            }

            thinned |= drawn.BlanksAreZero
                && substituted < drawn.SlotCount - drawn.Points.Count - drawn.Passed.Count;
        }

        if (clamped)
        {
            Record(family, FeatureStatus.Approximated, VertexClampedDetail);
        }

        if (thinned)
        {
            Record(ChartConstruct.Markers, FeatureStatus.Approximated, ZeroMarkersThinnedDetail);
        }
    }

    /// <summary>
    /// One marker, outside §4 step 7's clip: a marker of a point on the plot's edge is drawn whole, over the
    /// axis, and one of a point past the edge is not drawn at all (measured, FS-05 §8).
    /// </summary>
    private void PaintMarker(IrRect plotRect, SeriesMarker? marker, double x, double y)
    {
        if (marker is not null
            && x >= plotRect.X - EdgeSlack && x <= plotRect.X + plotRect.W + EdgeSlack
            && y >= plotRect.Y - EdgeSlack && y <= plotRect.Y + plotRect.H + EdgeSlack)
        {
            MarkerGeometry.Draw(marker.Symbol, x, y, marker.SizePt, marker.Paint, _ops, Filled(marker));
        }
    }

    /// <summary>How far past the plot's edge a point may be computed and still be on it, in points.</summary>
    private const double EdgeSlack = 1e-6;

    /// <summary>
    /// One run of a line as its strokes: one path, or — where points have looks of their own — one for every
    /// stretch of segments of one look.
    /// </summary>
    private static void StrokeRun(List<LineVertex> run, LineLook look, List<IrOp> body)
    {
        bool one = look.OneStroke;
        int from = 0;
        while (from + 1 < run.Count)
        {
            LineStroke? stroke = one ? look.Stroke : look.At(run[from + 1].Point).Stroke;
            int to = one ? run.Count - 1 : from + 1;
            while (to + 1 < run.Count && look.At(run[to + 1].Point).Stroke == stroke)
            {
                to++;
            }

            if (stroke is { } pen)
            {
                body.Add(Stroked(Segments(run, from, to, look.Smooth), pen, pen.WidthPt));
            }

            from = to;
        }
    }

    /// <summary>
    /// The segments of a run between two of its vertices: straight, or §3.6's uniform Catmull-Rom curve
    /// through the run's points, one cubic Bézier per interval, the ends closed by reflection.
    /// </summary>
    private static List<IrPathSeg> Segments(List<LineVertex> run, int from, int to, bool smooth)
    {
        var path = new List<IrPathSeg>(to - from + 1) { new('M', [run[from].X, run[from].Y]) };
        bool curve = smooth && run.Count > 2;
        for (int at = from; at < to; at++)
        {
            LineVertex start = run[at];
            LineVertex end = run[at + 1];
            if (!curve)
            {
                path.Add(new IrPathSeg('L', [end.X, end.Y]));
                continue;
            }

            (double afterX, double beforeX) = Controls(run, at, static vertex => vertex.X);
            (double afterY, double beforeY) = Controls(run, at, static vertex => vertex.Y);
            path.Add(new IrPathSeg(
                'C',
                [
                    afterX,
                    afterY,
                    beforeX,
                    beforeY,
                    end.X,
                    end.Y,
                ]));
        }

        return path;
    }

    /// <summary>The control point after a vertex of §3.6's curve and the one before the next, along one coordinate.</summary>
    private static (double After, double Before) Controls(List<LineVertex> run, int at, Func<LineVertex, double> of)
    {
        double start = of(run[at]);
        double end = of(run[at + 1]);
        double before = at > 0 ? of(run[at - 1]) : (2.0 * start) - end;
        double after = at + 2 < run.Count ? of(run[at + 2]) : (2.0 * end) - start;
        return (start + ((end - before) / 6.0), end - ((after - start) / 6.0));
    }

    /// <summary>The turning points of the curves through some runs, along one coordinate, in its own units.</summary>
    private static IEnumerable<double> CurveReach(IEnumerable<List<LineVertex>> runs, Func<LineVertex, double> of)
    {
        foreach (List<LineVertex> run in runs)
        {
            for (int at = 0; run.Count > 2 && at + 1 < run.Count; at++)
            {
                double p0 = of(run[at]);
                double p3 = of(run[at + 1]);
                (double p1, double p2) = Controls(run, at, of);

                // Where the cubic Bézier's derivative a·t² + b·t + c is zero.
                double a = p3 - p0 + (3.0 * (p1 - p2));
                double b = 2.0 * (p0 - (2.0 * p1) + p2);
                double c = p1 - p0;
                double root = Math.Sqrt(Math.Max(0.0, (b * b) - (4.0 * a * c)));
                foreach (double t in a == 0.0 ? [-c / b] : new[] { (-b + root) / (2.0 * a), (-b - root) / (2.0 * a) })
                {
                    double s = 1.0 - t;
                    double value = (s * s * s * p0) + (3.0 * s * s * t * p1) + (3.0 * s * t * t * p2) + (t * t * t * p3);
                    if (t > 0.0 && t < 1.0 && double.IsFinite(value))
                    {
                        yield return value;
                    }
                }
            }
        }
    }

    /// <summary>
    /// §6's runs for one series, each the vertices of one polyline, and only runs of two vertices or more.
    /// </summary>
    private IEnumerable<List<LineVertex>> Runs(
        SeriesValues values,
        int categoryCount,
        bool smooth,
        Func<int, double> x,
        Func<double, double> y)
    {
        var run = new List<LineVertex>();
        if (values.BlanksAreZero)
        {
            int next = 0;
            foreach ((int slot, double value) in values.Points)
            {
                Zeros(next, slot - 1);
                run.Add(new LineVertex(slot, x(slot), y(value)));
                next = slot + 1;
            }

            Zeros(next, categoryCount - 1);
            if (run.Count >= 2)
            {
                yield return run;
            }

            yield break;
        }

        bool span = Blanks == DisplayBlanks.Span;
        foreach ((int slot, double value) in values.Points)
        {
            if (!span && run.Count > 0 && !values.Passed.Fill(run[^1].Point, slot))
            {
                if (run.Count >= 2)
                {
                    yield return run;
                }

                run = [];
            }

            run.Add(new LineVertex(slot, x(slot), y(value)));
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

        void Zero(long slot) => run.Add(new LineVertex((int)slot, x((int)slot), y(0.0)));
    }

    /// <summary>
    /// The vertices a stretch of substituted zeros needs, from one index to another: its two ends, and one
    /// more inside each of them for a curve, whose tangent there is taken from the neighbours.
    /// </summary>
    /// <remarks>
    /// The vertices between are on one line with them and change nothing a stroke draws, while a declared
    /// <c>c:ptCount</c> nothing in the part pays for would otherwise be one vertex each (FS-05
    /// <c>OPEN-35</c>(h), the reasoning <see cref="SeriesValues"/>'s remarks give).
    /// </remarks>
    private static void AddZeros(long from, long to, bool smooth, Action<long> add)
    {
        int inside = smooth ? 2 : 1;
        for (long at = from; at <= to; at++)
        {
            add(at);
            if (at - from == inside - 1 && to - at > inside)
            {
                at = to - inside;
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

            if (!values.Passed.Has(slot))
            {
                yield return (slot, 0.0, true);
            }
        }

        for (; at < points.Count; at++)
        {
            yield return (points[at].Slot, points[at].Value, false);
        }
    }
}

/// <summary>One vertex of a polyline and the point it is.</summary>
/// <param name="Point">The point's index in its series.</param>
/// <param name="X">Its x, in sheet points.</param>
/// <param name="Y">Its y.</param>
internal readonly record struct LineVertex(int Point, double X, double Y);
