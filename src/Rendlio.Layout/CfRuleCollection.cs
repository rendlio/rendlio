using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using CellValue = Rendlio.Model.CellValue;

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
/// Whether a section withheld the rule outright, already reported — §4's <c>cfvo</c> refusals among
/// them, W2501, W2502 and W2505. One flag for all, because "not applied" means the same thing however a
/// rule earned it. A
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
/// <param name="Prepared">
/// What FS-04 §7's <c>CollectRules</c> handed the external engine for this rule and got back:
/// §5.11's condition, §5.1's computed operands and §4's resolved <c>formula</c> thresholds. Never
/// null — a rule with nothing to prepare carries an empty one, so no call site has to ask whether
/// the slot exists before asking what is in it.
/// </param>
internal sealed record CfCompiledRule(
    CfRule Rule,
    DxfRecord? Dxf,
    CfDuplicateKeys? Duplicates,
    bool Refused,
    Lazy<CfRangeStatistics> Statistics,
    Lazy<CfColorScaleRamp?>? Scale,
    CfPreparedRule Prepared);

/// <summary>
/// FS-04 §3 steps 1 and 2: every <c>cfRule</c> of the sheet in one list, sorted by priority — plus
/// the per-rule facts §3 and §5 decide once rather than per cell.
/// </summary>
internal static class CfRuleCollection
{
    /// <summary>
    /// FS-09 §3 detail for an <c>expression</c> rule FS-11 §2.7's preflight refused.
    /// </summary>
    /// <remarks>
    /// <b>One wording for every cause, and the cause is W2502's.</b> FS-09 §6 forbids a stage to
    /// "vary the wording per occurrence — vary the location instead", and
    /// <see cref="ReportBuilder"/> keeps the first detail recorded for an aggregate, so a sentence
    /// naming <em>this</em> rule's cause would silently describe every other refused rule on the
    /// sheet. The cause travels on W2502's <c>{reason}</c>, once per rule at that rule's own
    /// location, which is where §5.11 puts it.
    /// </remarks>
    internal const string ExpressionDetail =
        "the rule's condition was not evaluated: FS-11 §2.7's per-rule preflight refused the "
        + "expression (FS-04 §5.11), and W2502 names the cause at the rule's own location; the "
        + "rule is not applied";

    /// <summary>
    /// FS-09 §3 detail for a rule FS-11 §2.7 (g) case 2's engine fault refused <em>after</em>
    /// collection — the refusal §5.11 states, reached at the fault rather than at the preflight.
    /// </summary>
    /// <remarks>
    /// <para><b>One wording, and it is not <see cref="ExpressionDetail"/>'s.</b> That sentence says
    /// the preflight refused the expression, which is false of a rule whose preflight passed and
    /// whose evaluation faulted — an <c>unsupported</c> entry whose detail describes a different
    /// event is the outcome FS-00 §3's no-silent-approximation rule exists to prevent, one step
    /// removed. The cause itself travels on W2502's <c>{reason}</c>, once per rule at that rule's own
    /// location, exactly as it does for a preflight refusal.</para>
    /// <para><b>Shared by both constructs that can fault after collection</b> — §5.11's condition
    /// and §5.1's computed operands — because it is a statement about the <em>rule</em>, which is
    /// what (g) case 2 makes a fault. The feature id the occurrence is filed under is what says
    /// which construct carried the formula, and <see cref="CfExpressionValues"/> carries it. §4's
    /// <c>formula</c> cfvo faults too and does not share this sentence: it is refused at collection
    /// under its rule's own kind, with <see cref="CfCfvo.FormulaFaultedDetail"/>.</para>
    /// <para><b>It closes on the clause every sentence of this set closes on</b> — "the rule is not
    /// applied" — which <c>CfUnevaluatedDetailTests</c> pins across all of them. A consumer reading
    /// the report reads the consequence in the same words whatever refused the rule, and the several
    /// causes differ only in the half of the sentence that names them.</para>
    /// </remarks>
    internal const string ExpressionFaultDetail =
        "the external engine faulted while the rule was being evaluated (FS-04 "
        + "§5.11, refusal after collection), which FS-11 §2.7 (g) case 2 makes a fact about the rule "
        + "— none of its cells are painted, the ones an earlier ask had already answered for "
        + "included — and W2502 names the cause at the rule's own location; the rule is not applied";

    /// <summary>
    /// FS-09 §3 detail for an <c>expression</c> rule stating no single condition (FS-04 §5.11).
    /// </summary>
    /// <remarks>
    /// §5.11: "A rule stating <b>no</b> <c>formula</c> child, or <b>two or more</b>, states no single
    /// condition. It is not applied … and counts one <c>unsupported</c> occurrence against
    /// <c>F-CF-expression</c> when the sheet's rules are collected, with a detail naming this
    /// paragraph. No warning code: FS-04's table has none for the shape."
    /// </remarks>
    internal const string NoConditionDetail =
        "an expression conditional-format rule states no single condition — no formula child, or "
        + "two or more (FS-04 §5.11); the rule is not applied";

    /// <summary>
    /// FS-09 §3 detail for a rule whose <c>@sqref</c> names no usable range, so there is no address
    /// for FS-04 §5.11's origin to be.
    /// </summary>
    /// <remarks>
    /// <para><b>Its own sentence, because it is its own cause.</b> FS-04 §5.11's origin is the
    /// top-left cell of the ranges in <c>@sqref</c>, and FS-01 §4.2 drops a range token it
    /// cannot read — so a rule every one of whose tokens was dropped states a formula and no place
    /// to evaluate it at. That is neither §5.11's "states no single condition" (the rule states
    /// exactly one) nor Open 44's relative reference (nothing was read to find one in), and FS-09
    /// asks a detail to describe what happened.</para>
    /// <para>No warning code, for the reason §5.11's own no-condition shape has none: FS-04's table
    /// states none for it and inventing a W25xx is banned. The occurrence is still a
    /// <see cref="ReportBuilder"/> entry at the moment of decision (FS-09) and still moves the run
    /// to exit 2.</para>
    /// </remarks>
    internal const string NoAnchorDetail =
        "a conditional-format rule states a formula but no usable @sqref range, and FS-04 §5.11 "
        + "anchors a formula at the top-left cell of its ranges (FS-01 §4.2 drops a range "
        + "token it cannot read); the rule is not applied";

