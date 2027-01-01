using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.3 and §3.7 for one chart: the pie and the doughnut, over §4 steps 1–3 and 7–8, with the axis steps 4–6
/// skipped.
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
/// <b>A doughnut is a pie of rings.</b> Each series is one, the first inside, all of one width, round a hole that is
/// <c>c:holeSize</c> percent of the whole; a pie is the one ring without a hole. Several of both in one plot area stand
/// on one centre and are drawn over each other in the file's order, which is how a gauge gets its needle.
/// </para>
/// <para>
/// <b>Pulled out.</b> A series' own explosion shrinks the pie to make room for itself, a single slice's does
/// not: that one stops at the chart's edge. The labels of the slices are
/// <c>ChartPlanLabels.cs</c>'s. Every reading this
/// family needed where §3.3 is silent is FS-05 <c>OPEN-38</c>, lettered; the code below names the
/// letter where it takes one.
/// </para>
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The 3-D pie's chart-type element, which this plan draws flat.</summary>
    private const string FlatPieElement = "pie3DChart";

    /// <summary>The detail a 3-D pie carries.</summary>
    private const string FlatPieDetail =
        "A 3-D pie is drawn as the flat pie of the same slices, in the same colours and turned by the same "
        + "angle; its tilt, its depth and its side wall are not.";

    /// <summary>The detail a pie with no slice to draw carries — FS-05 OPEN-38(b).</summary>
    private const string PieEmptyDetail =
        "No point of this pie is a number other than zero, so there is no slice to draw; the chart area, its "
        + "title and its legend are drawn and the plot is left empty.";

    /// <summary>The detail a frame with no room for a pie carries.</summary>
    private const string PieNoRoomDetail =
        "The title and the legend leave this pie no room, so no slice is drawn. The chart area, its border, its "
        + "title and its legend are.";

    /// <summary>The detail §2's clamped-count arm carries on a pie — FS-05 OPEN-32(n).</summary>
    private const string PieCategoryCountClampedDetail =
        "This pie's series declares more points than a range of a worksheet can hold (more than a column has "
        + "rows), so the points past that are not laid out.";

    /// <summary>The detail every axis a pie's plot area declares carries — FS-05 OPEN-38(k).</summary>
    private const string PieAxisDetail =
        "A pie has no axes, so this axis that the plot area declares is not drawn, and neither are its "
        + "gridlines, its number format or its title.";

    /// <summary>A pie or a doughnut, whose slices this file draws.</summary>
    private static bool IsRound(ChartPlot plot) => plot.Element is "pieChart" or "doughnutChart";

    /// <summary>One of those or a 3-D pie, which is drawn as if it were flat.</summary>
    private static bool IsPie(ChartPlot plot) => IsRound(plot) || plot.Element is FlatPieElement;

    /// <summary>
    /// §3.3's pipeline over the part's pies and doughnuts, of which <paramref name="first"/> is the first.
    /// </summary>
    private ChartPlan BuildPie(ChartPlot first)
    {
        // Settled: this chart renders. Pies and doughnuts share one circle (measured, §3.7); a 3-D pie is alone, and every
        // child of another family is §1's W4002.
        bool flat = string.Equals(first.Element, FlatPieElement, StringComparison.Ordinal);
        List<ChartPlot> plots = flat ? [first] : [.. _chart.PlotArea.Plots.Where(IsRound)];
        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (!plots.Contains(plot))
            {
                ReportOmittedPlot(plot);
            }
            else
            {
                // A 3-D pie is drawn as the flat pie of the same slices, and named at what was drawn.
                Record(ConstructOf(plot), flat ? FeatureStatus.Approximated : FeatureStatus.Rendered, flat ? FlatPieDetail : null);
            }
        }

        ReportLook();
        ReportPieAxes();
        List<PiePlot> pies = [.. plots.Select(plot => ReadPie(plot, several: plots.Count > 1))];
        if (pies.All(static pie => pie.Rings.All(static ring => ring.IsEmpty)))
        {
            Record(ConstructOf(first), FeatureStatus.Approximated, PieEmptyDetail);
        }

        // §4 steps 1–3, then step 5: "pie skips 4–6", so the plot rectangle is what the title band
        // and the legend reserve leave of the inner rect.
        IrRect inner = PaintFrameAndInner(listed: true);
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(inner, PieItems(pies, inner));

        // A pie has no labels outside its plot, so both of §4.5's targets are the rectangle itself.
        IrRect body = legend?.Remaining ?? inner;
        ManualPlot? manual = ReadManualPlot(body);
        IrRect plotRect = manual?.Rect ?? body;

        // §4 step 7's paint order with the axis layers taken out: chart fill (already down), the plot area's
        // fill and border where the file states them, the slices, the title, the legend.
        PaintPies(plotRect, pies, laidOut: manual is not null);
        PaintTitle(inner);
        PaintLegend(legend);
        PaintButtons();
        return Finished();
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
    /// §3.3 over one plot: which series it draws — a pie its first, a doughnut all of them (§3.7).
    /// </summary>
    /// <param name="plot">The plot.</param>
    /// <param name="several">Whether it shares its circle with another, and each series then has one colour.</param>
    private PiePlot ReadPie(ChartPlot plot, bool several)
    {
        // §3.3: "First c:ser only; extra series → W4006, skipped."
        bool rings = plot.Element is "doughnutChart";
        if (!rings && plot.Series.Count > 1)
        {
            Warn(ChartWarnings.PieExtraSeriesSkipped, [plot.Series.Count - 1]);
        }

        List<ChartSeries> drawn = rings ? [.. plot.Series] : [.. plot.Series.Take(1)];
        if (drawn.Count > 0 && StatesExplosion(drawn[^1]))
        {
            Record(ChartConstruct.PieExplosion, FeatureStatus.Rendered);
        }

        // §3.3: "category count n from the first series' cache" — the extra series are skipped and
        // count for nothing, OPEN-38(i). The rings of a doughnut share the count of the longest (measured).
        (int count, bool clamped) = PlottedData.CategoryCount(drawn);
        if (clamped)
        {
            Record(ConstructOf(plot), FeatureStatus.Approximated, PieCategoryCountClampedDetail);
        }

        // §3.3: "A0 = firstSliceAng degrees (default 0)" — which a 3-D pie states as the turn of its view.
        // Not range-checked: ChartMath reduces any angle modulo a full turn exactly, so 450 draws where 90
        // does.
        double start = plot.Element is FlatPieElement ? _chart.RotationY ?? 0.0 : plot.FirstSliceAng ?? 0;
        return new PiePlot(plot, count, start, [.. drawn.Select(one => ReadRing(plot, one, count, rings || several))])
        {
            Explosion = drawn.Count > 0 ? Pulled(drawn[^1].Explosion) : 0.0,
            Hole = rings ? Math.Clamp(plot.HoleSize ?? 0, 0, ChartDefaults.MaxHoleSize) / 100.0 : 0.0,
        };
    }

    /// <summary>
    /// §3.3 over one series: which of its points become slices, what colour each takes, and every report entry those
    /// two decisions owe.
    /// </summary>
    /// <param name="plot">The plot.</param>
    /// <param name="series">The series.</param>
    /// <param name="count">§2's <c>n</c> of the plot.</param>
    /// <param name="among">Whether it is one of several, whose own colour goes by its index.</param>
    private PieData ReadRing(ChartPlot plot, ChartSeries series, int count, bool among)
    {
        int index = among ? SeriesIndex(series) : 0;
        if (series.Values is not { HasCache: true })
        {
            Warn(ChartWarnings.SeriesHasNoCache, [index + 1]);
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, NoCacheDetail);
        }

        // §3.3: "varyColors default 1 for pie". An explicit 0 colours every slice as the series, and so
        // does a fill the series states, whatever varyColors says (measured) — OPEN-38(d).
        bool vary = (plot.VaryColors ?? true) && series.Fill is null;
        bool noFill = series.Fill is { Kind: FillKind.None };
        Rgba seriesColor = vary ? default : SeriesColor(index, series.Fill);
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
            fills.TryGetValue(slot, out Rgba? own) ? own : noFill ? null : vary ? CycleFill(slot, count) : seriesColor,
            Line: null)
        {
            Outline = OutlineOf(points.GetValueOrDefault(slot)?.Line ?? series.Line, vary ? slot : index),
            RichFill = Rich(points.GetValueOrDefault(slot)?.Fill ?? series.Fill),
        };

        var slices = new List<PieSlice>();
        foreach ((int slot, double? value) in StatedValues(series, count))
        {
            // §3.3: "a numeric point plots at its magnitude — |v|", and "a zero or non-numeric point
            // draws no slice, consumes its colour slot and raises W4008". The slot is consumed by
            // construction: the colour is indexed by the point, not by the slices drawn so far.
            bool plots = value is { } stated && double.IsFinite(stated);
            if (!plots || value == 0.0)
            {
                Warn(ChartWarnings.PieValueSkipped, [slot]);
            }

            // A slice of nothing still has its place, and there its label (measured, §4.8).
            if (!plots || value is not { } number)
            {
                continue;
            }

            LegendItem look = Look(slot);
            slices.Add(new PieSlice(slot, number, look.Color, Base(slot), look.Outline, look.RichFill)
            {
                OwnExplosion = points.GetValueOrDefault(slot)?.Explosion is { } own ? Pulled(own) : null,
            });
        }

        return new PieData(series, slices, Look)
        {
            // Where a series is one entry, that shows its colour under what its first point states (measured).
            Entry = new LegendItem(
                series.Name ?? PlottedData.FallbackName(index),
                fills.TryGetValue(0, out Rgba? first) ? first : noFill ? null : vary ? CycleColor(index, SeriesCount) : seriesColor,
                Line: null)
            {
                Outline = OutlineOf(points.GetValueOrDefault(0)?.Line ?? series.Line, index),
                RichFill = Rich(points.GetValueOrDefault(0)?.Fill ?? series.Fill),
            },
        };
    }

    /// <summary>A <c>c:explosion</c> as a fraction of the radius.</summary>
    private static double Pulled(int? stated) => Math.Clamp(stated ?? 0, 0, ChartDefaults.MaxExplosion) / 100.0;

    /// <summary>
    /// How far a slice pulled out on its own goes: as far as it says, and no farther than to the chart's edge (measured
    /// on fourteen pies, §3.3).
    /// </summary>
    private double PulledOut(double stated, (double X, double Y) centre, double radius, double from, double to)
    {
        double middle = (from + to) / 2.0;
        (double right, double down) = (ChartMath.Sin(middle), -ChartMath.Cos(middle));
        var corners = new List<(double X, double Y)> { centre, PieGeometry.Point(centre.X, centre.Y, radius, from), PieGeometry.Point(centre.X, centre.Y, radius, to) };
        for (double quarter = Math.Ceiling(from / 90.0) * 90.0; quarter < to; quarter += 90.0)
        {
            corners.Add(PieGeometry.Point(centre.X, centre.Y, radius, quarter));
        }

        double most = stated * radius;
        foreach ((double x, double y) in corners)
        {
            most = right == 0.0 ? most : Math.Min(most, ((right > 0.0 ? _frame.X + _frame.W : _frame.X) - x) / right);
            most = down == 0.0 ? most : Math.Min(most, ((down > 0.0 ? _frame.Y + _frame.H : _frame.Y) - y) / down);
        }

        return Math.Max(0.0, most);
    }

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

            // Its one colour, on a point exactly as on a series.
            case { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture }:
                ReportColorTransforms(fill);
                return fill.FirstStopOrForeground ?? baseColor;

            default:
                return baseColor;
        }
    }

    /// <summary>
    /// §9's pie arm: one entry per category in point order, swatch = the slice's own look, all after the first series — or
    /// one per series where the colours do not vary or several plots share the circle (measured, §3.7).
    /// </summary>
    private List<LegendItem> PieItems(List<PiePlot> pies, IrRect inner)
    {
        if (_chart.Legend is null)
        {
            return [];
        }

        if (pies.Count > 1 || pies[0].Plot is { Element: "doughnutChart", VaryColors: false })
        {
            return [.. pies.SelectMany(static pie => pie.Rings).Select(static ring => ring.Entry)];
        }

        if (pies[0].Rings.Count == 0 || pies[0].CategoryCount == 0)
        {
            return [];
        }

        CategoryLabels labels = NamesOf(pies[0]);
        ReportLevels(labels, ChartConstruct.Legend);
        return PointItems(labels.Count, slot => labels[slot], inner, pies[0].Rings[0].Look);
    }

    /// <summary>
    /// What a plot's points are called: as its first series has them. A point of a longer ring past the last of those has no
    /// name (measured).
    /// </summary>
    private CategoryLabels NamesOf(PiePlot pie) => CategoryLabels.Of([pie.Rings[0].Series], pie.CategoryCount, FormatNumber);

    /// <summary>
    /// §3.3's and §3.7's geometry, each plot's slices wrapped in §4 step 7's <c>save</c>/<c>clipRect</c>/<c>restore</c>, and
    /// the labels over all of them.
    /// </summary>
    /// <param name="plotRect">The plot's rectangle.</param>
    /// <param name="pies">The pies and doughnuts.</param>
    /// <param name="laidOut">Whether the file states that rectangle, which the pie then fills whatever stands round it.</param>
    private void PaintPies(IrRect plotRect, List<PiePlot> pies, bool laidOut)
    {
        // Labels that may stand round it take a sixteenth of what the title and the legend leave off every side, and two
        // plots on one circle keep that room with or without them (measured, §4.8, §3.7).
        double side = Math.Min(plotRect.W, plotRect.H);
        bool keeps = !laidOut && (pies.Count > 1 || KeepsLabelRoom(pies[0].Plot, pies[0].CategoryCount));
        double room = keeps ? ChartDefaults.PieLabelRoom * (side + (2.0 * ChartDefaults.InnerInsetPt)) : 0.0;

        // The plot area is the square round the circle, whatever the chart leaves beside it (measured).
        double across = side - (2.0 * room);
        var square = new IrRect(
            plotRect.X + ((plotRect.W - across) / 2.0),
            plotRect.Y + ((plotRect.H - across) / 2.0),
            across,
            across);
        if (_chart.PlotArea.Fill is not null)
        {
            PaintPlotFill(square);
        }

        PaintPlotBorder(square);
        List<Action> labels = [];
        foreach (PiePlot pie in pies)
        {
            if (pie.Rings.All(static ring => ring.IsEmpty))
            {
                continue;
            }

            // §3.3: the plot rectangle's own circle. An exploded pie fills the same one: the radius gives way for
            // the offset (measured). The negated test is what catches a NaN.
            double radius = ((side / 2.0) - room) / (1.0 + pie.Explosion);
            if (!(radius > 0.0))
            {
                Record(ConstructOf(pie.Plot), FeatureStatus.Approximated, PieNoRoomDetail);
                return;
            }

            // §3.7: the rings are of one width, and one without a slice keeps its place. Only the outermost is pulled out.
            double hole = pie.Hole * radius;
            double wide = (radius - hole) / pie.Rings.Count;
            var body = new List<IrOp>();
            for (int at = 0; at < pie.Rings.Count; at++)
            {
                PieData ring = pie.Rings[at];
                bool outermost = at == pie.Rings.Count - 1;
                double inner = hole + (at * wide);
                double outer = outermost ? radius : inner + wide;
                List<DrawnSlice> drawn = PaintRing(plotRect, pie, ring, (inner, outer), outermost, body);
                if (LabelsOf(pie.Plot, ring.Labelled) is { } asked)
                {
                    labels.Add(() => PaintPieLabels(
                        asked,
                        drawn,
                        outer,
                        pie.Plot.Element is "doughnutChart" ? (inner + outer) / 2.0 : null,
                        NamesOf(pie)));
                }
            }

            // A slice pulled out by hand leaves the plot, over the title and the legend, and ends at the chart's edge (measured).
            Clipped(_frame, body);
        }

        labels.ForEach(static paint => paint());
    }

    /// <summary>One ring's slices, and where each of them came to stand for its label.</summary>
    /// <param name="plotRect">The plot's rectangle.</param>
    /// <param name="pie">The plot the ring is of.</param>
    /// <param name="ring">The ring.</param>
    /// <param name="span">Its inner and its outer radius; a pie's inner one is 0.</param>
    /// <param name="outermost">Whether it is the plot's last, whose slices can be pulled out.</param>
    /// <param name="body">What the ops go to.</param>
    private List<DrawnSlice> PaintRing(IrRect plotRect, PiePlot pie, PieData ring, (double Inner, double Outer) span, bool outermost, List<IrOp> body)
    {
        (double inner, double radius) = span;
        double centreX = plotRect.X + (plotRect.W / 2.0);
        double centreY = plotRect.Y + (plotRect.H / 2.0);

        // §3.3: "sum = Σ|v|". Two finite magnitudes near the top of the double range sum to an
        // infinity, and every sweep would then be zero; dividing each by the largest first is the
        // same ratio in a range that cannot overflow — OPEN-38(l).
        double sum = 0.0;
        double largest = 0.0;
        foreach (PieSlice slice in ring.Slices)
        {
            sum += slice.Magnitude;
            largest = Math.Max(largest, slice.Magnitude);
        }

        if (largest == 0.0)
        {
            return [];
        }

        double scale = 1.0;
        if (!double.IsFinite(sum))
        {
            scale = largest;
            sum = 0.0;
            foreach (PieSlice slice in ring.Slices)
            {
                sum += slice.Magnitude / scale;
            }
        }

        bool whole = ring.Slices.Count(static slice => slice.Magnitude > 0.0) == 1;
        var drawn = new List<DrawnSlice>(ring.Slices.Count);
        double boundary = pie.StartDegrees;
        foreach (PieSlice slice in ring.Slices)
        {
            // §3.3: "slice i sweep θ_i = |v_i|/sum × 360°, drawn clockwise in point order". The
            // running boundary is what the next slice starts from, so two neighbours share an edge
            // to the last bit.
            double next = boundary + (slice.Magnitude / scale / sum * ChartMath.FullTurnDegrees);

            // §3.3: each slice's apex moves out along its own middle angle.
            double pulled = !outermost ? 0.0 : slice.OwnExplosion is { } own
                ? PulledOut(own, (centreX, centreY), radius, boundary, next)
                : pie.Explosion * radius;
            (double apexX, double apexY) = pulled > 0.0
                ? PieGeometry.Point(centreX, centreY, pulled, (boundary + next) / 2.0)
                : (centreX, centreY);
            IReadOnlyList<IrPathSeg> wedge = inner > 0.0
                ? PieGeometry.Sector(apexX, apexY, inner, radius, boundary, next, whole)
                : PieGeometry.Slice(apexX, apexY, radius, boundary, next);

            if (wedge.Count > 0)
            {
                if (slice.Fill is { } fill)
                {
                    Paint(body, wedge, fill, slice.RichFill);
                }

                // §3.3 states no outline; §3.1's "c:spPr/a:ln honoured when explicit" is read across
                // to a slice, with the bar arm's colour and width defaults and a round join, so a
                // thin wedge's apex does not mitre into a spike — OPEN-38(f). A slice that is the
                // whole pie strokes its circle alone: the radius to its arc start is the fill's
                // construction line, not an edge it has.
                if (slice.Outline is { NoLine: false } outline)
                {
                    body.Add(Outlined(
                        whole && !(inner > 0.0)
                            ? PieGeometry.Slice(apexX, apexY, radius, boundary, next, fromCentre: false)
                            : wedge,
                        outline,
                        slice.Fill ?? slice.BaseColor,
                        IrLineJoin.Round));
                }
            }

            drawn.Add(new DrawnSlice(slice.Slot, slice.Value, slice.Magnitude / scale / sum, boundary, next, apexX, apexY));
            boundary = next;
        }

        return drawn;
    }
}

