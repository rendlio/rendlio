using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §3's evaluation of one sheet's conditional formatting: the sheet's rules in priority
/// order, and what they resolve to for any cell of it.
/// </summary>
/// <remarks>
/// <para><b>Built once per sheet, queried per cell.</b> Everything a rule decides on its own —
/// FS-04 §1's twin merge, §3 step 2's sort, §3 step 6's <c>@dxfId</c> resolution and the
/// detect-only reporting of §5 and §Scope — happens in <see cref="Create"/>, so the per-cell path
/// reads and never reports. That is also what keeps the report's counts equal to the number of
/// <em>rules</em> in the file rather than to the number of cells they cover.</para>
/// <para><b>Cached values only</b> (ADR-002). Nothing here recalculates, and no clock, network or
/// random source is reachable from it (FS-00 §3 R3/R4, RENDLIO001/002) — the same sheet, style
/// table and <see cref="CfEvaluationContext"/> give the same answer every time. §5.7's reference
/// date is the one input that is not in the file, which is why it arrives resolved
/// (<see cref="CfReferenceDate.Resolve"/>) rather than as the flags it is resolved from.</para>
/// <para><b>FS-04 §8's caps are metered here, over the whole sheet.</b> Two of the three are per
/// cell — a rule's statistics domain, measured before its first match, and a running count of the
/// (rule × cell) evaluations the sheet has cost — so the evaluator carries the meter and every
/// <see cref="Evaluate(CellRef)"/> call spends against it. The state that makes is one integer,
/// <see cref="CfCaps.SkipFrom"/>, and passing a cap only ever lowers it. See
/// <see cref="CfCaps"/> for what that costs a caller evaluating one sheet from several threads.</para>
/// <para><b>Which cells to ask about is not this type's question.</b> FS-04 §7 iterates the
/// sheet's <c>RenderedCells</c> — "cells on any printed page", which FS-03 §4 decides — and hidden
/// rows and columns are excluded from rendering while their values still count in §4's statistics.
/// This type answers for whatever address it is handed, which is what lets
/// <see cref="CfSheetEvaluation"/> and <see cref="CfSheetFacets"/> both use it.</para>
/// <para><b>§7's interval index is what makes that per-cell.</b> <see cref="Candidates"/> and
/// <see cref="Evaluate(CellRef)"/> both go through <see cref="CfIntervalIndex"/> rather than scanning the
/// sheet's rules, because §8's rule cap is 65 536 and a containment scan is outside every one of its
/// three meters — see that type for why a whole-column <c>@sqref</c> costs it nothing.</para>
/// </remarks>
public sealed class CfEvaluator
{
    /// <summary>How many refused rules a cell may pass over for one look-up of §8's.</summary>
    private const int RefusalsPerLookUp = 64;

    private readonly Sheet _sheet;
    private readonly CfDomain _domain;
    private readonly CfCaps _caps;
    private readonly IReadOnlyList<CfCompiledRule> _rules;
    private readonly CfSheetValues _values;
    private readonly CfMatchContext _context;
    private readonly Lazy<Dictionary<CfRule, int>> _byRule;
    private readonly Lazy<CfIntervalIndex> _index;
    private readonly Lazy<CfIntervalIndex> _merges;
    private int _faults;
    private bool _passed;

