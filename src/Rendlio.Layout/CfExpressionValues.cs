using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// Which construct of FS-04 a prepared expression came from — the one thing a refusal has to know
/// about it that the formula text does not say.
/// </summary>
/// <remarks>
/// <para><b>Two members and not three, and the third construct is covered somewhere else rather than
/// uncovered.</b> §4's <c>formula</c> cfvo faults too — through
/// <see cref="CfExpressionValues.Once"/>, which reports it where it is asked, in
/// <c>CfRuleCollection.ResolveFormulaCfvo</c>. It is not a member here because the two arms this
/// enum feeds spell <c>F-CF-expression</c> and <c>F-CF-cellis-expr</c> as constants, and a cfvo's
/// occurrence is filed against its <em>rule's own kind</em> — a colour scale, a data bar or an icon
/// set — which is the id <c>CfRuleCollection.ReportRefused</c> already resolves and the one §4
/// declines to give a cfvo feature of its own. A cfvo arm here would have to answer a question this
/// type does not carry the rule to answer. The two below are the constructs whose fault arrives
/// <em>after</em> collection — the moment FS-04 §5.11 names — and those are exactly the ones
/// <see cref="CfExpressionValues.At"/> and <see cref="CfExpressionValues.Pass"/> see.</para>
/// <para><b>An enum and not the feature id itself</b>, because RENDLIO003 (FS-00 §9) takes only a
/// <c>Features.*</c> constant or a parameter already carrying <see cref="FeatureIdAttribute"/> at
/// the call site — "a renamed registry entry must break its use sites at the next build, and only a
/// constant reference does that". A field holding an id would satisfy neither, so the constants stay
/// written out and this travels instead. Same argument, and the same shape, as
/// <see cref="CfFeatures"/>.</para>
/// </remarks>
internal enum CfExpressionConstruct
{
    /// <summary>FS-04 §5.11's condition — an <c>expression</c> rule's own <c>formula[1]</c>.</summary>
    Condition,

    /// <summary>FS-04 §5.1's computed operand of a <c>cellIs</c> rule.</summary>
    CellIsOperand,
}

/// <summary>
/// One prepared expression's values over the cells of its rule — FS-11 §2.7 (b)'s pass, which runs
/// <em>ahead</em> of FS-04 §7's walk and answers it from what it computed.
/// </summary>
/// <remarks>
/// <para><b>One ask per rule, not one per cell.</b> FS-11 §2.7 (b): the evaluation "happens ahead of
/// that walk rather than inside it, rules taken in FS-04 §3 step 2's ascending priority order and
/// each rule's batches held whole before the next rule is started", and a rule's cell list is "every
/// cell of its applied range the run renders", deliberately <b>not</b> pruned by <c>stopIfTrue</c>.
/// (f) prices that: "what the meter counts here is the pairs (b) asks the engine for, charged as
/// each batch is issued — (b)'s unpruned list, and not the smaller set §7's walk reaches", and
/// FS-11 <b>OPEN-14</b> records "unpruned, charged as (f) states" as the documented state and as
/// "what phases 2–3 build". Pruning it would be an edit to FS-04 §7's loop nest, which OPEN-14's
/// discovery task reserves to FS-04.</para>
/// <para><b>Three things follow from the pass shape, and each is one of (b)'s reasons.</b> The
/// adapter crosses the ABI once per batch rather than once per cell, which is what ADR-019's
/// batching entry point and <c>FormattingEvaluation.BatchSize</c> exist for. The rule's disposition
/// is decided once, over its whole cell list, which is what makes (h) rule 3's four buckets a
/// partition. And a rule the walk never reaches is still evaluated — with an empty cell list where
/// it covers none — so it lands in a bucket instead of falling out of the counts.</para>
/// <para><b>A cell the pass did not answer for is asked about singly.</b> The pass is over the cells of
/// the sheet's pages; the border pass also asks about the ones just outside a printed area, whose edges
/// the area shares, and a caller of <see cref="CfEvaluator.Evaluate(CellRef)"/> may ask about any.
/// Those asks go through <see cref="ICfExpressionEvaluator.EvaluateAt"/> rather than
/// through the pass's member, are charged by their own caller through <see cref="CfCaps.MayEvaluate"/>
/// at the cell, they do not move the rule's disposition — which is that member's contract, not a hope
/// about how an implementation reads a one-cell list — and they are memoised so one pair is never asked
/// twice. <b>A fault is the one exception</b>, and it is the
/// exception in every document that states this rule: (g) case 2 makes an engine fault a fact about
/// the rule, so such an ask does post <c>refused</c> and does end the rule here — see
/// <see cref="CfPreparedRule.Fault"/>.</para>
/// </remarks>
internal sealed class CfExpressionValues
{
    private readonly ICfExpressionEvaluator _evaluator;
    private readonly CfPreparedExpression _prepared;
    private readonly CfPreparedRule _rule;
    private readonly ReportBuilder _report;
    private readonly ReportLocation _location;
    private readonly CfExpressionConstruct _construct;

