using HarfBuzzSharp;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §6 step 5's OpenType feature set — the one place the flags handed to HarfBuzz are written
/// down.
/// </summary>
/// <remarks>
/// <para>
/// The set is <c>kern=1, liga=1, calt=1, dlig=0, hlig=0, smcp=0</c>, exactly as FS-06 §6.5 states
/// it: kerning, standard ligatures and contextual alternates on; discretionary and historical
/// ligatures and small caps off. The three that are switched <em>off</em> are stated rather than
/// omitted on purpose — a feature left out of the list is whatever the font's own
/// <c>DefaultLangSys</c> turns on, so "no discretionary ligatures" is only true if it is said.
/// </para>
/// <para>
/// <b>Recorded to verify — FS-06 OPEN-3.</b> The FS calls this set a decision to verify, not a
/// measurement: its discovery task authors a diagnostic font whose <c>kern</c>, <c>liga</c> and
/// <c>dlig</c> substitutions are visually distinct, renders it in Excel and encodes the confirmed
/// flags in §6.5. That rig is the oracle harness's work (FS-13), not this front's. <b>Do not tune
/// these six against a rendering.</b> A flag flipped because a screenshot looked closer is the
/// silent approximation FS-00 §10 forbids and would also destroy the only thing OPEN-3 can
/// measure: what this engine did before anyone checked. If a fixture disagrees with Excel, that is
/// evidence for the OPEN row — record it there and change this list in the same change as the FS
/// text, never alone.
/// </para>
/// <para>
/// Applied globally over each shaped run: HarfBuzz's two-argument <c>Feature(tag, value)</c>
/// constructor spans the whole buffer, which is what "features" means in §6.5 — a set for the run,
/// not a range inside it.
/// </para>
/// </remarks>
internal static class ShapingFeatures
{
    /// <summary>Kerning — <c>kern</c>, on.</summary>
    internal const string Kerning = "kern";

    /// <summary>Standard ligatures — <c>liga</c>, on.</summary>
    internal const string StandardLigatures = "liga";

    /// <summary>Contextual alternates — <c>calt</c>, on.</summary>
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

    /// <summary>
    /// The six features of FS-06 §6.5, in the order the FS lists them.
    /// </summary>
    /// <remarks>
    /// One shared array rather than one per shaped run: HarfBuzz copies the list into its own shape
    /// plan and never writes to it, and a run of text is shaped many times per sheet.
    /// </remarks>
    internal static readonly Feature[] Fs06Section65 =
    [
        new(Tag.Parse(Kerning), On),
        new(Tag.Parse(StandardLigatures), On),
        new(Tag.Parse(ContextualAlternates), On),
        new(Tag.Parse(DiscretionaryLigatures), Off),
        new(Tag.Parse(HistoricalLigatures), Off),
        new(Tag.Parse(SmallCapitals), Off),
    ];

    /// <summary>The features of a run that states its own kerning (<see cref="StyledRun.Kerned"/>).</summary>
    /// <param name="kerned">What the run states.</param>
    /// <returns><see cref="Fs06Section65"/> for a run that states nothing.</returns>
    internal static Feature[] Of(bool? kerned) => kerned switch
    {
        null => Fs06Section65,
        true => PairsAlone,
        false => Neither,
    };

    private static readonly Feature[] PairsAlone = Unjoined(On);

    private static readonly Feature[] Neither = Unjoined(Off);

    private static Feature[] Unjoined(uint kerning) =>
    [
        new(Tag.Parse(Kerning), kerning),
        new(Tag.Parse(StandardLigatures), Off),
        .. Fs06Section65[2..],
    ];

    /// <summary>
    /// The set as (tag, value) pairs — the shape an assertion can state FS-06 §6.5 in without
    /// reaching for HarfBuzz's own types.
    /// </summary>
    /// <returns>The six pairs, in FS order.</returns>
    internal static IReadOnlyList<(string Tag, uint Value)> Describe() =>
        [.. Fs06Section65.Select(static feature => (feature.Tag.ToString(), feature.Value))];
}
