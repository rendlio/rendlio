using System.Text;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §6 step 1 — character filtering: the only edit made to cell text before it is shaped.
/// </summary>
/// <remarks>
/// <para>
/// <b>No Unicode normalisation.</b> FS-06 §6.1 says the text is rendered as stored, so nothing here
/// composes, decomposes, case-folds or reorders anything. A workbook that stores <c>e</c> followed
/// by U+0301 keeps both code points; whether the shaper then draws one glyph or two is the font's
/// decision (FS-06 §6.5), not this stage's.
/// </para>
/// <para>
/// <b>What it does edit</b> is the two things §6.1 names: C0 controls are dropped, and U+0009 is
/// replaced by a single U+0020. Both edits shift the indices of everything after them, so the
/// filtered string — not the stored one — is what every later stage of §6 indexes into, and it is
/// what reaches IR <c>text.unicode</c>. That is deliberate: the IR's <c>unicode</c> is what FS-07
/// builds a ToUnicode CMap from, and a string carrying characters no glyph was shaped for would map
/// the wrong text to the wrong glyphs.
/// </para>
/// </remarks>
internal static class TextFilter
{
    /// <summary>
    /// What FS-06 §6.1 puts in place of U+0009 in cell text: a single U+0020.
    /// </summary>
    /// <remarks>
    /// It keeps the words apart in the text of the PDF. In a cell a tab moves nothing on the page, which is the layout's
    /// to see to: Excel prints the sign of a missing character there (FS-06 §6.1, OPEN-6).
    /// </remarks>
    internal const char TabReplacement = ' ';

    /// <summary>The tab §6.1 replaces, U+0009 — the one C0 control that is not dropped.</summary>
    internal const char Tab = '\t';

    /// <summary>
    /// The first code unit above the C0 range. Characters below it, other than <see cref="Tab"/>,
    /// are dropped.
    /// </summary>
    /// <remarks>
    /// U+0000..U+001F is the C0 range exactly, and §6.1 names C0 and nothing else — so U+007F
    /// (DELETE) survives, however control-like it reads. Widening the rule to every character the
    /// Unicode <c>Cc</c> category carries would be inferring a rule the FS does not state
    /// (CONTRIBUTING.md hard rules); a character with no glyph in any font is already answered, honestly,
    /// by §6.7's W5004.
    /// </remarks>
    internal const char FirstNonControl = (char)0x20;

    /// <summary>Whether §6.1 leaves a character out of the text that is shaped.</summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for a C0 control other than <see cref="Tab"/>.</returns>
    internal static bool Drops(char character) => character < FirstNonControl && character != Tab;

    /// <summary>
    /// Applies FS-06 §6.1 to one styled run's text.
    /// </summary>
    /// <param name="text">The text as the workbook stores it.</param>
    /// <returns>
    /// The text to shape. The same instance when nothing needed editing, so the common case
    /// allocates nothing.
    /// </returns>
    internal static string Filter(string text)
    {
        int firstEdit = IndexOfFirstEdit(text);
        if (firstEdit < 0)
        {
            return text;
        }

        var filtered = new StringBuilder(text.Length);
        filtered.Append(text, 0, firstEdit);

        for (int index = firstEdit; index < text.Length; index++)
        {
            char character = text[index];
            if (character == Tab)
            {
                filtered.Append(TabReplacement);
            }
            else if (!Drops(character))
            {
                filtered.Append(character);
            }
        }

        return filtered.ToString();
    }

    /// <summary>
    /// The index of the first character §6.1 would drop or replace, or -1 when there is none.
    /// </summary>
    private static int IndexOfFirstEdit(string text)
    {
        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] < FirstNonControl)
            {
                return index;
            }
        }

        return -1;
    }
}
