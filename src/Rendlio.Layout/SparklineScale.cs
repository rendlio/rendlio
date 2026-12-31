using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The value axis of one sparkline — FS-04 §9.4: where its two ends are, and where that puts a value.
/// </summary>
/// <remarks>
/// Each end by itself is the sparkline's own extreme, the group's, or a number the group states. A win/loss
/// group reads signs and nothing else, so its axis is only ever its middle.
/// </remarks>
internal sealed class SparklineScale
{
    private SparklineScale(double low, double high)
    {
        Low = low;
        High = high;
    }

    /// <summary>The value at the plot area's bottom edge.</summary>
    internal double Low { get; }

    /// <summary>The value at its top edge.</summary>
    internal double High { get; }

    /// <summary>Whether zero is on the axis, which is where §9.4 draws the x axis.</summary>
    internal bool ReachesZero => Low <= 0d && High >= 0d;

    /// <summary>Whether the two ends are no further apart than a number can hold.</summary>
    internal bool IsFinite => double.IsFinite(High - Low);

    /// <summary>The axis of one sparkline.</summary>
    /// <param name="group">The group, whose options say where each end comes from.</param>
    /// <param name="own">The sparkline's lowest and highest value, or null when it has none.</param>
    /// <param name="shared">Those of all sparklines of the group (<see cref="SparklineAxisEnd.Group"/>).</param>
    /// <returns>The axis, or null when Excel draws nothing: no value, or an axis that runs nowhere.</returns>
    internal static SparklineScale? Of(
        SparklineGroup group,
        (double Low, double High)? own,
        (double Low, double High)? shared)
    {
        if (own is not (double ownLow, double ownHigh))
        {
            return null;
        }

        if (group.Type == SparklineType.Stacked)
        {
            return new SparklineScale(-1d, 1d);
        }

        bool lowStated = group.MinAxis == SparklineAxisEnd.Custom;
        bool highStated = group.MaxAxis == SparklineAxisEnd.Custom;
        if (End(group.MinAxis, group.ManualMin, ownLow, shared?.Low) is not double low
            || End(group.MaxAxis, group.ManualMax, ownHigh, shared?.High) is not double high)
        {
            return null;
        }

        if (low < high)
        {
            // §9.4's 1 % between the baseline and the value nearest to it, taken by an axis that reaches a
            // little past that value. A zero among the values is the baseline itself, and an end the group
            // states stays where it is.
            double room = (high - low) * SparklineBox.FloorFraction / (1d - SparklineBox.FloorFraction);
            return new SparklineScale(
                low > 0d && !lowStated ? low - room : low,
                high < 0d && !highStated ? high + room : high);
        }

        if (!lowStated && !highStated)
        {
            // All values equal: the axis takes in zero, and all of them zero puts them in the middle.
            return low == 0d ? new SparklineScale(-1d, 1d) : new SparklineScale(Math.Min(low, 0d), Math.Max(low, 0d));
        }

        if (low != 0d || high != 0d)
        {
            return null;
        }

        // From zero to zero, measured: up to a twentieth past the highest value where one is above zero,
        // else zero stands at the end that is stated, the lower one first.
        return ownHigh > 0d ? new SparklineScale(0d, ownHigh * 1.05)
            : lowStated ? new SparklineScale(0d, 1d)
            : new SparklineScale(-1d, 0d);
    }

    /// <summary>How far below the plot area's top edge a value lies.</summary>
    internal double Y(double value, double height) => height * ((High - value) / (High - Low));

    /// <summary>The baseline, from which columns grow, as a distance below the plot area's top edge.</summary>
    internal double BaselineY(double height) =>
        ReachesZero ? Y(0d, height) : Low > 0d ? height : 0d;

    /// <summary>A column's top and bottom: from the baseline to its value, cut at the ends of the axis.</summary>
    internal (double Top, double Bottom) Column(double value, double height)
    {
        double baseline = BaselineY(height);
        double y = Y(Math.Clamp(value, Low, High), height);
        return (Math.Min(baseline, y), Math.Max(baseline, y));
    }

    /// <summary>Whether a value lies on the axis, its two ends among it.</summary>
    internal bool Holds(double value) => value >= Low && value <= High;

    private static double? End(SparklineAxisEnd kind, double? stated, double own, double? shared) => kind switch
    {
        SparklineAxisEnd.Custom => stated,
        SparklineAxisEnd.Group => shared ?? own,
        _ => own,
    };
}