    // Null until something asks: the great majority of prepared expressions belong to a rule the
    // pass reaches with an empty cell list, and an empty dictionary per rule would cost §8's 65 536
    // rules an allocation each to hold nothing.
    private Dictionary<CellRef, CellValue?>? _values;

    /// <summary>Binds one prepared expression to the evaluator that prepared it.</summary>
    /// <param name="evaluator">The evaluator.</param>
    /// <param name="prepared">Its <see cref="ICfExpressionEvaluator.Prepare"/> result.</param>
    /// <param name="rule">
    /// The rule it belongs to — carried because FS-11 §2.7 (g) case 2 refuses the <em>rule</em> on an
    /// engine fault, so a fault this expression learns about has to reach the rule's other formulas.
    /// </param>
    /// <param name="report">The run accumulator, for the refusal a fault posts — see <see cref="At"/>.</param>
    /// <param name="location">The rule's own location, which every entry about it carries.</param>
    /// <param name="construct">
    /// Which of §5.11's and §5.1's two constructs this expression is, which is what decides the
    /// registry id a fault's occurrence is filed under. Carried rather than derived from the rule's
    /// <c>@type</c> because the two are not the same question: §5.1's computed operands are
    /// registered against an id of their own, so a dispatch on the type would file a faulted
    /// <c>cellIs</c> rule against the feature its <em>shape</em> earns rather than the one its
    /// refused formula did.
    /// </param>
    internal CfExpressionValues(
        ICfExpressionEvaluator evaluator,
        CfPreparedExpression prepared,
        CfPreparedRule rule,
        ReportBuilder report,
        ReportLocation location,
        CfExpressionConstruct construct)
    {
        _evaluator = evaluator;
        _prepared = prepared;
        _rule = rule;
        _report = report;
        _location = location;
        _construct = construct;
    }

    /// <summary>The expression this answers for — FS-04 §5.11's origin and the file's text.</summary>
    internal CfPreparedExpression Prepared => _prepared;

    /// <summary>
    /// A budget hook that grants, for a request FS-04 §8 charges somewhere else.
    /// </summary>
    /// <param name="units">How many units the evaluator wants.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    /// <remarks>
    /// Two callers, and §8 exempts both. §4's <c>formula</c> cfvo resolution — "preparing a rule's
    /// formula, preflighting it and resolving its <c>formula</c> cfvos are per-rule work done before
    /// the walk" — costs the cap nothing at all. And the second and later computed operands of one
    /// rule (§5.1's <c>between</c> states two) ask the engine twice about one (rule, cell) pair,
    /// which §8 charges once; <see cref="CfPreparedRule.Pass"/> charges that pair on the first
    /// operand and grants the rest over the cells it answered for.
    /// </remarks>
    internal static bool Grant(int units) => units >= 0;

