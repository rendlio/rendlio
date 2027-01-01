using System.Text;

namespace Rendlio.Layout;

/// <summary>
/// The letters of Chinese, Japanese and Korean. Stacked text with one of them is read from the right, column by column
/// (FS-03 §8.6, measured).
/// </summary>
internal static class EastAsian
{
    /// <summary>Whether a text has such a letter.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for one among its characters.</returns>
    internal static bool IsIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (Rune letter in text.EnumerateRunes())
        {
            if (Has(letter.Value))
            {
                return true;
            }
        }

        return false;
    }

    // Asked of Excel: the small blocks letter by letter, of the two long ones, the ideographs and the Korean syllables, the
    // ends and what stands beside them. Its table is not Unicode's: the rare ideographs of the extensions, the radicals, Yi
    // and the currency signs of full width are not in it.
    private static bool Has(int letter) => letter
        is (>= 0x1100 and <= 0x1159)
        or (>= 0x3000 and <= 0x309E)
        or (>= 0x30A0 and <= 0x30FE)
        or (>= 0x3100 and <= 0x312C)
        or (>= 0x3130 and <= 0x318E)
        or (>= 0x3190 and <= 0x319F)
        or (>= 0x3200 and <= 0x32FE)
        or (>= 0x3300 and <= 0x33FE)
        or (>= 0x4E00 and <= 0x9FFF)
        or (>= 0xAC00 and <= 0xD7FF)
        or (>= 0xF900 and <= 0xFAFF)
        or (>= 0xFE30 and <= 0xFE48)
        or (>= 0xFF01 and <= 0xFF5E)
        or (>= 0xFF61 and <= 0xFFDF);
}
