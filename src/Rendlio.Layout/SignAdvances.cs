using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;

namespace Rendlio.Layout;

/// <summary>
/// How wide the characters beside ASCII are in a font: a line <c>signs</c> of <c>spec/fonts/excel-line-metrics.txt</c>.
/// </summary>
/// <remarks>
/// Excel takes them from the font the cell names, when that font has them. The face that stands in for it can be far off:
/// the dash of Aptos Narrow is a sixth narrower than Carlito's. Of 54 texts of such characters in six fonts Excel divides
/// every one where these numbers say (1 January 2027, Excel 16.0.20625). They are read when a text asks for the first.
/// </remarks>
/// <param name="characters">The characters the line states, in order.</param>
/// <param name="like">Every other letter with the one it is as wide as: <c>é</c> with <c>e</c>.</param>
/// <param name="advances">The design advances of <paramref name="characters"/>, 0 for one the font does not have.</param>
/// <param name="others">The letters that are not as wide as <paramref name="like"/> says, each with its advance.</param>
internal sealed class SignAdvances(ImmutableArray<int> characters, IReadOnlyDictionary<int, int> like, string advances, string others)
{
    private readonly Lazy<FrozenDictionary<int, int>> _own = new(() => Read(characters, advances, others));

    /// <summary>The advance of one character.</summary>
    /// <param name="codePoint">The character, outside ASCII.</param>
    /// <returns>Its advance, or <see langword="null"/> for a character the table does not hold.</returns>
    internal SignAdvance? Of(int codePoint)
    {
        if (_own.Value.TryGetValue(codePoint, out int design))
        {
            return new SignAdvance(design, Like: null);
        }

        return !like.TryGetValue(codePoint, out int letter) ? null
            : _own.Value.TryGetValue(letter, out design) ? new SignAdvance(design, Like: null)
            : new SignAdvance(-1, letter);
    }

    /// <summary>A list of code points and ranges.</summary>
    /// <param name="text">Each in hexadecimal digits, a range with a hyphen, a blank between two.</param>
    /// <returns>The characters, in order.</returns>
    internal static ImmutableArray<int> Characters(string text) =>
    [
        .. text.Split(' ').SelectMany(static span =>
        {
            string[] ends = span.Split('-');
            int first = CodePoint(ends[0]);
            return Enumerable.Range(first, CodePoint(ends[^1]) - first + 1);
        }),
    ];

    /// <summary>One code point.</summary>
    /// <param name="text">Its hexadecimal digits.</param>
    /// <returns>The code point.</returns>
    internal static int CodePoint(string text) => int.Parse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

    private static FrozenDictionary<int, int> Read(ImmutableArray<int> characters, string advances, string others)
    {
        string[] widths = advances.Split(' ');
        if (widths.Length != characters.Length)
        {
            throw new InvalidOperationException("excel-line-metrics.txt states signs that are not one advance per character.");
        }

        Dictionary<int, int> own = new(widths.Length);
        for (int at = 0; at < widths.Length; at++)
        {
            own.Add(characters[at], int.Parse(widths[at], NumberStyles.None, CultureInfo.InvariantCulture));
        }

        string[] pairs = others.Length == 0 ? [] : others.Split(' ');
        for (int at = 0; at < pairs.Length; at += 2)
        {
            own.Add(CodePoint(pairs[at]), int.Parse(pairs[at + 1], NumberStyles.None, CultureInfo.InvariantCulture));
        }

        return own.ToFrozenDictionary();
    }
}

/// <summary>The advance of one character outside ASCII.</summary>
/// <param name="Design">In 1/2048 em; 0 for a character the font does not have.</param>
/// <param name="Like">The character of ASCII it is as wide as, whose advance counts in its place, or <see langword="null"/>.</param>
internal readonly record struct SignAdvance(int Design, int? Like);
