using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// §4 steps 3–7 for one chart: the legend's reserve and box (§9), the axis bands and their lines,
/// ticks and labels (§5), and the clustered bars themselves (§3.1).
/// </summary>
internal sealed partial class ChartPlanBuilder
{
    // ------------------------------------------------------------- §4 step 3 ---

    /// <summary>
    /// §4 step 3 and §9: the legend's entries, the reserve they take out of the inner rect, and
    /// where each one is drawn.
    /// </summary>
    /// <remarks>
    /// <b>Positions are decided here and not at paint time.</b> §9's two arms each have an overflow
    /// rule that decides how many entries are drawn (W4012), and a painter that re-derived the
    /// packing would be a second implementation of the same wrapping — which is how a reserve and
    /// the box inside it come to disagree.
    /// </remarks>
    private LegendPlan? PlanLegend(IrRect inner, IReadOnlyList<PlottedSeries> series)
    {
        if (_chart.Legend is not { } legend || series.Count == 0 || inner.W <= 0.0 || inner.H <= 0.0)
        {
            return null;
        }

        Record(ChartConstruct.Legend, FeatureStatus.Rendered);

        TextProps? props = legend.TxPr ?? _chart.TxPr;
        FontKey font = _text.Key(props);
        double sizePt = ChartText.Size(props, ChartDefaults.TextSizePt);
        Rgba color = ChartText.Color(props);
        double lineHeight = ChartDefaults.LegendLineHeightFactor * sizePt;
        double sample = ChartDefaults.LegendSampleSizePt + ChartDefaults.LegendSampleGapPt;

        var entries = new List<LegendEntry>(series.Count);
        bool truncated = false;
        foreach (PlottedSeries one in series)
        {
            (string text, bool cut) = _text.Truncate(
                one.Name,
                font,
                sizePt,
                ChartDefaults.LegendTextCap * inner.W);
            truncated |= cut;
            entries.Add(new LegendEntry(text, one.Color, sample + _text.Measure(text, font, sizePt)));
        }

        // §4 step 3's "default position r". An out-of-vocabulary token reads the same way: the model
        // carries Unknown for one (FS-05 Open 16(b)) and the file has named no position this section
        // knows, which is the case §4 states the default for.
        LegendPosition position = legend.Position switch
        {
            LegendPosition.Left => LegendPosition.Left,
            LegendPosition.Top => LegendPosition.Top,
            LegendPosition.Bottom => LegendPosition.Bottom,
            LegendPosition.TopRight => LegendPosition.TopRight,
            _ => LegendPosition.Right,
        };

        LegendPlan plan = position is LegendPosition.Top or LegendPosition.Bottom
            ? RowLegend(inner, legend, entries, position, font, sizePt, color, lineHeight)
            : ColumnLegend(inner, legend, entries, position, font, sizePt, color, lineHeight);

        if (plan.Placed.Count < entries.Count)
        {
            Warn(ChartWarnings.LegendEntriesClipped, [plan.Placed.Count]);
            Record(ChartConstruct.Legend, FeatureStatus.Approximated, LegendClippedDetail);
        }
        else if (truncated)
        {
            Record(ChartConstruct.Legend, FeatureStatus.Approximated, LegendTruncatedDetail);
        }

        return plan;
    }

