using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One rule of the sheet, with everything decided about it before any cell is looked at.
/// </summary>
/// <param name="Rule">The rule.</param>
/// <param name="Dxf">
/// The differential format its <c>@dxfId</c> resolves to, or <see langword="null"/> when the rule
/// claims none <em>or</em> when the index addresses no record — §3 step 6's "applies no
/// formatting", already reported as W2504. One null for both, because a rule that claims no dxf
/// and a rule whose dxf is missing claim exactly the same set of facets: none.
/// </param>
internal sealed record CfCompiledRule(CfRule Rule, DxfRecord? Dxf);

/// <summary>
/// FS-04 §3 steps 1 and 2: every <c>cfRule</c> of the sheet in one list, sorted by priority — plus
/// the per-rule facts §3 and §5 decide once rather than per cell.
/// </summary>
internal static class CfRuleCollection
{
    /// <summary>FS-09 §3 detail for an <c>expression</c> rule.</summary>
    internal const string ExpressionDetail =
        "expression conditional-format rules need a recalculated value (FS-04 §5, M4); the rule is not applied";

    /// <summary>FS-09 §3 detail for a pivot-table conditional-formatting block.</summary>
    internal const string PivotDetail =
        "pivot-table conditional formatting (conditionalFormatting/@pivot) is out of scope until M6 "
        + "(FS-04 §Scope); the block's rules are skipped";

