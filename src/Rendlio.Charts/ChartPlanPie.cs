using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.3 for one chart: the pie, over §4 steps 1–3 and 7–8, with the axis steps 4–6 skipped.
/// </summary>
/// <remarks>
/// <para>
/// <b>What §3.3 states, and what it was measured to be.</b> First <c>c:ser</c> only; a numeric point
/// plots at its magnitude, so a negative value takes a slice of the size its magnitude earns and a
/// zero or non-numeric one draws none, keeps its colour slot and raises W4008. Slice <c>i</c> sweeps
/// <c>|v_i| / Σ|v| × 360°</c> clockwise from <c>c:firstSliceAng</c> (default 0, 12 o'clock), in point
/// order; the centre is the plot rectangle's and the radius is half its shorter side.
/// </para>
/// <para>
/// <b>What is not drawn, and what says so.</b> Both of §3.3's explosion arms are the M1S one:
/// drawn unexploded, W4007, <c>F-CHT-pie-explosion</c> <c>approximated</c>. Data labels are §4 step
/// 8's, W4013, exactly as the bar families report them. Leader lines are OUT. Every reading this
/// family needed where §3.3 is silent is FS-05 <c>OPEN-38</c>, lettered; the code below names the
/// letter where it takes one.
/// </para>
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail §3.3's M1S explosion arm carries.</summary>
    private const string PieExplosionDetail =
        "A data point's own c:explosion pulls one slice out by an amount FS-05 §3.3 has not measured "
        + "(Open 21); that slice is drawn where the unexploded pie has it.";

    /// <summary>The 3-D pie's chart-type element, which this plan draws flat.</summary>
    private const string FlatPieElement = "pie3DChart";

    /// <summary>The detail a 3-D pie carries.</summary>
    private const string FlatPieDetail =
        "A 3-D pie is drawn as the flat pie of the same slices, in the same colours and turned by the same "
        + "angle; its tilt, its depth and its side wall are not (FS-05 §3.10).";

    /// <summary>The detail a pie with no slice to draw carries — FS-05 OPEN-38(b).</summary>
    private const string PieEmptyDetail =
        "No point of this pie's first series is a non-zero number, so FS-05 §3.3 has no slice to "
        + "draw; the chart area, its title and its legend are drawn and the plot is left empty. "
        + "§3.3 states nothing for a pie with no slice at all (OPEN-38).";

    /// <summary>The detail a frame with no room for a pie carries.</summary>
    private const string PieNoRoomDetail =
        "FS-05 §3.3's radius, half the plot rectangle's shorter side, is not positive in "
        + "this frame once §4 steps 1-3 have taken the title band and the legend reserve, so no slice "
        + "is drawn. The chart area, its border, its title and its legend are.";

    /// <summary>The detail §2's clamped-count arm carries on a pie — FS-05 OPEN-32(n).</summary>
    private const string PieCategoryCountClampedDetail =
        "This pie's series declares more points than a c:numRef range can address — more than a "
        + "worksheet column has rows — so the points past that are not laid out. §2 states no bound "
        + "on c:ptCount and FS-05 Open 15 records that FS-12 §5 caps no part of a chart's cached "
        + "data; this is the documented fallback (OPEN-32).";

    /// <summary>The detail every axis a pie's plot area declares carries — FS-05 OPEN-38(k).</summary>
    private const string PieAxisDetail =
        "A pie has no axes — FS-05 §4 skips steps 4 to 6 for it — so this axis the plot area "
        + "declares is not drawn, and neither are its gridlines, its number format or its title "
        + "(OPEN-38).";

    /// <summary>The detail a pie category label's dropped format segments carry — OPEN-38(n).</summary>
    private const string PieLabelFormatDetail =
        "A category's number format asks for a cell-width fill, an alignment skip or a section "
        + "colour, none of which a legend entry has; the entry carries the format's literal text at "
        + "FS-05 §7's colour, the reading OPEN-32 takes for an axis label (OPEN-38).";

    /// <summary>The §12 row the pie's own occurrences go to: its own, or — for a 3-D one — the row of the families drawn as another.</summary>
    private ChartConstruct _pie = ChartConstruct.Pie;

    /// <summary>
    /// §3.3's pipeline over the first <c>c:pieChart</c>, or <see langword="null"/> when the part
    /// carries none — which leaves it §12's.
    /// </summary>
    private ChartPlan? BuildPie()
    {
        ChartPlot? chosen = null;
        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (plot.Element is "pieChart" or FlatPieElement)
            {
                chosen = plot;
                break;
            }
        }

        if (chosen is null)
        {
            return null;
        }

        // Settled: this chart renders. Every other child is §1's W4002 — a second pie included,
        // since §3.3 gives one pie one centre and states nothing for two.
        ReportOtherPlots(chosen);

        // A 3-D pie is drawn as the flat pie of the same slices, and named: F-CHT-other, the row §12
        // gives it, at what was drawn.
        if (string.Equals(chosen.Element, FlatPieElement, StringComparison.Ordinal))
        {
            _pie = ChartConstruct.Other;
            Record(_pie, FeatureStatus.Approximated, FlatPieDetail);
        }
        else
        {
            Record(_pie, FeatureStatus.Rendered);
        }

        ReportLook();
        ReportPieAxes();
        PieData pie = ReadPie(chosen);

        // §4 steps 1–3, then step 5: "pie skips 4–6", so the plot rectangle is what the title band
        // and the legend reserve leave of the inner rect.
        IrRect inner = PaintFrameAndInner();
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(inner, PieItems(pie, inner));

        // A pie has no labels outside its plot, so both of §4.5's targets are the rectangle itself.
        IrRect body = legend?.Remaining ?? inner;
        IrRect plotRect = ReadManualPlot(body)?.Rect ?? body;

        // §4 step 7's paint order with the axis layers taken out: chart fill (already down), the plot area's
        // fill and border where the file states them, the slices, the title, the legend.
        if (_chart.PlotArea.Fill is not null)
        {
            PaintPlotFill(plotRect);
        }

        PaintPlotBorder(plotRect);
        PaintPie(plotRect, pie);
        PaintTitle(inner);
        PaintLegend(legend);
        ReportDataLabels([chosen]);

        Flush();
        return new ChartPlan(_ops);
    }

    /// <summary>
    /// Every axis a pie's plot area declares: not drawn, and reported rather than passed over.
    /// </summary>
    /// <remarks>
    /// Excel writes no axis into a pie's plot area, so this is markup another writer produced. §12
    /// reports an axis wherever the element appears, and a renderer that took over from it and said
    /// nothing would turn the axis's entry into a silence — FS-05 <c>OPEN-38</c>(k).
    /// </remarks>
    private void ReportPieAxes()
    {
        foreach (ChartAxis axis in _chart.PlotArea.Axes)
        {
            Record(
                axis.Kind switch
                {
                    AxisKind.Value => ChartConstruct.AxisValue,
                    AxisKind.Date => ChartConstruct.DateAxis,
                    _ => ChartConstruct.AxisCategory,
                },
                FeatureStatus.Unsupported,
                PieAxisDetail);

            if (axis.MajorGridlines || axis.MinorGridlines)
            {
                Record(ChartConstruct.Gridlines, FeatureStatus.Unsupported, PieAxisDetail);
            }

            if (axis.NumberFormat is not null)
            {
                Record(ChartConstruct.AxisNumberFormat, FeatureStatus.Unsupported, PieAxisDetail);
            }

            if (axis.Title is not null)
            {
                Record(ChartConstruct.Title, FeatureStatus.Unsupported, PieAxisDetail);
            }
        }
    }

    /// <summary>
    /// §3.3 over the plot's first series: which points become slices, what colour each takes, and
    /// every report entry those two decisions owe.
    /// </summary>
    private PieData ReadPie(ChartPlot plot)
    {
        // §3.3: "First c:ser only; extra series → W4006, skipped."
        if (plot.Series.Count > 1)
        {
            Warn(ChartWarnings.PieExtraSeriesSkipped, [plot.Series.Count - 1]);
        }

        // §3.3's M1S arm, for both of its explosion arms: a slice drawn where an exploded one was
        // asked for is the deviation, whichever element asked.
        double explosion = plot.Series.Count > 0 && plot.Series[0].Explosion is > 0 and var stated
            ? Math.Min(stated, ChartDefaults.MaxExplosion) / 100.0
            : 0.0;
        if (explosion > 0.0)
        {
            Record(ChartConstruct.PieExplosion, FeatureStatus.Rendered);
        }

        if (PointExploded(plot))
        {
            Warn(ChartWarnings.PieExplosionIgnored, []);
            Record(ChartConstruct.PieExplosion, FeatureStatus.Approximated, PieExplosionDetail);
        }

        // §3.3: "A0 = firstSliceAng degrees (default 0)" — which a 3-D pie states as the turn of its view.
        // Not range-checked: ChartMath reduces any angle modulo a full turn exactly, so 450 draws where 90
        // does.
        double start = _pie == ChartConstruct.Other ? _chart.RotationY ?? 0.0 : plot.FirstSliceAng ?? 0;

        if (plot.Series.Count == 0)
        {
            Record(_pie, FeatureStatus.Approximated, PieEmptyDetail);
            return new PieData(null, 0, [], start, static _ => default);
        }

        ChartSeries series = plot.Series[0];
        if (series.Values is not { HasCache: true })
        {
            Warn(ChartWarnings.SeriesHasNoCache, [series.Name ?? PlottedData.FallbackName(0)]);
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, NoCacheDetail);
        }

        // §3.3: "category count n from the first series' cache" — the extra series are skipped and
        // count for nothing, OPEN-38(i).
        (int count, bool clamped) = PlottedData.CategoryCount([series]);
        if (clamped)
        {
            Record(_pie, FeatureStatus.Approximated, PieCategoryCountClampedDetail);
        }

        // §3.3: "varyColors default 1 for pie". An explicit 0 colours every slice as the series, and so
        // does a fill the series states, whatever varyColors says (measured) — OPEN-38(d).
        bool vary = (plot.VaryColors ?? true) && series.Fill is null;
        bool noFill = series.Fill is { Kind: FillKind.None };
        Rgba seriesColor = vary ? default : SeriesColor(0, series.Fill);
        Rgba Base(int slot) => vary ? CycleColor(slot, count) : seriesColor;

        SortedDictionary<int, DataPoint> points = PointOverrides(series, count);
        var fills = new Dictionary<int, Rgba?>();
        foreach ((int slot, DataPoint point) in points)
        {
            if (point.Fill is { } fill)
            {
                fills[slot] = PointColor(fill, Base(slot));
            }
        }

        // One look per point, which its slice and its legend entry share.
        LegendItem Look(int slot) => new(
            string.Empty,
            fills.TryGetValue(slot, out Rgba? own) ? own : noFill ? null : Base(slot),
            Line: null)
        {
            Outline = OutlineOf(points.GetValueOrDefault(slot)?.Line ?? series.Line, vary ? slot : 0),
        };

        var slices = new List<PieSlice>();
        foreach ((int slot, double? value) in StatedValues(series, count))
        {
            // §3.3: "a numeric point plots at its magnitude — |v|", and "a zero or non-numeric point
            // draws no slice, consumes its colour slot and raises W4008". The slot is consumed by
            // construction: the colour is indexed by the point, not by the slices drawn so far.
            if (value is not { } number || !double.IsFinite(number) || number == 0.0)
            {
                Warn(ChartWarnings.PieValueSkipped, [slot]);
                continue;
            }

            LegendItem look = Look(slot);
            slices.Add(new PieSlice(slot, Math.Abs(number), look.Color, Base(slot), look.Outline));
        }

        if (slices.Count == 0)
        {
            Record(_pie, FeatureStatus.Approximated, PieEmptyDetail);
        }

        return new PieData(series, count, slices, start, Look) { Explosion = explosion };
    }

    /// <summary>Whether a <c>c:dPt</c> pulls its own slice out — §3.3's arm whose offset is not measured.</summary>
    private static bool PointExploded(ChartPlot plot) =>
        plot.Series.Take(1).Any(static series => series.Points.Any(static point => point.Explosion is > 0));

    /// <summary>
    /// The series' <c>c:dPt</c> elements by the point they name, the last one winning a point two
    /// of them name — OPEN-38(i).
    /// </summary>
    private static SortedDictionary<int, DataPoint> PointOverrides(ChartSeries series, int count)
    {
        var points = new SortedDictionary<int, DataPoint>();
        foreach (DataPoint point in series.Points)
        {
            if (point.Idx is { } slot && slot >= 0 && slot < count)
            {
                points[slot] = point;
            }
        }

        return points;
    }

    /// <summary>
    /// The points the value cache states, by slot, ascending — the last one winning a slot two of
    /// them name, and a value that is not a number carried as <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// <b>Over the points the cache states, not the slots it declares</b> — OPEN-38(c). A slot no
    /// point names is §6's blank, which §6 handles for a pie in both of its arms ("pie slice
    /// skipped", and a zero that draws nothing) and names no code for; raising W4008 per declared
    /// slot would turn a <c>c:ptCount</c> nothing in the part pays for into that many warnings.
    /// </remarks>
    private static SortedDictionary<int, double?> StatedValues(ChartSeries series, int count)
    {
        var values = new SortedDictionary<int, double?>();
        if (series.Values is not { HasCache: true } cache)
        {
            return values;
        }

        foreach (CachePoint point in cache.Points)
        {
            if (point.Idx is { } slot && slot >= 0 && slot < count)
            {
                values[slot] = point.Number;
            }
        }

        return values;
    }

    /// <summary>§7's colour for one point whose <c>c:dPt</c> states a fill.</summary>
    /// <param name="fill">The point's fill.</param>
    /// <param name="baseColor">What the point would take without it.</param>
    /// <returns>The colour, or <see langword="null"/> for <c>a:noFill</c> — OPEN-38(g).</returns>
    private Rgba? PointColor(FillStyle fill, Rgba baseColor)
    {
        switch (fill)
        {
            case { Kind: FillKind.Solid, Solid: { } solid }:
                ReportColorTransforms(fill);
                return solid;

            case { Kind: FillKind.None }:
                return null;

            // §7: "gradient/pattern/picture fills → solid of first stop/foreground, W4015,
            // approximated" — on a point exactly as on a series.
            case { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture }:
                Warn(ChartWarnings.FillApproximatedAsSolid, []);
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, SolidFillDetail);
                ReportColorTransforms(fill);
                return fill.FirstStopOrForeground ?? baseColor;

            default:
                return baseColor;
        }
    }

    /// <summary>§9's pie arm: one entry per category in point order, swatch = the slice's own look.</summary>
    private List<LegendItem> PieItems(PieData pie, IrRect inner)
    {
        if (_chart.Legend is null || pie.Series is null || pie.CategoryCount == 0)
        {
            return [];
        }

        var labels = CategoryLabels.Of([pie.Series], pie.CategoryCount, FormatPointLabel);
        return PointItems(labels.Count, slot => labels[slot], inner, pie.Look);
    }

    /// <summary>A numeric category through FS-02, reported against the legend that shows it.</summary>
    private string FormatPointLabel(double value, string? formatCode)
    {
        string text = FormatText(value, formatCode, out bool lossy);
        if (lossy)
        {
            Record(ChartConstruct.Legend, FeatureStatus.Approximated, PieLabelFormatDetail);
        }

        return text;
    }

    /// <summary>
    /// §3.3's geometry, wrapped in §4 step 7's <c>save</c>/<c>clipRect</c>/<c>restore</c>.
    /// </summary>
    private void PaintPie(IrRect plotRect, PieData pie)
    {
        if (pie.Slices.Count == 0)
        {
            return;
        }

        // §3.3: the plot rectangle's own circle. An exploded pie fills the same one: the radius gives way for
        // the offset (measured). The negated test is what catches a NaN.
        double radius = Math.Min(plotRect.W, plotRect.H) / 2.0 / (1.0 + pie.Explosion);
        if (!(radius > 0.0))
        {
            Record(_pie, FeatureStatus.Approximated, PieNoRoomDetail);
            return;
        }

        double centreX = plotRect.X + (plotRect.W / 2.0);
        double centreY = plotRect.Y + (plotRect.H / 2.0);

        // §3.3: "sum = Σ|v|". Two finite magnitudes near the top of the double range sum to an
        // infinity, and every sweep would then be zero; dividing each by the largest first is the
        // same ratio in a range that cannot overflow — OPEN-38(l).
        double sum = 0.0;
        double largest = 0.0;
        foreach (PieSlice slice in pie.Slices)
        {
            sum += slice.Magnitude;
            largest = Math.Max(largest, slice.Magnitude);
        }

        double scale = 1.0;
        if (!double.IsFinite(sum))
        {
            scale = largest;
            sum = 0.0;
            foreach (PieSlice slice in pie.Slices)
            {
                sum += slice.Magnitude / scale;
            }
        }

        bool whole = pie.Slices.Count == 1;
        var body = new List<IrOp>(pie.Slices.Count * 2);
        double boundary = pie.StartDegrees;
        foreach (PieSlice slice in pie.Slices)
        {
            // §3.3: "slice i sweep θ_i = |v_i|/sum × 360°, drawn clockwise in point order". The
            // running boundary is what the next slice starts from, so two neighbours share an edge
            // to the last bit.
            double next = boundary + (slice.Magnitude / scale / sum * ChartMath.FullTurnDegrees);

            // §3.3: each slice's apex moves out along its own middle angle.
            (double apexX, double apexY) = pie.Explosion > 0.0
                ? PieGeometry.Point(centreX, centreY, pie.Explosion * radius, (boundary + next) / 2.0)
                : (centreX, centreY);
            IReadOnlyList<IrPathSeg> wedge = PieGeometry.Slice(apexX, apexY, radius, boundary, next);

            if (wedge.Count > 0)
            {
                if (slice.Fill is { } fill)
                {
                    body.Add(new IrFillPathOp(wedge, fill.Value, IrFillRule.Nonzero));
                }

                // §3.3 states no outline; §3.1's "c:spPr/a:ln honoured when explicit" is read across
                // to a slice, with the bar arm's colour and width defaults and a round join, so a
                // thin wedge's apex does not mitre into a spike — OPEN-38(f). A slice that is the
                // whole pie strokes its circle alone: the radius to its arc start is the fill's
                // construction line, not an edge it has.
                if (slice.Outline is { NoLine: false } outline)
                {
                    body.Add(new IrStrokePathOp(
                        whole
                            ? PieGeometry.Slice(apexX, apexY, radius, boundary, next, fromCentre: false)
                            : wedge,
                        LineColorOf(outline, slice.Fill ?? slice.BaseColor, ChartConstruct.SeriesColors).Value,
                        Width(outline.WidthPt, SeriesLineWidthPt),
                        Join: IrLineJoin.Round));
                }
            }

            boundary = next;
        }

        Clipped(plotRect, body);
    }
}

