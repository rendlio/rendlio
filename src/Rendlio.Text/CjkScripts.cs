using HarfBuzzSharp;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §10's five scripts — "Han/Hiragana/Katakana/Hangul/Bopomofo" — as the values
/// <see cref="ScriptItemizer"/> cuts its spans on.
/// </summary>
/// <remarks>
/// <para>
/// The list is FS-06 §10's own sentence and nothing else. It is deliberately not "every script a
/// CJK font tends to carry": Yi, Tangut, Nushu, Lisu and the Kana supplements are all things a
/// reader might call CJK, and §10 names five. Adding a sixth would be inventing a detection rule
/// the FS does not state, which is the first hard rule of this project — the change that widens it
/// is the one that also widens §10.
/// </para>
/// <para>
/// The scripts come from the same place §6.2's do: HarfBuzz's own Unicode tables, through
/// <see cref="ScriptItemizer"/>. The framework's <c>System.Globalization</c> route is backed by the
/// host's ICU build and FS-00 §3 R4 rules out an answer that can depend on the machine.
/// </para>
/// </remarks>
internal static class CjkScripts
{
    /// <summary>
    /// The five scripts, in ISO 15924 tag order — <c>Bopo</c>, <c>Hang</c>, <c>Hani</c>,
    /// <c>Hira</c>, <c>Kana</c>.
    /// </summary>
    /// <remarks>
    /// Ordered so the list has one spelling rather than the order §10's prose happens to use;
    /// nothing reads it in order, and a set that is a list is a set an assertion can state whole.
    /// </remarks>
    internal static IReadOnlyList<Script> All { get; } =
    [
        Script.Bopomofo,
        Script.Hangul,
        Script.Han,
        Script.Hiragana,
        Script.Katakana,
    ];

    /// <summary>Whether a script is one of FS-06 §10's five.</summary>
    /// <param name="script">The script a span carries.</param>
    /// <returns><see langword="true"/> for Bopomofo, Hangul, Han, Hiragana and Katakana.</returns>
    internal static bool Includes(Script script)
    {
        // A loop over five values rather than a HashSet: Script is a struct with no cached hash and
        // this runs once per script span of every cell in the workbook.
        foreach (Script cjk in All)
        {
            if (cjk.Equals(script))
            {
                return true;
            }
        }

        return false;
    }
}