    /// <summary>
    /// FS-11 §2.7 (b)'s pass for this expression: one ask, over the rule's whole cell list.
    /// </summary>
    /// <param name="cells">The rule's cell list, in FS-04 §7's order.</param>
    /// <param name="spend">FS-04 §8's meter — charged as each batch is issued.</param>
    /// <param name="cancellationToken">The run's token (FS-12 §9).</param>
    /// <returns>
    /// How many of <paramref name="cells"/> were answered — <c>cells.Count</c> for a rule the engine
    /// answered whole, fewer where §8's budget cut it, and zero where the engine faulted or the
    /// budget was already spent.
    /// </returns>
    /// <remarks>
    /// <b>A fault here ends the rule here, and is reported here.</b> The seam tells a fault from a
    /// budget that ran out — both leave the return short, and FS-04 owes them different records —
    /// so the pass takes §5.11's refusal at the moment it learns of one rather than leaving it to
    /// the re-ask <see cref="At"/> makes at the walk's first cell. Same latch, same entry, one fewer
    /// ask; and it reaches the one rule the re-ask cannot, whose every cell a higher-priority
    /// <c>stopIfTrue</c> claims before the walk asks this rule about any of them.
    /// </remarks>
    internal int Pass(IReadOnlyList<CellRef> cells, Func<int, bool> spend, CancellationToken cancellationToken)
    {
        IReadOnlyList<CellValue> answered = _evaluator.Evaluate(
            _prepared,
            cells,
            spend,
            cancellationToken,
            out CfExpressionRefusal? ruleRefusal);

        if (ruleRefusal is not null && _rule.Fault())
        {
            ReportFault(ruleRefusal);
        }

        if (answered.Count > 0)
        {
            _values ??= new Dictionary<CellRef, CellValue?>(answered.Count);
            for (int at = 0; at < answered.Count && at < cells.Count; at++)
            {
                // Positional against the cell list (FS-11 §4 rule 2), and the list is the pass's, so
                // the pairing is by index and never by a second lookup.
                _values[cells[at]] = answered[at];
            }
        }

        return Math.Min(answered.Count, cells.Count);
    }

    /// <summary>Whether the pass — or an earlier single ask — already answered for this cell.</summary>
    /// <param name="cell">The address.</param>
    /// <returns>Whether a value is held for it.</returns>
    /// <remarks>
    /// FS-11 §2.7 (f): "a pair is charged <b>once</b>, here, and §7's walk spends nothing again when
    /// it reads a value this pass already computed". This is the test that makes the second half of
    /// that true — see <see cref="CfPreparedRule.Answered"/>, which asks it for all of a rule's
    /// expressions at once because §8's unit is the (rule, cell) pair and not the formula.
    /// </remarks>
    internal bool Answered(CellRef cell) => _values is not null && _values.ContainsKey(cell);

