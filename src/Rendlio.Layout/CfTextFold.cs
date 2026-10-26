namespace Rendlio.Layout;

/// <summary>
/// The one culture-invariant case fold FS-04 §5.1, §5.2 and §5.4 compare text through.
/// </summary>
/// <remarks>
/// <para><b>One primitive, named once.</b> §5.1 asks for "ordinal comparison of the two strings
/// after Unicode simple case folding (culture-invariant)", §5.2 folds both the needle and the cell
/// text, and §5.4 keys duplicate detection on <c>caseFold(s)</c>. Three sections, one rule — so it
/// lives here and every one of them calls it, rather than each spelling a
/// <see cref="StringComparison"/> of its own and drifting.</para>
/// <para><b>The primitive is <see cref="StringComparison.OrdinalIgnoreCase"/>, and it is exposed
/// as a comparison rather than as a fold <em>key</em>.</b> That is a measured choice, not a
/// stylistic one. A key would have to be <c>ToUpperInvariant</c>, and <c>ToUpperInvariant</c> is
/// not stable across the two globalization modes this engine is built for: on .NET 10.0.11,
/// <c>"ſ".ToUpperInvariant()</c> is <c>U+0053</c> under ICU and <c>U+017F</c> under
/// <c>InvariantGlobalization</c>, which the CLI and every test host set (root
/// <c>Directory.Build.props</c>). A fold key would therefore make duplicate detection depend on how
/// the host runtime was built, and FS-00 §3 R4 requires the opposite: identical input plus options
/// gives identical output. <see cref="StringComparison.OrdinalIgnoreCase"/> answers the same in
/// both modes for that code point and for every other one measured, so it is what the whole module
/// compares through. §5.4 groups with <see cref="Comparer"/>; it does not materialise a key.</para>
/// <para><b>Where it departs from Unicode simple case folding — FS-04 OPEN-12.</b> Ordinal
/// ignore-case is ordinal comparison after invariant simple <em>uppercasing</em>, and simple case
/// folding is not: five BMP code points fold onto an ordinary letter whose uppercase they do not
/// share, so folding calls them equal and this comparison does not.
/// <list type="bullet">
/// <item><description><c>U+212A</c> KELVIN SIGN vs <c>K</c>/<c>k</c></description></item>
/// <item><description><c>U+212B</c> ANGSTROM SIGN vs <c>Å</c>/<c>å</c></description></item>
/// <item><description><c>U+1E9E</c> LATIN CAPITAL LETTER SHARP S vs <c>ß</c></description></item>
/// <item><description><c>U+03F4</c> GREEK CAPITAL THETA SYMBOL vs <c>Θ</c>/<c>θ</c></description></item>
/// <item><description><c>U+2126</c> OHM SIGN vs <c>Ω</c>/<c>ω</c></description></item>
/// </list>
/// That is the complete BMP divergence set, enumerated rather than sampled, and
/// <c>CfTextFoldTests</c> pins every member of it in both directions so the set cannot grow or
/// shrink unnoticed. It is <b>not</b> silently corrected here: a bespoke folding table would be
/// this module inventing behaviour the FS does not state, which the project's first hard rule
/// forbids, so the divergence is recorded as FS-04 <b>OPEN-12</b> with a discovery task instead.
/// None of the five is reachable from the cases §5.1/§5.2/§5.4 name — the Turkish dotted and
/// dotless i, <c>ß</c> against <c>ss</c>, and Σ/σ/ς all agree with simple folding here.</para>
/// <para><b>No culture is ever read.</b> Ordinal comparisons do not consult the ambient culture —
/// the static "current" property of <see cref="System.Globalization.CultureInfo"/> — which is what
/// makes <c>tr-TR</c>'s dotted/dotless i a fact about the input rather than about the host. That
/// property is described here rather than spelled: <c>Fs03SeamContractTests</c>' ambient-read census
/// matches its nine literals against whole source files, comments included, so a doc comment that
/// spells one reads to a text scan exactly like the call site it is promising not to be.</para>
/// </remarks>
public static class CfTextFold
{
    /// <summary>
    /// The comparison §5.1, §5.2 and §5.4 fold through. Public so a sibling states the rule by
    /// naming this member rather than by repeating the enum value.
    /// </summary>
    public const StringComparison Comparison = StringComparison.OrdinalIgnoreCase;

    /// <summary>
    /// The same fold as an equality comparer — §5.4's vehicle, which groups cells by folded text
    /// instead of materialising the <c>"T:" + caseFold(s)</c> key the section sketches. See the
    /// remarks on this type for why the key itself is not offered.
    /// </summary>
    public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Whether two strings are equal under the fold (§5.1's Text vs Text comparison).</summary>
    /// <param name="left">One string, or <see langword="null"/>.</param>
    /// <param name="right">The other, or <see langword="null"/>.</param>
    /// <returns>Whether they fold alike. Two nulls are equal; a null and a string are not.</returns>
    public static bool AreEqual(string? left, string? right) => string.Equals(left, right, Comparison);

    /// <summary>Ordering of two strings under the fold (§5.1's ordinal comparison).</summary>
    /// <param name="left">One string, or <see langword="null"/>.</param>
    /// <param name="right">The other, or <see langword="null"/>.</param>
    /// <returns>A negative value, zero, or a positive value.</returns>
    public static int Compare(string? left, string? right) => string.Compare(left, right, Comparison);

    /// <summary>§5.2's <c>containsText</c>: whether the cell text holds the needle.</summary>
    /// <param name="text">The cell text.</param>
    /// <param name="needle">The rule's <c>@text</c>. An empty needle is held by every string.</param>
    /// <returns>Whether it is there.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool Contains(string text, string needle)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(needle);
        return text.Contains(needle, Comparison);
    }

    /// <summary>§5.2's <c>beginsWith</c>.</summary>
    /// <param name="text">The cell text.</param>
    /// <param name="needle">The rule's <c>@text</c>.</param>
    /// <returns>Whether the text starts with it.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool StartsWith(string text, string needle)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(needle);
        return text.StartsWith(needle, Comparison);
    }

    /// <summary>§5.2's <c>endsWith</c>.</summary>
    /// <param name="text">The cell text.</param>
    /// <param name="needle">The rule's <c>@text</c>.</param>
    /// <returns>Whether the text ends with it.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool EndsWith(string text, string needle)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(needle);
        return text.EndsWith(needle, Comparison);
    }
}
