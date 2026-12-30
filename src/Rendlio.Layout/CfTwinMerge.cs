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
/// <para>What the implementation owes: §1's twin key (<c>x14:cfRule/@id</c> against
/// <see cref="CfRule.TwinId"/>, ASCII case-insensitively, and <c>xm:sqref</c> only between rules that
/// share an id — see <see cref="CfTwinKey"/>), what the twin then decides about the bar, and W2514 for
/// a twin that selects no single classic rule.</para>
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
/// <para><b>A bar with a twin has x14's defaults, not the classic ones.</b> §1's classic column —
/// no axis, a negative bar in the positive colour — is a bar without a twin. Excel leaves out what
/// equals x14's default, so an <c>x14:dataBar</c> that states no <c>@axisPosition</c> is every bar with
/// an automatic axis Excel ever wrote.</para>
/// </remarks>
public sealed class CfTwinMerge : ICfTwinMerge
{
    /// <summary>FS-09 §3 detail for a rule refused over x14 content §1 does not read.</summary>
    internal const string UnreadContentDetail =
        "the rule's x14 twin carries content FS-04 §1's read list does not name, so the rule is not "
        + "applied (§1 routes any other x14-only rule content to W2507/W2501)";

    /// <summary>FS-09 §3 detail for a custom icon list on a matched iconSet twin.</summary>
    internal const string CustomIconDetail =
        "x14 per-position custom icons are M4 (FS-04 §5.10); the rule is drawn with the icons of its "
        + "built-in @iconSet";

    /// <summary>What W2501's <c>{formula}</c> hole opens with on §1's x14-content path — see <see cref="Subject"/>.</summary>
    internal const string UnreadContentSubject = "x14:cfRule content";

    /// <summary><see cref="Select"/>'s answer when the sheet's budget is spent.</summary>
    private const int Spent = -2;

    private readonly Func<long, bool> _mayLookUp;

    /// <summary>The merge without a budget, for a caller that has none.</summary>
    public static CfTwinMerge Instance { get; } = new(static _ => true);

