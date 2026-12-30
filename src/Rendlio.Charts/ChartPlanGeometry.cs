using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// §4 steps 3–7 for one chart: the legend's reserve and box (§9), the axis bands and their lines,
/// ticks and labels (§5), the category slots every family shares (§3's preamble), and the
/// clustered bars themselves (§3.1).
/// </summary>
internal sealed partial class ChartPlanBuilder
{
    // ------------------------------------------------------------- §4 step 3 ---

    /// <summary>
    /// §4 step 3 and §9: the legend's entries, the reserve they take out of the inner rect, and
    /// where each one is drawn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Positions are decided here and not at paint time.</b> §9's two arms each have an overflow
    /// rule that decides how many entries are drawn (W4012), and a painter that re-derived the
    /// packing would be a second implementation of the same wrapping — which is how a reserve and
    /// the box inside it come to disagree.
    /// </para>
    /// <para>
    /// <b>An over-wide entry wraps; it is not shortened.</b> §9 says so twice — "an entry too wide
    /// for the reserve wraps onto further lines rather than being truncated", and the measurement
    /// beside it, where a 39-character name doubled the row pitch and no ellipsis was drawn. So an
    /// entry is a list of lines rather than a string, its height is its own, and both arms below
    /// pack by that height rather than by a count of entries.
    /// </para>
    /// <para>
    /// <b>The entries are the caller's.</b> §9 gives one entry per series in document order, and a
    /// pie — or a single series that varies its colours — one per category, swatch = point colour;
    /// which list it is depends on the family, and everything after it does not.
    /// </para>
    /// </remarks>
    private LegendPlan? PlanLegend(IrRect inner, List<LegendItem> items)
    {
        if (_chart.Legend is not { } legend || items.Count == 0 || inner.W <= 0.0 || inner.H <= 0.0)
        {
            return null;
        }

        Record(ChartConstruct.Legend, FeatureStatus.Rendered);

        TextProps? props = legend.TxPr ?? _chart.TxPr;
        FontKey font = _text.Key(props);
        double sizePt = ChartText.Size(props, ChartDefaults.TextSizePt);
        Rgba color = ChartText.Color(props);
        double lineHeight = ChartDefaults.LegendLineHeightFactor * sizePt;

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

        bool rows = position is LegendPosition.Top or LegendPosition.Bottom;

        // The width one entry's TEXT may take, which is the width §9 wraps it to. In the r/l/tr arm
        // that is the column §4 step 3 reserves — the widest entry plus its pad, capped at 0.30 of
        // the inner width — so nothing wraps until the cap bites and then everything wraps to it.
        // The t/b arm has no column: a row is at most the inner width, and that is its analogue of
        // "the reserve" across the axis the entries run along (OPEN-32(r)).
        double widestText = 0.0;
        foreach (LegendItem one in items)
        {
            widestText = Math.Max(widestText, _text.Measure(one.Name, font, sizePt));
        }

        var entries = new List<LegendEntry>(items.Count);
        bool wrapped = false;
        foreach (LegendItem one in items)
        {
            // §9's two samples are different widths — a 4.94 pt square for bar/area/pie, a 19.20 pt
            // line for line/scatter — so the width an entry's text may take is the entry's own, and
            // in a combo's legend the two kinds sit in one column.
            double sample = SampleWidth(one.Line) + ChartDefaults.LegendSampleGapPt;
            double textWidth = rows
                ? inner.W - sample
                : Math.Min(
                    widestText,
                    (ChartDefaults.LegendReserveCap * inner.W) - ChartDefaults.LegendWidthPadPt - sample);
            textWidth = Math.Max(0.0, textWidth);

            IReadOnlyList<string> lines = _text.Wrap(one.Name, font, sizePt, textWidth);
            wrapped |= lines.Count > 1;

            double widest = 0.0;
            foreach (string line in lines)
            {
                widest = Math.Max(widest, _text.Measure(line, font, sizePt));
            }

            entries.Add(new LegendEntry(
                lines,
                one.Color,
                sample + widest,

                // An entry with no text at all still occupies its line: §9 gives one entry per
                // series and the sample is drawn whether the series is named or not.
                Math.Max(1, lines.Count) * lineHeight,
                one.Line));
        }

        LegendPlan plan = rows
            ? RowLegend(inner, legend, entries, position, font, sizePt, color, lineHeight)
            : ColumnLegend(inner, legend, entries, position, font, sizePt, color, lineHeight);

        if (plan.Placed.Count < entries.Count)
        {
            Warn(ChartWarnings.LegendEntriesClipped, [plan.Placed.Count]);
            Record(ChartConstruct.Legend, FeatureStatus.Approximated, LegendClippedDetail);
        }
        else if (wrapped)
        {
            Record(ChartConstruct.Legend, FeatureStatus.Approximated, LegendWrappedDetail);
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

        // §4 step 3's reserve is one column's, capped at 0.30 of the inner width; §9's "additional
        // columns while total width ≤ reserve cap" is what lets it grow, and the cap is the same
        // 0.30 either way. PlanLegend wrapped the entries to exactly this column, so the cap bounds
        // the column rather than the column overhanging the cap.
        double cap = ChartDefaults.LegendReserveCap * inner.W;
        double columnWidth = Math.Min(widest + ChartDefaults.LegendWidthPadPt, cap);

        // §9 gives a column no vertical padding: its table is six metrics and a box-to-edge
        // distance, and none of them is one. What a reader might take for padding is already inside
        // the pitch — an entry box of 10.985 pt in a row of 16.875 — so the band a column packs into
        // is the whole inner height and that leading is not counted a second time (OPEN-32(r)).
        double available = inner.H;
        int maxColumns = columnWidth > 0.0 ? Math.Max(1, (int)Math.Floor(cap / columnWidth)) : 1;

        // The packing, once, in coordinates relative to the box's top-left. An entry starts a new
        // column when it would run past the band's height; an entry past the last column the cap
        // admits is not drawn at all (W4012 counts what was). An entry taller than the whole band
        // still takes a column of its own rather than being dropped — the same answer FS-03 §8.5
        // gives a wrap unit that fits on no line.
        var packed = new List<PlacedEntry>(entries.Count);
        int column = 0;
        int columnsUsed = 0;
        double used = 0.0;
        double tallest = 0.0;

        for (int index = 0; index < entries.Count; index++)
        {
            double height = entries[index].HeightPt;
            if (used > 0.0 && used + height > available)
            {
                column++;
                used = 0.0;
            }

            if (column >= maxColumns)
            {
                break;
            }

            packed.Add(new PlacedEntry(index, column * columnWidth, used));
            columnsUsed = column + 1;
            used += height;
            tallest = Math.Max(tallest, used);
        }

        // The columns that HOLD an entry. The break above leaves `column` one past the last of them
        // when §9 clips, and counting from it reserved a column no entry was drawn in — the cap's
        // whole width rather than the columns' own, which narrowed the plot and pulled the box off
        // §9's 10 pt from the chart-area edge on exactly the legends that clip.
        double reserve = Math.Min(columnsUsed * columnWidth, cap);

        // The box is exactly as tall as the entries it holds — see `available` above.
        double boxHeight = tallest;

        // §9's last row — the legend box sits 10 pt from the chart-area edge — against step 1's
        // 6 pt inset: the box's outer edge is 4 pt inside the inner rect, and the other half of
        // step 3's 8 pt pad is what lands between the plot and the legend. Step 3 states the
        // reserve's width and not where in it the box goes, so this row is what decides that, in
        // both directions: at `l` the 4 pt is the gap to the left-hand edge and the entries run
        // rightwards from it (OPEN-32(r)).
        double edge = ChartDefaults.LegendEdgeGapPt - ChartDefaults.InnerInsetPt;
        double left = position == LegendPosition.Left
            ? inner.X + edge
            : inner.X + inner.W - reserve + edge;

        // §9 gives `tr` its own anchor — "legend box anchored to the top of the band" — and states
        // nothing for `r` and `l`. The contrast is the rule: a sentence that singles out one
        // position's anchor says the others are not that, and centred in the band is what is left.
        // The 10 pt above is the gap to the edge the reserve is taken from — the right-hand one
        // here — so `tr`'s anchor and it are two different edges and do not compete.
        double top = position == LegendPosition.TopRight
            ? inner.Y
            : inner.Y + ((inner.H - boxHeight) / 2.0);

        var placed = new List<PlacedEntry>(packed.Count);
        foreach (PlacedEntry entry in packed)
        {
            placed.Add(entry with
            {
                LeftPt = left + entry.LeftPt,
                TopPt = top + entry.TopPt,
            });
        }

        IrRect remaining = legend.Overlay
            ? inner
            : position == LegendPosition.Left
                ? new IrRect(inner.X + reserve, inner.Y, Math.Max(0.0, inner.W - reserve), inner.H)
                : new IrRect(inner.X, inner.Y, Math.Max(0.0, inner.W - reserve), inner.H);

        return new LegendPlan(remaining, entries, placed, font, sizePt, color, lineHeight);
    }

    /// <summary>§9's <c>t</c>/<c>b</c> arm: rows filled left to right with 2.87 pt gaps, wrapping.</summary>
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

        // The packing, once: an entry starts a new row when it would run past the inner width, and
        // a row is as tall as its tallest entry, because an entry §9 wrapped is several lines tall
        // and the entries beside it are not.
        var rows = new List<List<int>>();
        var heights = new List<double>();
        var current = new List<int>();
        double x = 0.0;
        double rowHeight = 0.0;

        for (int index = 0; index < entries.Count; index++)
        {
            double advance = entries[index].WidthPt + (current.Count > 0 ? ChartDefaults.LegendRowGapPt : 0.0);
            if (current.Count > 0 && x + advance > inner.W)
            {
                rows.Add(current);
                heights.Add(rowHeight);
                current = [];
                x = 0.0;
                rowHeight = 0.0;
                advance = entries[index].WidthPt;
            }

            current.Add(index);
            x += advance;
            rowHeight = Math.Max(rowHeight, entries[index].HeightPt);
        }

        if (current.Count > 0)
        {
            rows.Add(current);
            heights.Add(rowHeight);
        }

        // Rows while they fit under §4 step 3's 0.30 height cap, and always the first one: a legend
        // whose single row is taller than the cap is clipped by the chart area rather than dropped
        // whole, which is what leaves W4012 counting entries that were drawn.
        int drawnRows = 0;
        double stacked = 0.0;
        for (int row = 0; row < rows.Count; row++)
        {
            double next = stacked + heights[row];
            if (row > 0 && next + ChartDefaults.LegendHeightPadPt > cap)
            {
                break;
            }

            stacked = next;
            drawnRows++;
        }

        double reserve = Math.Min(stacked + ChartDefaults.LegendHeightPadPt, cap);

        // §9's last row again: the box's outer edge — the top one at `t`, the bottom one at `b` —
        // sits 10 − 6 pt inside the inner rect. Here that is the WHOLE of step 3's 4 pt pad rather
        // than half of it, so a row legend leaves no gap at all between itself and the plot; §4
        // states neither split (OPEN-32(r)). Unconditional, because §9's row states no exception:
        // when a single row is taller than the 0.30 cap — the one case the reserve cannot hold the
        // box — the rows still start from the edge and run over the plot, which is what the `t` arm
        // has always done downward and is now what `b` does upward.
        double edge = ChartDefaults.LegendEdgeGapPt - ChartDefaults.InnerInsetPt;
        double first = position == LegendPosition.Top
            ? inner.Y + edge
            : inner.Y + inner.H - edge - stacked;

        var placed = new List<PlacedEntry>();
        double y = 0.0;
        for (int row = 0; row < drawnRows; row++)
        {
            double at = inner.X;
            foreach (int index in rows[row])
            {
                placed.Add(new PlacedEntry(
                    index,
                    at,
                    first + y));
                at += entries[index].WidthPt + ChartDefaults.LegendRowGapPt;
            }

            y += heights[row];
        }

        IrRect remaining = legend.Overlay
            ? inner
            : position == LegendPosition.Top
                ? new IrRect(inner.X, inner.Y + reserve, inner.W, Math.Max(0.0, inner.H - reserve))
                : new IrRect(inner.X, inner.Y, inner.W, Math.Max(0.0, inner.H - reserve));

        return new LegendPlan(remaining, entries, placed, font, sizePt, color, lineHeight);
    }

