using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What one sparkline draws — FS-04 §9.4's geometry and §9.5's colours, inside the rectangle FS-03
/// gives the host cell.
/// </summary>
/// <remarks>
/// <para><b>Pure, and no clock, culture or randomness</b> (FS-00 §3 R3/R4): every op is a function
/// of the group, the values and the rectangle. The values arrive already read — resolving
/// <c>xm:f</c> against the workbook is <see cref="SparklineValues"/>'.</para>
/// <para><b>One sparkline, not one group.</b> §9.1's attributes and colours are stated per group and
/// every sparkline in it draws its own range in its own cell, which is why the group and the values
/// are separate arguments rather than one plan. It is also §9.6's reporting unit.</para>
/// <para><b>§9.7's order, and it is normative.</b> The x axis lies under a line and over columns, as
/// in Excel; the markers lie over the line, so none is buried by the segment after it.</para>
/// <para><b>A colour the group does not state is a mark that is not drawn</b>, but for the line, which is
/// then black (measured, build 16.0.20625: a line, a column and a win/loss group that state none, and
/// that state the series colour alone). Excel writes all eight.</para>
/// <para><b>Internal, on the line this module already draws</b> for <see cref="CfCellPaint"/>: what
/// a rule or a group decided is published, the geometry and the ops derived from it are not.</para>
/// </remarks>
internal static class SparklinePlot
{
    /// <summary>
    /// The ops one sparkline draws, in FS-04 §9.7's order.
    /// </summary>
    /// <param name="group">The group whose options and colours the sparkline shares.</param>
    /// <param name="values">
    /// The sparkline's points in reading order, <see langword="null"/> for an empty one (§9.3). The
    /// list's length is §9.4's <c>n</c> — empty points included, because a gap occupies its slot.
    /// </param>
    /// <param name="cell">
    /// The host cell's rectangle in points, top-left origin; the union of a merged range.
    /// </param>
    /// <returns>The ops, or an empty list when the sparkline draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> or <paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="cell"/> has a non-finite corner or a negative or non-finite side.
    /// </exception>
    internal static IReadOnlyList<IrOp> Build(
        SparklineGroup group,
        IReadOnlyList<double?> values,
        IrRect cell)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(values);

        IrRect plot = SparklineBox.PlotArea(cell);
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
        IReadOnlyList<IrOp> axis = [];

        // §9.4, measured: at zero, across the whole plot area, and only where the axis reaches zero —
        // values of both signs, a zero among values of one, or values that are all equal. A win/loss
        // group has it in the middle, always.
        if (group.DisplayXAxis
            && group.Colors.Axis is Rgba color
            && (group.Type == SparklineType.Stacked || scale.ReachesZero))
        {
            double y = plot.Y + scale.BaselineY(group, plot.H);
            axis =
            [
                new IrLineOp(
                    plot.X,
                    y,
                    plot.X + plot.W,
                    y,
                    color.Value,
                    SparklineBox.AxisWidthPt),
            ];
        }

