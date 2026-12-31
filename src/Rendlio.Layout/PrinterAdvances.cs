using System.Globalization;

namespace Rendlio.Layout;

/// <summary>
/// Where the advances of a font on the printer are not its design value rounded to a pixel: a line <c>printer</c> of
/// <c>spec/fonts/excel-line-metrics.txt</c>.
/// </summary>
/// <remarks>
/// Excel counts and sets text with the advances Windows gives it for the em in whole pixels. A font may bring them in
/// tables of its own or make them by its hinting. In Excel's PDF 153,902 of 153,908 characters stand as these numbers say,
/// in 26 faces at 32 sizes, where rounding alone has 110,964 (31 December 2026, Excel 16.0.20625).
/// </remarks>
/// <param name="widerPx">
/// What every character is wider by at any size: 1 for the bold of a family without a bold face, which Windows makes by
/// thickening the letters, else 0.
/// </param>
/// <param name="differences">
/// Each em in pixels, a blank, and pairs of a character and how far it is beside that: the letter M is not at all, N one
/// pixel more, L one less. A tab stands between two ems.
/// </param>
internal sealed class PrinterAdvances(int widerPx, string differences)
{
    /// <summary>The largest em the table states, 30 pt. Beyond, rounding is right but for a pixel or two in one letter of forty.</summary>
    private const int LargestEmPx = 254;

    private const int Characters = 95;

    private readonly Lazy<sbyte[]> _offPx = new(() => Read(differences));

    /// <summary>What every character is wider by, in pixels.</summary>
    internal int WiderPx { get; } = widerPx;

    /// <summary>How far one character is from the rounded design value and <see cref="WiderPx"/>.</summary>
    /// <param name="character">The character, counted from U+0020.</param>
    /// <param name="emPx">The em in pixels; at least 1.</param>
    /// <returns>The difference in pixels.</returns>
    internal int OffPx(int character, int emPx)
    {
        sbyte[] off = _offPx.Value;
        return off.Length == 0 || emPx > LargestEmPx ? 0 : off[(emPx * Characters) + character];
    }

    private static sbyte[] Read(string differences)
    {
        if (differences.Length == 0)
        {
            return [];
        }

        sbyte[] off = new sbyte[(LargestEmPx + 1) * Characters];
        foreach (string em in differences.Split('\t'))
        {
            int blank = em.IndexOf(' ', StringComparison.Ordinal);
            int row = int.Parse(em.AsSpan(0, blank), NumberStyles.None, CultureInfo.InvariantCulture) * Characters;
            for (int at = blank + 1; at < em.Length; at += 2)
            {
                off[row + em[at] - ' '] = (sbyte)(em[at + 1] - 'M');
            }
        }

        return off;
    }
}