    private CfEvaluator(
        Sheet sheet,
        CfDomain domain,
        CfCaps caps,
        IReadOnlyList<CfCompiledRule> rules,
        CfCellText text,
        CfEvaluationContext context,
        ReportBuilder report)
    {
        _sheet = sheet;
        _domain = domain;
        _caps = caps;
        _rules = rules;
        _values = new CfSheetValues(sheet.Rows);
        Context = context;

        // The per-sheet services §5 dispatches on, composed once here rather than at each cell:
        // §5.1's grid, §5.2's cell text, §5.7's reference date, and the accumulator FS-04 Open 43's
        // one per-cell occurrence lands in. `Context` stays a property of its own because it is this
        // type's published surface and a caller reads it back.
        _context = new CfMatchContext(_values, text, context, report, sheet.Name, caps);
        Rules = [.. rules.Select(static compiled => compiled.Rule)];

        // Lazy, because §8 admits 65 536 rules per sheet and a sheet whose rules need no statistic
        // — every type but §5.5, §5.6 and §5.8–§5.10 — must not pay a map of that size to be told
        // so. TryAdd rather than Add: if a sheet ever handed the same rule instance to two blocks,
        // the first entry is the one the priority order reaches first, which is the answer a scan
        // over the sorted list gave.
        _byRule = new Lazy<Dictionary<CfRule, int>>(() =>
        {
            Dictionary<CfRule, int> byRule = new(rules.Count, ReferenceEqualityComparer.Instance);

            for (int at = 0; at < rules.Count; at++)
            {
                byRule.TryAdd(rules[at].Rule, at);
            }

            return byRule;
        });

        // §7's `index = IntervalIndex(rules)`, lazy for the reason the map above is: §8 admits 65 536
        // rules, and a sheet whose cells are never asked about — a caller that only wants StatisticsFor
        // holds one — must not pay to build a structure for them. Once
        // built it is immutable, so the two per-cell paths share it and a multi-threaded caller
        // (see CfCaps) reads it without a lock.
        _index = new Lazy<CfIntervalIndex>(() => CfIntervalIndex.Build(rules));
        _merges = new Lazy<CfIntervalIndex>(() => CfIntervalIndex.Build(sheet.Merges));

        foreach (CfCompiledRule compiled in rules)
        {
            compiled.Prepared.OnFault = OnFault;
        }

        void OnFault() => Interlocked.Increment(ref _faults);
    }

    /// <summary>
    /// The sheet's rules, ascending by <see cref="CfRule.Priority"/> and stable in document order
    /// — §3 step 2's list, with the rules of any <c>@pivot="1"</c> block already skipped.
    /// </summary>
    public IReadOnlyList<CfRule> Rules { get; }

    /// <summary>The reference date and date system this evaluator was built against (§5.7).</summary>
    public CfEvaluationContext Context { get; }

    /// <summary>Builds the evaluator for one sheet.</summary>
    /// <param name="sheet">The sheet, from the FS-01 §4.1 model.</param>
    /// <param name="styles">The workbook's style table, for §3 step 6's <c>@dxfId</c> resolution.</param>
    /// <param name="report">The run accumulator; W2502, W2503, W2504 and W2513 land here.</param>
    /// <param name="context">
    /// §5.7's resolved reference date and the workbook's date system. Required rather than
    /// defaulted: the date a <c>timePeriod</c> rule is evaluated against is not in the file, and a
    /// default here would silently pick one — the deviation FS-00 §7 forbids leaving unsaid. Build
    /// it from <see cref="CfReferenceDate.Resolve"/> and <c>WorkbookModel.DateSystem</c>.
    /// </param>
    /// <param name="limits">
    /// The FS-12 §5 registry, already resolved for the run — FS-04 §8's three caps travel on it.
    /// Required rather than defaulted, for the reason <paramref name="context"/> is: §5's precedence
    /// is "CLI flag &gt; environment variable &gt; default" and the host applies it, so a parameter
    /// that quietly fell back to <see cref="ResourceLimits.Defaults"/> would let a run that had
    /// resolved <c>RENDLIO_MAX_CF_RULES</c> enforce a cap the operator did not ask for. Pass
    /// <see cref="ResourceLimits.Defaults"/> explicitly when there is nothing to resolve.
    /// </param>
    /// <param name="twinMerge">
    /// FS-04 §1's twin-merge pre-pass. <see langword="null"/> takes <see cref="CfTwinMerge"/>,
    /// which is §1's merge; the parameter stays so a test can watch or stand in for it.
    /// </param>
    /// <param name="expressions">
    /// FS-04 §5.11's external engine (FS-11 §2.7), which §5.11's conditions, §5.1's computed
    /// operands and §4's <c>formula</c> thresholds are all evaluated through.
    /// <see langword="null"/> is FS-11 §2.7 (g) case 1 — "the engine is unavailable", the first cause
    /// on §5.11's preflight list — so a caller that composes none gets a run in which every one of
    /// those three constructs is refused per rule, with the cause named, and every other rule on the
    /// sheet still runs. Optional and last, like <paramref name="twinMerge"/>, because a host that
    /// composes no engine is a supported state rather than a degraded one: FS-03 §13.1's probe host
    /// and this module's own tests are both in it.
    /// </param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition (FS-02 §16.4), or <see langword="null"/> when
    /// the run stated none. A dxf that names a <c>numFmt</c> by id alone resolves through it, so the
    /// code the report names here is the one <see cref="CfComposition.Compose"/> puts in the cell.
    /// </param>
    /// <returns>The evaluator.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sheet"/>, <paramref name="styles"/>, <paramref name="report"/>,
    /// <paramref name="context"/> or <paramref name="limits"/> is null.
    /// </exception>
    public static CfEvaluator Create(
        Sheet sheet,
        StyleTable styles,
        ReportBuilder report,
        CfEvaluationContext context,
        ResourceLimits limits,
        ICfTwinMerge? twinMerge = null,
        ICfExpressionEvaluator? expressions = null,
        RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(limits);

        var domain = new CfDomain(sheet);
        var caps = new CfCaps(limits, report, sheet.Name, domain);
        IReadOnlyList<CfCompiledRule> rules = CfRuleCollection.Collect(
            sheet,
            styles,
            report,
            context,
            twinMerge,
            domain,
            caps,
            expressions ?? CfUnavailableExpressionEvaluator.Instance,
            regional);

        // §5.2's cell text, built once per sheet: it compiles the General program the section's
        // Number row goes through, and FS-02 §5's memo then lives for this evaluation and no
        // longer.
        return new CfEvaluator(sheet, domain, caps, rules, new CfCellText(), context, report);
    }

