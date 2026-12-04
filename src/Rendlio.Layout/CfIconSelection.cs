using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Why FS-04 §5.10 will not apply an <c>iconSet</c> rule, and what the report owes for it.
/// </summary>
/// <param name="Code">
/// <see cref="CfWarnings.UnknownIconSet"/> (W2508), or <see langword="null"/> where FS-04's
/// Warning-codes table has no row for the shape — Open 32's count mismatch, which carries the
/// feature occurrence alone on the precedent Open 16 set for <c>cellIs</c>.
/// </param>
/// <param name="MessageArgument">W2508's <c>{name}</c> hole. Empty when <paramref name="Code"/> is null.</param>
/// <param name="Detail">The FS-09 §3 detail the <c>F-CF-icon-set</c> occurrence carries.</param>
internal readonly record struct CfIconRefusal(string? Code, string MessageArgument, string Detail);

/// <summary>
/// FS-04 §5.10's semantics: which built-in set an <c>@iconSet</c> names, whether the section
/// applies the rule at all, and which glyph a numeric cell selects.
/// </summary>
/// <remarks>
/// <para><b>Two questions, and the split is §4's.</b> <see cref="Refusal"/> is a function of the
/// rule alone — its set name and how many value objects it states — and is answered once, when the
/// sheet's rules are collected, so a rule covering ten thousand cells owes the report one entry.
/// <see cref="Select"/> needs the cell's value and the rule's statistics and runs per cell. It is
/// the same division <see cref="CfCfvo"/> already draws, and for the same reason: a rule that is
/// not going to be applied must not force a walk of the sheet to be reported.</para>
/// <para><b>The set table is the asset's, not this file's.</b> <c>spec/icons/cf-icons.json</c>
/// carries both halves of §5.10's table — the glyph geometry per icon id and which ids each set
/// names in threshold order — so an unknown name is a failed lookup in the one copy rather than a
/// second list here that could drift from it (<see cref="CfIconAsset"/> says why). The lookup is
/// ordinal and case-sensitive, which is that type's documented rule.</para>
/// <para><b>The x14 names resolve like any other row.</b> §5.10's table "is the resolver domain"
/// and it includes <c>3Triangles</c>, <c>3Stars</c> and <c>5Boxes</c>, so a classic
/// <c>@iconSet</c> naming one of them is found here and renders from the asset. W2508 is for names
/// outside the table, and an <c>x14:cfIcon</c> custom list is a different fact again — reported by
/// FS-04 §1's twin merge as W2507 plus an approximated <c>F-CF-icon-custom</c>, which changes what
/// the report says and not what is drawn.</para>
/// </remarks>
internal static class CfIconSelection
{
    /// <summary>FS-09 §3 detail for a rule whose <c>@iconSet</c> is outside §5.10's table.</summary>
    internal const string UnknownSetDetail =
        "the @iconSet names a set outside FS-04 §5.10's table, which is the whole of this engine's "
        + "icon vocabulary; the rule is not applied";

    /// <summary>
    /// Whether FS-04 §5.10 declines to apply <paramref name="icons"/>, and what the report owes.
    /// </summary>
    /// <param name="icons">The rule's <c>iconSet</c> child.</param>
    /// <returns>The refusal, or <see langword="null"/> when §5.10 applies the rule.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="icons"/> is null.</exception>
    /// <remarks>
    /// <para>The unknown name is tested first, because a set that is not in the table has no icon
    /// count to compare a cfvo count against — "n" would name one number instead of two, and the
    /// count message would have nothing to print on its right-hand side.</para>
    /// <para><b>The count mismatch is FS-04 Open 32.</b> §5.10 requires n cfvos for n icons and
    /// says nothing about a rule that writes a different number, and its <c>idx</c> walk cannot be
    /// evaluated while <c>n</c> names two: taking the icon count drops or invents a threshold, and
    /// taking the cfvo count asks the set for a glyph it does not have. The documented fallback is
    /// the row's — the rule is not applied — and it carries <b>no warning code</b>, because FS-04's
    /// table has none for the shape and §5's ban on inventing a W25xx is absolute. The feature
    /// occurrence is still a <see cref="Rendlio.Report.ReportBuilder"/> entry at the moment of
    /// decision (FS-09) and still moves the run to exit 2.</para>
    /// </remarks>
    internal static CfIconRefusal? Refusal(IconSetSpec icons)
    {
        ArgumentNullException.ThrowIfNull(icons);

        if (!CfIcons.Asset.TryGetSet(icons.SetName, out CfIconSet? set))
        {
            return new CfIconRefusal(CfWarnings.UnknownIconSet, icons.SetName, UnknownSetDetail);
        }

        return icons.Cfvos.Count == set.Icons.Count
            ? null
            : new CfIconRefusal(Code: null, MessageArgument: string.Empty, CountMismatchDetail(icons, set));
    }

