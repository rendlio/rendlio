using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What one sparkline draws — FS-04 §9.4's geometry and §9.5's colours, in the page coordinates
/// FS-03 gives the host cell.
/// </summary>
/// <remarks>
/// <para><b>Pure, and no clock, culture or randomness</b> (FS-00 §3 R3/R4): every op is a function
/// of the group, the values and the rectangle. The values arrive already read — resolving
/// <c>xm:f</c> against the workbook is <see cref="SparklineValues"/>'.</para>
/// <para><b>One sparkline, not one group.</b> §9.1's attributes and colours are stated per group and
/// every sparkline in it draws its own range in its own cell, which is why the group and the values
/// are separate arguments rather than one plan. It is also §9.6's reporting unit.</para>
/// <para><b>§9.7's order, and it is normative.</b> The axis first, then the marks in point order,
/// then the markers — so a marker is never buried by the mark after it, and the axis never buries a
/// mark that starts on it.</para>
/// <para><b>Internal, on the line this module already draws</b> for <see cref="CfCellPaint"/>: what
/// a rule or a group decided is published, the geometry and the ops derived from it are not.</para>
/// </remarks>
internal static class SparklinePlot
{
    /// <summary>FS-04 §9.5's fallback for <see cref="SparklineColors.Series"/> — <c>#376092</c>.</summary>
    /// <remarks>
    /// Excel's own written default, read off its writer rather than chosen
    /// (the unpublished oracle-probe record <c>FS-04-sparklines</c> §3). Same for the two below.
    /// </remarks>
    internal static Rgba DefaultSeries { get; } = Rgba.FromRgb(0x37, 0x60, 0x92);

    /// <summary>FS-04 §9.5's fallback for every point-mark colour — <c>#D00000</c>.</summary>
    internal static Rgba DefaultPointMark { get; } = Rgba.FromRgb(0xD0, 0x00, 0x00);

    /// <summary>FS-04 §9.5's fallback for <see cref="SparklineColors.Axis"/> — black.</summary>
    internal static Rgba DefaultAxis { get; } = Rgba.FromRgb(0, 0, 0);

    /// <summary>
    /// The ops one sparkline draws, in FS-04 §9.7's order and in page coordinates.
    /// </summary>
    /// <param name="group">The group whose options and colours the sparkline shares.</param>
    /// <param name="values">
    /// The sparkline's points in reading order, <see langword="null"/> for an empty one (§9.3). The
    /// list's length is §9.4's <c>n</c> — empty points included, because a gap occupies its slot.
    /// </param>
    /// <param name="plotBox">
    /// The host cell's <b>interior</b> rectangle in points, top-left origin (FS-03 §8.1).
    /// </param>
    /// <returns>The ops, or an empty list when the sparkline draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> or <paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="plotBox"/> has a non-finite corner or a negative or non-finite side.
    /// </exception>
    internal static IReadOnlyList<IrOp> Build(
        SparklineGroup group,
        IReadOnlyList<double?> values,
        IrRect plotBox)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(values);

        IrRect plot = SparklineBox.PlotArea(plotBox);
        double?[] points = Points(group, values);

        // §9.3: "A group whose every value is empty draws nothing and is still reported." The
        // occurrence is the caller's; what is settled here is that there are no ops. An empty plot
        // area is the same outcome for the same reason — there is nowhere to put a mark.
        var scale = Scale.Of(points);
        if (scale is null || plot.W <= 0d || plot.H <= 0d)
        {
            return [];
        }

        double slot = SparklineBox.Slot(plot.W, points.Length);
        var ops = new List<IrOp>();

        if (group.DisplayXAxis)
        {
            // §9.4: across the plot area's full width at the baseline the marks use, so the axis and
            // the marks agree by construction (FS-04 Open 39).
            double y = plot.Y + scale.BaselineY(group, plot.H);
            ops.Add(new IrLineOp(
                plot.X,
                y,
                plot.X + plot.W,
                y,
                (group.Colors.Axis ?? DefaultAxis).Value,
                SparklineBox.AxisWidthPt));
        }

        if (group.Type == SparklineType.Line)
        {
            ops.AddRange(Line(group, points, scale, plot, slot));
        }
        else
        {
            ops.AddRange(Bars(group, points, scale, plot, slot));
        }