    /// <summary>FS-09 §3 detail for a custom icon that does not exist.</summary>
    internal const string UnknownCustomIconDetail =
        "a custom icon of an icon set names a set or a place in it that does not exist (FS-04 §5.10); the icon "
        + "the rule's own set has at that place is drawn";

    /// <summary>FS-09 §3 detail for a pivot-table conditional-formatting block.</summary>
    internal const string PivotDetail =
        "pivot-table conditional formatting (conditionalFormatting/@pivot) is out of scope until M6 "
        + "(FS-04 §Scope); the block's rules are skipped";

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
            + " (FS-04 §5.7), which is not in the file; Excel uses the day it opens the file on";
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
    /// <param name="evaluator">
    /// FS-04 §5.11's external engine (FS-11 §2.7). Every formula the sheet will evaluate is prepared
    /// here — §7: "<c>CollectRules</c> is also where every formula this sheet will evaluate is
    /// prepared: one prepare call per rule, over an <c>expression</c> rule's own formula, over each
    /// computed <c>cellIs</c> operand (§5.1) and over each <c>formula</c> cfvo (§4)."
    /// </param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition (FS-02 §16.4), for the code a dxf claims by
    /// <c>@numFmtId</c> alone; <see langword="null"/> when the run stated none.
    /// </param>
    /// <returns>The rules to evaluate, ascending by priority and stable in document order.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<CfCompiledRule> Collect(
        Sheet sheet,
        StyleTable styles,
        ReportBuilder report,
        CfEvaluationContext context,
        ICfTwinMerge? twinMerge,
        CfDomain domain,
        CfCaps caps,
        ICfExpressionEvaluator evaluator,
        RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(domain);
        ArgumentNullException.ThrowIfNull(caps);
        ArgumentNullException.ThrowIfNull(evaluator);

        // §3 step 1: "collect every cfRule from all conditionalFormatting blocks of the sheet into
        // one list" — document order, block by block, which is what step 2's tie-break is defined
        // over. The range union is already on each rule (FS-04 §2), so nothing is attached here.
        var collected = new List<CfRule>();
        var skipped = new HashSet<string>(CfTwinKey.IdComparer);
        foreach (CfBlock block in sheet.ConditionalFormatting)
        {
            if (block.Pivot)
            {
                ReportPivotBlock(sheet.Name, block, report);
                skipped.UnionWith(block.Rules.Select(static rule => rule.TwinId).OfType<string>());
                continue;
            }

            collected.AddRange(block.Rules);
        }

        // §1: an icon set of the newer part that states a priority is a rule of its own, whatever its id.
        // Behind the classic ones, which is where the sort leaves it when two priorities are the same.
        var own = new List<CfRule>();
        foreach (CfRuleExtension extension in sheet.ConditionalFormattingExtensions.Where(IsRule))
        {
            if (extension.Pivot)
            {
                ReportPivotRule(CfRanges.Locate(sheet.Name, extension.Ranges), report);
            }
            else if (extension.Ranges.Count > 0)
            {
                own.Add(RuleOf(extension));
            }
        }

        // FS-04 §1's twin merge, between collection and the sort: it rewrites a rule's DataBar and
        // never changes which rules there are, so running it before step 2 costs the sort nothing
        // and keeps §5.9 reading one merged spec.
        IReadOnlyList<CfRule> merged = (twinMerge ?? new CfTwinMerge(caps.MayLookUp)).Merge(
            collected,

            // A twin of a rule in a pivot block is skipped with that rule, which W2513 has said. Handing
            // it to the merge would draw W2514's "no classic rule states this id" about a file in
            // which one does. And a rule of its own is nobody's twin.
            [
                .. sheet.ConditionalFormattingExtensions
                    .Where(twin => !IsRule(twin) && (twin.Id is null || !skipped.Contains(twin.Id))),
            ],
            sheet.Name,
            report);