    /// <summary>
    /// The expression's value at one cell, re-anchored from its origin by §5.1's Δ rule inside the
    /// evaluator.
    /// </summary>
    /// <param name="cell">The evaluated cell C.</param>
    /// <returns>
    /// The value, or <see langword="null"/> when no value is held and none can be obtained — a
    /// budget that ran out, or an engine that could not answer. FS-04 §5.11 makes a cell with no
    /// value one the rule does not match, which is the same disposition it gives an Error result.
    /// </returns>
    /// <remarks>
    /// <para>Served from the pass wherever the pass reached the cell. Where it did not — a caller
    /// walking cells outside the list the pass was given — one cell is asked for through <see cref="ICfExpressionEvaluator.EvaluateAt"/> and memoised. That member and not
    /// <see cref="ICfExpressionEvaluator.Evaluate"/>: a one-cell list handed to the pass's member
    /// tells an implementation deciding FS-11 §2.7 (h) rule 3's buckets from the list it was given
    /// that the rule was answered at every cell it covers.</para>
    /// <para><b>An engine fault ends the rule here, and this is the member that learns of one.</b>
    /// (g) case 2 makes a rule's evaluations a unit against a fault — it "refuses the whole rule and
    /// paints none of its cells, the first batch's answers included" — and the pass gets that for
    /// free, because a fault returns no values and <see cref="CfPreparedRule.Pass"/> truncates the
    /// rule's covered list to nothing. A memoising per-cell caller does not: the cells before the
    /// fault are already held and already painting. So a refusal reported here sets
    /// <see cref="CfPreparedRule.Faulted"/>, which <c>CfEvaluator</c>'s walk reads beside
    /// <see cref="CfCompiledRule.Refused"/> and skips the rule on — no match at any cell, the
    /// answered ones included, no facet claimed and nothing more charged to §8.</para>
    /// <para><b>And the report is written here, at the fault.</b> FS-04 §5.11's refusal — one
    /// <c>unsupported</c> occurrence against this construct's registry id and one W2502 carrying the
    /// fault's own cause — reached at the one moment it can be, which is what FS-00 §3 R2 asks for
    /// and what the rest of this module does at collection. There is no later moment: the walk reads
    /// <see cref="CfPreparedRule.Faulted"/> only at the <em>next</em> cell this rule is a candidate
    /// for, so a rule that faults at the last of them would be skipped with nothing on the record
    /// but FS-11 §2.7 (h)'s <c>refused</c> counter, and every surface a consumer reads first — the
    /// feature rows, the warning list, the exit code — would say the rule rendered. Once per rule,
    /// because the latch is <see cref="CfPreparedRule.Fault"/>'s and (g) case 2's unit is the
    /// rule.</para>
    /// <para><b>A fault <em>inside the pass</em> no longer arrives here</b>, because the seam now
    /// distinguishes it: <see cref="ICfExpressionEvaluator.Evaluate"/> hands the refusal back beside
    /// the short list and <see cref="Pass"/> latches and reports on it there. This member still
    /// carries the same two lines, for the caller the pass never ran for, and that is the
    /// caller the unit rule has to be carried out for rather than fall out of a truncated list.</para>
    /// </remarks>
    internal CellValue? At(CellRef cell)
    {
        if (_values is not null && _values.TryGetValue(cell, out CellValue? held))
        {
            return held;
        }

        CellValue? value = _evaluator.EvaluateAt(_prepared, cell, out CfExpressionRefusal? ruleRefusal);

        if (ruleRefusal is not null)
        {
            // No memo entry for this cell, and none removed for the earlier ones: what ends the
            // rule is the flag, which CfEvaluator's walk reads beside CfCompiledRule.Refused before
            // it reaches this member again. Clearing the dictionary instead would leave the same
            // values reachable through a second ask.
            //
            // And the report is written here, at the fault, because this is the moment the rule's
            // disposition is decided (FS-00 §3 R2) and there is no later one: the walk observes
            // CfPreparedRule.Faulted only at the NEXT cell this rule is a candidate for, so a rule
            // that faults at the last of them would be skipped silently. Once per rule — the latch
            // is CfPreparedRule.Fault's, so the cadence is a property of the rule and not of the
            // walk's skip, which is what (g) case 2's unit and §5.11's cadence both ask for.
            if (_rule.Fault())
            {
                ReportFault(ruleRefusal);
            }

            return null;
        }

        _values ??= [];
        _values[cell] = value;
        return value;
    }

    /// <summary>
    /// FS-04 §5.11's refusal for a rule FS-11 §2.7 (g) case 2's fault ended, handed to
    /// <see cref="CfRuleCollection.ReportExpressionFault"/>, which posts it.
    /// </summary>
    /// <param name="refusal">The fault, as the evaluator's adapter constructed it.</param>
    /// <remarks>
    /// <para><b>Called once per rule</b>, behind <see cref="CfPreparedRule.Fault"/>'s latch — §5.11
    /// puts W2502 "once per rule" and a rule covering ten thousand cells owes the report one entry.
    /// <b>Today's callers could not reach it twice anyway</b>, and the latch is still where the
    /// cadence belongs: <c>CfEvaluator</c> skips a faulted rule at the next cell it is a candidate
    /// for, and <see cref="CfCellIs"/> stops at the first operand of a rule it cannot resolve, so
    /// one cell reaches the engine for one of a <c>between</c> rule's two operands and no more.
    /// That makes the once-per-rule cadence a property of <em>those two guards</em> unless it is
    /// latched here — and §5.1 states it as a property of the rule ("A rule stating two unevaluable
    /// operands is one refusal with one cause to quote, not two"), which is what this holds even if
    /// a later caller asks in a different order.</para>
    /// <para><b>What it posts is written next to the preflight's refusals and not here</b>, in
    /// <see cref="CfRuleCollection"/>: that file and <c>CfTwinMerge</c> are the whole of this front's
    /// <c>unsupported</c> sites, which is a claim `docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md` §2.6
    /// rests an argument on and `Rfc0003PointerTests` counts off the tree. A refusal posted from
    /// this file would be the third file and would falsify it. The seam is the right size anyway —
    /// what this member knows and the collector does not is the fault and the construct, and it
    /// hands over exactly those two.</para>
    /// </remarks>
    private void ReportFault(CfExpressionRefusal refusal) =>
        CfRuleCollection.ReportExpressionFault(_report, _location, _construct, refusal);

