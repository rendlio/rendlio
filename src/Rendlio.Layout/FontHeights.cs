using System.Globalization;

namespace Rendlio.Layout;

/// <summary>
/// Where the heights of a font are not its design values rounded to a pixel: a line <c>heights</c> of
/// <c>spec/fonts/excel-line-metrics.txt</c>.
/// </summary>
/// <remarks>
/// A font may state them for every em by itself, in a table <c>VDMX</c>, and Windows then gives those. In Gill Sans MT they
/// are a fifth more than the design: an empty row at 11 pt has 138 printer pixels, where the design makes 114.
/// </remarks>
/// <param name="ascents">How far the ascent is from it, a number for each em from <see cref="SmallestEmPx"/> on; empty where it never is.</param>
/// <param name="descents">The same of the descent.</param>
/// <param name="leadings">The same of the external leading.</param>
internal sealed class FontHeights(string ascents, string descents, string leadings)
{
    /// <summary>The smallest em the table states, 1 pt.</summary>
    private const int SmallestEmPx = 8;

    private readonly Lazy<sbyte[][]> _offPx = new(() => [Read(ascents), Read(descents), Read(leadings)]);

    /// <summary>How far the three are from the rounded design values.</summary>
    /// <param name="emPx">The em in pixels.</param>
    /// <returns>The differences in pixels; none for an em that the table does not state.</returns>
    internal (int Ascent, int Descent, int Leading) OffPx(int emPx)
    {
        sbyte[][] off = _offPx.Value;
        return (At(off[0]), At(off[1]), At(off[2]));

        int At(sbyte[] row) => emPx >= SmallestEmPx && emPx - SmallestEmPx < row.Length ? row[emPx - SmallestEmPx] : 0;
    }

    private static sbyte[] Read(string row) => row.Length == 0
        ? []
        : [.. row.Split(' ').Select(static px => sbyte.Parse(px, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture))];
}
