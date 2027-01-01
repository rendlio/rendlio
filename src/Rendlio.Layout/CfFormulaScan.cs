using Rendlio.Model;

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
/// a W2501 naming it.</para>
/// <para>A name is walked past as one token, whatever script it is written in, so that its tail is not
/// read as a reference (<see cref="FormulaText.BelongsToAName"/>).</para>
/// <para><b>What counts as relative is the <c>$</c> markers and not the shape.</b> Three shapes
/// carry them — a cell (<c>['$'] col ['$'] row</c>), a column band (<c>['$'] col : ['$'] col</c>)
/// and a row band (<c>['$'] row : ['$'] row</c>) — and each is relative unless <em>both</em> its
/// markers are present. The two bands are here because they are the ones a threshold is idiomatically
/// written with: <c>=MAX(A:A)</c> re-anchors under §5.1's Δ exactly as <c>=MAX(A1)</c> does, and
/// <c>$A:$A</c> is its absolute spelling.</para>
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

    /// <summary>
    /// Whether a token can begin here — a letter, a digit or a <c>$</c>, not inside another token.
    /// </summary>
    /// <remarks>
    /// A digit starts one because a row band is spelled <c>1:1</c>, with no letter in it at all. It
    /// costs a plain number one rejected read: <c>ReadReference</c> declines <c>123</c> for the
    /// missing <c>:</c> and the walk steps past the run, which is where a number ends anyway.
    /// </remarks>
    private static bool StartsAToken(ReadOnlySpan<char> text, int at) =>
        (text[at] == '$' || char.IsAsciiLetterOrDigit(text[at]))
        && (at == 0 || !FormulaText.BelongsToAName(text[at - 1]));

    /// <summary>
    /// Reads an A1 reference at <paramref name="at"/> in one of its three shapes:
    /// <c>['$'] col ['$'] row</c>, <c>['$'] col ':' ['$'] col</c> or <c>['$'] row ':' ['$'] row</c>.
    /// </summary>
    /// <returns>
    /// The index past the reference, or <paramref name="at"/> when the token is not one.
    /// </returns>
    private static int ReadReference(ReadOnlySpan<char> text, int at, out bool relative)
    {
        relative = false;

        int index = at;
        bool firstAbsolute = Marker(text, ref index);
        int letters = ReadRun(text, ref index, char.IsAsciiLetter, MaxColumnLetters);

        if (letters > MaxColumnLetters)
        {
            return at;
        }

        bool secondAbsolute;

        if (letters == 0)
        {
            // No column letters, so the only shape left is a row band: `1:1`, `$3:$7`. A bare row
            // number is not a reference — `=A1>3` carries one and not two — so the ':' is what
            // makes this one, and it is required.
            if (!Rows(text, ref index) || !Colon(text, ref index))
            {
                return at;
            }

            secondAbsolute = Marker(text, ref index);
            if (!Rows(text, ref index))
            {
                return at;
            }
        }
        else
        {
            bool rowAbsolute = Marker(text, ref index);
            int digits = ReadRun(text, ref index, char.IsAsciiDigit, MaxRowDigits);

            if (digits > MaxRowDigits)
            {
                return at;
            }

            if (digits > 0)
            {
                // The cell shape, whose two markers are the column's and the row's own.
                secondAbsolute = rowAbsolute;
            }
            else if (rowAbsolute || !Colon(text, ref index))
            {
                // `A$` is neither shape, and a column with no row and no ':' after it is a name.
                return at;
            }
            else
            {
                // The column band: `A:A`, `$B:$D`. Its second marker is the one after the ':'.
                secondAbsolute = Marker(text, ref index);
                if (ReadRun(text, ref index, char.IsAsciiLetter, MaxColumnLetters) is 0 or > MaxColumnLetters)
                {
                    return at;
                }
            }
        }

        // What follows decides whether this run WAS a reference. A '(' makes it a function name
        // (LOG10); a '!' makes it a sheet name (Sheet2!A1), whose own reference comes after it; any
        // other token character makes it the head of a longer identifier.
        if (index < text.Length && (text[index] == '(' || text[index] == '!' || FormulaText.BelongsToAName(text[index])))
        {
            return at;
        }

        relative = !firstAbsolute || !secondAbsolute;
        return index;
    }

    /// <summary>Takes a <c>$</c> marker if one is here, and says whether it was.</summary>
    private static bool Marker(ReadOnlySpan<char> text, ref int index)
    {
        if (index >= text.Length || text[index] != '$')
        {
            return false;
        }

        index++;
        return true;
    }

    /// <summary>Takes a row number — one to <see cref="MaxRowDigits"/> digits — and says whether it was one.</summary>
    private static bool Rows(ReadOnlySpan<char> text, ref int index) =>
        ReadRun(text, ref index, char.IsAsciiDigit, MaxRowDigits) is > 0 and <= MaxRowDigits;

    /// <summary>Takes a <c>:</c> if one is here, and says whether it was.</summary>
    private static bool Colon(ReadOnlySpan<char> text, ref int index)
    {
        if (index >= text.Length || text[index] != ':')
        {
            return false;
        }

        index++;
        return true;
    }

    /// <summary>
    /// Takes a run of characters <paramref name="admits"/> accepts, reading one past
    /// <paramref name="most"/> so that an over-long run is distinguishable from a legal one.
    /// </summary>
    private static int ReadRun(ReadOnlySpan<char> text, ref int index, Func<char, bool> admits, int most)
    {
        int taken = 0;
        while (index < text.Length && admits(text[index]) && taken <= most)
        {
            index++;
            taken++;
        }

        return taken;
    }

    /// <summary>Past a run of token characters, so a rejected token is never re-entered.</summary>
    private static int SkipToken(ReadOnlySpan<char> text, int at)
    {
        int index = at;
        while (index < text.Length && (text[index] == '$' || FormulaText.BelongsToAName(text[index])))
        {
            index++;
        }

        return index > at ? index : at + 1;
    }
}