    /// <summary>
    /// §3 step 3's candidate list: the sorted rules whose range union contains the cell.
    /// </summary>
    /// <param name="cell">The address.</param>
    /// <returns>The candidates, in priority order. Empty when no rule covers the cell.</returns>
    /// <remarks>
    /// <para>Containment and nothing else, which is all step 3 states — so a rule §4 refused for a
    /// malformed <c>cfvo</c> is still listed here, the same way an <c>expression</c> rule is, and
    /// so is one §8's caps have taken out of the run. What a rule <em>does</em> to a cell is
    /// <see cref="Evaluate(CellRef)"/>'s answer, and that is where "rule not applied" and §8's skip are
    /// applied.</para>
    /// <para>Answered through §7's own <see cref="CfIntervalIndex"/> rather than by a scan of the
    /// sheet's rules, which is what keeps a whole-column <c>@sqref</c> — the shape W2509 names — from
    /// costing a walk of the rule list at every cell of the sheet.</para>
    /// </remarks>
    public IReadOnlyList<CfRule> Candidates(CellRef cell)
    {
        return [.. _index.Value.Candidates(cell, out _).Select(at => _rules[at].Rule)];
    }

    /// <summary>
    /// §3 steps 4–6 and §6 step 2 for one cell: which rules matched, which facets they claimed,
    /// and the bar and icon it renders.
    /// </summary>
    /// <param name="cell">The address.</param>
    /// <returns>
    /// The resolved facets, or <see cref="CfResolvedFacets.None"/> when nothing matched.
    /// </returns>
    public CfResolvedFacets Evaluate(CellRef cell) => Evaluate(cell, out _);

