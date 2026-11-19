using System.Diagnostics.CodeAnalysis;

namespace Rendlio.NumberFormats;

/// <summary>
/// The engine cultures FS-02 §15.4 snapshots — the BCP-47 tags a host may name as the culture a
/// section without an explicit <c>[$-LCID]</c> renders in (§1, §15).
/// </summary>
/// <remarks>
/// <para>
/// The published half of <c>CultureData.g.cs</c>: the tags a host may name, and — since RE-989 —
/// the row behind one. FS-10 §2's <c>--culture</c> is what both exist for, from its two ends. The
/// CLI has to <em>refuse</em> a value before a conversion starts, which needs the tags alone
/// (<see cref="SupportedTags"/>, <see cref="IsSupported"/>); the orchestrator has to <em>compose</em>
/// FS-03 §13's <c>RenderOptions</c>, which takes a <see cref="CultureSpec"/> and not a tag
/// (<see cref="TryGet"/>, whose own remarks carry the argument). Neither may ask
/// <c>CultureInfo</c> instead: FS-02 §1 forbids the engine to read OS/ICU culture data at run time,
/// and which tags an ICU build knows differs between this project's two gated platforms
/// (<c>docs/DEVELOPMENT.md</c> §6 row 3). The committed snapshot is the same answer everywhere.
/// </para>
/// <para>
/// <b>What a tag outside this set means is FS-02 OPEN-26</b>, not a question this type answers. §15
/// rule 3 sends an unknown <em>section</em> LCID to the engine culture, and that remedy is circular
/// when it is the engine culture itself that the snapshot has no row for. Refusing is the fallback
/// that ships; the row carries the reasoning and the discovery task.
/// </para>
/// </remarks>
public static class EngineCultures
{
    /// <summary>
    /// The snapshotted tags, in FS-02 §15.4's order — <c>en-US</c> first, which is §1's default.
    /// </summary>
    public static IReadOnlyList<string> SupportedTags { get; } =
        [.. CultureData.All.Select(static culture => culture.Bcp47)];

    /// <summary>
    /// Whether the snapshot carries a culture for a tag.
    /// </summary>
    /// <param name="bcp47">The tag, as FS-02 §15.4 spells it.</param>
    /// <returns>Whether §15.4 carries it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bcp47"/> is null.</exception>
    /// <remarks>
    /// Ordinal, which is the lookup <c>CultureData</c> itself performs: FS-02 pins no case-folding
    /// rule for culture tags, so <c>en-us</c> misses rather than being silently accepted. Folding
    /// invented here would be a rule FS-10 §9 then has to keep for ever.
    /// </remarks>
    public static bool IsSupported(string bcp47)
    {
        ArgumentNullException.ThrowIfNull(bcp47);
        return CultureData.TryGet(bcp47, out _);
    }

    /// <summary>
    /// The snapshotted culture for a tag — §15.4's row, which is the only culture data this engine
    /// may read (FS-02 §1).
    /// </summary>
    /// <param name="bcp47">The tag, as §15.4 spells it.</param>
    /// <param name="culture">The row, when the snapshot carries one.</param>
    /// <returns>Whether §15.4 carries it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bcp47"/> is null.</exception>
    /// <remarks>
    /// <para>
    /// <b>Why the published half grew past the tags (RE-989).</b> This type's remarks argued that
    /// the ten fields behind a tag are the compiler's business, and that held while the only
    /// consumer outside this module was a CLI <em>refusing</em> a value before a run began. The
    /// orchestrator is a second consumer with a different need: FS-03 §13's <c>RenderOptions</c>
    /// takes a <see cref="CultureSpec"/> and not a tag — deliberately, so that the same object which
    /// compiled the workbook's number formats formats §11.2's header date — and <c>Rendlio.Engine</c>
    /// composes that record from FS-10 §2's <c>--culture</c> value. There is no route from the one to
    /// the other except this one, and the alternative a host would otherwise reach for is
    /// <c>CultureInfo</c>, which FS-02 §1 forbids outright because it makes a rendered page a
    /// function of the host's ICU build.
    /// </para>
    /// <para>
    /// Ordinal, like <see cref="IsSupported"/>, and returning the shared instance rather than a copy
    /// — see <see cref="CultureSpec.EnUs"/>'s remarks on why the arrays it holds must not be written
    /// through. A tag the snapshot has no row for is <b>FS-02 OPEN-26</b> and this method answers it
    /// no more than <see cref="IsSupported"/> does: it reports the miss, and the caller refuses.
    /// </para>
    /// </remarks>
    public static bool TryGet(string bcp47, [NotNullWhen(true)] out CultureSpec? culture)
    {
        ArgumentNullException.ThrowIfNull(bcp47);

        bool found = CultureData.TryGet(bcp47, out CultureSpec resolved);
        culture = found ? resolved : null;
        return found;
    }
}
