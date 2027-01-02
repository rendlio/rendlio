using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// §4 step 3 and §9 for one chart: which entries the legend has and in which order, the room it takes, and
/// where every entry is drawn.
/// </summary>
/// <remarks>
/// <b>Positions are decided here and not at paint time.</b> Every arm of §9 has an overflow rule that
/// decides how many entries are drawn (W4012), and a painter that worked the packing out again would be a
/// second implementation of it — which is how a reserve and the box inside it come to disagree.
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The entries of the plots of a chart on categories, in the order §9 lists them.</summary>
    /// <remarks>
    /// Excel runs a legend the way the eye meets the series on the plot (measured, FS-05 §9): a plot of
    /// horizontal bars, whose first series is the lowest of each group, is listed from the last — unless its
    /// categories run backwards, which puts the first on top — and so is a stack that grows upwards, beside a
    /// legend that is itself a column. Everything else is listed as it is written — but a chart with two pairs of
    /// axes by family, areas, bars, lines and scatters, and within one by pair (measured). A chart of one series
    /// whose points are not all of one look is listed point by point.
    /// </remarks>
    private List<LegendItem> SeriesItems(List<AxisGroup> groups, CategoryLabels categories, IrRect inner)
    {
        bool row = LegendPositionOf(_chart.Legend) is LegendPosition.Top or LegendPosition.Bottom;
        IEnumerable<(AxisGroup Group, PlotSeries Plot)> listed = groups.SelectMany(static group => group.Series.Select(plot => (group, plot)));
        if (groups.Count > 1)
        {
            listed = listed.OrderBy(static one => FamilyRank(one.Plot.Plot.Family));
        }

        var items = new List<LegendItem>();
        foreach ((AxisGroup group, PlotSeries plot) in listed)
        {
            bool backwards = group.Axes.Category?.Scaling.MaxMin == true;
            List<LegendItem> own = [];
            foreach (PlottedSeries one in plot.Series)
            {
                if (one.Varied is { } varied)
                {
                    // Points are listed from the first, whichever way the bars run.
                    items.AddRange(PointItems(categories.Count, slot => categories[slot], inner, varied));
                    if (_chart.Legend is not null)
                    {
                        ReportLevels(categories, ChartConstruct.Legend);
                    }

                    continue;
                }

                own.Add(new LegendItem(one.Name, one.NoFill ? null : one.Color, one.Line) { Outline = one.Outline, RichFill = one.RichFill });
            }

            if (group.Plots.Transposed ? !plot.Plot.Stacked && !backwards : plot.Plot.Stacked && !row)
            {
                own.Reverse();
            }

            items.AddRange(own);
        }

        return items;
    }

    /// <summary>
    /// One entry per point — a pie's, or those of a single series whose colours vary — as many as a legend
    /// could place in <paramref name="inner"/>, and one more.
    /// </summary>
    /// <param name="count">How many points there are.</param>
    /// <param name="name">What one of them is called.</param>
    /// <param name="inner">The room the legend is planned in.</param>
    /// <param name="look">What one point is drawn with.</param>
    /// <remarks>
    /// <b>Bounded by the frame, not by <c>n</c></b> — OPEN-38(j). A category count is <c>c:ptCount</c>,
    /// which the file declares and nothing pays for, and §9 lays out every entry it is handed. One more than
    /// can be placed is enough for the overflow rule to see that entries were left out and raise W4012 with
    /// the count it drew.
    /// </remarks>
    private List<LegendItem> PointItems(int count, Func<int, string> name, IrRect inner, Func<int, LegendItem> look)
    {
        var items = new List<LegendItem>();
        if (_chart.Legend is not { } legend)
        {
            return items;
        }

        double capacity = LegendCapacity(inner) + legend.DeletedEntries.Count;
        for (int slot = 0; slot < count && items.Count < capacity; slot++)
        {
            items.Add(look(slot) with { Name = name(slot) });
        }

        return items;
    }

    /// <summary>
    /// One more than the most entries §9's arms can place in <paramref name="inner"/>.
    /// </summary>
    /// <remarks>
    /// Every entry is at least one sample plus its gap wide and half a row pitch tall — the tightest a
    /// legend of its own stated size sets them — so the inner rect's width over the first and its height
    /// over the second, each plus one, bound what any arm draws.
    /// </remarks>
    private double LegendCapacity(IrRect inner)
    {
        TextProps? props = OverChart(_chart.Legend?.TxPr);
        double sizePt = ChartText.Size(props, ChartDefaults.TextSizePt);
        double lineHeight = (_text.LineHeight(_text.Key(props), sizePt) + ChartDefaults.LegendEntryGapPt) / 2.0;
        double sample = SampleOf([], sizePt).LeadPt;

        double across = Math.Floor(Math.Max(0.0, inner.W) / sample) + 1.0;
        double down = Math.Floor(Math.Max(0.0, inner.H) / lineHeight) + 1.0;
        return (across * down) + 1.0;
    }

    /// <summary>
    /// §4 step 3's position. An absent one is <c>r</c>, and an out-of-vocabulary token reads the same way:
    /// the model carries <see cref="LegendPosition.Unknown"/> for one (FS-05 Open 16(b)).
    /// </summary>
    private static LegendPosition LegendPositionOf(ChartLegend? legend) => legend?.Position switch
    {
        LegendPosition.Left => LegendPosition.Left,
        LegendPosition.Top => LegendPosition.Top,
        LegendPosition.Bottom => LegendPosition.Bottom,
        LegendPosition.TopRight => LegendPosition.TopRight,
        _ => LegendPosition.Right,
    };

    /// <summary>
    /// §4 step 3 and §9: the legend's entries, the reserve they take out of the inner rect, and
    /// where each one is drawn.
    /// </summary>
    /// <remarks>
    /// <b>An over-wide entry wraps; it is not shortened.</b> §9 says so twice — "an entry too wide
    /// for the reserve wraps onto further lines rather than being truncated", and the measurement
    /// beside it, where a 39-character name doubled the row pitch and no ellipsis was drawn. So an
    /// entry is a list of lines rather than a string, its height is its own, and both arms below
    /// pack by that height rather than by a count of entries.
    /// </remarks>
    /// <param name="inner">What the title left.</param>
    /// <param name="all">Every entry, in the order the legend shows them — which is how <c>c:legendEntry/c:idx</c> counts them.</param>
    private LegendPlan? PlanLegend(IrRect inner, List<LegendItem> all)
    {
        if (_chart.Legend is not { } legend || inner.W <= 0.0 || inner.H <= 0.0)
        {
            return null;
        }

        HashSet<NumberKey> deleted = [.. legend.DeletedEntries];
        List<LegendItem> items = [.. all.Where((_, index) => !deleted.Contains(index))];
        if (items.Count == 0)
        {
            return null;
        }

        Record(ChartConstruct.Legend, FeatureStatus.Rendered);

        TextProps? props = OverChart(legend.TxPr);
        FontKey font = _text.Key(props);
        double sizePt = ChartText.Size(props, ChartDefaults.TextSizePt);
        LegendPosition position = LegendPositionOf(legend);
        bool rows = position is LegendPosition.Top or LegendPosition.Bottom;
        var look = new LegendLook(font, sizePt, _text.Color(props), _text.LineHeight(font, sizePt), SampleOf(items, sizePt));
        ReportDecorated(props, ChartConstruct.Legend);

        // A side legend's text wraps at a fraction of the chart's width; a row's at what a row may take.
        List<LegendEntry> entries = Entries(items, look, rows
            ? (ChartDefaults.LegendRowCap * _frame.W) - ChartDefaults.LegendCellPadPt - look.Sample.LeadPt
            : ChartDefaults.LegendTextCap * _frame.W);
        LegendPlan plan = rows
            ? RowLegend(inner, legend, entries, position, look)
            : ColumnLegend(inner, legend, entries, position, look);
        if (OwnSize(legend.Layout) is { } size)
        {
            // The room the plot keeps free is still the one above: only what is drawn wraps at the legend's
            // own width.
            entries = Entries(items, look, size.W - look.Sample.LeadPt - ChartDefaults.OwnLegendTextPadPt);
        }

        plan = OwnPlace(plan with { Entries = entries }, legend, OwnLegendHead(rows));
        PlaceSeriesButtons(plan.Box, rows);
        if (plan.Placed.Count < entries.Count)
        {
            Warn(ChartWarnings.LegendEntriesClipped, [plan.Placed.Count]);
            Record(ChartConstruct.Legend, FeatureStatus.Approximated, LegendClippedDetail);
        }
        else if (entries.Any(static entry => entry.Lines.Count > 1))
        {
            Record(ChartConstruct.Legend, FeatureStatus.Approximated, LegendWrappedDetail);
        }

        return plan;
    }

    /// <summary>The entries with their text wrapped to a width, and measured.</summary>
    private List<LegendEntry> Entries(List<LegendItem> items, LegendLook look, double textWidth)
    {
        var entries = new List<LegendEntry>(items.Count);
        foreach (LegendItem one in items)
        {
            IReadOnlyList<string> lines = _text.Wrap(one.Name, look.Font, look.SizePt, Math.Max(0.0, textWidth));
            double widest = lines.Select(line => _text.Measure(line, look.Font, look.SizePt)).DefaultIfEmpty(0.0).Max();

            // An entry with no text at all still occupies its line: §9 gives one entry per series and the
            // sample is drawn whether the series is named or not.
            entries.Add(new LegendEntry(
                lines,
                one,
                look.Sample.LeadPt + widest,
                (Math.Max(1, lines.Count) * look.LineHeightPt) + ChartDefaults.LegendEntryGapPt));
        }

        return entries;
    }

    /// <summary>§9's <c>r</c>/<c>l</c>/<c>tr</c> arm: one column, and the entries it has no height for dropped.</summary>
    /// <remarks>
    /// Excel's own column, read off twelve legends (FS-05 §4.9): the widest text ends a fixed distance from
    /// the chart area's right edge — or the samples start at the plot's inset, at <c>l</c> — and the
    /// column is centred between the title's bottom and the chart area's. Every entry takes the height of
    /// the tallest. There is no second column: sixteen entries in a frame with room for ten draw ten.
    /// </remarks>
    private LegendPlan ColumnLegend(
        IrRect inner,
        ChartLegend legend,
        List<LegendEntry> entries,
        LegendPosition position,
        LegendLook look)
    {
        // The buttons of a pivot chart's column fields stand on the first entry, and the column with them in the middle.
        // They are as wide as it is, and it is at least as wide as the widest of them.
        double head = _seriesButtons.Count * ChartDefaults.ButtonHeightPt;

        // A title that is laid over the plot takes nothing from it, and nothing from the legend (measured).
        double bandTop = _titleHeightPt > 0.0 && _chart.Title is not { Overlay: true }
            ? _room.Y + _titleHeightPt + ChartDefaults.TitleToLegendPt
            : _room.Y;
        double available = _room.Y + _room.H - bandTop - head;

        // An entry taller than the whole band is still drawn rather than dropped — the answer
        // FS-03 §8.5 gives a wrap unit that fits on no line. The column is as wide as its widest entry,
        // drawn or not, and once one of them had to wrap never wider than the text may be.
        double pitch = entries.Max(static entry => entry.HeightPt);
        double widest = Math.Min(
            entries.Max(static entry => entry.WidthPt),
            look.Sample.LeadPt + (entries.Any(static entry => entry.Lines.Count > 1)
                ? ChartDefaults.LegendWrappedColumn * _frame.W
                : double.PositiveInfinity));
        if (_seriesButtons.Count > 0)
        {
            widest = Math.Max(widest, _seriesButtons.Max(ButtonWidth) - ChartDefaults.LegendBoxPadPt);
        }

        int drawn = (int)Math.Clamp(
            Math.Floor(
                (available + head - (_seriesButtons.Count * ChartDefaults.ButtonFitPt) + ChartDefaults.LegendRowsSparePt)
                / (pitch + ChartDefaults.LegendFitPitchPt)),
            _seriesButtons.Count > 0 ? 0.0 : 1.0,
            entries.Count);
        double used = drawn * pitch;

        double left = position == LegendPosition.Left
            ? _room.X + ChartDefaults.InnerInsetPt - look.Sample.TrimPt
            : _room.X + _room.W - ChartDefaults.LegendTextEdgePt - widest;

        // In the corner the plot begins under the legend while three such legends have room over each other. A longer one
        // has the plot beside it, and both begin a little lower (measured on 248 charts). One with buttons goes by its own rule.
        bool over = _seriesButtons.Count > 0 || (3.0 * used) + ChartDefaults.LegendCornerSparePt <= available;
        double top = position == LegendPosition.TopRight
            ? inner.Y - ChartDefaults.LegendRowRisePt + (over ? 0.0 : ChartDefaults.LegendCornerDropPt)
            : bandTop + ((available - used) / 2.0);
        top += head;
        double corner = used;
        if (position == LegendPosition.TopRight && _seriesButtons.Count > 0)
        {
            // With its buttons a legend that is high for its chart starts lower, and the plot does not begin under it.
            bool isHigh = used + head > ChartDefaults.ButtonCornerShare * _room.H;
            top += isHigh ? ChartDefaults.ButtonEdgePt + ChartDefaults.ButtonPixelPt : ChartDefaults.ButtonPixelPt;
            corner = isHigh ? ChartDefaults.ButtonEdgePt - ChartDefaults.LegendRowPadPt : used + head + ChartDefaults.ButtonPixelPt;
        }

        var placed = new List<PlacedEntry>(drawn);
        double y = top;
        for (int index = 0; index < drawn; index++)
        {
            placed.Add(new PlacedEntry(index, left, y));
            y += pitch;
        }

        double reserve = widest + ChartDefaults.LegendColumnPadPt - look.Sample.TrimPt;
        double width = Math.Max(0.0, inner.W - reserve);
        IrRect remaining = (legend.Overlay, position) switch
        {
            (true, _) => inner,
            (_, LegendPosition.Left) => new IrRect(inner.X + reserve, inner.Y, width, inner.H),

            (_, LegendPosition.TopRight) when over => new IrRect(
                inner.X,
                inner.Y + corner,
                width,
                Math.Max(0.0, inner.H - corner - ChartDefaults.LegendRowPadPt)),
            (_, LegendPosition.TopRight) => new IrRect(
                inner.X,
                inner.Y + ChartDefaults.LegendCornerDropPt,
                width,
                Math.Max(0.0, inner.H - ChartDefaults.LegendCornerDropPt)),
            _ => new IrRect(inner.X, inner.Y, width, inner.H),
        };

        var box = new IrRect(left - ChartDefaults.LegendBoxLeftPt, top, widest + ChartDefaults.LegendBoxPadPt, used);
        return new LegendPlan(remaining, entries, placed, look, box);
    }

    /// <summary>
    /// §9's <c>t</c>/<c>b</c> arm: one row, its entries apart by a share of what is left over — or, when they
    /// need more than nine tenths of the chart, a grid of equal columns, as few rows as hold them all.
    /// </summary>
    /// <remarks>Measured on twenty-five legends of two to twenty entries (FS-05 §9).</remarks>
    private LegendPlan RowLegend(
        IrRect inner,
        ChartLegend legend,
        List<LegendEntry> entries,
        LegendPosition position,
        LegendLook look)
    {
        double most = ChartDefaults.LegendRowCap * _frame.W;
        double widest = entries.Max(static entry => entry.WidthPt);
        double all = entries.Sum(static entry => entry.WidthPt);
        bool single = all + (entries.Count * ChartDefaults.LegendCellPadPt) <= most;
        double cell = widest + ChartDefaults.LegendCellPadPt;
        int columns = single ? entries.Count : Math.Clamp((int)Math.Floor(most / cell), 1, entries.Count);
        int rows = (entries.Count + columns - 1) / columns;
        columns = (entries.Count + rows - 1) / rows;

        // A row is as tall as its tallest entry. Rows while they fit under §4 step 3's height cap, and always
        // the first one: a legend whose single row is taller than the cap is clipped by the chart area rather
        // than dropped whole, which is what leaves W4012 counting entries that were drawn. Of a pivot chart the cap is
        // measured before its rows of buttons are taken off, and the buttons over the legend itself are under it too.
        double pad = single ? ChartDefaults.LegendRowPadPt : ChartDefaults.LegendRowsPadPt;
        double head = _seriesButtons.Count == 0 ? 0.0
            : ChartDefaults.ButtonHeightPt + (position == LegendPosition.Top ? ChartDefaults.ButtonPixelPt : 0.0);
        double cap = (ChartDefaults.LegendReserveCap * (inner.H + _frame.H - _room.H)) - pad - head;
        var heights = new List<double>(rows);
        for (int row = 0; row < rows; row++)
        {
            double height = entries.Skip(row * columns).Take(columns).Max(static entry => entry.HeightPt);
            if (row > 0 && heights.Sum() + height > cap)
            {
                break;
            }

            heights.Add(height);
        }

        double stacked = heights.Sum();
        double gap = single ? RowGap(entries, look.SizePt) : 0.0;
        double width = single ? all + (gap * (entries.Count - 1)) : cell * columns;
        double buttons = _seriesButtons.Sum(ButtonWidth);
        double before = single ? gap : ChartDefaults.LegendCellLeftPt;
        double boxed = Math.Max(buttons, single ? width + gap + ChartDefaults.LegendRowBoxPadPt : width);
        double left = buttons == boxed
            ? _room.X + ((_room.W - buttons) / 2.0) + before
            : _room.X + ((_room.W - width) / 2.0) + (single ? ChartDefaults.LegendRowShiftPt : ChartDefaults.LegendCellLeftPt);
        double edge = single ? ChartDefaults.LegendRowEdgePt : ChartDefaults.LegendRowsEdgePt;
        double top = position == LegendPosition.Top
            ? inner.Y - ChartDefaults.LegendRowRisePt + head
            : _room.Y + _room.H - edge - stacked;

        var placed = new List<PlacedEntry>();
        double y = top;
        for (int row = 0; row < heights.Count; row++)
        {
            double at = left;
            for (int index = row * columns; index < Math.Min(entries.Count, (row + 1) * columns); index++)
            {
                placed.Add(new PlacedEntry(index, at, y));
                at += single ? entries[index].WidthPt + gap : cell;
            }

            y += heights[row];
        }

        double reserve = stacked + pad + head;
        IrRect remaining = legend.Overlay
            ? inner
            : new IrRect(
                inner.X,
                position == LegendPosition.Top ? inner.Y + reserve : inner.Y,
                inner.W,
                Math.Max(0.0, inner.H - reserve));

        var box = new IrRect(left - before, top, boxed, stacked);
        return new LegendPlan(remaining, entries, placed, look, box);
    }

    /// <summary>
    /// The gap between the entries of a legend of one row: a share of what they are wide, shared out between
    /// them and the two ends, as far as nine tenths of the chart go.
    /// </summary>
    private double RowGap(List<LegendEntry> entries, double sizePt)
    {
        double all = entries.Sum(static entry => entry.WidthPt);
        double spare = (ChartDefaults.LegendRowSpare * all)
            + (ChartDefaults.LegendRowSparePerEntryPt * entries.Count)
            + (ChartDefaults.LegendRowSparePerSize * sizePt)
            - ChartDefaults.LegendRowSpareTrimPt;
        double left = (ChartDefaults.LegendRowCap * _frame.W) + (2.0 * ChartDefaults.LegendRowShiftPt) - all;
        return Math.Min(spare, left) / (entries.Count + 1);
    }

    /// <summary>
    /// §4.5: the size a legend's own layout states — as fractions of the chart, or as where its right and
    /// bottom edges are — or <see langword="null"/> for one that states none.
    /// </summary>
    private (double W, double H)? OwnSize(ManualLayout? layout)
    {
        double w = Extent(layout?.W, layout?.WMode, layout?.X);
        double h = Extent(layout?.H, layout?.HMode, layout?.Y);
        return w > 0.0 && h > 0.0 ? (w * _frame.W, h * _frame.H) : null;
    }

    /// <summary>
    /// The legend where its own <c>c:manualLayout</c> puts it (§4.5): the plot keeps the room it would have
    /// had, and the entries go to the stated corner — spread over the stated size, when there is one.
    /// </summary>
    /// <param name="plan">The legend where its position puts it.</param>
    /// <param name="legend">What the file says of it.</param>
    /// <param name="head">What the field buttons of a pivot chart take of the stated place, from its top.</param>
    private LegendPlan OwnPlace(LegendPlan plan, ChartLegend legend, double head)
    {
        if (OwnCorner(legend.Layout, (plan.Box.X, plan.Box.Y)) is not { } corner)
        {
            return plan;
        }

        if (OwnSize(legend.Layout) is not { } size)
        {
            double right = corner.X - plan.Box.X;
            double down = corner.Y + head - plan.Box.Y;
            return plan with
            {
                Placed = [.. plan.Placed.Select(one => one with { LeftPt = one.LeftPt + right, TopPt = one.TopPt + down })],
                Box = plan.Box with { X = corner.X, Y = corner.Y + head },
            };
        }

        var box = new IrRect(corner.X, corner.Y + head, size.W, Math.Max(0.0, size.H - head));
        IReadOnlyList<LegendEntry> entries = plan.Entries;
        double half = (ChartDefaults.LegendEntryGapPt + plan.Look.LineHeightPt) / 2.0;
        var placed = new List<PlacedEntry>(entries.Count);

        // All of them in one row when they fit, the spare width shared out between them and the two ends.
        double all = entries.Sum(static entry => entry.WidthPt);
        if (all <= box.W && entries.All(static entry => entry.Lines.Count <= 1))
        {
            double gap = (box.W - all + ChartDefaults.OwnLegendSparePt) / (entries.Count + 1);
            double at = box.X + gap + 1.0;
            for (int index = 0; index < entries.Count; index++)
            {
                placed.Add(new PlacedEntry(index, at, box.Y + (box.H / 2.0) - half));
                at += entries[index].WidthPt + gap;
            }

            return plan with { Placed = placed, Box = box };
        }

        // Otherwise a grid of as many equal columns as the widest entry allows, and no more rows than text
        // of this size fits: Excel leaves the entries past them out.
        double widest = entries.Max(static entry => entry.WidthPt);
        int columns = Math.Clamp((int)Math.Floor(box.W / (widest + ChartDefaults.OwnLegendCellPadPt)), 1, entries.Count);
        int rows = (entries.Count + columns - 1) / columns;
        int tallest = entries.Max(static entry => Math.Max(1, entry.Lines.Count));
        rows = Math.Max(1, (int)Math.Min(rows, Math.Floor(box.H / (plan.Look.SizePt * tallest))));
        double cell = box.W / columns;
        double pitch = box.H / rows;

        // Every row begins where the one with the most lines would.
        double rise = (tallest - 1) * plan.Look.LineHeightPt / 2.0;
        for (int index = 0; index < entries.Count && index < columns * rows; index++)
        {
            placed.Add(new PlacedEntry(
                index,
                box.X + (index % columns * cell) + ((cell - widest + ChartDefaults.OwnLegendShiftPt) / 2.0),
                box.Y + ((index / columns) * pitch) + (pitch / 2.0) - half - rise));
        }

        return plan with { Placed = placed, Box = box };
    }

    /// <summary>§4 step 7's legend, painted last of all: its box where the file states one, then its entries.</summary>
    /// <remarks>
    /// The sample is centred on the entry's <b>first</b> line and not on the entry, so a name §9
    /// wrapped keeps its swatch beside the line the reader starts at rather than floating halfway
    /// down the entry. §9 measures the swatch against one-line entries only and states nothing for
    /// a wrapped one (<c>OPEN-32</c>(r)).
    /// </remarks>
    private void PaintLegend(LegendPlan? plan)
    {
        if (plan is not { } legend || _chart.Legend is not { } stated)
        {
            return;
        }

        PaintBox(legend.Box, stated.Fill, stated.Line);
        LegendLook look = legend.Look;
        foreach (PlacedEntry placed in legend.Placed)
        {
            LegendEntry entry = legend.Entries[placed.Index];
            double centre = placed.TopPt + ((ChartDefaults.LegendEntryGapPt + look.LineHeightPt) / 2.0);
            PaintSample(entry.Item, placed.LeftPt, centre, look);

            double text = placed.LeftPt + look.Sample.LeadPt;
            for (int line = 0; line < entry.Lines.Count; line++)
            {
                _ops.AddRange(_text.Draw(
                    entry.Lines[line],
                    look.Font,
                    look.SizePt,
                    look.Color,
                    text,
                    _text.CentredBaseline(look.Font, look.SizePt, centre + (line * look.LineHeightPt))));
            }
        }
    }

    /// <summary>§9's sample: the line and the marker of a line or scatter series, the filled box of any other.</summary>
    /// <param name="item">What the entry is for.</param>
    /// <param name="left">The sample's left edge.</param>
    /// <param name="centre">Its middle.</param>
    /// <param name="legend">The legend's look, whose samples are all of one width.</param>
    private void PaintSample(LegendItem item, double left, double centre, LegendLook legend)
    {
        double width = legend.Sample.WidthPt;
        if (item.Line is { } look)
        {
            // §9: a level line at the series' width and colour, with the series' marker centred on it. A series
            // drawn without a line shows its marker alone, in the same place.
            if (look.Stroke is { } stroke)
            {
                _ops.Add(Stroked(
                    [new IrPathSeg('M', [left, centre]), new IrPathSeg('L', [left + width, centre])],
                    stroke,
                    Math.Min(stroke.WidthPt, ChartDefaults.LegendLineCapPt)));
            }

            if (look.Marker is { } marker)
            {
                if (marker.SampleFill is { } sample && sample != Rgba.Black && sample != Rgba.White)
                {
                    Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, BlackPatternDetail);
                }

                MarkerGeometry.Draw(
                    marker.Symbol,
                    left + (width / 2.0),
                    centre,
                    Math.Min(marker.SizePt, Math.Max(ChartDefaults.LegendMarkerCapPt, ChartDefaults.LegendMarkerCapFactor * legend.SizePt)),
                    marker.SampleFill is { } fill ? marker.Paint with { Fill = fill } : marker.Paint,
                    _ops,
                    Filled(marker));
            }

            return;
        }

        // A series whose fill is a:noFill fills the box with nothing, and its text keeps its place after the
        // box's width (FS-05 OPEN-37(i)). An outline the file states goes round it.
        double side = ChartDefaults.LegendSampleFactor * legend.SizePt;
        var box = new IrRect(left, centre - (side / 2.0), width, side);
        if (item.Color is { } color)
        {
            Paint(_ops, box, color, item.RichFill);
        }

        if (item.Outline is { NoLine: false } outline && (outline.Color ?? item.Color) is { } edge)
        {
            _ops.Add(Outlined(Rectangle(box), outline, edge));
        }
    }

    /// <summary>
    /// §9: the sample every entry of a legend gets, as wide as the widest needs to be — a square, or a line as
    /// soon as one series has one, and a longer line as soon as one of those is dashed (measured).
    /// </summary>
    private static LegendSample SampleOf(List<LegendItem> items, double sizePt)
    {
        bool line = false;
        bool dashed = false;
        foreach (LegendItem item in items)
        {
            line |= item.Line?.Stroke is not null;
            dashed |= item.Line?.Stroke is { PresetDash: true };
        }

        return (line, dashed) switch
        {
            (_, true) => new LegendSample(
                ChartDefaults.LegendDashedSampleLengthPt,
                ChartDefaults.LegendDashedSampleGapPt,
                ChartDefaults.LegendDashedSampleTrimPt),
            (true, _) => new LegendSample(
                ChartDefaults.LegendLineSampleLengthPt,
                ChartDefaults.LegendLineSampleGapPt,
                ChartDefaults.LegendLineSampleTrimPt),
            _ => new LegendSample(
                ChartDefaults.LegendSampleFactor * sizePt,
                (ChartDefaults.LegendSampleGapFactor * sizePt) - 1.0,
                0.0),
        };
    }
}

