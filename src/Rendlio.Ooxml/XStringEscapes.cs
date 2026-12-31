using System.Text;

namespace Rendlio.Ooxml;

/// <summary>
/// Decodes the <c>_xHHHH_</c> escapes SpreadsheetML writes inside a <c>t</c> element
/// (FS-01 §5; ECMA-376 Part 1 §22.9.2.19, <c>ST_Xstring</c>).
/// </summary>
/// <remarks>
/// <para><b>One left-to-right pass, and that is normative.</b> §5 spells the algorithm out: "scan
/// for <c>_x</c>, check 4 hex + <c>_</c>, emit char, continue after the trailing <c>_</c>;
/// non-matching <c>_x</c> is literal". The reason it is spelled out is the literal form: an
/// underscore that is not the start of an escape is itself written <c>_x005F_</c>, so
/// <c>_x005F_x0041_</c> must decode to the seven characters <c>_x0041_</c> and not to <c>A</c>.
/// A single pass gets that right for free — the first match consumes <c>_x005F_</c>, emits
/// <c>_</c>, and resumes at the <c>x</c>, which cannot start an escape. A second pass over the
/// output, or a regex with backtracking, would decode the residue again and produce
/// <c>A</c>.</para>
/// <para>Hex digits may be either case (§5). The <c>x</c> may not: <c>ST_Xstring</c>'s escape is
/// written with a lowercase <c>x</c>, so <c>_X0041_</c> is seven ordinary characters. Anything
/// that is not a complete escape — a short run of digits, a non-hex digit, a missing trailing
/// underscore, a truncated tail — stays literal, character for character.</para>
/// <para>The decode is a pure function of its input: no culture, no allocation at all for the
/// overwhelmingly common case of text holding no underscore.</para>
/// </remarks>
internal static class XStringEscapes
{
    /// <summary>Characters in one escape: <c>_</c>, <c>x</c>, four hex digits, <c>_</c>.</summary>
    internal const int EscapeLength = 7;

    /// <summary>Offset of the first hex digit within an escape.</summary>
    private const int FirstDigitOffset = 2;

    /// <summary>Offset one past the last hex digit within an escape.</summary>
    private const int AfterLastDigitOffset = 6;

    /// <summary>Decodes every complete <c>_xHHHH_</c> escape in a <c>t</c> element's text.</summary>
    /// <param name="text">The element's text, exactly as the reader produced it.</param>
    /// <returns>
    /// The decoded text, or <paramref name="text"/> itself when it holds no underscore and
    /// therefore no escape.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    internal static string Decode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // No underscore, no escape — and no copy. A shared-string table runs to two million
        // entries (FS-12 §5), so the common path has to be free.
        int first = text.IndexOf('_');
        if (first < 0)
        {
            return text;
        }

        var decoded = new StringBuilder(text.Length);
        decoded.Append(text, 0, first);

        int index = first;
        while (index < text.Length)
        {
            if (TryReadEscape(text, index, out char unit))
            {
                decoded.Append(unit);
                index += EscapeLength;
                continue;
            }

            decoded.Append(text[index]);
            index++;
        }

        return decoded.ToString();
    }

    /// <summary>How long the result of <see cref="Decode"/> is, without making it.</summary>
    /// <param name="text">The element's text, exactly as the reader produced it.</param>
    /// <returns>The length in UTF-16 units.</returns>
    internal static int DecodedLength(string text)
    {
        int length = text.Length;
        int index = text.IndexOf('_');
        while (index >= 0)
        {
            int taken = TryReadEscape(text, index, out _) ? EscapeLength : 1;
            length -= taken - 1;
            index = text.IndexOf('_', index + taken);
        }

        return length;
    }

    /// <summary>
    /// Whether a complete escape starts at <paramref name="index"/>, and the code unit it names.
    /// </summary>
    private static bool TryReadEscape(string text, int index, out char unit)
    {
        unit = '\0';
        if (index + EscapeLength > text.Length
            || text[index] != '_'
            || text[index + 1] != 'x'
            || text[index + AfterLastDigitOffset] != '_')
        {
            return false;
        }

        int value = 0;
        for (int offset = FirstDigitOffset; offset < AfterLastDigitOffset; offset++)
        {
            int digit = HexDigit(text[index + offset]);
            if (digit < 0)
            {
                return false;
            }

            value = (value << 4) | digit;
        }

        // Four hex digits address exactly one UTF-16 code unit, which is what §5 says to emit —
        // so a surrogate half is emitted as itself and pairs with its neighbour in the result,
        // and no value can fall outside char's range.
        unit = (char)value;
        return true;
    }

    /// <summary>
    /// The value of one hex digit, or a negative number when the character is not one. Written out
    /// rather than delegated so that the accepted set is visibly ASCII-only and case-tolerant, with
    /// no culture in it (FS-01 §7 forbids locale reads).
    /// </summary>
    private static int HexDigit(char character) => character switch
    {
        >= '0' and <= '9' => character - '0',
        >= 'a' and <= 'f' => character - 'a' + 10,
        >= 'A' and <= 'F' => character - 'A' + 10,
        _ => -1,
    };
}
