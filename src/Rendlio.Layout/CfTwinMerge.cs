using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §1's x14 twin merge, as a seam: the pre-pass that runs between §3 step 1's collection and
/// step 2's sort, turning the classic rules plus the sheet's unmerged <c>x14:cfRule</c> carriers
/// into the rules the rest of the module evaluates.
/// </summary>
/// <remarks>
/// <para>A seam rather than a call, because the merge landed after the collection it runs inside;
/// every call site — <see cref="CfRuleCollection"/> and through it <see cref="CfEvaluator"/> —
/// threads an implementation, and <see cref="CfTwinMerge"/> is the one they take by default.</para>
/// <para>What the implementation owes: §1's twin key on <em>both</em> halves
/// (<c>x14:cfRule/@id</c> against <see cref="CfRule.TwinId"/>, ASCII case-insensitively, and
/// <c>xm:sqref</c> against <see cref="CfRule.Ranges"/> compared as a cell set — see
/// <see cref="CfTwinKey"/>), the override rule ("the x14 attributes it <em>states</em> override the
/// classic ones … an attribute the x14 element omits overrides nothing"), and W2514 for a twin that
/// selects no single classic rule.</para>
/// </remarks>
public interface ICfTwinMerge
{
    /// <summary>Merges the sheet's x14 twins onto its classic rules.</summary>
    /// <param name="rules">The sheet's <c>cfRule</c>s in document order — §3 step 1's list, unsorted.</param>
    /// <param name="twins">The sheet's <c>x14:cfRule</c> carriers, parsed and unmerged (FS-01 §3).</param>
    /// <param name="sheetName">The sheet's name, for W2514's location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>
    /// The rules to sort and evaluate, in the same document order. A merge rewrites what a rule
    /// <em>applies</em> — its visual child, and on §1's refusal path its <c>@dxfId</c> and
    /// <c>@stopIfTrue</c>; it never adds, drops or reorders a rule.
    /// </returns>
    public IReadOnlyList<CfRule> Merge(
        IReadOnlyList<CfRule> rules,
        IReadOnlyList<CfRuleExtension> twins,
        string sheetName,
        ReportBuilder report);
}

/// <summary>
/// FS-04 §1's twin merge: match, override, and report what will not merge.
/// </summary>
/// <remarks>
/// <para><b>The match is tested first and independently of what the twin holds</b> (§1), which is
/// what lets an <c>x14:cfRule</c> that is both unmatchable and outside §1's read list draw W2514
/// for the failed match <em>and</em> the content code for its content. "Both, deliberately: they
/// are two separate facts about the element, and suppressing either would leave the report silent
/// about one of them."</para>
/// <para><b>The converse is not an error and reports nothing.</b> A classic rule whose
/// <see cref="CfRule.TwinId"/> names no <c>x14:cfRule</c> — "a producer may keep the ext after the
/// x14 half is deleted" — simply has no twin, so this pass walks the twins and never the rules
/// looking for a missing partner.</para>
/// <para><b>No default is written down here.</b> §1's classic default column for the five
/// attributes with no classic source is applied by the parse when it builds the classic
/// <see cref="DataBarSpec"/> (FS-04 Open 9, resolved), so "the twin's value where it states one,
/// otherwise the value the file already resolved to" is the whole of the override — one place for
/// those constants, and a merged bar with a twin that states nothing is byte-identical to the same
/// bar with no twin at all.</para>
/// </remarks>
public sealed class CfTwinMerge : ICfTwinMerge
{
    /// <summary>FS-09 §3 detail for a rule refused over x14 content §1 does not read.</summary>
    internal const string UnreadContentDetail =
        "the rule's x14 twin carries content FS-04 §1's read list does not name, so the rule is not "
        + "applied (§1 routes any other x14-only rule content to W2507/W2501)";