/// <summary>The sample of every entry of one legend (FS-05 §9).</summary>
/// <param name="WidthPt">How wide it is, in points.</param>
/// <param name="GapPt">From it to the text.</param>
/// <param name="TrimPt">How much less than that Excel keeps free for it beside a plot.</param>
internal readonly record struct LegendSample(double WidthPt, double GapPt, double TrimPt)
{
    /// <summary>From an entry's left edge to its text.</summary>
    internal double LeadPt => WidthPt + GapPt;
}

/// <summary>One thing §9 gives a legend entry to: a series, or a point of one whose colours vary.</summary>
/// <param name="Name">The entry's text — a series name, or a category label.</param>
/// <param name="Color">
/// The sample's fill — the series' colour, or the point's — or <see langword="null"/> for one that
/// states <c>a:noFill</c>.
/// </param>
/// <param name="Line">The line family's look, which the sample is drawn from; <see langword="null"/> for a filled box.</param>
internal readonly record struct LegendItem(string Name, Rgba? Color, LineLook? Line)
{
    /// <summary>The outline the file states for the bars, the areas or the slice, or <see langword="null"/>.</summary>
    internal LineStyle? Outline { get; init; }

    /// <summary>The gradient, pattern or picture the sample is filled with, or <see langword="null"/> for one in its colour.</summary>
    internal FillStyle? RichFill { get; init; }
}

