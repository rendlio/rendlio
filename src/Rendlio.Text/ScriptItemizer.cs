using System.Buffers;
using System.Text;
using HarfBuzzSharp;

namespace Rendlio.Text;

/// <summary>
/// One maximal run of characters sharing a Unicode Script, as FS-06 §6 step 2 splits a styled run.
/// </summary>
/// <remarks>
/// The offsets are UTF-16 indices into the <em>filtered</em> text (FS-06 §6.1,
/// <see cref="TextFilter"/>) — the same string that reaches IR <c>text.unicode</c> — because a stage
/// that indexed the stored text would name characters the shaper never saw.
/// </remarks>
/// <param name="Start">Index of the first code unit of the span.</param>
/// <param name="Length">Length of the span in code units; never zero.</param>
/// <param name="Script">
/// The script every character of the span resolves to. Never <see cref="HarfBuzzSharp.Script.Common"/> or
/// <see cref="HarfBuzzSharp.Script.Inherited"/>: those are attached to a neighbour by §6.2's rule
/// before the spans are cut.
/// </param>
internal readonly record struct ScriptSpan(int Start, int Length, Script Script);

/// <summary>
/// One Unicode scalar value of a run, with where it sits in the UTF-16 text.
/// </summary>
/// <remarks>
/// Both FS-06 §6.2's script itemization and §6.4's font itemization walk characters rather than
/// code units, so they share one reading of the text: a surrogate pair is one character with one
/// script and one coverage answer, and a stage that walked <see cref="char"/>s would cut a span
/// through the middle of one.
/// </remarks>
/// <param name="Start">Index of the scalar's first code unit.</param>
/// <param name="Length">Its length in code units — 1, or 2 for a surrogate pair.</param>
/// <param name="Value">The scalar value, or U+FFFD where the text is not well-formed UTF-16.</param>
internal readonly record struct TextScalar(int Start, int Length, int Value);

/// <summary>
/// FS-06 §6 step 2 — script itemization: "Split each styled run into maximal subruns of uniform
/// Unicode Script property. Common/Inherited characters take the script of the preceding strong
/// character; if none, the following strong character; if none, Latin."
/// </summary>
/// <remarks>
/// <para>
/// <b>The Script property comes from HarfBuzz, not from the framework.</b>
/// <see cref="UnicodeFunctions.Default"/> is HarfBuzz's own built-in Unicode implementation, whose
/// tables ship inside the pinned HarfBuzzSharp 8.3.1.1 native binary — so the answer is a function
/// of that pin and of nothing else. Every .NET route to the same property
/// (<c>CultureInfo</c>-adjacent APIs, and <c>System.Globalization</c> generally) is backed by the
/// host's ICU build, which differs between a developer's box and the CI runner
/// (docs/DEVELOPMENT.md §6 row 3), and FS-00 §3 R4 rules out an answer that can depend on the
/// machine. The linux-gate run over this project's suites is what proves the two agree in practice
/// rather than only on paper.
/// </para>
/// <para>
/// <b>Scope of "preceding" and "following" is one styled run.</b> §6.2's sentence splits "each
/// styled run", so a run made entirely of Common characters — a run of spaces between two words in
/// different fonts, say — ends at Latin rather than borrowing a neighbouring run's script. Widening
/// the search across runs would be inventing a rule the FS does not state, and the FS states the
/// fallback for exactly that case.
/// </para>
/// <para>
/// <b>Only Common and Inherited attach.</b> <see cref="HarfBuzzSharp.Script.Unknown"/> (Zzzz, what an
/// unassigned code point carries) is a script of its own here, because §6.2 names two weak scripts
/// and Unknown is not one of them. It therefore cuts a span like any other script, which is the
/// literal reading and needs no rule the FS has not written.
/// </para>
/// </remarks>
internal static class ScriptItemizer
{
    /// <summary>
    /// The script §6.2 falls back to when a run carries no strong character at all.
    /// </summary>
    internal static Script DefaultScript => Script.Latin;

