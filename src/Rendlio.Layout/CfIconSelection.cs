using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.10's semantics: which built-in set an <c>@iconSet</c> names, and which glyph a numeric cell
/// selects.
/// </summary>
/// <remarks>
/// <para><b>Measured</b> (build 16.0.20625, <c>tools/oracle-probe/fs04-cf-paint-author.py</c>, sheets
/// <c>IconCount</c>, <c>IconFirst</c> and <c>NewerIcons</c>): rules whose set or whose number of thresholds
/// or of icons is not what the schema asks for, and rules whose first threshold some value does not reach,
/// over eight values from below zero to the highest.</para>
/// <para><b>The set table is the asset's, not this file's.</b> <c>spec/icons/cf-icons.json</c>
/// carries both halves of §5.10's table — the glyph geometry per icon id and which ids each set
/// names in threshold order. The lookup is ordinal and case-sensitive, which is that type's documented
/// rule.</para>
/// </remarks>
internal static class CfIconSelection
{
    /// <summary>The set of an <c>@iconSet</c> that names none, which is also the attribute's default.</summary>
    internal const string DefaultSetName = "3TrafficLights1";

    /// <summary>
    /// The icon id of a cell that shows none: its position's <c>x14:cfIcon</c> is of the set <c>NoIcons</c>, or
    /// its value does not reach the first threshold.
    /// </summary>
    internal const string NoIcon = "none";

    /// <summary>The set an <c>x14:cfIcon</c> names to show nothing.</summary>
    private const string NoIconsSet = "NoIcons";

    /// <summary>The three names only the x14 element has (§5.10's table).</summary>
    private static readonly string[] ExtensionSets = ["3Triangles", "3Stars", "5Boxes"];

    /// <summary>Whether Excel knows the name a rule's <c>@iconSet</c> states.</summary>
    /// <param name="icons">The rule's icon set.</param>
    /// <returns>
    /// Whether it does. On the classic element it knows neither <c>3Triangles</c>, <c>3Stars</c> nor
    /// <c>5Boxes</c>, and writes none of them there.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="icons"/> is null.</exception>
    internal static bool Knows(IconSetSpec icons)
    {
        ArgumentNullException.ThrowIfNull(icons);
        return (icons.Newer || !ExtensionSets.Contains(icons.SetName, StringComparer.Ordinal))
            && CfIcons.Asset.TryGetSet(NameOf(icons), out _);
    }

    /// <summary>Whether every icon a custom set names is one, or the set is not a custom one.</summary>
    /// <param name="icons">The rule's icon set.</param>
    /// <exception cref="ArgumentNullException"><paramref name="icons"/> is null.</exception>
    /// <remarks>Excel does not open a workbook in which one is not. The set's own icon stands there then.</remarks>
    internal static bool KnowsCustomIcons(IconSetSpec icons)
    {
        ArgumentNullException.ThrowIfNull(icons);
        return icons.CustomIcons?.All(static icon => IdOf(icon) is not null) ?? true;
    }

