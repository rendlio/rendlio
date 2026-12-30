using System.Globalization;

namespace Rendlio.Layout;

/// <summary>
/// The number a text stands for when Excel compares it with one: FS-04 §5.4's duplicates.
/// </summary>
/// <remarks>
/// Measured (build 16.0.20625, English settings): <c>1.0</c>, <c>01</c>, <c>-0</c>, <c>1e0</c>,
/// <c>50%</c>, <c>1,000</c>, <c>$1</c> and <c>(5)</c> are each a duplicate of the number they write.
/// A date is one too, <c>1/1/2024</c> of 45292; that one is not read here, because how a date is written
/// depends on the settings of the computer that opens the file (FS-04 Open 17).
/// </remarks>
internal static class CfNumberText
{
    /// <summary>Reads a text as Excel would type it into a cell.</summary>
    /// <param name="text">The cell's text.</param>
    /// <returns>The number, or <see langword="null"/> for a text that is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    internal static double? Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        ReadOnlySpan<char> rest = text.AsSpan().Trim(' ');
        bool negative = rest.Length > 1 && rest[0] == '(' && rest[^1] == ')';
        if (negative)
        {
            rest = rest[1..^1];
        }

        bool percent = rest.Length > 0 && rest[^1] == '%';
        if (percent)
        {
            rest = rest[..^1];
        }

        if (rest.Length > 0 && rest[0] == '-' && !negative)
        {
            negative = true;
            rest = rest[1..];
        }
        else if (rest.Length > 0 && rest[0] == '+')
        {
            rest = rest[1..];
        }

        if (rest.Length > 0 && rest[0] == '$')
        {
            rest = rest[1..];
        }

        const NumberStyles digits = NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent | NumberStyles.AllowThousands;
        if (!Grouped(rest)
            || !double.TryParse(rest, digits, CultureInfo.InvariantCulture, out double number)
            || !double.IsFinite(number))
        {
            return null;
        }

        number = percent ? number / 100d : number;

        // Never the negative zero: it has a key of its own under §5.4's fifteen digits.
        return number == 0d ? 0d : negative ? -number : number;
    }

    /// <summary>Whether the text begins with a digit or a point, and its commas stand before groups of three.</summary>
    private static bool Grouped(ReadOnlySpan<char> text)
    {
        if (text.Length == 0 || (!char.IsAsciiDigit(text[0]) && text[0] != '.'))
        {
            return false;
        }

        int end = text.IndexOfAnyExceptInRange('0', '9') is int first and >= 0 ? first : text.Length;
        if (end == text.Length || text[end] != ',')
        {
            return text.IndexOf(',') < 0;
        }

        int at = end;
        while (at < text.Length && text[at] == ',')
        {
            if (at + 3 >= text.Length || text.Slice(at + 1, 3).IndexOfAnyExceptInRange('0', '9') >= 0)
            {
                return false;
            }

            at += 4;
        }

        return end <= 3 && (at == text.Length || !char.IsAsciiDigit(text[at])) && text[at..].IndexOf(',') < 0;
    }
}