    /// <summary>
    /// <see cref="Evaluate(CellRef)"/>, and whether any rule's range covered the cell at all.
    /// </summary>
    /// <param name="cell">The address.</param>
    /// <param name="covered">
    /// Whether §3 step 3's candidate list was non-empty — §7's <c>if cand.IsEmpty: continue</c>. It
    /// is what separates the two states the public overload folds into
    /// <see cref="CfResolvedFacets.None"/>: a cell no rule reaches, and a cell whose candidates all
    /// declined it. §7 emits for the second and continues past the first, so
    /// <see cref="CfSheetEvaluation.Walk"/> needs both and must not pay a second index query to
    /// recover one of them.
    /// </param>
    /// <returns>The resolved facets.</returns>
    internal CfResolvedFacets Evaluate(CellRef cell, out bool covered)
    {
        // §8 is asked first: once the look-ups are spent, nothing is looked for any more.
        covered = false;
        if (_caps.LookUpsSpent)
        {
            return CfResolvedFacets.None;
        }

        // §7's `cand = index.RulesContaining(cell.Ref)` followed by `if cand.IsEmpty: continue` — the
        // candidates ascending, which is §3 step 2's priority order, and each rule once however many
        // of its ranges hold the cell.
        IReadOnlyList<int> candidates = _index.Value.Candidates(cell, out long read);

        // Charged whether or not it found a rule: a file may put all its ranges where no cell is.
        bool within = _caps.MayLookUp(read);
        covered = candidates.Count > 0;
        if (!covered || !within)
        {
            return CfResolvedFacets.None;
        }

        // §3: "Merged cells: the rule is evaluated against the anchor cell's cached value" — the
        // formatting then applies to the whole region, which is FS-03's paint and not this
        // module's. A cell inside a merge holds no value of its own, so testing it directly would
        // make every merged region past its anchor read as blank.
        CellValue value = ValueAt(AnchorOf(cell));
        long reading = value is CellValue.Text stated ? CfCellText.LengthOf(stated.Value) / CfCaps.CharactersPerLookUp : 0L;
        int refused = 0;

        List<CfRule>? matched = null;
        List<CfFacetClaim>? claims = null;
        HashSet<CfFacet>? claimed = null;
        CfDataBarPlan? bar = null;
        CfIconPlan? icon = null;

        for (int candidate = 0; candidate < candidates.Count; candidate++)
        {
            int at = candidates[candidate];

            // §8: a cap passed earlier on this sheet skipped every rule from here down, so the walk
            // stops rather than continuing past it. Checked first because it is true of the rule
            // whatever the cell is — and the candidates ascend, so the first one at or past the skip
            // point ends the walk exactly as it did when every rule was visited.
            if (at >= _caps.SkipFrom)
            {
                break;
            }

            CfCompiledRule compiled = _rules[at];
            CfRule rule = compiled.Rule;

            // §4's "the whole rule is unsupported" / "rule not applied", already reported as W2501
            // or W2505 when the sheet's rules were collected. Skipped before the match rather than
            // after it, so the rule claims no facet, takes no §3 step 5 slot and truncates nothing —
            // which is what makes a well-formed rule of the same kind below it still able to win.
            //
            // §5.1 measures its Δ from the evaluated cell, not from the merge anchor `value` came
            // from: §3 substitutes the cached value there and nothing else.
            //
            // Prepared.Faulted is the same disposition learnt later: FS-11 §2.7 (g) case 2 makes a
            // rule's evaluations "a unit against a fault", so a rule the engine faulted on partway
            // through the run paints none of its cells — the ones it had already answered for
            // included — which is this same skip, taken before the match and before §8's meter.
            if (compiled.Refused || compiled.Prepared.Faulted)
            {
                if (++refused % RefusalsPerLookUp == 0 && !_caps.MayLookUp(1))
                {
                    break;
                }

                continue;
            }

            // §8's other two caps, metered here because this is the point §7's pipeline calls an
            // evaluation: the rule's ranges contain the cell, so Matches is about to run and may
            // buffer the rule's whole statistics domain. A refusal skips this rule and every rule
            // below it for the rest of the sheet, which is what ends the walk.
            //
            // Except for a pair FS-11 §2.7 (b)'s pass has already answered: (f) charges such a pair
            // "once, here, and §7's walk spends nothing again when it reads a value this pass
            // already computed". The domain cap is still metered, because it is the other cap and
            // it refuses the rule rather than the pair; only the pair's unit is not charged twice.
            if (compiled.Prepared.Answered(cell) ? !_caps.MeterDomain(at) : !_caps.MayEvaluate(at))
            {
                break;
            }

            // One evaluation is one whatever it reads. A text longer than an ordinary cell's is charged as
            // looking, and so are the cells of the rule's domain, which it reads once.
            if ((reading > 0 && !_caps.MayLookUp(reading)) || (ReadsItsDomain(rule.Type) && !_caps.MayWalk(at)))
            {
                break;
            }

            if (!CfMatcher.Matches(compiled, value, cell, _context))
            {
                continue;
            }

            matched ??= [];
            matched.Add(rule);

            switch (rule.Type)
            {
                // §3 step 5: "at most one dataBar … per cell: the first matching rule of each kind
                // in priority order wins; later rules of the same kind are ignored for C". A rule
                // whose <dataBar> child is absent altogether states no bar to paint, so it takes
                // no slot — FS-04 describes what a dataBar rule renders, never what an empty one
                // reserves, and holding the slot for it would silently suppress a well-formed rule
                // underneath.
                case CfRuleType.DataBar:
                    if (bar is null && rule.DataBar is DataBarSpec spec && CfMatcher.AsNumber(value) is double v)
                    {
                        // §5.9's barMin/barMax, resolved here because this is where the rule's §4
                        // statistics are. CfDataBar.Plan answers null only when §4 resolves a cfvo
                        // to nothing, which needs a domain holding no number — unreachable for a
                        // cell that holds one and is inside the rule's own ranges, both of which
                        // this branch has already tested. A null therefore leaves the slot open for
                        // the same reason an absent <dataBar> child does: there is no bar to paint,
                        // and holding the slot for one would silence a well-formed rule below it.
                        // One more null, for bounds a double cannot hold the distance of, is said once
                        // per rule here: it depends on the values, so collection could not know it.
                        bar = CfDataBar.Plan(rule, spec, v, compiled.Statistics.Value, compiled.Prepared);
                        if (bar is null && compiled.Prepared.MarkReported())
                        {
                            CfRuleCollection.ReportBarSpan(_context.Report, _context.SheetName, rule);
                        }
                    }

                    break;

                // §3 step 5 again, and §5.10's walk behind it. The statistics slot is forced here
                // and nowhere earlier: §5.10's thresholds are the only thing this kind needs one
                // for, and a sheet whose iconSet rules match no numeric cell must not pay a walk of
                // the sheet to be told so. A rule whose <iconSet> child is absent states no icon to
                // paint and takes no slot, for the reason the dataBar arm above gives.
                case CfRuleType.IconSet:
                    if (icon is null && rule.IconSet is IconSetSpec icons && CfMatcher.AsNumber(value) is double iv)
                    {
                        (int index, string iconId) =
                            CfIconSelection.Select(icons, compiled.Statistics.Value, iv, compiled.Prepared);
                        icon = new CfIconPlan(rule, icons, iv, index, iconId);
                    }

                    break;

                // §6: "a matched colorScale claims the fill facet at its rule's priority" — the
                // same facet a dxf's <fill> claims, so the two compete and "one colour-scale fill
                // per cell" falls out of the claim set rather than needing a slot of its own. The
                // colour is §5.8's interpolation, which is why the claim carries no dxf.
                //
                // A rule whose ramp will not build claims nothing: §5.8 states no colour for a
                // cfvo/colour count outside 2-3 (OPEN-30, already reported unsupported) and §4
                // resolves no threshold over a domain holding no number. Claiming the facet with
                // no colour would suppress a well-formed scale underneath it and leave the cell
                // with no fill to show for it.
                //
                // The claimed-set test is first because forcing the ramp forces §4's walk of the
                // rule's domain: a cell whose `fill` is already claimed — by an earlier scale (§3
                // step 5) or by an earlier dxf (§6 step 2) — is one whose colour this rule's ramp
                // would compute and then discard, and §8 admits 65 536 rules to do that once each.
                // It changes no answer, only the work: Claim drops the same claim either way.
                case CfRuleType.ColorScale:
                    if ((claimed is null || !claimed.Contains(CfFacet.Fill))
                        && CfMatcher.AsNumber(value) is double scaled
                        && compiled.Scale?.Value is CfColorScaleRamp ramp)
                    {
                        Claim(ref claims, ref claimed, CfFacet.Fill, rule, dxf: null, ramp.ColorFor(scaled));
                    }

                    break;

                // §6 step 2: "for each facet its dxf defines: if facet ∉ claimed → record the value
                // and add facet to claimed". A rule with no dxf, and one whose @dxfId addressed no
                // record (§3 step 6, already W2504), define no facet and fall through claiming
                // nothing — while still counting as matched, which is what lets them stopIfTrue.
                default:
                    if (compiled.Dxf is DxfRecord dxf)
                    {
                        foreach (CfFacet facet in CfDxfFacets.Of(dxf))
                        {
                            Claim(ref claims, ref claimed, facet, rule, dxf);
                        }
                    }

                    break;
            }

            // §3 step 4: "when a rule matches and has stopIfTrue=1, evaluation for C stops after
            // that rule". §3.4: it is ignored on colorScale/dataBar/iconSet, which ECMA-376
            // forbids it on — so a visual rule carrying the flag truncates nothing.
            if (rule.StopIfTrue && !IsVisualKind(rule.Type))
            {
                break;
            }
        }

        if (matched is null)
        {
            return CfResolvedFacets.None;
        }

        // §5.9's and §5.10's showValue, read off the bar and icon that actually won the cell.
        bool suppressText = bar?.Bar.ShowValue == false || icon?.Icons.ShowValue == false;

        return new CfResolvedFacets(matched, claims ?? (IReadOnlyList<CfFacetClaim>)[], bar, icon, suppressText);
    }