        // §3 step 2: "sort ascending by Priority (LOWER number wins), ties by document order".
        // OrderBy is a stable sort, so the tie-break is the order the rules were collected in and
        // needs no second key — §1 calls @priority "unique per sheet" but writes the tie-break
        // down anyway, because a file may state duplicates and Excel-authored files sometimes do.
        List<CfCompiledRule> sorted =
        [
            .. merged
                .Concat(own)
                .OrderBy(static rule => rule.Priority)
                .Select(rule => Compile(rule.Withheld ? rule : CfRuleFormula.Read(rule), styles, sheet, report, domain)),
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
            CfCompiledRule compiled = sorted[at];
            CfRule rule = compiled.Rule;

            // §1's refusal came first of all, in the merge, with its own code and its own occurrence:
            // anything said about the rule here would count it a second time.
            if (rule.Withheld)
            {
                sorted[at] = compiled with { Refused = true };
                continue;
            }

            // §5.2 and §5.3: a rule of theirs without a formula paints nothing in Excel either, so the
            // page is what the file asks for and there is nothing else to say about it.
            if (!CfRuleFormula.Applies(rule))
            {
                CfFeatures.Report(report, rule.Type, FeatureStatus.Rendered, CfRanges.Locate(sheet.Name, rule.Ranges));
                sorted[at] = compiled with { Refused = true };
                continue;
            }

            // §4's refusal is settled first because §5's per-rule status depends on it: a rule the
            // section will not apply is `unsupported`, and it has already been counted as such
            // here. Reporting it `rendered` on the strength of its type as well would put two
            // contradictory occurrences in the report for one rule. The `continue` is what carries
            // that: every call below reports the rule as applied in some form, and none of them may
            // run for one §4 declined.
            //
            // It is also where §4's `formula` cfvos are prepared and resolved — §7: "ComputeStats
            // resolves a rule's formula cfvos at the same point, once, at §5.11's origin" — so the
            // one pass that decides whether a value object is usable is the one that asks the
            // engine for the ones that are.
            bool refused = ReportValueObjects(sheet, compiled, report, evaluator);

            if (refused)
            {
                sorted[at] = compiled with { Refused = true };
                continue;
            }

            ReportWholeColumnRange(sheet.Name, rule, domain, report);
            ReportIconSetRule(sheet.Name, rule, report);

            // The refusals §5 decides from the rule alone: a formula the engine would not prepare
            // (W2502), a `cellIs` whose operands do not pair with its operator, a text rule with no
            // needle, a `top10` with no rank, a colour scale with a stop count §5.8 has no answer
            // for. Each is reported `unsupported` there and takes the same `continue` §4's does,
            // because everything below this line reports a rule as applied in some form — a dxf
            // graded `rendered` for a rule that matches no cell is the report saying it twice, two
            // ways.
            if (ReportPerRule(sheet, compiled, report, context, evaluator))
            {
                sorted[at] = compiled with { Refused = true };
                continue;
            }

            CfDxfReport.Report(report, sheet.Name, rule, compiled.Dxf, styles, regional);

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

        // Empty here and filled by the reporting pass, which is the pass §8's rule-count cap bounds:
        // a rule past the cap is never evaluated, so it must not cost a preflight either. The ramp's
        // closure below captures this object rather than its contents, so it reads whatever the
        // second pass put in it — and it is forced at a cell, which is after both passes.
        var prepared = new CfPreparedRule();

        return new CfCompiledRule(
            rule,
            ResolveDxf(rule, styles, sheet.Name, report),
            DuplicateKeys(rule, domain),
            Refused: false,
            statistics,
            ColorScaleRamp(rule, statistics, prepared),
            prepared);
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
    private static Lazy<CfColorScaleRamp?>? ColorScaleRamp(
        CfRule rule,
        Lazy<CfRangeStatistics> statistics,
        CfPreparedRule prepared) =>
        rule.Type == CfRuleType.ColorScale
            ? new Lazy<CfColorScaleRamp?>(() => rule.ColorScale is ColorScaleSpec scale
                ? CfColorScaleRamp.Build(scale, statistics.Value, prepared)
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
    private static CfDuplicateKeys? DuplicateKeys(CfRule rule, CfDomain domain) =>
        rule.Type is CfRuleType.DuplicateValues or CfRuleType.UniqueValues
            ? domain.For(rule.Ranges).Duplicates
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
            ReportPivotRule(location, report);
        }
    }

    private static void ReportPivotRule(ReportLocation location, ReportBuilder report)
    {
        CfWarnings.Warn(report, CfWarnings.PivotUnsupported, [], location);
        report.Add(Features.F_CF_Pivot, FeatureStatus.Unsupported, location, PivotDetail);
    }

    /// <summary>
    /// Whether an <c>x14:cfRule</c> is a rule of its own that is applied: an icon set with a priority, and
    /// with nothing beside its set that §1 does not read.
    /// </summary>
    private static bool IsRule(CfRuleExtension extension) =>
        extension is { Priority: not null, IconSet: not null, UnreadContent: CfUnreadX14Content.None };

    /// <summary>The rule such an element states, in the shape a classic one has.</summary>
    private static CfRule RuleOf(CfRuleExtension extension) => new(
        extension.Priority.GetValueOrDefault(),
        CfRuleType.IconSet,
        extension.StopIfTrue,
        DxfId: null,
        extension.Ranges,
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: true,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        extension.IconSet,
        TwinId: null);

    /// <summary>
    /// FS-04 §4's value objects: every <c>formula</c> cfvo resolved through the external engine, and
    /// every other one checked for the <c>@val</c> §4 requires of it. A cfvo the section cannot use
    /// leaves the rule not applied, whichever of the three codes says so.
    /// </summary>
    /// <param name="sheet">The sheet the rule is on.</param>
    /// <param name="compiled">The rule's compiled slot, which the resolved thresholds land on.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="evaluator">FS-11 §2.7's engine.</param>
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
    private static bool ReportValueObjects(
        Sheet sheet,
        CfCompiledRule compiled,
        ReportBuilder report,
        ICfExpressionEvaluator evaluator)
    {
        CfRule rule = compiled.Rule;
        IReadOnlyList<Cfvo> cfvos = CfCfvo.Of(rule);
        string? detail = null;
        ReportLocation? location = null;
        bool evaluated = false;
        bool refusalReported = false;

        for (int at = 0; at < cfvos.Count; at++)
        {
            Cfvo cfvo = cfvos[at];

            if (CfCfvo.NeedsEngine(cfvo))
            {
                location ??= CfRanges.Locate(sheet.Name, rule.Ranges);
                FormulaCfvo outcome = ResolveFormulaCfvo(
                    sheet,
                    rule,
                    compiled,
                    cfvo,
                    at,
                    cfvos.Count,
                    report,
                    evaluator,
                    location,
                    refusalReported);

                if (outcome == FormulaCfvo.Resolved)
                {
                    evaluated = true;
                    continue;
                }

                // §4: "A formula §5.11's preflight refuses is **W2502, once per rule**, and the rule
                // is not applied." So a rule stating two refused thresholds owes the report one
                // W2502 — the cadence §5.11 fixes for that code and the one §5.1 states in the same
                // words for a computed operand ("one refusal with one cause to quote, not two").
                // The loop still runs, because W2501's and W2505's cadences are per value object and
                // this pass is the only place they are decided.
                //
                // Which outcome it was is returned rather than recovered from the detail it maps to:
                // the cadence above is W2502's and must not turn on two `const string`s the compiler
                // happens to intern as one literal, because the day either becomes computed the
                // failure is a silent second W2502.
                //
                // Both W2502 outcomes hold the latch, and neither is privileged over the other: the
                // cadence §4 fixes is the CODE's ("W2502, once per rule"), so a rule whose first
                // threshold the preflight refused and whose second the engine faulted on owes the
                // report one warning, and it is the first cause that gets quoted — the same order
                // `detail` below keeps for the occurrence, and the one ReportBuilder would impose on
                // an aggregate anyway.
                refusalReported |= outcome is FormulaCfvo.Refused or FormulaCfvo.Faulted;
                detail ??= DetailOf(outcome);
                continue;
            }

            if (CfCfvo.Refusal(cfvo, at + 1) is not CfCfvoRefusal refusal)
            {
                continue;
            }

            location ??= CfRanges.Locate(sheet.Name, rule.Ranges);
            CfWarnings.Warn(report, refusal.Code, [refusal.MessageArgument], location);

            // The first refusal is the one the occurrence's detail describes: the rule stops being
            // applied at that point, and a second cfvo's fault changes nothing about the outcome.
            detail ??= Detail(refusal.Code);
        }

        if (detail is not null)
        {
            ReportRefused(rule.Type, location!, detail, report);
            return true;
        }

        // §4's threshold reached the scale, so the id FS-04 registers for it says so — once per
        // rule, whatever the rule states it on, and only for a rule the section is going to apply.
        // `rendered` carries no detail (FS-09 §3): nothing was replaced by a fallback.
        if (evaluated)
        {
            report.Add(Features.F_CF_CfvoFormula, FeatureStatus.Rendered, location!);
        }

        return false;
    }

