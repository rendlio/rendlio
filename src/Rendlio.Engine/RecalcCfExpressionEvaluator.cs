using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// FS-04 §5.11's <see cref="ICfExpressionEvaluator"/>, over FS-11 §2.7's
/// <see cref="FormattingEvaluation"/> — the one place in this engine that joins the two.
/// </summary>
/// <remarks>
/// <para><b>Why it lives here.</b> FS-00 §4 puts <c>Rendlio.Recalc</c> at stage 3 and
/// <c>Rendlio.Layout</c> at stage 5, and dependencies run downward, so neither module may name the
/// other. <c>Rendlio.Engine</c> is the composition root FS-00 §4 lets reference everything, so the
/// interface is declared by the module that needs it, implemented by the one that can see both, and
/// composed once per conversion.</para>
/// <para><b>One instance per conversion, disposed with it.</b> The engine handle and the workbook
/// handle behind <see cref="FormattingEvaluation"/> are native resources at every milestone that has
/// one, and FS-11 §2.7 makes them per conversion: created after the model is built (stage 3, beside
/// <see cref="CachedValues.ReportOffMode"/>), read by every sheet's collection and matching, and
/// released after LAYOUT.</para>
/// <para><b>The absent engine is the ordinary state today, and it is reported as one.</b> No
/// <see cref="IRecalcEngine"/> ships in this build, so <see cref="Create"/> composes FS-11 §2.7 (g)
/// case 1 — "no engine instance was ever produced" — and every CF expression, computed
/// <c>cellIs</c> operand and <c>formula</c> cfvo is refused <em>per rule</em>, with the cause named
/// in W2502 at that rule's own location, while every other rule on the sheet renders. The
/// conversion completes and its exit code is FS-09 §4's, not a failure.</para>
/// <para><b>Determinism.</b> No clock, no locale, no entropy: the reference date arrives resolved
/// (FS-04 §5.7's R), and FS-11 §2.7 (d) binds <c>TODAY</c> and <c>NOW</c> to it inside the engine.
/// </para>
/// <para><b>Single-threaded per conversion.</b> FS-04 §7 describes one walk per sheet and the
/// pipeline runs sheets in order, so <see cref="Evaluate"/>'s budget hook is held in a field for the
/// duration of one call rather than threaded through <see cref="FormattingEvaluation"/>, whose own
/// hook is per instance. Two threads evaluating one conversion's expressions at once would meter
/// each other's requests; nothing in this engine does that, and the field is the record of the
/// assumption rather than a hidden one.</para>
/// </remarks>
public sealed class RecalcCfExpressionEvaluator : ICfExpressionEvaluator, IDisposable
{
    /// <summary>
    /// FS-11 §2.7 (g) case 1's <c>{detail}</c> for this build: the adapter that would produce an
    /// engine has not landed, so there is no instance to refuse on behalf of.
    /// </summary>
    /// <remarks>
    /// The one line the native adapter replaces — it supplies a factory, and every other line of
    /// this class is already written against one.
    /// </remarks>
    internal const string NoEngineDetail =
        "no formula engine is loaded in this build, so no engine instance could be created";

    private readonly FormattingEvaluation _evaluation;
    private readonly SpendHook _hook;

    // Keyed by reference, because two rules stating the same formula at the same origin produce
    // two value-equal tokens and each is bound to its own PreparedRuleExpression (FS-11 §4: the
    // parse is the engine's own). CfEvaluator keys its own rule map the same way and for the same
    // reason.
    private readonly Dictionary<CfPreparedExpression, PreparedRuleExpression> _prepared =
        new(ReferenceEqualityComparer.Instance);

    private bool _disposed;

    private RecalcCfExpressionEvaluator(FormattingEvaluation evaluation, SpendHook hook)
    {
        _evaluation = evaluation;
        _hook = hook;
    }

    /// <summary>
    /// FS-11 §2.7 (h)'s <c>formulas.expressionEvaluator</c> object, or <see langword="null"/> when no
    /// rule ever needed the engine.
    /// </summary>
    /// <remarks>
    /// Read after LAYOUT and folded into the envelope's formula block — <c>formulas with
    /// { ExpressionEvaluator = … }</c> — which is also what moves the emitted
    /// <c>schemaVersion</c> to <c>1.2</c> for that report (FS-09 §2 rule 3). Absence means "no rule
    /// needed the engine", never "no engine": (g) case 1 is present-with-nulls.
    /// </remarks>
    public ExpressionEvaluatorReport? ExpressionEvaluator => _evaluation.ExpressionEvaluator;

    /// <summary>
    /// Composes the conversion's evaluator over FS-11 §2.7's formatting evaluation.
    /// </summary>
    /// <param name="workbook">The model, as FS-01's parse left it.</param>
    /// <param name="referenceDate">
    /// FS-04 §5.7's <b>R</b>, already resolved — the same date <c>CfReferenceDate.Resolve</c> gives
    /// the layout stage, so <c>TODAY()</c> inside a CF expression and W2503's printed date are one
    /// value (FS-04 Open 22's two-channel caveat stands as documented).
    /// </param>
    /// <param name="governor">
    /// The run's FS-12 §6 governor. It carries the resolved limits, the deadline and the linked
    /// token, so taking it is taking the limits.
    /// </param>
    /// <param name="engineFactory">
    /// Produces the engine (FS-11 §4). <see langword="null"/> — the default and, in this build, the
    /// only state — is §2.7 (g) case 1: no instance was ever produced, so every rule that needs one
    /// is refused with <see cref="NoEngineDetail"/> as its cause and the conversion continues.
    /// </param>
    /// <returns>The evaluator, ready for every sheet's collection.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="workbook"/> or <paramref name="governor"/> is null.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The run was cancelled while the engine was being created or the workbook loaded (FS-12 §9).
    /// Deliberately not turned into a refusal: a refusal lets the conversion finish, which is the
    /// opposite of what a stopped run must do.
    /// </exception>
    public static RecalcCfExpressionEvaluator Create(
        WorkbookModel workbook,
        DateOnly referenceDate,
        ResourceGovernor governor,
        Func<IRecalcEngine?>? engineFactory = null)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(governor);