/// <summary>One slice §3.3 draws.</summary>
/// <param name="Slot">The point's index in the series — §7's <c>j</c> for its colour.</param>
/// <param name="Magnitude">§3.3's <c>|v|</c>: positive and finite.</param>
/// <param name="Fill">The slice's fill, or <see langword="null"/> for a point whose <c>c:dPt</c> says <c>a:noFill</c>.</param>
/// <param name="BaseColor">The colour the point takes from §7 alone — an outline's fallback.</param>
/// <param name="Outline">The <c>a:ln</c> the point or its series states, or <see langword="null"/>.</param>
internal readonly record struct PieSlice(
    int Slot,
    double Magnitude,
    Rgba? Fill,
    Rgba BaseColor,
    LineStyle? Outline);

/// <summary>§3.3's reading of one pie plot.</summary>
/// <param name="Series">The first series — the one §3.3 draws — or <see langword="null"/> for a plot with none.</param>
/// <param name="CategoryCount">§2's <c>n</c>, over that series alone.</param>
/// <param name="Slices">The slices, in point order.</param>
/// <param name="StartDegrees">§3.3's <c>A0</c>: <c>c:firstSliceAng</c>, or 0.</param>
/// <param name="Look">What one point is drawn with: its slice, if it has one, and its legend entry.</param>
internal sealed record PieData(
    ChartSeries? Series,
    int CategoryCount,
    IReadOnlyList<PieSlice> Slices,
    double StartDegrees,
    Func<int, LegendItem> Look)
{
    /// <summary>The series' <c>c:explosion</c>, as a fraction of the drawn radius.</summary>
    internal double Explosion { get; init; }
}