        return group.Type == SparklineType.Line
            ? [.. axis, .. Line(group, points, scale, plot, slot)]
            : [.. Bars(group, points, scale, plot, slot), .. axis];
    }

    /// <summary>
    /// Whether §9.4 can place a sparkline's values: whether the distance between the lowest and the
    /// highest is a number.
    /// </summary>
    /// <param name="group">The group; a win/loss one reads only signs and always can.</param>
    /// <param name="values">The sparkline's points, as <see cref="Build"/> takes them.</param>
    /// <returns>Whether <see cref="Build"/> gives finite coordinates.</returns>
    internal static bool Fits(SparklineGroup group, IReadOnlyList<double?> values) =>
        group.Type == SparklineType.Stacked || Scale.Of(Points(group, values)) is null or { IsFinite: true };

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
            // Cut at the plot area's edges, where Excel cuts it: the highest point of a line shows the
            // lower half of its stroke. The markers are not cut.
            ops.Add(new IrSaveOp());
            ops.Add(new IrClipRectOp(plot));
            ops.Add(new IrStrokePathOp(
                segments,
                (group.Colors.Series ?? Rgba.Black).Value,
                Weight(group),
                Dash: null,
                IrLineCap.Round,
                IrLineJoin.Round));
            ops.Add(new IrRestoreOp());
        }

        if (!group.HasPointMarks)
        {
            return ops;
        }

        for (int at = 0; at < points.Length; at++)
        {
            if (points[at] is not double value
                || !scale.IsMarked(group, points, at)
                || scale.PointColor(group, points, at, null) is not Rgba color)
            {
                continue;
            }

            double x = plot.X + ((at + 0.5) * slot);
            double y = plot.Y + scale.ValueY(value, plot.H);
            double half = SparklineBox.MarkerDiagonalPt(Weight(group)) / 2d;
            ops.Add(new IrFillPathOp(
                [
                    new IrPathSeg('M', [x, y - half]),
                    new IrPathSeg('L', [x + half, y]),
                    new IrPathSeg('L', [x, y + half]),
                    new IrPathSeg('L', [x - half, y]),
                    new IrPathSeg('Z', []),
                ],
                color.Value,
                IrFillRule.Nonzero));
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

            // §9.4: "A value of exactly zero draws no column, in every case".
            if (value == 0d || scale.PointColor(group, points, at, group.Colors.Series) is not Rgba color)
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
                color.Value));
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
                // §9.4's 1 % between the baseline and the value nearest to it, taken by an axis that
                // reaches a little past that value. A zero among the values is the baseline itself.
                double room = (high - low) * SparklineBox.FloorFraction / (1d - SparklineBox.FloorFraction);
                Low = low > 0d ? low - room : low;
                High = high < 0d ? high + room : high;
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

        /// <summary>§9.4's resolved <c>lo</c>: the lower end of the axis.</summary>
        private double Low { get; }

        /// <summary>§9.4's resolved <c>hi</c>: its upper end.</summary>
        private double High { get; }

        /// <summary>The smallest value the sparkline actually holds, for §9.5's <c>@low</c>.</summary>
        private double DataMin { get; }

        /// <summary>The largest value the sparkline actually holds, for §9.5's <c>@high</c>.</summary>
        private double DataMax { get; }

        /// <summary>Whether zero is on the axis, which is where §9.4 draws the x axis.</summary>
        internal bool ReachesZero => Low <= 0d && High >= 0d;

        /// <summary>Whether every value has a finite place on the axis.</summary>
        internal bool IsFinite => double.IsFinite(High - Low);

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
            _ when ReachesZero => height * (High / (High - Low)),
            _ when Low > 0d => height,
            _ => 0d,
        };

        /// <summary>§9.4's vertex height for a <c>line</c> group — linear, with no floor.</summary>
        internal double ValueY(double value, double height) =>
            height * ((High - value) / (High - Low));

        /// <summary>§9.4's <c>column</c> span, as (top, bottom) below the plot area's top edge.</summary>
        internal (double Top, double Bottom) ColumnSpan(SparklineGroup group, double value, double height)
        {
            double baseline = BaselineY(group, height);
            double y = ValueY(value, height);
            return (Math.Min(baseline, y), Math.Max(baseline, y));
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
        internal Rgba? PointColor(SparklineGroup group, double?[] points, int at, Rgba? fallback)
        {
            if (group.ShowLow && IsExtreme(points, at, DataMin))
            {
                return group.Colors.Low;
            }

            if (group.ShowHigh && IsExtreme(points, at, DataMax))
            {
                return group.Colors.High;
            }

            if (group.ShowLast && at == LastNumeric(points))
            {
                return group.Colors.Last;
            }

            if (group.ShowFirst && at == FirstNumeric(points))
            {
                return group.Colors.First;
            }

            if (group.ShowNegative && points[at] < 0d)
            {
                return group.Colors.Negative;
            }

            return group.ShowMarkers ? group.Colors.Markers : fallback;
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
