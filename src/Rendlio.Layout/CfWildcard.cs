using System.Text;

namespace Rendlio.Layout;

/// <summary>
/// The pattern Excel reads in a text it searches for: <c>*</c> stands for any run of characters,
/// <c>?</c> for one, and <c>~</c> before any of the three makes it an ordinary character.
/// </summary>
/// <remarks>
/// Two of FS-04's rules search with a text of the file's: §5.2's <c>containsText</c>, whose formula is a
/// <c>SEARCH</c>, and §5.4's duplicates, which take each cell for a pattern. Characters are compared
/// through <see cref="CfTextFold"/>'s fold.
/// </remarks>
internal static class CfWildcard
{
    /// <summary>Whether a text means anything but itself.</summary>
    /// <param name="text">The text searched for.</param>
    /// <returns>Whether it holds one of the three characters.</returns>
    internal static bool IsPattern(string text) => text.AsSpan().IndexOfAny('*', '?', '~') >= 0;

    /// <summary>Whether a pattern describes a whole text, or a part of it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="pattern">The pattern.</param>
    /// <param name="anywhere">Whether a part of the text is enough, as in a <c>SEARCH</c>.</param>
    /// <param name="steps">Raised by the characters that were compared.</param>
    /// <param name="most">Where <paramref name="steps"/> ends the comparison.</param>
    /// <returns>Whether it does; not, when <paramref name="most"/> came first.</returns>
    /// <remarks>
    /// One <c>*</c> at a time is given up a character and tried again, and never an earlier one: a later
    /// star can take whatever an earlier one could. So the work is the product of the two lengths at most,
    /// which is a thousand million for the longest two a file can state.
    /// </remarks>
    internal static bool Matches(string text, string pattern, bool anywhere, ref long steps, long most = long.MaxValue)
    {
        int at = 0;
        int on = 0;
        int star = anywhere ? 0 : -1;
        int resume = 0;

        while (at < text.Length)
        {
            if (anywhere && on == pattern.Length)
            {
                return true;
            }

            if (++steps > most)
            {
                return false;
            }

            if (on < pattern.Length && pattern[on] == '*')
            {
                star = ++on;
                resume = at;
                continue;
            }

            int next = on;
            if (on < pattern.Length && Takes(text, at, pattern, ref next))
            {
                at++;
                on = next;
            }
            else if (star >= 0)
            {
                on = star;
                at = ++resume;
            }
            else
            {
                return false;
            }
        }

        while (on < pattern.Length && pattern[on] == '*')
        {
            on++;
        }

        return on == pattern.Length;
    }

    /// <summary>A needle as a <c>SEARCH</c> reads it: without the tildes that make nothing ordinary.</summary>
    /// <param name="pattern">The needle as the formula states it.</param>
    /// <returns>The needle to look for.</returns>
    /// <remarks>
    /// In a <c>SEARCH</c> a <c>~</c> before any character but the three, or at the end, is not there at all:
    /// <c>A~L</c> finds <c>AL</c>, and <c>~</c> alone finds every text. In a <c>COUNTIF</c>, which is what
    /// the duplicates ask, it is a character like any other (both measured). Done once for a rule and not
    /// at each of its cells.
    /// </remarks>
    internal static string Searched(string pattern)
    {
        if (!pattern.Contains('~', StringComparison.Ordinal))
        {
            return pattern;
        }

        var kept = new StringBuilder(pattern.Length);
        for (int at = 0; at < pattern.Length; at++)
        {
            if (Escapes(pattern, at))
            {
                kept.Append(pattern, at++, 2);
            }
            else if (pattern[at] != '~')
            {
                kept.Append(pattern[at]);
            }
        }

        return kept.ToString();
    }

    /// <summary>Whether a tilde stands there, before one of the three characters.</summary>
    private static bool Escapes(string pattern, int at) =>
        pattern[at] == '~' && at + 1 < pattern.Length && pattern[at + 1] is '*' or '?' or '~';

    /// <summary>Whether the pattern's next element takes one character of the text; moves past it when so.</summary>
    private static bool Takes(string text, int at, string pattern, ref int on)
    {
        if (pattern[on] == '?')
        {
            on++;
            return true;
        }

        int literal = Escapes(pattern, on) ? on + 1 : on;
        if (!Same(text[at], pattern[literal]) && string.Compare(text, at, pattern, literal, 1, CfTextFold.Comparison) != 0)
        {
            return false;
        }

        on = literal + 1;
        return true;
    }

    /// <summary>What <see cref="CfTextFold"/> says of most characters without being asked: a step is taken often.</summary>
    private static bool Same(char one, char other) =>
        one == other || (char.IsAsciiLetter(one) && (one ^ other) == 0x20);
}