    /// <summary>§4 step 7's legend, painted last of all. No box fill and no border (§9).</summary>
    /// <remarks>
    /// The sample is centred on the entry's <b>first</b> line and not on the entry, so a name §9
    /// wrapped keeps its swatch beside the line the reader starts at rather than floating halfway
    /// down the entry. §9 measures the swatch against one-line entries only and states nothing for
    /// a wrapped one (<c>OPEN-32</c>(r)).
    /// </remarks>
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

            if (entry.Line is { } look)
            {
                // §9: "sample, line/scatter — horizontal line 19.20 pt long at series width/colour,
                // with the series marker centred on it". A series drawn without a line (its a:ln is
                // a:noFill) shows its marker alone, and one without a marker its line alone — the
                // sample is the series' own look, whatever of it there is (FS-05 OPEN-35(j)).
                double end = placed.LeftPt + ChartDefaults.LegendLineSampleLengthPt;
                if (look.Stroke is { } stroke)
                {
                    _ops.Add(new IrStrokePathOp(
                        [new IrPathSeg('M', [placed.LeftPt, centre]), new IrPathSeg('L', [end, centre])],
                        stroke.Color.Value,
                        stroke.WidthPt));
                }

                if (look.Marker is { } marker)
                {
                    MarkerGeometry.Draw(
                        marker.Symbol,
                        placed.LeftPt + (ChartDefaults.LegendLineSampleLengthPt / 2.0),
                        centre,
                        marker.SizePt,
                        marker.Paint,
                        _ops);
                }
            }
            else if (entry.Color is { } color)
            {
                // §9: "sample, bar/area/pie — 4.94 pt filled square, no outline". A series whose
                // fill is a:noFill fills it with nothing, and its text keeps its place after the
                // square's width (FS-05 OPEN-37(i)).
                _ops.Add(new IrFillRectOp(
                    new IrRect(
                        placed.LeftPt,
                        centre - (ChartDefaults.LegendSampleSizePt / 2.0),
                        ChartDefaults.LegendSampleSizePt,
                        ChartDefaults.LegendSampleSizePt),
                    color.Value));
            }