    /// <summary>
    /// FS-04 §4's <c>formula</c> cfvo: prepared and evaluated <b>once</b>, at §5.11's origin.
    /// </summary>
    /// <param name="sheet">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="compiled">Its compiled slot, which carries the resolved thresholds.</param>
    /// <param name="cfvo">The value object.</param>
    /// <param name="at">Its 0-based place among the rule's.</param>
    /// <param name="count">How many the rule states.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="evaluator">FS-11 §2.7's engine.</param>
    /// <param name="location">The rule's location, for every entry below.</param>
    /// <param name="refusalReported">
    /// Whether an earlier value object of this rule already drew W2502 — §4 raises that code once
    /// per rule, so the second refused threshold on one rule states no second cause.
    /// </param>
    /// <returns>What became of the threshold — <see cref="FormulaCfvo.Resolved"/>, or the refusal.</returns>
    /// <remarks>
    /// <para><b>Once, and not per cell</b> (§4): "a cfvo is a property of the rule's <em>scale</em>
    /// rather than of a cell — §4's other five types are each computed a single time over the rule's
    /// whole domain, and §5.8's ramp, §5.9's bar geometry and §5.10's <c>idx</c> walk each read one
    /// number." So the evaluation is at the origin, and costs §8's budget nothing.</para>
    /// <para><b>Three outcomes, three codes.</b> A relative reference inside is <b>Open 44</b>'s
    /// fallback — W2501, refused before the expression is evaluated; a preflight refusal is
    /// <b>W2502</b> with the cfvo named first and then the cause; a result that is not a Number is
    /// <b>W2505</b> with "<c>formula result is not a number</c>" after the same identification. All
    /// three leave the rule not applied.</para>
    /// </remarks>
    private static FormulaCfvo ResolveFormulaCfvo(
        Sheet sheet,
        CfRule rule,
        CfCompiledRule compiled,
        Cfvo cfvo,
        int at,
        int count,
        ReportBuilder report,
        ICfExpressionEvaluator evaluator,
        ReportLocation location,
        bool refusalReported)
    {
        string identification = CfCfvo.Identify(cfvo, at + 1);
        string text = cfvo.Formula ?? string.Empty;

        // A rule whose every @sqref token was refused (FS-01 §4.2) has no origin at all, so there is
        // nothing to anchor a threshold against — and nothing to scan for Open 44 either, since what
        // Open 44 refuses is a reference that would re-anchor. Its own outcome, with its own detail:
        // the two were folded together, and W2501's "carries a relative reference" then named a
        // cause that had not fired.
        if (OriginOf(rule) is not CellRef origin)
        {
            return FormulaCfvo.NoAnchor;
        }

        // Open 44's fallback, and it is taken FIRST because §4 says so: "a `formula` cfvo whose text
        // carries any relative reference is refused **before the engine is asked**, with W2501".
        // Before, and not after a preflight — otherwise the answer would be W2502's on a run whose
        // engine is unavailable and W2501's on one whose engine is there, for one file. The reading
        // is CfFormulaScan's, a detection-only walk of the characters (FS-11 §1 constraint 1).
        if (CfFormulaScan.CarriesRelativeReference(text))
        {
            CfWarnings.Warn(report, CfWarnings.OperandNotLiteralOrCellRef, [identification], location);
            return FormulaCfvo.RelativeReference;
        }

        CfPreparedExpression? prepared = evaluator.Prepare(
            compiled.Prepared.AskOf(evaluator, sheet.Index, origin),
            text,
            out CfExpressionRefusal? refusal);

        if (prepared is null)
        {
            if (!refusalReported)
            {
                CfWarnings.Warn(
                    report,
                    CfWarnings.ExpressionNeedsRecalc,
                    [Reason(refusal, identification)],
                    location);
            }

            return FormulaCfvo.Refused;
        }

        // §4 resolves the threshold ONCE, at the origin — so the cell list is that one address and
        // this is the rule's whole engine demand for it. §8 charges it nothing ("preparing a rule's
        // formula, preflighting it and resolving its `formula` cfvos are per-rule work done before
        // the walk"), which is what CfExpressionValues.Spend grants.
        CellValue? resolved = CfExpressionValues.Once(
            evaluator,
            prepared,
            origin,
            out CfExpressionRefusal? fault);

        // FS-11 §2.7 (g) case 2, at §4's one evaluation. Taken BEFORE the non-Number arm below,
        // because a fault returns no value at all and that arm would otherwise read the absence as
        // "the engine answered with something that is not a number" — W2505 and a detail describing
        // the user's file, for an event that happened to the run. The cause is stated alone, as it
        // is at §5.11's later moment: (g) case 2 makes a fault a fact about the rule.
        if (fault is not null)
        {
            if (!refusalReported)
            {
                CfWarnings.Warn(
                    report,
                    CfWarnings.ExpressionNeedsRecalc,
                    [Reason(fault, construct: null)],
                    location);
            }

            return FormulaCfvo.Faulted;
        }

        if (resolved is not CellValue.Number number)
        {
            CfWarnings.Warn(
                report,
                CfWarnings.MalformedCfvo,
                [identification + ": " + CfCfvo.NotNumericArgument],
                location);
            return FormulaCfvo.NotNumeric;
        }

        compiled.Prepared.SetThreshold(at, count, number.Value);
        return FormulaCfvo.Resolved;
    }