    /// <summary>§9's <c>r</c>/<c>l</c>/<c>tr</c> arm: a single column, more columns while they fit.</summary>
    private static LegendPlan ColumnLegend(
        IrRect inner,
        ChartLegend legend,
        List<LegendEntry> entries,
        LegendPosition position,
        FontKey font,
        double sizePt,
        Rgba color,
        double lineHeight)
    {
        double widest = 0.0;
        foreach (LegendEntry entry in entries)
        {
            widest = Math.Max(widest, entry.WidthPt);
        }

        double columnWidth = widest + ChartDefaults.LegendWidthPadPt;
        double cap = ChartDefaults.LegendReserveCap * inner.W;
        double available = Math.Max(0.0, inner.H - (2.0 * ChartDefaults.LegendPaddingPt));
        int perColumn = Math.Max(1, (int)Math.Floor(available / lineHeight));
        int needed = (int)Math.Ceiling((double)entries.Count / perColumn);

        // §4 step 3's reserve is one column's; §9's "additional columns while total width ≤ reserve
        // cap" is what lets it grow, and the cap is the same 0.30 either way.
        double reserve = Math.Min(needed * columnWidth, cap);
        int columns = columnWidth > 0.0
            ? Math.Max(1, Math.Min(needed, (int)Math.Floor(reserve / columnWidth)))
            : 1;
        int drawn = Math.Min(entries.Count, columns * perColumn);

        double boxHeight = (Math.Min(drawn, perColumn) * lineHeight) + (2.0 * ChartDefaults.LegendPaddingPt);
        double left = position == LegendPosition.Left ? inner.X : inner.X + inner.W - reserve;

        // §9 gives `tr` its own anchor — "legend box anchored to the top of the band" — and states
        // nothing for `r` and `l`. The contrast is the rule: a sentence that singles out one
        // position's anchor says the others are not that, and centred in the band is what is left.
        double top = position == LegendPosition.TopRight
            ? inner.Y
            : inner.Y + ((inner.H - boxHeight) / 2.0);

        var placed = new List<PlacedEntry>(drawn);
        for (int index = 0; index < drawn; index++)
        {
            placed.Add(new PlacedEntry(
                index,
                left + ((index / perColumn) * columnWidth),
                top + ChartDefaults.LegendPaddingPt + ((index % perColumn) * lineHeight)));
        }

        IrRect remaining = legend.Overlay
            ? inner
            : position == LegendPosition.Left
                ? new IrRect(inner.X + reserve, inner.Y, Math.Max(0.0, inner.W - reserve), inner.H)
                : new IrRect(inner.X, inner.Y, Math.Max(0.0, inner.W - reserve), inner.H);

        return new LegendPlan(remaining, entries, placed, font, sizePt, color, lineHeight);
    }

    /// <summary>§9's <c>t</c>/<c>b</c> arm: rows filled left to right with 10 pt gaps, wrapping.</summary>
    private static LegendPlan RowLegend(
        IrRect inner,
        ChartLegend legend,
        List<LegendEntry> entries,
        LegendPosition position,
        FontKey font,
        double sizePt,
        Rgba color,
        double lineHeight)
    {
        double cap = ChartDefaults.LegendReserveCap * inner.H;
        int maxRows = Math.Max(
            1,
            (int)Math.Floor((cap - ChartDefaults.LegendHeightPadPt) / lineHeight));

        // The packing, once: an entry starts a new row when it would run past the inner width, and
        // a row past the cap is not drawn at all (W4012 counts what was).
        var rows = new List<List<int>>();
        var current = new List<int>();
        double x = 0.0;

        for (int index = 0; index < entries.Count; index++)
        {
            double advance = entries[index].WidthPt + (current.Count > 0 ? ChartDefaults.LegendRowGapPt : 0.0);
            if (current.Count > 0 && x + advance > inner.W)
            {
                rows.Add(current);
                current = [];
                x = 0.0;
                advance = entries[index].WidthPt;
            }

            current.Add(index);
            x += advance;
        }

        if (current.Count > 0)
        {
            rows.Add(current);
        }

        int drawnRows = Math.Min(rows.Count, maxRows);
        double reserve = Math.Min((drawnRows * lineHeight) + ChartDefaults.LegendHeightPadPt, cap);
        double top = position == LegendPosition.Top ? inner.Y : inner.Y + inner.H - reserve;

        var placed = new List<PlacedEntry>();
        for (int row = 0; row < drawnRows; row++)
        {
            double at = inner.X;
            foreach (int index in rows[row])
            {
                placed.Add(new PlacedEntry(
                    index,
                    at,
                    top + ChartDefaults.LegendPaddingPt + (row * lineHeight)));
                at += entries[index].WidthPt + ChartDefaults.LegendRowGapPt;
            }
        }

        IrRect remaining = legend.Overlay
            ? inner
            : position == LegendPosition.Top
                ? new IrRect(inner.X, inner.Y + reserve, inner.W, Math.Max(0.0, inner.H - reserve))
                : new IrRect(inner.X, inner.Y, inner.W, Math.Max(0.0, inner.H - reserve));

        return new LegendPlan(remaining, entries, placed, font, sizePt, color, lineHeight);
    }

