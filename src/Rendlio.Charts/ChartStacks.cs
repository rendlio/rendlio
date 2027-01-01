namespace Rendlio.Charts;

/// <summary>What one series of a stacked plot takes up at one category, in the axis's own numbers.</summary>
/// <param name="Slot">The category.</param>
/// <param name="From">Where it starts: where the series before it ended.</param>
/// <param name="To">Where it ends.</param>
internal readonly record struct StackSegment(int Slot, double From, double To);

/// <summary>Where one series of a stacked plot stands on the ones before it (FS-05 §3.1, §3.2, §3.4).</summary>
internal sealed class SeriesStack
{
    private readonly int _slotCount;
    private readonly bool _continuous;

    internal SeriesStack(IReadOnlyList<StackSegment> segments, int slotCount, bool continuous)
    {
        Segments = segments;
        _slotCount = slotCount;
        _continuous = continuous;
    }

    /// <summary>Its segments, ascending by category: one a point for bars, one a category any series has a point at for the others.</summary>
    internal IReadOnlyList<StackSegment> Segments { get; }

    /// <summary>The upper edge of an area, and the vertices of a line, category by category.</summary>
    /// <remarks>
    /// A category no series has a point at counts as zero, carried as a flag rather than one value a declared
    /// category, for the reason <see cref="SeriesValues"/>' remarks give.
    /// </remarks>
    internal SeriesValues Tops => new([.. Segments.Select(static one => (one.Slot, one.To))], _slotCount, _continuous);

    /// <summary>The lower edge of an area.</summary>
    internal SeriesValues Bottoms => new([.. Segments.Select(static one => (one.Slot, one.From))], _slotCount, _continuous);
}

/// <summary>
/// How the series of a stacked plot stand on each other, measured on some forty of Excel's own charts
/// (FS-05 §3.1, §3.2, §3.4).
/// </summary>
/// <remarks>
/// <para>
/// <b>Bars keep two stacks a category and lines and areas one.</b> A positive bar stands on the positive ones
/// before it and a negative one hangs from the negative ones, both from zero, wherever the category axis
/// crosses. A line and an area run on the plain sum of what came before, signs and all.
/// </para>
/// <para>
/// <b>A share is of the category's magnitudes</b> — <c>v / Σ|v|</c>, the same for every family — so a category of
/// mixed signs reaches from its negative share to its positive one, and one that is all zeros plots zeros.
/// </para>
/// <para>
/// <b>The order is the file's</b>, not <c>c:order</c>'s: the first series written is the lowest.
/// </para>
/// </remarks>
internal static class Stacks
{
    /// <summary>The series of one plot, each with the place it has in the stack.</summary>
    /// <param name="series">The plot's series, in document order, with their own values.</param>
    /// <param name="bars">Whether they are bars, which stack the two signs apart.</param>
    /// <param name="percent">Whether each category is shared out as parts of a whole.</param>
    /// <param name="slotCount">How many categories the plot has.</param>
    /// <param name="thinned">Whether some of the categories a line or an area has no point at are left out.</param>
    /// <returns>The same series; one with no cache has no place and stands under nothing.</returns>
    internal static List<PlottedSeries> Of(IReadOnlyList<PlottedSeries> series, bool bars, bool percent, int slotCount, out bool thinned)
    {
        var wholes = new SortedDictionary<int, double>();
        foreach ((int slot, double value) in series.SelectMany(static one => one.Values.Points))
        {
            wholes[slot] = Sum(wholes.GetValueOrDefault(slot), Math.Abs(value));
        }

        // What a line or an area runs through without a point of its own no byte of the file pays for: many series of one
        // point beside one of many would be their product.
        int step = bars ? 1 : (int)Math.Ceiling((double)series.Count * wholes.Count / ChartDefaults.MaxStackVertices);
        thinned = step > 1;

        var above = new Dictionary<int, double>(wholes.Count);
        var below = new Dictionary<int, double>(bars ? wholes.Count : 0);
        var stacked = new List<PlottedSeries>(series.Count);
        foreach (PlottedSeries one in series)
        {
            if (!one.HasCache)
            {
                stacked.Add(one);
                continue;
            }

            var segments = new List<StackSegment>(bars ? one.Values.Points.Count : wholes.Count);
            foreach ((int slot, double value) in bars ? one.Values.Points : OverAll(one.Values.Points, wholes.Keys, step))
            {
                double whole = wholes[slot];
                double part = !percent ? value : whole > 0.0 ? value / whole : 0.0;
                Dictionary<int, double> sums = bars && part < 0.0 ? below : above;
                double from = sums.GetValueOrDefault(slot);
                double to = Sum(from, part);
                sums[slot] = to;
                segments.Add(new StackSegment(slot, from, to));
            }

            stacked.Add(one with { Stack = new SeriesStack(segments, slotCount, continuous: !bars || one.Values.BlanksAreZero) });
        }

        return stacked;
    }

    /// <summary>A series' value at every category any series has one at: a blank counts as nothing, and the line runs on through it.</summary>
    private static IEnumerable<(int Slot, double Value)> OverAll(IReadOnlyList<(int Slot, double Value)> points, IEnumerable<int> slots, int step)
    {
        int at = 0;
        int blanks = 0;
        foreach (int slot in slots)
        {
            if (at < points.Count && points[at].Slot == slot)
            {
                yield return (slot, points[at++].Value);
            }
            else if (blanks++ % step == 0)
            {
                yield return (slot, 0.0);
            }
        }
    }

    /// <summary>A sum held to a finite number: two values at the end of the range are more than a double holds.</summary>
    private static double Sum(double left, double right) => Math.Clamp(left + right, -double.MaxValue, double.MaxValue);
}