/// <summary>One legend entry as §9 measures it.</summary>
/// <param name="Lines">
/// The entry's text, wrapped to the width §9 gives it — one line for all but a name too wide for
/// the reserve, and empty for a series with no name at all.
/// </param>
/// <param name="Item">What the entry is for.</param>
/// <param name="WidthPt">Sample + gap + the widest line, in points.</param>
/// <param name="HeightPt">One line pitch per line, in points, and never less than one.</param>
internal readonly record struct LegendEntry(IReadOnlyList<string> Lines, LegendItem Item, double WidthPt, double HeightPt);

/// <summary>Where §9's packing put one entry.</summary>
/// <param name="Index">Its position in the entry list.</param>
/// <param name="LeftPt">The sample's left edge, in sheet points.</param>
/// <param name="TopPt">The top of the entry's FIRST line box, in sheet points.</param>
internal readonly record struct PlacedEntry(int Index, double LeftPt, double TopPt);

/// <summary>What a legend's text is set in.</summary>
/// <param name="Font">The font §7 gives the entries.</param>
/// <param name="SizePt">Its size, in points.</param>
/// <param name="Color">Its colour.</param>
/// <param name="LineHeightPt">The line height of its font at that size.</param>
/// <param name="Sample">What stands before the text.</param>
internal readonly record struct LegendLook(FontKey Font, double SizePt, Rgba Color, double LineHeightPt, LegendSample Sample);

/// <summary>§9's legend after §4 step 3 has reserved for it.</summary>
/// <param name="Remaining">What the inner rect has left after the reserve.</param>
/// <param name="Entries">Every entry, including any §9's overflow rule dropped.</param>
/// <param name="Placed">The entries that are drawn, and where.</param>
/// <param name="Look">What the text is set in.</param>
/// <param name="Box">The legend's own box, which a fill or a border the file states is drawn on.</param>
internal sealed record LegendPlan(
    IrRect Remaining,
    IReadOnlyList<LegendEntry> Entries,
    IReadOnlyList<PlacedEntry> Placed,
    LegendLook Look,
    IrRect Box);