            double text = placed.LeftPt + SampleWidth(entry.Line) + ChartDefaults.LegendSampleGapPt;
            for (int line = 0; line < entry.Lines.Count; line++)
            {
                _ops.AddRange(_text.Draw(
                    entry.Lines[line],
                    legend.Font,
                    legend.SizePt,
                    legend.Color,
                    text,
                    _text.CentredBaseline(
                        legend.Font,
                        legend.SizePt,
                        centre + (line * legend.LineHeightPt))));
            }
        }
    }

    /// <summary>§9's sample width for one series: the square's side, or the line's length.</summary>
    private static double SampleWidth(PlottedSeries series) => SampleWidth(series.Line);

    /// <summary>§9's sample width for a series whose line-family look is <paramref name="line"/>.</summary>
    private static double SampleWidth(LineLook? line) =>
        line is null ? ChartDefaults.LegendSampleSizePt : ChartDefaults.LegendLineSampleLengthPt;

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
        bool transposed,
        ChartAxes axes,
        CategoryLabels categories,
        IReadOnlyList<string> valueLabels)
    {
        AxisText value = LabelTextOf(axes.Value);
        AxisText category = LabelTextOf(axes.Category);
        AxisText title = AxisTitleTextOf();
        double tick = ChartDefaults.AxisLabelGapPt + ChartDefaults.TickLengthPt;

        double widestValue = 0.0;
        foreach (string label in valueLabels)
        {
            widestValue = Math.Max(widestValue, _text.Measure(label, value.Font, value.SizePt));
        }

        // Through CategoryLabels.Widest rather than a loop over n: §2's n is a count the file
        // declares, and measuring a declared two hundred million ordinals through the shaper is the
        // same amplification the sparse representation exists to refuse. That type's remarks carry
        // why the answer is still the widest label.
        double widestCategory = categories.Widest(label => _text.Measure(label, category.Font, category.SizePt));

        // A deleted axis drops its band and keeps its scale (§4 step 4's last sentence).
        bool valueShown = axes.Value is { Deleted: false };
        bool categoryShown = axes.Category is { Deleted: false };

        // §3.1's transposition decides which band each axis takes: a column chart's value axis is
        // vertical (a width on the left) and its category axis horizontal (a height at the bottom);
        // barDir=bar swaps them, which is §11's bar-clustered F8, "value-axis labels below plot".
        // Each band is measured at its OWN axis's text — §7's 9 pt unless that axis's c:txPr says
        // otherwise — because step 4's "category label height" and "max formatted value-label
        // width" are properties of the labels that axis draws.
        double left = transposed
            ? (categoryShown ? widestCategory + tick : 0.0)
            : (valueShown ? widestValue + tick : 0.0);
        double bottom = transposed
            ? (valueShown ? value.LineHeightPt + tick : 0.0)
            : (categoryShown ? category.LineHeightPt + tick : 0.0);

        // A deleted axis reserves nothing, and its title is part of what the reserve was for
        // (§4 step 4's "its reserve is dropped"). AxisTitleOf returns none for one, so the band below
        // is not taken and left blank; ResolveAxes is where the occurrence that omission owes is
        // recorded (FS-05 OPEN-32(o)).
        _valueTitle = AxisTitleOf(axes.Value, title.Font, title.SizePt);
        _categoryTitle = AxisTitleOf(axes.Category, title.Font, title.SizePt);

        // "Axis titles add one line height + 2 pt each (category: below bottom band; value: left of
        // left band, vertical text per §10)" — and on the transposed axes each title follows its own
        // axis, so a bar chart's value-axis title is the horizontal one below the plot.
        double titleBand = title.LineHeightPt + ChartDefaults.AxisTitleGapPt;
        if (_valueTitle is not null)
        {
            if (transposed)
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
            if (transposed)
            {
                left += titleBand;
            }
            else
            {
                bottom += titleBand;
            }
        }

        ReportManualLayout();

        _valueBandPt = transposed ? bottom : left;
        _categoryBandPt = transposed ? left : bottom;

        return new IrRect(
            inner.X + left,
            inner.Y,
            Math.Max(0.0, inner.W - left),
            Math.Max(0.0, inner.H - bottom));
    }

    /// <summary>
    /// §4 step 5's override, at this milestone: a manual plot-area layout is not honoured (§4.5),
    /// and the automatic rectangle is used in its place.
    /// </summary>
    private void ReportManualLayout()
    {
        if (_chart.PlotArea.Layout is not null)
        {
            Warn(ChartWarnings.ManualLayoutIgnored, []);
            Record(ChartConstruct.ManualLayout, FeatureStatus.Approximated, ManualLayoutDetail);
        }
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
    /// <remarks>
    /// A gradient, pattern or picture fill takes §7's arm, as §4 step 1's chart-area fill does: the
    /// first stop or the foreground, W4015, <c>approximated</c>. Before that arm was read here such a
    /// fill painted nothing and said nothing, which is the one outcome FS-00 §7 rules out.
    /// </remarks>
    private void PaintPlotFill(IrRect plotRect)
    {
        Rgba? fill = _chart.PlotArea.Fill switch
        {
            { Kind: FillKind.Solid, Solid: { } solid } plot => StatedAreaFill(plot, solid),
            { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture } plot =>
                ApproximatedAreaFill(plot),
            _ => null,
        };

        if (fill is { } color)
        {
            _ops.Add(new IrFillRectOp(plotRect, color.Value));
        }
    }

    /// <summary>§5's major gridlines: one line across the plot at every tick that asks for them.</summary>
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

        if (axes.Value is { MajorGridlines: true })
        {
            PaintValueGridlines(plotRect, slots.Transposed, scale);
        }

        if (axes.Category is { MajorGridlines: true } && slots.Count > 0)
        {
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

            for (int index = 0; index <= slots.Count; index += step)
            {
                _ops.Add(Across(plotRect, !slots.Transposed, slots.Boundary(index)));
            }
        }
    }

    /// <summary>One value axis's major gridlines: a line across the plot at each of its ticks.</summary>
    /// <remarks>
    /// Bounded by the scale's own ticks, which is the same count §5's labels and marks run to:
    /// <see cref="BuildScale(ChartAxis?, IEnumerable{double})"/> returns no scale whose span is not
    /// finite and none whose ticks the frame cannot draw apart. A second bound here — the frame's
    /// capacity, say — would draw lines at values past axisMax rather than fewer lines.
    /// </remarks>
    private void PaintValueGridlines(IrRect plotRect, bool horizontalAxis, ValueScale scale)
    {
        for (int index = 0; index < scale.TickCount; index++)
        {
            _ops.Add(Across(plotRect, horizontalAxis, ValuePosition(plotRect, horizontalAxis, scale, scale.Tick(index))));
        }
    }

    /// <summary>One gridline across the plot, at <paramref name="at"/> along the axis it belongs to.</summary>
    private static IrLineOp Across(IrRect plotRect, bool vertical, double at) => vertical
        ? new IrLineOp(at, plotRect.Y, at, plotRect.Y + plotRect.H, ChartDefaults.Gridline.Value, ChartDefaults.GridlineWidthPt)
        : new IrLineOp(plotRect.X, at, plotRect.X + plotRect.W, at, ChartDefaults.Gridline.Value, ChartDefaults.GridlineWidthPt);

    // ------------------------------------------------------------- §4 step 7 ---

    /// <summary>
    /// §3's series geometry for every planned plot — §3.1's bars, §3.2's polylines and markers and
    /// §3.4's area polygons — wrapped in §4 step 7's <c>save</c>/<c>clipRect</c>/<c>restore</c>.
    /// </summary>
    /// <remarks>
    /// One clip for the whole group, and the plots inside it in the order §1 renders them, so a later
    /// plot paints over an earlier one exactly as a later series of one plot does: §4 step 7's
    /// "series (document order …)" and §3.4's "later series paint over earlier" are one rule across
    /// the plots of a combo, and a combo's line is series geometry over the bars it is drawn after.
    /// </remarks>
    private void PaintSeries(
        IrRect plotRect,
        CategorySlots slots,
        IReadOnlyList<PlotSeries> plots,
        ValueScale scale)
    {
        if (slots.Count == 0 || plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        var body = new List<IrOp>();
        foreach (PlotSeries plot in plots)
        {
            // A stacked plot has its frame, axes and legend and not its series — W4003's sentence,
            // which SelectPlots has already written.
            if (plot.Plot.Stacked || plot.Series.Count == 0)
            {
                continue;
            }

            if (plot.Plot.Family == PlotFamily.Line)
            {
                PaintLines(plotRect, slots, plot, scale, body);
            }
            else if (plot.Plot.Family == PlotFamily.Area)
            {
                PaintAreas(plotRect, slots, plot, scale, body);
            }
            else
            {
                PaintBars(plotRect, slots, plot, scale, body);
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

    /// <summary>§3.1 steps 1–4 for one clustered bar plot.</summary>
    private static void PaintBars(
        IrRect plotRect,
        CategorySlots slots,
        PlotSeries plot,
        ValueScale scale,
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

        double zero = ValuePosition(plotRect, slots.Transposed, scale, Clamp(0.0, scale));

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
                if (!one.NoFill)
                {
                    body.Add(new IrFillRectOp(bar, one.Color.Value));
                }

                // §3.1 step 4: "No outline by default; c:spPr/a:ln honoured when explicit." A
                // width outside a:ln's type — negative, which the IR validator refuses — is read as
                // absent, the same guard §3.2's stroke takes.
                if (one.Outline is { } outline)
                {
                    body.Add(new IrStrokePathOp(
                        Rectangle(bar),
                        (outline.Color ?? one.Color).Value,
                        Width(outline.WidthPt, ChartDefaults.SeriesLineWidthPt)));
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

    // --------------------------------------------------------- §5's furniture ---

    /// <summary>§5's axis lines, tick marks, labels and titles, after the series and before the title.</summary>
    private void PaintAxes(
        IrRect plotRect,
        CategorySlots slots,
        ChartAxes axes,
        ValueScale scale,
        CategoryLabels categories,
        IReadOnlyList<string> valueLabels)
    {
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            return;
        }

        AxisText title = AxisTitleTextOf();

        if (axes.Value is { Deleted: false } valueAxis)
        {
            // A column chart's value axis runs up the left edge; a bar chart's runs along the bottom.
            PaintValueAxis(
                plotRect,
                slots.Transposed,
                valueAxis,
                scale,
                valueLabels,
                slots.Transposed ? plotRect.Y + plotRect.H : plotRect.X);
            PaintAxisTitle(plotRect, slots.Transposed, _valueTitle, onValueAxis: true, title.Font, title.SizePt, title.Color);
        }

        if (axes.Category is { Deleted: false } categoryAxis)
        {
            PaintCategoryAxis(plotRect, slots, categoryAxis, scale, categories, LabelTextOf(categoryAxis), title);
        }
    }

    /// <summary>
    /// The text one axis's labels are drawn in: §7's defaults, overridden by that axis's own
    /// <c>c:txPr</c> — or, where the axis states none, the chart's.
    /// </summary>
    /// <remarks>
    /// <b>The axis's own <c>c:txPr</c> is the override §7 names for its labels</b> — "overridable by
    /// <c>c:txPr</c>" — and it is the nearest one, so it is read first and whole, the reading the
    /// legend's <c>c:txPr</c> already takes against the chart's (FS-05 <c>OPEN-36</c>(c)). Read
    /// from the chart-level properties alone, an axis stating 10 pt bold labels drew them at 9 pt
    /// regular (<c>CHT/title-legend-text</c>).
    /// </remarks>
    private AxisText LabelTextOf(ChartAxis? axis)
    {
        TextProps? props = axis?.TxPr ?? _chart.TxPr;
        return new AxisText(
            _text.Key(props),
            ChartText.Size(props, ChartDefaults.TextSizePt),
            ChartText.Color(props),
            props?.RotationDeg);
    }

    /// <summary>
    /// The text an axis title is drawn in: §7's defaults under the chart's <c>c:txPr</c>, which is
    /// what this renderer has always given a title on an axis.
    /// </summary>
    private AxisText AxisTitleTextOf() => new(
        _text.Key(_chart.TxPr),
        ChartText.Size(_chart.TxPr, ChartDefaults.TextSizePt),
        ChartText.Color(_chart.TxPr),
        null);

    /// <summary>
    /// §10's last sentence: a rotated label is drawn horizontally, and W4010 says so.
    /// </summary>
    /// <remarks>
    /// Any <c>a:bodyPr/@rot</c> other than zero is a rotation the IR cannot carry at this milestone
    /// (§10, Open 5) — §10 names no value that is not one (FS-05 <c>OPEN-36</c>(d)). Raised where the
    /// labels are drawn, so an axis that draws none — deleted, or with no category to label — owes
    /// nothing. Before this the attribute was read into the model and never consulted, so a −45°
    /// category axis was drawn level with no entry saying it was not tilted
    /// (<c>CHT/title-legend-text</c>).
    /// </remarks>
    private void ReportRotatedLabels(AxisText text, ChartConstruct construct)
    {
        if (text.RotationDeg is { } rotation && double.IsFinite(rotation) && rotation != 0.0)
        {
            Warn(ChartWarnings.RotatedTextApproximated, []);
            Record(construct, FeatureStatus.Approximated, RotatedTextDetail);
        }
    }

    /// <summary>§5's value axis: its line, its ticks on the line, and its labels at the plot's edge.</summary>
    /// <param name="plotRect">§4 step 5's <c>rect_plot</c>.</param>
    /// <param name="horizontal">
    /// Whether the axis runs along the plot's bottom — a <c>barDir="bar"</c> chart's value axis, or a
    /// scatter's x axis — rather than up its left side.
    /// </param>
    /// <param name="axis">The axis.</param>
    /// <param name="scale">Its scale.</param>
    /// <param name="labels">One label per major tick.</param>
    /// <param name="lineAt">
    /// Where the line sits on the axis it crosses: the plot's edge for §3.1–§3.4's families, and the
    /// crossed axis's zero for a scatter's pair (FS-05 <c>OPEN-39</c>(i)). The labels stay in the band
    /// §4 step 4 reserved at the plot's edge wherever the line is.
    /// </param>
    private void PaintValueAxis(
        IrRect plotRect,
        bool horizontal,
        ChartAxis axis,
        ValueScale scale,
        IReadOnlyList<string> labels,
        double lineAt)
    {
        AxisText text = LabelTextOf(axis);
        FontKey font = text.Font;
        double sizePt = text.SizePt;
        Rgba color = text.Color;
        ReportRotatedLabels(text, ChartConstruct.AxisValue);

        uint line = (axis.Line?.Color ?? ChartDefaults.AxisLine).Value;
        double width = Width(axis.Line?.WidthPt, ChartDefaults.AxisLineWidthPt);

        if (axis.Line is not { NoLine: true })
        {
            _ops.Add(horizontal
                ? new IrLineOp(plotRect.X, lineAt, plotRect.X + plotRect.W, lineAt, line, width)
                : new IrLineOp(lineAt, plotRect.Y, lineAt, plotRect.Y + plotRect.H, line, width));
        }

        (double outward, double inward) = TickExtents(axis.MajorTickMark);
        double labelBand = ChartDefaults.TickLengthPt + ChartDefaults.AxisLabelGapPt;

        for (int index = 0; index < scale.TickCount && index < labels.Count; index++)
        {
            double at = ValuePosition(plotRect, horizontal, scale, scale.Tick(index));

            if (outward > 0.0 || inward > 0.0)
            {
                _ops.Add(horizontal
                    ? new IrLineOp(at, lineAt - inward, at, lineAt + outward, line, width)
                    : new IrLineOp(lineAt - outward, at, lineAt + inward, at, line, width));
            }

            string label = labels[index];
            double advance = _text.Measure(label, font, sizePt);

            if (horizontal)
            {
                // §5: "or below for horizontal value axis". Centred on the tick, which is the only
                // reading that makes a horizontal label belong to the tick it names — FS-05 OPEN-32.
                _ops.AddRange(_text.Draw(
                    label,
                    font,
                    sizePt,
                    color,
                    at - (advance / 2.0),
                    _text.CentredBaseline(
                        font,
                        sizePt,
                        plotRect.Y + plotRect.H + labelBand + (ChartDefaults.LineHeightFactor * sizePt / 2.0))));
            }
            else
            {
                // §5: "right-aligned 2 pt left of tick".
                _ops.AddRange(_text.Draw(
                    label,
                    font,
                    sizePt,
                    color,
                    plotRect.X - labelBand - advance,
                    _text.CentredBaseline(font, sizePt, at)));
            }
        }
    }

    /// <summary>§5's category axis: the line at the value axis's zero crossing, its ticks and labels.</summary>
    /// <remarks>
    /// Every position along the axis is <see cref="CategorySlots"/>'s, so a <c>c:orientation</c> of
    /// <c>maxMin</c> — §3's preamble: it "reverses that axis" — moves the ticks and the labels with
    /// the slots the series are drawn in, and the first category's label stays under the first
    /// category's geometry.
    /// </remarks>
    private void PaintCategoryAxis(
        IrRect plotRect,
        CategorySlots slots,
        ChartAxis axis,
        ValueScale scale,
        CategoryLabels categories,
        AxisText text,
        AxisText title)
    {
        FontKey font = text.Font;
        double sizePt = text.SizePt;
        Rgba color = text.Color;
        bool transposed = slots.Transposed;
        uint line = (axis.Line?.Color ?? ChartDefaults.AxisLine).Value;
        double width = Width(axis.Line?.WidthPt, ChartDefaults.AxisLineWidthPt);

        // §5: "line along the plot edge at the value-axis zero crossing (crosses autoZero; if 0
        // outside [axisMin,axisMax], the edge nearest zero)". Clamping zero onto the scale is that
        // sentence: inside the range it is the crossing, outside it is the nearer edge.
        double lineAt = ValuePosition(plotRect, transposed, scale, Clamp(0.0, scale));

        if (axis.Line is not { NoLine: true })
        {
            _ops.Add(transposed
                ? new IrLineOp(lineAt, plotRect.Y, lineAt, plotRect.Y + plotRect.H, line, width)
                : new IrLineOp(plotRect.X, lineAt, plotRect.X + plotRect.W, lineAt, line, width));
        }

        if (categories.Count == 0)
        {
            PaintAxisTitle(plotRect, transposed, _categoryTitle, onValueAxis: false, title.Font, title.SizePt, title.Color);
            return;
        }

        ReportRotatedLabels(text, ChartConstruct.AxisCategory);
        (double outward, double inward) = TickExtents(axis.MajorTickMark);

        // §5's label skipping: N = ceil(n × maxLabelWidth / axisLengthPt), maxLabelWidth being the
        // widest label + 4 pt, with c:tickLblSkip/c:tickMarkSkip overriding it.
        double widest = categories.Widest(label => _text.Measure(label, font, sizePt));

        double axisLength = slots.Length;
        int computed = axisLength > 0.0
            ? (int)Math.Ceiling(categories.Count * (widest + ChartDefaults.CategoryLabelPadPt) / axisLength)
            : 1;

        // The floor under both skips. §5's own formula already thins the labels of a dense axis, but
        // an explicit c:tickLblSkip or c:tickMarkSkip of 1 overrides it, and n is a count the file
        // DECLARES — so "one tick per slot boundary" over a declared two hundred million is two
        // hundred million line ops on a 288 pt axis. Two boundaries closer than a point are one
        // boundary, so the floor loses no visible mark; FS-05 OPEN-32(p) carries the silence.
        int floorSkip = BoundarySkip(slots);
        if (floorSkip > 1)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, DenseCategoryAxisDetail);
        }

        int labelSkip = Math.Max(floorSkip, Math.Max(1, axis.TickLabelSkip ?? computed));
        int markSkip = Math.Max(floorSkip, Math.Max(1, axis.TickMarkSkip ?? 1));

        if (outward > 0.0 || inward > 0.0)
        {
            // §5: "tick marks at slot boundaries (crossBetween=between)", which is n + 1 of them.
            for (int index = 0; index <= categories.Count; index += markSkip)
            {
                double at = slots.Boundary(index);
                _ops.Add(transposed
                    ? new IrLineOp(lineAt - outward, at, lineAt + inward, at, line, width)
                    : new IrLineOp(at, lineAt - inward, at, lineAt + outward, line, width));
            }
        }

        // The band the labels sit in stays outside the plot even when the axis line is interior —
        // §5's "when the axis line is interior (negative bars) labels remain in the band adjacent to
        // the plot edge".
        double bandEdge = transposed ? plotRect.X : plotRect.Y + plotRect.H;
        double labelBand = ChartDefaults.TickLengthPt + ChartDefaults.AxisLabelGapPt;

        for (int index = 0; index < categories.Count; index += labelSkip)
        {
            string label = categories[index];
            double advance = _text.Measure(label, font, sizePt);
            double centre = slots.Centre(index);

            if (transposed)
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

        PaintAxisTitle(plotRect, transposed, _categoryTitle, onValueAxis: false, title.Font, title.SizePt, title.Color);
    }

    /// <summary>§5's tick-mark tokens, as lengths outward from and inward past the axis line.</summary>
    /// <remarks>
    /// <para>
    /// <b>The absent element is <c>cross</c>, not <c>out</c></b> — measured on the rig at build
    /// 16.0.20326 by stripping <c>c:majorTickMark</c> and reading back <c>xlTickMarkCross</c>, and
    /// so the arm every file that writes no tick element takes. <c>out</c>, <c>in</c> and
    /// <c>none</c> are honoured literally as §5 says.
    /// </para>
    /// <para>
    /// §5 measures <c>cross</c> as a rule <b>5.63 pt long across the axis line</b> and states
    /// neither how that length straddles the line nor what <c>in</c>'s length is. Half each side,
    /// and <c>out</c>'s own 2.25 pt for <c>in</c>, are both <c>OPEN-32</c>(d)'s readings: a rule
    /// "across" a line with no side named is the symmetric one, and the only inward length the
    /// section states anywhere is the one it gives <c>out</c>.
    /// </para>
    /// <para>
    /// The default arm therefore catches three things at once: the absent element, an explicit
    /// <c>cross</c>, and <see cref="TickMark.Unknown"/> — a token outside §5's vocabulary, which
    /// FS-05 <b>Open 16</b>(b) reads as the case the section states the default for, the same way
    /// <c>PlanLegend</c> reads an unknown <c>c:legendPos</c>.
    /// </para>
    /// </remarks>
    private static (double Outward, double Inward) TickExtents(TickMark? mark) => mark switch
    {
        TickMark.None => (0.0, 0.0),
        TickMark.Inside => (0.0, ChartDefaults.TickLengthPt),
        TickMark.Outside => (ChartDefaults.TickLengthPt, 0.0),
        _ => (ChartDefaults.CrossTickLengthPt / 2.0, ChartDefaults.CrossTickLengthPt / 2.0),
    };

    /// <summary>§4 step 4's axis title, horizontal below its axis or §10's upright stack beside it.</summary>
    private void PaintAxisTitle(
        IrRect plotRect,
        bool transposed,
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
        bool horizontal = transposed == onValueAxis;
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

/// <summary>One thing §9 gives a legend entry to: a series, or a pie's category.</summary>
/// <param name="Name">The entry's text — a series name, or a category label.</param>
/// <param name="Color">
/// The sample's fill — the series' colour, or the point's — or <see langword="null"/> for a point
/// whose <c>c:dPt</c>, or a series whose <c>c:spPr</c>, states <c>a:noFill</c>.
/// </param>
/// <param name="Line">The line family's look, which the sample is drawn from; <see langword="null"/> for a square.</param>
internal readonly record struct LegendItem(string Name, Rgba? Color, LineLook? Line);

/// <summary>One legend entry as §9 measures it.</summary>
/// <param name="Lines">
/// The entry's text, wrapped to the width §9 gives it — one line for all but a name too wide for
/// the reserve, and empty for a series with no name at all.
/// </param>
/// <param name="Color">
/// The series' colour — the square sample's fill — or <see langword="null"/> for a series whose fill
/// is <c>a:noFill</c>, whose square is not painted (FS-05 <c>OPEN-37</c>(i)).
/// </param>
/// <param name="WidthPt">Sample + gap + the widest line, in points.</param>
/// <param name="HeightPt">One line pitch per line, in points, and never less than one.</param>
/// <param name="Line">
/// The line family's stroke and marker, which §9's line sample is drawn from — or
/// <see langword="null"/> for a series whose sample is the square.
/// </param>
internal readonly record struct LegendEntry(
    IReadOnlyList<string> Lines,
    Rgba? Color,
    double WidthPt,
    double HeightPt,
    LineLook? Line);

/// <summary>Where §9's packing put one entry.</summary>
/// <param name="Index">Its position in the entry list.</param>
/// <param name="LeftPt">The sample's left edge, in sheet points.</param>
/// <param name="TopPt">The top of the entry's FIRST line box, in sheet points.</param>
internal readonly record struct PlacedEntry(int Index, double LeftPt, double TopPt);

/// <summary>§9's legend after §4 step 3 has reserved for it.</summary>
/// <param name="Remaining">What the inner rect has left after the reserve.</param>
/// <param name="Entries">Every entry, including any §9's overflow rule dropped.</param>
/// <param name="Placed">The entries that are drawn, and where.</param>
/// <param name="Font">The font §7 gives the entries.</param>
/// <param name="SizePt">Its size, in points.</param>
/// <param name="Color">Its colour.</param>
/// <param name="LineHeightPt">§9's row pitch — 16.875 pt at the 9 pt text §7 gives it.</param>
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

/// <summary>The text one axis draws its labels, or its title, in.</summary>
/// <param name="Font">The face.</param>
/// <param name="SizePt">The size, in points.</param>
/// <param name="Color">The colour.</param>
/// <param name="RotationDeg">The <c>a:bodyPr/@rot</c> the properties state, in degrees, or <see langword="null"/>.</param>
internal readonly record struct AxisText(FontKey Font, double SizePt, Rgba Color, double? RotationDeg)
{
    /// <summary>§4 step 4's "font line height = 1.2 × size".</summary>
    internal double LineHeightPt => ChartDefaults.LineHeightFactor * SizePt;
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
internal readonly record struct CategorySlots(IrRect Plot, bool Transposed, bool Reversed, int Count)
{
    /// <summary>The category axis's length, in points — <c>W</c>, or <c>H</c> on the transposed axes.</summary>
    internal double Length => Transposed ? Plot.H : Plot.W;

    /// <summary>§3's slot width <c>S = W/n</c> (<c>H/n</c> transposed); 0 when there are no slots.</summary>
    internal double Width => Count > 0 ? Length / Count : 0.0;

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
    internal double Centre(int index) => At((index + 0.5) * Width);
}
