namespace Rendlio.Layout;

/// <summary>FS-03 §5.3: the repeated rows or columns of a sheet, as the search for the scale counts them.</summary>
/// <remarks>
/// <b>All of them count, also where no page repeats them.</b> Titles that reach the last printed column, or that lie
/// behind the print area, shrink the sheet in Excel too (measured). So they are the sheet's and not an area's, and
/// equal ones are counted together: there can be a million rows of them, for each of thousands of areas.
/// </remarks>
internal sealed class FitTitles
{
    private readonly (int LengthPx, long Count)[] _lengths;

    /// <summary>The titles of one axis.</summary>
    /// <param name="last">The last of them, 1-based.</param>
    /// <param name="lengths">The width or height at 100 %, in points, and how many entries have it. Hidden ones have none.</param>
    internal FitTitles(int last, IEnumerable<(double LengthPt, long Count)> lengths)
    {
        ArgumentNullException.ThrowIfNull(lengths);
        Last = last;
        _lengths =
        [
            .. lengths
                .GroupBy(static one => PaginationAxis.Px(one.LengthPt), static one => one.Count)
                .Where(static equal => equal.Key > 0)
                .Select(static equal => (equal.Key, equal.Sum())),
        ];
    }

    /// <summary>A sheet that repeats nothing on this axis, or leaves the axis free.</summary>
    internal static FitTitles None { get; } = new(0, []);

    /// <summary>The last repeated row or column; 0 where there is none.</summary>
    internal int Last { get; }

    /// <summary>What all of them take at a scale, in printer pixels.</summary>
    /// <param name="scalePercent">The scale.</param>
    /// <returns>The sum of the scaled lengths, each a whole number of pixels.</returns>
    internal double Px(int scalePercent) =>
        _lengths.Sum(one => (double)PrintedGrid.ScaledPx(one.LengthPx, scalePercent) * one.Count);
}