    /// <summary>
    /// One expression evaluated <b>once</b>, at one address, outside any pass — FS-04 §4's
    /// <c>formula</c> cfvo, resolved at §5.11's origin.
    /// </summary>
    /// <param name="evaluator">The evaluator that prepared it.</param>
    /// <param name="prepared">The prepared expression.</param>
    /// <param name="origin">The address to resolve it at.</param>
    /// <param name="ruleRefusal">
    /// FS-11 §2.7 (g) case 2's engine fault, or <see langword="null"/> — handed straight out of the
    /// seam for the caller to report, because the caller is the one that knows which rule and which
    /// cfvo asked.
    /// </param>
    /// <returns>The value, or <see langword="null"/> when the evaluator answered for no cell.</returns>
    /// <remarks>
    /// <para><b>A fault and a silent non-answer are two outcomes and the caller owes them two
    /// records.</b> Both return <see langword="null"/>, and FS-04 §4 reads a non-Number as W2505
    /// ("formula result is not a number") — a sentence about the <em>file</em>, which is false of an
    /// engine that answered nothing at all. That is why the refusal travels out rather than being
    /// folded into the null: the one caller has no second cell to re-ask through, since §4 resolves
    /// a threshold once and never again.</para>
    /// <para>Static, and it keeps nothing: §4 resolves a threshold once per rule and every later
    /// reader — §5.8's ramp, §5.9's geometry, §5.10's <c>idx</c> walk — reads the number
    /// <see cref="CfPreparedRule.SetThreshold"/> holds, so there is no per-cell map for this to
    /// fill. §8 charges it nothing, which is what <see cref="Grant"/> says.</para>
    /// <para><b>Through the pass's member and not <see cref="At"/>'s, because here the one cell
    /// <em>is</em> the coverage.</b> §4 evaluates a <c>formula</c> cfvo once, at the rule's anchor,
    /// and never at a second address — so a rule whose only formulas are cfvos was answered at every
    /// cell it covers when this returns, which is exactly what FS-11 §2.7 (h) rule 3's
    /// <c>evaluated</c> says. The single-cell asks that must NOT be read that way are
    /// <see cref="At"/>'s, where the rule covers a range and one cell of it is being asked about.</para>
    /// </remarks>
    internal static CellValue? Once(
        ICfExpressionEvaluator evaluator,
        CfPreparedExpression prepared,
        CellRef origin,
        out CfExpressionRefusal? ruleRefusal)
    {
        IReadOnlyList<CellValue> answered = evaluator.Evaluate(
            prepared,
            [origin],
            Grant,
            CancellationToken.None,
            out ruleRefusal);

        return answered.Count > 0 ? answered[0] : null;
    }
}

/// <summary>
/// What FS-04 §7's <c>CollectRules</c> prepared for one rule: its condition, its computed operands
/// and its resolved <c>formula</c> thresholds.
/// </summary>
/// <remarks>
/// <para><b>Mutable, and filled between <see cref="CfRuleCollection.Collect"/>'s two passes.</b> The
/// compile pass builds §7's lazy statistics and colour-ramp slots, which close over the rule; the
/// reporting pass is where the engine is asked, because that is the pass FS-04 §8's rule-count cap
/// bounds and a rule past the cap must not cost a preflight. So the ramp's closure captures this
/// object and reads it when it is forced, which is after both passes and before any cell — the same
/// order §4's statistics already resolve in.</para>
/// <para><b>One object per rule, never shared.</b> A rule that prepares nothing carries an empty one
/// rather than a null, so no call site has to ask whether the slot exists before asking what is in
/// it — the arrangement <see cref="CfCompiledRule.Statistics"/> already uses.</para>
/// <para><b>It is also where FS-11 §2.7 (b)'s pass is run for the rule</b>, because the rule is that
/// pass's unit: <see cref="Pass"/> takes the rule's whole cell list once and hands it to each
/// expression the rule prepared.</para>
/// </remarks>
internal sealed class CfPreparedRule
{
    private CfExpressionValues?[] _operands = [];
    private double?[] _thresholds = [];
    private CfExpressionAsk? _ask;
    private bool _reported;
    private CellRef? _anchor;
    private bool _needsPass;
    private bool _passed;
    private bool _faulted;

