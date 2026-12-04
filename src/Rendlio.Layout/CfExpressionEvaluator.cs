using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One conditional-formatting expression an <see cref="ICfExpressionEvaluator"/> accepted, ready to
/// be evaluated at the cells of its rule (FS-04 §5.11, §5.1, §4).
/// </summary>
/// <param name="SheetIndex">The sheet the rule is on, indexing <c>WorkbookModel.Sheets</c>.</param>
/// <param name="Origin">
/// FS-04 §5.11's origin: the top-left cell of the FIRST range in the rule's <c>@sqref</c> — the same
/// anchor §5.1 states for a cell-reference operand (FS-04 Open 42's documented fallback). Every cell
/// handed to <see cref="ICfExpressionEvaluator.Evaluate"/> is a Δ from this.
/// </param>
/// <param name="FormulaText">The expression, verbatim from the file.</param>
/// <remarks>
/// <para><b>Produced only by <see cref="ICfExpressionEvaluator.Prepare"/>, and usable only with the
/// evaluator that produced it.</b> FS-11 §4 makes the parse the engine's own and binds it to that
/// engine's workbook handle, so an implementation keeps its state beside this token and looks it up
/// by the instance it handed out. <b>It is not on this record</b>, deliberately: the alternative is
/// an <c>object</c> payload every implementation casts and no compiler checks, on a shipped API.
/// What this record states is what FS-04 needs to identify the expression, and nothing about how it
/// is evaluated.</para>
/// <para><b>Nothing here parses the formula.</b> <see cref="FormulaText"/> is the file's characters
/// verbatim, carried so a refusal can quote them and an implementation can key on them; FS-11 §1's
/// first constraint reserves tokenising it to detection, and this record does neither.</para>
/// </remarks>
public sealed record CfPreparedExpression(int SheetIndex, CellRef Origin, string FormulaText);

/// <summary>
/// Why an <see cref="ICfExpressionEvaluator"/> would not evaluate one expression — FS-04 §5.11's
/// preflight causes, in the words W2502's <c>{reason}</c> hole expects.
/// </summary>
/// <param name="Reason">
/// The cause half of <c>{reason}</c>: <c>engine unavailable: …</c>,
/// <c>function INDIRECT is outside the formatting profile</c>,
/// <c>defined name 'today' could not be evaluated</c>, and the rest of FS-04 §5.11's list. The
/// <em>construct</em> half is FS-04's, which holds the rule — see
/// <paramref name="BelongsToTheWholeRule"/>.
/// </param>
/// <param name="BelongsToTheWholeRule">
/// Whether the cause is a fact about the <em>rule</em> rather than about one of its formulas. FS-04
/// §5.11: "A cause that belongs to the rule as a whole — the engine is unavailable — is stated
/// alone, because naming a construct would suggest the others were fine. A cause that belongs to
/// one formula among several names that formula first and then the cause."
/// </param>
/// <remarks>
/// <b>A refusal is never spelled as a cell value.</b> FS-04 §5.1 reads an error operand as "this
/// rule does not match this cell", so answering a refused rule with <c>#NAME?</c> at every covered
/// cell would turn it into one that silently matches nothing. What a refusal costs is one rule's
/// formatting, reported once at the rule's own location.
/// </remarks>
public sealed record CfExpressionRefusal(string Reason, bool BelongsToTheWholeRule);

/// <summary>
/// FS-03 §13's seam for FS-04's evaluated conditions: the external formula engine of FS-11 §2.7,
/// as much of it as conditional formatting needs and no more.
/// </summary>
/// <remarks>
/// <para><b>Why it is declared here and implemented above.</b> FS-00 §4 puts <c>Rendlio.Recalc</c>
/// at stage 3 and this module at stage 5, and dependencies run downward — so the recalculation
/// module may not name this one, and this one may not reference it either without inverting the
/// stage order. The interface is therefore FS-04's, stated in the words §5.11, §5.1 and §4 use, and
/// the composition root that can see both sides implements it once per conversion.</para>
/// <para><b>Prepared once per rule, evaluated per cell.</b> FS-04 §7's <c>CollectRules</c> is where
/// every formula a sheet will evaluate is prepared — an <c>expression</c> rule's own condition, each
/// computed <c>cellIs</c> operand (§5.1) and each <c>formula</c> cfvo (§4) — which is what makes
/// W2502's "once per rule, at collection" cadence implementable and keeps a refused rule out of the
/// walk altogether. Only the per-cell match reaches <see cref="Evaluate"/>.</para>
/// <para><b>Determinism.</b> An implementation reads no clock, no locale and no entropy: FS-04
/// §5.7's reference date arrives resolved as an input, and FS-11 §2.7 (d) binds <c>TODAY</c> and
/// <c>NOW</c> to it. Two runs over identical bytes and identical options produce identical values
/// (FS-00 §3 R4).</para>
/// <para><b>No cell value is recalculated.</b> What an implementation computes is the
/// <em>condition</em>, against the values the file already carries (FS-11 §2.7); the model is never
/// written to and <c>formulas.recalcMode</c> stays <c>off</c>.</para>
/// </remarks>
public interface ICfExpressionEvaluator
{
    /// <summary>
    /// FS-11 §2.7 (c)'s preflight, for one formula: the expression prepared, or the cause it was
    /// refused for.
    /// </summary>
    /// <param name="sheetIndex">The sheet the rule is on, indexing <c>WorkbookModel.Sheets</c>.</param>
    /// <param name="origin">
    /// FS-04 §5.11's origin — the top-left cell of the first range in the rule's <c>@sqref</c>.
    /// </param>
    /// <param name="formulaText">The expression, verbatim from the file.</param>
    /// <param name="refusal">
    /// Why the formula was refused, when the return is <see langword="null"/>;
    /// <see langword="null"/> when it is not.
    /// </param>
    /// <returns>The prepared expression, or <see langword="null"/> when it was refused.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formulaText"/> is null.</exception>
    /// <remarks>
    /// <b>Refuses the formula, never the conversion and never another rule</b> (FS-04 §Scope): a
    /// rule whose formula the engine cannot evaluate is refused, reported and skipped, and every
    /// other rule on the sheet still runs.
    /// </remarks>
    public CfPreparedExpression? Prepare(
        int sheetIndex,
        CellRef origin,
        string formulaText,
        out CfExpressionRefusal? refusal);

