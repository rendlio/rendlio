using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One prepared expression's values, memoised per cell — FS-04 §7's "only the per-cell
/// <c>Matches</c> call reaches the engine's evaluate member".
/// </summary>
/// <remarks>
/// <para><b>One request per (expression, cell), and the memo is what makes it one.</b> FS-04 §7's
/// walk reaches a cell once, but it is not the only caller: FS-03 §4.2(d)'s used-range trimming asks
/// the same evaluator about cells before §7 knows which ones are rendered, and
/// <see cref="CfSheetEvaluation.Walk"/> is a streaming iterator a caller may enumerate twice. §8
/// charges each of those asks — "the same as calling <c>Evaluate</c> twice for one cell, which §8
/// also charges twice" — and the engine is asked once, because the answer is a function of the
/// (rule, cell) pair and asking again could only return the same value at the cost of another ABI
/// crossing.</para>
/// <para><b>The request is the cell being matched, and only it.</b> FS-04 §8 charges one unit per
/// (rule, cell) pair and <see cref="CfCaps.MayEvaluate"/> takes that unit immediately before the
/// matcher runs — so a request that reached ahead into cells the walk has not arrived at would spend
/// the sheet's budget on pairs §7 never evaluates, and move the cap's trip point off the product
/// <c>CF/expression-budget</c> measures. Batching across cells is therefore the
/// <see cref="ICfExpressionEvaluator"/> implementation's, over the list it is handed (FS-11 §2.7 (b)
/// batches internally); what this type may not do is invent cells to put in that list.</para>
/// <para><b>Nothing here spends.</b> <see cref="Spend"/> grants what it is asked for, because every
/// request it covers is inside a pair FS-04 §8 has already charged once: a <c>between</c> rule
/// stating two computed operands asks the engine twice about one pair, and §8 charges that pair
/// once. The one caller outside a charged pair is §4's cfvo resolution, which §8 says costs the cap
/// nothing at all ("preparing a rule's formula, preflighting it and resolving its <c>formula</c>
/// cfvos are per-rule work done before the walk").</para>
/// </remarks>
internal sealed class CfExpressionValues
{
    private readonly ICfExpressionEvaluator _evaluator;
    private readonly CfPreparedExpression _prepared;
    private readonly Dictionary<CellRef, CellValue?> _memo = [];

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
    /// FS-04 §8's budget hook for a request inside an already-charged (rule, cell) pair.
    /// </summary>
    /// <param name="units">How many units the evaluator wants.</param>
    /// <returns>Always <see langword="true"/> — see this type's remarks.</returns>
    internal static bool Spend(int units) => units >= 0;

    /// <summary>
    /// The expression's value at one cell, re-anchored from its origin by §5.1's Δ rule inside the
    /// evaluator.
    /// </summary>
    /// <param name="cell">The evaluated cell C.</param>
    /// <returns>
    /// The value, or <see langword="null"/> when the evaluator answered for no cell — a budget that
    /// ran out mid-request, or an engine that could not answer. FS-04 §5.11 makes a cell with no
    /// value one the rule does not match, which is the same disposition it gives an Error result.
    /// </returns>
    internal CellValue? At(CellRef cell)
    {
        if (_memo.TryGetValue(cell, out CellValue? memoised))
        {
            return memoised;
        }

        // CancellationToken.None, and not a token threaded through every matcher signature: FS-12
        // §9's stop reaches an implementation through the run's own governor, which is what the
        // composition root builds it over and what it checkpoints between batches (FS-11 §2.7 (f)).
        // A second token here would be the same stop asked for twice, and this module — which FS-00
        // §3 R3 gives no I/O and no clock — has none of its own to offer.
        IReadOnlyList<CellValue> answered = _evaluator.Evaluate(
            _prepared,
            [cell],
            Spend,
            CancellationToken.None);

        CellValue? value = answered.Count > 0 ? answered[0] : null;
        _memo[cell] = value;
        return value;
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
/// </remarks>
internal sealed class CfPreparedRule
{
    private CfExpressionValues?[] _operands = [];
    private double?[] _thresholds = [];
    private bool _coerced;

    /// <summary>
    /// FS-04 §5.11's condition — the rule's <c>formula[1]</c>, prepared — or <see langword="null"/>
    /// when the rule states none or the evaluator refused it.
    /// </summary>
    internal CfExpressionValues? Condition { get; private set; }

    /// <summary>Records §5.11's prepared condition.</summary>
    /// <param name="values">The expression's per-cell values.</param>
    internal void SetCondition(CfExpressionValues values) => Condition = values;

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
}