    /// <summary>§4 step 7's legend, painted last of all. No box fill and no border (§9).</summary>
    private void PaintLegend(LegendPlan? plan)
    {
        if (plan is not { } legend)
        {
            return;
        }

        foreach (PlacedEntry placed in legend.Placed)
        {
            LegendEntry entry = legend.Entries[placed.Index];
            double centre = placed.TopPt + (legend.LineHeightPt / 2.0);

            // §9: "bar/area/pie → 7.5 pt filled square", centred on the entry's line.
            _ops.Add(new IrFillRectOp(
                new IrRect(
                    placed.LeftPt,
                    centre - (ChartDefaults.LegendSampleSizePt / 2.0),
                    ChartDefaults.LegendSampleSizePt,
                    ChartDefaults.LegendSampleSizePt),
                entry.Color.Value));

            _ops.AddRange(_text.Draw(
                entry.Text,
                legend.Font,
                legend.SizePt,
                legend.Color,
                placed.LeftPt + ChartDefaults.LegendSampleSizePt + ChartDefaults.LegendSampleGapPt,
                _text.CentredBaseline(legend.Font, legend.SizePt, centre)));
        }
    }

    // ------------------------------------------------------------- §4 step 4 ---

    private double _valueBandPt;
    private double _categoryBandPt;
    private AxisTitle? _valueTitle;
    private AxisTitle? _categoryTitle;

    /// <summary>
    /// §4 step 4's reserves and step 5's <c>rect_plot</c>, on the axes §3.1's transposition puts
    /// them on.
    /// </summary>
    private IrRect ReserveAxes(
        IrRect inner,
        BarPlot plot,
        ChartAxes axes,
        CategoryLabels categories,
        IReadOnlyList<string> valueLabels)
    {
        FontKey font = _text.Key(_chart.TxPr);
        double sizePt = ChartText.Size(_chart.TxPr, ChartDefaults.TextSizePt);
        double lineHeight = ChartDefaults.LineHeightFactor * sizePt;
        double tick = ChartDefaults.AxisLabelGapPt + ChartDefaults.TickLengthPt;

        double widestValue = 0.0;
        foreach (string label in valueLabels)
        {
            widestValue = Math.Max(widestValue, _text.Measure(label, font, sizePt));
        }

        // Through CategoryLabels.Widest rather than a loop over n: §2's n is a count the file
        // declares, and measuring a declared two hundred million ordinals through the shaper is the
        // same amplification the sparse representation exists to refuse. That type's remarks carry
        // why the answer is still the widest label.
        double widestCategory = categories.Widest(label => _text.Measure(label, font, sizePt));

        // A deleted axis drops its band and keeps its scale (§4 step 4's last sentence).
        bool valueShown = axes.Value is { Deleted: false };
        bool categoryShown = axes.Category is { Deleted: false };

        // §3.1's transposition decides which band each axis takes: a column chart's value axis is
        // vertical (a width on the left) and its category axis horizontal (a height at the bottom);
        // barDir=bar swaps them, which is §11's bar-clustered F8, "value-axis labels below plot".
        double left = plot.Transposed
            ? (categoryShown ? widestCategory + tick : 0.0)
            : (valueShown ? widestValue + tick : 0.0);
        double bottom = plot.Transposed
            ? (valueShown ? lineHeight + tick : 0.0)
            : (categoryShown ? lineHeight + tick : 0.0);

        // A deleted axis reserves nothing, and its title is part of what the reserve was for
        // (§4 step 4's "its reserve is dropped"). AxisTitleOf returns none for one, so the band below
        // is not taken and left blank; ResolveAxes is where the occurrence that omission owes is
        // recorded (FS-05 OPEN-26(o)).
        _valueTitle = AxisTitleOf(axes.Value, font, sizePt);
        _categoryTitle = AxisTitleOf(axes.Category, font, sizePt);

        // "Axis titles add one line height + 2 pt each (category: below bottom band; value: left of
        // left band, vertical text per §10)" — and on the transposed axes each title follows its own
        // axis, so a bar chart's value-axis title is the horizontal one below the plot.
        double titleBand = lineHeight + ChartDefaults.AxisTitleGapPt;
        if (_valueTitle is not null)
        {
            if (plot.Transposed)
            {
                bottom += titleBand;
            }
            else
            {
                left += titleBand;
            }
        }

        if (_categoryTitle is not null)
        {
            if (plot.Transposed)
            {
                left += titleBand;
            }
            else
            {
                bottom += titleBand;
            }
        }

        // §4.5: a manual plot-area layout is not honoured at this milestone.
        if (_chart.PlotArea.Layout is not null)
        {
            Warn(ChartWarnings.ManualLayoutIgnored, []);
            Record(ChartConstruct.ManualLayout, FeatureStatus.Approximated, ManualLayoutDetail);
        }

        _valueBandPt = plot.Transposed ? bottom : left;
        _categoryBandPt = plot.Transposed ? left : bottom;

        return new IrRect(
            inner.X + left,
            inner.Y,
            Math.Max(0.0, inner.W - left),
            Math.Max(0.0, inner.H - bottom));
    }

