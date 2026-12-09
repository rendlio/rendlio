using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One <em>rule</em>'s ask of the engine — the unit FS-11 §2.7 (h) rule 3's counts are defined over
/// (FS-04 §5.11, §5.1, §4).
/// </summary>
/// <remarks>
/// <para><b>Why the rule and not the formula.</b> (h) rule 3 makes <c>prepared</c> "the rules the
/// engine was asked to prepare" and the other four "dispositions of a rule, one each and none in
/// two", so that <c>evaluated + partial + refused + skipped</c> is "the rules that needed the
/// engine, <b>exactly</b>". A rule can state more than one formula — a <c>between</c> rule states
/// two computed operands (§5.1) and a colour scale up to three <c>formula</c> thresholds (§4) — so a
/// count taken per <em>call</em> would charge one rule up to five times and the identity would be
/// false. This handle is what a rule's several formulas are asked through, so the evaluator can
/// roll them into one rule.</para>
/// <para><b>Produced only by <see cref="ICfExpressionEvaluator.Rule"/>, and abstract on purpose.</b>
/// An implementation carries its own state on its own subclass and casts to it once, which is what
/// keeps the alternatives out: an <c>object</c> payload no compiler checks, or a map keyed on the
/// handle that grows for every rule of every sheet and is never emptied.</para>
/// <para><b>Opening one is itself the ask</b> (h) rule 1 counts: "an ask that failed at load is
/// still an ask", and the object is absent from the report "only when no rule needed it". So a rule
/// that needs no formula evaluated must not open one — <see cref="ICfExpressionEvaluator.Rule"/> is
/// called where the rule's first formula is about to be prepared, and nowhere earlier.</para>
/// </remarks>
public abstract class CfExpressionAsk
{
    /// <summary>Binds the handle to the rule's sheet and anchor.</summary>
    /// <param name="sheetIndex">The sheet the rule is on, indexing <c>WorkbookModel.Sheets</c>.</param>
    /// <param name="origin">FS-04 §5.11's origin — see <see cref="Origin"/>.</param>
    protected CfExpressionAsk(int sheetIndex, CellRef origin)
    {
        SheetIndex = sheetIndex;
        Origin = origin;
    }

    /// <summary>The sheet the rule is on, indexing <c>WorkbookModel.Sheets</c>.</summary>
    public int SheetIndex { get; }

    /// <summary>
    /// FS-04 §5.11's origin: the top-left cell of the FIRST range in the rule's <c>@sqref</c> — the
    /// same anchor §5.1 states for a cell-reference operand (FS-04 Open 42's documented fallback).
    /// Every cell handed to <see cref="ICfExpressionEvaluator.Evaluate"/> is a Δ from this.
    /// </summary>
    public CellRef Origin { get; }
}

/// <summary>
/// One conditional-formatting expression an <see cref="ICfExpressionEvaluator"/> accepted, ready to
/// be evaluated at the cells of its rule (FS-04 §5.11, §5.1, §4).
/// </summary>
/// <remarks>
/// <para><b>Produced only by <see cref="ICfExpressionEvaluator.Prepare"/>, and usable only with the
/// evaluator that produced it.</b> FS-11 §4 makes the parse the engine's own and binds it to that
/// engine's workbook handle, so an implementation keeps its state on its own subclass of this —
/// which is why this type is abstract rather than a record FS-04 could construct. The alternative
/// on a shipped API is an <c>object</c> payload every implementation casts and no compiler
/// checks.</para>
/// <para><b>Nothing here parses the formula.</b> <see cref="FormulaText"/> is the file's characters
/// verbatim, carried so a refusal can quote them and an implementation can key on them; FS-11 §1's
/// first constraint reserves tokenising it to detection, and this type does neither.</para>
/// </remarks>
public abstract class CfPreparedExpression
{
    /// <summary>Binds the expression to the rule it belongs to.</summary>
    /// <param name="ask">The rule's handle, from <see cref="ICfExpressionEvaluator.Rule"/>.</param>
    /// <param name="formulaText">The expression, verbatim from the file.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    protected CfPreparedExpression(CfExpressionAsk ask, string formulaText)
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(formulaText);