    /// <summary>
    /// FS-04 §5.10's glyph for one numeric cell: the threshold walk, and <c>@reverse</c> over it.
    /// </summary>
    /// <param name="icons">The rule's <c>iconSet</c> child, one <see cref="Refusal"/> has passed.</param>
    /// <param name="statistics">The rule's §4 statistics, which its thresholds resolve against.</param>
    /// <param name="value">The cell's cached numeric value — §5.10's <c>v</c>.</param>
    /// <returns>§5.10's <c>idx</c>, and the icon id the set names once <c>@reverse</c> is applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="icons"/> or <paramref name="statistics"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="icons"/> names no built-in set, or states a cfvo count its set does not
    /// take — both of which <see cref="Refusal"/> has already withheld the rule for.
    /// </exception>
    /// <remarks>
    /// <para><b>The first cfvo is never resolved.</b> §5.10: "the first is by convention
    /// <c>percent 0</c> and is taken literally". The walk's <c>i == 0</c> clause answers true on
    /// its own, so <c>t_0</c> is not read — which is what makes "taken literally" observable: a
    /// first cfvo that would resolve to something else through §4 changes no cell's icon.</para>
    /// <para><b>Downward, and the first hit wins.</b> §5.10 asks for "the largest i" and says to
    /// "walk from i = n−1 downward", so the loop returns at its first satisfied comparison rather
    /// than keeping a maximum — the two are the same answer, and the FS states the order.</para>
    /// <para><b>A null threshold is unreachable here.</b> <see cref="CfCfvo.Resolve"/> returns null
    /// only where §4's definition has no value, which needs a domain holding no number; a numeric
    /// cell a rule covers is inside that rule's own domain by construction (the domain is the range
    /// union intersected with the used range, and a cell holding a cached value is inside the used
    /// range). The comparison is written to answer false for one anyway, because the alternative is
    /// a throw on a paint path and because false is the reading that leaves <c>idx</c> where the
    /// walk found it rather than inventing a position.</para>
    /// <para><b><c>reverse</c> remaps the glyph and not the thresholds.</b> §5.10 says so in
    /// parentheses, and it is the whole content of the flag: <c>idx</c> is computed from the
    /// thresholds exactly as it would be without it, and only the lookup into the set is mirrored.
    /// </para>
    /// </remarks>
    /// <param name="prepared">
    /// The rule's §4 <c>formula</c> thresholds, resolved once through the external engine and
    /// positional against <paramref name="icons"/>'s cfvos.
    /// </param>
    internal static (int Index, string IconId) Select(
        IconSetSpec icons,
        CfRangeStatistics statistics,
        double value,
        CfPreparedRule? prepared = null)
    {
        ArgumentNullException.ThrowIfNull(icons);
        ArgumentNullException.ThrowIfNull(statistics);

        CfIconSet set = Resolved(icons);

        int index = 0;
        for (int at = icons.Cfvos.Count - 1; at >= 1; at--)
        {
            Cfvo cfvo = icons.Cfvos[at];
            if (CfCfvo.Resolve(cfvo, statistics, prepared?.ThresholdAt(at)) is double threshold
                && (cfvo.Gte ? value >= threshold : value > threshold))
            {
                index = at;
                break;
            }
        }

        int position = icons.Reverse ? set.Icons.Count - 1 - index : index;
        return (index, set.Icons[position].Id);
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

    /// <summary>The FS-09 §3 detail Open 32's count mismatch reports, naming both counts.</summary>
    private static string CountMismatchDetail(IconSetSpec icons, CfIconSet set) => string.Create(
        CultureInfo.InvariantCulture,
        $"the iconSet rule states {icons.Cfvos.Count} conditional-format value objects and "
        + $"'{set.Name}' takes {set.Icons.Count} (FS-04 §5.10, OPEN-32); the rule is not applied");

    /// <summary>
    /// The set an applied rule names, with the contradiction spelled out for a caller that skipped
    /// <see cref="Refusal"/>.
    /// </summary>
    private static CfIconSet Resolved(IconSetSpec icons)
    {
        if (!CfIcons.Asset.TryGetSet(icons.SetName, out CfIconSet? set))
        {
            throw new InvalidOperationException(
                $"An iconSet rule naming '{icons.SetName}' reached FS-04 §5.10's threshold walk. "
                + "CfRuleCollection refuses an unknown set name with W2508 before any cell is "
                + "looked at, so the two decisions are the same lookup and cannot disagree.");
        }

        return icons.Cfvos.Count == set.Icons.Count
            ? set
            : throw new InvalidOperationException(
                FormattableString.Invariant(
                    $"An iconSet rule stating {icons.Cfvos.Count} cfvos against '{set.Name}''s {set.Icons.Count} icons ")
                + "reached FS-04 §5.10's threshold walk. Open 32's fallback withholds such a rule "
                + "when the sheet's rules are collected.");
    }
}