    /// <summary>The merge for one sheet.</summary>
    /// <param name="mayLookUp">
    /// FS-04 §8's budget of the sheet, <see cref="CfCaps.MayLookUp"/>: one id on every rule and on every
    /// twin asks for the product of the two in comparisons of ranges.
    /// </param>
    internal CfTwinMerge(Func<long, bool> mayLookUp)
    {
        ArgumentNullException.ThrowIfNull(mayLookUp);
        _mayLookUp = mayLookUp;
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

        // By id once and not by a scan per twin: FS-04 §8 admits 65 536 rules, and a sheet may state a
        // twin for each of them.
        var byId = new Dictionary<string, List<int>>(CfTwinKey.IdComparer);
        for (int at = 0; at < rules.Count; at++)
        {
            if (rules[at].TwinId is string id)
            {
                if (!byId.TryGetValue(id, out List<int>? stating))
                {
                    byId[id] = stating = [];
                }

                stating.Add(at);
            }
        }

        foreach (CfRuleExtension twin in twins)
        {
            int at = Select(rules, byId, twin, sheetName, report);
            if (at == Spent)
            {
                // The sheet's whole rule list is skipped, and W2512 says so when it is bound.
                break;
            }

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
    /// §1's twin key: the index of the one classic rule the twin belongs to, or −1 — with W2514
    /// recorded for every outcome that is not exactly one — or <see cref="Spent"/>.
    /// </summary>
    /// <remarks>
    /// The id decides, and the classic rule's own range stays the rule's: Excel draws a twin's bar over
    /// the whole classic range when its <c>xm:sqref</c> is shorter, and when it is elsewhere altogether
    /// (measured, build 16.0.20625). The cells are looked at only where several rules state one id.
    /// </remarks>
    private int Select(
        IReadOnlyList<CfRule> rules,
        Dictionary<string, List<int>> byId,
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

        List<int> stating = byId.GetValueOrDefault(twin.Id) ?? [];
        if (stating.Count == 1)
        {
            return stating[0];
        }

        int selected = -1;
        int matches = 0;
        for (int on = 0; on < stating.Count; on++)
        {
            if (!_mayLookUp(CfTwinKey.CostOf(twin.Ranges, rules[stating[on]].Ranges)))
            {
                return Spent;
            }

            if (CfTwinKey.SameCells(twin.Ranges, rules[stating[on]].Ranges))
            {
                matches++;
                selected = stating[on];
            }
        }

        if (matches == 1)
        {
            return selected;
        }

        Unmatchable(twin, Detail(matches, stating.Count), sheetName, report);
        return -1;
    }

    /// <summary>
    /// W2514's <c>{detail}</c> hole: why the key selected no single rule, in the terms §1 states
    /// the key in — so a reader can tell "no rule carries this GUID" from "several do" without opening
    /// the file.
    /// </summary>
    private static string Detail(int matches, int stating) => (matches, stating) switch
    {
        (_, 0) => "no classic rule states this id",
        (0, _) => string.Create(
            CultureInfo.InvariantCulture,
            $"{stating} classic rules state this id, none over the same cells"),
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
            return Refuse(rule, twin.UnreadContent, sheetName, report);
        }

        // "A merge replaces a rule's DataBar": a twin holding no x14:dataBar has no attribute to
        // override with, and a classic rule holding no dataBar has nothing to override — §1 states
        // the merge over the data-bar members and nothing else, so neither case invents one.
        if (twin.DataBar is not CfDataBarExtension extension || rule.DataBar is not DataBarSpec classic)
        {
            return rule;
        }

        return rule with { DataBar = Override(classic, extension) };
    }

    /// <summary>§1's twin-merge bullet, member by member, as Excel reads the pair of elements.</summary>
    /// <remarks>
    /// <para>All of it is measured (build 16.0.20625, <c>tools/oracle-probe/fs04-cf-paint-author.py</c>).
    /// </para>
    /// <para><b>Flags</b> are the twin's, with x14's defaults for the ones it leaves out.</para>
    /// <para><b>Thresholds and lengths</b> are the classic element's, except where the twin says that the
    /// classic one is only a stand-in: <c>autoMin</c> over <c>min</c> and <c>autoMax</c> over <c>max</c>,
    /// a length of 0 over the classic default 10 and one of 100 over the classic default 90. That is the
    /// pair Excel writes for every bar. Any other statement of the twin has no effect, so nothing is
    /// reported for it.</para>
    /// <para><b>Colours are taken by position and not by name</b>: Excel hands the stated ones, in the
    /// order the schema puts them, to the members the flags ask for — the border, the negative fill, the
    /// negative border, the axis — and a member that is left without one is white. A file that states
    /// what its flags ask for reads the same either way.</para>
    /// <para><c>ShowValue</c> is untouched: <c>@showValue</c> is not on §1's x14 read list.</para>
    /// </remarks>
    private static DataBarSpec Override(DataBarSpec classic, CfDataBarExtension twin)
    {
        bool border = twin.Border ?? false;
        bool negativeSame = twin.NegativeBarColorSameAsPositive ?? false;
        bool negativeBorderSame = twin.NegativeBarBorderColorSameAsPositive;
        DataBarAxisPosition axis = twin.AxisPosition ?? DataBarAxisPosition.Automatic;

        var stated = new Queue<Rgba>(
            new[] { twin.BorderColor, twin.NegativeFillColor, twin.NegativeBorderColor, twin.AxisColor }.OfType<Rgba>());
        Rgba? Next(bool asked) => !asked ? null : stated.TryDequeue(out Rgba color) ? color : Rgba.White;

        // In this order: each call takes the next stated colour.
        Rgba? borderColor = Next(border);
        Rgba? negativeFill = Next(!negativeSame);
        Rgba? negativeBorderColor = Next(border && !negativeBorderSame);
        Rgba? axisColor = Next(axis != DataBarAxisPosition.None);

        return classic with
        {
            Min = Automatic(classic.Min, CfvoType.Min, twin.Cfvos, 0, CfvoType.AutoMin),
            Max = Automatic(classic.Max, CfvoType.Max, twin.Cfvos, 1, CfvoType.AutoMax),
            MinLength = (classic.MinLength, twin.MinLength) is (10, 0) ? 0 : classic.MinLength,
            MaxLength = (classic.MaxLength, twin.MaxLength) is (90, 100) ? 100 : classic.MaxLength,
            Gradient = twin.Gradient ?? true,
            Border = border,
            Direction = twin.Direction ?? DataBarDirection.Context,
            AxisPosition = axis,
            NegativeSameAsPositive = negativeSame,
            NegativeBorderSameAsPositive = negativeBorderSame,
            BorderColor = borderColor,
            NegativeFill = negativeFill,
            NegativeBorderColor = negativeBorderColor,
            AxisColor = axisColor,
        };
    }

    /// <summary>One end of the bar: the twin's automatic threshold over a classic extreme, else the classic one.</summary>
    private static Cfvo Automatic(
        Cfvo classic,
        CfvoType extreme,
        IReadOnlyList<Cfvo> twin,
        int position,
        CfvoType automatic) =>
        classic.Type == extreme && twin.Count == 2 && twin[position].Type == automatic
            ? twin[position]
            : classic;

    /// <summary>
    /// §1's content routing for a <b>matched</b> twin holding more than §1's read list names.
    /// </summary>
    /// <remarks>
    /// <para>Two destinations. An <c>x14:iconSet</c> or an <c>x14:cfIcon</c> beside a classic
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
    /// </remarks>
    private static CfRule Refuse(
        CfRule rule,
        CfUnreadX14Content unread,
        string sheetName,
        ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        const CfUnreadX14Content iconContent = CfUnreadX14Content.IconSet | CfUnreadX14Content.CfIconList;
        if (rule.IconSet is IconSetSpec icons && (unread & ~iconContent) == CfUnreadX14Content.None)
        {
            CfWarnings.Warn(report, CfWarnings.CustomIconsUnsupported, [icons.SetName], location);
            report.Add(Features.F_CF_IconCustom, FeatureStatus.Approximated, location, CustomIconDetail);
            return rule;
        }

        CfWarnings.Warn(report, CfWarnings.OperandNotLiteralOrCellRef, [Subject(unread)], location);
        CfFeatures.Report(report, rule.Type, FeatureStatus.Unsupported, location, UnreadContentDetail);

        return rule with
        {
            ColorScale = null,
            DataBar = null,
            IconSet = null,
            DxfId = null,
            StopIfTrue = false,
            Withheld = true,
        };
    }

    /// <summary>W2501's subject on this path: the elements the x14 rule holds and §1 does not read.</summary>
    private static string Subject(CfUnreadX14Content unread)
    {
        List<string> names = [];
        if (unread.HasFlag(CfUnreadX14Content.IconSet))
        {
            names.Add("x14:iconSet");
        }

        if (unread.HasFlag(CfUnreadX14Content.ColorScale))
        {
            names.Add("x14:colorScale");
        }

        if (unread.HasFlag(CfUnreadX14Content.CfIconList))
        {
            names.Add("x14:cfIcon");
        }

        return names.Count == 0 ? UnreadContentSubject : UnreadContentSubject + ": " + string.Join(", ", names);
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
            [Subject(twin.UnreadContent)],
            CfRanges.Locate(sheetName, twin.Ranges));
    }
}
