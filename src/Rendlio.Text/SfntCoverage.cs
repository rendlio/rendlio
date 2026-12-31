namespace Rendlio.Text;

/// <summary>
/// Which characters one font has a glyph for (FS-06 §6.4), kept when the font's file is let go.
/// </summary>
/// <remarks>
/// The search for a missing letter asks this of every font of a folder, and a folder may hold hundreds of
/// megabytes: opening each file again for each letter would take minutes. What is kept are the mapped ranges
/// of the one <c>cmap</c> subtable <see cref="SfntCharacterMap"/> reads, a few kilobytes for each font.
/// </remarks>
internal sealed class SfntCoverage
{
    /// <summary>First and last code point of each range, one after the other, ascending.</summary>
    private readonly int[] _ranges;

    private SfntCoverage(int[] ranges)
    {
        _ranges = ranges;
    }

    /// <summary>
    /// Reads the coverage of one font.
    /// </summary>
    /// <remarks>
    /// <b>A <c>cmap</c> this reader refuses is a font that covers nothing.</b> FS-06 §1 refuses such a file
    /// before it is used; until then it is no font to look for a letter in. That is not silence: the search
    /// goes on to the next font, and §6.7 reports W5004 for whatever ends without a glyph.
    /// </remarks>
    /// <param name="font">The font.</param>
    /// <returns>Its coverage.</returns>
    internal static SfntCoverage Read(SfntFont font)
    {
        try
        {
            return new SfntCoverage(SfntCharacterMap.Read(font).MappedRanges());
        }
        catch (SfntFormatException)
        {
            return new SfntCoverage([]);
        }
    }

    /// <summary>Whether the font has a glyph for a character.</summary>
    /// <param name="codePoint">The character.</param>
    /// <returns><see langword="true"/> when the <c>cmap</c> maps it to a glyph the font has.</returns>
    internal bool Contains(int codePoint)
    {
        int low = 0;
        int high = (_ranges.Length / 2) - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            if (codePoint < _ranges[middle * 2])
            {
                high = middle - 1;
            }
            else if (codePoint > _ranges[(middle * 2) + 1])
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }
}