    /// <summary>FS-09 §3 detail for a custom icon list on a matched iconSet twin.</summary>
    internal const string CustomIconDetail =
        "x14 per-position custom icons are M4 (FS-04 §5.10); the rule renders from its built-in "
        + "@iconSet at M1";

    /// <summary>FS-09 §3 detail for a twin whose own cfvo thresholds §1 does not let it apply.</summary>
    internal const string TwinThresholdsDetail =
        "the rule's x14 twin states its own cfvo thresholds, and FS-04 §1 does not say whether they "
        + "replace the classic min/max pair (Open 13) — its documented fallback applies, so the bar "
        + "renders from the classic pair and the thresholds the twin states are not used";

    /// <summary>W2501's <c>{formula}</c> hole on §1's x14-content path — see the remarks on <see cref="Refuse"/>.</summary>
    internal const string UnreadContentSubject = "x14:cfRule content";

    /// <summary>The shared instance; the type holds no state.</summary>
    public static CfTwinMerge Instance { get; } = new();

    private CfTwinMerge()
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

        if (twins.Count == 0)
        {
            // The overwhelmingly common sheet: no x14 half at all. The same list comes back, so a
            // workbook that never mentions x14 pays nothing for this pass.
            return rules;
        }

        // Copy-on-write: allocated the first time a twin actually changes a rule. The match below
        // reads TwinId and Ranges, neither of which a merge touches, so matching against the
        // original list and writing into the copy answer the same.
        //
        // Twins are applied in document order, so two x14:cfRules stating one GUID over one block —
        // which selects the same classic rule twice, and which §1 says nothing about — leave the
        // later one's attributes on the rule. That is the only reading available to a pass that
        // applies §1's override per twin; refusing the pair would be a rule §1 does not state, and
        // the order is the file's rather than a hash's.
        CfRule[]? merged = null;

        foreach (CfRuleExtension twin in twins)
        {
            int at = Select(rules, twin, sheetName, report);
            if (at < 0)
            {
                // §1's unmatchable twin: W2514 is already recorded, and "the block's classic rules
                // render from their own attributes". The content still owes its own report.
                ReportUnmatchedContent(twin, sheetName, report);
                continue;
            }

            merged ??= [.. rules];
            merged[at] = Apply(merged[at], twin, sheetName, report);
        }

