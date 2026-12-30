using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// §4 steps 6 and 7 for one chart: the plot area's fill, border and gridlines, the category slots every
/// family shares (§3's preamble), the order series and axes are painted in, and the clustered bars
/// themselves (§3.1). The axes are <c>ChartPlanAxes.cs</c>'s and the legend <c>ChartPlanLegend.cs</c>'s.
/// </summary>
internal sealed partial class ChartPlanBuilder
{
    // ------------------------------------------------------------- §4 step 6 ---

    /// <summary>§4 step 6's plot-area fill: the file's own, or what the chart's style gives one that states none.</summary>
    /// <remarks>
    /// A gradient, pattern or picture fill takes §7's arm, as §4 step 1's chart-area fill does: the
    /// first stop or the foreground, W4015, <c>approximated</c>.
    /// </remarks>
    private void PaintPlotFill(IrRect plotRect)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        Rgba? fill = _chart.PlotArea.Fill is { } stated ? AreaFill(stated) : _style.PlotFill;
        if (fill is { } color)
        {
            _ops.Add(new IrFillRectOp(plotRect, color.Value));
        }
    }

    /// <summary>The plot area's own border, which has none unless the file states one: over the gridlines, under the series.</summary>
    private void PaintPlotBorder(IrRect plotRect)
    {
        if (plotRect.W > 0.0 && plotRect.H > 0.0)
        {
            PaintBox(plotRect, fill: null, _chart.PlotArea.Line);
        }
    }

    /// <summary>A box the file gives a fill or a border: nothing where it states neither.</summary>
    private void PaintBox(IrRect box, FillStyle? fill, LineStyle? line)
    {
        if (fill is not null && AreaFill(fill) is { } color)
        {
            _ops.Add(new IrFillRectOp(box, color.Value));
        }

        if (line is { NoLine: false, FillUnstated: false })
        {
            _ops.Add(Outlined(Rectangle(box), line, BorderColor));
        }
    }

    /// <summary>
    /// The outline a <c>c:spPr</c> states, round a bar, an area, a slice, a box or a legend's square: at 0.75 pt
    /// where it states no width, whatever the theme's lines are (measured, FS-05 §7).
    /// </summary>
    private IrStrokePathOp Outlined(IReadOnlyList<IrPathSeg> path, LineStyle line, Rgba unstated, IrLineJoin join = IrLineJoin.Miter)
    {
        double width = Width(line.WidthPt, ChartDefaults.OutlineWidthPt);
        return new IrStrokePathOp(
            path,
            LineColorOf(line, unstated, ChartConstruct.SeriesColors).Value,
            width,
            DashOf(line.Dash, width),
            Join: join);
    }

    /// <summary>
    /// A dash pattern at the width it is drawn at, or <see langword="null"/> for a line without gaps — which a
    /// line of no width is too, since a pattern of zeros has no period.
    /// </summary>
    /// <param name="pattern">The pattern, in line widths.</param>
    /// <param name="widthPt">The width.</param>
    /// <param name="roundEnds">Whether every dash gets round ends, which stand half a width out at both.</param>
    /// <remarks>Excel takes those ends off the dash and gives them to the gap, so that it looks as long as a flat one (measured).</remarks>
    private static double[]? DashOf(IReadOnlyList<double>? pattern, double widthPt, bool roundEnds = false)
    {
        if (pattern is null || !(widthPt > 0.0))
        {
            return null;
        }

        double ends = roundEnds ? 1.0 : 0.0;
        return [.. pattern.Select((length, at) => Math.Max(0.0, at % 2 == 0 ? length - ends : length + ends) * widthPt)];
    }

    /// <summary>What an area whose <c>c:spPr</c> states that fill is painted with, or <see langword="null"/> for nothing.</summary>
    private Rgba? AreaFill(FillStyle fill)
    {
        switch (fill)
        {
            case { Kind: FillKind.Solid, Solid: { } solid }:
                ReportColorTransforms(fill);
                return solid;

            case { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture }:
                Warn(ChartWarnings.FillApproximatedAsSolid, []);
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, SolidFillDetail);
                ReportColorTransforms(fill);
                return fill.FirstStopOrForeground;

            default:
                return null;
        }
    }

    /// <summary>
    /// The colour of a line the file may state one for, with the entry it owes where the colour carries a
    /// transform that is not applied.
    /// </summary>
    private Rgba LineColorOf(LineStyle? line, Rgba fallback, ChartConstruct construct)
    {
        if (line is { Simplified: true, NoLine: false })
        {
            Record(construct, FeatureStatus.Approximated, LineSimplifiedDetail);
        }

        if (line?.Color is not { } color)
        {
            return fallback;
        }

        if (line.UnappliedTransforms || line.SubstitutedSystemColor)
        {
            Record(construct, FeatureStatus.Approximated, ColorTransformDetail);
        }

        return color;
    }

    /// <summary>§5's gridlines: a line across the plot at every mark that asks for one, the minor ones first.</summary>
    private void PaintGridlines(
        IrRect plotRect,
        CategorySlots slots,
        ChartAxes axes,
        ValueScale scale)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        if (axes.Value is { } value)
        {
            PaintValueGridlines(plotRect, slots.Transposed, value, scale);
        }

        if (axes.Category is not { } category || slots.Count == 0 || !(category.MajorGridlines || category.MinorGridlines))
        {
            return;
        }

        // Every n-th boundary, where n keeps two gridlines at least a point apart. §5 says
        // "Line ops across the plot at each tick" and states no bound; a declared two hundred
        // million categories is two hundred million identical lines on a 288 pt plot, which is
        // over-painting rather than fidelity. Coarsening the step loses no visible line and is
        // recorded in FS-05 OPEN-32(p).
        int step = BoundarySkip(slots);

        // Recorded HERE and not only beside the tick marks that take the same step, because
        // PaintAxes does not call PaintCategoryAxis for an axis whose c:delete is "1" — and
        // c:delete drops that axis's line, ticks and labels, not the gridlines the same element
        // asked for. A deleted axis therefore had its gridlines thinned with nothing saying so.
        // Record keeps one entry per construct, so a drawn axis still reports this once.
        if (step > 1)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, DenseCategoryAxisDetail);
        }

        if (category is { MinorGridlines: true, MinorGridlineLine: not { NoLine: true } })
        {
            for (long index = 0; index + step < slots.Boundaries; index += step)
            {
                _ops.Add(Across(plotRect, !slots.Transposed, slots.At((index + (step / 2.0)) * slots.Width), category.MinorGridlineLine, MinorLineColor));
            }
        }

        if (category is { MajorGridlines: true, MajorGridlineLine: not { NoLine: true } })
        {
            for (long index = 0; index < slots.Boundaries; index += step)
            {
                _ops.Add(Across(plotRect, !slots.Transposed, slots.Boundary((int)index), category.MajorGridlineLine, LineColor));
            }
        }
    }

    /// <summary>One value axis's gridlines: across the plot at each of its marks.</summary>
    /// <remarks>
    /// Bounded by the scale's own ticks, which is the same count §5's labels and marks run to:
    /// <see cref="BuildScale(ChartAxis?, int, IEnumerable{double}, bool)"/> returns no scale whose span is not
    /// finite and none whose ticks the frame cannot draw apart. A second bound here — the frame's
    /// capacity, say — would draw lines at values past axisMax rather than fewer lines.
    /// </remarks>
    private void PaintValueGridlines(IrRect plotRect, bool horizontalAxis, ChartAxis axis, ValueScale scale)
    {
        if (axis is { MinorGridlines: true, MinorGridlineLine: not { NoLine: true } })
        {
            foreach (double value in MinorValues(axis, scale))
            {
                _ops.Add(Across(plotRect, horizontalAxis, ValuePosition(plotRect, horizontalAxis, scale, value), axis.MinorGridlineLine, MinorLineColor));
            }
        }

        if (axis is { MajorGridlines: true, MajorGridlineLine: not { NoLine: true } })
        {
            for (int index = 0; index < scale.TickCount; index++)
            {
                _ops.Add(Across(plotRect, horizontalAxis, ValuePosition(plotRect, horizontalAxis, scale, scale.Tick(index)), axis.MajorGridlineLine, LineColor));
            }
        }
    }

    /// <summary>One gridline across the plot, at <paramref name="at"/> along the axis it belongs to.</summary>
    private IrLineOp Across(IrRect plotRect, bool vertical, double at, LineStyle? line, Rgba unstated)
    {
        uint color = LineColorOf(line, unstated, ChartConstruct.Gridlines).Value;
        double width = Width(line?.WidthPt, LineWidthPt);
        double[]? dash = DashOf(line?.Dash, width);
        return vertical
            ? new IrLineOp(at, plotRect.Y, at, plotRect.Y + plotRect.H, color, width, dash)
            : new IrLineOp(plotRect.X, at, plotRect.X + plotRect.W, at, color, width, dash);
    }

    // ------------------------------------------------------------- §4 step 7 ---

    /// <summary>
    /// §4 step 7 inside the plot: bars and areas, then the axes, then the lines and their markers.
    /// </summary>
    /// <param name="plotRect">§4 step 5's <c>rect_plot</c>.</param>
    /// <param name="slots">The category axis.</param>
    /// <param name="plots">Every planned plot, in document order.</param>
    /// <param name="scale">The value axis's scale.</param>
    /// <param name="baseline">The value the category axis crosses at, which bars and areas stand on.</param>
    /// <param name="paintAxes">Paints both axes.</param>
    /// <remarks>
    /// Measured (FS-05 §4.9): Excel paints an axis over the bars that stand on it and under the lines, and
    /// a marker over both. Within each of the two groups the plots keep the order §1 renders them in, so a
    /// later plot paints over an earlier one exactly as a later series of one plot does.
    /// </remarks>
    private void PaintSeriesAndAxes(
        IrRect plotRect,
        CategorySlots slots,
        IReadOnlyList<PlotSeries> plots,
        ValueScale scale,
        double baseline,
        Action paintAxes)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        var body = new List<IrOp>();
        foreach (PlotSeries plot in Drawn())
        {
            if (plot.Plot.Family == PlotFamily.Area)
            {
                PaintAreas(plotRect, slots, plot, scale, baseline, body);
            }
            else if (plot.Plot.Family == PlotFamily.Bar)
            {
                PaintBars(plotRect, slots, plot, scale, baseline, body);
            }
        }

        Clipped(plotRect, body);
        paintAxes();
        foreach (PlotSeries plot in Drawn().Where(static plot => plot.Plot.Family == PlotFamily.Line))
        {
            PaintLines(plotRect, slots, plot, scale);
        }

        // A stacked plot has its frame, axes and legend and not its series — W4003's sentence,
        // which SelectPlots has already written.
        IEnumerable<PlotSeries> Drawn() => slots.Count == 0
            ? []
            : plots.Where(static plot => !plot.Plot.Stacked && plot.Series.Count > 0);
    }

    /// <summary>Ops inside §4 step 7's <c>save</c>/<c>clipRect</c>/<c>restore</c>, or none for none.</summary>
    private void Clipped(IrRect plotRect, List<IrOp> body)
    {
        if (body.Count == 0)
        {
            return;
        }

        _ops.Add(new IrSaveOp());
        _ops.Add(new IrClipRectOp(plotRect));
        _ops.AddRange(body);
        _ops.Add(new IrRestoreOp());
    }

    /// <summary>§3.1 steps 1–4 for one clustered bar plot.</summary>
    private void PaintBars(
        IrRect plotRect,
        CategorySlots slots,
        PlotSeries plot,
        ValueScale scale,
        double baseline,
        List<IrOp> body)
    {
        IReadOnlyList<PlottedSeries> series = plot.Series;
        int m = series.Count;
        double g = (plot.Plot.Plot.GapWidth ?? ChartDefaults.GapWidth) / 100.0;
        double o = (plot.Plot.Plot.Overlap ?? ChartDefaults.Overlap) / 100.0;

        // §3.1's slot width: W/n along the category axis, which for barDir=bar is H/n.
        double slot = slots.Width;

        // §3.1 steps 1–2. The denominator cannot be zero for any gapWidth a file states alongside an
        // overlap in ECMA's [−100, 100]; a file that made it so would put every bar at infinite
        // width, so the plot is left empty rather than drawn as a NaN rectangle.
        double denominator = m - ((m - 1) * o) + g;
        if (!double.IsFinite(denominator) || denominator <= 0.0)
        {
            return;
        }

        double barWidth = slot / denominator;
        double groupWidth = barWidth * (m - ((m - 1) * o));

        // A bar stands on the category axis, wherever that crosses: at zero unless the file says otherwise.
        double zero = ValuePosition(plotRect, slots.Transposed, scale, baseline);

        for (int j = 0; j < m; j++)
        {
            PlottedSeries one = series[j];

            // Over the points the cache HOLDS, not over the slots it declares. §6's `zero` is the
            // only thing a blank slot could contribute, and a bar of value zero runs from y(clamp(0))
            // to y(clamp(0)) — a rectangle with no extent, which paints nothing. So a blank slot
            // emits nothing under either blank rule and the loop is bounded by the markup.
            foreach ((int i, double value) in one.Values.Points)
            {
                // §3.1 steps 2–3, measured along the category axis from the first category's end:
                // the plot's left edge for a column and its BOTTOM for a bar (§3's preamble: "barDir=bar:
                // slots bottom→top, i.e. first category at the BOTTOM"), and the opposite edge of
                // either when the axis's c:orientation is maxMin.
                double alongLow = (i * slot) + ((slot - groupWidth) / 2.0) + (j * barWidth * (1.0 - o));

                double extent = ValuePosition(plotRect, slots.Transposed, scale, Clamp(value, scale));
                double low = Math.Min(zero, extent);
                double high = Math.Max(zero, extent);
                if (high <= low)
                {
                    // §3.1 step 4's FillRect with no extent. Emitting it would put an op on the page
                    // that paints nothing, and a value of zero under §6's `zero` rule would put one
                    // in every blank slot.
                    continue;
                }

                // §3's preamble: maxMin "reverses that axis", which mirrors every along-axis
                // coordinate — the slot order and, inside a slot, the series order with it. The bar
                // spans [alongLow, alongLow + b] along the axis whichever way the page runs.
                double start = slots.At(alongLow);
                double first = slots.Ascending ? start : start - barWidth;

                IrRect bar = slots.Transposed
                    ? new IrRect(low, first, high - low, barWidth)
                    : new IrRect(first, low, barWidth, high - low);

                // A fill of a:noFill paints nothing, and an explicit outline still draws the bar's
                // edge (FS-05 OPEN-37(i)).
                if (one.InvertNegative && value < 0.0)
                {
                    // Excel's hollow negative bar: white, edged thinly in black.
                    body.Add(new IrFillRectOp(bar, Rgba.White.Value));
                    body.Add(new IrStrokePathOp(Rectangle(bar), Rgba.Black.Value, LineWidthPt));
                    continue;
                }

                PointLook? own = one.PointLooks?.GetValueOrDefault(i);
                LegendItem? varied = one.Varied?.Invoke(i);
                Rgba color = own?.Color ?? varied?.Color ?? one.Color;
                if (varied is { } point ? point.Color is not null : !(own?.NoFill ?? one.NoFill))
                {
                    body.Add(new IrFillRectOp(bar, color.Value));
                }

                // §3.1 step 4: "No outline by default; c:spPr/a:ln honoured when explicit." A
                // width outside a:ln's type — negative, which the IR validator refuses — is read as
                // absent, the same guard §3.2's stroke takes.
                if ((own?.Line ?? varied?.Outline ?? one.Outline) is { NoLine: false } outline)
                {
                    body.Add(Outlined(Rectangle(bar), outline, color));
                }
            }
        }
    }

    /// <summary>A closed rectangular path — the one shape §3.1 and §4 step 1 both stroke.</summary>
    internal static IReadOnlyList<IrPathSeg> Rectangle(IrRect rect) =>
    [
        new IrPathSeg('M', [rect.X, rect.Y]),
        new IrPathSeg('L', [rect.X + rect.W, rect.Y]),
        new IrPathSeg('L', [rect.X + rect.W, rect.Y + rect.H]),
        new IrPathSeg('L', [rect.X, rect.Y + rect.H]),
        new IrPathSeg('Z', []),
    ];

    /// <summary>The value on the axis it crosses at which <paramref name="axis"/> sits (§5, §5.1).</summary>
    private static double CrossingValue(ChartAxis? axis, ValueScale crossed) => axis switch
    {
        { CrossesAt: { } at } when double.IsFinite(at) => Clamp(at, crossed),
        { Crosses: AxisCrossing.Minimum } => Math.Min(crossed.Min, crossed.Max),
        { Crosses: AxisCrossing.Maximum } => Math.Max(crossed.Min, crossed.Max),
        _ => Clamp(0.0, crossed),
    };

    /// <summary>§3.1 step 4's <c>clamp(v, axisMin, axisMax)</c>.</summary>
    private static double Clamp(double value, ValueScale scale) =>
        Math.Clamp(value, Math.Min(scale.Min, scale.Max), Math.Max(scale.Min, scale.Max));

    /// <summary>
    /// §3's <c>y(v)</c>, and its transposed twin: where a value sits along the value axis, in sheet
    /// points.
    /// </summary>
    private static double ValuePosition(IrRect plotRect, bool transposed, ValueScale scale, double value)
    {
        double fraction = scale.Position(value);
        return transposed
            ? plotRect.X + (fraction * plotRect.W)
            : plotRect.Y + plotRect.H - (fraction * plotRect.H);
    }

    /// <summary>
    /// The step that keeps two slot boundaries at least a point apart on this plot's category axis.
    /// </summary>
    /// <param name="slots">The category axis's slots.</param>
    /// <returns>1 when every boundary is at least a point from its neighbour, and the coarser step otherwise.</returns>
    private static int BoundarySkip(CategorySlots slots) => BoundarySkip(slots.Length, slots.Count);

    /// <summary>
    /// The step that keeps two slots at least a point apart along an axis of
    /// <paramref name="axisLength"/> points — the category axis's own marks, and §3.2's substituted
    /// zeros' markers (FS-05 <c>OPEN-32</c>(p), <c>OPEN-35</c>(h)).
    /// </summary>
    /// <param name="axisLength">The category axis's length, in points.</param>
    /// <param name="categoryCount">§2's <c>n</c>.</param>
    /// <returns>1 when every slot is at least a point from its neighbour, and the coarser step otherwise.</returns>
    private static int BoundarySkip(double axisLength, int categoryCount)
    {
        if (axisLength <= 0.0 || categoryCount <= 0)
        {
            return 1;
        }

        double perPoint = categoryCount / axisLength;
        if (perPoint <= 1.0)
        {
            return 1;
        }

        double step = Math.Ceiling(perPoint);
        return step >= categoryCount ? Math.Max(1, categoryCount) : (int)step;
    }
}

