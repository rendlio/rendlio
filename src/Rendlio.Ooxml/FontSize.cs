using System.Globalization;

namespace Rendlio.Ooxml;

/// <summary>
/// The sizes a font can have in Excel: whole twentieths of a point, from 1 pt to 409.55 pt.
/// </summary>
/// <remarks>
/// Measured with Excel 16.0.20625 on 30 December 2026 (FS-01 §6.4). A font of the style part outside that
/// range is a file Excel refuses. A run of a cell's text outside it is not: Excel draws the run at the nearest
/// size it has, and at 1 pt where the twentieths no longer fit in 32 bits.
/// </remarks>
internal static class FontSize
{
    private const double SmallestPt = 1.0;
    private const double LargestPt = 409.55;
    private const double UnitsPerPoint = 20.0;
    private const double LargestUnits = 8191.0;

    /// <summary>Reads the size of a <c>font</c> of the style part.</summary>
    /// <param name="value">The attribute's text.</param>
    /// <param name="points">The size.</param>
    /// <returns>Whether it is a size a font can have.</returns>
    internal static bool TryReadRecord(string value, out double points)
    {
        // In whole units, as Excel counts: 409.58 is 409.55 to it, and 409.6 is refused.
        bool read = TryRead(value, out double stated)
            && Math.Floor(stated * UnitsPerPoint) is >= UnitsPerPoint and <= LargestUnits;
        points = read ? Math.Min(stated, LargestPt) : 0.0;
        return read;
    }

    /// <summary>Reads the size of a run of a cell's text.</summary>
    /// <param name="value">The attribute's text.</param>
    /// <param name="points">The size Excel draws the run at.</param>
    /// <returns>Whether the text is a size at all: a finite number above zero.</returns>
    internal static bool TryReadRun(string value, out double points)
    {
        bool read = TryRead(value, out double stated);
        points = !read ? 0.0
            : stated * UnitsPerPoint > int.MaxValue ? SmallestPt
            : Math.Clamp(stated, SmallestPt, LargestPt);
        return read;
    }

    private static bool TryRead(string value, out double points) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out points)
        && double.IsFinite(points)
        && points > 0;
}