    /// <summary>
    /// Splits one styled run's filtered text into script spans.
    /// </summary>
    /// <param name="text">The filtered text of one styled run (FS-06 §6.1).</param>
    /// <returns>
    /// The spans in text order, each non-empty, together covering the whole string. Empty when
    /// <paramref name="text"/> is empty.
    /// </returns>
    internal static IReadOnlyList<ScriptSpan> Itemize(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        // One entry per code point, not per code unit: a surrogate pair is one character with one
        // Script, and reading its halves separately would give the low surrogate a script of its
        // own and cut a span through the middle of a character.
        List<(int Start, int Length, Script Raw)> characters = ReadCharacters(text);
        Script[] resolved = Attach(characters);

        List<ScriptSpan> spans = [];
        int spanStart = characters[0].Start;
        Script spanScript = resolved[0];
        int spanLength = characters[0].Length;

        for (int index = 1; index < characters.Count; index++)
        {
            if (resolved[index].Equals(spanScript))
            {
                spanLength += characters[index].Length;
                continue;
            }

            spans.Add(new ScriptSpan(spanStart, spanLength, spanScript));
            spanStart = characters[index].Start;
            spanScript = resolved[index];
            spanLength = characters[index].Length;
        }

        spans.Add(new ScriptSpan(spanStart, spanLength, spanScript));
        return spans;
    }

    /// <summary>
    /// Whether a script is one of the two §6.2 attaches to a neighbour rather than cutting on.
    /// </summary>
    /// <param name="script">The script a character carries.</param>
    /// <returns><see langword="true"/> for Common (Zyyy) and Inherited (Zinh).</returns>
    internal static bool IsWeak(Script script) =>
        script.Equals(Script.Common) || script.Equals(Script.Inherited);

    /// <summary>
    /// Reads part of a string as Unicode scalar values.
    /// </summary>
    /// <remarks>
    /// <c>Rune</c>, not <c>char.ConvertToUtf32</c>: an unpaired surrogate is a string a workbook
    /// can carry, and <c>ConvertToUtf32</c> throws on one. <c>Rune.DecodeFromUtf16</c> answers the
    /// replacement character with a status instead, which keeps a malformed cell shaping rather
    /// than ending the conversion — and U+FFFD is what HarfBuzz substitutes for it anyway
    /// (<c>hb_buffer_set_replacement_codepoint</c>'s default), so the two agree on what was drawn.
    /// </remarks>
    /// <param name="text">The text to read.</param>
    /// <param name="start">Index of the first code unit to read.</param>
    /// <param name="length">How many code units to read.</param>
    /// <returns>The scalars, in text order.</returns>
    internal static List<TextScalar> Scalars(string text, int start, int length)
    {
        List<TextScalar> scalars = [];
        int end = start + length;

        for (int index = start; index < end;)
        {
            OperationStatus status = Rune.DecodeFromUtf16(text.AsSpan(index, end - index), out Rune rune, out int consumed);
            int value = status == OperationStatus.Done ? rune.Value : Rune.ReplacementChar.Value;

            scalars.Add(new TextScalar(index, consumed, value));
            index += consumed;
        }

        return scalars;
    }

    /// <summary>
    /// Reads the run as code points, each with the Script it carries before §6.2's attach rule.
    /// </summary>
    private static List<(int Start, int Length, Script Raw)> ReadCharacters(string text)
    {
        List<(int Start, int Length, Script Raw)> characters = [];
        UnicodeFunctions unicode = UnicodeFunctions.Default;

        foreach (TextScalar scalar in Scalars(text, 0, text.Length))
        {
            characters.Add((scalar.Start, scalar.Length, unicode.GetScript(scalar.Value)));
        }

        return characters;
    }

    /// <summary>
    /// FS-06 §6.2's attach rule: preceding strong, else following strong, else Latin.
    /// </summary>
    private static Script[] Attach(List<(int Start, int Length, Script Raw)> characters)
    {
        var resolved = new Script[characters.Count];
        bool[] assigned = new bool[characters.Count];

        // Forwards: every weak character takes the last strong one seen. The weak characters
        // before the first strong one are left unassigned for the backwards pass.
        bool seenStrong = false;
        Script lastStrong = DefaultScript;
        for (int index = 0; index < characters.Count; index++)
        {
            Script raw = characters[index].Raw;
            if (!IsWeak(raw))
            {
                seenStrong = true;
                lastStrong = raw;
                resolved[index] = raw;
                assigned[index] = true;
                continue;
            }

            if (seenStrong)
            {
                resolved[index] = lastStrong;
                assigned[index] = true;
            }
        }

        // Backwards: the leading weak run — the only unassigned part — takes the first strong
        // character that follows it, and Latin when the run has none at all.
        Script following = DefaultScript;
        for (int index = characters.Count - 1; index >= 0; index--)
        {
            if (assigned[index])
            {
                if (!IsWeak(characters[index].Raw))
                {
                    following = characters[index].Raw;
                }

                continue;
            }

            resolved[index] = following;
        }

        return resolved;
    }
}