    /// <summary>
    /// What became of one <c>formula</c> cfvo — FS-04 §4's three refusal outcomes, the no-anchor
    /// shape and the resolved one.
    /// </summary>
    /// <remarks>
    /// Returned rather than inferred from the FS-09 detail each maps to, because the caller's W2502
    /// cadence turns on exactly one of them (<see cref="Refused"/>) and reading that back off a
    /// string is a cadence resting on literal interning.
    /// </remarks>
    private enum FormulaCfvo
    {
        /// <summary>The engine answered with a Number and the threshold stands.</summary>
        Resolved,

        /// <summary>The rule states no usable <c>@sqref</c> range, so there is no origin.</summary>
        NoAnchor,

        /// <summary>Open 44: the text carries a relative reference. W2501, raised.</summary>
        RelativeReference,

        /// <summary>FS-11 §2.7's preflight refused it. W2502, once per rule.</summary>
        Refused,

        /// <summary>
        /// FS-11 §2.7 (g) case 2: the engine faulted while resolving it. W2502, once per rule, on
        /// the same latch as <see cref="Refused"/> — §4 states that cadence for the code and not for
        /// the cause, and §5.1 states it as a property of the rule ("one refusal with one cause to
        /// quote, not two").
        /// </summary>
        Faulted,

        /// <summary>It evaluated to something that is not a Number. W2505, raised.</summary>
        NotNumeric,
    }

    /// <summary>The FS-09 §3 detail one <c>formula</c> cfvo outcome refuses its rule with.</summary>
    private static string DetailOf(FormulaCfvo outcome) => outcome switch
    {
        FormulaCfvo.NoAnchor => NoAnchorDetail,
        FormulaCfvo.RelativeReference => CfCfvo.FormulaDetail,
        FormulaCfvo.Refused => CfCfvo.FormulaRefusedDetail,
        FormulaCfvo.Faulted => CfCfvo.FormulaFaultedDetail,
        FormulaCfvo.NotNumeric => CfCfvo.FormulaNotNumericDetail,
        _ => throw new ArgumentOutOfRangeException(
            nameof(outcome),
            outcome,
            "FormulaCfvo.Resolved refuses nothing, so it has no FS-09 detail; the caller tests for "
            + "it before asking."),
    };

    /// <summary>
    /// FS-04 §5.11's origin for a rule: the top-left cell of the rectangle around every range in
    /// its <c>@sqref</c>, or <see langword="null"/> for a rule that states no range at all.
    /// </summary>
    /// <remarks>
    /// The anchor §5.1 states for a cell-reference operand is the same one, and
    /// <see cref="CfPreparedRule.AnchorOf"/> is where <see cref="CfCellIs"/> reads it.
    /// </remarks>
    private static CellRef? OriginOf(CfRule rule) => CfRanges.BoundingBox(rule.Ranges)?.From;

    /// <summary>
    /// W2502's <c>{reason}</c>, composed as FS-04 §5.11 states it.
    /// </summary>
    /// <param name="refusal">The preflight's cause.</param>
    /// <param name="construct">
    /// How this rule names the formula the cause belongs to — <c>operand '…'</c> or
    /// <c>cfvo 2 (formula)</c> — or <see langword="null"/> for a rule whose only formula is its own
    /// <c>cfRule/formula[1]</c>, which "has nothing to disambiguate and states the cause alone".
    /// </param>
    /// <returns>The hole's text.</returns>
    /// <remarks>
    /// §5.11: "A cause that belongs to the rule as a whole — the engine is unavailable — is stated
    /// alone, because naming a construct would suggest the others were fine. A cause that belongs to
    /// one formula among several names that formula first and then the cause." So the construct is
    /// dropped for a whole-rule cause even where the caller offered one, which is why the two halves
    /// are composed here and not at the four call sites.
    /// </remarks>
    private static string Reason(CfExpressionRefusal? refusal, string? construct)
    {
        // A null refusal beside a null prepared expression is an evaluator that answered neither
        // question. Naming the shape is better than an empty hole, which is exactly what §5.11's
        // {reason} exists to prevent.
        if (refusal is null)
        {
            return "engine unavailable: the expression evaluator refused the formula without naming a cause";
        }

        return refusal.BelongsToTheWholeRule || construct is null
            ? refusal.Reason
            : construct + ": " + refusal.Reason;
    }

    /// <summary>
    /// FS-04 §5.11's <b>refusal after collection</b> — the one FS-11 §2.7 (g) case 2's engine fault
    /// produces, for a rule whose preflight had already passed and whose <c>rendered</c> occurrence
    /// this file had already posted.
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">The rule's own location, which every entry about it carries.</param>
    /// <param name="construct">Which of §5.11's and §5.1's constructs carried the refused formula.</param>
    /// <param name="refusal">The fault, as the evaluator's adapter constructed it.</param>
    /// <remarks>
    /// <para><b>Here and not at the fault site, which is <see cref="CfExpressionValues.At"/>.</b>
    /// This file and <c>CfTwinMerge</c> are the whole of this front's <c>unsupported</c> sites —
    /// `docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md` §2.6 rests its second ground on that being true
    /// — so a refusal posted from a third file
    /// would falsify a filed ruling's argument without touching it. Keeping the two entries beside
    /// the preflight's is also what makes the pair legible: §5.11's two moments differ in when they
    /// fire and in nothing else they report.</para>
    /// <para><b>The same status and the same code as the preflight, at a later moment.</b> The
    /// <c>rendered</c> occurrence already posted is not withdrawn: FS-09 §6 deduplicates on
    /// <c>(featureId, status)</c>, so the report carries both, and both are true — the rule was
    /// collected and run, then refused. FS-09 §4's ladder reads the <c>unsupported</c> one, which is
    /// the surface FS-11 §2.7 (g)'s closing paragraph already requires to move.</para>
    /// <para><b>The cause is stated alone and names no construct.</b> §5.11: "A cause that belongs
    /// to the rule as a whole … is stated alone, because naming a construct would suggest the others
    /// were fine" — and (g) case 2 makes a fault exactly that, "a fact about the rule rather than
    /// about the cells it was asked about". <see cref="Reason"/> reads the same split off the
    /// refusal, so the wording is the preflight's and not a second one.</para>
    /// <para><b>Two arms and not a feature id in a field</b> — see
    /// <see cref="CfExpressionConstruct"/> for why the constant is written out at each. The detail
    /// is one sentence for both, because it is a statement about the rule; which construct carried
    /// the formula is what the feature id says.</para>
    /// </remarks>
    internal static void ReportExpressionFault(
        ReportBuilder report,
        ReportLocation location,
        CfExpressionConstruct construct,
        CfExpressionRefusal refusal)
    {
        CfWarnings.Warn(report, CfWarnings.ExpressionNeedsRecalc, [Reason(refusal, construct: null)], location);

        if (construct == CfExpressionConstruct.Condition)
        {
            report.Add(Features.F_CF_Expression, FeatureStatus.Unsupported, location, ExpressionFaultDetail);
            return;
        }

        report.Add(Features.F_CF_CellisExpr, FeatureStatus.Unsupported, location, ExpressionFaultDetail);
    }