    /// <summary>
    /// One axis title's text and metrics, or <see langword="null"/> when the axis has none — or is
    /// deleted, which §4 step 4 drops the reserve of.
    /// </summary>
    private static AxisTitle? AxisTitleOf(ChartAxis? axis, FontKey font, double sizePt)
    {
        if (axis is { Deleted: true } || axis?.Title?.Runs is not { Count: > 0 } runs)
        {
            return null;
        }

        var text = new System.Text.StringBuilder();
        foreach (ChartTextRun run in runs)
        {
            text.Append(run.Text);
        }

        return text.Length == 0 ? null : new AxisTitle(text.ToString(), font, sizePt);
    }

    // ------------------------------------------------------------- §4 step 6 ---

    /// <summary>§4 step 6's plot-area fill — "default none", and an explicit one honoured.</summary>
    private void PaintPlotFill(IrRect plotRect)
    {
        if (_chart.PlotArea.Fill is { Kind: FillKind.Solid, Solid: { } solid })
        {
            _ops.Add(new IrFillRectOp(plotRect, solid.Value));
        }
    }

    /// <summary>§5's major gridlines: one line across the plot at every tick that asks for them.</summary>
    private void PaintGridlines(
        IrRect plotRect,
        BarPlot plot,
        ChartAxes axes,
        ValueScale scale,
        int categoryCount)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        if (axes.Value is { MajorGridlines: true })
        {
            // Bounded by the scale's own ticks, which is the same count §5's labels and marks run
            // to: ChartPlanBuilder.BuildScale returns no scale whose span is not finite and none
            // whose ticks the frame cannot draw apart. A second bound here — the frame's capacity,
            // say — would draw lines at values past axisMax rather than fewer lines.
            for (int index = 0; index < scale.TickCount; index++)
            {
                double at = ValuePosition(plotRect, plot, scale, scale.Tick(index));
                _ops.Add(Across(plotRect, plot.Transposed, at));
            }
        }

        if (axes.Category is { MajorGridlines: true } && categoryCount > 0)
        {
            // Every n-th boundary, where n keeps two gridlines at least a point apart. §5 says
            // "Line ops across the plot at each tick" and states no bound; a declared two hundred
            // million categories is two hundred million identical lines on a 288 pt plot, which is
            // over-painting rather than fidelity. Coarsening the step loses no visible line and is
            // recorded in FS-05 OPEN-26(p).
            int step = BoundarySkip(plotRect, plot, categoryCount);

            // Recorded HERE and not only beside the tick marks that take the same step, because
            // PaintAxes does not call PaintCategoryAxis for an axis whose c:delete is "1" — and
            // c:delete drops that axis's line, ticks and labels, not the gridlines the same element
            // asked for. A deleted axis therefore had its gridlines thinned with nothing saying so.
            // Record keeps one entry per construct, so a drawn axis still reports this once.
            if (step > 1)
            {
                Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, DenseCategoryAxisDetail);
            }

