using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.6's <c>aboveAverage</c>: is a cell's cached value on the far side of its rule's mean —
/// or of a whole number of sample standard deviations from it?
/// </summary>
/// <remarks>
/// <para><b>Two shapes, and <c>@equalAverage</c> belongs to one of them.</b> §5.6: "If
/// <c>@stdDev</c> s present (1–3): match <c>v &gt; m + s×stddev(V)</c> when <c>@aboveAverage=1</c>,
/// <c>v &lt; m − s×stddev(V)</c> when 0; <c>@equalAverage</c> ignored." So the attribute is not a
/// fifth variant of the standard-deviation branch — it is read on the plain branch only, where it
/// turns each strict comparison into its non-strict twin.</para>
/// <para><b>Undefined is answered, not approximated.</b> §4 makes the sample standard deviation
/// "undefined for n&lt;2 → rule matches nothing", and the mean undefined for an empty domain;
/// <see cref="CfRangeStatistics"/> reports both as <see langword="null"/> rather than as
/// <see cref="double.NaN"/> precisely so that this section can answer the sentence rather than
/// stumble into it. A NaN threshold would make every comparison false as well — the same answer
/// today, by accident, and a wrong one the moment a caller wanted to know why.</para>
/// <para><b>No epsilon.</b> §5.6's comparisons are stated over IEEE-754 doubles, as §5.1's are
/// ("IEEE-754 comparison, no epsilon"), so a value that lands exactly on <c>m</c> is decided by
/// <c>@equalAverage</c> and by nothing else.</para>
/// <para><b>The branch is "<c>@stdDev</c> present", and its <c>(1–3)</c> is read as a note on the
/// attribute rather than as a guard — FS-04 OPEN-27.</b> §5.6's arithmetic is total in <c>s</c>,
/// so <c>stdDev="5"</c> has an answer under it, and the section states no other; the two
/// alternatives — falling through to the plain branch, or refusing the rule — would each be a rule
/// this module invented. Every file Excel's own dialog writes states 1, 2 or 3, so the readings
/// differ only on hand-authored input.</para>
/// </remarks>
internal static class CfAboveAverage
{
    /// <summary>Whether §5.6 matches a cell holding <paramref name="value"/>.</summary>
    /// <param name="rule">The rule, with §7's statistics slot for its own range union.</param>
    /// <param name="value">The cell's cached value — the anchor cell's, for a merged region (§3).</param>
    /// <returns>Whether the rule matches.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static bool Matches(CfCompiledRule rule, CellValue value)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);

        // §5.6: "Non-numeric cells never match". Tested before the statistics slot is forced, so a
        // rule whose range covers only text costs no walk.
        if (CfMatcher.AsNumber(value) is not double number)
        {
            return false;
        }

        CfRangeStatistics statistics = rule.Statistics.Value;

        // §4's mean, undefined for n = 0. §5.6 opens "m = mean(V)" and every one of its six
        // comparisons is against m, so a domain holding no number has nothing for any of them to
        // be true of — vacuously no matches, whichever variant the rule states.
        if (statistics.Mean is not double mean)
        {
            return false;
        }

        bool above = rule.Rule.AboveAverage;

        if (rule.Rule.StdDev is not int deviations)
        {
            // "Without stdDev: aboveAverage=1: v > m (v ≥ m if equalAverage=1); aboveAverage=0:
            // v < m (v ≤ m if equalAverage=1)."
            bool orEqual = rule.Rule.EqualAverage;
            return above
                ? (orEqual ? number >= mean : number > mean)
                : (orEqual ? number <= mean : number < mean);
        }

        // §4: "stddev(V) … (sample; undefined for n<2 → rule matches nothing)", which §5.6 inherits
        // — with a standard deviation stated, a domain of one number states no threshold and the
        // rule matches no cell of it. Not the same as falling back to the plain branch: that would
        // silently render a rule the file did not write.
        if (statistics.StandardDeviation is not double deviation)
        {
            return false;
        }

        // "match v > m + s×stddev(V) when @aboveAverage=1, v < m − s×stddev(V) when 0;
        // @equalAverage is IGNORED" — so EqualAverage is not read on this branch at all.
        double offset = deviations * deviation;
        return above ? number > mean + offset : number < mean - offset;
    }
}
