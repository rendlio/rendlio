namespace Rendlio.Layout;

/// <summary>
/// The pattern Excel reads in a text it searches for: <c>*</c> stands for any run of characters,
/// <c>?</c> for one, and <c>~</c> before either makes it an ordinary character.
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
    /// <param name="anywhere">Whether a part of the text is enough.</param>
    /// <returns>Whether it does.</returns>
    /// <remarks>
    /// One <c>*</c> at a time is given up a character and tried again, and never an earlier one: a later
    /// star can take whatever an earlier one could. So the work is the product of the two lengths at most.
    /// </remarks>
    internal static bool Matches(string text, string pattern, bool anywhere)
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

    /// <summary>Whether the pattern's next element takes one character of the text; moves past it when so.</summary>
    private static bool Takes(string text, int at, string pattern, ref int on)
    {
        if (pattern[on] == '?')
        {
            on++;
            return true;
        }

        int literal = pattern[on] == '~' && on + 1 < pattern.Length && pattern[on + 1] is '*' or '?' or '~' ? on + 1 : on;
        if (string.Compare(text, at, pattern, literal, 1, CfTextFold.Comparison) != 0)
        {
            return false;
        }

        on = literal + 1;
        return true;
    }
}