        var hook = new SpendHook();

        if (engineFactory is null)
        {
            // Unavailable rather than Create with a factory that returns null: both land in (g) case
            // 1, and only this one carries a detail a reader can act on. What Create would put on the
            // record is "the engine factory produced no engine", which describes the call and not the
            // build.
            return new RecalcCfExpressionEvaluator(FormattingEvaluation.Unavailable(NoEngineDetail), hook);
        }

        // The hook is built before the evaluation because FormattingEvaluation takes one per
        // instance, and it is filled per call because FS-04 §8's meter is per sheet — see this
        // type's remarks.
        return new RecalcCfExpressionEvaluator(
            FormattingEvaluation.Create(
                engineFactory,
                workbook,
                referenceDate,
                workbook.DateSystem,
                RecalcProfile.Published,
                governor,
                hook.Spend),
            hook);
    }

    /// <inheritdoc />
    /// <remarks>
    /// FS-11 §2.7 (c)'s preflight, passed through. The <see cref="CfExpressionRefusal.Reason"/> is
    /// <see cref="ExpressionRefusal.Reason"/> — the cause half FS-04 §5.11 publishes — and
    /// <see cref="CfExpressionRefusal.BelongsToTheWholeRule"/> is that record's own split, so the
    /// decision about which of §5.11's two shapes <c>{reason}</c> takes is made once, by the side
    /// that knows the cause.
    /// </remarks>
    public CfPreparedExpression? Prepare(
        int sheetIndex,
        CellRef origin,
        string formulaText,
        out CfExpressionRefusal? refusal)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(formulaText);

        PreparedRuleExpression? prepared = _evaluation.Prepare(
            sheetIndex,
            origin,
            formulaText,
            out ExpressionRefusal? cause);

        if (prepared is null)
        {
            refusal = new CfExpressionRefusal(
                cause?.Reason ?? NoEngineDetail,
                cause?.BelongsToTheWholeRule ?? true);
            return null;
        }

        refusal = null;
        var token = new CfPreparedExpression(sheetIndex, origin, formulaText);
        _prepared[token] = prepared;
        return token;
    }

    /// <inheritdoc />
    /// <remarks>
    /// <para><b>A budget cut keeps what returned; a fault keeps nothing</b> (FS-11 §2.7 (f), (g)).
    /// Both reach FS-04 as a list shorter than the cell list, which §5.11 reads as "no value at
    /// those cells" and therefore as no match — and neither is silent: a cut is FS-04 §8's W2512 and
    /// a fault is counted in <see cref="ExpressionEvaluator"/>'s <c>refused</c>, which rides on the
    /// report envelope.</para>
    /// <para><b>The budget hook is held for the call.</b> <see cref="FormattingEvaluation"/> takes
    /// one hook per instance and this seam takes one per call, because FS-04 §8's meter is per sheet
    /// while the evaluation is per conversion. See this type's remarks for what that assumes.</para>
    /// </remarks>
    public IReadOnlyList<CellValue> Evaluate(
        CfPreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        Func<int, bool> spend,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(spend);

        if (!_prepared.TryGetValue(expression, out PreparedRuleExpression? prepared))
        {
            throw new ArgumentException(
                "The prepared expression did not come from this evaluator, so there is no parse here "
                + "to evaluate it against (FS-11 §4: EngineAst is the engine's own).",
                nameof(expression));
        }

        _hook.Current = spend;
        try
        {
            return _evaluation.Evaluate(prepared, cells, cancellationToken).Values;
        }
        finally
        {
            _hook.Current = null;
        }
    }

    /// <summary>Releases the workbook handle and the engine, in that order.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _evaluation.Dispose();
    }

    /// <summary>
    /// FS-11 §2.7 (f)'s per-instance hook, forwarded to whatever FS-04 §8 meter the current call was
    /// given.
    /// </summary>
    /// <remarks>
    /// A separate object because <see cref="FormattingEvaluation.Create"/> needs the delegate before
    /// this evaluator exists, and the evaluator needs the evaluation before it can hold one. Granting
    /// outside a call is unreachable — <see cref="FormattingEvaluation"/> asks only from inside its
    /// own <c>Evaluate</c>, which only <see cref="Evaluate"/> reaches — and granting is the safe
    /// answer there rather than refusing an evaluation nothing asked to cap.
    /// </remarks>
    private sealed class SpendHook
    {
        /// <summary>The meter of the call in flight, or <see langword="null"/> between calls.</summary>
        internal Func<int, bool>? Current { get; set; }

        /// <summary>Charges the current meter.</summary>
        /// <param name="units">How many units the engine wants.</param>
        /// <returns>Whether all of them were charged.</returns>
        internal bool Spend(int units) => Current?.Invoke(units) ?? true;
    }
}