/// <summary>One slice §3.3 draws.</summary>
/// <param name="Slot">The point's index in the series — §7's <c>j</c> for its colour.</param>
/// <param name="Value">The point's own number, finite; a zero has no slice, only a place for its label.</param>
/// <param name="Fill">The slice's fill, or <see langword="null"/> for a point whose <c>c:dPt</c> says <c>a:noFill</c>.</param>
/// <param name="BaseColor">The colour the point takes from §7 alone — an outline's fallback.</param>
/// <param name="Outline">The <c>a:ln</c> the point or its series states, or <see langword="null"/>.</param>
/// <param name="RichFill">The gradient, pattern or picture the point or its series states, or <see langword="null"/>.</param>
internal readonly record struct PieSlice(
    int Slot,
    double Value,
    Rgba? Fill,
    Rgba BaseColor,
    LineStyle? Outline,
    FillStyle? RichFill = null)
{
    /// <summary>What its own <c>c:explosion</c> says in place of the series', as a fraction of the radius, or <see langword="null"/>.</summary>
    internal double? OwnExplosion { get; init; }

    /// <summary>§3.3's <c>|v|</c>, by which the slice is as large as it is.</summary>
    internal double Magnitude => Math.Abs(Value);
}

/// <summary>One pie or doughnut of a chart.</summary>
/// <param name="Plot">Its element.</param>
/// <param name="CategoryCount">§2's <c>n</c>, over the series it draws.</param>
/// <param name="StartDegrees">§3.3's <c>A0</c>: <c>c:firstSliceAng</c>, or 0.</param>
/// <param name="Rings">What it draws, the innermost first: a pie's one series, every one of a doughnut's.</param>
internal sealed record PiePlot(ChartPlot Plot, int CategoryCount, double StartDegrees, IReadOnlyList<PieData> Rings)
{
    /// <summary>The outermost series' <c>c:explosion</c>, as a fraction of the drawn radius.</summary>
    internal double Explosion { get; init; }

    /// <summary>A doughnut's hole, as a fraction of the drawn radius.</summary>
    internal double Hole { get; init; }
}

/// <summary>§3.3's reading of one series.</summary>
/// <param name="Series">The series.</param>
/// <param name="Slices">The slices, in point order.</param>
/// <param name="Look">What one point is drawn with: its slice, if it has one, and its legend entry.</param>
internal sealed record PieData(
    ChartSeries Series,
    IReadOnlyList<PieSlice> Slices,
    Func<int, LegendItem> Look)
{
    /// <summary>What the series is listed as where the legend has one entry for each.</summary>
    internal required LegendItem Entry { get; init; }

    /// <summary>Whether it has no slice of any size.</summary>
    internal bool IsEmpty => Slices.All(static slice => slice.Magnitude == 0.0);

    /// <summary>The series as §4.8 labels it.</summary>
    internal PlottedSeries Labelled => new(Math.Max(0, Series.Idx), Entry.Name, SeriesValues.None, default, Outline: null, HasCache: true)
    {
        Stated = Series,
        Varied = Look,
    };
}