        Ask = ask;
        FormulaText = formulaText;
    }

    /// <summary>The rule this expression belongs to — (h) rule 3's unit.</summary>
    public CfExpressionAsk Ask { get; }

    /// <summary>The expression, verbatim from the file.</summary>
    public string FormulaText { get; }

    /// <summary>The sheet the rule is on — <see cref="CfExpressionAsk.SheetIndex"/>.</summary>
    public int SheetIndex => Ask.SheetIndex;

    /// <summary>FS-04 §5.11's origin — <see cref="CfExpressionAsk.Origin"/>.</summary>
    public CellRef Origin => Ask.Origin;
}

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
/// <para><b>Prepared once per rule, at collection.</b> FS-04 §7's <c>CollectRules</c> is where every
/// formula a sheet will evaluate is prepared — an <c>expression</c> rule's own condition, each
/// computed <c>cellIs</c> operand (§5.1) and each <c>formula</c> cfvo (§4) — which is what makes
/// W2502's "once per rule, at collection" cadence implementable and keeps a refused rule out of the
/// walk altogether. Every one of a rule's formulas is prepared through one
/// <see cref="CfExpressionAsk"/>, because FS-11 §2.7 (h) rule 3's counts are per rule.</para>
/// <para><b>Evaluated per rule, ahead of the walk.</b> FS-11 §2.7 (b): the evaluation "happens ahead
/// of that walk rather than inside it, rules taken in FS-04 §3 step 2's ascending priority order and
/// each rule's batches held whole before the next rule is started", over "every cell of its applied
/// range the run renders" and deliberately not pruned by <c>stopIfTrue</c> (FS-11 <b>OPEN-14</b>).
/// So <see cref="Evaluate"/> is handed a rule's whole cell list in one call and batches inside it —
/// see <see cref="CfSheetEvaluation.Walk"/>, which runs that pass.</para>
/// <para><b>Two evaluating members, because there are two callers and only one of them has a
/// coverage list.</b> <see cref="Evaluate"/> is the pass's and is handed the rule's whole cell list;
/// <see cref="EvaluateAt"/> is FS-03 §4.2(d)'s used-range sweep's and is handed one cell, because
/// that sweep runs before the rendered set exists — it is what computes it. The split is not
/// convenience: FS-11 §2.7 (h) rule 3 measures every disposition over that cell list, so an
/// implementation reading a one-cell list as a rule's whole coverage would report it
/// <c>evaluated</c>, and there would be nothing on the call to say otherwise. Each member states
/// what its ask decides.</para>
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
    /// Opens one rule's ask — the unit FS-11 §2.7 (h) rule 3's counts are defined over.
    /// </summary>
    /// <param name="sheetIndex">The sheet the rule is on, indexing <c>WorkbookModel.Sheets</c>.</param>
    /// <param name="origin">
    /// FS-04 §5.11's origin — the top-left cell of the first range in the rule's <c>@sqref</c>.
    /// </param>
    /// <returns>The handle every formula of that rule is prepared through.</returns>
    /// <remarks>
    /// <b>Called where the rule's first formula is about to be prepared, and nowhere earlier.</b>
    /// (h) rule 1 makes the report's <c>expressionEvaluator</c> object absent "only when no rule
    /// needed it", so opening a handle for a rule that turns out to need no formula evaluated would
    /// publish an object saying the engine had been asked.
    /// </remarks>
    public CfExpressionAsk Rule(int sheetIndex, CellRef origin);

    /// <summary>
    /// FS-11 §2.7 (c)'s preflight, for one formula of one rule: the expression prepared, or the
    /// cause it was refused for.
    /// </summary>
    /// <param name="rule">The rule's handle, from <see cref="Rule"/>.</param>
    /// <param name="formulaText">The expression, verbatim from the file.</param>
    /// <param name="refusal">
    /// Why the formula was refused, when the return is <see langword="null"/>;
    /// <see langword="null"/> when it is not.
    /// </param>
    /// <returns>The prepared expression, or <see langword="null"/> when it was refused.</returns>
    /// <exception cref="ArgumentNullException">Either reference argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="rule"/> came from another evaluator.</exception>
    /// <remarks>
    /// <b>Refuses the formula, never the conversion and never another rule</b> (FS-04 §Scope): a
    /// rule whose formula the engine cannot evaluate is refused, reported and skipped, and every
    /// other rule on the sheet still runs. One refused formula refuses its <em>rule</em>, which is
    /// why the handle carries the refusal into (h)'s count whatever the rule's other formulas did.
    /// </remarks>
    public CfPreparedExpression? Prepare(
        CfExpressionAsk rule,
        string formulaText,
        out CfExpressionRefusal? refusal);

    /// <summary>
    /// Evaluates one prepared expression over the cells of its rule, re-anchored from its origin by
    /// FS-04 §5.1's Δ rule.
    /// </summary>
    /// <param name="expression">A <see cref="Prepare"/> result from <em>this</em> evaluator.</param>
    /// <param name="cells">
    /// Every cell of the rule's applied range the run renders, in the order FS-04 §7 walks them —
    /// FS-11 §2.7 (b)'s cell list, deliberately <b>not</b> pruned by <c>stopIfTrue</c>. The
    /// re-anchoring happens inside the implementation (FS-04 §5.11): this module hands over the
    /// origin once and a cell list after it, and never rewrites a formula. Batching is the
    /// implementation's, over the list it is handed (FS-11 §2.7 (b) crosses the ABI once per batch);
    /// what this module may not do is invent cells to put in that list.
    /// </param>
    /// <param name="spend">
    /// FS-04 §8's evaluation budget. Asked for a number of units and answers whether all of them
    /// were charged; an implementation asks before it issues a request, so no request is ever larger
    /// than the budget's remainder.
    /// </param>
    /// <param name="cancellationToken">The run's token (FS-12 §9).</param>
    /// <param name="ruleRefusal">
    /// FS-11 §2.7 (g) case 2's engine fault, or <see langword="null"/> — the same record, for the
    /// same reason, as <see cref="EvaluateAt"/>'s parameter of that name, and set under the same
    /// condition: the fault has just refused the whole <em>rule</em>.
    /// <para><b>Why a short list is not enough to say it.</b> A fault and a budget that ran out both
    /// leave the return shorter than <paramref name="cells"/>, and FS-04 owes the two different
    /// records — §8's cut is a rule the run <em>renders</em> for the cells it answered, a fault is a
    /// rule refused whole. Without this parameter the one caller that has no second cell to re-ask
    /// through — §4's <c>formula</c> cfvo, resolved once at the origin — cannot tell them apart at
    /// all, and reports an engine that answered nothing as one that answered with a non-number.</para>
    /// </param>
    /// <returns>
    /// The values, positional against the <em>first</em> <c>Count</c> cells of
    /// <paramref name="cells"/>. Shorter than that list when the budget ran out mid-request or the
    /// engine could not answer; a cell with no value takes part in no match (FS-04 §5.11). Empty
    /// whenever <paramref name="ruleRefusal"/> is non-null: a fault keeps nothing.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="expression"/> came from another evaluator.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled (FS-12 §9).</exception>
    /// <remarks>
    /// <b>Called once per prepared expression, with the rule's whole cell list.</b> FS-11 §2.7 (h)
    /// rule 3's four buckets are a partition of the rules that needed the engine only if every rule
    /// <see cref="Prepare"/> accepted is evaluated — "even where the sheet's budget is already
    /// spent", which is how a rule reaches the <c>skipped</c> bucket rather than falling out of the
    /// counts. An empty <paramref name="cells"/> is therefore a legitimate call: a rule covering no
    /// rendered cell was answered at every cell it covers.
    /// </remarks>
    public IReadOnlyList<CellValue> Evaluate(
        CfPreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        Func<int, bool> spend,
        CancellationToken cancellationToken,
        out CfExpressionRefusal? ruleRefusal);

    /// <summary>
    /// Evaluates one prepared expression at <b>one</b> cell, outside the pass — FS-03 §4.2(d)'s
    /// used-range sweep, the second caller FS-11 §2.7 (f) admits.
    /// </summary>
    /// <param name="expression">A <see cref="Prepare"/> result from <em>this</em> evaluator.</param>
    /// <param name="cell">The evaluated cell C, re-anchored from the origin by §5.1's Δ rule.</param>
    /// <param name="ruleRefusal">
    /// FS-11 §2.7 (g) case 2's engine fault, or <see langword="null"/>. Non-null exactly when the
    /// fault has just refused the whole <em>rule</em>, and the caller must then paint none of that
    /// rule's cells — the ones an earlier ask already answered for included — because (g) case 2
    /// makes a rule's evaluations a unit against a fault. A cell simply not answered for leaves it
    /// <see langword="null"/>.
    /// <para><b>A refusal and not a flag, because the cause has to reach the report.</b> (g) case 2
    /// has "the adapter construct the refusal with the fault detail as the cause", and FS-04 §5.11
    /// spends that cause on W2502's <c>{reason}</c> at the rule's own location — a hole a boolean
    /// could only fill with a sentence naming the shape instead of what happened. Its
    /// <see cref="CfExpressionRefusal.BelongsToTheWholeRule"/> is set, because that is what (g) case
    /// 2 makes a fault.</para>
    /// </param>
    /// <returns>
    /// The value, or <see langword="null"/> where the engine could not answer. FS-04 §5.11 makes a
    /// cell with no value one the rule does not match.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="expression"/> came from another evaluator.</exception>
    /// <remarks>
    /// <para><b>Why this is a member of its own and not <see cref="Evaluate"/> with a one-cell
    /// list.</b> FS-11 §2.7 (h) rule 3 measures every one of its four dispositions over <em>evaluation
    /// coverage</em> — "the cells of a rule's applied range the run renders, which is (b)'s cell list
    /// for it" — so an implementation that decides the rule's bucket from the list it was handed is
    /// right for the pass and wrong for every other caller. This sweep asks whether CF paints a cell
    /// <em>before</em> the run knows which cells are rendered — it is what decides that — so it has no
    /// coverage list to hand over and never will. Two members is what makes that undeniable at the
    /// call site: the shape of this one cannot be mistaken for coverage.</para>
    /// <para><b>It moves no disposition, with one exception, and a rule only ever asked about here is
    /// counted in <c>prepared</c> and in none of the four.</b> That is the documented fallback for
    /// FS-11 <b>OPEN-17</b>, which carries the reading the FS does not state. The exception is
    /// <paramref name="ruleRefusal"/>: a fault posts <c>refused</c>, because (g) case 2 makes it a
    /// fact about the <em>rule</em> rather than about the cells it was asked about, and that is the
    /// one bucket a single cell can establish without a coverage list.</para>
    /// <para><b>It spends nothing through this seam.</b> FS-04 §8 charges this caller at the cell —
    /// <see cref="CfCaps.MayEvaluate"/>, one unit before the rule is reached — which is the shape §8's
    /// "Who spends the third cap" bullet already admits for the trimming sweep, so a second meter here
    /// would charge one pair twice.</para>
    /// </remarks>
    public CellValue? EvaluateAt(
        CfPreparedExpression expression,
        CellRef cell,
        out CfExpressionRefusal? ruleRefusal);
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

    /// <summary>
    /// What both evaluating members say: <see cref="Prepare"/> refuses every formula, so no
    /// <see cref="CfPreparedExpression"/> this evaluator owns can exist. The throw says which of the
    /// two sides is at fault rather than answering with nothing, which would read as a budget that
    /// had run out.
    /// </summary>
    private const string NothingToEvaluate =
        "This evaluator refuses every formula at preflight (FS-11 §2.7 (g) case 1), so it "
        + "prepared nothing that could be evaluated — the expression came from somewhere else.";

    /// <summary>The one instance; it holds nothing.</summary>
    internal static CfUnavailableExpressionEvaluator Instance { get; } = new();

    /// <inheritdoc />
    public CfExpressionAsk Rule(int sheetIndex, CellRef origin) => new Ask(sheetIndex, origin);

    /// <inheritdoc />
    public CfPreparedExpression? Prepare(
        CfExpressionAsk rule,
        string formulaText,
        out CfExpressionRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(formulaText);

        refusal = new CfExpressionRefusal(Reason, BelongsToTheWholeRule: true);
        return null;
    }

    /// <inheritdoc />
    /// <remarks>Unreachable — see <see cref="NothingToEvaluate"/>.</remarks>
    public IReadOnlyList<CellValue> Evaluate(
        CfPreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        Func<int, bool> spend,
        CancellationToken cancellationToken,
        out CfExpressionRefusal? ruleRefusal) =>
        throw new ArgumentException(NothingToEvaluate, nameof(expression));

    /// <inheritdoc />
    /// <remarks>Unreachable for <see cref="Evaluate"/>'s reason, and it says the same thing.</remarks>
    public CellValue? EvaluateAt(
        CfPreparedExpression expression,
        CellRef cell,
        out CfExpressionRefusal? ruleRefusal) =>
        throw new ArgumentException(NothingToEvaluate, nameof(expression));

    /// <summary>This evaluator's handle. It carries no state: every formula on it is refused.</summary>
    private sealed class Ask(int sheetIndex, CellRef origin) : CfExpressionAsk(sheetIndex, origin);
}