    /// <summary>
    /// FS-04 §5.10's occurrence: one for each rule, and W2508 for a set name Excel does not know.
    /// </summary>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="report">The run accumulator.</param>
    /// <remarks>
    /// <para><b>An applied rule is <c>rendered</c> here, not at the cell.</b> Which set a rule names is a
    /// fact about the rule, true before the first cell is looked at, so a rule covering ten thousand cells
    /// owes the report one entry, and a rule whose range covers no rendered cell is still reported.</para>
    /// <para><b>An unknown name is <c>rendered</c> too</b>, because the traffic lights in its place are
    /// Excel's own (<see cref="CfIconSelection"/>); W2508 says whose choice they are.</para>
    /// <para><b>A custom set is counted a second time,</b> against <c>F-CF-icon-custom</c>. It is
    /// <c>approximated</c> there, with W2507, when one of the icons it names does not exist.</para>
    /// <para><b>A rule with no <c>iconSet</c> child answers nothing.</b> FS-04 §1 has the parse drop a
    /// child it cannot read, so there is no set to look up.</para>
    /// </remarks>
    private static void ReportIconSetRule(string sheetName, CfRule rule, ReportBuilder report)
    {
        if (rule.Type != CfRuleType.IconSet || rule.IconSet is not IconSetSpec icons)
        {
            return;
        }

        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);
        if (!CfIconSelection.Knows(icons))
        {
            CfWarnings.Warn(report, CfWarnings.UnknownIconSet, [icons.SetName], location);
        }

        report.Add(Features.F_CF_IconSet, FeatureStatus.Rendered, location);
        if (icons.CustomIcons is null)
        {
            return;
        }

        if (CfIconSelection.KnowsCustomIcons(icons))
        {
            report.Add(Features.F_CF_IconCustom, FeatureStatus.Rendered, location);
            return;
        }

