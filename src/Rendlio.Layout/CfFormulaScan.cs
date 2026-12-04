namespace Rendlio.Layout;

/// <summary>
/// The one question about a formula's <em>text</em> this module answers for itself: does it carry a
/// relative reference? FS-04 §4's <b>Open 44</b>, which refuses such a threshold "before the engine
/// is asked".
/// </summary>
/// <remarks>
/// <para><b>Detection, and nothing else — which is what FS-11 §1 constraint 1 permits.</b> That
/// constraint reads "Rendlio code may tokenise formula text for <em>detection</em> only (§2.4); it
/// never computes a <b>cell</b> value, and it never computes an expression result either." This scan
/// computes nothing, resolves nothing and builds no tree: it walks the characters once, left to
/// right, skipping the two quoted forms, and answers a yes/no about the <c>$</c> markers on the
/// A1-shaped tokens it passes. It is the same shape as FS-11 §2.4's own off-mode lexer — "strictly
/// linear, no grammar, no evaluation".</para>
/// <para><b>Why it cannot be the engine's answer.</b> §4's fallback refuses the threshold before the
/// engine is asked, so on a run whose engine is unavailable — every run in this build — there is no
/// preflight to read the fact off. A threshold with no anchor has to be refused with W2501 under
/// Open 44 whether or not an engine exists, and only a Rendlio-side reading gives the same answer in
/// both states.</para>
/// <para><b>It errs toward refusing, and the direction is deliberate.</b> A defined name spelled
/// like a cell address — <c>Q1</c> — reads as a relative reference here, and the consequence is a
/// reported refusal rather than a silently painted threshold. FS-04 §4's fallback is itself a
/// refusal, FS-00 §7 makes silence the defect, and a false positive costs one rule's formatting with
/// a W2501 naming it. Excel forbids naming a range something that parses as a reference, so the
/// shape is one a producer has to work to write.</para>
/// </remarks>
internal static class CfFormulaScan
{
    /// <summary>ECMA-376's column bound, <c>XFD</c> — three letters, and never four.</summary>
    private const int MaxColumnLetters = 3;

    /// <summary>ECMA-376's row bound, 1,048,576 — seven digits, and never eight.</summary>
    private const int MaxRowDigits = 7;

    /// <summary>
    /// Whether the text carries at least one A1 reference with a relative row or column part.
    /// </summary>
    /// <param name="formulaText">The formula, verbatim from the file.</param>
    /// <returns>Whether FS-04 §4's Open 44 fallback refuses it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formulaText"/> is null.</exception>
    internal static bool CarriesRelativeReference(string formulaText)
    {
        ArgumentNullException.ThrowIfNull(formulaText);

        ReadOnlySpan<char> text = formulaText;

        for (int at = 0; at < text.Length;)
        {
            // A double-quoted literal is text, not a reference — "A1" inside one names nothing.
            // Excel doubles an embedded quote, so a closing quote followed by another is content.
            if (text[at] == '"')
            {
                at = SkipQuoted(text, at, '"');
                continue;
            }

            // A single-quoted span is a sheet name with a space or a punctuation character in it
            // ('Na me'!A1). Its own characters are not references; the reference after the '!' is,
            // and the walk reaches it on the next iteration.
            if (text[at] == '\'')
            {
                at = SkipQuoted(text, at, '\'');
                continue;
            }

            if (!StartsAToken(text, at))
            {
                at++;
                continue;
            }

            int after = ReadReference(text, at, out bool relative);
            if (after > at && relative)
            {
                return true;
            }

            // Past the whole token either way: a run of letters and digits that did not read as a
            // reference is a function name or a defined name, and re-entering it one character in
            // would read its tail as one (the `10` of `LOG10`, say, or the `B2` of `MyB2`).
            at = after > at ? after : SkipToken(text, at);
        }

        return false;
    }

    /// <summary>Past a quoted span, including a doubled quote inside it.</summary>
    private static int SkipQuoted(ReadOnlySpan<char> text, int at, char quote)
    {
        for (int index = at + 1; index < text.Length; index++)
        {
            if (text[index] != quote)
            {
                continue;
            }

            if (index + 1 < text.Length && text[index + 1] == quote)
            {
                index++;
                continue;
            }

            return index + 1;
        }

        // An unterminated literal: everything after it is inside it, and this scan is not the front
        // that judges the file. The engine's parser is what rejects it (FS-11 §2.7 (c) row 7).
        return text.Length;
    }

    /// <summary>Whether a token can begin here — a letter or a <c>$</c>, not inside another token.</summary>
    private static bool StartsAToken(ReadOnlySpan<char> text, int at) =>
        (text[at] == '$' || char.IsAsciiLetter(text[at]))
        && (at == 0 || !IsTokenChar(text[at - 1]));

    /// <summary>
    /// Reads an A1 cell reference at <paramref name="at"/>: <c>['$'] col ['$'] row</c>.
    /// </summary>
    /// <returns>
    /// The index past the reference, or <paramref name="at"/> when the token is not one.
    /// </returns>
    private static int ReadReference(ReadOnlySpan<char> text, int at, out bool relative)
    {
        relative = false;

        int index = at;
        bool columnAbsolute = index < text.Length && text[index] == '$';
        if (columnAbsolute)
        {
            index++;
        }

        int letters = 0;
        while (index < text.Length && char.IsAsciiLetter(text[index]) && letters < MaxColumnLetters + 1)
        {
            index++;
            letters++;
        }

        if (letters is 0 or > MaxColumnLetters)
        {
            return at;
        }

        bool rowAbsolute = index < text.Length && text[index] == '$';
        if (rowAbsolute)
        {
            index++;
        }

        int digits = 0;
        while (index < text.Length && char.IsAsciiDigit(text[index]) && digits < MaxRowDigits + 1)
        {
            index++;
            digits++;
        }

        if (digits is 0 or > MaxRowDigits)
        {
            return at;
        }

        // What follows decides whether this run of letters and digits WAS a reference. A '(' makes
        // it a function name (LOG10); a '!' makes it a sheet name (Sheet2!A1), whose own reference
        // comes after it; any other token character makes it the head of a longer identifier.
        if (index < text.Length && (text[index] == '(' || text[index] == '!' || IsTokenChar(text[index])))
        {
            return at;
        }

        relative = !columnAbsolute || !rowAbsolute;
        return index;
    }

    /// <summary>Past a run of token characters, so a rejected token is never re-entered.</summary>
    private static int SkipToken(ReadOnlySpan<char> text, int at)
    {
        int index = at;
        while (index < text.Length && (IsTokenChar(text[index]) || text[index] == '$'))
        {
            index++;
        }

        return index > at ? index : at + 1;
    }

    /// <summary>The characters that continue an identifier or a reference.</summary>
    /// <remarks>
    /// <c>$</c> is deliberately out: it is a marker rather than a continuation, so <c>$A$1</c> can
    /// start a token while <c>A1</c> in <c>MyA1</c> cannot. <c>.</c> is in, because a defined name
    /// may carry one and <c>Sales.Q1</c> must not read as a reference to <c>Q1</c>.
    /// </remarks>
    private static bool IsTokenChar(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '_' or '.';
}
