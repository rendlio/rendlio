using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Rendlio.Cli;

/// <summary>
/// A JSON Schema <c>pattern</c> — an ECMA-262 regular expression — as a .NET pattern of the same
/// meaning, or a refusal saying which construct's two meanings are not the same.
/// </summary>
/// <remarks>
/// <para><b>Why a translation and not the string itself.</b> JSON Schema 2020-12 §6.3.3 defines
/// <c>pattern</c> against the <b>ECMA-262</b> dialect, and .NET's engine is a different one. The
/// difference that matters here is the anchor: ECMA-262's <c>$</c> matches only at the end of the
/// input, .NET's matches there <em>or immediately before a trailing line feed</em>. So
/// <c>^[A-Za-z0-9][A-Za-z0-9._-]*$</c> — the shipped schema's rule on a profile's <c>name</c> —
/// handed to .NET as written admits <c>"acme\n"</c>, and FS-10 §7.1's canonical id, which is that
/// name followed by <c>@</c> and a digest, comes out of the run as a two-line value. A conforming
/// reader of the same schema refuses the document.</para>
/// <para><b>What it does.</b> <c>^</c> and <c>$</c> become <c>\A</c> and <c>\z</c>, which are .NET's
/// spellings of ECMA-262's meaning; <c>.</c> becomes the class of everything but the four line
/// terminators ECMA-262 excludes, where .NET excludes one; and a <c>[</c> inside a character class
/// becomes the literal ECMA-262 reads it as, where .NET would read <c>-[</c> as class subtraction.
/// Everything else is emitted unchanged, because it means the same thing in both.</para>
/// <para><b>What it refuses, and why refusing is the point.</b> A construct whose two readings
/// differ and that is not translated above — <c>\d</c>, <c>\w</c>, <c>\s</c> and their negations,
/// <c>\b</c>, <c>\p{…}</c>, a back-reference, a look-around, an inline option, an empty class — is
/// not approximated: <see cref="RegionalProfileSchema.Parse"/> turns the refusal into a broken
/// build, the same treatment it gives a keyword nothing implements. The alternative is a rule
/// enforced in a dialect the document does not declare, which is a second copy of the rule that
/// drifts invisibly, since both halves look right on their own. A schema that needs one of them
/// should gain the translation here in the same commit.</para>
/// <para><b>Flags.</b> A JSON Schema <c>pattern</c> carries none, so the translation targets
/// ECMA-262 with no <c>u</c>, <c>i</c>, <c>m</c> or <c>s</c> flag: matching is over UTF-16 code
/// units, the search is unanchored (<see cref="System.Text.RegularExpressions.Regex.IsMatch(string)"/>'s
/// own semantics, and JSON Schema's), and <c>^</c>/<c>$</c> are input anchors rather than line
/// anchors.</para>
/// </remarks>
internal static class EcmaPattern
{
    /// <summary>
    /// What ECMA-262's <c>.</c> matches with no <c>s</c> flag: any code unit but its four line
    /// terminators. .NET's <c>.</c> excludes only the first of them.
    /// </summary>
    private const string AnyButLineTerminator = @"[^\n\r\u2028\u2029]";

    /// <summary>Escapes both dialects read as the escaped character itself.</summary>
    private const string IdentityEscapes = @"^$.|?*+()[]{}/-\";

    /// <summary>Single-character escapes both dialects give the same control character.</summary>
    private const string ControlEscapes = "nrtfv";

    /// <summary>
    /// Translates an ECMA-262 pattern into a .NET pattern that matches exactly the same inputs.
    /// </summary>
    /// <param name="ecma">The pattern as the schema spells it.</param>
    /// <param name="dotnet">The translated pattern, when one exists.</param>
    /// <param name="why">
    /// Why no translation exists — a clause completing "states a 'pattern' …", naming the construct
    /// and its offset.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="dotnet"/> holds a pattern of the same meaning;
    /// <see langword="false"/> when a construct's two readings differ and this type does not
    /// reconcile them.
    /// </returns>
    /// <remarks>
    /// A syntax error is not this method's business: a pattern neither dialect accepts is left to
    /// <see cref="System.Text.RegularExpressions.Regex"/>'s own parser, which says what is wrong with
    /// it far better than a scan could. What is refused here is only the pattern both parsers accept
    /// and read differently — the case nothing downstream can notice.
    /// </remarks>
    internal static bool TryTranslate(
        string ecma,
        [NotNullWhen(true)] out string? dotnet,
        [NotNullWhen(false)] out string? why)
    {
        var translated = new StringBuilder(ecma.Length + AnyButLineTerminator.Length);
        int i = 0;

        while (i < ecma.Length)
        {
            switch (ecma[i])
            {
                case '^':
                    translated.Append(@"\A");
                    i++;
                    break;

                case '$':
                    translated.Append(@"\z");
                    i++;
                    break;

                case '.':
                    translated.Append(AnyButLineTerminator);
                    i++;
                    break;

                case '\\':
                    if (!Escape(ecma, ref i, translated, out why))
                    {
                        dotnet = null;
                        return false;
                    }

                    break;

                case '[':
                    if (!Class(ecma, ref i, translated, out why))
                    {
                        dotnet = null;
                        return false;
                    }

                    break;

                case '(':
                    if (!Group(ecma, ref i, translated, out why))
                    {
                        dotnet = null;
                        return false;
                    }

                    break;

                default:
                    // Literals, alternation, quantifiers and ')' all mean the same in both dialects.
                    translated.Append(ecma[i]);
                    i++;
                    break;
            }
        }

        dotnet = translated.ToString();
        why = null;
        return true;
    }