        return merged ?? rules;
    }

    /// <summary>
    /// §1's twin key: the index of the one classic rule both halves agree on, or −1 — with W2514
    /// recorded for every outcome that is not exactly one.
    /// </summary>
    private static int Select(
        IReadOnlyList<CfRule> rules,
        CfRuleExtension twin,
        string sheetName,
        ReportBuilder report)
    {
        if (twin.Id is null)
        {
            // "An x14:cfRule with no @id … is not merged." Tested before the ranges, because a
            // twin with no id cannot select a rule however its sqref is spelt.
            Unmatchable(twin, "the x14:cfRule states no @id", sheetName, report);
            return -1;
        }

        int selected = -1;
        int matches = 0;
        int idOnly = 0;

        for (int at = 0; at < rules.Count; at++)
        {
            if (!CfTwinKey.SameId(rules[at].TwinId, twin.Id))
            {
                continue;
            }

            idOnly++;
            if (!CfTwinKey.SameCells(twin.Ranges, rules[at].Ranges))
            {
                continue;
            }

            matches++;
            selected = at;
        }

        if (matches == 1)
        {
            return selected;
        }

        Unmatchable(twin, Detail(matches, idOnly), sheetName, report);
        return -1;
    }

    /// <summary>
    /// W2514's <c>{detail}</c> hole: why the key selected no single rule, in the terms §1 states
    /// the key in — so a reader can tell "no rule carries this GUID" from "one does, over other
    /// cells" without opening the file.
    /// </summary>
    private static string Detail(int matches, int idOnly) => (matches, idOnly) switch
    {
        (0, 0) => "no classic rule states this id",
        (0, 1) => "one classic rule states this id, over different cells",
        (0, _) => string.Create(
            CultureInfo.InvariantCulture,
            $"{idOnly} classic rules state this id, none over the same cells"),
        _ => string.Create(
            CultureInfo.InvariantCulture,
            $"{matches} classic rules state this id over the same cells"),
    };

    private static void Unmatchable(
        CfRuleExtension twin,
        string detail,
        string sheetName,
        ReportBuilder report) =>
        CfWarnings.Warn(
            report,
            CfWarnings.UnmatchableTwin,
            [twin.Id ?? string.Empty, detail],
            CfRanges.Locate(sheetName, twin.Ranges));

    /// <summary>
    /// §1's twin merge for the one rule the key selected, plus the content routing for a twin that
    /// holds more than §1 reads.
    /// </summary>
    private static CfRule Apply(
        CfRule rule,
        CfRuleExtension twin,
        string sheetName,
        ReportBuilder report)
    {
        if (twin.UnreadContent != CfUnreadX14Content.None)
        {
            return Refuse(rule, sheetName, report);
        }

        // "A merge replaces a rule's DataBar": a twin holding no x14:dataBar has no attribute to
        // override with, and a classic rule holding no dataBar has nothing to override — §1 states
        // the merge over the data-bar members and nothing else, so neither case invents one.
        if (twin.DataBar is not CfDataBarExtension extension || rule.DataBar is not DataBarSpec classic)
        {
            return rule;
        }

        if (rule.Type == CfRuleType.DataBar && StatesOtherThresholds(classic, extension.Cfvos))
        {
            // §1's "a twin that states its own thresholds" bullet, which is the report half of
            // Open 13's documented fallback: "the bar renders from the classic pair, and the rule
            // counts one approximated occurrence against the feature its type is registered under,
            // with Open 13 named in the detail". Raised here and not at the parse because the
            // decision is here — Override below keeps the classic Min/Max, and until it runs the
            // twin's pair is only carried, not yet declined.
            //
            // Gated on the rule's own @type, which is the other half of §1's scope: this pass
            // reaches any rule carrying a classic DataBarSpec, because the twin key matches on id
            // and cells and never on type and the parse attaches a <dataBar> child whatever @type
            // says — but §5 draws a bar for a `dataBar` rule alone (CfRuleCollection's visual
            // pass), so on any other type the declined pair reached nothing that rendered.
            // `approximated` is FS-09 §3's "rendered, but a documented deviation applies", and a
            // rule that draws no bar has no inexact bar to charge. Refuse's `unsupported` below
            // still dispatches on the type, and the asymmetry is the status: it withholds the
            // whole rule, so whatever that rule would have rendered is what went unrendered.
            // With the gate the id is a constant — "the feature its type is registered under" is
            // F-CF-data-bar for every rule that reaches this line.
            report.Add(
                Features.F_CF_DataBar,
                FeatureStatus.Approximated,
                CfRanges.Locate(sheetName, rule.Ranges),
                TwinThresholdsDetail);
        }

        return rule with { DataBar = Override(classic, extension) };
    }

    /// <summary>
    /// Whether the twin's own <c>x14:cfvo</c> children state a threshold pair this merge will not
    /// render from — §1's "a twin that states its own thresholds", which is what Open 13's fallback
    /// declines and therefore what the occurrence above is about.
    /// </summary>
    /// <remarks>
    /// <para><b>Why the pairs are compared rather than merely counted.</b> §1's bullet names the
    /// shapes that make the gap visible — "a twin stating <c>formula</c>, <c>autoMin</c> or
    /// <c>autoMax</c> cfvos over a classic <c>min</c>/<c>max</c> pair" — and those are exactly the
    /// ones whose reading differs from the classic pair's (Open 13: "§4 makes the two readings
    /// differ whenever min(V) &gt; 0 or max(V) &lt; 0 — <c>autoMin</c> is <c>min(0, min(V))</c>"). A twin
    /// that restates the classic pair, which is what Excel writes for a bar with explicit
    /// <c>min</c>/<c>max</c> thresholds, states nothing this merge declines: the bar renders the
    /// thresholds the file asked for, so FS-09 §3's "rendered inexactly" is not true of it and an
    /// occurrence would be the report asserting a deviation that did not happen.</para>
    /// <para><see cref="Cfvo"/> is a record over four value members, so the comparison is the
    /// file's own statement and needs no tolerance: <c>&lt;x14:cfvo type="min"/&gt;</c> and
    /// <c>&lt;cfvo type="min"/&gt;</c> both read as <c>(Min, null, Gte: true, null)</c>.</para>
    /// </remarks>
    private static bool StatesOtherThresholds(DataBarSpec classic, IReadOnlyList<Cfvo> twin) =>
        twin.Count > 0
        && (twin.Count != 2 || twin[0] != classic.Min || twin[1] != classic.Max);

    /// <summary>
    /// §1's twin-merge bullet, member by member: "the x14 attributes it <b>states</b> override the
    /// classic ones (including minLength/maxLength); an attribute the x14 element omits overrides
    /// nothing".
    /// </summary>
    /// <remarks>
    /// <para>The five attributes with a <em>classic</em> default column and the two lengths read
    /// the same way — <c>twin ?? classic</c> — because the parse has already put §1's no-twin value
    /// on the classic spec. That is not a coincidence to be tidied away: it is what makes "x14's
    /// own attribute defaults (automatic, 0, 0, 100) are never materialised into the merged spec"
    /// true by construction rather than by a list of exceptions here.</para>
    /// <para>The four colours and <c>NegativeBorderSameAsPositive</c> are taken from the twin
    /// <em>unconditionally</em>, which is also §1: they "come from the twin where it states them",
    /// and where it does not they take "this section's x14 defaults" — null and 1 — which is
    /// exactly what <see cref="CfDataBarExtension"/> carries for an absent one.</para>
    /// <para><c>Min</c>, <c>Max</c> and <c>ShowValue</c> are untouched. <c>@showValue</c> is not on
    /// §1's x14 read list at all, and the <c>x14:cfvo</c> children are on it without §1 stating
    /// whether they override the classic pair — <b>FS-04 Open 13</b>. The documented fallback is
    /// this: the classic cfvos stand, and the twin's are carried unread on
    /// <see cref="CfDataBarExtension.Cfvos"/> — <em>and reported</em>, by the caller, for every
    /// twin that states any. Silence was only defensible while §1's read list could not reach a
    /// twin's thresholds at all; it reaches <c>xm:f</c> now, so declining to apply what the file
    /// stated is a deviation this module can see and therefore one it owes an entry for.</para>
    /// </remarks>
    private static DataBarSpec Override(DataBarSpec classic, CfDataBarExtension twin) => classic with
    {
        MinLength = twin.MinLength ?? classic.MinLength,
        MaxLength = twin.MaxLength ?? classic.MaxLength,
        Gradient = twin.Gradient ?? classic.Gradient,
        Border = twin.Border ?? classic.Border,
        Direction = twin.Direction ?? classic.Direction,
        AxisPosition = twin.AxisPosition ?? classic.AxisPosition,
        NegativeSameAsPositive = twin.NegativeBarColorSameAsPositive ?? classic.NegativeSameAsPositive,
        NegativeBorderSameAsPositive = twin.NegativeBarBorderColorSameAsPositive,
        BorderColor = twin.BorderColor,
        NegativeFill = twin.NegativeFillColor,
        NegativeBorderColor = twin.NegativeBorderColor,
        AxisColor = twin.AxisColor,
    };

    /// <summary>
    /// §1's content routing for a <b>matched</b> twin holding more than §1's read list names.
    /// </summary>
    /// <remarks>
    /// <para>Two destinations, and the rule's own shape picks between them. A classic
    /// <c>iconSet</c> is §5.10's case — "x14 per-position custom icons (<c>x14:cfIcon</c>) → M4; at
    /// M1 the built-in <c>@iconSet</c> set is used, status approximated, W2507" — so the rule keeps
    /// rendering and W2507 names the set it renders from. Everything else takes W2501, the code §1
    /// and §4 route refused x14 rule content to, and the rule is not applied.</para>
    /// <para><b>Not applied, in the sense §5 gives the phrase</b> for the other rule it uses it of:
    /// an <c>expression</c> rule "stays in the sheet's sorted list and never matches, so it can
    /// neither claim a facet nor stopIfTrue-truncate a cell's candidates". A pre-pass cannot stop a
    /// rule matching, so it withholds everything a match would produce instead: the visual child,
    /// the <c>@dxfId</c> whose facets §6 step 2 would claim, and the <c>@stopIfTrue</c> whose
    /// truncation is itself an effect. The rule keeps its place, its priority and its ranges.</para>
    /// <para><b>W2504 does not also fire for the cleared <c>@dxfId</c></b>, and should not: §3 step
    /// 6's code says "formatting skipped", which W2501 has already said here with the reason. Two
    /// codes for one fact would make the report count a refusal twice.</para>
    /// <para><b>W2501's <c>{formula}</c> hole is the known rough edge</b> — see FS-04 Open 14 (b),
    /// whose template is worded for a <c>cellIs</c>/<c>cfvo</c> operand. The subject used is a
    /// fixed one naming the subtree; the actionable text is the feature entry's detail. What the
    /// carrier can supply has since widened: RE-1177 replaced its boolean with
    /// <see cref="CfUnreadX14Content"/>, so <see cref="CfRuleExtension.UnreadContent"/> now names
    /// the element this merge declined to read and the subject is printable. Spending it is the
    /// front that owns the wording, not this one.</para>
    /// </remarks>
    private static CfRule Refuse(CfRule rule, string sheetName, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        if (rule.IconSet is IconSetSpec icons)
        {
            CfWarnings.Warn(report, CfWarnings.CustomIconsUnsupported, [icons.SetName], location);
            report.Add(Features.F_CF_IconCustom, FeatureStatus.Approximated, location, CustomIconDetail);
            return rule;
        }

        CfWarnings.Warn(report, CfWarnings.OperandNotLiteralOrCellRef, [UnreadContentSubject], location);
        CfFeatures.Report(report, rule.Type, FeatureStatus.Unsupported, location, UnreadContentDetail);

        return rule with
        {
            ColorScale = null,
            DataBar = null,
            IconSet = null,
            DxfId = null,
            StopIfTrue = false,
        };
    }

    /// <summary>
    /// §1's content routing for an <b>unmatchable</b> twin: W2501, beside the W2514 already
    /// recorded for the failed match.
    /// </summary>
    /// <remarks>
    /// W2501 and never W2507, even for a twin whose own <c>@type</c> is <c>iconSet</c>: W2507's
    /// whole message is "built-in set {name} used", and an unmatchable twin selects no classic rule
    /// — there is no set it renders from and no rule that renders. Naming one would be a statement
    /// about the file that is not true. No feature occurrence either: the classic rules of the
    /// block render from their own attributes and their own sections record their statuses, and an
    /// x14 rule that merged onto nothing changed no feature's status.
    /// </remarks>
    private static void ReportUnmatchedContent(CfRuleExtension twin, string sheetName, ReportBuilder report)
    {
        if (twin.UnreadContent == CfUnreadX14Content.None)
        {
            return;
        }

        CfWarnings.Warn(
            report,
            CfWarnings.OperandNotLiteralOrCellRef,
            [UnreadContentSubject],
            CfRanges.Locate(sheetName, twin.Ranges));
    }
}