        return ops;
    }

    /// <summary>FS-04 §9.3's <c>@displayEmptyCellsAs</c>, applied to the raw values.</summary>
    /// <remarks>
    /// <see cref="SparklineEmptyCells.Zero"/> is the only arm that changes a value; the other two
    /// leave the point empty and differ later, in how <see cref="Line"/> joins across it. The array
    /// is a copy because the caller's list is its own.
    /// </remarks>
    private static double?[] Points(SparklineGroup group, IReadOnlyList<double?> values)
    {
        double?[] points = new double?[values.Count];
        for (int at = 0; at < values.Count; at++)
        {
            points[at] = values[at] ?? (group.EmptyCells == SparklineEmptyCells.Zero ? 0d : null);
        }

        return points;
    }

    /// <summary>§9.4's <c>line</c> branch: a polyline through the slot centres, and §9.5's markers.</summary>
    private static List<IrOp> Line(
        SparklineGroup group,
        double?[] points,
        Scale scale,
        IrRect plot,
        double slot)
    {
        var ops = new List<IrOp>();
        var segments = new List<IrPathSeg>();
        bool pen = false;

        for (int at = 0; at < points.Length; at++)
        {
            if (points[at] is not double value)
            {
                // §9.3: `gap` breaks the line at an empty point and `span` joins across it. The two
                // arms differ only here — `span` simply does not lift the pen.
                if (group.EmptyCells == SparklineEmptyCells.Gap)
                {
                    pen = false;
                }

                continue;
            }

            double x = plot.X + ((at + 0.5) * slot);
            double y = plot.Y + scale.ValueY(value, plot.H);
            segments.Add(new IrPathSeg(pen ? 'L' : 'M', [x, y]));
            pen = true;
        }

        // A single vertex is a subpath with no length. §9.4 states no minimum and IR 1.0 has no
        // point primitive, so nothing is stroked for it — the marker below is what makes a lone
        // point visible, which is also what Excel's own one-point sparkline shows.
        if (segments.Any(static segment => segment.Cmd == 'L'))
        {
            ops.Add(new IrStrokePathOp(
                segments,
                (group.Colors.Series ?? DefaultSeries).Value,
                Weight(group),
                Dash: null,
                IrLineCap.Round,
                IrLineJoin.Round));
        }

        if (!group.HasPointMarks)
        {
            return ops;
        }

        for (int at = 0; at < points.Length; at++)
        {
            if (points[at] is not double value || !scale.IsMarked(group, points, at))
            {
                continue;
            }

            double x = plot.X + ((at + 0.5) * slot);
            double y = plot.Y + scale.ValueY(value, plot.H);
            double half = SparklineBox.MarkerSidePt / 2d;
            ops.Add(new IrFillRectOp(
                new IrRect(x - half, y - half, SparklineBox.MarkerSidePt, SparklineBox.MarkerSidePt),
                scale.PointColor(group, points, at, DefaultPointMark).Value));
        }

        return ops;
    }

    /// <summary>§9.4's <c>column</c> and <c>stacked</c> branches: one mark per non-zero point.</summary>
    private static List<IrOp> Bars(
        SparklineGroup group,
        double?[] points,
        Scale scale,
        IrRect plot,
        double slot)
    {
        var ops = new List<IrOp>();
        double width = slot / SparklineBox.GapDivisor;
        double inset = (slot - width) / 2d;

        for (int at = 0; at < points.Length; at++)
        {
            if (points[at] is not double value)
            {
                continue;
            }

            // §9.4: "A value of exactly zero draws no column, in both cases" — measured twice, and
            // an override of the arithmetic rather than a consequence of it: a one-sign chart's
            // floor would otherwise give a zero at its own baseline a 1.08 pt stub.
            if (value == 0d)
            {
                continue;
            }

            (double top, double bottom) = group.Type == SparklineType.Stacked
                ? Scale.StackedSpan(value, plot.H)
                : scale.ColumnSpan(group, value, plot.H);

            ops.Add(new IrFillRectOp(
                new IrRect(
                    plot.X + (at * slot) + inset,
                    plot.Y + top,
                    width,
                    bottom - top),
                scale.PointColor(group, points, at, group.Colors.Series ?? DefaultSeries).Value));
        }

        return ops;
    }

    /// <summary>§9.1's <c>@lineWeight</c>, guarded.</summary>
    /// <remarks>
    /// §9.5: "`@lineWeight` ≤ 0 or non-finite falls back to the 0.75 pt default rather than emitting
    /// a degenerate stroke". The file can state either — the attribute is a plain double — and
    /// <see cref="IrValidator"/> refuses both, so the guard is here rather than at the emitter.
    /// </remarks>
    private static double Weight(SparklineGroup group) =>
        double.IsFinite(group.LineWeightPt) && group.LineWeightPt > 0d
            ? group.LineWeightPt
            : SparklineGroup.DefaultLineWeightPt;

    /// <summary>
    /// FS-04 §9.4's value-to-y mapping for one sparkline: the resolved <c>lo</c>/<c>hi</c> and the
    /// sign case they put it in.
    /// </summary>
    /// <remarks>
    /// A type rather than four local variables because §9.4's three branches — the baseline, a
    /// column's span and a line's vertex — all read the same resolved scale, and computing it per
    /// mark would be three places for the guard below to be applied differently.
    /// </remarks>
    private sealed class Scale
    {
        private Scale(double low, double high)
        {
            DataMin = low;
            DataMax = high;

            if (high > low)
            {
                Low = low;
                High = high;
                return;
            }

            // §9.4's zero-span rule, MEASURED (probe §4.4) rather than the nominal `hi = lo + 1`
            // §5.9 gives a data bar: a sparkline whose points are all equal is drawn against the
            // axis that takes in ZERO. A constant positive is six full-height columns and a line
            // across the plot's top, a constant negative the mirror of both — which `[min(c,0),
            // max(c,0)]` gives and `lo + 1` gets backwards on one sign each.
            Low = Math.Min(low, 0d);
            High = Math.Max(high, 0d);
            if (High > Low)
            {
                return;
            }

            // A constant ZERO leaves even that degenerate, and is measured at the plot's middle —
            // which every interval symmetric about zero gives, since only the ratio is ever read.
            Low = -1d;
            High = 1d;
        }

        /// <summary>§9.4's resolved <c>lo</c>: the data's own minimum, except where the span is zero.</summary>
        private double Low { get; }

        /// <summary>§9.4's resolved <c>hi</c>: the data's own maximum, except where the span is zero.</summary>
        private double High { get; }

        /// <summary>The smallest value the sparkline actually holds, for §9.5's <c>@low</c>.</summary>
        private double DataMin { get; }

        /// <summary>The largest value the sparkline actually holds, for §9.5's <c>@high</c>.</summary>
        private double DataMax { get; }

        /// <summary>Whether §9.4's data-spans-zero branch applies.</summary>
        private bool SpansZero => Low < 0d && High > 0d;

        /// <summary>The scale for a sparkline's points, or null when none of them is numeric.</summary>
        internal static Scale? Of(double?[] points)
        {
            double low = double.PositiveInfinity;
            double high = double.NegativeInfinity;
            bool any = false;
            foreach (double? point in points)
            {
                if (point is not double value)
                {
                    continue;
                }

                any = true;
                low = Math.Min(low, value);
                high = Math.Max(high, value);
            }

            return any ? new Scale(low, high) : null;
        }

        /// <summary>§9.4's baseline, as a distance below the plot area's top edge.</summary>
        internal double BaselineY(SparklineGroup group, double height) => group.Type switch
        {
            // §9.4's `stacked` reads only each value's sign, so its baseline is the plot's own
            // centre whatever the data — `lo`/`hi` never enter it.
            SparklineType.Stacked => height / 2d,
            _ when SpansZero => height * (High / (High - Low)),
            _ when Low >= 0d => height,
            _ => 0d,
        };

        /// <summary>§9.4's vertex height for a <c>line</c> group — linear, with no floor.</summary>
        internal double ValueY(double value, double height) =>
            height * ((High - value) / (High - Low));

        /// <summary>§9.4's <c>column</c> span, as (top, bottom) below the plot area's top edge.</summary>
        internal (double Top, double Bottom) ColumnSpan(SparklineGroup group, double value, double height)
        {
            double baseline = BaselineY(group, height);
            if (SpansZero)
            {
                // The zero-anchored branch: no floor, measured. Compressing it would predict 43 px
                // where 41 px was measured (probe §4.3).
                double y = ValueY(value, height);
                return (Math.Min(baseline, y), Math.Max(baseline, y));
            }

            // The one-sign branch. `m` is the distance from the value AT the baseline, so it runs
            // the same way whichever edge the baseline is — `lo` at the bottom, `hi` at the top.
            // Both arms are measured (probe §4.3 for `lo ≥ 0`, §4.4 for `hi ≤ 0`): the all-negative
            // row −100 … −10 drew 166, 120, 75, 30, 3 px against this expression's 166, 120.7,
            // 75.4, 30.2, 3, and against a `(v − lo)/(hi − lo)` that predicts every one of them
            // reversed.
            double span = High - Low;
            double m = Low >= 0d ? (value - Low) / span : (High - value) / span;
            double length = SparklineBox.MinColumnPt
                + (m * Math.Max(0d, height - SparklineBox.MinColumnPt));
            // Geometry, not a reading of Excel: reachable only where the plot area is shorter than
            // MinColumnPt itself, and the alternative there is a mark drawn outside its own plot
            // area. §9.4 states no clamp because no cell Excel can host a sparkline in is that
            // short — this keeps the ops inside the box on one that is.
            length = Math.Min(length, height);

            return Low >= 0d
                ? (baseline - length, baseline)
                : (baseline, baseline + length);
        }

        /// <summary>§9.4's <c>stacked</c> span: a fixed half-height block on the value's own side.</summary>
        internal static (double Top, double Bottom) StackedSpan(double value, double height)
        {
            double middle = height / 2d;
            return value > 0d ? (0d, middle) : (middle, height);
        }

        /// <summary>§9.5: whether point <paramref name="at"/> carries a marker.</summary>
        internal bool IsMarked(SparklineGroup group, double?[] points, int at) =>
            group.ShowMarkers
            || (group.ShowHigh && IsExtreme(points, at, DataMax))
            || (group.ShowLow && IsExtreme(points, at, DataMin))
            || (group.ShowFirst && at == FirstNumeric(points))
            || (group.ShowLast && at == LastNumeric(points));

        /// <summary>§9.5's colour ladder for point <paramref name="at"/>, highest rung first.</summary>
        internal Rgba PointColor(SparklineGroup group, double?[] points, int at, Rgba fallback)
        {
            double value = points[at]!.Value;
            if (group.ShowNegative && value < 0d)
            {
                return group.Colors.Negative ?? DefaultPointMark;
            }

            if (group.ShowLow && IsExtreme(points, at, DataMin))
            {
                return group.Colors.Low ?? DefaultPointMark;
            }

            if (group.ShowHigh && IsExtreme(points, at, DataMax))
            {
                return group.Colors.High ?? DefaultPointMark;
            }

            if (group.ShowLast && at == LastNumeric(points))
            {
                return group.Colors.Last ?? DefaultPointMark;
            }

            if (group.ShowFirst && at == FirstNumeric(points))
            {
                return group.Colors.First ?? DefaultPointMark;
            }

            return group.ShowMarkers ? group.Colors.Markers ?? DefaultPointMark : fallback;
        }

        /// <summary>
        /// Whether the point is at an extremum. §9.5 marks <b>every</b> point equal to it, not the
        /// first — a reading, recorded with the ladder itself under FS-04 Open 40.
        /// </summary>
        /// <remarks>
        /// Compared against <see cref="DataMin"/>/<see cref="DataMax"/> and <b>not</b> against
        /// <see cref="Low"/>/<see cref="High"/>: those two are §9.4's <em>axis</em>, which the
        /// zero-span rule above moves to an end no point holds, and an axis is not a statement
        /// about which point is the largest. So an all-equal sparkline has every point at both
        /// extremes — §9.5's tie rule ("marks every point equal to it") taken to its limit, which
        /// is the same reading and the same Open 40 row.
        /// </remarks>
        private static bool IsExtreme(double?[] points, int at, double extreme) =>
            points[at] is double value && value == extreme;

        private static int FirstNumeric(double?[] points)
        {
            for (int at = 0; at < points.Length; at++)
            {
                if (points[at] is not null)
                {
                    return at;
                }
            }

            return -1;
        }

        private static int LastNumeric(double?[] points)
        {
            for (int at = points.Length - 1; at >= 0; at--)
            {
                if (points[at] is not null)
                {
                    return at;
                }
            }

            return -1;
        }
    }
}