            for (int index = 0; index <= categoryCount; index += step)
            {
                double at = SlotBoundary(plotRect, plot, categoryCount, index);
                _ops.Add(Across(plotRect, !plot.Transposed, at));
            }
        }

        static IrLineOp Across(IrRect plotRect, bool vertical, double at) => vertical
            ? new IrLineOp(at, plotRect.Y, at, plotRect.Y + plotRect.H, ChartDefaults.Gridline.Value, ChartDefaults.GridlineWidthPt)
            : new IrLineOp(plotRect.X, at, plotRect.X + plotRect.W, at, ChartDefaults.Gridline.Value, ChartDefaults.GridlineWidthPt);
    }

    // ------------------------------------------------------------- §4 step 7 ---

    /// <summary>
    /// §3.1 steps 1–4, wrapped in §4 step 7's <c>save</c>/<c>clipRect</c>/<c>restore</c>.
    /// </summary>
    private void PaintSeries(
        IrRect plotRect,
        BarPlot plot,
        IReadOnlyList<PlottedSeries> series,
        ValueScale scale,
        int categoryCount)
    {
        if (plot.Stacked || series.Count == 0 || categoryCount == 0
            || plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        int m = series.Count;
        double g = (plot.Plot.GapWidth ?? ChartDefaults.GapWidth) / 100.0;
        double o = (plot.Plot.Overlap ?? ChartDefaults.Overlap) / 100.0;

        // §3.1's slot width: W/n along the category axis, which for barDir=bar is H/n.
        double slot = (plot.Transposed ? plotRect.H : plotRect.W) / categoryCount;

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

        var body = new List<IrOp>();
        double zero = ValuePosition(plotRect, plot, scale, Clamp(0.0, scale));

        for (int j = 0; j < m; j++)
        {
            PlottedSeries one = series[j];

            // Over the points the cache HOLDS, not over the slots it declares. §6's `zero` is the
            // only thing a blank slot could contribute, and a bar of value zero runs from y(clamp(0))
            // to y(clamp(0)) — a rectangle with no extent, which paints nothing. So a blank slot
            // emits nothing under either blank rule and the loop is bounded by the markup.
            foreach ((int i, double value) in one.Values.Points)
            {
                // §3.1 steps 2–3, measured along the category axis from the plot's low-coordinate
                // edge for a column and from its BOTTOM for a bar (§3's preamble: "barDir=bar: slots
                // bottom→top, i.e. first category at the BOTTOM").
                double alongLow = (i * slot) + ((slot - groupWidth) / 2.0) + (j * barWidth * (1.0 - o));

                double extent = ValuePosition(plotRect, plot, scale, Clamp(value, scale));
                double low = Math.Min(zero, extent);
                double high = Math.Max(zero, extent);
                if (high <= low)
                {
                    // §3.1 step 4's FillRect with no extent. Emitting it would put an op on the page
                    // that paints nothing, and a value of zero under §6's `zero` rule would put one
                    // in every blank slot.
                    continue;
                }

                IrRect bar = plot.Transposed
                    ? new IrRect(low, plotRect.Y + plotRect.H - alongLow - barWidth, high - low, barWidth)
                    : new IrRect(plotRect.X + alongLow, low, barWidth, high - low);

                body.Add(new IrFillRectOp(bar, one.Color.Value));

                // §3.1 step 4: "No outline by default; c:spPr/a:ln honoured when explicit."
                if (one.Outline is { } outline)
                {
                    body.Add(new IrStrokePathOp(
                        Rectangle(bar),
                        (outline.Color ?? one.Color).Value,
                        outline.WidthPt ?? ChartDefaults.SeriesLineWidthPt));
                }
            }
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

    /// <summary>A closed rectangular path — the one shape §3.1 and §4 step 1 both stroke.</summary>
    internal static IReadOnlyList<IrPathSeg> Rectangle(IrRect rect) =>
    [
        new IrPathSeg('M', [rect.X, rect.Y]),
        new IrPathSeg('L', [rect.X + rect.W, rect.Y]),
        new IrPathSeg('L', [rect.X + rect.W, rect.Y + rect.H]),
        new IrPathSeg('L', [rect.X, rect.Y + rect.H]),
        new IrPathSeg('Z', []),
    ];

    /// <summary>§3.1 step 4's <c>clamp(v, axisMin, axisMax)</c>.</summary>
    private static double Clamp(double value, ValueScale scale) =>
        Math.Clamp(value, Math.Min(scale.Min, scale.Max), Math.Max(scale.Min, scale.Max));

    /// <summary>
    /// §3's <c>y(v)</c>, and its transposed twin: where a value sits along the value axis, in sheet
    /// points.
    /// </summary>
    private static double ValuePosition(IrRect plotRect, BarPlot plot, ValueScale scale, double value)
    {
        double fraction = scale.Position(value);
        return plot.Transposed
            ? plotRect.X + (fraction * plotRect.W)
            : plotRect.Y + plotRect.H - (fraction * plotRect.H);
    }

    /// <summary>
    /// The step that keeps two slot boundaries at least a point apart on this plot's category axis.
    /// </summary>
    /// <param name="plotRect">§4 step 5's <c>rect_plot</c>.</param>
    /// <param name="plot">The plot, for §3.1's transposition.</param>
    /// <param name="categoryCount">§2's <c>n</c>.</param>
    /// <returns>1 when every boundary is at least a point from its neighbour, and the coarser step otherwise.</returns>
    private static int BoundarySkip(IrRect plotRect, BarPlot plot, int categoryCount)
    {
        double axisLength = plot.Transposed ? plotRect.H : plotRect.W;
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

    /// <summary>Where slot boundary <paramref name="index"/> sits along the category axis.</summary>
    private static double SlotBoundary(IrRect plotRect, BarPlot plot, int categoryCount, int index)
    {
        double slot = (plot.Transposed ? plotRect.H : plotRect.W) / categoryCount;
        return plot.Transposed
            ? plotRect.Y + plotRect.H - (index * slot)
            : plotRect.X + (index * slot);
    }

    // --------------------------------------------------------- §5's furniture ---

    /// <summary>§5's axis lines, tick marks, labels and titles, after the series and before the title.</summary>
    private void PaintAxes(
        IrRect plotRect,
        BarPlot plot,
        ChartAxes axes,
        ValueScale scale,
        CategoryLabels categories,
        IReadOnlyList<string> valueLabels)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        FontKey font = _text.Key(_chart.TxPr);
        double sizePt = ChartText.Size(_chart.TxPr, ChartDefaults.TextSizePt);
        Rgba color = ChartText.Color(_chart.TxPr);

        if (axes.Value is { Deleted: false } valueAxis)
        {
            PaintValueAxis(plotRect, plot, valueAxis, scale, valueLabels, font, sizePt, color);
        }

        if (axes.Category is { Deleted: false } categoryAxis)
        {
            PaintCategoryAxis(plotRect, plot, categoryAxis, scale, categories, font, sizePt, color);
        }
    }

    /// <summary>§5's value axis: the line at the plot's edge, its ticks and its labels.</summary>
    private void PaintValueAxis(
        IrRect plotRect,
        BarPlot plot,
        ChartAxis axis,
        ValueScale scale,
        IReadOnlyList<string> labels,
        FontKey font,
        double sizePt,
        Rgba color)
    {
        // A column chart's value axis runs up the left edge; a bar chart's runs along the bottom.
        double lineAt = plot.Transposed ? plotRect.Y + plotRect.H : plotRect.X;
        uint line = (axis.Line?.Color ?? ChartDefaults.AxisLine).Value;
        double width = axis.Line?.WidthPt ?? ChartDefaults.AxisLineWidthPt;

        if (axis.Line is not { NoLine: true })
        {
            _ops.Add(plot.Transposed
                ? new IrLineOp(plotRect.X, lineAt, plotRect.X + plotRect.W, lineAt, line, width)
                : new IrLineOp(lineAt, plotRect.Y, lineAt, plotRect.Y + plotRect.H, line, width));
        }

        (double outward, double inward) = TickExtents(axis.MajorTickMark);
        double labelBand = ChartDefaults.TickLengthPt + ChartDefaults.AxisLabelGapPt;

        for (int index = 0; index < scale.TickCount && index < labels.Count; index++)
        {
            double at = ValuePosition(plotRect, plot, scale, scale.Tick(index));

            if (outward > 0.0 || inward > 0.0)
            {
                _ops.Add(plot.Transposed
                    ? new IrLineOp(at, lineAt - inward, at, lineAt + outward, line, width)
                    : new IrLineOp(lineAt - outward, at, lineAt + inward, at, line, width));
            }

            string label = labels[index];
            double advance = _text.Measure(label, font, sizePt);

            if (plot.Transposed)
            {
                // §5: "or below for horizontal value axis". Centred on the tick, which is the only
                // reading that makes a horizontal label belong to the tick it names — FS-05 OPEN-26.
                _ops.AddRange(_text.Draw(
                    label,
                    font,
                    sizePt,
                    color,
                    at - (advance / 2.0),
                    _text.CentredBaseline(
                        font,
                        sizePt,
                        lineAt + labelBand + (ChartDefaults.LineHeightFactor * sizePt / 2.0))));
            }
            else
            {
                // §5: "right-aligned 2 pt left of tick".
                _ops.AddRange(_text.Draw(
                    label,
                    font,
                    sizePt,
                    color,
                    lineAt - labelBand - advance,
                    _text.CentredBaseline(font, sizePt, at)));
            }
        }

        PaintAxisTitle(plotRect, plot, _valueTitle, onValueAxis: true, font, sizePt, color);
    }

    /// <summary>§5's category axis: the line at the value axis's zero crossing, its ticks and labels.</summary>
    private void PaintCategoryAxis(
        IrRect plotRect,
        BarPlot plot,
        ChartAxis axis,
        ValueScale scale,
        CategoryLabels categories,
        FontKey font,
        double sizePt,
        Rgba color)
    {
        uint line = (axis.Line?.Color ?? ChartDefaults.AxisLine).Value;
        double width = axis.Line?.WidthPt ?? ChartDefaults.AxisLineWidthPt;

        // §5: "line along the plot edge at the value-axis zero crossing (crosses autoZero; if 0
        // outside [axisMin,axisMax], the edge nearest zero)". Clamping zero onto the scale is that
        // sentence: inside the range it is the crossing, outside it is the nearer edge.
        double lineAt = ValuePosition(plotRect, plot, scale, Clamp(0.0, scale));

        if (axis.Line is not { NoLine: true })
        {
            _ops.Add(plot.Transposed
                ? new IrLineOp(lineAt, plotRect.Y, lineAt, plotRect.Y + plotRect.H, line, width)
                : new IrLineOp(plotRect.X, lineAt, plotRect.X + plotRect.W, lineAt, line, width));
        }

        if (categories.Count == 0)
        {
            PaintAxisTitle(plotRect, plot, _categoryTitle, onValueAxis: false, font, sizePt, color);
            return;
        }

        (double outward, double inward) = TickExtents(axis.MajorTickMark);

        // §5's label skipping: N = ceil(n × maxLabelWidth / axisLengthPt), maxLabelWidth being the
        // widest label + 4 pt, with c:tickLblSkip/c:tickMarkSkip overriding it.
        double widest = categories.Widest(label => _text.Measure(label, font, sizePt));

        double axisLength = plot.Transposed ? plotRect.H : plotRect.W;
        int computed = axisLength > 0.0
            ? (int)Math.Ceiling(categories.Count * (widest + ChartDefaults.CategoryLabelPadPt) / axisLength)
            : 1;

        // The floor under both skips. §5's own formula already thins the labels of a dense axis, but
        // an explicit c:tickLblSkip or c:tickMarkSkip of 1 overrides it, and n is a count the file
        // DECLARES — so "one tick per slot boundary" over a declared two hundred million is two
        // hundred million line ops on a 288 pt axis. Two boundaries closer than a point are one
        // boundary, so the floor loses no visible mark; FS-05 OPEN-26(p) carries the silence.
        int floorSkip = BoundarySkip(plotRect, plot, categories.Count);
        if (floorSkip > 1)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, DenseCategoryAxisDetail);
        }

        int labelSkip = Math.Max(floorSkip, Math.Max(1, axis.TickLabelSkip ?? computed));
        int markSkip = Math.Max(floorSkip, Math.Max(1, axis.TickMarkSkip ?? 1));
        double slot = axisLength / categories.Count;

        if (outward > 0.0 || inward > 0.0)
        {
            // §5: "tick marks at slot boundaries (crossBetween=between)", which is n + 1 of them.
            for (int index = 0; index <= categories.Count; index += markSkip)
            {
                double at = SlotBoundary(plotRect, plot, categories.Count, index);
                _ops.Add(plot.Transposed
                    ? new IrLineOp(lineAt - outward, at, lineAt + inward, at, line, width)
                    : new IrLineOp(at, lineAt - inward, at, lineAt + outward, line, width));
            }
        }

        // The band the labels sit in stays outside the plot even when the axis line is interior —
        // §5's "when the axis line is interior (negative bars) labels remain in the band adjacent to
        // the plot edge".
        double bandEdge = plot.Transposed ? plotRect.X : plotRect.Y + plotRect.H;
        double labelBand = ChartDefaults.TickLengthPt + ChartDefaults.AxisLabelGapPt;

        for (int index = 0; index < categories.Count; index += labelSkip)
        {
            string label = categories[index];
            double advance = _text.Measure(label, font, sizePt);
            double centre = plot.Transposed
                ? plotRect.Y + plotRect.H - ((index + 0.5) * slot)
                : plotRect.X + ((index + 0.5) * slot);

            if (plot.Transposed)
            {
                _ops.AddRange(_text.Draw(
                    label,
                    font,
                    sizePt,
                    color,
                    bandEdge - labelBand - advance,
                    _text.CentredBaseline(font, sizePt, centre)));
            }
            else
            {
                _ops.AddRange(_text.Draw(
                    label,
                    font,
                    sizePt,
                    color,
                    centre - (advance / 2.0),
                    _text.CentredBaseline(
                        font,
                        sizePt,
                        bandEdge + labelBand + (ChartDefaults.LineHeightFactor * sizePt / 2.0))));
            }
        }

        PaintAxisTitle(plotRect, plot, _categoryTitle, onValueAxis: false, font, sizePt, color);
    }

    /// <summary>§5's tick-mark tokens, as lengths outward from and inward past the axis line.</summary>
    /// <remarks>
    /// "out default: 2.25 pt outward; in / cross / none honoured literally". <c>cross</c> is the one
    /// the section names and does not measure, and a mark that crossed the line would have to be on
    /// both sides of it — implemented as 2.25 pt each way, recorded in FS-05 <c>OPEN-26</c>.
    /// </remarks>
    private static (double Outward, double Inward) TickExtents(TickMark? mark) => mark switch
    {
        TickMark.None => (0.0, 0.0),
        TickMark.Inside => (0.0, ChartDefaults.TickLengthPt),
        TickMark.Cross => (ChartDefaults.TickLengthPt, ChartDefaults.TickLengthPt),
        _ => (ChartDefaults.TickLengthPt, 0.0),
    };

    /// <summary>§4 step 4's axis title, horizontal below its axis or §10's upright stack beside it.</summary>
    private void PaintAxisTitle(
        IrRect plotRect,
        BarPlot plot,
        AxisTitle? title,
        bool onValueAxis,
        FontKey font,
        double sizePt,
        Rgba color)
    {
        if (title is not { } stated)
        {
            return;
        }

        // A title on a horizontal axis is a line of text below the band; one on a vertical axis is
        // §10's upright glyph stack, which is a deviation and says so.
        bool horizontal = plot.Transposed == onValueAxis;
        double band = onValueAxis ? _valueBandPt : _categoryBandPt;
        double lineHeight = ChartDefaults.LineHeightFactor * sizePt;

        if (horizontal)
        {
            double advance = _text.Measure(stated.Text, font, sizePt);
            _ops.AddRange(_text.Draw(
                stated.Text,
                font,
                sizePt,
                color,
                plotRect.X + ((plotRect.W - advance) / 2.0),
                _text.CentredBaseline(
                    font,
                    sizePt,
                    plotRect.Y + plotRect.H + band - (lineHeight / 2.0))));
            return;
        }

        Warn(ChartWarnings.RotatedTextApproximated, []);
        Record(ChartConstruct.Title, FeatureStatus.Approximated, RotatedTextDetail);

        (IReadOnlyList<IrOp> ops, _) = _text.DrawVertical(
            stated.Text,
            font,
            sizePt,
            color,
            plotRect.X - band + (lineHeight / 2.0),
            plotRect.Y + ((plotRect.H - StackHeight(stated.Text, sizePt)) / 2.0));

        _ops.AddRange(ops);
    }

    /// <summary>The height §10's stack will take, for centring it before it is shaped.</summary>
    /// <remarks>
    /// One pitch per code point rather than per grapheme cluster, which over-estimates a string
    /// carrying combining marks and is used only to centre the stack in a band it already fits. The
    /// drawn baselines are the shaper's own clusters.
    /// </remarks>
    private static double StackHeight(string text, double sizePt)
    {
        int clusters = 0;
        for (int index = 0; index < text.Length; index++)
        {
            if (!char.IsLowSurrogate(text[index]))
            {
                clusters++;
            }
        }

        return clusters * ChartDefaults.VerticalStackPitchFactor * sizePt;
    }
}

