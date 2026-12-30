using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.10's semantics: which built-in set an <c>@iconSet</c> names, and which glyph a numeric cell
/// selects.
/// </summary>
/// <remarks>
/// <para><b>Measured</b> (build 16.0.20625, <c>tools/oracle-probe/fs04-cf-paint-author.py</c>, sheet
/// <c>IconCount</c>): eleven rules whose set or whose number of thresholds is not what the schema asks
/// for, over eight values from below zero to the highest. No shape of an <c>iconSet</c> is refused.</para>
/// <para><b>The set table is the asset's, not this file's.</b> <c>spec/icons/cf-icons.json</c>
/// carries both halves of §5.10's table — the glyph geometry per icon id and which ids each set
/// names in threshold order. The lookup is ordinal and case-sensitive, which is that type's documented
/// rule.</para>
/// </remarks>
internal static class CfIconSelection
{
    /// <summary>The set of an <c>@iconSet</c> that names none, which is also the attribute's default.</summary>
    internal const string DefaultSetName = "3TrafficLights1";

    /// <summary>The three names only the x14 element has (§5.10's table).</summary>
    private static readonly string[] ExtensionSets = ["3Triangles", "3Stars", "5Boxes"];

    /// <summary>Whether a classic <c>@iconSet</c> has this name.</summary>
    /// <param name="setName">The name the file states.</param>
    /// <returns>
    /// Whether it does. Excel does not know <c>3Triangles</c>, <c>3Stars</c> and <c>5Boxes</c> on the
    /// classic element, where it writes none of them.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="setName"/> is null.</exception>
    internal static bool Knows(string setName)
    {
        ArgumentNullException.ThrowIfNull(setName);
        return !ExtensionSets.Contains(setName, StringComparer.Ordinal)
            && CfIcons.Asset.TryGetSet(setName, out _);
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
    /// <returns>§5.10's <c>idx</c>, and the icon id the set names once <c>@reverse</c> is applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="icons"/> or <paramref name="statistics"/> is null.</exception>
    /// <remarks>
    /// <para><b>The set says how many positions there are, and not the file.</b> A threshold past the
    /// set's last position is not read. A position without a threshold is one the value takes when it is
    /// above zero.</para>
    /// <para><b>The first cfvo is never resolved.</b> §5.10: "the first is by convention
    /// <c>percent 0</c> and is taken literally". The walk ends above it, so <c>t_0</c> is not read —
    /// a first cfvo that would resolve to something else through §4 changes no cell's icon.</para>
    /// <para><b>A null threshold is unreachable here.</b> <see cref="CfCfvo.Resolve"/> returns null
    /// only where §4's definition has no value, which needs a domain holding no number; a numeric
    /// cell a rule covers is inside that rule's own domain by construction. The comparison is written to
    /// answer false for one anyway, because the alternative is a throw on a paint path.</para>
    /// <para><b><c>reverse</c> remaps the glyph and not the thresholds.</b> §5.10 says so in
    /// parentheses, and it is the whole content of the flag: <c>idx</c> is computed from the
    /// thresholds exactly as it would be without it, and only the lookup into the set is mirrored.
    /// </para>
    /// </remarks>
    internal static (int Index, string IconId) Select(
        IconSetSpec icons,
        CfRangeStatistics statistics,
        double value,
        CfPreparedRule? prepared = null)
    {
        ArgumentNullException.ThrowIfNull(icons);
        ArgumentNullException.ThrowIfNull(statistics);

        CfIconSet set = SetOf(icons.SetName);

        int index = 0;
        for (int at = set.Icons.Count - 1; at >= 1; at--)
        {
            if (Reaches(at))
            {
                index = at;
                break;
            }
        }

        int position = icons.Reverse ? set.Icons.Count - 1 - index : index;
        return (index, set.Icons[position].Id);

        bool Reaches(int at)
        {
            if (at >= icons.Cfvos.Count)
            {
                return value > 0d;
            }

            Cfvo cfvo = icons.Cfvos[at];
            return CfCfvo.Resolve(cfvo, statistics, prepared?.ThresholdAt(at)) is double threshold
                && (cfvo.Gte ? value >= threshold : value > threshold);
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

    /// <summary>The set a name stands for, and the default one's for a name that stands for none.</summary>
    private static CfIconSet SetOf(string setName) =>
        CfIcons.Asset.TryGetSet(Knows(setName) ? setName : DefaultSetName, out CfIconSet? set)
            ? set
            : throw new InvalidOperationException(
                $"'{CfIcons.SourcePath}' declares no set '{DefaultSetName}', which FS-04 §5.10 falls back to.");
}
