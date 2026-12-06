using System.Globalization;

namespace Rendlio.Layout;

/// <summary>
/// The SVG 1.1 number grammar, and the one place this front turns text into a
/// <see cref="double"/>.
/// </summary>
/// <remarks>
/// <para><b>Not <c>CfIconPathParser</c> generalised, deliberately.</b> That type reads the
/// <em>IR's</em> path language out of <c>spec/icons/cf-icons.json</c>, and its remarks say in so
/// many words why it refuses relative commands, implicit repetition, exponents and an elided
/// integer part: the asset is hand-authored, and admitting a shorthand there would let an
/// argument-count slip parse successfully as a different, shorter path. Those refusals are the
/// value of that parser, not an omission in it. Widening it until it accepted everything this file
/// must accept would delete them for its own caller's benefit, so the two grammars stay two
/// grammars — one strict over an asset we write, one complete over markup a workbook brings.</para>
/// <para><b>Invariant culture, always.</b> Every parse here goes through
/// <see cref="CultureInfo.InvariantCulture"/>; there is no overload that does not. A decimal
/// separator is a <c>'.'</c> in SVG whatever the operating system thinks, and FS-00 §3 R4 makes
/// the ambient culture something the engine may never read.</para>
/// <para><b>The three shapes a real <c>path/@d</c> writes that a naive scanner gets wrong</b>, all
/// of them the exporter's own output or a minifier's:</para>
/// <list type="bullet">
/// <item><c>.5.5</c> — two numbers, because a second <c>'.'</c> cannot continue the first.</item>
/// <item><c>1-2</c> — two numbers, because a sign can only start one.</item>
/// <item><c>1em</c> — the number <c>1</c> and then <c>em</c>, because an <c>e</c> with no digits
/// after it is not an exponent. A scanner that swallowed the <c>e</c> would read
/// <c>stroke-width="1em"</c> as a malformed number instead of as the unit this subset does not
/// carry.</item>
/// </list>
/// </remarks>
internal static class SvgNumbers
{
    /// <summary>Whether <paramref name="c"/> separates two numbers in a list.</summary>
    /// <remarks>
    /// SVG 1.1's <c>wsp</c> plus the comma. Unlike <c>CfIconPathParser</c>'s, tabs and newlines
    /// are separators here: a <c>path/@d</c> in a real part is commonly wrapped, and the asset
    /// reasoning that makes a line break inside a coordinate pair suspicious does not apply to a
    /// file somebody else wrote.
    /// </remarks>
    /// <param name="c">The character.</param>
    /// <returns>Whether it is whitespace or a comma.</returns>
    internal static bool IsSeparator(char c) => IsWhitespace(c) || c == ',';

    /// <summary>Whether <paramref name="c"/> is SVG 1.1's <c>wsp</c>.</summary>
    /// <param name="c">The character.</param>
    /// <returns>Whether it is one of space, tab, CR, LF or FF.</returns>
    internal static bool IsWhitespace(char c) => c is ' ' or '\t' or '\r' or '\n' or '\f';

    /// <summary>Advances <paramref name="index"/> past any run of separators.</summary>
    /// <param name="text">The text being scanned.</param>
    /// <param name="index">The cursor; advanced in place.</param>
    internal static void SkipSeparators(ReadOnlySpan<char> text, ref int index)
    {
        while (index < text.Length && IsSeparator(text[index]))
        {
            index++;
        }
    }

    /// <summary>Advances <paramref name="index"/> past any run of whitespace, commas excluded.</summary>
    /// <param name="text">The text being scanned.</param>
    /// <param name="index">The cursor; advanced in place.</param>
    internal static void SkipWhitespace(ReadOnlySpan<char> text, ref int index)
    {
        while (index < text.Length && IsWhitespace(text[index]))
        {
            index++;
        }
    }