    /// <summary>
    /// FS-04 §5.10's glyph for one numeric cell: the threshold walk, and <c>@reverse</c> over it.
    /// </summary>
    /// <param name="icons">The rule's <c>iconSet</c> child.</param>
    /// <param name="statistics">The rule's §4 statistics, which its thresholds resolve against.</param>
    /// <param name="value">The cell's cached numeric value — §5.10's <c>v</c>.</param>
    /// <param name="prepared">
    /// The rule's §4 <c>formula</c> thresholds, resolved once through the external engine and
    /// positional against <paramref name="icons"/>'s cfvos.
    /// </param>
    /// <returns>
    /// §5.10's <c>idx</c>, and the icon id the set names once <c>@reverse</c> is applied; −1 and
    /// <see cref="NoIcon"/> for a value that reaches no threshold.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="icons"/> or <paramref name="statistics"/> is null.</exception>
    /// <remarks>
    /// <para><b>The set says how many positions there are, and not the file.</b> A threshold past the
    /// set's last position is not read. A position without a threshold is one the value takes when it is
    /// above zero. A custom set is one of so many positions too, which show the icons it names, and its own
    /// where it names none.</para>
    /// <para><b>The first cfvo counts like the others.</b> Excel writes <c>percent 0</c> there, which every
    /// value reaches. Where a file states something else, a value below it has no icon, and the rule has the
    /// cell all the same: no later icon rule draws in it (measured).</para>
    /// <para><b><c>min</c> and <c>max</c> are zero here</b>, at every position and whatever number stands beside
    /// them (measured). No dialog of Excel writes them into an icon set.</para>
    /// <para><b>A null threshold is unreachable here.</b> <see cref="CfCfvo.Resolve"/> returns null
    /// only where §4's definition has no value, which needs a domain holding no number; a numeric
    /// cell a rule covers is inside that rule's own domain by construction. The comparison is written to
    /// answer false for one anyway, because the alternative is a throw on a paint path.</para>
    /// <para><b><c>reverse</c> remaps the glyph and not the thresholds.</b> §5.10 says so in
    /// parentheses, and it is the whole content of the flag: <c>idx</c> is computed from the
    /// thresholds exactly as it would be without it, and only the lookup into the set is mirrored. A
    /// custom set is not mirrored at all, neither the icons it names nor its own in their place: Excel writes
    /// them in the order they are to stand in (measured).</para>
    /// </remarks>
    internal static (int Index, string IconId) Select(
        IconSetSpec icons,
        CfRangeStatistics statistics,
        double value,
        CfPreparedRule? prepared = null)
    {
        ArgumentNullException.ThrowIfNull(icons);
        ArgumentNullException.ThrowIfNull(statistics);

        CfIconSet set = SetOf(icons);

        int index = set.Icons.Count - 1;
        while (index >= 0 && !Reaches(index))
        {
            index--;
        }

        if (index < 0)
        {
            return (index, NoIcon);
        }

        int position = icons.Reverse && icons.CustomIcons is null ? set.Icons.Count - 1 - index : index;
        string? custom = icons.CustomIcons is { } named && index < named.Count ? IdOf(named[index]) : null;
        return (index, custom ?? set.Icons[position].Id);

        bool Reaches(int at)
        {
            if (at >= icons.Cfvos.Count)
            {
                return value > 0d;
            }

            Cfvo cfvo = icons.Cfvos[at];
            double? resolved = cfvo.Type is CfvoType.Min or CfvoType.Max
                ? 0d
                : CfCfvo.Resolve(cfvo, statistics, prepared?.ThresholdAt(at));
            return resolved is double threshold && (cfvo.Gte ? value >= threshold : value > threshold);
        }
    }

    /// <summary>
    /// The glyph an icon id names, for the paint site — the same asset the id was selected out of.
    /// </summary>
    /// <param name="iconId">An id from <see cref="Select"/>.</param>
    /// <returns>The glyph, whose layers <see cref="CfIcon.ToFillPathOps"/> places in a box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="iconId"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The asset declares no such id.</exception>
    internal static CfIcon Glyph(string iconId)
    {
        ArgumentNullException.ThrowIfNull(iconId);

        return CfIcons.Asset.TryGetIcon(iconId, out CfIcon? icon)
            ? icon
            : throw new InvalidOperationException(
                $"'{CfIcons.SourcePath}' declares no icon '{iconId}'. Every id this module hands "
                + "out came from that asset's own set table, so an id it cannot resolve is a "
                + "contradiction rather than a lookup that can fail.");
    }

    /// <summary>The icon an <c>x14:cfIcon</c> names, or null when there is no such icon.</summary>
    private static string? IdOf(CfCustomIcon icon) =>
        icon.SetName == NoIconsSet ? NoIcon
        : CfIcons.Asset.TryGetSet(icon.SetName, out CfIconSet? set) && icon.IconId < set.Icons.Count
            ? set.Icons[icon.IconId.Value].Id
            : null;

    /// <summary>The set's name; an x14 set of the name <c>NoIcons</c> has the three arrows (measured).</summary>
    private static string NameOf(IconSetSpec icons) =>
        icons is { Newer: true, SetName: NoIconsSet } ? "3Arrows" : icons.SetName;

    /// <summary>The set a rule draws from, which is the default one for a name that stands for none.</summary>
    private static CfIconSet SetOf(IconSetSpec icons) =>
        CfIcons.Asset.TryGetSet(Knows(icons) ? NameOf(icons) : DefaultSetName, out CfIconSet? set)
            ? set
            : throw new InvalidOperationException(
                $"'{CfIcons.SourcePath}' declares no set '{DefaultSetName}', which FS-04 §5.10 falls back to.");
}
