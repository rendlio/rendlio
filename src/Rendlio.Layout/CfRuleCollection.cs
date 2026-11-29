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
/// <param name="Duplicates">
/// §5.4's key counts over this rule's own range union, or <see langword="null"/> for every rule
/// type that does not ask for them. Non-null for exactly <see cref="CfRuleType.DuplicateValues"/>
/// and <see cref="CfRuleType.UniqueValues"/> — §5.4's scope is per rule, so the counts cannot be
/// shared, and the scan behind them is <see cref="CfDuplicateKeys">lazy</see>, so a rule whose
/// range covers no rendered cell never pays for it.
/// </param>
/// <param name="Refused">
/// Whether a section withheld the rule outright, already reported: §4's two <c>cfvo</c> refusals —
/// "the whole rule is unsupported" (W2501) or "rule not applied" (W2505) — and §5.10's two, an
/// <c>@iconSet</c> outside its table (W2508) and a cfvo count its set does not take (Open 32). One
/// flag for all four, because "not applied" means the same thing however a rule earned it. A
/// refused rule matches no cell at all, which is stronger than claiming no facet: it does not take
/// §3 step 5's one-bar/one-icon slot either, so a well-formed rule of the same kind below it still
/// wins the cell.
/// </param>
/// <param name="Statistics">
/// FS-04 §7's per-rule slot — <c>r.Stats = Lazy(ComputeStats(r))</c>. Lazy is §4's word ("computed
/// once"), read as: at most once, and only if a matcher asks. The four rule types that need no
/// statistics (§5.1–§5.4, §5.7) never force it, so a sheet of them walks no cell twice.
/// </param>
/// <param name="Scale">
/// §5.8's colour ramp over this rule's own thresholds, or <see langword="null"/> for every rule
/// type that states no <c>colorScale</c>. Non-null for exactly <see cref="CfRuleType.ColorScale"/>,
/// the way <paramref name="Duplicates"/> is for §5.4's two — and lazy over the same slot as
/// <paramref name="Statistics"/>, because the thresholds resolve against it and a colour scale
/// whose range covers no rendered cell must not pay for the walk. Its <em>value</em> may still be
/// null: §5.8 states no ramp for a cfvo/colour count outside 2–3 (OPEN-30) and §4 resolves no
/// threshold over a domain holding no number.
/// </param>
internal sealed record CfCompiledRule(
    CfRule Rule,
    DxfRecord? Dxf,
    CfDuplicateKeys? Duplicates,
    bool Refused,
    Lazy<CfRangeStatistics> Statistics,
    Lazy<CfColorScaleRamp?>? Scale);

/// <summary>
/// FS-04 §3 steps 1 and 2: every <c>cfRule</c> of the sheet in one list, sorted by priority — plus
/// the per-rule facts §3 and §5 decide once rather than per cell.
/// </summary>
internal static class CfRuleCollection
{
    /// <summary>
    /// FS-09 §3 detail for an <c>expression</c> rule this build cannot evaluate. It names the same
    /// cause as <see cref="ExpressionUnevaluatedReason"/> because it is the same refusal seen from
    /// the other side of the report — §5.11 makes the rule M1 and evaluated, and recalculation is
    /// not what it waits for, so a detail citing M4 would contradict the section it cites.
    /// </summary>
    internal const string ExpressionDetail =
        "no conditional-format expression evaluator is integrated in this build, so the rule's "
        + "condition was not evaluated (FS-04 §5.11); the rule is not applied";

    /// <summary>
    /// W2502's <c>{reason}</c> for an <c>expression</c> rule at this milestone. FS-04 §5.11 makes
    /// the hole name the cause the rule was refused for, and the cause here is the first one on
    /// FS-11 §2.7's preflight list: nothing in this build evaluates a CF expression, so the engine
    /// the section hands the formula to is not there to hand it to. One constant rather than a
    /// literal at the call site, because the front that brings the engine in replaces exactly this
    /// string with the cause its preflight names.
    /// </summary>
    internal const string ExpressionUnevaluatedReason =
        "engine unavailable: no conditional-format expression evaluator is integrated in this build";

    /// <summary>FS-09 §3 detail for a pivot-table conditional-formatting block.</summary>
    internal const string PivotDetail =
        "pivot-table conditional formatting (conditionalFormatting/@pivot) is out of scope until M6 "
        + "(FS-04 §Scope); the block's rules are skipped";

