using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.6's <c>aboveAverage</c>: is a cell's cached value on the far side of its rule's mean —
/// or a whole number of standard deviations from it?
/// </summary>
/// <remarks>
/// <para><b>Two shapes, and <c>@equalAverage</c> belongs to one of them.</b> With a <c>@stdDev</c> a
/// value that stands on the bound itself matches, whatever <c>@equalAverage</c> says; without one the
/// attribute decides it. And an error anywhere in the range takes the rule with a <c>@stdDev</c> out,
/// while the plain average leaves errors out of the sum (all measured, sheets <c>Average</c>,
/// <c>AverageFew</c> and <c>AverageEdge</c>).</para>
/// <para><b>No epsilon.</b> §5.6's comparisons are stated over IEEE-754 doubles, as §5.1's are
/// ("IEEE-754 comparison, no epsilon").</para>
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

        if (statistics.StandardDeviation is not double deviation || statistics.HoldsAnError)
        {
            return false;
        }

        // The bound itself is in, and @equalAverage is not read.
        double offset = deviations * deviation;
        return above ? number >= mean + offset : number <= mean - offset;
    }
}
