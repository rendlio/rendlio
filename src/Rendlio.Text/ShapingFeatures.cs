using HarfBuzzSharp;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §6 step 5's OpenType features — the one place the flags handed to HarfBuzz are written
/// down.
/// </summary>
/// <remarks>
/// <para>
/// <b>Excel sets a cell letter by letter</b> (measured, FS-06 §6 step 5): no pair is kerned, no ligature
/// joins two letters and no contextual form takes a letter's place. A stretch that is kerned —
/// <see cref="KerningSigns"/> says which — still has no ligature. Every feature is stated, those that are off
/// too: one left out of the list is whatever the font's own <c>DefaultLangSys</c> turns on.
/// </para>
/// <para>
/// A script whose letters join or change their place takes <see cref="Joining"/>. What Excel does there has
/// not been measured (FS-06 OPEN-3).
/// </para>
/// <para>
/// Applied over each whole shaped run: HarfBuzz's two-argument <c>Feature(tag, value)</c> constructor spans
/// the buffer.
/// </para>
/// </remarks>
internal static class ShapingFeatures
{
    /// <summary>Kerning — <c>kern</c>.</summary>
    internal const string Kerning = "kern";

    /// <summary>Standard ligatures — <c>liga</c>.</summary>
    internal const string StandardLigatures = "liga";

    /// <summary>Contextual ligatures — <c>clig</c>.</summary>
    internal const string ContextualLigatures = "clig";

    /// <summary>Contextual alternates — <c>calt</c>.</summary>
    internal const string ContextualAlternates = "calt";

    /// <summary>Discretionary ligatures — <c>dlig</c>, off.</summary>
    internal const string DiscretionaryLigatures = "dlig";

    /// <summary>Historical ligatures — <c>hlig</c>, off.</summary>
    internal const string HistoricalLigatures = "hlig";

    /// <summary>Small capitals — <c>smcp</c>, off.</summary>
    internal const string SmallCapitals = "smcp";

    /// <summary>The value that switches a feature on.</summary>
    internal const uint On = 1;

    /// <summary>The value that switches a feature off.</summary>
    internal const uint Off = 0;

    /// <summary>The scripts whose letters stand one beside the other. Any other is left to <see cref="Joining"/>.</summary>
    private static readonly HashSet<Script> LetterByLetter =
    [
        Script.Common, Script.Inherited, Script.Unknown, Script.Latin, Script.Greek, Script.Cyrillic, Script.Armenian,
        Script.Georgian, Script.Han, Script.Hiragana, Script.Katakana, Script.Bopomofo, Script.Hangul,
    ];

    /// <summary>For letters that join: pairs, ligatures and contextual forms on.</summary>
    /// <remarks>
    /// One shared array for each set rather than one per shaped run: HarfBuzz copies the list into its own
    /// shape plan and never writes to it, and a run of text is shaped many times per sheet.
    /// </remarks>
    private static readonly Feature[] Joining = Set(kerning: On, joined: On);

    private static readonly Feature[] PairsAlone = Set(kerning: On, joined: Off);

    private static readonly Feature[] Plain = Set(kerning: Off, joined: Off);

    /// <summary>Whether a run of one script is kerned when nothing else says so.</summary>
    /// <param name="script">The script FS-06 §6 step 2 itemized the run to.</param>
    /// <returns>
    /// <see langword="false"/> for one that stands letter by letter, <see langword="null"/> for one that joins.
    /// </returns>
    internal static bool? KernedOf(Script script) => LetterByLetter.Contains(script) ? false : null;

    /// <summary>The features of one run.</summary>
    /// <param name="kerned">
    /// Whether its pairs are kerned, no two letters joined; <see langword="null"/> for a script that joins.
    /// </param>
    /// <returns>The set, every feature stated.</returns>
    internal static Feature[] Of(bool? kerned) => kerned switch
    {
        null => Joining,
        true => PairsAlone,
        false => Plain,
    };

    /// <summary>One set as (tag, value) pairs, which a test can state without HarfBuzz's own types.</summary>
    /// <param name="kerned">As <see cref="Of"/> takes it.</param>
    /// <returns>The pairs, in the order FS-06 §6 step 5 lists them.</returns>
    internal static IReadOnlyList<(string Tag, uint Value)> Describe(bool? kerned) =>
        [.. Of(kerned).Select(static feature => (feature.Tag.ToString(), feature.Value))];

    private static Feature[] Set(uint kerning, uint joined) =>
    [
        new(Tag.Parse(Kerning), kerning),
        new(Tag.Parse(StandardLigatures), joined),
        new(Tag.Parse(ContextualLigatures), joined),
        new(Tag.Parse(ContextualAlternates), joined),
        new(Tag.Parse(DiscretionaryLigatures), Off),
        new(Tag.Parse(HistoricalLigatures), Off),
        new(Tag.Parse(SmallCapitals), Off),
    ];
}
