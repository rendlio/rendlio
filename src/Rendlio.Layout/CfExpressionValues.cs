using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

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
/// <para><b>A cell the pass did not answer for is asked about singly, and that is the second
/// caller (f) admits.</b> FS-03 §4.2(d)'s used-range trimming asks whether CF paints a cell
/// <em>before</em> the run knows which cells are rendered — it is what decides that — so it cannot
/// be served from a pass over the rendered set, and (f) names it in so many words as the shape this
/// section's second cap caller takes. Those asks are charged by their own caller through
/// <see cref="CfCaps.MayEvaluate"/> at the cell, they do not move the rule's disposition, and they
/// are memoised so one pair is never asked twice.</para>
/// </remarks>
internal sealed class CfExpressionValues
{
    private readonly ICfExpressionEvaluator _evaluator;
    private readonly CfPreparedExpression _prepared;

    // Null until something asks: the great majority of prepared expressions belong to a rule the
    // pass reaches with an empty cell list, and an empty dictionary per rule would cost §8's 65 536
    // rules an allocation each to hold nothing.
    private Dictionary<CellRef, CellValue?>? _values;

    /// <summary>Binds one prepared expression to the evaluator that prepared it.</summary>
    /// <param name="evaluator">The evaluator.</param>
    /// <param name="prepared">Its <see cref="ICfExpressionEvaluator.Prepare"/> result.</param>
    internal CfExpressionValues(ICfExpressionEvaluator evaluator, CfPreparedExpression prepared)
    {
        _evaluator = evaluator;
        _prepared = prepared;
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
    internal int Pass(IReadOnlyList<CellRef> cells, Func<int, bool> spend, CancellationToken cancellationToken)
    {
        IReadOnlyList<CellValue> answered = _evaluator.Evaluate(_prepared, cells, spend, cancellationToken);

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
    /// Served from the pass wherever the pass reached the cell. Where it did not — FS-03 §4.2(d)'s
    /// sweep, or a caller walking cells outside the list the pass was given — one cell is asked for
    /// and memoised, which is the second caller this type's remarks describe.
    /// </remarks>
    internal CellValue? At(CellRef cell)
    {
        if (_values is not null && _values.TryGetValue(cell, out CellValue? held))
        {
            return held;
        }

        // CancellationToken.None, and not a token threaded through every matcher signature: FS-12
        // §9's stop reaches an implementation through the run's own governor, which is what the
        // composition root builds it over and what it checkpoints between batches (FS-11 §2.7 (f)).
        // A second token here would be the same stop asked for twice, and this module — which FS-00
        // §3 R3 gives no I/O and no clock — has none of its own to offer.
        IReadOnlyList<CellValue> answered = _evaluator.Evaluate(
            _prepared,
            [cell],
            Grant,
            CancellationToken.None);

        CellValue? value = answered.Count > 0 ? answered[0] : null;
        _values ??= [];
        _values[cell] = value;
        return value;
    }

    /// <summary>
    /// One expression evaluated <b>once</b>, at one address, outside any pass — FS-04 §4's
    /// <c>formula</c> cfvo, resolved at §5.11's origin.
    /// </summary>
    /// <param name="evaluator">The evaluator that prepared it.</param>
    /// <param name="prepared">The prepared expression.</param>
    /// <param name="origin">The address to resolve it at.</param>
    /// <returns>The value, or <see langword="null"/> when the evaluator answered for no cell.</returns>
    /// <remarks>
    /// Static, and it keeps nothing: §4 resolves a threshold once per rule and every later reader —
    /// §5.8's ramp, §5.9's geometry, §5.10's <c>idx</c> walk — reads the number
    /// <see cref="CfPreparedRule.SetThreshold"/> holds, so there is no per-cell map for this to
    /// fill. §8 charges it nothing, which is what <see cref="Grant"/> says.
    /// </remarks>
    internal static CellValue? Once(
        ICfExpressionEvaluator evaluator,
        CfPreparedExpression prepared,
        CellRef origin)
    {
        IReadOnlyList<CellValue> answered = evaluator.Evaluate(
            prepared,
            [origin],
            Grant,
            CancellationToken.None);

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
    private bool _coerced;
    private bool _needsPass;
    private bool _passed;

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

    /// <summary>Records §5.11's prepared condition.</summary>
    /// <param name="values">The expression's per-cell values.</param>
    internal void SetCondition(CfExpressionValues values)
    {
        Condition = values;
        _needsPass = true;
    }

    /// <summary>
    /// Claims FS-04 <b>Open 43</b>'s one <c>approximated</c> occurrence for this rule — the Text and
    /// Empty results §5.11 has no reading for.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> for the first cell that shows one, <see langword="false"/> after —
    /// §5.11 counts the occurrence "once", and a rule whose condition answers Text at ten thousand
    /// cells owes the report one entry.
    /// </returns>
    /// <remarks>
    /// Not interlocked, and it does not need to be: a race can only record the occurrence twice,
    /// which <see cref="ReportBuilder"/> aggregates into the same entry with one more location — and
    /// FS-04 §7 describes one single-threaded walk per sheet, which is the only caller that reaches
    /// it (<see cref="CfCaps"/> states what a multi-threaded caller does and does not get).
    /// </remarks>
    internal bool MarkCoerced()
    {
        if (_coerced)
        {
            return false;
        }

        _coerced = true;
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
