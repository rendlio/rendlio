using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What one sparkline draws — FS-04 §9.4's geometry and §9.5's colours, inside the rectangle FS-03
/// gives the host cell.
/// </summary>
/// <remarks>
/// <para><b>Pure, and no clock, culture or randomness</b> (FS-00 §3 R3/R4): every op is a function
/// of the group, the points, the axis and the rectangle. The points arrive already read and placed
/// (<see cref="SparklineValues"/>, <see cref="SparklineSeries"/>), and the axis already resolved, over the
/// whole group where the group shares one (<see cref="SparklineScale"/>).</para>
/// <para><b>One sparkline, not one group.</b> §9.1's attributes and colours are stated per group and
/// every sparkline in it draws its own range in its own cell. It is also §9.6's reporting unit.</para>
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
    /// <param name="series">The sparkline's points, each in its slot (§9.3, §9.4).</param>
    /// <param name="scale">Its value axis, or null for a sparkline that draws nothing.</param>
    /// <param name="cell">
    /// The host cell's rectangle in points, top-left origin; the union of a merged range.
    /// </param>
    /// <returns>The ops, or an empty list when the sparkline draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> or <paramref name="series"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="cell"/> has a non-finite corner or a negative or non-finite side.
    /// </exception>
    internal static IReadOnlyList<IrOp> Build(
        SparklineGroup group,
        SparklineSeries series,
        SparklineScale? scale,
        IrRect cell)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(series);

        IrRect plot = SparklineBox.PlotArea(cell);

        // §9.3: "A group whose every value is empty draws nothing and is still reported." The
        // occurrence is the caller's; what is settled here is that there are no ops. An empty plot
        // area is the same outcome for the same reason — there is nowhere to put a mark.
        if (scale is null || plot.W <= 0d || plot.H <= 0d)
        {
            return [];
        }

        IReadOnlyList<IrOp> axis = [];

        // §9.4, measured: at zero, across the whole plot area, and only where the axis reaches zero —
        // values of both signs, a zero among values of one, or values that are all equal. A win/loss
        // group has it in the middle, always.
        if (group.DisplayXAxis && group.Colors.Axis is Rgba color && scale.ReachesZero)
        {
            double y = plot.Y + scale.BaselineY(plot.H);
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

        double slot = SparklineBox.Slot(plot.W, series.Slots);
        var marks = Marks.Of(group, series);
        return group.Type == SparklineType.Line
            ? [.. axis, .. Line(group, series, scale, marks, plot, slot)]
            : [.. Bars(group, series, scale, marks, plot, slot), .. axis];
    }

    /// <summary>The slot a point is drawn in: from the right end where the group runs from right to left.</summary>
    private static double Place(SparklineGroup group, SparklineSeries series, SparklinePoint point) =>
        group.RightToLeft ? series.Slots - 1 - point.Slot : point.Slot;

    /// <summary>§9.4's <c>line</c> branch: a polyline through the slot centres, and §9.5's markers.</summary>
    private static List<IrOp> Line(
        SparklineGroup group,
        SparklineSeries series,
        SparklineScale scale,
        Marks marks,
        IrRect plot,
        double slot)
    {
        var ops = new List<IrOp>();
        List<IrPathSeg> segments = Polyline(group, series, scale, plot, slot);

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

        foreach (SparklinePoint point in series.Points)
        {
            // Measured: a value past an end the group states has no marker, one on the end has.
            if (point.Value is not double value
                || !scale.Holds(value)
                || !marks.Has(point, value)
                || marks.ColorOf(point, value, group.ShowMarkers ? group.Colors.Markers : null) is not Rgba color)
            {
                continue;
            }

            double x = plot.X + ((Place(group, series, point) + 0.5) * slot);
            double y = plot.Y + scale.Y(value, plot.H);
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

    /// <summary>The line's path, kept near the plot area where a value lies past an end of the axis.</summary>
    /// <remarks>
    /// The clip hides what is past the edges, but the page has to hold the coordinates: a value of 1e300 on
    /// an axis from 0 to 1 has none that a page can state. So a piece is ended where it leaves the plot area
    /// by more than the width of the stroke, and nothing that shows is lost.
    /// </remarks>
    private static List<IrPathSeg> Polyline(
        SparklineGroup group,
        SparklineSeries series,
        SparklineScale scale,
        IrRect plot,
        double slot)
    {
        const double farthest = 1e12;
        double top = plot.Y - Weight(group);
        double bottom = plot.Y + plot.H + Weight(group);
        var segments = new List<IrPathSeg>();
        (double X, double Y)? pen = null;

        foreach (SparklinePoint point in series.Points)
        {
            if (point.Value is not double value)
            {
                // §9.3: `gap` breaks the line at an empty point; `span` and #N/A join across it.
                pen = point.Breaks ? null : pen;
                continue;
            }

            (double X, double Y) to = (
                plot.X + ((Place(group, series, point) + 0.5) * slot),
                plot.Y + Math.Clamp(scale.Y(value, plot.H), -farthest, farthest));
            bool ends = to.Y >= top && to.Y <= bottom;
            if (pen is not (double, double) from)
            {
                if (ends)
                {
                    segments.Add(new IrPathSeg('M', [to.X, to.Y]));
                }
            }
            else if ((from.Y >= top || to.Y >= top) && (from.Y <= bottom || to.Y <= bottom))
            {
                if (from.Y < top || from.Y > bottom)
                {
                    segments.Add(Crossing('M', from, to, from.Y < top ? top : bottom));
                }

                segments.Add(ends ? new IrPathSeg('L', [to.X, to.Y]) : Crossing('L', from, to, to.Y < top ? top : bottom));
            }

            pen = to;
        }

        return segments;
    }

    private static IrPathSeg Crossing(char command, (double X, double Y) from, (double X, double Y) to, double y) =>
        new(command, [from.X + ((y - from.Y) / (to.Y - from.Y) * (to.X - from.X)), y]);

    /// <summary>§9.4's <c>column</c> and <c>stacked</c> branches: one mark per non-zero point.</summary>
    private static List<IrOp> Bars(
        SparklineGroup group,
        SparklineSeries series,
        SparklineScale scale,
        Marks marks,
        IrRect plot,
        double slot)
    {
        var ops = new List<IrOp>();
        double width = slot / SparklineBox.GapDivisor;
        double inset = (slot - width) / 2d;

        foreach (SparklinePoint point in series.Points)
        {
            // §9.4: "A value of exactly zero draws no column, in every case".
            if (point.Value is not double value
                || value == 0d
                || marks.ColorOf(point, value, group.Colors.Series) is not Rgba color)
            {
                continue;
            }

            (double top, double bottom) = group.Type == SparklineType.Stacked
                ? StackedSpan(value, plot.H)
                : scale.Column(value, plot.H);

            // Measured: a value at or past the end the columns stand on has none.
            if (top == bottom)
            {
                continue;
            }

            ops.Add(new IrFillRectOp(
                new IrRect(
                    plot.X + (Place(group, series, point) * slot) + inset,
                    plot.Y + top,
                    width,
                    bottom - top),
                color.Value));
        }

        return ops;
    }

    /// <summary>§9.4's <c>stacked</c> span: a fixed half-height block on the value's own side.</summary>
    private static (double Top, double Bottom) StackedSpan(double value, double height)
    {
        double middle = height / 2d;
        return value > 0d ? (0d, middle) : (middle, height);
    }

    /// <summary>§9.1's <c>@lineWeight</c>, guarded.</summary>
    /// <remarks>
    /// §9.5: "`@lineWeight` ≤ 0, over 1584 or non-finite falls back to the 0.75 pt default rather than
    /// emitting a degenerate stroke". The file can state any of them — the attribute is a plain double —
    /// and <see cref="IrValidator"/> refuses them, so the guard is here rather than at the emitter.
    /// </remarks>
    private static double Weight(SparklineGroup group) =>
        group.LineWeightPt is > 0d and <= SparklineGroup.MaxLineWeightPt
            ? group.LineWeightPt
            : SparklineGroup.DefaultLineWeightPt;

    /// <summary>§9.5: which points of a sparkline carry a mark, and in which colour.</summary>
    /// <param name="Group">The group, whose switches and colours decide.</param>
    /// <param name="Low">The lowest value the sparkline holds, whatever its axis starts at.</param>
    /// <param name="High">The highest.</param>
    /// <param name="Slots">How many slots there are, which says where the last point stands.</param>
    private sealed record Marks(SparklineGroup Group, double Low, double High, int Slots)
    {
        internal static Marks Of(SparklineGroup group, SparklineSeries series)
        {
            (double low, double high) = series.Extent ?? default;
            return series.ZeroIsAnExtreme
                ? new Marks(group, Math.Min(low, 0d), Math.Max(high, 0d), series.Slots)
                : new Marks(group, low, high, series.Slots);
        }

        /// <summary>Whether the point carries a marker.</summary>
        internal bool Has(SparklinePoint point, double value) =>
            Group.ShowMarkers
            || (Group.ShowHigh && value == High)
            || (Group.ShowLow && value == Low)
            || (Group.ShowFirst && IsFirst(point))
            || (Group.ShowLast && IsLast(point))
            || (Group.ShowNegative && value < 0d);

        /// <summary>§9.5's colour ladder, highest rung first. Every point equal to an extreme is one.</summary>
        /// <param name="point">The point.</param>
        /// <param name="value">Its value.</param>
        /// <param name="other">
        /// The colour of a point no switch marks: a line's marker, or a column's own, which Excel gives it also
        /// where the group switches markers on.
        /// </param>
        internal Rgba? ColorOf(SparklinePoint point, double value, Rgba? other)
        {
            if (Group.ShowLow && value == Low)
            {
                return Group.Colors.Low;
            }

            if (Group.ShowHigh && value == High)
            {
                return Group.Colors.High;
            }

            if (Group.ShowFirst && IsFirst(point))
            {
                return Group.Colors.First;
            }

            if (Group.ShowLast && IsLast(point))
            {
                return Group.Colors.Last;
            }

            if (Group.ShowNegative && value < 0d)
            {
                return Group.Colors.Negative;
            }

            return other;
        }

        // Measured: the first and the last place of the range, or the first and the last date, whether or
        // not a value stands there. An empty one leaves the mark out and does not pass it on.
        private static bool IsFirst(SparklinePoint point) => point.Slot == 0;

        private bool IsLast(SparklinePoint point) => point.Slot == Slots - 1;
    }
}