    /// <summary>
    /// FS-04 §5.11's condition — the rule's <c>formula[1]</c>, prepared — or <see langword="null"/>
    /// when the rule states none or the evaluator refused it.
    /// </summary>
    internal CfExpressionValues? Condition { get; private set; }

    /// <summary>
    /// This rule's one ask of the engine — FS-11 §2.7 (h) rule 3's unit — opened at the first
    /// formula of the rule that needs one and shared by every later formula of it.
    /// </summary>
    /// <param name="evaluator">FS-11 §2.7's engine.</param>
    /// <param name="sheetIndex">The sheet the rule is on.</param>
    /// <param name="origin">FS-04 §5.11's origin for the rule.</param>
    /// <returns>The handle.</returns>
    /// <remarks>
    /// <b>Opened here and not in <see cref="CfRuleCollection.Compile"/></b>, because (h) rule 1 makes
    /// the report's <c>expressionEvaluator</c> object absent "only when no rule needed it": a handle
    /// opened for every rule of the sheet would publish that object for a workbook whose rules state
    /// no formula at all, and a report that says the engine was asked when it was not is the one
    /// thing that absence is supposed to mean.
    /// </remarks>
    internal CfExpressionAsk AskOf(ICfExpressionEvaluator evaluator, int sheetIndex, CellRef origin) =>
        _ask ??= evaluator.Rule(sheetIndex, origin);

    /// <summary>
    /// Whether the rule prepared an expression FS-11 §2.7 (b)'s pass has to evaluate per cell.
    /// </summary>
    /// <remarks>
    /// A cached flag rather than a scan of <see cref="_operands"/>, because the pass asks it once per
    /// candidate per rendered cell and §8 admits 65 536 rules. It is false for every rule that
    /// prepared nothing, which is the overwhelming majority and the case that must cost nothing —
    /// a rule with no computed formula spends FS-04 §8's budget exactly as it did before this seam.
    /// </remarks>
    internal bool NeedsPass => _needsPass;

    /// <summary>
    /// Whether FS-11 §2.7 (g) case 2's engine fault has refused this rule after collection.
    /// </summary>
    /// <remarks>
    /// <b>Read where <see cref="CfCompiledRule.Refused"/> is</b>, because the two are the same
    /// disposition learnt at two moments: that flag is the preflight refusal §5.11 reports at
    /// collection, this one is a fault the engine raised once the run had already started asking.
    /// FS-11 §2.7 (g) case 2 gives them the same consequence — the rule paints none of its cells —
    /// so the walk skips this rule exactly as it skips a refused one: no match, no facet claim, no
    /// §3 step 5 slot, and §8 charged nothing more for it.
    /// </remarks>
    internal bool Faulted => _faulted;

    /// <summary>Called once, when the rule faults, by whoever keeps answers the fault takes back.</summary>
    internal Action? OnFault { get; set; }