        CfWarnings.Warn(report, CfWarnings.UnknownCustomIcon, [icons.SetName], location);
        report.Add(Features.F_CF_IconCustom, FeatureStatus.Approximated, location, UnknownCustomIconDetail);
    }

    /// <summary>
    /// FS-04's <b>W2509</b>: a rule whose <c>@sqref</c> covers whole rows or whole columns is
    /// evaluated over the rendered cells only.
    /// </summary>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="domain">The sheet's domain, which has asked the rule's list of ranges once.</param>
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
    private static void ReportWholeColumnRange(string sheetName, CfRule rule, CfDomain domain, ReportBuilder report)
    {
        if (!domain.For(rule.Ranges).CoversWholeBands)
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
    /// <para><b>Applied and approximated is a third answer, not a second.</b> An <c>expression</c> rule and
    /// a <c>cellIs</c> one may be refused, by the engine or on their own shape; a <c>timePeriod</c> rule
    /// <em>is</em> applied and is approximated whatever it matches, because §5.7 makes the answer depend
    /// on a date that is not in the file.</para>
    /// <para><b>The <c>rendered</c> entries carry no detail</b> (FS-09 §3): a detail says which
    /// documented deviation applies, and there is none — the rule is rendered per FS-04 §5.2 or
    /// §5.4. They also appear in <c>diagnose</c> mode only, which is that section's reporting rule
    /// and not this call site's business.</para>
    /// <para><b>Only for a rule §4 did not refuse.</b> The caller settles the refusal above this
    /// call and skips the rest of the iteration for a rule it declined, so nothing here has to ask
    /// again: a refused rule is already recorded <c>unsupported</c> under its own kind's feature,
    /// and its type has nothing to add.</para>
    /// </remarks>
    private static bool ReportPerRule(
        Sheet sheet,
        CfCompiledRule compiled,
        ReportBuilder report,
        CfEvaluationContext context,
        ICfExpressionEvaluator evaluator)
    {
        CfRule rule = compiled.Rule;
        string sheetName = sheet.Name;

        switch (rule.Type)
        {
            case CfRuleType.Expression:
                return ReportExpressionRule(sheet, compiled, report, evaluator);

            case CfRuleType.CellIs:
                return ReportCellIsRule(sheet, compiled, report, evaluator);

            // Rendered on the strength of the type alone: §5.2, §5.3 and §5.4 answer for every cell
            // once CfRuleFormula has read the rule's formula, and nothing about a rule of theirs is
            // left to refuse.
            case CfRuleType.ContainsText
                or CfRuleType.NotContainsText
                or CfRuleType.BeginsWith
                or CfRuleType.EndsWith
                or CfRuleType.ContainsBlanks
                or CfRuleType.NotContainsBlanks
                or CfRuleType.ContainsErrors
                or CfRuleType.NotContainsErrors
                or CfRuleType.DuplicateValues
                or CfRuleType.UniqueValues:
                CfFeatures.Report(report, rule.Type, FeatureStatus.Rendered, CfRanges.Locate(sheetName, rule.Ranges));
                break;

            case CfRuleType.Top10:
                return ReportTop10Rule(sheetName, rule, report);

            case CfRuleType.AboveAverage:
                ReportAboveAverageRule(sheetName, rule, report);
                break;

            case CfRuleType.TimePeriod:
                ReportTimePeriodRule(sheetName, rule, report, context);
                break;

            case CfRuleType.ColorScale:
                return ReportColorScaleRule(sheetName, rule, report);

            // dataBar and iconSet fall through here on purpose: they are reported by
            // ReportAppliedVisualRule, which the caller runs just after this method on the same
            // surviving-rule path. §5.8's colour scale is settled above instead, because the
            // refusal that can still befall it is not §4's — it is a fact about the rule's own
            // cfvo/colour count, which ReportColorScaleRule decides.
            default:
                break;
        }

        return false;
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
            bool odd = bar.AxisPosition == DataBarAxisPosition.Middle && bar.MinLength > bar.MaxLength;
            report.Add(
                Features.F_CF_DataBar,
                odd ? FeatureStatus.Approximated : FeatureStatus.Rendered,
                location,
                odd ? CfDataBar.LengthsOutOfOrderDetail : null);
            return;
        }

        CfWarnings.Warn(report, CfWarnings.GradientBarBanded, [], location);
        report.Add(Features.F_CF_DataBar, FeatureStatus.Approximated, location, CfDataBar.GradientDetail);
    }

    /// <summary>
    /// §5.9's bar whose bounds are further apart than a double holds: no cell of the rule has one, and
    /// the rule's own occurrence, made before any value was read, said it would.
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    internal static void ReportBarSpan(ReportBuilder report, string sheetName, CfRule rule) => report.Add(
        Features.F_CF_DataBar,
        FeatureStatus.Unsupported,
        CfRanges.Locate(sheetName, rule.Ranges),
        CfDataBar.SpanOverflowDetail);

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
    private static bool ReportColorScaleRule(string sheetName, CfRule rule, ReportBuilder report)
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
            return true;
        }

        report.Add(Features.F_CF_ColorScale, FeatureStatus.Rendered, location);
        return false;
    }

    /// <summary>
    /// §5.11: the rule's condition prepared at its origin, or the rule withheld with the cause named.
    /// </summary>
    /// <param name="sheet">The sheet the rule is on.</param>
    /// <param name="compiled">The rule's compiled slot, which the prepared condition lands on.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="evaluator">FS-11 §2.7's engine.</param>
    /// <returns>Whether the rule was withheld.</returns>
    /// <remarks>
    /// <para><b>A rule stating no condition, or two, is withheld with no warning code at all</b>
    /// (§5.11): "It is not applied … and counts one <c>unsupported</c> occurrence against
    /// <c>F-CF-expression</c> when the sheet's rules are collected, with a detail naming this
    /// paragraph. No warning code: FS-04's table has none for the shape." Decided before the engine
    /// is asked, because a rule with no single condition has nothing to hand over.</para>
    /// <para><b>W2502 once per rule, at collection</b> — "so a rule covering no rendered cell is
    /// still reported". The <c>{reason}</c> is the preflight's own cause and the construct is not
    /// named: "a rule whose only formula is its own <c>cfRule/formula[1]</c> has nothing to
    /// disambiguate and states the cause alone".</para>
    /// <para><b>A prepared rule is <c>rendered</c> here</b>, on the same cadence every other type's
    /// status is settled on: §5.11 makes the rule's disposition a fact about the rule, and the
    /// occurrence count is the number of rules in the file rather than the number of cells they
    /// matched. Whether the condition then claims a cell is §3's and moves nothing here — a rule
    /// that ran and matched nothing still ran.</para>
    /// </remarks>
    private static bool ReportExpressionRule(
        Sheet sheet,
        CfCompiledRule compiled,
        ReportBuilder report,
        ICfExpressionEvaluator evaluator)
    {
        CfRule rule = compiled.Rule;
        ReportLocation location = CfRanges.Locate(sheet.Name, rule.Ranges);

        if (rule.Operands.Count != 1 || CfOperandText.Of(rule.Operands[0]) is not string text)
        {
            report.Add(Features.F_CF_Expression, FeatureStatus.Unsupported, location, NoConditionDetail);
            return true;
        }

        // A rule whose every @sqref token was refused (FS-01 §4.2) states its one condition and no
        // address to evaluate it at. Its own detail, and not §5.11's no-condition sentence: that one
        // reads "no formula child, or two or more", which is not what happened here.
        if (OriginOf(rule) is not CellRef origin)
        {
            report.Add(Features.F_CF_Expression, FeatureStatus.Unsupported, location, NoAnchorDetail);
            return true;
        }

        CfPreparedExpression? prepared = evaluator.Prepare(
            compiled.Prepared.AskOf(evaluator, sheet.Index, origin),
            text,
            out CfExpressionRefusal? refusal);

        if (prepared is null)
        {
            CfWarnings.Warn(report, CfWarnings.ExpressionNeedsRecalc, [Reason(refusal, construct: null)], location);
            report.Add(Features.F_CF_Expression, FeatureStatus.Unsupported, location, ExpressionDetail);
            return true;
        }

        compiled.Prepared.SetCondition(
            new CfExpressionValues(
                evaluator,
                prepared,
                compiled.Prepared,
                report,
                location,
                CfExpressionConstruct.Condition));
        report.Add(Features.F_CF_Expression, FeatureStatus.Rendered, location);
        return false;
    }

    /// <summary>§5.5's <c>top10</c>, rendered unless the rule states no usable <c>@rank</c>.</summary>
    /// <remarks>
    /// The split is §5.2's, for the same reason: <c>@rank</c> is what §5.5 defines <c>k</c> as, a
    /// rule stating none is present in the file and not applied — FS-09 §3's <c>unsupported</c> —
    /// and reporting it <c>rendered</c> on the strength of its type would be this module claiming
    /// it had honoured a rule it had declined. It is a fact about the rule, so it is settled here
    /// with the rest of what §3 decides before any cell is looked at. FS-04 OPEN-26.
    /// </remarks>
    private static bool ReportTop10Rule(string sheetName, CfRule rule, ReportBuilder report)
    {
        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);

        if (CfTop10.RankOf(rule) is null)
        {
            report.Add(Features.F_CF_Top10, FeatureStatus.Unsupported, location, RankAbsentDetail);
            return true;
        }

        report.Add(Features.F_CF_Top10, FeatureStatus.Rendered, location);
        return false;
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
    /// §5.1's one remaining whole-rule refusal — an operator and operand count that do not pair
    /// (Open 16) — and the preparation of every computed operand the rule states.
    /// </summary>
    /// <param name="sheet">The sheet the rule is on.</param>
    /// <param name="compiled">The rule's compiled slot, which the prepared operands land on.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="evaluator">FS-11 §2.7's engine.</param>
    /// <returns>Whether the rule was withheld.</returns>
    /// <remarks>
    /// <para><b>The arity is settled first, and that is §5.1's own reversal.</b> "A rule that states
    /// one [computed operand] <b>and</b> miscounts is refused by the arity paragraph above, which is
    /// settled from <c>@operator</c> and the child count alone and therefore before any operand is
    /// read: the engine is never asked, no W2502 is owed for a rule that was never going to be
    /// applied, and the single <c>unsupported</c> occurrence is <c>F-CF-cellis</c>'s." Before this
    /// front the grammar was itself a refusal, both facts were refusals, and the more specific of
    /// the two won; the grammar has stopped refusing, so only one is left.</para>
    /// <para><b>W2502 once per rule, naming the first operand that could not be evaluated</b> — the
    /// cadence §5.1 states and the one §3 step 6 and §5.11 already use: it is settled before any cell
    /// is looked at, so a rule covering ten thousand cells owes the report one entry, and "a rule
    /// stating two unevaluable operands is one refusal with one cause to quote, not two". The
    /// occurrence count of <c>F-CF-cellis-expr</c> is therefore the number of <c>cellIs</c> rules
    /// that did not run for that reason — the same reading W2513's row gives <c>F-CF-pivot</c>.</para>
    /// <para><b>A rule with a computed operand that <em>did</em> run is <c>rendered</c> here.</b>
    /// §5.1: "one <c>rendered</c> occurrence per rule with a computed operand that did". A rule whose
    /// operands are all literals or cell references asks no engine, and is <c>rendered</c> against
    /// <c>F-CF-cellis</c>.</para>
    /// </remarks>
    private static bool ReportCellIsRule(
        Sheet sheet,
        CfCompiledRule compiled,
        ReportBuilder report,
        ICfExpressionEvaluator evaluator)
    {
        CfRule rule = compiled.Rule;
        ReportLocation location = CfRanges.Locate(sheet.Name, rule.Ranges);

        // Open 16's arity, settled from @operator and the child count alone and therefore BEFORE any
        // operand is read — which is why it now comes first. §5.1: "A rule that states one and also
        // miscounts is refused by the arity paragraph above … the engine is never asked, no W2502 is
        // owed for a rule that was never going to be applied, and the single `unsupported`
        // occurrence is F-CF-cellis's as that paragraph states." That reverses which of two true
        // facts a doubly-broken rule is reported as, and this front is the one §5.1 names as doing
        // it: the grammar has stopped being a refusal, so the arity is the only one left.
        //
        // No warning code: FS-04's table has none for this shape and inventing a W25xx is banned, so
        // the report carries the feature occurrence — which is still a ReportBuilder entry at the
        // moment of decision (FS-09), and still moves the run to exit 2.
        if (rule.Operator is not CfOperator op || rule.Operands.Count != CfCellIs.OperandCount(op))
        {
            report.Add(Features.F_CF_Cellis, FeatureStatus.Unsupported, location, CfCellIs.ArityDetail);
            return true;
        }

        bool computed = false;
        for (int at = 0; at < rule.Operands.Count; at++)
        {
            CfOperand operand = rule.Operands[at];
            if (operand.Kind != CfOperandKind.Expression)
            {
                continue;
            }

            computed = true;

            // Neither shape is an engine refusal, so neither is W2502's — the rule is simply not
            // applied, on §5.1's own terms, and the occurrence says which construct did it. The two
            // take separate details because they are separate causes: an Expression operand with no
            // text is a shape FS-01's reader cannot produce, while a rule whose every @sqref token
            // was refused (FS-01 §4.2) has a readable operand and no anchor to prepare it against —
            // and §5.1's operand detail says "W2502 names the cause", which for the second is a
            // code that was never raised.
            if (CfOperandText.Of(operand) is not string text)
            {
                report.Add(
                    Features.F_CF_CellisExpr,
                    FeatureStatus.Unsupported,
                    location,
                    CfCellIs.ExpressionOperandDetail);
                return true;
            }

            if (OriginOf(rule) is not CellRef origin)
            {
                report.Add(Features.F_CF_CellisExpr, FeatureStatus.Unsupported, location, NoAnchorDetail);
                return true;
            }

            CfPreparedExpression? prepared = evaluator.Prepare(
                compiled.Prepared.AskOf(evaluator, sheet.Index, origin),
                text,
                out CfExpressionRefusal? refusal);

            if (prepared is null)
            {
                // §5.1: "When the engine refuses one, the rule is refused whole: W2502, once per
                // rule, naming the first operand in document order that could not be evaluated. …
                // A rule stating two unevaluable operands is one refusal with one cause to quote,
                // not two." Hence the return rather than a second lap.
                CfWarnings.Warn(
                    report,
                    CfWarnings.ExpressionNeedsRecalc,
                    [Reason(refusal, "operand '" + text + "'")],
                    location);
                report.Add(
                    Features.F_CF_CellisExpr,
                    FeatureStatus.Unsupported,
                    location,
                    CfCellIs.ExpressionOperandDetail);
                return true;
            }

            compiled.Prepared.SetOperand(
                at,
                rule.Operands.Count,
                new CfExpressionValues(
                    evaluator,
                    prepared,
                    compiled.Prepared,
                    report,
                    location,
                    CfExpressionConstruct.CellIsOperand));
        }

        // §5.1: "one `rendered` occurrence per rule with a computed operand that did [run]". A rule
        // whose operands are all literals or cell references is the other feature's.
        if (computed)
        {
            report.Add(Features.F_CF_CellisExpr, FeatureStatus.Rendered, location);
        }
        else
        {
            report.Add(Features.F_CF_Cellis, FeatureStatus.Rendered, location);
        }

        return false;
    }
}