    /// <summary>FS-09 §3 detail for a text rule that states no <c>@text</c> at all.</summary>
    internal const string NeedleAbsentDetail =
        "a text conditional-format rule states no @text, and FS-04 §5.2 defines the needle as that "
        + "attribute (OPEN-23); the rule is not applied";

    /// <summary>FS-09 §3 detail for a <c>top10</c> rule that states no usable <c>@rank</c>.</summary>
    internal const string RankAbsentDetail =
        "a top10 conditional-format rule states no usable @rank, and FS-04 §5.5 defines k as that "
        + "attribute (OPEN-26); the rule is not applied";

    /// <summary>
    /// FS-09 §3 detail for a <c>timePeriod</c> rule — §5.7's deviation, named at the moment it is
    /// decided (FS-00 §7).
    /// </summary>
    /// <param name="context">The run's reference date and date system.</param>
    /// <returns>The detail text, with the resolved reference date in it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    /// <remarks>
    /// Concatenated rather than interpolated through a format provider: the only hole is
    /// <see cref="CfEvaluationContext.ReferenceDateText"/>, which is already a culture-invariant
    /// string, and routing it through a second formatter is where an ambient culture would get a
    /// say (FS-00 §3 R4).
    /// </remarks>
    internal static string TimePeriodDetail(CfEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return "timePeriod conditional formatting was evaluated against reference date "
            + context.ReferenceDateText
            + " (FS-04 §5.7); a run anchored at another date can highlight different cells";
    }

