namespace Rendlio.NumberFormats;

/// <summary>
/// The engine cultures FS-02 §15.4 snapshots — the BCP-47 tags a host may name as the culture a
/// section without an explicit <c>[$-LCID]</c> renders in (§1, §15).
/// </summary>
/// <remarks>
/// <para>
/// The published half of <c>CultureData.g.cs</c>, and deliberately only the tags: a host choosing a
/// culture needs to know which ones exist, and the ten fields behind each one are the compiler's
/// business. FS-10 §2's <c>--culture</c> is the caller this exists for — the CLI has to refuse a
/// value before a conversion starts, and it cannot ask <c>CultureInfo</c> instead, because FS-02 §1
/// forbids the engine to read OS/ICU culture data at run time and because which tags an ICU build
/// knows differs between this project's two gated platforms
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
}