    /// <summary>Translates one escape sequence, inside a character class or outside one.</summary>
    private static bool Escape(string ecma, ref int i, StringBuilder translated, [NotNullWhen(false)] out string? why)
    {
        if (i + 1 >= ecma.Length)
        {
            why = Untranslatable("a trailing '\\' with nothing after it", i);
            return false;
        }

        char escaped = ecma[i + 1];

        if (IdentityEscapes.AsSpan().Contains(escaped) || ControlEscapes.AsSpan().Contains(escaped))
        {
            translated.Append('\\').Append(escaped);
            i += 2;
            why = null;
            return true;
        }

        if (escaped is 'x' or 'u')
        {
            int digits = escaped == 'x' ? 2 : 4;

            if (i + 2 + digits > ecma.Length || !Hexadecimal(ecma.AsSpan(i + 2, digits)))
            {
                why = Untranslatable($"'\\{escaped}' without the {Count(digits)} hexadecimal digits it takes", i);
                return false;
            }

            translated.Append(ecma.AsSpan(i, 2 + digits));
            i += 2 + digits;
            why = null;
            return true;
        }

        why = Untranslatable(
            escaped switch
            {
                'd' or 'D' or 'w' or 'W' or 's' or 'S' or 'b' or 'B' =>
                    $"'\\{escaped}', a class ECMA-262 defines over a fixed set of characters and "
                        + ".NET over Unicode categories, so the same rule would admit different values",
                'p' or 'P' or 'k' or 'A' or 'Z' or 'z' or 'G' =>
                    $"'\\{escaped}', a .NET construct ECMA-262 states no meaning for",
                >= '0' and <= '9' =>
                    $"'\\{escaped}', a back-reference this type does not translate",
                _ => $"'\\{escaped}', an escape this type does not translate",
            },
            i);

        return false;
    }

    /// <summary>Translates a character class, from its <c>[</c> to its <c>]</c>.</summary>
    private static bool Class(string ecma, ref int i, StringBuilder translated, [NotNullWhen(false)] out string? why)
    {
        int opened = i;

        translated.Append('[');
        i++;

        if (i < ecma.Length && ecma[i] == '^')
        {
            translated.Append('^');
            i++;
        }

        if (i < ecma.Length && ecma[i] == ']')
        {
            // ECMA-262 reads '[]' as a class that matches nothing and '[^]' as one that matches
            // anything; .NET's parser reads neither and would not compile the pattern at all.
            why = Untranslatable("an empty character class, which ECMA-262 admits and .NET does not", opened);
            return false;
        }

        while (i < ecma.Length && ecma[i] != ']')
        {
            if (ecma[i] == '\\')
            {
                if (!Escape(ecma, ref i, translated, out why))
                {
                    return false;
                }

                continue;
            }

            if (ecma[i] == '[')
            {
                // ECMA-262 reads a '[' inside a class as the character itself. .NET reads '-[' as
                // class subtraction, so the literal has to be spelled as one.
                translated.Append(@"\[");
                i++;
                continue;
            }

            translated.Append(ecma[i]);
            i++;
        }

        if (i >= ecma.Length)
        {
            why = Untranslatable("a character class that is never closed", opened);
            return false;
        }

        translated.Append(']');
        i++;
        why = null;
        return true;
    }

    /// <summary>Translates a group's opening, which is where the two dialects part company.</summary>
    private static bool Group(string ecma, ref int i, StringBuilder translated, [NotNullWhen(false)] out string? why)
    {
        if (i + 1 < ecma.Length && ecma[i + 1] == '?')
        {
            if (i + 2 < ecma.Length && ecma[i + 2] == ':')
            {
                translated.Append("(?:");
                i += 3;
                why = null;
                return true;
            }

            why = Untranslatable(
                "a '(?' group this type does not translate — a look-around, an inline option, a "
                    + "named group or an atomic group, where only a plain group and a non-capturing "
                    + "'(?:' group read the same in both dialects",
                i);

            return false;
        }

        translated.Append('(');
        i++;
        why = null;
        return true;
    }

    private static bool Hexadecimal(ReadOnlySpan<char> digits)
    {
        foreach (char digit in digits)
        {
            if (!char.IsAsciiHexDigit(digit))
            {
                return false;
            }
        }

        return true;
    }

    private static string Count(int digits) => digits.ToString(CultureInfo.InvariantCulture);

    private static string Untranslatable(string what, int offset) =>
        "this type cannot enforce in the dialect the schema declares — it states "
            + what + ", at offset " + offset.ToString(CultureInfo.InvariantCulture)
            + ". JSON Schema defines 'pattern' against ECMA-262 (2020-12 §6.3.3), so the rule is "
            + "translated into a .NET pattern of the same meaning rather than handed to .NET as "
            + "written; translate it in EcmaPattern, or take it out of the schema — a rule enforced "
            + "in another dialect is a second copy of that rule, and the drift is invisible because "
            + "both halves look right on their own";
}
