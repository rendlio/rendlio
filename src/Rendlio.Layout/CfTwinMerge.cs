using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §1's x14 twin merge, as a seam: the pre-pass that runs between §3 step 1's collection and
/// step 2's sort, turning the classic rules plus the sheet's unmerged <c>x14:cfRule</c> carriers
/// into the rules the rest of the module evaluates.
/// </summary>
/// <remarks>
/// <para>A seam rather than a call, because the merge is a sibling of this child in the FS-04
/// front and the two land separately. Every call site — <see cref="CfRuleCollection"/> and through
/// it <see cref="CfEvaluator"/> — already threads an implementation, so landing the real one is
/// one constructor argument and no reshaping.</para>
/// <para>What the implementation owes, when it lands: §1's twin key on <em>both</em> halves
/// (<c>x14:cfRule/@id</c> against <see cref="CfRule.TwinId"/>, ASCII case-insensitively, and
/// <c>xm:sqref</c> against <see cref="CfRule.Ranges"/> compared as a cell set), the override rule
/// ("the x14 attributes it <em>states</em> override the classic ones … an attribute the x14
/// element omits overrides nothing"), and W2514 for a twin that selects no single classic rule.
/// </para>
/// </remarks>
public interface ICfTwinMerge
{
    /// <summary>Merges the sheet's x14 twins onto its classic rules.</summary>
    /// <param name="rules">The sheet's <c>cfRule</c>s in document order — §3 step 1's list, unsorted.</param>
    /// <param name="twins">The sheet's <c>x14:cfRule</c> carriers, parsed and unmerged (FS-01 §3).</param>
    /// <param name="sheetName">The sheet's name, for W2514's location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>
    /// The rules to sort and evaluate, in the same document order. A merge replaces a rule's
    /// <see cref="CfRule.DataBar"/>; it never adds, drops or reorders one.
    /// </returns>
    public IReadOnlyList<CfRule> Merge(
        IReadOnlyList<CfRule> rules,
        IReadOnlyList<CfRuleExtension> twins,
        string sheetName,
        ReportBuilder report);
}

/// <summary>
/// The identity pre-pass: the rules go through untouched and no twin is read.
/// </summary>
/// <remarks>
/// <para>This is the honest state of the front until FS-04 §1's merge child lands, and it is not a
/// silent approximation: FS-01 parses the x14 side into <see cref="CfRuleExtension"/> and
/// <em>nothing is lost</em> — the classic rule still carries the 10/90/1 the file stated, and
/// <see cref="DataBarSpec"/>'s ten x14-only members already hold §1's classic default column,
/// which the oracle rig measured (FS-04 Open 9, resolved). So a twinless bar renders exactly as it
/// will after the merge lands, and a bar <em>with</em> a twin renders from its classic attributes
/// until then. No W2514 is owed either, because §1 raises it for a twin that cannot be matched and
/// this pass matches none — reporting one here would say the file was malformed when what is
/// missing is our own code.</para>
/// <para>Whether a rule's x14 half is being ignored is a fact FS-04 §1's child reports when it
/// lands; a code for "the merge has not been implemented" is not in FS-04's table and would be
/// this module inventing one (FS-00 §8: W25xx is FS-04's, and a new case extends the FS table
/// first).</para>
/// </remarks>
public sealed class CfIdentityTwinMerge : ICfTwinMerge
{
    /// <summary>The shared instance; the type holds no state.</summary>
    public static CfIdentityTwinMerge Instance { get; } = new();

    private CfIdentityTwinMerge()
    {
    }

    /// <inheritdoc/>
    public IReadOnlyList<CfRule> Merge(
        IReadOnlyList<CfRule> rules,
        IReadOnlyList<CfRuleExtension> twins,
        string sheetName,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(twins);
        ArgumentException.ThrowIfNullOrEmpty(sheetName);
        ArgumentNullException.ThrowIfNull(report);
        return rules;
    }
}