    /// <summary>
    /// Collects, merges and sorts the sheet's rules, reporting everything §3 and §5 decide about a
    /// rule on its own.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table, for §3 step 6's <c>@dxfId</c> resolution.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="twinMerge">FS-04 §1's pre-pass; see <see cref="ICfTwinMerge"/>.</param>
    /// <returns>The rules to evaluate, ascending by priority and stable in document order.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<CfCompiledRule> Collect(
        Sheet sheet,
        StyleTable styles,
        ReportBuilder report,
        ICfTwinMerge twinMerge)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(twinMerge);

        // §3 step 1: "collect every cfRule from all conditionalFormatting blocks of the sheet into
        // one list" — document order, block by block, which is what step 2's tie-break is defined
        // over. The range union is already on each rule (FS-04 §2), so nothing is attached here.
        var collected = new List<CfRule>();
        foreach (CfBlock block in sheet.ConditionalFormatting)
        {
            if (block.Pivot)
            {
                ReportPivotBlock(sheet.Name, block, report);
                continue;
            }

            collected.AddRange(block.Rules);
        }

        // FS-04 §1's twin merge, between collection and the sort: it rewrites a rule's DataBar and
        // never changes which rules there are, so running it before step 2 costs the sort nothing
        // and keeps §5.9 reading one merged spec.
        IReadOnlyList<CfRule> merged = twinMerge.Merge(
            collected,
            sheet.ConditionalFormattingExtensions,
            sheet.Name,
            report);

        // §3 step 2: "sort ascending by Priority (LOWER number wins), ties by document order".
        // OrderBy is a stable sort, so the tie-break is the order the rules were collected in and
        // needs no second key — §1 calls @priority "unique per sheet" but writes the tie-break
        // down anyway, because a file may state duplicates and Excel-authored files sometimes do.
        List<CfCompiledRule> sorted =
        [
            .. merged
                .OrderBy(static rule => rule.Priority)
                .Select(rule => new CfCompiledRule(rule, ResolveDxf(rule, styles, sheet.Name, report))),
        ];

        // Reported after the sort so the accumulator sees the rules in the order the module will
        // evaluate them; ReportBuilder orders warnings by (severity, code, location) and keeps the
        // recorded order for anything that ties, so this is what makes that tail deterministic.
        foreach (CfCompiledRule compiled in sorted)
        {
            ReportDetectOnly(sheet.Name, compiled.Rule, report);
        }

        return sorted;
    }

    /// <summary>
    /// §3 step 6: a <c>@dxfId</c> that addresses no record leaves the rule evaluated and applying
    /// no formatting, and says so with W2504.
    /// </summary>
    /// <remarks>
    /// <b>Once per rule, not once per cell it matches.</b> "CF rule references missing dxfId {id}"
    /// is a fact about the rule — it is true before any cell is looked at and cannot become false
    /// at one — so a range of ten thousand cells owes the report one entry, not ten thousand. It is
    /// also the cadence FS-04's own table already uses for the other rule-level row: W2503 fires
    /// for "every timePeriod rule". FS-04 §3 step 6 states the cadence as of this child.
    /// </remarks>
    private static DxfRecord? ResolveDxf(CfRule rule, StyleTable styles, string sheetName, ReportBuilder report)
    {
        if (rule.DxfId is not int id)
        {
            return null;
        }

        if (styles.TryResolveDifferentialFormat(id, out DxfRecord dxf))
        {
            return dxf;
        }

        CfWarnings.Warn(
            report,
            CfWarnings.MissingDxfId,
            [id],
            CfRanges.Locate(sheetName, rule.Ranges));
        return null;
    }

    /// <summary>
    /// FS-04 §Scope's pivot row: a <c>conditionalFormatting</c> block declaring <c>@pivot="1"</c>
    /// has its rules skipped, each reported W2513 and counted against
    /// <c>F-CF-pivot</c>.
    /// </summary>
    /// <remarks>
    /// Once per skipped rule, which is how W2513's own template words it ("rule skipped") and what
    /// makes the feature's occurrence count the number of rules that did not run. A pivot block
    /// carrying no rule at all formats nothing and so skips nothing; there is no occurrence to
    /// record for it, and inventing one would put a count in the report that no rule stands behind.
    /// </remarks>
    private static void ReportPivotBlock(string sheetName, CfBlock block, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, block.Ranges);
        foreach (CfRule _ in block.Rules)
        {
            CfWarnings.Warn(report, CfWarnings.PivotUnsupported, [], location);
            report.Add(Features.F_CF_Pivot, FeatureStatus.Unsupported, location, PivotDetail);
        }
    }

    /// <summary>
    /// The rules FS-04 refuses on their own account. Reported here rather than per matching cell,
    /// because what makes them unsupported is a fact about the rule — and because a rule whose
    /// range covers no rendered cell must still be reported (FS-00 §7: "silence is a defect").
    /// </summary>
    private static void ReportDetectOnly(string sheetName, CfRule rule, ReportBuilder report)
    {
        switch (rule.Type)
        {
            case CfRuleType.Expression:
                ReportExpressionRule(sheetName, rule, report);
                break;

            case CfRuleType.CellIs:
                ReportCellIsRule(sheetName, rule, report);
                break;

            default:
                break;
        }
    }

    /// <summary>§5: an <c>expression</c> rule needs recalculation (M4) and is not applied.</summary>
    private static void ReportExpressionRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);
        CfWarnings.Warn(report, CfWarnings.ExpressionNeedsRecalc, [], location);
        report.Add(Features.F_CF_Expression, FeatureStatus.Unsupported, location, ExpressionDetail);
    }

    /// <summary>
    /// §5.1's two whole-rule refusals: an operand outside the operand grammar, and an operator and
    /// operand count that do not pair (Open 15).
    /// </summary>
    /// <remarks>
    /// <para><b>W2501 once per rule, quoting the first refused operand in document order</b>, which
    /// is the cadence §5.1 states and the one §3 step 6 and §5 already use for W2504 and W2502: it
    /// is settled before any cell is looked at, so a rule covering ten thousand cells owes the
    /// report one entry. The occurrence count of <c>F-CF-cellis-expr</c> is therefore the number of
    /// <c>cellIs</c> rules that did not run for that reason — the same reading W2513's row gives
    /// <c>F-CF-pivot</c>.</para>
    /// <para><b>The grammar failure wins when a rule has both.</b> A rule whose operand is a
    /// function <em>and</em> whose operand count its operator does not take — in either direction,
    /// §5.1 reads "do not pair" symmetrically — is one refusal, and the quoted operand is the cause
    /// a reader can act on. §5.1 says so: the grammar is stated over the rule's operands and is not
    /// bounded by the arity, so a computed <c>&lt;formula&gt;</c> is W2501's subject wherever it
    /// sits, and it is the more specific of the two facts. Open 15's arity gap is what the report
    /// falls back to when the operands are otherwise fine.</para>
    /// <para><b>A well-formed rule is reported by nobody here.</b> §5.1's applied rules are
    /// <c>rendered</c> occurrences, and FS-04 §7's pipeline child owns the point at which a rule is
    /// known to have rendered something; recording one at collection would claim a cell was
    /// formatted before any cell had been looked at.</para>
    /// </remarks>
    private static void ReportCellIsRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        if (CfCellIs.RefusedOperand(rule) is CfOperand refused)
        {
            CfWarnings.Warn(
                report,
                CfWarnings.OperandNotLiteralOrCellRef,
                [refused.Str ?? string.Empty],
                location);
            report.Add(
                Features.F_CF_CellisExpr,
                FeatureStatus.Unsupported,
                location,
                CfCellIs.ExpressionOperandDetail);
            return;
        }

        if (!CfCellIs.IsApplicable(rule))
        {
            // Open 15's documented fallback. No warning code: FS-04's table has none for this
            // shape and inventing a W25xx is banned, so the report carries the feature occurrence
            // — which is still a ReportBuilder entry at the moment of decision (FS-09), and still
            // moves the run to exit 2.
            report.Add(Features.F_CF_Cellis, FeatureStatus.Unsupported, location, CfCellIs.ArityDetail);
        }
    }
}