/// <summary>One legend entry as §9 measures it.</summary>
/// <param name="Text">The entry's text, already truncated to §9's cap.</param>
/// <param name="Color">The series' colour — the sample's fill.</param>
/// <param name="WidthPt">Sample + gap + text, in points.</param>
internal readonly record struct LegendEntry(string Text, Rgba Color, double WidthPt);

/// <summary>Where §9's packing put one entry.</summary>
/// <param name="Index">Its position in the entry list.</param>
/// <param name="LeftPt">The sample's left edge, in sheet points.</param>
/// <param name="TopPt">The top of the entry's line box, in sheet points.</param>
internal readonly record struct PlacedEntry(int Index, double LeftPt, double TopPt);

/// <summary>§9's legend after §4 step 3 has reserved for it.</summary>
/// <param name="Remaining">What the inner rect has left after the reserve.</param>
/// <param name="Entries">Every entry, including any §9's overflow rule dropped.</param>
/// <param name="Placed">The entries that are drawn, and where.</param>
/// <param name="Font">The font §7 gives the entries.</param>
/// <param name="SizePt">Its size, in points.</param>
/// <param name="Color">Its colour.</param>
/// <param name="LineHeightPt">§9's 1.3 × size.</param>
internal sealed record LegendPlan(
    IrRect Remaining,
    IReadOnlyList<LegendEntry> Entries,
    IReadOnlyList<PlacedEntry> Placed,
    FontKey Font,
    double SizePt,
    Rgba Color,
    double LineHeightPt);

/// <summary>One axis title's text and the font §7 gives it.</summary>
/// <param name="Text">The title's text.</param>
/// <param name="Font">The font.</param>
/// <param name="SizePt">Its size, in points.</param>
internal readonly record struct AxisTitle(string Text, FontKey Font, double SizePt);
