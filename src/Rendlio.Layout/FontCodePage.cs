using System.Text;

namespace Rendlio.Layout;

/// <summary>
/// Which letters are in the code page of a font's <c>charset</c>. Excel still prints slanted text letter by letter in that
/// code page, and what is not in it stands level (FS-03 §8.6, measured); this engine turns it like the rest and says so.
/// </summary>
internal static class FontCodePage
{
    /// <summary>
    /// The code page of a font that names no <c>charset</c>, or the two that stand for none: the one of a Western Windows, on
    /// which all of Excel's pages here were printed.
    /// </summary>
    private const int Western = 1252;

    /// <summary>Whether a run of slanted text has letters that Excel prints level.</summary>
    /// <param name="text">The run. One with a letter of a <see cref="ComplexScript"/> is turned as a whole (measured).</param>
    /// <param name="charset"><c>charset/@val</c> of its font.</param>
    /// <returns>
    /// <see langword="false"/> also for the East Asian sets, whose fonts decide it by what they hold: nothing is known of them.
    /// </returns>
    internal static bool Lacks(string text, int? charset)
    {
        if (Ascii.IsValid(text) || ComplexScript.IsIn(text) || PageOf(charset) is not int page)
        {
            return false;
        }

        Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(
            page, new EncoderReplacementFallback(string.Empty), DecoderFallback.ReplacementFallback)!;
        return encoding.GetByteCount(text) < text.Length;
    }

    private static int? PageOf(int? charset) => charset switch
    {
        null or 0 or 1 => Western,
        161 => 1253,
        162 => 1254,
        163 => 1258,
        177 => 1255,
        178 => 1256,
        186 => 1257,
        204 => 1251,
        222 => 874,
        238 => 1250,
        _ => null,
    };
}
