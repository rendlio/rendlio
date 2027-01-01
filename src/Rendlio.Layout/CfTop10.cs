using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.5's <c>top10</c>: is a cell's cached value at or beyond the <c>k</c>-th of its rule's
/// statistics domain, sorted the way <c>@bottom</c> asks for?
/// </summary>
/// <remarks>
/// <para><b>Two branches for <c>k</c>, and they do not agree about zero.</b> §5.5:
/// "<c>k = @rank</c> if <c>@percent=0</c>, else <c>k = max(1, floor(n × rank / 100))</c> — the
/// percent branch never yields 0, so a percent rule always matches at least one numeric cell".
/// That <c>max(1, ·)</c> is not a guard against an empty answer: it is measured (FS-04 Open 5,
/// resolved), and it is what makes <c>@rank="0"</c> mean <b>one</b> cell on the percent branch and
/// <b>every</b> numeric cell on the plain one. Both are the same stated zero, read literally on
/// each branch, because <c>@rank</c> carries no default a stated zero is replaced by.</para>
/// <para><b>Statistics, not a second walk.</b> <c>n</c> and the sorted values are §4's, off the
/// rule's own <see cref="CfCompiledRule.Statistics"/> slot — the buffer §8 names <c>top10</c> in
/// its exception for, shared with §4's percentile rather than duplicated
/// (<see cref="CfRangeStatistics.Ascending"/>). So the domain is walked at most once per rule
/// however many of its cells are evaluated, and the threshold is the same number for all of
/// them.</para>
/// <para><b><c>k</c> is computed in <see cref="long"/> arithmetic.</b> <c>@rank</c> is an
/// <c>xsd:unsignedInt</c> the parse admits up to <see cref="int.MaxValue"/> and <c>n</c> reaches
/// four million under §8's cap, so <c>n × rank</c> overflows <see cref="int"/> on files this engine
/// has to answer for. Integer division by 100 over two non-negative operands <em>is</em> §5.5's
/// <c>floor</c>, exactly, where <c>Math.Floor</c> over a <c>double</c> quotient would round the
/// product first and could land a rank on the wrong side of an integer.</para>
/// </remarks>
internal static class CfTop10
{
    /// <summary>Whether §5.5 matches a cell holding <paramref name="value"/>.</summary>
    /// <param name="rule">The rule, with §7's statistics slot for its own range union.</param>
    /// <param name="value">The cell's cached value — the anchor cell's, for a merged region (§3).</param>
    /// <param name="cell">The cell, for a rule that a pivot table has worked out for each of its groups.</param>
    /// <returns>Whether the rule matches.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// A rule stating no usable <c>@rank</c> matches nothing — FS-04 OPEN-26's documented fallback;
    /// see <see cref="RankOf"/>. The refusal is reported once per rule by
    /// <see cref="CfRuleCollection"/>, not here.
    /// </remarks>
    internal static bool Matches(CfCompiledRule rule, CellValue value, CellRef cell)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);

        // §5.5: "Non-numeric cells never match". Tested before the statistics slot is forced, so a
        // rule whose range covers only text costs no walk.
        if (CfMatcher.AsNumber(value) is not double number)
        {
            return false;
        }

        double? bound = rule.Groups is { } groups ? groups.BoundOf(cell) : BoundOf(rule.Rule, rule.Statistics.Value);

        // "match: v ≥ threshold (bottom: v ≤ threshold). Ties beyond k are INCLUDED." The inclusion
        // is the comparison itself — a rule that counted cells instead would have to decide which
        // of two equal values to drop, and §5.5 says neither is dropped.
        return rule.Rule.Bottom ? number <= bound : number >= bound;
    }

    /// <summary>§5.5's threshold: the value at which a cell of the rule's domain, or of one of its groups, begins to match.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="statistics">The domain's statistics, or the group's.</param>
    /// <returns>
    /// The threshold, an infinity where every numeric cell matches, or <see langword="null"/> where none does.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static double? BoundOf(CfRule rule, CfRangeStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(statistics);
        if (RankOf(rule) is not int rank)
        {
            return null;
        }

        IReadOnlyList<double> ascending = statistics.Ascending;
        int count = ascending.Count;

        if (count == 0)
        {
            // No numeric cell is in scope, so there is no k-th element and nothing to compare
            // against. Unreachable from a cell that got past the numeric test above and lies inside
            // the rule's own ranges — §4's domain holds it — and answered rather than asserted,
            // because "the value is in the domain" is FS-01's used-range invariant and not this
            // section's to enforce.
            return null;
        }

        long selected = Selected(rank, rule.Percent, count);

        // §5.5: "k ≥ n → all numeric cells match", and Open 5's "a plain k = 0 behaves as k ≥ n
        // does" — with "a k below 0 … treat it as this clause's k = 0", which the schema's unsigned
        // @rank makes unreachable anyway. The k = n case also falls out of the general arm below
        // (the n-th of a descending sort is the minimum, and every value is ≥ it); it is written
        // out because §5.5 writes it out.
        if (selected <= 0 || selected >= count)
        {
            return rule.Bottom ? double.PositiveInfinity : double.NegativeInfinity;
        }

        // "Sort descending (@bottom=1: ascending); threshold = the k-th element". One ascending
        // buffer serves both: the k-th descending is the (n−k+1)-th ascending, which is index n−k.
        return ascending[(int)(rule.Bottom ? selected - 1 : count - selected)];
    }

    /// <summary>
    /// §5.5's <c>k</c> for a rule over a domain of <paramref name="count"/> numeric values.
    /// </summary>
    /// <param name="rank">The rule's <c>@rank</c>.</param>
    /// <param name="percent">Its <c>@percent</c>.</param>
    /// <param name="count">§4's <c>n</c>.</param>
    /// <returns>
    /// <c>k</c>. Not clamped to <paramref name="count"/> — §5.5 states what a <c>k</c> at or past
    /// <c>n</c> means, and clamping would erase the difference between "the whole domain" and
    /// "the last element".
    /// </returns>
    internal static long Selected(int rank, bool percent, int count) =>
        percent ? Math.Max(1, (long)count * rank / 100) : rank;

    /// <summary>
    /// The rule's <c>@rank</c>, or <see langword="null"/> where §5.5 has no <c>k</c> to compute.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The rank, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    /// <remarks>
    /// <b>FS-04 OPEN-26.</b> <c>@rank</c> is optional in ECMA-376's <c>CT_CfRule</c> and §2's
    /// <see cref="CfRule.Rank"/> is nullable, so <c>&lt;cfRule type="top10" priority="1"/&gt;</c>
    /// is a shape a producer can write — and FS-01's reader also lands a malformed <c>@rank</c>
    /// here as null, having already said so with W2010. §5.5 defines <c>k</c> as that attribute and
    /// gives it no default, and Open 5's resolution is explicit that a <em>stated</em> zero is not
    /// a substitute for one: the two candidate readings — absent as 0, which matches every numeric
    /// cell, and absent as Excel's UI default 10 — differ on nearly every cell of the range rather
    /// than at an edge. Neither is available by inference, so the documented fallback is the row's:
    /// the rule is not applied. It matches no cell, and the refusal is reported <c>unsupported</c>
    /// against <c>F-CF-top10</c> when the sheet's rules are collected, so it is not silent.
    /// </remarks>
    internal static int? RankOf(CfRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return rule.Rank;
    }
}
