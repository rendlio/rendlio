using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>What one cell of a sparkline's range is worth to it (FS-04 §9.3).</summary>
/// <param name="Number">The number the cell counts as, or null for a cell that gives none.</param>
/// <param name="NotAvailable">The cell holds <c>#N/A</c>, over which a line joins in every mode.</param>
internal readonly record struct SparklineValue(double? Number, bool NotAvailable = false);

/// <summary>One point of a sparkline, at its place on the axis.</summary>
/// <param name="Slot">Its slot, counted from 0 at the first point.</param>
/// <param name="Value">What is drawn there, or null for nothing.</param>
/// <param name="Breaks">A line ends before this point and begins again after it.</param>
internal readonly record struct SparklinePoint(int Slot, double? Value, bool Breaks);

/// <summary>
/// The points of one sparkline as FS-04 §9.3 and §9.4 place them: the empty cells decided, and under a
/// date axis every point at its date.
/// </summary>
/// <param name="Points">The points from the first slot to the last.</param>
/// <param name="Slots">How many slots the plot area is divided into, empty ones among them.</param>
/// <param name="ZeroIsAnExtreme">
/// <c>#N/A</c> in a group that counts its empty cells as zero: it gives no point and no place on the axis,
/// but zero then stands among the values the highest and the lowest are looked for in (§9.5, measured).
/// </param>
internal sealed record SparklineSeries(IReadOnlyList<SparklinePoint> Points, int Slots, bool ZeroIsAnExtreme)
{
    /// <summary>The serial of the first day of the year 1. Earlier ones no calendar here holds.</summary>
    private const int FirstDay = -693_594;

    private static readonly DateOnly EpochBeforeMarch1900 = new(1899, 12, 31);

    private static readonly DateOnly EpochSinceMarch1900 = new(1899, 12, 30);

    /// <summary>The lowest and the highest value drawn, or null when nothing is.</summary>
    internal (double Low, double High)? Extent { get; } = ExtentOf(Points);

    /// <summary>One slot per value, in reading order.</summary>
    internal static SparklineSeries InOrder(SparklineGroup group, IReadOnlyList<SparklineValue> values) => new(
        [.. values.Select((value, at) => Point(group, value, at))],
        values.Count,
        ZeroAmongExtremes(group, values));

    /// <summary>
    /// The values at their dates: a slot for every day, month or year from the first date to the last. A
    /// value without a date is no point at all.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="values">The values, and the serial each stands at, or null for one without a date.</param>
    /// <returns>The series, or null when a date lies before the year 1 or after the year 9999.</returns>
    internal static SparklineSeries? ByDate(
        SparklineGroup group,
        IReadOnlyList<(SparklineValue Value, double? Date)> values)
    {
        // OrderBy keeps values of one date in reading order, which is what Excel's line does with them.
        List<(SparklineValue Value, double Date)> dated =
        [
            .. values
                .Where(static pair => pair.Date is not null)
                .Select(static pair => (pair.Value, Date: pair.Date.GetValueOrDefault()))
                .OrderBy(static pair => pair.Date),
        ];
        if (dated.Count == 0)
        {
            return new SparklineSeries([], 0, ZeroIsAnExtreme: false);
        }

        if (!(dated[0].Date >= FirstDay) || !(dated[^1].Date < DateSerial.MaxDays1900 + 1d))
        {
            return null;
        }

        double gap = double.PositiveInfinity;
        for (int at = 1; at < dated.Count; at++)
        {
            gap = Math.Min(gap, dated[at].Date - dated[at - 1].Date);
        }

        // Measured: 27.95 days apart gives days and 28 months, 364 gives months and 365 years.
        Func<double, int> unit = gap switch
        {
            >= 365d and < double.PositiveInfinity => static date => On(date).Year,
            >= 28d and < double.PositiveInfinity => static date => (On(date).Year * 12) + On(date).Month,
            _ => static date => (int)Math.Floor(date),
        };
        int first = unit(dated[0].Date);
        return new SparklineSeries(
            [.. dated.Select(pair => Point(group, pair.Value, unit(pair.Date) - first))],
            unit(dated[^1].Date) - first + 1,
            ZeroAmongExtremes(group, dated.Select(static pair => pair.Value)));
    }

    /// <summary>The day a serial names, by the 1900 calendar: Excel's date axis reads no other (measured).</summary>
    /// <remarks>Serial 60 is the 29 February 1900 that never was; its month and its year are right.</remarks>
    private static DateOnly On(double date)
    {
        int day = (int)Math.Floor(date);
        return (day < 60 ? EpochBeforeMarch1900 : EpochSinceMarch1900).AddDays(day);
    }

    /// <summary>§9.3's <c>@displayEmptyCellsAs</c> for one cell.</summary>
    private static SparklinePoint Point(SparklineGroup group, SparklineValue value, int slot) => new(
        slot,
        value.Number ?? (group.EmptyCells == SparklineEmptyCells.Zero && !value.NotAvailable ? 0d : null),
        Breaks: value is { Number: null, NotAvailable: false } && group.EmptyCells == SparklineEmptyCells.Gap);

    private static bool ZeroAmongExtremes(SparklineGroup group, IEnumerable<SparklineValue> values) =>
        group.EmptyCells == SparklineEmptyCells.Zero && values.Any(static value => value.NotAvailable);

    private static (double Low, double High)? ExtentOf(IReadOnlyList<SparklinePoint> points)
    {
        double low = double.PositiveInfinity;
        double high = double.NegativeInfinity;
        foreach (SparklinePoint point in points)
        {
            if (point.Value is double value)
            {
                low = Math.Min(low, value);
                high = Math.Max(high, value);
            }
        }

        return low <= high ? (low, high) : null;
    }
}
