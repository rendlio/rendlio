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
/// <para><b>The engine is the shipped one, and composing it is this type's job.</b> FS-11 §2.7's
/// opening sentence makes the scope unconditional — it "runs in the default mode, with no flag,
/// whenever the native engine is available" — so <see cref="Create"/> asks
/// <see cref="NativeRecalcEngine"/> for one whenever its caller does not supply a factory of its
/// own, and both shipped pipelines therefore reach FS-11 §5.3's
/// <c>runtimes/&lt;rid&gt;/native/</c> probe rather than deciding against the engine before looking
/// for it. There is no option to turn it on: an option would make one workbook render two ways on
/// one build, which is the deviation FS-00 §7 forbids leaving unsaid and which §2.7 does not ask
/// for.</para>
/// <para><b>An absent library is still the ordinary state, and it is reported as one.</b>
/// <c>artifacts/native/</c> is git-ignored, so a fresh checkout carries no shim and the probe finds
/// nothing — which is FS-11 §2.7 (g) case 1, "no engine instance was ever produced". Every CF
/// expression, computed <c>cellIs</c> operand and <c>formula</c> cfvo is then refused <em>per
/// rule</em>, with the cause named in W2502 at that rule's own location, while every other rule on
/// the sheet renders. The conversion completes and its exit code is FS-09 §4's, not a failure. What
/// changed when the factory was wired is the <em>cause</em> that reaches the report: it now names
/// the locations probed under the application base and the build that would produce a library,
/// instead of asserting that this build carries no engine at all.</para>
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
    /// FS-11 §2.7 (g) case 1's <c>{detail}</c> when the adapter answers "no engine" and says
    /// nothing about why — the one shape this composition cannot describe from the outside.
    /// </summary>
    /// <remarks>
    /// <para><b>A fallback, and not the ordinary detail.</b>
    /// <see cref="NativeRecalcEngine.TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/>
    /// documents a detail on every <see langword="false"/> — the probed locations and the build
    /// command, a <c>create</c> status, or a resolver failure — and that text is what reaches W2502.
    /// This
    /// constant is the guard on the <see langword="out"/> being typed nullable, which is a fact
    /// about the signature this assembly does not own; without it a null would put
    /// <c>engine unavailable: </c> with nothing after it into every refusal of the run, which is
    /// FS-04 §5.11's <c>{reason}</c> left empty by an assembly that had one.</para>
    /// <para>It is <c>internal</c> so the suite can assert its <em>absence</em> from a shipped
    /// refusal: seeing it means the probe answered without a reason, which is a defect in the
    /// adapter rather than a state of the box.</para>
    /// </remarks>
    internal const string NoEngineDetail =
        "the native formula engine could not be created, and the adapter reported no reason";

    private readonly FormattingEvaluation _evaluation;
    private readonly SpendHook _hook;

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
    /// Produces the engine (FS-11 §4). <see langword="null"/> — the default, and what both shipped
    /// pipelines pass — composes <see cref="NativeRecalcEngine"/>, which is FS-11 §2.7's "whenever
    /// the native engine is available" carried out: the library is probed for under FS-11 §5.3's
    /// layout and, when nothing is there, §2.7 (g) case 1 is reported with the probe's own detail as
    /// the cause. A factory that answers <see langword="null"/> is a <em>different</em> (g) case 1 —
    /// a caller that composed no engine — and reads as such on the report.
    /// </param>
    /// <returns>The evaluator, ready for every sheet's collection.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="workbook"/> or <paramref name="governor"/> is null.
    /// </exception>
    /// <remarks>
    /// <b>Composing asks the engine nothing.</b> FS-11 §2.7 (b) creates the engine and loads the
    /// workbook on the first rule that asks, so this call is pure composition: a conversion of a
    /// workbook stating no conditional formatting reaches the native library not at all, and a
    /// cancellation during that load leaves by <see cref="Prepare"/> rather than by this method.
    /// </remarks>
    public static RecalcCfExpressionEvaluator Create(
        WorkbookModel workbook,
        DateOnly referenceDate,
        ResourceGovernor governor,
        Func<IRecalcEngine?>? engineFactory = null)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(governor);

        var hook = new SpendHook();

        return engineFactory is null
            ? Native(workbook, referenceDate, governor, hook)
            : Supplied(engineFactory, workbook, referenceDate, governor, hook);
    }

    /// <summary>
    /// The shipped composition: FS-11 §4's adapter over FS-11 §5.3's layout, or (g) case 1 with the
    /// reason the probe gives.
    /// </summary>
    /// <param name="workbook">The model, as FS-01's parse left it.</param>
    /// <param name="referenceDate">FS-04 §5.7's <b>R</b>, already resolved.</param>
    /// <param name="governor">The run's FS-12 §6 governor.</param>
    /// <param name="hook">The budget hook this evaluator will hold.</param>
    /// <returns>The evaluation, with an engine behind it or with the cause there is none.</returns>
    /// <remarks>
    /// <para><b>The options are built here and again inside
    /// <see cref="FormattingEvaluation.Create"/>, from the same three values.</b>
    /// <see cref="EvalOptions.For(DateOnly, DateSystem, ResourceLimits)"/> is a pure function of the
    /// reference date, the workbook's date system and the governor's limits, and both calls pass
    /// exactly those, so the engine is created under the options it is then evaluated under. The
    /// alternative — threading a constructed record into <see cref="FormattingEvaluation"/> — would
    /// put the run's frozen clock on the call and let a caller hand the two halves different
    /// values, which is the disagreement FS-11 §4 rule 3 has the adapter construct its way out of.
    /// </para>
    /// <para><b>The probe runs inside the source, so nothing is loaded for a workbook that never
    /// asks</b> (FS-11 §2.7 (b)). <see cref="FormattingEvaluation"/> calls it on the first rule and
    /// at most once, and owns what it returns from that instant — so there is no window here in
    /// which this method holds a native handle nothing else can release, and no
    /// <c>finally</c> guarding one. A workbook stating no conditional formatting reaches
    /// <c>rendlio_recalc_v1_create</c> not at all.</para>
    /// <para><b>The reason survives because the source can give one.</b>
    /// <see cref="NativeRecalcEngine.TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/>
    /// documents a detail on every <see langword="false"/> and documents that it never throws for
    /// any of them; <see cref="EngineSource"/>'s out parameter is what carries that detail through
    /// unchanged, rather than an exception raised for the state a fresh checkout is normally in.
    /// A missing library names the locations probed and the build that would produce one, a refused
    /// <c>create</c> names its status, and a resolver that would not install names itself. Each is
    /// something a reader can act on; "this build has no engine" was not.</para>
    /// </remarks>
    private static RecalcCfExpressionEvaluator Native(
        WorkbookModel workbook,
        DateOnly referenceDate,
        ResourceGovernor governor,
        SpendHook hook)
    {
        var options = EvalOptions.For(referenceDate, workbook.DateSystem, governor.Limits);

        return Supplied(
            (out string? unavailableDetail) =>
            {
                if (NativeRecalcEngine.TryCreate(options, out NativeRecalcEngine? created, out string? missing))
                {
                    unavailableDetail = null;
                    return created;
                }

                unavailableDetail = string.IsNullOrEmpty(missing) ? NoEngineDetail : missing;
                return null;
            },
            workbook,
            referenceDate,
            governor,
            hook);
    }

    /// <summary>The composition over a factory a caller supplied — FS-11 §2.7 (b)'s "loaded once".</summary>
    /// <param name="engineFactory">Produces the engine (FS-11 §4).</param>
    /// <param name="workbook">The model, as FS-01's parse left it.</param>
    /// <param name="referenceDate">FS-04 §5.7's <b>R</b>, already resolved.</param>
    /// <param name="governor">The run's FS-12 §6 governor.</param>
    /// <param name="hook">The budget hook this evaluator will hold.</param>
    /// <returns>The evaluator, ready for every sheet's collection.</returns>
    /// <remarks>
    /// A caller that composed its own engine has no probe to report on, so its
    /// <see langword="null"/> carries no detail and FS-11 §2.7 (g) case 1 names the absence itself
    /// — "a factory that answers <see langword="null"/> is a <em>different</em> (g) case 1", which
    /// is the reading <see cref="Create"/> documents.
    /// </remarks>
    private static RecalcCfExpressionEvaluator Supplied(
        Func<IRecalcEngine?> engineFactory,
        WorkbookModel workbook,
        DateOnly referenceDate,
        ResourceGovernor governor,
        SpendHook hook) =>
        Supplied(
            (out string? unavailableDetail) =>
            {
                unavailableDetail = null;
                return engineFactory();
            },
            workbook,
            referenceDate,
            governor,
            hook);

    /// <summary>The one composition — FS-11 §2.7 (b)'s evaluation, over whichever engine source.</summary>
    /// <param name="engineSource">Produces the engine on the first ask, or says why there is none.</param>
    /// <param name="workbook">The model, as FS-01's parse left it.</param>
    /// <param name="referenceDate">FS-04 §5.7's <b>R</b>, already resolved.</param>
    /// <param name="governor">The run's FS-12 §6 governor.</param>
    /// <param name="hook">The budget hook this evaluator will hold.</param>
    /// <returns>The evaluator, ready for every sheet's collection.</returns>
    /// <remarks>
    /// The hook is built before the evaluation because <see cref="FormattingEvaluation"/> takes one
    /// per instance, and it is filled per call because FS-04 §8's meter is per sheet — see this
    /// type's remarks.
    /// </remarks>
    private static RecalcCfExpressionEvaluator Supplied(
        EngineSource engineSource,
        WorkbookModel workbook,
        DateOnly referenceDate,
        ResourceGovernor governor,
        SpendHook hook) =>
        new(
            FormattingEvaluation.Create(
                engineSource,
                workbook,
                referenceDate,
                workbook.DateSystem,
                RecalcProfile.Published,
                governor,
                hook.Spend),
            hook);

    /// <inheritdoc />
    /// <remarks>
    /// One handle per rule, carrying FS-11 §2.7's own — so a rule stating two computed operands or
    /// three <c>formula</c> thresholds is one rule in every field of (h)'s
    /// <c>expressionEvaluator</c> object, however many of its formulas are prepared through it.
    /// </remarks>
    public CfExpressionAsk Rule(int sheetIndex, CellRef origin)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return new Ask(this, _evaluation.Rule(sheetIndex, origin));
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
        CfExpressionAsk rule,
        string formulaText,
        out CfExpressionRefusal? refusal)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(formulaText);

        Ask ask = Mine(rule);

        PreparedRuleExpression? prepared = _evaluation.Prepare(
            ask.Recalc,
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
        return new Expression(ask, formulaText, prepared);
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
        CancellationToken cancellationToken,
        out CfExpressionRefusal? ruleRefusal)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(spend);

        if (expression is not Expression mine || !ReferenceEquals(mine.Evaluator, this))
        {
            throw new ArgumentException(
                "The prepared expression did not come from this evaluator, so there is no parse here "
                + "to evaluate it against (FS-11 §4: EngineAst is the engine's own).",
                nameof(expression));
        }

        _hook.Current = spend;
        try
        {
            ExpressionEvaluation evaluation = _evaluation.Evaluate(mine.Recalc, cells, cancellationToken);

            // The same mapping EvaluateAt makes, off the same record, and it is what tells a fault
            // apart from §8's budget cutting the list short: both answer for fewer cells than were
            // asked about, and FS-04 owes them different records. `FormattingEvaluation.Evaluate`
            // keeps nothing on a fault, so `Values` is empty here whenever this is non-null.
            ruleRefusal = evaluation.Refusal is { } cause
                ? new CfExpressionRefusal(cause.Reason, cause.BelongsToTheWholeRule)
                : null;

            return evaluation.Values;
        }
        finally
        {
            _hook.Current = null;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// <para><b>The hook is left alone.</b> FS-11 §2.7 (f) makes FS-03 §4.2(d)'s sweep a caller of
    /// FS-04 §8's third cap in its own right, charged at the cell by that caller, so this ask must
    /// not reach the sheet meter a second time — and <see cref="FormattingEvaluation.EvaluateAt"/>
    /// asks for no units, which is what makes leaving <see cref="SpendHook.Current"/> null correct
    /// rather than merely harmless.</para>
    /// <para><b>No token.</b> FS-12 §9's stop reaches this implementation through the run's own
    /// governor, which <see cref="FormattingEvaluation"/> checkpoints for every ask; a token threaded
    /// through FS-04's matchers would be the same stop asked for twice.</para>
    /// </remarks>
    public CellValue? EvaluateAt(
        CfPreparedExpression expression,
        CellRef cell,
        out CfExpressionRefusal? ruleRefusal)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(expression);

        if (expression is not Expression mine || !ReferenceEquals(mine.Evaluator, this))
        {
            throw new ArgumentException(
                "The prepared expression did not come from this evaluator, so there is no parse here "
                + "to evaluate it against (FS-11 §4: EngineAst is the engine's own).",
                nameof(expression));
        }

        ExpressionAnswer answer = _evaluation.EvaluateAt(mine.Recalc, cell, CancellationToken.None);

        // FS-11 §2.7 (g) case 2: "the adapter constructs the refusal with the fault detail as the
        // cause". Mapped exactly as Prepare maps a preflight refusal — the same two properties of
        // the same record — because FS-04 §5.11 spends both on W2502's {reason}, and a rule refused
        // for an engine fault is owed the naming a rule refused at preflight gets. The record
        // answers BelongsToTheWholeRule for an EngineFault, which is what (g) case 2 makes one: "a
        // fact about the rule rather than about the cells it was asked about".
        ruleRefusal = answer.Refusal is { } cause
            ? new CfExpressionRefusal(cause.Reason, cause.BelongsToTheWholeRule)
            : null;

        return answer.Value;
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

    /// <summary>This evaluator's own handle, or a throw naming which of the two sides is at fault.</summary>
    private Ask Mine(CfExpressionAsk rule) =>
        rule is Ask mine && ReferenceEquals(mine.Evaluator, this)
            ? mine
            : throw new ArgumentException(
                "The rule handle did not come from this evaluator, so counting its formulas here "
                + "would split one rule across two reports (FS-11 §2.7 (h) rule 3).",
                nameof(rule));

    /// <summary>
    /// One rule's handle: FS-04's, with FS-11 §2.7's beside it.
    /// </summary>
    /// <remarks>
    /// The state rides on the handle rather than in a map this evaluator keys by it. A map would
    /// hold one live entry per rule of every sheet of the conversion and never drop one — the
    /// evaluation outlives layout — so a workbook near FS-04 §8's 65 536-rule cap would pay for a
    /// table nothing reads after its sheet is done. Carried here it is collected with the rule.
    /// </remarks>
    private sealed class Ask(RecalcCfExpressionEvaluator evaluator, PreparedRule recalc)
        : CfExpressionAsk(recalc.SheetIndex, recalc.Origin)
    {
        /// <summary>The evaluator that opened it — what makes a foreign handle detectable.</summary>
        internal RecalcCfExpressionEvaluator Evaluator { get; } = evaluator;

        /// <summary>FS-11 §2.7 (h) rule 3's unit, as <see cref="FormattingEvaluation"/> counts it.</summary>
        internal PreparedRule Recalc { get; } = recalc;
    }

    /// <summary>One prepared formula: FS-04's token, with the engine's parse behind it.</summary>
    private sealed class Expression(Ask ask, string formulaText, PreparedRuleExpression recalc)
        : CfPreparedExpression(ask, formulaText)
    {
        /// <summary>The evaluator that prepared it.</summary>
        internal RecalcCfExpressionEvaluator Evaluator => ask.Evaluator;

        /// <summary>FS-11 §4's parse, bound to this evaluation's workbook handle.</summary>
        internal PreparedRuleExpression Recalc { get; } = recalc;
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
