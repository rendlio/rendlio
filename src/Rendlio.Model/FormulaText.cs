namespace Rendlio.Model;

/// <summary>
/// Which characters of a formula are the formula, and which only stand in a text or a name. Nothing is
/// calculated here; the reader and the layout both ask, so that they cannot differ about one formula.
/// </summary>
public static class FormulaText
{
    private const string Hyperlink = "HYPERLINK";

    /// <summary>Whether a formula calls Excel's function <c>HYPERLINK</c> (FS-01 §4.8).</summary>
    /// <param name="formula">The formula or a part of it.</param>
    /// <returns>
    /// True for the name with its opening parenthesis, in any case. The word in a text, in the name of a sheet,
    /// a column or a function that only ends in it, or as a name by itself is no call.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    public static bool CallsHyperlink(string formula)
    {
        ArgumentNullException.ThrowIfNull(formula);

        // Almost no formula has the word at all, and a sheet can have a million of them.
        return formula.Contains(Hyperlink, StringComparison.OrdinalIgnoreCase)
            && Outside(formula).Any(one => one.Character == '(' && EndsInTheName(formula.AsSpan(0, one.At)));
    }

    /// <summary>
    /// The characters outside of a text in quotation marks, a sheet name in apostrophes and a column name in
    /// square brackets, each with its place.
    /// </summary>
    /// <param name="formula">The formula or a part of it.</param>
    /// <returns>The characters, in order.</returns>
    /// <remarks>
    /// A doubled mark inside a text or a sheet name ends it and begins the next one, which comes to the same.
    /// Between square brackets there are no texts: <c>Table1[[#This Row],[URL]]</c> nests them, and an apostrophe
    /// takes its meaning from the character behind it, as in <c>Table1[Price '[EUR']]</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    public static IEnumerable<(char Character, int At)> Outside(string formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return Walk(formula);

        static IEnumerable<(char Character, int At)> Walk(string formula)
        {
            char quote = '\0';
            int brackets = 0;
            for (int at = 0; at < formula.Length; at++)
            {
                char character = formula[at];
                if (quote != '\0')
                {
                    quote = character == quote ? '\0' : quote;
                }
                else if (brackets > 0)
                {
                    at += character == '\'' ? 1 : 0;
                    brackets += character switch { '[' => 1, ']' => -1, _ => 0 };
                }
                else if (character is '"' or '\'')
                {
                    quote = character;
                }
                else if (character == '[')
                {
                    brackets = 1;
                }
                else
                {
                    yield return (character, at);
                }
            }
        }
    }

    // MYHYPERLINK( and X.HYPERLINK( are other functions.
    private static bool EndsInTheName(ReadOnlySpan<char> before) =>
        before.EndsWith(Hyperlink, StringComparison.OrdinalIgnoreCase)
        && (before.Length == Hyperlink.Length
            || (before[^(Hyperlink.Length + 1)] is not ('_' or '.' or '\\')
                && !char.IsLetterOrDigit(before[^(Hyperlink.Length + 1)])));
}