    /// <summary>
    /// Reads one number at <paramref name="index"/> per SVG 1.1's grammar:
    /// <c>sign? ( digits ("." digits?)? | "." digits ) ( [eE] sign? digits )?</c>.
    /// </summary>
    /// <param name="text">The text being scanned.</param>
    /// <param name="index">The cursor; advanced past the number on success, untouched on failure.</param>
    /// <param name="value">The parsed value, finite.</param>
    /// <returns>Whether a number was there.</returns>
    internal static bool TryReadNumber(ReadOnlySpan<char> text, ref int index, out double value)
    {
        value = 0;
        int start = index;
        int i = index;

        if (i < text.Length && (text[i] == '+' || text[i] == '-'))
        {
            i++;
        }

        int integerDigits = SkipDigits(text, ref i);
        int fractionDigits = 0;
        if (i < text.Length && text[i] == '.')
        {
            i++;
            fractionDigits = SkipDigits(text, ref i);
        }

        // "." on its own, "+" on its own, "-." — a mantissa needs a digit somewhere.
        if (integerDigits == 0 && fractionDigits == 0)
        {
            return false;
        }

        // The exponent is taken only if it is complete. `1em` therefore yields 1 and leaves `em`
        // for the caller, which is what lets a unit suffix be recognised as a unit rather than
        // swallowed into a broken number.
        if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
        {
            int afterMantissa = i;
            i++;
            if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            {
                i++;
            }

            if (SkipDigits(text, ref i) == 0)
            {
                i = afterMantissa;
            }
        }

        // The span is known to match the grammar, so the only parse that can fail is one whose
        // exponent overflows to infinity — which double.TryParse reports as SUCCESS, hence the
        // finiteness test rather than a bare TryParse. An infinite coordinate would reach
        // IrValidator as a document-level finding much later, about a picture whose producer is
        // long forgotten.
        ReadOnlySpan<char> span = text[start..i];
        if (!double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || !double.IsFinite(value))
        {
            value = 0;
            return false;
        }

        index = i;
        return true;
    }

    /// <summary>
    /// Reads a whole attribute as one number and nothing else — the shape every geometric attribute
    /// outside <c>path/@d</c> has (<c>x</c>, <c>cy</c>, <c>rx</c>, <c>stroke-width</c>, …).
    /// </summary>
    /// <remarks>
    /// <b>A unit suffix is refused rather than converted.</b> FS-01 §2.1.1 names no length unit in
    /// any of its three tables, and its closing rule makes "a value that none of the three tables
    /// names" take the not-carried path — so <c>stroke-width="2pt"</c> falls back to the picture's
    /// PNG blip with a report entry, and never quietly becomes a number of user units. The census
    /// the subsection is fitted to writes every length unitless; FS-01 <b>OPEN-44</b> carries the
    /// measurement that would widen this.
    /// </remarks>
    /// <param name="text">The attribute value.</param>
    /// <param name="value">The parsed value, finite.</param>
    /// <returns>Whether the whole value was one unitless number.</returns>
    internal static bool TryParseCoordinate(ReadOnlySpan<char> text, out double value)
    {
        int index = 0;
        SkipWhitespace(text, ref index);

        if (!TryReadNumber(text, ref index, out value))
        {
            return false;
        }

        SkipWhitespace(text, ref index);
        if (index != text.Length)
        {
            value = 0;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Reads a whole attribute as a list of numbers separated by SVG's <c>comma-wsp</c> — the shape
    /// of <c>viewBox</c>, <c>points</c> and <c>stroke-dasharray</c>.
    /// </summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="maximumCount">
    /// How many numbers the caller will tolerate. A list longer than this returns
    /// <see langword="false"/> rather than a truncated one, so a hostile <c>points</c> cannot make
    /// the translator allocate without bound before the element cap notices.
    /// </param>
    /// <param name="values">The parsed values, in order.</param>
    /// <returns>Whether the whole value was a well-formed list of that length or shorter.</returns>
    internal static bool TryParseNumberList(
        ReadOnlySpan<char> text,
        int maximumCount,
        out double[] values)
    {
        var parsed = new List<double>();
        int index = 0;

        SkipSeparators(text, ref index);
        while (index < text.Length)
        {
            if (!TryReadNumber(text, ref index, out double value) || parsed.Count == maximumCount)
            {
                values = [];
                return false;
            }

            parsed.Add(value);

            int beforeSeparators = index;
            SkipSeparators(text, ref index);

            // Two numbers must be separated by something — except where the grammar itself makes
            // the boundary unambiguous, which is a sign or a '.' starting the next one.
            if (index == beforeSeparators
                && index < text.Length
                && text[index] is not ('+' or '-' or '.'))
            {
                values = [];
                return false;
            }
        }

        values = [.. parsed];
        return true;
    }

    private static int SkipDigits(ReadOnlySpan<char> text, ref int index)
    {
        int start = index;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
        }

        return index - start;
    }
}