    /// <summary>
    /// FS-11 §2.7 (b)'s formatting pass: every rule's prepared expressions evaluated over the cells
    /// of its applied range this run renders, <b>ahead of</b> FS-04 §7's walk.
    /// </summary>
    /// <param name="renderedCells">
    /// The cells on printed pages, in the order §7 evaluates them — the same sequence
    /// <see cref="CfSheetEvaluation.Walk"/> is about to hand the walk, materialised because (b)'s
    /// cell list has to be whole before the first of them is matched.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="renderedCells"/> is null.</exception>
    /// <remarks>
    /// <para><b>Rules in §3 step 2's ascending priority order, each rule's batches held whole before
    /// the next rule is started</b> (FS-11 §2.7 (b)) — which is the sorted list's own order, so the
    /// loop below is the order and not a sort of it. (f) turns that into a guarantee about the cap:
    /// "because the pass takes rules in priority order, at most one rule per sheet is cut partway
    /// through and every rule the pass had not yet reached is cut whole".</para>
    /// <para><b>A rule's cell list is every cell of its applied range the run renders, unpruned.</b>
    /// The membership test is §7's own <see cref="CfIntervalIndex"/> — one query per rendered cell,
    /// the same query the walk is about to make — so the lists come out in §7's order and a rule
    /// covering no rendered cell gets an empty one. It is deliberately not pruned by
    /// <c>stopIfTrue</c>: the claimed set is a product of the very walk this pass runs ahead of, and
    /// FS-11 <b>OPEN-14</b> records "unpruned, charged as (f) states" as the documented state, with
    /// the change reserved to FS-04 §7's loop nest.</para>
    /// <para><b>Every prepared rule is evaluated, including one the cap has already cut.</b> That is
    /// how it reaches (h) rule 3's <c>skipped</c> bucket instead of falling out of the counts — the
    /// meter refuses the first unit, the engine is asked for nothing, and the rule is disposed
    /// <c>skipped</c> rather than refused. <b>A rule the collection refused is skipped here
    /// instead</b>, and it is tested for rather than assumed: a rule most of whose formulas prepared
    /// cleanly can still be refused on a later one — §5.1's <c>between</c> states two computed
    /// operands and refuses the rule whole on either — and evaluating what it did prepare would
    /// spend §8's budget on a rule the walk skips at every cell, against §8's "a rule refused at
    /// preflight never enters the walk and spends nothing at all". Its bucket is already
    /// <c>refused</c> (FS-11 §2.7 (h) rule 3), so it is not falling out of the counts either.</para>
    /// <para><b>Once per sheet.</b> A second call does nothing: §7 describes one pass per sheet, and
    /// asking again could only re-charge pairs (f) charges once.</para>
    /// </remarks>
    internal void RunFormattingPass(IEnumerable<CellRef> renderedCells)
    {
        ArgumentNullException.ThrowIfNull(renderedCells);

        if (_passed)
        {
            return;
        }

        _passed = true;

        // How many cells each rule has, before any list of them exists: a rule's list is as long as the
        // sheet it covers, and §8 admits more rules than such lists would fit in memory.
        long[] covered = new long[_rules.Count];
        var firsts = new CellRef[_rules.Count];
        bool within = true;
        foreach (CellRef cell in renderedCells)
        {
            IReadOnlyList<int> candidates = _index.Value.Candidates(cell, out long read);
            foreach (int at in candidates)
            {
                if (covered[at]++ == 0)
                {
                    firsts[at] = cell;
                }
            }

            if (!_caps.MayLookUp(read + candidates.Count))
            {
                within = false;
                break;
            }
        }

        // Rules in priority order, for as far as the budget can reach. A rule it cannot reach is passed
        // the first of its cells alone: the meter refuses that one, which is what counts it as skipped.
        var lists = new List<CellRef>?[_rules.Count];
        long room = _caps.Room;
        for (int at = 0; at < _rules.Count && within && room >= 0; at++)
        {
            if (covered[at] > 0 && NeedsPass(_rules[at]))
            {
                lists[at] = new List<CellRef>((int)Math.Min(covered[at], room + 1));
                room -= covered[at];
            }
        }

        foreach (CellRef cell in within ? renderedCells : [])
        {
            foreach (int at in _index.Value.Candidates(cell, out _))
            {
                // One more than fits, so that the breach is met and reported at the rule it happens in.
                if (lists[at] is { } cells && cells.Count < cells.Capacity)
                {
                    cells.Add(cell);
                }
            }
        }

        for (int at = 0; at < _rules.Count; at++)
        {
            if (NeedsPass(_rules[at]))
            {
                int rule = at;
                _rules[at].Prepared.Pass(
                    lists[at] ?? (covered[at] > 0 ? [firsts[at]] : (IReadOnlyList<CellRef>)[]),
                    units => Spend(rule, units),
                    CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Whether FS-11 §2.7 (b)'s pass has anything to evaluate for one rule: it prepared an
    /// expression, and the collection did not go on to refuse it.
    /// </summary>
    private static bool NeedsPass(CfCompiledRule compiled) =>
        compiled.Prepared.NeedsPass && !compiled.Refused;

    /// <summary>
    /// Whether this sheet has a rule whose prepared expressions FS-11 §2.7 (b)'s pass has to
    /// evaluate.
    /// </summary>
    /// <remarks>
    /// Asked by <see cref="CfSheetEvaluation.Walk"/> before it materialises the rendered-cell
    /// sequence, because a sheet with no computed formula — every sheet in a build with no engine,
    /// and the overwhelming majority in one with — must keep the streaming walk it has today.
    /// </remarks>
    internal bool HasPreparedExpressions
    {
        get
        {
            foreach (CfCompiledRule compiled in _rules)
            {
                if (NeedsPass(compiled))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// FS-04 §8's third cap as FS-11 §2.7 (f)'s pass spends it: one unit per (rule, cell) pair,
    /// asked before the batch is issued.
    /// </summary>
    /// <param name="at">The rule's position in <see cref="Rules"/>.</param>
    /// <param name="units">How many pairs the next batch carries.</param>
    /// <returns>Whether all of them were charged.</returns>
    /// <remarks>
    /// One ask per unit, which is what lets (f)'s "no batch is ever issued larger than the budget's
    /// remainder" hold without a second member on the meter: the first refusal is the breach, it
    /// trips W2512 at this rule, and every rule below it is skipped whole.
    /// </remarks>
    private bool Spend(int at, int units)
    {
        for (int unit = 0; unit < units; unit++)
        {
            if (!_caps.MayEvaluate(at))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// FS-04 §4's statistics for one of this sheet's rules — computed at most once per rule, and
    /// only when something asks.
    /// </summary>
    /// <param name="rule">One of <see cref="Rules"/>.</param>
    /// <returns>The rule's statistics over its own range union.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="rule"/> is not one of this sheet's.</exception>
    /// <exception cref="InvalidOperationException">
    /// FS-04 §8 has taken the rule out of the run — its own statistics domain is over the cap, or a
    /// cap passed earlier on this sheet skipped it. Reported as W2512 at the moment it was decided;
    /// this is the refusal, not the report.
    /// </exception>
    /// <remarks>
    /// <para>§7's <c>r.Stats</c>, reached by the rule rather than by an index: the statistics are a
    /// property of the rule's ranges, and the caller that needs them — a matcher for §5.5 or §5.6,
    /// or a threshold resolution for §5.8–§5.10 — already holds the rule and not its position.</para>
    /// <para><b>Identity, not equality.</b> <see cref="CfRule"/> is a record, so two rules of a
    /// sheet that state the same everything compare equal while covering the same cells through
    /// different <c>@sqref</c> — and the lookup matches on reference so that each keeps its own
    /// slot. Every rule this can be asked about came out of <see cref="Rules"/>, which hands out the
    /// instances themselves.</para>
    /// <para><b>By map, not by scan.</b> This is the public way in, and §5.5's and §5.6's matchers
    /// and FS-03's paint call site are all per-cell callers — against §8's 65 536 rules a linear
    /// scan would be that many reference compares per cell. The module's own children read
    /// <see cref="Compiled"/> and never come through here; a consumer outside them has only this,
    /// so it is the one that must not be linear.</para>
    /// </remarks>
    public CfRangeStatistics StatisticsFor(CfRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        if (!_byRule.Value.TryGetValue(rule, out int at))
        {
            throw new ArgumentException(
                "The rule is not one this evaluator's sheet declares; FS-04 §4's statistics are "
                + "computed over the sheet a rule was collected from.",
                nameof(rule));
        }

        // §8's domain cap, metered here as well as in the loop: this is the other way into §7's
        // slot, and a caller reaching it directly must not be able to buy the four-million-cell
        // walk the cap exists to refuse. The meter is per rule, so a rule already measured here
        // pays nothing on the second call.
        return _caps.MeterDomain(at)
            ? _rules[at].Statistics.Value
            : throw new InvalidOperationException(
                "FS-04 §8 skipped this rule; its statistics were not computed. The breach is "
                + "reported as W2512 and names the cap and the variable that raises it.");
    }

    /// <summary>
    /// The sheet's rules with everything decided about them before any cell — the view the module's
    /// own children read, and the only one that can see an unforced statistics slot.
    /// </summary>
    internal IReadOnlyList<CfCompiledRule> Compiled => _rules;

    /// <summary>
    /// The sheet this evaluator was built for — the grid every address it answers about is on.
    /// </summary>
    /// <remarks>
    /// Published so a consumer holding both can check they hold the same one: <see cref="CfSheetFacets"/>
    /// is handed a sheet by each layer and would otherwise answer from another sheet's rules.
    /// </remarks>
    internal Sheet Sheet => _sheet;

    /// <summary>
    /// FS-04 §4's domain for this sheet — one used range for all its rules, and the size of any
    /// rule's domain without walking a cell of it (§8's cap, metered before the walk).
    /// </summary>
    internal CfDomain Domain => _domain;

    /// <summary>
    /// FS-04 §8's caps for this sheet: how far down <see cref="Rules"/> evaluation still reaches,
    /// and what the sheet has cost so far.
    /// </summary>
    internal CfCaps Caps => _caps;

    /// <summary>
    /// How many of the sheet's rules the engine has faulted on so far (FS-11 §2.7 (g) case 2).
    /// </summary>
    /// <remarks>
    /// A fault takes back what the rule had painted before it, so an answer kept from an earlier cell
    /// is good only while this number stands (<see cref="CfSheetFacets"/>).
    /// </remarks>
    internal int Faults => Volatile.Read(ref _faults);

    /// <summary>Whether a rule of this type asks about the other cells of its range (§4, §5.4).</summary>
    private static bool ReadsItsDomain(CfRuleType type) =>
        type is CfRuleType.Top10 or CfRuleType.AboveAverage or CfRuleType.DuplicateValues or CfRuleType.UniqueValues
        || IsVisualKind(type);

    /// <summary>Whether §3.4 ignores <c>stopIfTrue</c> on this rule type.</summary>
    private static bool IsVisualKind(CfRuleType type) =>
        type is CfRuleType.ColorScale or CfRuleType.DataBar or CfRuleType.IconSet;

    private static void Claim(
        ref List<CfFacetClaim>? claims,
        ref HashSet<CfFacet>? claimed,
        CfFacet facet,
        CfRule rule,
        DxfRecord? dxf,
        Rgba? scaleFill = null)
    {
        claimed ??= [];
        if (!claimed.Add(facet))
        {
            return;
        }

        claims ??= [];
        claims.Add(new CfFacetClaim(facet, rule, dxf, scaleFill));
    }

    /// <summary>
    /// The address whose cached value a rule is evaluated against: the top-left of the merged
    /// range containing <paramref name="cell"/>, or the cell itself (§3).
    /// </summary>
    /// <remarks>
    /// Through the same index the rules are found by: a merge may span a whole column, so a cell → anchor
    /// map could cost a million entries for one range, and a sheet of many merges asked cell by cell
    /// would cost their product. FS-01 §4.7 has already made the ranges non-overlapping, so at most one
    /// answers.
    /// </remarks>
    private CellRef AnchorOf(CellRef cell)
    {
        if (_sheet.Merges.Count == 0)
        {
            return cell;
        }

        IReadOnlyList<int> merges = _merges.Value.Candidates(cell, out long read);
        _caps.MayLookUp(read);
        return merges.Count == 0 ? cell : _sheet.Merges[merges[0]].From;
    }

    /// <summary>
    /// The cell's cached value, or <see cref="CellValue.Blank"/> where the sheet holds no such
    /// cell — which FS-01 §4.1 makes the same thing as an empty one.
    /// </summary>
    /// <remarks>
    /// The lookup itself is <see cref="CfSheetValues"/>, because §5.1's operand references read the
    /// same grid at a different address; it carries its own binary search over FS-01 §4.1's sparse
    /// lists and states there why no index is built for it.
    /// </remarks>
    private CellValue ValueAt(CellRef cell) => _values.At(cell);
}
