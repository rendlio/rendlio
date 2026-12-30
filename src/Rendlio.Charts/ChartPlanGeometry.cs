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

        TextProps? props = OverChart(legend.TxPr);
        FontKey font = _text.Key(props);
        double sizePt = ChartText.Size(props, ChartDefaults.TextSizePt);
        Rgba color = _text.Color(props);
        double lineHeight = _text.LineHeight(font, sizePt);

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

        var entries = new List<LegendEntry>(items.Count);
        bool wrapped = false;
        foreach (LegendItem one in items)
        {
            // §9's two samples are different widths — a square for bar/area/pie, a line for
            // line/scatter — so an entry's text starts where its own sample ends. A side legend's text
            // wraps at a fraction of the chart's width; a row's at the inner width (OPEN-32(r)).
            double lead = SampleLead(one.Line, sizePt);
            double textWidth = Math.Max(0.0, rows ? inner.W - lead : ChartDefaults.LegendTextCap * _frame.W);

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
                lead + widest,

                // An entry with no text at all still occupies its line: §9 gives one entry per
                // series and the sample is drawn whether the series is named or not.
                (Math.Max(1, lines.Count) * lineHeight) + ChartDefaults.LegendEntryGapPt,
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

    /// <summary>§9's <c>r</c>/<c>l</c>/<c>tr</c> arm: one column, and the entries it has no height for dropped.</summary>
    /// <remarks>
    /// Excel's own column, read off twelve legends (FS-05 §4.9): the widest text ends a fixed distance from
    /// the chart area's right edge — or the samples start at the plot's inset, at <c>l</c> — and the
    /// column is centred between the title's bottom and the chart area's. There is no second column:
    /// sixteen entries in a frame with room for ten draw ten.
    /// </remarks>
    private LegendPlan ColumnLegend(
        IrRect inner,
        ChartLegend legend,
        List<LegendEntry> entries,
        LegendPosition position,
        FontKey font,
        double sizePt,
        Rgba color,
        double lineHeight)
    {
        double bandTop = _titleHeightPt > 0.0 ? _frame.Y + _titleHeightPt + ChartDefaults.TitleToLegendPt : _frame.Y;
        double available = _frame.Y + _frame.H - ChartDefaults.InnerInsetPt - bandTop;

        // An entry taller than the whole band is still drawn rather than dropped — the answer
        // FS-03 §8.5 gives a wrap unit that fits on no line.
        double widest = 0.0;
        double used = 0.0;
        int drawn = 0;
        foreach (LegendEntry entry in entries)
        {
            if (drawn > 0 && used + entry.HeightPt > available)
            {
                break;
            }

            used += entry.HeightPt;
            drawn++;
        }

        // The column is as wide as its widest entry, drawn or not — and as wide as the text may be once
        // one of them had to wrap.
        foreach (LegendEntry entry in entries)
        {
            widest = Math.Max(
                widest,
                entry.Lines.Count > 1
                    ? SampleLead(entry.Line, sizePt) + (ChartDefaults.LegendWrappedColumn * _frame.W)
                    : entry.WidthPt);
        }

        double left = position == LegendPosition.Left
            ? _frame.X + ChartDefaults.InnerInsetPt
            : _frame.X + _frame.W - ChartDefaults.LegendTextEdgePt - widest;
        double top = position == LegendPosition.TopRight
            ? inner.Y - ChartDefaults.LegendRowRisePt
            : bandTop + ((_frame.Y + _frame.H - bandTop - used) / 2.0);

        var placed = new List<PlacedEntry>(drawn);
        double y = top;
        for (int index = 0; index < drawn; index++)
        {
            placed.Add(new PlacedEntry(index, left, y));
            y += entries[index].HeightPt;
        }

        double reserve = widest + ChartDefaults.LegendColumnPadPt;
        double width = Math.Max(0.0, inner.W - reserve);
        IrRect remaining = (legend.Overlay, position) switch
        {
            (true, _) => inner,
            (_, LegendPosition.Left) => new IrRect(inner.X + reserve, inner.Y, width, inner.H),

            // Excel keeps a corner legend's height free as well as its width.
            (_, LegendPosition.TopRight) => new IrRect(
                inner.X,
                inner.Y + used,
                width,
                Math.Max(0.0, inner.H - used - ChartDefaults.LegendRowPadPt)),
            _ => new IrRect(inner.X, inner.Y, width, inner.H),
        };

        return new LegendPlan(remaining, entries, placed, font, sizePt, color, lineHeight);
    }

    /// <summary>§9's <c>t</c>/<c>b</c> arm: rows filled left to right, wrapping, each centred on the chart.</summary>
    private LegendPlan RowLegend(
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
        double gap = ChartDefaults.LegendRowGapPt + (0.75 * sizePt);

        // The packing, once: an entry starts a new row when it would run past the inner width, and
        // a row is as tall as its tallest entry, because an entry §9 wrapped is several lines tall
        // and the entries beside it are not.
        var rows = new List<(List<int> Entries, double WidthPt, double HeightPt)>();
        List<int> current = [];
        double x = 0.0;
        double rowHeight = 0.0;
        for (int index = 0; index < entries.Count; index++)
        {
            double advance = entries[index].WidthPt + (current.Count > 0 ? gap : 0.0);
            if (current.Count > 0 && x + advance > inner.W)
            {
                rows.Add((current, x, rowHeight));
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
            rows.Add((current, x, rowHeight));
        }

        // Rows while they fit under §4 step 3's height cap, and always the first one: a legend whose
        // single row is taller than the cap is clipped by the chart area rather than dropped whole,
        // which is what leaves W4012 counting entries that were drawn.
        int drawnRows = 0;
        double stacked = 0.0;
        foreach ((_, _, double height) in rows)
        {
            if (drawnRows > 0 && stacked + height + ChartDefaults.LegendRowPadPt > cap)
            {
                break;
            }

            stacked += height;
            drawnRows++;
        }

        double y = position == LegendPosition.Top
            ? inner.Y - ChartDefaults.LegendRowRisePt
            : _frame.Y + _frame.H - ChartDefaults.LegendRowEdgePt - stacked;
        var placed = new List<PlacedEntry>();
        foreach ((List<int> members, double width, double height) in rows.Take(drawnRows))
        {
            double at = _frame.X + ((_frame.W - width) / 2.0) + ChartDefaults.LegendRowShiftPt;
            foreach (int index in members)
            {
                placed.Add(new PlacedEntry(index, at, y));
                at += entries[index].WidthPt + gap;
            }

            y += height;
        }

        double reserve = stacked + ChartDefaults.LegendRowPadPt;
        IrRect remaining = legend.Overlay
            ? inner
            : new IrRect(
                inner.X,
                position == LegendPosition.Top ? inner.Y + reserve : inner.Y,
                inner.W,
                Math.Max(0.0, inner.H - reserve));

        _legendBelowPt = position == LegendPosition.Bottom && !legend.Overlay ? reserve : 0.0;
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
            double centre = placed.TopPt + ((ChartDefaults.LegendEntryGapPt + legend.LineHeightPt) / 2.0);
            double side = ChartDefaults.LegendSampleFactor * legend.SizePt;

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
                        Math.Min(marker.SizePt, ChartDefaults.LegendMarkerCapPt),
                        marker.Paint,
                        _ops);
                }
            }
            else if (entry.Color is { } color)
            {
                // §9: "sample, bar/area/pie — filled square, no outline". A series whose
                // fill is a:noFill fills it with nothing, and its text keeps its place after the
                // square's width (FS-05 OPEN-37(i)).
                _ops.Add(new IrFillRectOp(
                    new IrRect(
                        placed.LeftPt,
                        centre - (side / 2.0),
                        side,
                        side),
                    color.Value));
            }

            double text = placed.LeftPt + SampleLead(entry.Line, legend.SizePt);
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

    /// <summary>§9's distance from an entry's left edge to its text: the sample and the gap after it.</summary>
    private static double SampleLead(LineLook? line, double sizePt) => line is null
        ? ((ChartDefaults.LegendSampleFactor + ChartDefaults.LegendSampleGapFactor) * sizePt) - 1.0
        : ChartDefaults.LegendLineSampleLengthPt + ChartDefaults.LegendLineSampleGapPt;

    // ------------------------------------------------------------- §4 step 4 ---

    /// <summary>What a bottom legend keeps free below the plot, which a horizontal axis's title sits above.</summary>
    private double _legendBelowPt;

    /// <summary>The left edge of a vertical axis title's line box, once turned.</summary>
    private double _titleBoxPt;

    /// <summary>Whether the vertical axis's title stands right of the plot — beside a reversed value axis.</summary>
    private bool _sideTitleFar;

    private AxisTitle? _valueTitle;
    private AxisTitle? _categoryTitle;

    /// <summary>
    /// §4 step 4's reserves and step 5's <c>rect_plot</c>, on the axes §3.1's transposition puts
    /// them on.
    /// </summary>
    /// <param name="inner">What the title and the legend left.</param>
    /// <param name="transposed"><c>barDir="bar"</c>: the value axis is the horizontal one.</param>
    /// <param name="axes">The drawn pair.</param>
    /// <param name="sideLabels">The widest label of the axis that runs up the plot, in points.</param>
    /// <param name="crossing">
    /// Where along the value axis the category axis crosses it, 0 at its low-coordinate end and 1 at the
    /// other: only an axis at an end of the plot needs room beside it for its labels.
    /// </param>
    /// <param name="categories">The category labels an upright chart draws along its plot; none for a value axis there.</param>
    /// <param name="onTicks">Whether the first and last category sit on the plot's two edges.</param>
    /// <param name="belowLabels">
    /// The labels of a value axis that runs along the plot — the widest and the last, whose half stands
    /// past the plot's right edge.
    /// </param>
    private IrRect ReserveAxes(
        IrRect inner,
        bool transposed,
        ChartAxes axes,
        double sideLabels,
        double crossing,
        CategoryLabels categories,
        bool onTicks,
        (double WidestPt, double LastPt) belowLabels)
    {
        ChartAxis? side = transposed ? axes.Category : axes.Value;
        ChartAxis? below = transposed ? axes.Value : axes.Category;
        double aside = LabelsShown(side)
            ? sideLabels + SideLabelGap(LabelTextOf(side)) + ChartDefaults.OuterLabelPadPt - ChartDefaults.InnerInsetPt
            : 0.0;
        // The category axis sits at the value axis's zero, with its labels under it — left of it on a
        // barDir="bar" chart — or on the other side when the value axis runs backwards. Only labels that
        // fall outside the plot need a band: those of an axis inside it are drawn in the plot.
        bool backwards = axes.Value?.Scaling.MaxMin == true;
        bool nearEdge = !backwards && crossing <= 0.0;
        bool farEdge = backwards && crossing >= 1.0;

        // And the value axis at the first category's end of the plot, or at the other (ValueAxisFar).
        bool valueFar = ValueAxisFar(axes);
        double left = (transposed ? nearEdge : !valueFar) ? aside : 0.0;
        double far = (transposed ? farEdge : valueFar) ? aside : 0.0;

        // A deleted axis reserves nothing, and its title is part of what the reserve was for
        // (§4 step 4's "its reserve is dropped"); AxisTitleOf returns none for one.
        _valueTitle = AxisTitleOf(axes.Value);
        _categoryTitle = AxisTitleOf(axes.Category);
        AxisTitle? sideTitle = transposed ? _categoryTitle : _valueTitle;
        AxisTitle? belowTitle = transposed ? _valueTitle : _categoryTitle;
        _sideTitleFar = transposed ? backwards : valueFar;
        double sideTitleBand = sideTitle is { } vertical
            ? vertical.LineHeightPt + ((_sideTitleFar ? far : left) > 0.0 ? ChartDefaults.AxisTitleGapPt : ChartDefaults.BareAxisTitleGapPt)
            : 0.0;
        left += _sideTitleFar ? 0.0 : sideTitleBand;
        far += _sideTitleFar ? sideTitleBand : 0.0;

        double right = far;
        double beside = 0.0;
        if (LabelsShown(below))
        {
            AxisText text = LabelTextOf(below);
            double height;
            if (transposed || categories.Count == 0)
            {
                height = TurnedHeight(text.LineHeightPt, LabelTurn(text), belowLabels.WidestPt);
                if (LabelTurn(text) == 0.0 && below!.Scaling.MaxMin)
                {
                    left = Math.Max(left, belowLabels.LastPt / 2.0);
                }
                else if (LabelTurn(text) == 0.0)
                {
                    right += belowLabels.LastPt / 2.0;
                }
            }
            else
            {
                int steps = onTicks && categories.Count > 1 ? categories.Count - 1 : categories.Count;
                double slot = Math.Max(0.0, inner.W - left - right) / steps;
                _categoryFit = FitLabels(below!, text, categories, slot);
                height = _categoryFit.HeightPt;

                // The first and the last label are kept inside the chart area: where one reaches past the
                // plot by more than the plot's own distance from the edge, the plot gives way.
                double half = onTicks ? 0.0 : slot / 2.0;
                bool level = _categoryFit.TurnDeg == 0.0;
                double first = level
                    ? (_categoryFit.Lines > 1 ? 0.0 : _text.Measure(categories[0], text.Font, text.SizePt) / 2.0)
                    : (_text.Measure(categories[0], text.Font, text.SizePt) * ChartMath.Cos(_categoryFit.TurnDeg))
                        + (text.LineHeightPt * Math.Abs(ChartMath.Sin(_categoryFit.TurnDeg)) / 2.0);
                double margin = level ? ChartDefaults.InnerInsetPt : ChartDefaults.TurnedLabelEdgePt;
                left = Math.Max(left, first - half - ChartDefaults.InnerInsetPt + margin);
                right += level && _categoryFit.Lines == 1
                    ? Math.Max(0.0, (_text.Measure(categories[categories.Count - 1], text.Font, text.SizePt) / 2.0) - half)
                    : 0.0;
            }

            beside = height + BelowLabelGap(text) + ChartDefaults.BottomLabelPadPt - ChartDefaults.InnerInsetPt;
        }

        double bottom = (transposed ? !valueFar : nearEdge) ? beside : 0.0;
        double top = (transposed ? valueFar : farEdge) ? beside : 0.0;
        bottom += belowTitle is { } horizontal ? horizontal.LineHeightPt + ChartDefaults.AxisTitleGapPt : 0.0;

        _titleBoxPt = _sideTitleFar
            ? inner.X + inner.W + ChartDefaults.InnerInsetPt - ChartDefaults.AxisTitleOuterPadPt - (sideTitle?.LineHeightPt ?? 0.0)
            : inner.X - ChartDefaults.InnerInsetPt + ChartDefaults.AxisTitleOuterPadPt;
        left = Math.Max(0.0, left);
        bottom = Math.Max(0.0, bottom);
        var automatic = new IrRect(
            inner.X + left,
            inner.Y + top,
            Math.Max(0.0, inner.W - left - right),
            Math.Max(0.0, inner.H - bottom - top));

        // An outer rectangle reaches from the labels' own outer edges, and the topmost label of an
        // upright axis stands half its height above the plot (FS-05 §4.5).
        double sideBand = LabelsShown(side) ? sideLabels + SideLabelGap(LabelTextOf(side)) : 0.0;
        double belowBand = beside > 0.0 && bottom > 0.0
            ? beside + ChartDefaults.InnerInsetPt - ChartDefaults.BottomLabelPadPt
            : 0.0;
        double riseBand = LabelsShown(side) && !transposed ? LabelTextOf(side).LineHeightPt / 2.0 : 0.0;
        return ManualPlotRect(automatic, (sideBand, riseBand, right, belowBand));
    }

    /// <summary>Whether an axis draws labels: it is there, not deleted, and its <c>c:tickLblPos</c> is not <c>none</c>.</summary>
    private static bool LabelsShown(ChartAxis? axis) =>
        axis is { Deleted: false } && axis.TickLabelPosition != TickLabelPosition.None;

    /// <summary>§5's gap between a vertical axis and its labels.</summary>
    private static double SideLabelGap(AxisText text) => text.SizePt - ChartDefaults.SideLabelGapTrimPt;

    /// <summary>§5's gap between a horizontal axis and its labels' line box.</summary>
    private static double BelowLabelGap(AxisText text) => ChartDefaults.BelowLabelGapFactor * text.SizePt;

    /// <summary>
    /// §4.5: the plot rectangle a <c>c:manualLayout</c> states, or <paramref name="automatic"/> when the
    /// file states none, or states one this section gives no rectangle.
    /// </summary>
    /// <param name="automatic">§4 steps 1–5's rectangle.</param>
    /// <param name="bands">
    /// What the axis labels take outside the plot — left, top, right, bottom — which an <c>outer</c>
    /// rectangle includes and an <c>inner</c> one does not.
    /// </param>
    private IrRect ManualPlotRect(IrRect automatic, (double Left, double Top, double Right, double Bottom) bands)
    {
        if (_chart.PlotArea.Layout is not { } layout)
        {
            return automatic;
        }

        if (layout is not { X: { } x, Y: { } y, W: { } w, H: { } h }
            || !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(w) || !double.IsFinite(h)
            || w <= 0.0 || h <= 0.0
            || layout.XMode == LayoutMode.Factor || layout.YMode == LayoutMode.Factor
            || layout.WMode == LayoutMode.Edge || layout.HMode == LayoutMode.Edge)
        {
            Warn(ChartWarnings.ManualLayoutIgnored, []);
            Record(ChartConstruct.ManualLayout, FeatureStatus.Approximated, ManualLayoutDetail);
            return automatic;
        }

        Record(ChartConstruct.ManualLayout, FeatureStatus.Rendered);
        var stated = new IrRect(_frame.X + (x * _frame.W), _frame.Y + (y * _frame.H), w * _frame.W, h * _frame.H);
        return layout.Target == LayoutTarget.Inner
            ? stated
            : new IrRect(
                stated.X + bands.Left,
                stated.Y + bands.Top,
                Math.Max(0.0, stated.W - bands.Left - bands.Right),
                Math.Max(0.0, stated.H - bands.Top - bands.Bottom));
    }

    /// <summary>
    /// One axis title's text and look, or <see langword="null"/> when the axis has none — or is
    /// deleted, which §4 step 4 drops the reserve of.
    /// </summary>
    /// <remarks>
    /// §7's order for a title: its runs' own properties, the title's <c>c:txPr</c>, the chart's, and
    /// then 10 pt bold in the theme's minor face. A title of several differently styled runs is drawn
    /// in its first run's look throughout, and said.
    /// </remarks>
    private AxisTitle? AxisTitleOf(ChartAxis? axis)
    {
        if (axis is not { Deleted: false, Title: { } stated })
        {
            return null;
        }

        IReadOnlyList<ChartTextRun> runs = stated.Runs is { Count: > 0 } own
            ? own
            : [new ChartTextRun(ChartDefaults.UntitledAxis, null) { HasParagraphDefaults = true }];

        string text = string.Concat(runs.Select(static run => run.Text)).Replace('\n', ' ');
        if (text.Length == 0)
        {
            return null;
        }

        TextSegment look = TitleRunLook(
            runs[0],
            OverChart(stated.TxPr),
            ChartDefaults.TextSizePt);
        if (runs.Skip(1).Any(run => run.Props != runs[0].Props && run.Text.Trim().Length > 0))
        {
            Record(ChartConstruct.Title, FeatureStatus.Approximated, AxisTitleRunsDetail);
        }

        return new AxisTitle(text, look.Font, look.SizePt, look.Color, _text.LineHeight(look.Font, look.SizePt));
    }

    /// <summary>The detail an axis title of several looks carries.</summary>
    private const string AxisTitleRunsDetail =
        "An axis title's runs state different text properties; the whole title is drawn in the first "
        + "run's (FS-05 §7).";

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
            PaintValueGridlines(plotRect, slots.Transposed, scale, axes.Value.MajorGridlineLine);
        }

        if (axes.Category is { MajorGridlines: true, MajorGridlineLine: not { NoLine: true } } && slots.Count > 0)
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

            for (int index = 0; index < slots.Boundaries; index += step)
            {
                _ops.Add(Across(plotRect, !slots.Transposed, slots.Boundary(index), axes.Category.MajorGridlineLine));
            }
        }
    }

    /// <summary>One value axis's major gridlines: a line across the plot at each of its ticks.</summary>
    /// <remarks>
    /// Bounded by the scale's own ticks, which is the same count §5's labels and marks run to:
    /// <see cref="BuildScale(ChartAxis?, int, IEnumerable{double}, bool)"/> returns no scale whose span is not
    /// finite and none whose ticks the frame cannot draw apart. A second bound here — the frame's
    /// capacity, say — would draw lines at values past axisMax rather than fewer lines.
    /// </remarks>
    private void PaintValueGridlines(IrRect plotRect, bool horizontalAxis, ValueScale scale, LineStyle? line)
    {
        if (line is { NoLine: true })
        {
            return;
        }

        for (int index = 0; index < scale.TickCount; index++)
        {
            _ops.Add(Across(plotRect, horizontalAxis, ValuePosition(plotRect, horizontalAxis, scale, scale.Tick(index)), line));
        }
    }

    /// <summary>One gridline across the plot, at <paramref name="at"/> along the axis it belongs to.</summary>
    private IrLineOp Across(IrRect plotRect, bool vertical, double at, LineStyle? line) => vertical
        ? new IrLineOp(
            at,
            plotRect.Y,
            at,
            plotRect.Y + plotRect.H,
            (line?.Color ?? LineColor).Value,
            Width(line?.WidthPt, LineWidthPt))
        : new IrLineOp(
            plotRect.X,
            at,
            plotRect.X + plotRect.W,
            at,
            (line?.Color ?? LineColor).Value,
            Width(line?.WidthPt, LineWidthPt));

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
    private void PaintBars(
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
                if (one.InvertNegative && value < 0.0)
                {
                    // Excel's hollow negative bar: white, edged thinly in black.
                    body.Add(new IrFillRectOp(bar, Rgba.White.Value));
                    body.Add(new IrStrokePathOp(Rectangle(bar), Rgba.Black.Value, LineWidthPt));
                    continue;
                }

                PointLook? own = one.PointLooks?.GetValueOrDefault(i);
                Rgba color = own?.Color ?? (one.VaryColors ? SeriesPalette.Color(i, _context.Theme) : one.Color);
                if (!(own?.NoFill ?? one.NoFill))
                {
                    body.Add(new IrFillRectOp(bar, color.Value));
                }

                // §3.1 step 4: "No outline by default; c:spPr/a:ln honoured when explicit." A
                // width outside a:ln's type — negative, which the IR validator refuses — is read as
                // absent, the same guard §3.2's stroke takes.
                if ((own?.Line ?? one.Outline) is { NoLine: false } outline)
                {
                    body.Add(new IrStrokePathOp(
                        Rectangle(bar),
                        (outline.Color ?? color).Value,
                        Width(outline.WidthPt, SeriesLineWidthPt)));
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

    /// <summary>
    /// Whether the value axis stands at the far end of the categories — right of the plot, or over it on
    /// a <c>barDir="bar"</c> chart: a category axis that runs backwards carries it there, and
    /// <c>c:crosses val="max"</c> does, and both together bring it back.
    /// </summary>
    private static bool ValueAxisFar(ChartAxes axes) =>
        (axes.Category?.Scaling.MaxMin == true) != (axes.Value?.Crosses == AxisCrossing.Maximum);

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

        if (axes.Value is { Deleted: false } valueAxis)
        {
            // A column chart's value axis runs up the left edge and a bar chart's along the bottom — or up
            // the right and along the top, when it crosses the categories at their other end.
            bool far = ValueAxisFar(axes);
            double lineAt = (slots.Transposed, far) switch
            {
                (true, false) => plotRect.Y + plotRect.H,
                (true, true) => plotRect.Y,
                (false, false) => plotRect.X,
                (false, true) => plotRect.X + plotRect.W,
            };
            PaintValueAxis(plotRect, slots.Transposed, valueAxis, scale, valueLabels, lineAt, far);
            PaintAxisTitle(plotRect, _valueTitle, horizontal: slots.Transposed);
        }

        if (axes.Category is { Deleted: false } categoryAxis)
        {
            PaintCategoryAxis(plotRect, slots, categoryAxis, scale, categories, LabelTextOf(categoryAxis));
            PaintAxisTitle(plotRect, _categoryTitle, horizontal: !slots.Transposed);
        }
    }

    /// <summary>
    /// §7: an element's own <c>c:txPr</c> over the chart's, attribute by attribute — an axis that states a
    /// size alone keeps the chart's face and colour (measured, FS-05 §7).
    /// </summary>
    private TextProps? OverChart(TextProps? own)
    {
        if (own is null || _chart.TxPr is not { } chart)
        {
            return own ?? _chart.TxPr;
        }

        return own with
        {
            Family = own.Family ?? chart.Family,
            SizePt = own.SizePt ?? chart.SizePt,
            Bold = own.Bold ?? chart.Bold,
            Italic = own.Italic ?? chart.Italic,
            Color = own.Color ?? chart.Color,
        };
    }

    /// <summary>
    /// The text one axis's labels are drawn in: its own <c>c:txPr</c>, the chart's, and §7's defaults.
    /// </summary>
    private AxisText LabelTextOf(ChartAxis? axis)
    {
        TextProps? props = OverChart(axis?.TxPr);
        FontKey font = _text.Key(props);
        double sizePt = ChartText.Size(props, ChartDefaults.TextSizePt);
        return new AxisText(font, sizePt, _text.Color(props), props?.RotationDeg, _text.LineHeight(font, sizePt));
    }

    /// <summary>
    /// The turn a horizontal axis's labels are drawn at, in degrees clockwise: what their
    /// <c>a:bodyPr/@rot</c> states between −90 and 90, and level for anything else.
    /// </summary>
    /// <remarks>
    /// A value outside a quarter turn is "let the chart decide": Excel writes <c>-60000000</c> (−1000°) on
    /// every axis of a styled chart and draws it exactly as an axis that states nothing (measured, FS-05
    /// §10).
    /// </remarks>
    private static double LabelTurn(AxisText text) =>
        text.RotationDeg is { } rotation && Math.Abs(rotation) <= 90.0 ? rotation : 0.0;

    /// <summary>How the category labels under the plot are drawn — decided with their band, drawn with their axis.</summary>
    private LabelFit _categoryFit = new(1, 0.0, 0.0, 1);

    /// <summary>
    /// §5's answer to category labels that do not fit their slots, as Excel gives it.
    /// </summary>
    /// <param name="axis">The category axis.</param>
    /// <param name="text">Its labels' look.</param>
    /// <param name="categories">The labels.</param>
    /// <param name="slot">The room one category has along the axis.</param>
    /// <returns>Which labels are drawn, at what turn and over how many lines.</returns>
    /// <remarks>
    /// Measured over ten charts of 5 to 60 labels (FS-05 §5). Level while every label fits its slot, then
    /// level over several lines while every word does. Past that the labels turn: with every label, then
    /// every second, then every third, at 45° as soon as the room between two of them takes a line set
    /// slantwise, or upright as soon as it takes one set on end. An explicit <c>c:tickLblSkip</c>, or a
    /// stated turn, is the file's and is kept.
    /// </remarks>
    private LabelFit FitLabels(ChartAxis axis, AxisText text, CategoryLabels categories, double slot)
    {
        double line = text.LineHeightPt;
        double widest = categories.Widest(label => _text.Measure(label, text.Font, text.SizePt));
        bool stated = text.RotationDeg is { } rotation && Math.Abs(rotation) <= 90.0;
        double turn = LabelTurn(text);
        if (stated || axis.TickLabelSkip is not null || slot <= 0.0)
        {
            double needed = turn == 0.0
                ? widest + ChartDefaults.CategoryLabelPadPt
                : Math.Min(widest + ChartDefaults.CategoryLabelPadPt, line / Math.Abs(ChartMath.Sin(turn)));
            int computed = slot > 0.0 ? (int)Math.Min(int.MaxValue, Math.Ceiling(needed / slot)) : 1;
            return new LabelFit(Math.Max(1, axis.TickLabelSkip ?? computed), turn, TurnedHeight(line, turn, widest), 1);
        }

        if (widest <= slot + LabelSlack)
        {
            return new LabelFit(1, 0.0, line, 1);
        }

        double widestWord = categories.Widest(label =>
            label.Split(' ').Select(word => _text.Measure(word, text.Font, text.SizePt)).Max());
        if (widestWord <= slot + LabelSlack)
        {
            int lines = (int)categories.Widest(label => _text.Wrap(label, text.Font, text.SizePt, slot + LabelSlack).Count);
            if (lines <= ChartDefaults.MaxLabelLines)
            {
                return new LabelFit(1, 0.0, line * lines, lines);
            }
        }

        double slanted = line * ChartDefaults.SlantedLineFactor;
        for (int skip = 1; skip < int.MaxValue; skip++)
        {
            if (slot * skip >= slanted)
            {
                return new LabelFit(skip, -45.0, TurnedHeight(line, -45.0, widest), 1);
            }

            if (slot * skip >= line)
            {
                return new LabelFit(skip, -90.0, TurnedHeight(line, -90.0, widest), 1);
            }

            // Past the first few the answer is a division: the smallest skip that makes room for a line.
            skip = Math.Max(skip, (int)Math.Min(int.MaxValue - 2.0, Math.Floor(line / slot)) - 1);
        }

        return new LabelFit(1, 0.0, line, 1);
    }

    /// <summary>How much wider than its slot a level label may be before it counts as not fitting, in points.</summary>
    private const double LabelSlack = 0.05;

    /// <summary>The height a line of that length takes at a turn.</summary>
    private static double TurnedHeight(double lineHeight, double turn, double width) => turn == 0.0
        ? lineHeight
        : (width * Math.Abs(ChartMath.Sin(turn))) + (lineHeight * ChartMath.Cos(turn));

    /// <summary>
    /// A vertical axis's label whose text states a turn: it is drawn level, and W4010 says so.
    /// </summary>
    private void ReportRotatedLabels(AxisText text, ChartConstruct construct)
    {
        if (LabelTurn(text) != 0.0)
        {
            Warn(ChartWarnings.RotatedTextApproximated, []);
            Record(construct, FeatureStatus.Approximated, RotatedTextDetail);
        }
    }

    /// <summary>
    /// One label under (or over) a horizontal axis at its turn, its near end on the tick and its box
    /// clear of the axis by §5's gap.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <param name="text">Its look.</param>
    /// <param name="advance">Its width.</param>
    /// <param name="centre">Where along the axis it belongs.</param>
    /// <param name="edge">The axis, or the plot's edge, it stands beside.</param>
    /// <param name="above">Whether it stands over the axis rather than under it.</param>
    /// <param name="turn">The turn it is drawn at, in degrees clockwise.</param>
    /// <param name="construct">The axis's row, which owes the entry when the face has no outlines to turn.</param>
    private void DrawBesideLabel(
        string label,
        AxisText text,
        double advance,
        double centre,
        double edge,
        bool above,
        double turn,
        ChartConstruct construct)
    {
        if (turn != 0.0)
        {
            // A label turned to read upwards ends at its tick and one turned to read downwards starts
            // there; over the axis it is the other end that is near.
            double middle = (text.LineHeightPt / 2.0) - _text.Rise(text.Font, text.SizePt);
            double half = text.LineHeightPt * ChartMath.Cos(turn) / 2.0;
            double near = turn < 0.0 != above ? advance : 0.0;
            double y = above ? edge - BelowLabelGap(text) - half : edge + BelowLabelGap(text) + half;
            if (_text.DrawTurned(label, text.Font, text.SizePt, text.Color, turn, (near, middle), (centre, y)) is { } ops)
            {
                _ops.AddRange(ops);
                ReportTurnedText();
                return;
            }

            Warn(ChartWarnings.RotatedTextApproximated, []);
            Record(construct, FeatureStatus.Approximated, RotatedTextDetail);
        }

        double top = above ? edge - BelowLabelGap(text) - text.LineHeightPt : edge + BelowLabelGap(text);
        _ops.AddRange(_text.Draw(
            label,
            text.Font,
            text.SizePt,
            text.Color,
            centre - (advance / 2.0),
            _text.BaselineFromTop(text.Font, text.SizePt, top)));
    }

    private bool _turnedTextReported;

    /// <summary>W4022, once per chart: the turned text is on the page and is not text any more.</summary>
    private void ReportTurnedText()
    {
        if (!_turnedTextReported)
        {
            _turnedTextReported = true;
            Warn(ChartWarnings.TurnedTextOutlined, []);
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
    /// crossed axis's own crossing for a scatter's pair (FS-05 <c>OPEN-39</c>(i)). The labels stand beside
    /// the line, or at the plot's edge when the axis states <c>c:tickLblPos val="low"</c>.
    /// </param>
    /// <param name="far">Whether the labels stand on the far side of the line — right of it, or over it.</param>
    private void PaintValueAxis(
        IrRect plotRect,
        bool horizontal,
        ChartAxis axis,
        ValueScale scale,
        IReadOnlyList<string> labels,
        double lineAt,
        bool far)
    {
        AxisText text = LabelTextOf(axis);
        FontKey font = text.Font;
        double sizePt = text.SizePt;
        Rgba color = text.Color;
        if (!horizontal && LabelsShown(axis))
        {
            ReportRotatedLabels(text, ChartConstruct.AxisValue);
        }

        uint line = (axis.Line?.Color ?? LineColor).Value;
        double width = Width(axis.Line?.WidthPt, LineWidthPt);

        if (axis.Line is not { NoLine: true })
        {
            _ops.Add(horizontal
                ? new IrLineOp(plotRect.X, lineAt, plotRect.X + plotRect.W, lineAt, line, width)
                : new IrLineOp(lineAt, plotRect.Y, lineAt, plotRect.Y + plotRect.H, line, width));
        }

        (double outward, double inward) = TickExtents(axis.MajorTickMark);
        bool labelled = LabelsShown(axis);
        ReportLabelPosition(axis, ChartConstruct.AxisValue);
        double edge = axis.TickLabelPosition == TickLabelPosition.Low
            ? (horizontal ? plotRect.Y + plotRect.H : plotRect.X)
            : lineAt;

        for (int index = 0; index < scale.TickCount && index < labels.Count; index++)
        {
            double at = ValuePosition(plotRect, horizontal, scale, scale.Tick(index));

            if (outward > 0.0 || inward > 0.0)
            {
                _ops.Add(horizontal
                    ? new IrLineOp(at, lineAt - inward, at, lineAt + outward, line, width)
                    : new IrLineOp(lineAt - outward, at, lineAt + inward, at, line, width));
            }

            if (!labelled)
            {
                continue;
            }

            string label = labels[index];
            double advance = _text.Measure(label, font, sizePt);

            if (horizontal)
            {
                // §5: "or below for horizontal value axis", centred on the tick it names — FS-05 OPEN-32.
                DrawBesideLabel(label, text, advance, at, edge, far, LabelTurn(text), ChartConstruct.AxisValue);
            }
            else
            {
                // §5: right-aligned, clear of the axis by the labels' own size.
                _ops.AddRange(_text.Draw(
                    label,
                    font,
                    sizePt,
                    color,
                    far ? edge + SideLabelGap(text) : edge - SideLabelGap(text) - advance,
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
        AxisText text)
    {
        FontKey font = text.Font;
        double sizePt = text.SizePt;
        Rgba color = text.Color;
        bool transposed = slots.Transposed;
        uint line = (axis.Line?.Color ?? LineColor).Value;
        double width = Width(axis.Line?.WidthPt, LineWidthPt);

        // §5: "line along the plot edge at the value-axis zero crossing (crosses autoZero; if 0
        // outside [axisMin,axisMax], the edge nearest zero)". Clamping zero onto the scale is that
        // sentence: inside the range it is the crossing, outside it is the nearer edge.
        double lineAt = ValuePosition(plotRect, transposed, scale, CrossingValue(axis, scale));

        if (axis.Line is not { NoLine: true })
        {
            _ops.Add(transposed
                ? new IrLineOp(lineAt, plotRect.Y, lineAt, plotRect.Y + plotRect.H, line, width)
                : new IrLineOp(plotRect.X, lineAt, plotRect.X + plotRect.W, lineAt, line, width));
        }

        if (categories.Count == 0)
        {
            return;
        }

        if (transposed && LabelsShown(axis))
        {
            ReportRotatedLabels(text, ChartConstruct.AxisCategory);
        }

        ReportLabelPosition(axis, ChartConstruct.AxisCategory);
        (double outward, double inward) = TickExtents(axis.MajorTickMark);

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

        LabelFit fit = transposed
            ? new LabelFit(SideLabelSkip(axis, slots.Width, text), 0.0, text.LineHeightPt, 1)
            : _categoryFit;
        int labelSkip = Math.Max(floorSkip, fit.Skip);
        int markSkip = Math.Max(floorSkip, Math.Max(1, axis.TickMarkSkip ?? 1));

        if (outward > 0.0 || inward > 0.0)
        {
            // §5: "tick marks at slot boundaries (crossBetween=between)", which is n + 1 of them.
            for (int index = 0; index < slots.Boundaries; index += markSkip)
            {
                double at = slots.Boundary(index);
                _ops.Add(transposed
                    ? new IrLineOp(lineAt - outward, at, lineAt + inward, at, line, width)
                    : new IrLineOp(at, lineAt - inward, at, lineAt + outward, line, width));
            }
        }

        if (!LabelsShown(axis))
        {
            return;
        }

        // §5's nextTo: the labels sit beside the axis line wherever it crosses — inside the plot when the
        // line is — under it or left of it, and on the other side of it when the value axis runs
        // backwards. `low` keeps them at the plot's edge.
        bool low = axis.TickLabelPosition == TickLabelPosition.Low;
        double edge = low ? (transposed ? plotRect.X : plotRect.Y + plotRect.H) : lineAt;
        bool far = scale.MaxMin && !low;
        for (int index = 0; index < categories.Count; index += labelSkip)
        {
            string label = categories[index];
            double advance = _text.Measure(label, font, sizePt);
            double centre = slots.Centre(index);
            if (!transposed)
            {
                IReadOnlyList<string> lines = fit.Lines > 1
                    ? _text.Wrap(label, font, sizePt, slots.Width + LabelSlack)
                    : [label];
                for (int at = 0; at < lines.Count; at++)
                {
                    // Lines run downwards from the axis; over the axis the last of them is the near one.
                    double shift = (far ? at - lines.Count + 1 : at) * text.LineHeightPt;
                    double lineWidth = lines.Count == 1 ? advance : _text.Measure(lines[at], font, sizePt);
                    DrawBesideLabel(lines[at], text, lineWidth, centre, edge + shift, far, fit.TurnDeg, ChartConstruct.AxisCategory);
                }

                continue;
            }

            _ops.AddRange(_text.Draw(
                label,
                font,
                sizePt,
                color,
                far ? edge + SideLabelGap(text) : edge - SideLabelGap(text) - advance,
                _text.CentredBaseline(font, sizePt, centre)));
        }
    }

    /// <summary>
    /// Which labels an axis running up the plot draws: every one while its slot takes a line, and every
    /// n-th past that — or the file's own <c>c:tickLblSkip</c>.
    /// </summary>
    private static int SideLabelSkip(ChartAxis axis, double slot, AxisText text) =>
        Math.Max(1, axis.TickLabelSkip ?? (slot > 0.0 ? (int)Math.Min(int.MaxValue, Math.Ceiling(text.LineHeightPt / slot)) : 1));

    /// <summary>
    /// The entry a <c>c:tickLblPos</c> of <c>high</c> owes: the labels are drawn beside their axis,
    /// where <c>nextTo</c> puts them, and not at the far side of the plot.
    /// </summary>
    private void ReportLabelPosition(ChartAxis axis, ChartConstruct construct)
    {
        if (axis.TickLabelPosition == TickLabelPosition.High)
        {
            Record(construct, FeatureStatus.Approximated, LabelPositionDetail);
        }
    }

    /// <summary>The detail <see cref="ReportLabelPosition"/>'s entry carries.</summary>
    private const string LabelPositionDetail =
        "This axis states c:tickLblPos val=\"high\", which puts its labels on the far side of the plot; "
        + "they are drawn beside the axis instead (FS-05 §5).";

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

    /// <summary>§4 step 4's axis title: level below a horizontal axis, turned to read upwards beside a vertical one.</summary>
    /// <param name="plotRect">§4 step 5's <c>rect_plot</c>, which the title is centred on.</param>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    /// <param name="horizontal">Whether its axis runs along the plot's bottom.</param>
    private void PaintAxisTitle(IrRect plotRect, AxisTitle? title, bool horizontal)
    {
        if (title is not { } stated)
        {
            return;
        }

        if (horizontal)
        {
            double advance = _text.Measure(stated.Text, stated.Font, stated.SizePt);
            double top = _frame.Y + _frame.H - _legendBelowPt - ChartDefaults.AxisTitleOuterPadPt - stated.LineHeightPt;
            _ops.AddRange(_text.Draw(
                stated.Text,
                stated.Font,
                stated.SizePt,
                stated.Color,
                plotRect.X + ((plotRect.W - advance) / 2.0),
                _text.BaselineFromTop(stated.Font, stated.SizePt, top)));
            return;
        }

        // A vertical axis's title reads upwards: turned a quarter anticlockwise about its own middle.
        double rise = _text.Rise(stated.Font, stated.SizePt);
        double length = _text.Measure(stated.Text, stated.Font, stated.SizePt);
        IReadOnlyList<IrOp>? turned = _text.DrawTurned(
            stated.Text,
            stated.Font,
            stated.SizePt,
            stated.Color,
            -90.0,
            (length / 2.0, 0.0),
            (_titleBoxPt + rise, plotRect.Y + (plotRect.H / 2.0)));
        if (turned is not null)
        {
            _ops.AddRange(turned);
            ReportTurnedText();
            return;
        }

        // A face with no outlines to turn: §10's upright glyph stack, which is a deviation and says so.
        Warn(ChartWarnings.RotatedTextApproximated, []);
        Record(ChartConstruct.Title, FeatureStatus.Approximated, RotatedTextDetail);

        (IReadOnlyList<IrOp> ops, _) = _text.DrawVertical(
            stated.Text,
            stated.Font,
            stated.SizePt,
            stated.Color,
            _titleBoxPt + (stated.LineHeightPt / 2.0),
            plotRect.Y + ((plotRect.H - StackHeight(stated.Text, stated.SizePt)) / 2.0));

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
/// <param name="LineHeightPt">The line height of its font at that size.</param>
internal sealed record LegendPlan(
    IrRect Remaining,
    IReadOnlyList<LegendEntry> Entries,
    IReadOnlyList<PlacedEntry> Placed,
    FontKey Font,
    double SizePt,
    Rgba Color,
    double LineHeightPt);

/// <summary>One axis title's text and the look §7 gives it.</summary>
/// <param name="Text">The title's text.</param>
/// <param name="Font">The font.</param>
/// <param name="SizePt">Its size, in points.</param>
/// <param name="Color">Its colour.</param>
/// <param name="LineHeightPt">The font's line height at that size.</param>
internal readonly record struct AxisTitle(string Text, FontKey Font, double SizePt, Rgba Color, double LineHeightPt);

/// <summary>How a horizontal category axis's labels are drawn when they do not all fit level.</summary>
/// <param name="Skip">Every how many-th label is drawn.</param>
/// <param name="TurnDeg">Their turn, in degrees clockwise; 0 for level.</param>
/// <param name="HeightPt">The height the tallest takes under the axis.</param>
/// <param name="Lines">The most lines one wraps to.</param>
internal readonly record struct LabelFit(int Skip, double TurnDeg, double HeightPt, int Lines);

/// <summary>The text one axis draws its labels in.</summary>
/// <param name="Font">The face.</param>
/// <param name="SizePt">The size, in points.</param>
/// <param name="Color">The colour.</param>
/// <param name="RotationDeg">The <c>a:bodyPr/@rot</c> the properties state, in degrees, or <see langword="null"/>.</param>
/// <param name="LineHeightPt">The font's line height at that size.</param>
internal readonly record struct AxisText(FontKey Font, double SizePt, Rgba Color, double? RotationDeg, double LineHeightPt);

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
