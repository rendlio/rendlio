using System.Text;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Removes the comments from C# source text so a census over that text reads code and not prose.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a census needs one.</b> The source sweeps in this assembly — ADR-001's containment rule
/// in <c>Fs07PdfSharpContainmentTests</c>, FS-07 §10's no-FileStream rule in
/// <c>Fs07DoubleRunGateTests</c> — look for a spelling. In code that spelling is a use; in a
/// comment it is a sentence about the rule, which is exactly what the file next to a rule tends
/// to carry. A sweep over the whole text therefore holds only for as long as every remark avoids
/// the spelling, and it reds on a prose edit with a message that names no rule. Stripping the
/// comments first makes the sweep a statement about code.
/// </para>
/// <para>
/// <b>What it understands, and what it does not.</b> Line comments (<c>//</c>, so <c>///</c> too),
/// block comments, and — because a comment marker inside a literal is not a comment — regular,
/// verbatim, interpolated and raw string literals and character literals, which are copied through
/// whole. Directives and everything else are code and are copied through as well. It is not a
/// lexer for the language; it is exactly enough of one to tell a comment from a literal, and
/// <c>CSharpCommentsTests</c> pins each shape it claims. Interpolation holes are not descended
/// into, so a string literal inside a hole is read as ending the outer literal — which mis-slices
/// the code around it but cannot manufacture or hide a comment.
/// </para>
/// </remarks>
internal static class CSharpComments
{
    /// <summary>Returns <paramref name="source"/> with every comment removed and every literal kept.</summary>
    /// <param name="source">C# source text.</param>
    /// <returns>The same text minus its comments; newlines are kept, so line structure survives.</returns>
    internal static string Strip(string source)
    {
        var code = new StringBuilder(source.Length);
        int at = 0;

        while (at < source.Length)
        {
            char c = source[at];

            if (c == '/' && Peek(source, at + 1) == '/')
            {
                // A line comment ends at the newline, which is kept so line-based readers agree.
                int end = source.IndexOf('\n', at);
                at = end < 0 ? source.Length : end;
                continue;
            }

            if (c == '/' && Peek(source, at + 1) == '*')
            {
                int end = source.IndexOf("*/", at + 2, StringComparison.Ordinal);
                at = end < 0 ? source.Length : end + 2;
                continue;
            }

            if (c == '\'')
            {
                int end = EndOfCharLiteral(source, at);
                code.Append(source, at, end - at);
                at = end;
                continue;
            }

            if (c == '"' || ((c == '@' || c == '$') && StartsStringLiteral(source, at)))
            {
                int end = EndOfStringLiteral(source, at);
                code.Append(source, at, end - at);
                at = end;
                continue;
            }

            code.Append(c);
            at++;
        }

        return code.ToString();
    }

    /// <summary>The character at <paramref name="index"/>, or NUL past the end.</summary>
    private static char Peek(string source, int index) => index < source.Length ? source[index] : '\0';

    /// <summary>
    /// Whether the <c>@</c>/<c>$</c> run starting at <paramref name="at"/> is a string prefix — one
    /// or more of the two, in either order, immediately followed by a quote.
    /// </summary>
    private static bool StartsStringLiteral(string source, int at)
    {
        int index = at;
        while (Peek(source, index) is '@' or '$')
        {
            index++;
        }

        return index > at && Peek(source, index) == '"';
    }

    /// <summary>The index just past the character literal opening at <paramref name="at"/>.</summary>
    private static int EndOfCharLiteral(string source, int at)
    {
        int index = at + 1;
        while (index < source.Length && source[index] != '\'' && source[index] != '\n')
        {
            index += source[index] == '\\' ? 2 : 1;
        }

        return Math.Min(index + 1, source.Length);
    }

    /// <summary>
    /// The index just past the string literal whose prefix (if any) and opening quote start at
    /// <paramref name="at"/>: raw (<c>"""</c>, closed by the same run of quotes), verbatim
    /// (<c>@"</c>, a doubled quote is a quote), or regular (a backslash escapes the next character).
    /// </summary>
    private static int EndOfStringLiteral(string source, int at)
    {
        bool verbatim = false;
        int index = at;
        while (Peek(source, index) is '@' or '$')
        {
            verbatim |= source[index] == '@';
            index++;
        }

        int quotes = 0;
        while (Peek(source, index) == '"')
        {
            quotes++;
            index++;
        }

        if (quotes >= 3)
        {
            // Raw: the literal ends at the first run of exactly as many quotes as opened it, and
            // the language forbids a longer run inside, so the first match is the close.
            string fence = new('"', quotes);
            int end = source.IndexOf(fence, index, StringComparison.Ordinal);
            return end < 0 ? source.Length : end + quotes;
        }

        if (quotes == 2)
        {
            // An empty regular or verbatim string: `""`.
            return index;
        }

        while (index < source.Length)
        {
            char c = source[index];
            if (verbatim)
            {
                if (c != '"')
                {
                    index++;
                    continue;
                }

                if (Peek(source, index + 1) == '"')
                {
                    index += 2;
                    continue;
                }

                return index + 1;
            }

            if (c == '\\')
            {
                index += 2;
                continue;
            }

            if (c == '"' || c == '\n')
            {
                return Math.Min(index + 1, source.Length);
            }

            index++;
        }

        return source.Length;
    }
}