/// <summary>
/// §3's category axis as the plot lays it out: <c>n</c> slots of width <c>S</c> along one edge of
/// <c>rect_plot</c>, in the direction §3's preamble and the axis's <c>c:orientation</c> give them.
/// </summary>
/// <remarks>
/// <para>
/// <b>One place for the direction.</b> §3's preamble runs the slots left→right for a column, line
/// or area plot and bottom→top for <c>barDir=bar</c>, and says <c>c:orientation val="maxMin"</c>
/// "on either axis reverses that axis". Every along-axis position the plan draws — a bar's extent,
/// an area's <c>x_i</c>, a tick, a gridline, a label — is a distance from the first category's end
/// of the axis put through <see cref="At"/>, so the four of them cannot disagree about which end
/// that is.
/// </para>
/// <para>
/// <b>Bit-identical to the arithmetic it replaced</b> in the unreversed directions: <see cref="At"/>
/// is <c>P.left + d</c> and <c>(P.top + H) − d</c>, the expressions §3.1's bars and §5's furniture
/// were written with, in the same evaluation order — so no golden moves for a chart whose category
/// axis is not reversed.
/// </para>
/// </remarks>
/// <param name="Plot">§4 step 5's <c>rect_plot</c>.</param>
/// <param name="Transposed"><c>barDir=bar</c>: the slots run bottom→top along the plot's height.</param>
/// <param name="Reversed">The category axis's <c>c:orientation val="maxMin"</c>.</param>
/// <param name="Count">§2's <c>n</c>.</param>
/// <param name="OnTicks">
/// The value axis's <c>c:crossBetween val="midCat"</c>: the first and last categories sit on the axis's
/// two ends and every category on a tick, so there is one slot fewer than there are categories.
/// </param>
internal readonly record struct CategorySlots(IrRect Plot, bool Transposed, bool Reversed, int Count, bool OnTicks = false)
{
    /// <summary>The category axis's length, in points — <c>W</c>, or <c>H</c> on the transposed axes.</summary>
    internal double Length => Transposed ? Plot.H : Plot.W;

    /// <summary>§3's slot width <c>S = W/n</c> (<c>H/n</c> transposed); 0 when there are no slots.</summary>
    internal double Width => Steps > 0 ? Length / Steps : 0.0;

    /// <summary>How many slot widths make the axis: <c>n</c>, or <c>n − 1</c> with the categories on the ticks.</summary>
    private int Steps => OnTicks && Count > 1 ? Count - 1 : Count;

    /// <summary>How many slot boundaries — tick marks and gridlines — the axis has.</summary>
    internal int Boundaries => Count > 0 ? Steps + 1 : 0;

    /// <summary>Whether a page coordinate grows as the distance along the axis does.</summary>
    internal bool Ascending => Transposed == Reversed;

    /// <summary>
    /// The page coordinate — an x, or a y on the transposed axes — that lies
    /// <paramref name="along"/> points from the first category's end of the axis.
    /// </summary>
    /// <param name="along">The distance along the axis, in points.</param>
    /// <returns>The coordinate, in sheet points.</returns>
    internal double At(double along) => (Transposed, Reversed) switch
    {
        (false, false) => Plot.X + along,
        (false, true) => Plot.X + Plot.W - along,
        (true, false) => Plot.Y + Plot.H - along,
        (true, true) => Plot.Y + along,
    };

    /// <summary>Where slot boundary <paramref name="index"/> sits — 0 and <c>n</c> are the axis's ends.</summary>
    /// <param name="index">The boundary, 0 to <c>n</c>.</param>
    /// <returns>The coordinate, in sheet points.</returns>
    internal double Boundary(int index) => At(index * Width);

    /// <summary>The centre of slot <paramref name="index"/> — §3.2's and §3.4's <c>x_i = P.left + (i + 0.5)·S</c>.</summary>
    /// <param name="index">The slot, 0-based.</param>
    /// <returns>The coordinate, in sheet points.</returns>
    internal double Centre(int index) => At(OnTicks && Count > 1 ? index * Width : (index + 0.5) * Width);
}
