using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.9 for one plot: the lines and bars that stand between its series — the drop lines, the high-low lines and the
/// up/down bars.
/// </summary>
/// <remarks>
/// <para>
/// <b>A stock chart is a line chart that has them.</b> Its series are §3.2's, mostly without a line and without markers;
/// what a person sees is what this file draws. So a <c>c:lineChart</c> that carries the same elements is drawn the same
/// way, and an area chart its drop lines (measured).
/// </para>
/// <para>
/// <b>By position, not by name.</b> A high-low line reaches from the largest to the smallest value of its category, whatever
/// series they are of, and an up/down bar from the first series' to the last one's. Blanks take no part.
/// </para>
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>What the plot carries beside its series, in Excel's paint order: over the series and under nothing but the labels.</summary>
    /// <param name="plotRect">The plot's rectangle.</param>
    /// <param name="group">The axes it stands on.</param>
    /// <param name="plot">The plot.</param>
    /// <param name="body">What the ops go to; the caller clips them to the plot.</param>
    private void PaintBetween(IrRect plotRect, AxisGroup group, PlotSeries plot, List<IrOp> body)
    {
        ChartPlot stated = plot.Plot.Plot;
        bool lines = plot.Plot.Family == PlotFamily.Line;
        bool drops = stated.Decorations.Contains("dropLines");
        bool ranges = lines && stated.Decorations.Contains("hiLowLines");
        UpDownBars? bars = lines ? stated.UpDownBars : null;
        PlottedSeries[] series = [.. plot.Series.Where(static one => one.HasCache)];
        if (series.Length == 0 || !(drops || ranges || bars is not null))
        {
            return;
        }

        // What stands between the series is four values of each category, however many series there are.
        var values = new SortedDictionary<int, SlotReach>();
        for (int j = 0; j < series.Length; j++)
        {
            SeriesValues drawn = series[j].Drawn;
            foreach ((int slot, double value) in drawn.Points)
            {
                At(slot).Take(value, first: j == 0, last: j == series.Length - 1);
            }

            // A blank that is shown as zero is a value like any other (§6); of more slots than points of length every
            // n-th is enough, as for the markers.
            for (int slot = 0; drawn.BlanksAreZero && slot < drawn.SlotCount; slot += BoundarySkip(group.Slots.Length, drawn.SlotCount))
            {
                At(slot);
            }
        }

        if (series.Any(static one => one.Drawn.BlanksAreZero))
        {
            foreach (SlotReach all in values.Values)
            {
                all.BlanksAreZero(series.Length);
            }
        }

        if (drops)
        {
            Upright(stated.DropLine, static (all, crossing) => (Math.Min(all.Least, crossing), Math.Max(all.Greatest, crossing)));
        }

        if (ranges)
        {
            Upright(stated.HighLowLine, static (all, _) => (all.Least, all.Greatest));
        }

        if (bars is not null && series.Length > 1)
        {
            double gap = bars.GapWidth is { } percent and >= 0 and <= ChartDefaults.MaxGapWidth ? percent : ChartDefaults.GapWidth;
            double width = group.Slots.Width / (1.0 + (gap / 100.0));
            PaintUpDown(up: true, bars.UpFill, bars.UpLine, width);
            PaintUpDown(up: false, bars.DownFill, bars.DownLine, width);
        }

        SlotReach At(int slot)
        {
            if (!values.TryGetValue(slot, out SlotReach? all))
            {
                values[slot] = all = new SlotReach();
            }

            return all;
        }

        double Y(double value) => LabelPosition(plotRect, transposed: false, group.Scale, value);

        // One line per category, from one value to another.
        void Upright(LineStyle? line, Func<SlotReach, double, (double From, double To)> reach)
        {
            if (line is { NoLine: true })
            {
                return;
            }

            uint color = LineColorOf(line, _style.Text, FamilyConstruct(plot.Plot)).Value;
            double width = Width(line?.WidthPt, LineWidthPt);
            double[]? dash = DashOf(line?.Dash, width);
            foreach ((int slot, SlotReach all) in values.Where(static one => one.Value.Count > 0))
            {
                (double from, double to) = reach(all, group.Baseline);
                (double x, double top, double foot) = (group.Slots.Centre(slot), Y(to), Y(from));
                if (top != foot)
                {
                    body.Add(new IrLineOp(x, top, x, foot, color, width, dash));
                }
            }
        }

        // The bars of one direction. One that ends where it begins is an up bar without a height, of which the outline is left.
        void PaintUpDown(bool up, FillStyle? fill, LineStyle? line, double width)
        {
            bool plain = _style.IsSimplified && (fill is null || !(up ? bars.UpStatesEffectList : bars.DownStatesEffectList));
            Rgba unstated = up ? _style.UpBar : _style.DownBar;
            Rgba? painted = fill is null ? unstated : AreaFill(fill);
            LineStyle? outline = line switch
            {
                { NoLine: true } => null,
                { FillUnstated: false } => line,
                _ => _style.UpDownOutline is { } color
                    ? new LineStyle(color, line?.WidthPt ?? LineWidthPt, false, false, false) { Dash = line?.Dash }
                    : null,
            };
            foreach ((int slot, SlotReach all) in values)
            {
                // #N/A is a zero for the lines between the series where blanks are, and for these bars it is nothing (measured).
                if (all.First is not { } open || all.Last is not { } close || close >= open != up
                    || series[0].Drawn.Passed.Has(slot) || series[^1].Drawn.Passed.Has(slot))
                {
                    continue;
                }

                if (plain)
                {
                    Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, StyleSimplifiedDetail);
                }

                (double top, double foot) = (Y(Math.Max(open, close)), Y(Math.Min(open, close)));
                var bar = new IrRect(group.Slots.Centre(slot) - (width / 2.0), Math.Min(top, foot), width, Math.Abs(foot - top));
                if (bar.H > 0.0 && Rich(fill) is { } rich)
                {
                    // As in a filled radar: not measured, so one colour or none, and the report says so.
                    Simplified(rich);
                }

                if (painted is { } color && bar.H > 0.0)
                {
                    body.Add(new IrFillRectOp(bar, color.Value));
                }

                if (outline is not null)
                {
                    body.Add(Outlined(Rectangle(bar), outline, painted ?? unstated));
                }
            }
        }
    }
}

/// <summary>What one category's values reach from and to, and what its first and its last series have there.</summary>
internal sealed class SlotReach
{
    /// <summary>How many series have a value here.</summary>
    internal int Count { get; private set; }

    /// <summary>The least of them.</summary>
    internal double Least { get; private set; } = double.PositiveInfinity;

    /// <summary>The greatest of them.</summary>
    internal double Greatest { get; private set; } = double.NegativeInfinity;

    /// <summary>The first series' value, or <see langword="null"/> where that is blank.</summary>
    internal double? First { get; private set; }

    /// <summary>The last series' value, or <see langword="null"/> where that is blank.</summary>
    internal double? Last { get; private set; }

    /// <summary>Takes one series' value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="first">Whether it is the first series'.</param>
    /// <param name="last">Whether it is the last series'.</param>
    internal void Take(double value, bool first, bool last)
    {
        Count++;
        Least = Math.Min(Least, value);
        Greatest = Math.Max(Greatest, value);
        First = first ? value : First;
        Last = last ? value : Last;
    }

    /// <summary>A blank shown as zero is a value like any other (§6).</summary>
    /// <param name="series">How many series the plot has.</param>
    internal void BlanksAreZero(int series)
    {
        if (Count < series)
        {
            Take(0.0, First is null, Last is null);
        }
    }
}
