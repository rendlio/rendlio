using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The letters that Windows sets by rules of their own: Hebrew, Arabic and its neighbours, the scripts of India, Thai, Lao,
/// Tibetan, Myanmar, Khmer and Mongolian. Excel widens no space in a cell that has one of them (FS-03 §8.2, measured with
/// Hebrew, Arabic and Thai).
/// </summary>
internal static class ComplexScript
{
    /// <summary>Whether a value has such a letter.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for a text with one in any of its runs.</returns>
    internal static bool IsIn(CellValue value) =>
        value is CellValue.Text { Value: RichText text } && text.Runs.Any(static run => IsIn(run.Text));

    /// <summary>Whether a text has such a letter.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for one among its characters.</returns>
    internal static bool IsIn(string text) => text.Any(Has);

    private static bool Has(char letter) => letter
        is (>= '\u0590' and <= '\u109F')
        or (>= '\u1780' and <= '\u18AF')
        or (>= '\uFB1D' and <= '\uFDFF')
        or (>= '\uFE70' and <= '\uFEFC');
}