    /// <summary>
    /// Ends this rule on an engine fault: FS-11 §2.7 (g) case 2's "refuses the whole rule and paints
    /// none of its cells — the first batch's answers included".
    /// </summary>
    /// <returns>
    /// <see langword="true"/> for the fault that ended the rule, <see langword="false"/> for every
    /// one after — so the caller that saw it writes FS-04 §5.11's refusal once, whichever of the
    /// rule's formulas the engine faulted on. The same latch shape as <see cref="MarkReported"/>, and
    /// for the same reason: a fact about the rule discovered at a cell owes the report one entry.
    /// </returns>
    /// <remarks>
    /// <para><b>On the rule and not on the formula that faulted.</b> §5.1's <c>between</c> states
    /// two computed operands and §4's colour scale up to three thresholds; the refusal is the
    /// <em>rule</em>'s ((h) rule 3's unit), so a second operand that had already been answered at
    /// four hundred cells stops answering from them too. The rule's <c>refused</c> disposition is
    /// posted on the other side of the seam, by the evaluator that saw the fault; FS-04's own
    /// refusal — the <c>unsupported</c> occurrence and W2502 — is posted on this side, by
    /// <see cref="CfExpressionValues.At"/>, and this return is what keeps it to one entry.</para>
    /// <para><b>It stops at the walk, and <see cref="CfExpressionValues.At"/> carries no guard of
    /// its own.</b> <c>CfEvaluator</c> reads <see cref="Faulted"/> beside
    /// <see cref="CfCompiledRule.Refused"/> at the top of its per-rule loop, so the matcher never
    /// reaches an operand of this rule at a later cell and the values memoised behind it go
    /// unreachable rather than being cleared. Within the faulting cell itself there is no second ask
    /// either: <c>CfCellIs</c> resolves every operand before it compares any, and the first one that
    /// cannot resolve returns "no match" for the cell. A guard inside <c>At</c> would therefore be a
    /// second reading of this flag on a path that no longer runs.</para>
    /// </remarks>
    internal bool Fault()
    {
        if (_faulted)
        {
            return false;
        }

        _faulted = true;
        OnFault?.Invoke();
        return true;
    }

    /// <summary>Records §5.11's prepared condition.</summary>
    /// <param name="values">The expression's per-cell values.</param>
    internal void SetCondition(CfExpressionValues values)
    {
        Condition = values;
        _needsPass = true;
    }

    /// <summary>
    /// The cell a relative reference of the rule was written for (FS-04 §5.1): the top-left cell of
    /// the rectangle around its ranges. Asked for every cell the rule covers, and worked out once.
    /// </summary>
    /// <param name="rule">The rule this belongs to, which states at least one range.</param>
    /// <returns>The anchor.</returns>
    internal CellRef AnchorOf(CfRule rule) => _anchor ??= CfRanges.BoundingBox(rule.Ranges)!.Value.From;

    /// <summary>
    /// Claims the rule's one occurrence for what only a cell's value can say of it: §5.9's bar whose
    /// bounds are further apart than a double holds.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> for the first cell that shows it, <see langword="false"/> after — a rule
    /// without a bar at ten thousand cells owes the report one entry.
    /// </returns>
    /// <remarks>
    /// Not interlocked, and it does not need to be: a race can only record the occurrence twice,
    /// which <see cref="ReportBuilder"/> aggregates into the same entry with one more location — and
    /// FS-04 §7 describes one single-threaded walk per sheet, which is the only caller that reaches
    /// it (<see cref="CfCaps"/> states what a multi-threaded caller does and does not get).
    /// </remarks>
    internal bool MarkReported()
    {
        if (_reported)
        {
            return false;
        }

        _reported = true;
        return true;
    }

    /// <summary>
    /// FS-11 §2.7 (b)'s pass for this rule: every expression it prepared, evaluated over the cells
    /// of its applied range the run renders.
    /// </summary>
    /// <param name="cells">
    /// The rule's cell list, in FS-04 §7's order and unpruned by <c>stopIfTrue</c> (OPEN-14).
    /// </param>
    /// <param name="spend">FS-04 §8's meter for this rule — charged as each batch is issued.</param>
    /// <param name="cancellationToken">The run's token (FS-12 §9).</param>
    /// <remarks>
    /// <para><b>The first expression is charged and the rest are granted.</b> §8's unit is the
    /// (rule, cell) pair, so a <c>between</c> rule stating two computed operands — two engine
    /// evaluations of one pair — spends one unit for it. The later operands are asked over the cells
    /// the first one was answered for, so a budget that cut the rule mid-list cuts every operand at
    /// the same cell and the operands cannot disagree about which cells the rule has values for.</para>
    /// <para><b>Run once per rule.</b> A second call returns without asking: FS-04 §7 describes one
    /// pass per sheet, and asking again could only re-charge pairs (f) charges once.</para>
    /// </remarks>
    internal void Pass(IReadOnlyList<CellRef> cells, Func<int, bool> spend, CancellationToken cancellationToken)
    {
        if (_passed || !_needsPass)
        {
            return;
        }

        _passed = true;

        IReadOnlyList<CellRef> covered = cells;
        bool charged = false;

        if (Condition is { } condition)
        {
            covered = Truncate(cells, condition.Pass(cells, spend, cancellationToken));
            charged = true;
        }

        foreach (CfExpressionValues? operand in _operands)
        {
            if (operand is null)
            {
                continue;
            }

            if (charged)
            {
                operand.Pass(covered, CfExpressionValues.Grant, cancellationToken);
                continue;
            }

            covered = Truncate(cells, operand.Pass(cells, spend, cancellationToken));
            charged = true;
        }
    }