    /// <summary>
    /// Collects, merges and sorts the sheet's rules, reporting everything §3 and §5 decide about a
    /// rule on its own.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table, for §3 step 6's <c>@dxfId</c> resolution.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="context">
    /// The run's reference date and date system — §5.7's R reaches the report through W2503's
    /// <c>{date}</c> hole and the feature entry's detail, so it is needed here and not only when a
    /// cell is evaluated.
    /// </param>
    /// <param name="twinMerge">FS-04 §1's pre-pass; see <see cref="ICfTwinMerge"/>.</param>
    /// <param name="domain">
    /// The sheet's §4 domain, shared by every rule — one used range for all of them, derived at
    /// most once and only if a slot is forced (<see cref="CfDomain"/>).
    /// </param>
    /// <param name="caps">
    /// FS-04 §8's caps for this sheet. Bound to the sorted list here, which is where §8's rule-count
    /// cap is decided — before any cell, because the count is a fact about the sheet.
    /// </param>
    /// <returns>The rules to evaluate, ascending by priority and stable in document order.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<CfCompiledRule> Collect(
        Sheet sheet,
        StyleTable styles,
        ReportBuilder report,
        CfEvaluationContext context,
        ICfTwinMerge twinMerge,
        CfDomain domain,
        CfCaps caps)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(twinMerge);
        ArgumentNullException.ThrowIfNull(domain);
        ArgumentNullException.ThrowIfNull(caps);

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
                .Select(rule => Compile(rule, styles, sheet, report, domain)),
        ];

        // §8's rule-count cap, decided before the reporting loop below and not after it: a rule past
        // the cap is never evaluated, so the only thing the report may say about it is `skipped`.
        // Bind also fixes the list the two per-cell meters walk — the same instances, still being
        // amended below, which is what keeps a refusal recorded here visible to the evaluator.
        caps.Bind(sorted);

        // Reported after the sort so the accumulator sees the rules in the order the module will
        // evaluate them; ReportBuilder orders warnings by (severity, code, location) and keeps the
        // recorded order for anything that ties, so this is what makes that tail deterministic.
        for (int at = 0; at < sorted.Count && at < caps.SkipFrom; at++)
        {
            CfRule rule = sorted[at].Rule;

            // §4's refusal is settled first because §5's per-rule status depends on it: a rule the
            // section will not apply is `unsupported`, and it has already been counted as such
            // here. Reporting it `rendered` on the strength of its type as well would put two
            // contradictory occurrences in the report for one rule. The `continue` is what carries
            // that: every call below reports the rule as applied in some form, and none of them may
            // run for one §4 declined.
            bool refused = ReportMalformedValueObjects(sheet.Name, rule, report);

            // §5.10's two whole-rule tests, and only where §4 has not already refused the rule: a
            // rule that is not applied is not applied once, and a second occurrence against
            // F-CF-icon-set would make the report count one rule twice. The other order would be
            // wrong as well as redundant — §4's refusal is about the value objects a §5.10 walk
            // would read, so it is the more specific fact.
            if (!refused && ReportIconSetRule(sheet.Name, rule, report))
            {
                refused = true;
            }

            if (refused)
            {
                sorted[at] = sorted[at] with { Refused = true };
                continue;
            }

            ReportWholeColumnRange(sheet.Name, rule, report);
            ReportPerRule(sheet.Name, rule, report, context);
            CfDxfReport.Report(report, sheet.Name, rule, sorted[at].Dxf, styles);

            // §5.9's arm, on the condition it has always had: only for a rule that survived §4's
            // check, because a rule §4 declined is already recorded `unsupported` and recording it
            // `rendered` in the same breath would put both answers in the report for one rule. That
            // condition is the `continue` above and not a second test here — a rule reaching this
            // line is one §4 did not refuse, so re-asking would be a guard no input can falsify.
            ReportAppliedVisualRule(sheet.Name, rule, report);
        }

        return sorted;
    }

    /// <summary>
    /// One rule with everything §3 and §5 decide about it before any cell — §7's <c>r.Stats</c>
    /// slot included.
    /// </summary>
    /// <remarks>
    /// Nothing is walked here. Both lazy slots close over the sheet's domain and the rule's own
    /// range union, and neither runs until a matcher forces it; the domain is the sheet's and is
    /// captured by every rule, so the used range §4 clips to is derived once for the sheet rather
    /// than once per rule. The two are chained rather than independent — §5.8's thresholds resolve
    /// against §4's statistics — so a colour scale forces one walk and not two.
    /// </remarks>
    private static CfCompiledRule Compile(
        CfRule rule,
        StyleTable styles,
        Sheet sheet,
        ReportBuilder report,
        CfDomain domain)
    {
        // §7: "for r in rules: r.Stats = Lazy(ComputeStats(r))".
        var statistics = new Lazy<CfRangeStatistics>(() => domain.StatisticsFor(rule.Ranges));

        return new CfCompiledRule(
            rule,
            ResolveDxf(rule, styles, sheet.Name, report),
            DuplicateKeys(rule, sheet),
            Refused: false,
            statistics,
            ColorScaleRamp(rule, statistics));
    }

    /// <summary>
    /// §5.8's ramp for a rule, for the one type that states a <c>colorScale</c>.
    /// </summary>
    /// <remarks>
    /// Decided on the rule's type, like <see cref="DuplicateKeys"/> and for the same reason: it is
    /// what <see cref="CfMatcher"/> dispatches on, so the slot exists exactly where a matcher will
    /// look for one. A <c>colorScale</c> rule whose element is absent altogether still gets a slot,
    /// whose value is null — the type is what the evaluator branches on, and a missing slot there
    /// would be a second way of saying the same thing.
    /// </remarks>
    private static Lazy<CfColorScaleRamp?>? ColorScaleRamp(CfRule rule, Lazy<CfRangeStatistics> statistics) =>
        rule.Type == CfRuleType.ColorScale
            ? new Lazy<CfColorScaleRamp?>(() => rule.ColorScale is ColorScaleSpec scale
                ? CfColorScaleRamp.Build(scale, statistics.Value)
                : null)
            : null;

    /// <summary>
    /// §5.4's key index for a rule, for the two types that read one and nothing else.
    /// </summary>
    /// <remarks>
    /// Constructed here rather than at the first cell because the scope is the rule's, and decided
    /// on the rule's type because that is what <see cref="CfMatcher"/> dispatches on — the two are
    /// the same test written once each, which is why the matcher treats a missing index as a
    /// contradiction rather than as "no duplicates".
    /// </remarks>
    private static CfDuplicateKeys? DuplicateKeys(CfRule rule, Sheet sheet) =>
        rule.Type is CfRuleType.DuplicateValues or CfRuleType.UniqueValues
            ? new CfDuplicateKeys(sheet, rule.Ranges)
            : null;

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
    /// FS-04 §4's cfvo refusals: W2501 for a <c>formula</c> that is not a bare numeric literal,
    /// W2505 for a value object that states no usable <c>@val</c>. Either way the rule is not
    /// applied.
    /// </summary>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>Whether the rule was refused.</returns>
    /// <remarks>
    /// <para><b>Decided before any cell, like §3 step 6's.</b> Whether a cfvo states a number is a
    /// fact about the rule, true before the first cell is looked at and unable to become false at
    /// one — so a rule covering ten thousand cells owes the report one entry per malformed value
    /// object, not ten thousand. It also needs no statistics, which is what lets §7's lazy slot stay
    /// unforced for a rule that is not going to be applied.</para>
    /// <para><b>One warning per malformed cfvo, one feature occurrence per rule.</b> The warning is
    /// the file's defect and W2505's <c>{detail}</c> hole exists to say which value object it is, so
    /// suppressing the second would tell an operator the rule has one problem where it has two. The
    /// occurrence is the rendering consequence, and there is one of those however many cfvos caused
    /// it — the cadence W2513 already sets, where "the F-CF-pivot occurrence count is the number of
    /// rules that did not run".</para>
    /// </remarks>
    private static bool ReportMalformedValueObjects(string sheetName, CfRule rule, ReportBuilder report)
    {
        IReadOnlyList<Cfvo> cfvos = CfCfvo.Of(rule);
        string? detail = null;
        ReportLocation? location = null;

        for (int at = 0; at < cfvos.Count; at++)
        {
            if (CfCfvo.Refusal(cfvos[at], at + 1) is not CfCfvoRefusal refusal)
            {
                continue;
            }

            location ??= CfRanges.Locate(sheetName, rule.Ranges);
            CfWarnings.Warn(report, refusal.Code, [refusal.MessageArgument], location);

            // The first refusal is the one the occurrence's detail describes: the rule stops being
            // applied at that point, and a second cfvo's fault changes nothing about the outcome.
            detail ??= Detail(refusal.Code);
        }

        if (location is null || detail is null)
        {
            return false;
        }

        ReportRefused(rule.Type, location, detail, report);
        return true;
    }

    /// <summary>
    /// FS-04 §5.10's two whole-rule decisions: an <c>@iconSet</c> outside its table (W2508) and a
    /// cfvo count its set does not take (Open 32). Either way the rule is not applied; otherwise it
    /// renders.
    /// </summary>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>Whether §5.10 withheld the rule.</returns>
    /// <remarks>
    /// <para><b>Decided before any cell, like §3 step 6's and §4's.</b> Which set a rule names and
    /// how many value objects it states are facts about the rule, true before the first cell is
    /// looked at and unable to become false at one — so a rule covering ten thousand cells owes the
    /// report one entry, and a rule whose range covers no rendered cell is still reported (FS-00
    /// §7: silence is a defect). It also needs no statistics, which is what lets §7's lazy slot stay
    /// unforced for a rule that is not going to be applied.</para>
    /// <para><b>An applied rule is <c>rendered</c> here, not at the cell.</b> Same cadence as §5.2's
    /// and §5.4's arms above, and deliberately not §5.1's: those two report on the strength of the
    /// rule's own shape, and so does this — §5.10 renders every rule whose set it knows and whose
    /// cfvo count that set takes, whatever any cell turns out to hold. A <c>rendered</c> entry
    /// carries no detail (FS-09 §3): a detail names a documented deviation, and there is none.</para>
    /// <para><b>The <c>rendered</c> entry stands beside W2507's, it does not replace it.</b> An
    /// <c>x14:cfIcon</c> twin leaves the rule rendering from its built-in <c>@iconSet</c> — the
    /// merge says so — so such a rule is <c>rendered</c> against <c>F-CF-icon-set</c> here and
    /// <c>approximated</c> against <c>F-CF-icon-custom</c> there. Two features, two facts: the
    /// built-in set is drawn faithfully and the custom list is not drawn at all.</para>
    /// <para><b>A rule with no <c>iconSet</c> child answers nothing.</b> §5.10 describes what an
    /// <c>iconSet</c> rule renders and never what an empty one reserves — FS-04 §1 has the parse
    /// drop a child it cannot read — so there is no set to look up, no count to compare, and no
    /// occurrence to record against a rule that states no icons.</para>
    /// </remarks>
    private static bool ReportIconSetRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        if (rule.Type != CfRuleType.IconSet || rule.IconSet is not IconSetSpec icons)
        {
            return false;
        }

        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        if (CfIconSelection.Refusal(icons) is not CfIconRefusal refusal)
        {
            report.Add(Features.F_CF_IconSet, FeatureStatus.Rendered, location);
            return false;
        }

        // Open 32's shape has no row in FS-04's Warning-codes table and inventing a W25xx is
        // banned, so it carries the feature occurrence alone — the arrangement Open 16 already uses
        // for a `cellIs` whose operator and operand count do not pair (see ReportCellIsRule).
        if (refusal.Code is string code)
        {
            CfWarnings.Warn(report, code, [refusal.MessageArgument], location);
        }

        report.Add(Features.F_CF_IconSet, FeatureStatus.Unsupported, location, refusal.Detail);
        return true;
    }

    /// <summary>
    /// FS-04's <b>W2509</b>: a rule whose <c>@sqref</c> covers whole rows or whole columns is
    /// evaluated over the rendered cells only.
    /// </summary>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="report">The run accumulator.</param>
    /// <remarks>
    /// <para><b>Once per rule</b>, the cadence W2503 and W2504 already use: which rows and columns a
    /// <c>@sqref</c> covers is a fact about the rule, true before the first cell is looked at, so a
    /// range of a million cells owes the report one entry. §7 makes the consequence a fact about the
    /// rule too — the pipeline walks <c>sheet.RenderedCells</c>, so every rule of the sheet sees the
    /// same cell set and a whole-column one is the only shape for which that set is smaller than its
    /// own range.</para>
    /// <para><b>Only for a rule this module applies</b>, which is why the call sits after the
    /// caller's refusal <c>continue</c> and beside <see cref="ReportPerRule"/>. W2509's own template
    /// says the range "<em>evaluated</em> over rendered cells only", and a rule §4 or §5.10 withheld
    /// is not evaluated over anything — it is already recorded <c>unsupported</c>, and a second entry
    /// saying where it was evaluated would describe a walk that did not happen. <b>FS-04 states
    /// neither cadence, and Open 33 records the reading</b> rather than leaving it as an inference:
    /// the row's "when" column names a property of the <c>@sqref</c> alone, which is the other
    /// reading, and it is a documented fallback until a docs/FS change picks one.</para>
    /// <para><b>No feature occurrence.</b> W2509 is <c>info</c> and describes the range a rule was
    /// evaluated over, not a deviation in how it was rendered: the cells that <em>are</em> printed are
    /// formatted faithfully, and the rule's own type has already recorded what it did with them. An
    /// occurrence here would count one rule twice under its own feature.</para>
    /// </remarks>
    private static void ReportWholeColumnRange(string sheetName, CfRule rule, ReportBuilder report)
    {
        if (!CfRanges.CoversWholeRowsOrColumns(rule.Ranges))
        {
            return;
        }

        CfWarnings.Warn(
            report,
            CfWarnings.WholeColumnRange,
            [],
            CfRanges.Locate(sheetName, rule.Ranges));
    }

    /// <summary>The FS-09 §3 detail a refusal reports, by the code it was refused with.</summary>
    private static string Detail(string code) => string.Equals(
        code,
        CfWarnings.OperandNotLiteralOrCellRef,
        StringComparison.Ordinal)
            ? CfCfvo.FormulaDetail
            : CfCfvo.MalformedDetail;

    /// <summary>
    /// The occurrence a refused rule owes the report, under its own kind's feature.
    /// </summary>
    /// <remarks>
    /// FS-09 §3's <c>unsupported</c>: "present in the file, not rendered". This child registers no
    /// feature of its own, so a colour scale refused for a malformed threshold is counted against
    /// <c>F-CF-color-scale</c> rather than against some separate cfvo feature no registry row stands
    /// behind. Spelled as three calls rather than as one over a looked-up id because RENDLIO003
    /// admits only a <c>Features.*</c> constant at the call site — which is the point of the rule:
    /// a registry entry deleted or renamed breaks these three lines at the next build.
    /// </remarks>
    private static void ReportRefused(
        CfRuleType type,
        ReportLocation location,
        string detail,
        ReportBuilder report)
    {
        switch (type)
        {
            case CfRuleType.ColorScale:
                report.Add(Features.F_CF_ColorScale, FeatureStatus.Unsupported, location, detail);
                break;

            case CfRuleType.DataBar:
                report.Add(Features.F_CF_DataBar, FeatureStatus.Unsupported, location, detail);
                break;

            case CfRuleType.IconSet:
                report.Add(Features.F_CF_IconSet, FeatureStatus.Unsupported, location, detail);
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(type),
                    type,
                    "Only FS-04 §5.8–§5.10's rule types state a cfvo, so no other type reaches §4's "
                    + "refusal.");
        }
    }

    /// <summary>
    /// What FS-09 owes the report about a rule on the strength of its type alone: the rules
    /// FS-04 refuses on their own account, and the kinds it renders faithfully. Reported here
    /// rather than per matching cell, because what makes a rule unsupported is a fact about the
    /// rule — and because a rule whose range covers no rendered cell must still be reported
    /// (FS-00 §7: "silence is a defect").
    /// </summary>
    /// <remarks>
    /// <para><b>Once per rule, not once per matching cell.</b> The rule's own type is what decides
    /// its status, so the occurrence count is the number of <em>rules</em> in the file — the cadence
    /// §3 step 6 and W2503 already use. It is also why a rule whose range covers no rendered cell is
    /// still reported: FS-00 §7 makes silence a defect, and a rule that ran and matched nothing is
    /// not the same fact as a rule that was never looked at.</para>
    /// <para><b>Only the types a landed child of the FS-04 front implements appear here.</b> A type
    /// whose §5 section has not landed records nothing, because this module cannot yet claim it is
    /// rendered — <see cref="CfMatcher.Matches"/> throws for those rather than answering, so no
    /// conversion reaches them. Each sibling adds its own arm as it lands.</para>
    /// <para><b>Applied and approximated is a third answer, not a second.</b> An <c>expression</c>
    /// rule is <em>not applied</em> and says so; §5.1's two whole-rule refusals are settled from the
    /// rule alone (see <see cref="ReportCellIsRule"/>); §5.2's needle-less rule is refused on the
    /// same footing (see <see cref="ReportTextRule"/>); but a <c>timePeriod</c> rule <em>is</em>
    /// applied and is approximated whatever it matches, because §5.7 makes the answer depend on a
    /// date that is not in the file.</para>
    /// <para><b>The <c>rendered</c> entries carry no detail</b> (FS-09 §3): a detail says which
    /// documented deviation applies, and there is none — the rule is rendered per FS-04 §5.2 or
    /// §5.4. They also appear in <c>diagnose</c> mode only, which is that section's reporting rule
    /// and not this call site's business.</para>
    /// <para><b>Only for a rule §4 did not refuse.</b> The caller settles the refusal above this
    /// call and skips the rest of the iteration for a rule it declined, so nothing here has to ask
    /// again: a refused rule is already recorded <c>unsupported</c> under its own kind's feature,
    /// and its type has nothing to add.</para>
    /// </remarks>
    private static void ReportPerRule(
        string sheetName,
        CfRule rule,
        ReportBuilder report,
        CfEvaluationContext context)
    {
        switch (rule.Type)
        {
            case CfRuleType.Expression:
                ReportExpressionRule(sheetName, rule, report);
                break;

            case CfRuleType.CellIs:
                ReportCellIsRule(sheetName, rule, report);
                break;

            case CfRuleType.ContainsText
                or CfRuleType.NotContainsText
                or CfRuleType.BeginsWith
                or CfRuleType.EndsWith:
                ReportTextRule(sheetName, rule, report);
                break;

            case CfRuleType.DuplicateValues or CfRuleType.UniqueValues:
                ReportDupUniqueRule(sheetName, rule, report);
                break;

            case CfRuleType.Top10:
                ReportTop10Rule(sheetName, rule, report);
                break;

            case CfRuleType.AboveAverage:
                ReportAboveAverageRule(sheetName, rule, report);
                break;

            case CfRuleType.TimePeriod:
                ReportTimePeriodRule(sheetName, rule, report, context);
                break;

            case CfRuleType.ColorScale:
                ReportColorScaleRule(sheetName, rule, report);
                break;

            // dataBar and iconSet fall through here on purpose: they are reported by
            // ReportAppliedVisualRule, which the caller runs just after this method on the same
            // surviving-rule path. §5.8's colour scale is settled above instead, because the
            // refusal that can still befall it is not §4's — it is a fact about the rule's own
            // cfvo/colour count, which ReportColorScaleRule decides.
            default:
                break;
        }
    }

    /// <summary>
    /// What FS-09 owes the report about a <em>visual</em> rule §4 did not refuse — at this
    /// milestone, §5.9's <c>dataBar</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>Separate from <see cref="ReportPerRule"/> because of the cfvo.</b> The three visual
    /// kinds are the only rule types that state a value object, so they are the only ones whose
    /// report entry depends on §4's refusal at all; every other type's status follows from the
    /// rule's own attributes, so where it is reported relative to that check settles nothing about
    /// it. §5.10's icon set joins this method as its child lands, which is also why it is named for
    /// the class rather than for the bar; §5.8's colour scale is reported by
    /// <see cref="ReportColorScaleRule"/>, on the same condition.</para>
    /// <para><b>Once per rule, as always.</b> Whether a bar is banded follows from
    /// <c>DataBarSpec.Gradient</c> alone — a fact about the rule, true before any cell is looked at
    /// — so W2506 is raised here and not at a matching cell, the same cadence §3 step 6 gives W2504
    /// and §5.7 gives W2503. FS-04's W2506 row states the trigger in exactly those terms.</para>
    /// <para><b>Every bar is reported, whatever the twin states.</b> §5.9's <c>automatic</c> and
    /// <c>middle</c> axes, its <c>rightToLeft</c> mirror and its <c>Border</c> outline are all
    /// drawn by <see cref="CfDataBar.Build"/>, so there is no shape of <see cref="DataBarSpec"/>
    /// this pass has to skip — the status turns on <c>Gradient</c> alone, which is what W2506's row
    /// makes the trigger.</para>
    /// </remarks>
    private static void ReportAppliedVisualRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        if (rule.Type != CfRuleType.DataBar || rule.DataBar is not DataBarSpec bar)
        {
            return;
        }

        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        // "Solid (Gradient clear): one FillRect" — nothing is approximated about it, so the entry
        // carries no detail, the way §5.2's and §5.4's rendered entries do not.
        if (!bar.Gradient)
        {
            report.Add(Features.F_CF_DataBar, FeatureStatus.Rendered, location);
            return;
        }

        CfWarnings.Warn(report, CfWarnings.GradientBarBanded, [], location);
        report.Add(Features.F_CF_DataBar, FeatureStatus.Approximated, location, CfDataBar.GradientDetail);
    }

    /// <summary>
    /// §5.8's <c>colorScale</c>, rendered on the strength of the type alone — unless the element
    /// states a cfvo/colour count the section has no <c>m</c> for (FS-04 OPEN-30).
    /// </summary>
    /// <remarks>
    /// Whether §5.8 has an <c>m</c> is a fact about the rule, true before the first cell is looked
    /// at, so the split belongs here with the rest of what §3 decides once — the same footing, and
    /// the same shape, as §5.2's needle-less rule above. A rule refused this way is present in the
    /// file and not applied, which is what FS-09 §3 calls <c>unsupported</c>; reporting it
    /// <c>rendered</c> because of its type would be this module claiming a scale it declined.
    /// </remarks>
    private static void ReportColorScaleRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        if (!CfColorScaleRamp.IsApplicable(rule.ColorScale))
        {
            // OPEN-30's documented fallback. No warning code, for the reason Open 16's arity
            // refusal gives below: FS-04's table has none for this shape and inventing a W25xx is
            // banned, so the report carries the feature occurrence — still a ReportBuilder entry at
            // the moment of decision (FS-09), and still enough to move the run to exit 2.
            report.Add(
                Features.F_CF_ColorScale,
                FeatureStatus.Unsupported,
                location,
                CfColorScaleRamp.ArityDetail);
            return;
        }

        report.Add(Features.F_CF_ColorScale, FeatureStatus.Rendered, location);
    }

    /// <summary>§5.11: an <c>expression</c> rule this build cannot evaluate is not applied.</summary>
    private static void ReportExpressionRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);
        CfWarnings.Warn(report, CfWarnings.ExpressionNeedsRecalc, [ExpressionUnevaluatedReason], location);
        report.Add(Features.F_CF_Expression, FeatureStatus.Unsupported, location, ExpressionDetail);
    }

    /// <summary>§5.2's four text types, rendered unless the rule states no needle.</summary>
    /// <remarks>
    /// §5.2's four types. Rendered per that section — unless the rule states no @text at all,
    /// which §5.2 gives no rule for and OPEN-23 refuses: that rule is present in the file and
    /// not applied, which is what FS-09 §3 calls `unsupported`, and reporting it `rendered`
    /// because of its type would be this module saying it had honoured a rule it had declined.
    /// The needle is a fact about the rule, so the split belongs here with the rest of what §3
    /// decides before any cell is looked at.
    /// </remarks>
    private static void ReportTextRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        if (rule.Text is null)
        {
            report.Add(Features.F_CF_TextMatch, FeatureStatus.Unsupported, location, NeedleAbsentDetail);
            return;
        }

        report.Add(Features.F_CF_TextMatch, FeatureStatus.Rendered, location);
    }

    /// <summary>§5.4's two duplicate types, rendered on the strength of the type alone.</summary>
    private static void ReportDupUniqueRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);
        report.Add(Features.F_CF_DupUnique, FeatureStatus.Rendered, location);
    }

    /// <summary>§5.5's <c>top10</c>, rendered unless the rule states no usable <c>@rank</c>.</summary>
    /// <remarks>
    /// The split is §5.2's, for the same reason: <c>@rank</c> is what §5.5 defines <c>k</c> as, a
    /// rule stating none is present in the file and not applied — FS-09 §3's <c>unsupported</c> —
    /// and reporting it <c>rendered</c> on the strength of its type would be this module claiming
    /// it had honoured a rule it had declined. It is a fact about the rule, so it is settled here
    /// with the rest of what §3 decides before any cell is looked at. FS-04 OPEN-26.
    /// </remarks>
    private static void ReportTop10Rule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        if (CfTop10.RankOf(rule) is null)
        {
            report.Add(Features.F_CF_Top10, FeatureStatus.Unsupported, location, RankAbsentDetail);
            return;
        }

        report.Add(Features.F_CF_Top10, FeatureStatus.Rendered, location);
    }

    /// <summary>§5.6's <c>aboveAverage</c>, rendered on the strength of the type alone.</summary>
    /// <remarks>
    /// No split of its own, because §5.6 is total over the attributes §2 can carry: <c>@aboveAverage</c>
    /// and <c>@equalAverage</c> have §1 defaults, and an absent <c>@stdDev</c> is the section's own
    /// second branch rather than a gap in it. A domain where §4's mean or standard deviation is
    /// undefined is not an unsupported <em>rule</em> either — §5.6 states the answer for both
    /// ("matches nothing"), so the rule ran and rendered exactly what the section asks for.
    /// </remarks>
    private static void ReportAboveAverageRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);
        report.Add(Features.F_CF_AboveAvg, FeatureStatus.Rendered, location);
    }

    /// <summary>
    /// §5.7: a <c>timePeriod</c> rule <em>is</em> applied and is always approximated, whatever it
    /// matched, because the window it names is anchored at a date the file does not carry.
    /// </summary>
    private static void ReportTimePeriodRule(
        string sheetName,
        CfRule rule,
        ReportBuilder report,
        CfEvaluationContext context)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);
        CfWarnings.Warn(report, CfWarnings.TimePeriodReferenceDate, [context.ReferenceDateText], location);
        report.Add(
            Features.F_CF_TimePeriod,
            FeatureStatus.Approximated,
            location,
            TimePeriodDetail(context));
    }

    /// <summary>
    /// §5.1's two whole-rule refusals: an operand outside the operand grammar, and an operator and
    /// operand count that do not pair (Open 16).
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
    /// sits, and it is the more specific of the two facts. Open 16's arity gap is what the report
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
            // Open 16's documented fallback. No warning code: FS-04's table has none for this
            // shape and inventing a W25xx is banned, so the report carries the feature occurrence
            // — which is still a ReportBuilder entry at the moment of decision (FS-09), and still
            // moves the run to exit 2.
            report.Add(Features.F_CF_Cellis, FeatureStatus.Unsupported, location, CfCellIs.ArityDetail);
        }
    }
}