    /// <summary>
    /// Evaluates one prepared expression at the cells given, re-anchored from its origin by FS-04
    /// §5.1's Δ rule.
    /// </summary>
    /// <param name="expression">A <see cref="Prepare"/> result from <em>this</em> evaluator.</param>
    /// <param name="cells">
    /// The cells to evaluate at, in the order FS-04 §7 walks them. The re-anchoring happens inside
    /// the implementation (FS-04 §5.11): this module hands over the origin once and a cell list
    /// after it, and never rewrites a formula.
    /// </param>
    /// <param name="spend">
    /// FS-04 §8's evaluation budget. Asked for a number of units and answers whether all of them
    /// were charged; an implementation asks before it issues a request, so no request is ever larger
    /// than the budget's remainder.
    /// </param>
    /// <param name="cancellationToken">The run's token (FS-12 §9).</param>
    /// <returns>
    /// The values, positional against the <em>first</em> <c>Count</c> cells of
    /// <paramref name="cells"/>. Shorter than that list when the budget ran out mid-request or the
    /// engine could not answer; a cell with no value takes part in no match (FS-04 §5.11).
    /// </returns>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="expression"/> came from another evaluator.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled (FS-12 §9).</exception>
    public IReadOnlyList<CellValue> Evaluate(
        CfPreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        Func<int, bool> spend,
        CancellationToken cancellationToken);
}

/// <summary>
/// FS-11 §2.7 (g) <b>case 1</b> as an evaluator: no engine instance exists, so every formula is
/// refused and the conversion continues.
/// </summary>
/// <remarks>
/// <para><b>This is what a null evaluator means, and it is a state rather than a stub.</b> FS-04
/// §5.11 lists "the engine is unavailable" first among W2502's causes, and a caller that composed
/// none — a test, FS-03 §13.1's probe host, a diagnose path that renders nothing — is in exactly
/// that state. Folding it here rather than at each call site is what keeps <c>{reason}</c>
/// non-empty on every path: there is one refusal shape and no arm that forgets to name a cause.</para>
/// <para><b>Not the same detail as a run whose engine failed to load.</b> That run has an engine
/// factory and a reason of its own, and says so; this one was never given one.</para>
/// </remarks>
internal sealed class CfUnavailableExpressionEvaluator : ICfExpressionEvaluator
{
    /// <summary>W2502's <c>{detail}</c> for a run that composed no evaluator at all.</summary>
    internal const string Detail = "no conditional-format expression evaluator was composed for this run";

    /// <summary>W2502's whole <c>{reason}</c> for that run — FS-04 §5.11's first listed cause.</summary>
    internal const string Reason = "engine unavailable: " + Detail;

    /// <summary>The one instance; it holds nothing.</summary>
    internal static CfUnavailableExpressionEvaluator Instance { get; } = new();

    /// <inheritdoc />
    public CfPreparedExpression? Prepare(
        int sheetIndex,
        CellRef origin,
        string formulaText,
        out CfExpressionRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(formulaText);

        refusal = new CfExpressionRefusal(Reason, BelongsToTheWholeRule: true);
        return null;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Unreachable: <see cref="Prepare"/> refuses every formula, so no
    /// <see cref="CfPreparedExpression"/> this evaluator owns can exist. The throw says which of the
    /// two sides is at fault rather than answering with an empty list, which would read as a budget
    /// that had run out.
    /// </remarks>
    public IReadOnlyList<CellValue> Evaluate(
        CfPreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        Func<int, bool> spend,
        CancellationToken cancellationToken) =>
        throw new ArgumentException(
            "This evaluator refuses every formula at preflight (FS-11 §2.7 (g) case 1), so it "
            + "prepared nothing that could be evaluated — the expression came from somewhere else.",
            nameof(expression));
}
