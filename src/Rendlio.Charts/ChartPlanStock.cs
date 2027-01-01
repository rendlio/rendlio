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

        var values = new SortedDictionary<int, double?[]>();
        for (int j = 0; j < series.Length; j++)
        {
            SeriesValues drawn = series[j].Drawn;
            foreach ((int slot, double value) in drawn.Points)
            {
                At(slot)[j] = value;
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
            foreach (double?[] all in values.Values)
            {
                for (int j = 0; j < all.Length; j++)
                {
                    all[j] ??= 0.0;
                }
            }
        }

        if (drops)
        {
            Upright(stated.DropLine, static (all, crossing) => (Math.Min(all.Min()!.Value, crossing), Math.Max(all.Max()!.Value, crossing)));
        }

        if (ranges)
        {
            Upright(stated.HighLowLine, static (all, _) => (all.Min()!.Value, all.Max()!.Value));
        }

        if (bars is not null && series.Length > 1)
        {
            double gap = bars.GapWidth is { } percent and >= 0 and <= ChartDefaults.MaxGapWidth ? percent : ChartDefaults.GapWidth;
            double width = group.Slots.Width / (1.0 + (gap / 100.0));
            PaintUpDown(up: true, bars.UpFill, bars.UpLine, width);
            PaintUpDown(up: false, bars.DownFill, bars.DownLine, width);
        }

        double?[] At(int slot)
        {
            if (!values.TryGetValue(slot, out double?[]? all))
            {
                values[slot] = all = new double?[series.Length];
            }

            return all;
        }

        double Y(double value) => LabelPosition(plotRect, transposed: false, group.Scale, value);

        // One line per category, from one value to another.
        void Upright(LineStyle? line, Func<IEnumerable<double?>, double, (double From, double To)> reach)
        {
            if (line is { NoLine: true })
            {
                return;
            }

            uint color = LineColorOf(line, _style.Text, FamilyConstruct(plot.Plot)).Value;
            double width = Width(line?.WidthPt, LineWidthPt);
            double[]? dash = DashOf(line?.Dash, width);
            foreach ((int slot, double?[] all) in values)
            {
                if (!all.Any(static value => value is not null))
                {
                    continue;
                }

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
            if (fill is null && _style.IsSimplified)
            {
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, StyleSimplifiedDetail);
            }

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
            foreach ((int slot, double?[] all) in values)
            {
                if (all[0] is not { } open || all[^1] is not { } close || close >= open != up)
                {
                    continue;
                }

                (double top, double foot) = (Y(Math.Max(open, close)), Y(Math.Min(open, close)));
                var bar = new IrRect(group.Slots.Centre(slot) - (width / 2.0), Math.Min(top, foot), width, Math.Abs(foot - top));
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