    /// <summary>Whether every expression this rule prepared already holds a value for the cell.</summary>
    /// <param name="cell">The address.</param>
    /// <returns>
    /// Whether FS-04 §8 has already charged this (rule, cell) pair — FS-11 §2.7 (f)'s "§7's walk
    /// spends nothing again when it reads a value this pass already computed".
    /// </returns>
    /// <remarks>
    /// <b>All of them, because §8's unit is the pair and not the formula.</b> A rule half of whose
    /// operands the pass answered for still has to ask the engine at this cell, so the pair is not
    /// yet paid for; charging it then is what keeps the cap's count equal to the pairs the engine was
    /// asked about. A rule that prepared nothing answers <see langword="false"/> through
    /// <see cref="NeedsPass"/> and is metered exactly as it was before this seam.
    /// </remarks>
    internal bool Answered(CellRef cell)
    {
        if (!_needsPass)
        {
            return false;
        }

        if (Condition is { } condition && !condition.Answered(cell))
        {
            return false;
        }

        foreach (CfExpressionValues? operand in _operands)
        {
            if (operand is not null && !operand.Answered(cell))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// FS-04 §5.1's computed operand at one position, or <see langword="null"/> when that operand is
    /// a literal or a cell reference — the two the section resolves itself.
    /// </summary>
    /// <param name="position">The operand's 0-based place among the rule's.</param>
    /// <returns>The operand's per-cell values, or <see langword="null"/>.</returns>
    internal CfExpressionValues? OperandAt(int position) =>
        position >= 0 && position < _operands.Length ? _operands[position] : null;

    /// <summary>Records one computed operand's prepared expression.</summary>
    /// <param name="position">Its 0-based place among the rule's operands.</param>
    /// <param name="count">How many operands the rule states.</param>
    /// <param name="values">The expression's per-cell values.</param>
    internal void SetOperand(int position, int count, CfExpressionValues values)
    {
        if (_operands.Length < count)
        {
            Array.Resize(ref _operands, count);
        }

        _operands[position] = values;
        _needsPass = true;
    }

    /// <summary>
    /// FS-04 §4's resolved value for a <c>formula</c> cfvo, or <see langword="null"/> when the value
    /// object at that position is not one, or the engine did not resolve it.
    /// </summary>
    /// <param name="position">The cfvo's 0-based place among the rule's.</param>
    /// <returns>The threshold, or <see langword="null"/>.</returns>
    internal double? ThresholdAt(int position) =>
        position >= 0 && position < _thresholds.Length ? _thresholds[position] : null;

    /// <summary>Records one <c>formula</c> cfvo's resolved value.</summary>
    /// <param name="position">Its 0-based place among the rule's cfvos.</param>
    /// <param name="count">How many value objects the rule states.</param>
    /// <param name="value">What the engine resolved it to.</param>
    internal void SetThreshold(int position, int count, double value)
    {
        if (_thresholds.Length < count)
        {
            Array.Resize(ref _thresholds, count);
        }

        _thresholds[position] = value;
    }

    /// <summary>The first <paramref name="answered"/> cells of the list, without copying the whole.</summary>
    private static IReadOnlyList<CellRef> Truncate(IReadOnlyList<CellRef> cells, int answered) =>
        answered >= cells.Count ? cells : [.. cells.Take(answered)];
}
