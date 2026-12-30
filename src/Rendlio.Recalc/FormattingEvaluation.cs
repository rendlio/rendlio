using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc;

/// <summary>
/// Which of FS-11 §2.7 (h) rule 3's four buckets a rule that needed the engine landed in. One
/// each, none in two, and between them they are exactly the rules that needed the engine.
/// </summary>
public enum ExpressionDisposition
{
    /// <summary>The engine returned a value at <b>every</b> cell the rule covers.</summary>
    /// <remarks>
    /// Coverage is <em>evaluation</em> and not paint: a CF rule formats a cell only where its
    /// expression is TRUE, so a rule highlighting two cells in seven — or none at all — is
    /// <c>evaluated</c>. Whether a value made the rule match is FS-04's question and moves nothing
    /// here.
    /// </remarks>
    Evaluated,

    /// <summary>
    /// FS-04 §8's evaluation budget cut the rule <b>mid-sheet</b> — a value at some of its cells
    /// and not the rest. What returned is kept, because §8 keeps what a cut rule already produced.
    /// </summary>
    Partial,

    /// <summary>
    /// FS-11 §2.7 refused the rule — (c)'s nine preflight rows and (g)'s two engine-failure cases,
    /// a closed list and nothing else.
    /// </summary>
    Refused,

    /// <summary>
    /// FS-04 §8's budget cut the rule <b>before</b> the engine was asked for any cell of it. FS-04
    /// reports it under W2512 with status <c>skipped</c>; it is never a refusal — a different code,
    /// a different status and a different word.
    /// </summary>
    Skipped,
}

/// <summary>
/// What one rule's evaluation produced (FS-11 §2.7 (b), (f), (g)).
/// </summary>
/// <param name="Values">
/// The values, positional against the <em>first</em> <c>Values.Count</c> cells of the list handed
/// to <see cref="FormattingEvaluation.Evaluate"/>. Shorter than that list only when
/// <paramref name="Disposition"/> is <see cref="ExpressionDisposition.Partial"/>, and empty for
/// <see cref="ExpressionDisposition.Skipped"/> and <see cref="ExpressionDisposition.Refused"/>.
/// </param>
/// <param name="Refusal">
/// Why the rule was refused, when <paramref name="Disposition"/> is
/// <see cref="ExpressionDisposition.Refused"/>; <see langword="null"/> otherwise. A budget cut is
/// not a refusal and never carries one.
/// </param>
/// <param name="Disposition">Which of (h) rule 3's four buckets this rule landed in.</param>
public sealed record ExpressionEvaluation(
    IReadOnlyList<CellValue> Values,
    ExpressionRefusal? Refusal,
    ExpressionDisposition Disposition);

/// <summary>
/// What one <see cref="FormattingEvaluation.EvaluateAt"/> ask produced: a value for one cell, or the
/// refusal an engine fault put on the rule.
/// </summary>
/// <param name="Value">
/// The value, or <see langword="null"/> where the engine could not answer. FS-04 §5.11 makes a cell
/// with no value one the rule does not match.
/// </param>
/// <param name="Refusal">
/// FS-11 §2.7 (g) case 2's engine fault, which refuses the <em>rule</em> — non-null exactly when the
/// rule has just been moved into <see cref="ExpressionDisposition.Refused"/> and the caller must stop
/// painting every cell of it, the ones it already answered for included.
/// </param>
/// <remarks>
/// <b>There is no disposition on this record, and that is its subject.</b> (h) rule 3 measures all
/// four buckets over <em>evaluation coverage</em> — "the cells of a rule's applied range the run
/// renders, which is (b)'s cell list for it" — and this ask is not over that list: see
/// <see cref="FormattingEvaluation.EvaluateAt"/>. A refusal is the one disposition a single cell can
/// establish, because (g) case 2 makes a fault a fact about the rule rather than about a cell.
/// </remarks>
public readonly record struct ExpressionAnswer(CellValue? Value, ExpressionRefusal? Refusal);

/// <summary>
/// One <em>rule</em>'s ask of the engine — the unit FS-11 §2.7 (h) rule 3's counts are defined over.
/// </summary>
/// <remarks>
/// <para><b>Why the rule and not the formula.</b> (h) rule 3 makes <c>prepared</c> "the rules the
/// engine was asked to prepare" and the other four "dispositions of a rule, one each and none in
/// two", so that <c>evaluated + partial + refused + skipped</c> is "the rules that needed the
/// engine, <b>exactly</b>". A CF rule may state more than one formula — FS-04 §5.1's
/// <c>between</c> states two computed operands and §4's colour scale up to three <c>formula</c>
/// thresholds — so a count taken per <see cref="FormattingEvaluation.Prepare"/> call would charge
/// one rule up to five times and (h)'s identity would be false. Every formula of one rule is asked
/// through one of these, and the counts move once per rule.</para>
/// <para><b>What decides the rule's bucket when its formulas disagree.</b> A refusal anywhere takes
/// the rule (FS-04 §5.11 and §5.1 both refuse the whole rule for one unevaluable formula), so
/// <see cref="ExpressionDisposition.Refused"/> wins over everything. Otherwise a rule some of whose
/// cells got a value and some of which did not is
/// <see cref="ExpressionDisposition.Partial"/> — which covers a mid-sheet budget cut and also the
/// case where one operand of a pair was answered and the other was not. All answered is
/// <see cref="ExpressionDisposition.Evaluated"/>; none is
/// <see cref="ExpressionDisposition.Skipped"/>.</para>
/// <para><b>Produced only by <see cref="FormattingEvaluation.Rule"/></b> and usable only with the
/// instance that produced it. It holds the rule's running bookkeeping, so the counts need no map
/// keyed by rule and nothing grows with the number of rules in the workbook.</para>
/// </remarks>
public sealed class PreparedRule
{
    internal PreparedRule(FormattingEvaluation owner, int sheetIndex, CellRef origin)
    {
        Owner = owner;
        SheetIndex = sheetIndex;
        Origin = origin;
    }

    /// <summary>The sheet the rule is on, indexing <see cref="WorkbookModel.Sheets"/>.</summary>
    public int SheetIndex { get; }

    /// <summary>
    /// The rule's anchor — FS-04 §5.1's, the top-left cell of the ranges in <c>sqref</c>.
    /// Every cell handed to <see cref="FormattingEvaluation.Evaluate"/> is a Δ from this.
    /// </summary>
    public CellRef Origin { get; }

    /// <summary>Which bucket the rule is counted in right now, or null before anything decided one.</summary>
    public ExpressionDisposition? Disposition { get; internal set; }

    internal FormattingEvaluation Owner { get; }

    /// <summary>Whether the engine has been asked anything about this rule — (h) rule 1's "ask".</summary>
    internal bool Needed { get; set; }

    /// <summary>Whether <c>PrepareExpression</c> returned for at least one of its formulas.</summary>
    internal bool Prepared { get; set; }

    /// <summary>Whether FS-11 §2.7 refused one of its formulas — (c)'s rows and (g)'s cases.</summary>
    internal bool AnyRefused { get; set; }

    /// <summary>Whether an evaluation answered every cell it was asked about.</summary>
    internal bool AnyWhole { get; set; }

    /// <summary>Whether an evaluation answered some of its cells and not the rest.</summary>
    internal bool AnyPartial { get; set; }

    /// <summary>Whether an evaluation answered none of its cells.</summary>
    internal bool AnyNone { get; set; }

    /// <summary>The bucket the flags above add up to, or null when none of them is set.</summary>
    internal ExpressionDisposition? Decided =>
        AnyRefused ? ExpressionDisposition.Refused
        : AnyPartial || (AnyWhole && AnyNone) ? ExpressionDisposition.Partial
        : AnyWhole ? ExpressionDisposition.Evaluated
        : AnyNone ? ExpressionDisposition.Skipped
        : null;
}

/// <summary>
/// One formatting expression the engine accepted, ready to be evaluated at the cells of its rule
/// (FS-11 §2.7 (b)).
/// </summary>
/// <remarks>
/// Produced only by <see cref="FormattingEvaluation.Prepare"/> and usable only with the instance
/// that produced it: the engine's own parse rides on
/// <see cref="PreparedExpression.EngineAst"/> and belongs to that engine's workbook handle.
/// </remarks>
public sealed class PreparedRuleExpression
{
    internal PreparedRuleExpression(PreparedRule rule, string formulaText, PreparedExpression prepared)
    {
        Rule = rule;
        FormulaText = formulaText;
        Prepared = prepared;
    }

    /// <summary>The rule this formula belongs to — (h) rule 3's unit.</summary>
    public PreparedRule Rule { get; }

    /// <summary>The sheet the rule is on, indexing <see cref="WorkbookModel.Sheets"/>.</summary>
    public int SheetIndex => Rule.SheetIndex;

    /// <summary>
    /// The rule's anchor — FS-04 §5.1's, the top-left cell of the ranges in <c>sqref</c>.
    /// Every cell handed to <see cref="FormattingEvaluation.Evaluate"/> is a Δ from this.
    /// </summary>
    public CellRef Origin => Rule.Origin;

    /// <summary>The expression, verbatim from the file.</summary>
    public string FormulaText { get; }

    /// <summary>The engine's analysis, refusal-free.</summary>
    public PreparedExpression Prepared { get; }

    /// <summary>Every function the expression uses — the list FS-11 §2.7 (c) rows 1 and 2 read.</summary>
    public IReadOnlyList<string> Functions => Prepared.Functions;

    /// <summary>Every defined name the expression reads (FS-01 owns the model that resolves them).</summary>
    public IReadOnlyList<string> NamesReferenced => Prepared.NamesReferenced;

    /// <summary>
    /// Where the expression's relative references reach — what FS-11 §2.7 (c) row 9 is decided
    /// from, together with the rule's own <c>sqref</c>.
    /// </summary>
    public RelativeExtent RelativeExtent => Prepared.RelativeExtent;

    internal FormattingEvaluation Owner => Rule.Owner;
}

/// <summary>
/// FS-11 §2.7's formatting evaluation: the one class of formula off mode evaluates — the
/// expressions that decide <b>formatting</b> — obtained from the external engine against the
/// workbook's own cached values.
/// </summary>
/// <remarks>
/// <para><b>No cell value is recalculated, substituted or re-cached.</b> What this produces is a
/// boolean or a scalar FS-04 consumes to decide whether a rule matches a cell and what threshold it
/// draws at. <c>formulas.recalcMode</c> stays <c>"off"</c> and the model is never written to.</para>
/// <para><b>One instance per conversion, prepared per rule, evaluated per rule.</b> One engine and
/// one workbook handle, <b>created on the first rule that asks</b> and never before (FS-11 §2.7
/// (b)): a workbook stating no conditional formatting prepares no rule, and composing eagerly would
/// load the library and marshal the whole model across the C ABI for a conversion that never asks a
/// question. Then <see cref="Rule"/> once per rule and <see cref="Prepare"/> once per
/// formula of it, at collection — which is where FS-04 §7 prepares every formula the sheet will
/// evaluate and where it raises W2502 for the ones it refuses — and then <see cref="Evaluate"/> with
/// every rendered cell of the rule's applied range, batched internally so the adapter crosses the
/// ABI once per batch rather than once per cell.</para>
/// <para><b>The rule is the unit every count in (h) is taken over, and <see cref="PreparedRule"/> is
/// what carries it.</b> A CF rule may state several formulas — FS-04 §5.1's <c>between</c> two
/// computed operands, §4's colour scale up to three <c>formula</c> thresholds — and (h) rule 3 makes
/// the four dispositions "dispositions of a rule, one each and none in two". So a rule's formulas
/// are prepared through one handle, and there is deliberately no overload that takes a sheet index
/// and an origin instead: one that opened a handle of its own would make the per-formula count the
/// convenient one to write, which is the shape (h) rule 3's identity is false under.</para>
/// <para><b>Call <see cref="Evaluate"/> for every rule <see cref="Prepare"/> accepted</b>, even
/// where the sheet's budget is already spent: that is how a rule reaches (h) rule 3's
/// <see cref="ExpressionDisposition.Skipped"/> bucket rather than falling out of the counts
/// altogether, and the four buckets are a partition of the rules that needed the engine only if it
/// holds.</para>
/// <para><b><see cref="EvaluateAt"/> is the other ask, and it is not that one.</b> A
/// caller that asks about one cell has no coverage list to hand over; (h) rule 3 measures every
/// disposition over that list, so that ask answers a value and posts nothing. A caller with a coverage list must not
/// reach the engine through it, and a caller without one must not reach <see cref="Evaluate"/> with
/// a one-cell list, which would read as a rule answered at every cell it covers.</para>
/// <para><b>The report feed is <see cref="ExpressionEvaluator"/></b>, FS-11 §2.7 (h)'s optional
/// <c>formulas.expressionEvaluator</c> object. There is nothing for this class to write to a
/// <c>ReportBuilder</c>: FS-11's warning table states that "no W6xxx row is minted for §2.7's
/// per-rule refusal, and that is deliberate" — the refusal is a statement about a rule that did not
/// run, which is FS-04's subject and carries FS-04's code, cadence and feature occurrence. So a
/// refusal is <em>returned</em> to FS-04 rather than reported from here, and the run's summary
/// travels on the report envelope.</para>
/// <para><b>Determinism.</b> Nothing in this path reads a clock, a locale or an RNG: the reference
/// date arrives already resolved as an input (FS-04 §5.7's R, FS-00 §3 R4), the preflight refuses
/// every function that could observe the host, and FS-11 §5.4 compiles those capabilities out of
/// the engine. Two runs over identical input bytes and identical options produce identical values.
/// </para>
/// </remarks>
public sealed class FormattingEvaluation : IDisposable
{
    /// <summary>
    /// How many (rule, cell) pairs one request to the engine carries.
    /// </summary>
    /// <remarks>
    /// <para><b>1,024, and the number is a trade between two costs FS-11 already prices.</b> Upward:
    /// ADR-019's second reason for a batching entry point is that crossing the C ABI per cell is
    /// what makes a per-cell design unaffordable, and the marshalling cost per crossing is
    /// amortised over the batch — so a batch of one is the shape the entry point exists to avoid.
    /// Downward: FS-11 §2.7 (f) puts the FS-12 §8 watchdog and §9 cancellation checkpoints
    /// <em>between</em> batches, so the batch size is also the granularity at which a run can be
    /// stopped, and the whole batch's results are held in memory before any of them is used.</para>
    /// <para>1,024 sits between the two checkpoint intervals FS-12's own governor already uses for
    /// the same reason — <see cref="ResourceGovernor.RowCheckpointInterval"/> at 1,000 and
    /// <see cref="ResourceGovernor.XmlNodeCheckpointInterval"/> at 10,000 — and nearer the smaller,
    /// because a cell evaluation is heavier than an XML node and the values are retained rather
    /// than consumed. It is not a measured optimum and does not claim to be: no shim exists to
    /// measure against yet, and the value has no effect on any result — only on how often the run
    /// can be interrupted and how much is held at once.</para>
    /// </remarks>
    public const int BatchSize = 1024;

    /// <summary>
    /// FS-11 §3.2's formula-text maximum, checked here per FS-11 §2.7 (c) row 8.
    /// </summary>
    /// <remarks>
    /// The one third of row 8 Rendlio measures. A character count is a linear scan and not a
    /// grammar, so it costs nothing and breaches nothing — where §1 constraint 1 forbids Rendlio a
    /// parser, it does not forbid it a <c>Length</c>. Nesting depth and arguments per function are
    /// the engine's to report, because both need the parse this side must not have.
    /// </remarks>
    public const int MaxFormulaTextLength = 8_192;

    private readonly RecalcProfile? _profile;
    private readonly IReadOnlySet<string> _formattingScope;
    private readonly EvalOptions? _options;
    private readonly ResourceGovernor? _governor;
    private readonly Func<int, bool>? _spend;
    private readonly int _sheetCount;

    private EngineSource? _engineSource;
    private WorkbookModel? _model;
    private IRecalcEngine? _engine;
    private IWorkbookHandle? _workbook;
    private ExpressionRefusal? _engineFailure;
    private bool _loaded;
    private bool _loadCancelled;

    private int _needed;
    private int _prepared;
    private int _evaluated;
    private int _partial;
    private int _refused;
    private int _skipped;
    private bool _disposed;

    private FormattingEvaluation(
        EngineSource? engineSource,
        WorkbookModel? model,
        RecalcProfile? profile,
        EvalOptions? options,
        ResourceGovernor? governor,
        Func<int, bool>? spend,
        ExpressionRefusal? engineFailure,
        int sheetCount)
    {
        _engineSource = engineSource;
        _model = model;
        _profile = profile;
        _formattingScope = profile?.FunctionsInScope(RecalcProfile.FormattingScope)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _options = options;
        _governor = governor;
        _spend = spend;
        _engineFailure = engineFailure;
        _sheetCount = sheetCount;

        // Nothing left to attempt where no source was handed in — FS-11 §2.7 (g) case 1's own
        // factory, which already carries its cause.
        _loaded = engineSource is null;
    }

    /// <summary>The engine's identity, or <see langword="null"/> in FS-11 §2.7 (g) case 1.</summary>
    /// <remarks>
    /// <para><see langword="null"/> marks the one state in which <b>no handle was ever produced</b> —
    /// not "the engine failed", which is a different and much larger set. A <c>load_workbook</c>
    /// fault that takes out every rule still has an identity and reports it (h rule 2).</para>
    /// <para><b>Also <see langword="null"/> before the first <see cref="Prepare"/>, which is the
    /// deferred load's one visible edge.</b> FS-11 §2.7 (b) creates the engine on the first ask, so
    /// until a rule has asked there is no handle to have an identity — and the field this feeds,
    /// <see cref="ExpressionEvaluator"/>, is itself absent until then under (h) rule 1. The two
    /// conditions are the same condition, so no report can observe the gap.</para>
    /// <para>Read once, when the engine is created: (h) rule 2 turns on whether a handle was ever
    /// produced, and asking the engine again later could answer differently for a run whose report
    /// has to be one run's record.</para>
    /// </remarks>
    public EngineInfo? EngineIdentity { get; private set; }

    /// <summary>
    /// FS-11 §2.7 (h)'s <c>formulas.expressionEvaluator</c> object, or <see langword="null"/> when
    /// no rule ever needed the engine.
    /// </summary>
    /// <remarks>
    /// <para>(h) rule 1: "the object is present whenever the engine was <em>asked</em> for
    /// something, and an ask that failed at load is still an ask. It is absent only when no rule
    /// needed it, so a workbook with no expression formatting produces the report it produces
    /// today, byte for byte." Absence therefore means "no rule needed the engine", never "no
    /// engine": (g) case 1 is present-with-nulls.</para>
    /// <para>The caller folds it into the envelope's formula block —
    /// <c>formulas with { ExpressionEvaluator = evaluation.ExpressionEvaluator }</c> — which is
    /// also what moves the emitted <c>schemaVersion</c> to <c>1.2</c> for that report (FS-09 §2
    /// rule 3).</para>
    /// </remarks>
    public ExpressionEvaluatorReport? ExpressionEvaluator => _needed == 0
        ? null
        : new ExpressionEvaluatorReport(
            EngineIdentity?.Name,
            EngineIdentity?.Version,
            _prepared,
            _evaluated,
            _partial,
            _refused,
            _skipped);

    /// <summary>
    /// Composes the evaluation for one conversion. The engine is created and the workbook loaded on
    /// the <b>first rule that asks</b> (FS-11 §2.7 (b)), not here.
    /// </summary>
    /// <param name="engineSource">
    /// Produces the engine, on the first <see cref="Prepare"/> and at most once. May throw or
    /// answer <see langword="null"/> when the native library is absent, which is (g) <b>case 1</b>.
    /// </param>
    /// <param name="workbook">The model, as FS-01's parse left it.</param>
    /// <param name="referenceDate">
    /// <b>R</b>, FS-04 §5.7's precedence already resolved — the <c>CfEvaluationContext</c>'s date.
    /// </param>
    /// <param name="dateSystem">
    /// The workbook's date system — the <c>CfEvaluationContext</c>'s, which must be the model's.
    /// </param>
    /// <param name="profile">The published profile, normally <see cref="RecalcProfile.Published"/>.</param>
    /// <param name="governor">
    /// The run's FS-12 §6 governor. It carries the resolved <see cref="ResourceLimits"/>, the run's
    /// deadline and the linked cancellation token, so taking it is taking the limits — a separate
    /// limits argument beside it could disagree with the deadline actually being enforced.
    /// </param>
    /// <param name="spend">FS-11 §2.7 (f)'s budget hook — see <see cref="Evaluate"/>.</param>
    /// <returns>The evaluation, ready for the first rule to ask.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="dateSystem"/> is not the model's — two date systems for one workbook shift
    /// every serial the engine compares against by 1,462 days.
    /// </exception>
    /// <remarks>
    /// <para><b>This method asks the engine nothing, and that is FS-11 §2.7 (b)'s "on the first
    /// rule that needs it".</b> A workbook stating no conditional formatting prepares no rule, so
    /// composing here would load a ~37 MB library and marshal the entire model across the C ABI for
    /// a conversion that never asks a question — and (h) rule 1 makes the report silent about it,
    /// because <see cref="ExpressionEvaluator"/> is absent when no rule needed the engine. MEASURED
    /// on a 223-page, 2 MB workbook with no conditional formatting of any kind: +417 ms of wall
    /// clock and +16.7 MB of peak working set, ~17% of the conversion, spent on nothing.</para>
    /// <para><b>Both of (g)'s shapes are unchanged, only later.</b> The engine source's failure or
    /// <see langword="null"/> is case 1 and the <c>LoadWorkbook</c> fault is case 2, decided on the
    /// first <see cref="Prepare"/> and then held for every rule after it — so a run's report is the
    /// same bytes it was when the load happened here, including the cause text. What moved is when
    /// the work is done, never what it concludes.</para>
    /// <para><b>A <c>LoadWorkbook</c> fault is (g) case 2, not case 1</b>, and the difference is
    /// deliberate: <c>load_workbook</c> is handed an engine handle the source already returned, so
    /// the engine is loaded, running and nameable, and emitting nulls for it would tell every
    /// consumer that the library never loaded — about a run whose engine is sitting right there.
    /// What records the failure is <c>prepared: 0</c>.</para>
    /// </remarks>
    public static FormattingEvaluation Create(
        EngineSource engineSource,
        WorkbookModel workbook,
        DateOnly referenceDate,
        DateSystem dateSystem,
        RecalcProfile profile,
        ResourceGovernor governor,
        Func<int, bool> spend)
    {
        ArgumentNullException.ThrowIfNull(engineSource);
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(spend);

        if (dateSystem != workbook.DateSystem)
        {
            throw new ArgumentException(
                "The date system handed in is not the one the model carries, and FS-01 §4.4's two "
                + "epochs are 1,462 days apart — a serial computed under the wrong one compares "
                + "against a date just over four years away. Pass the CfEvaluationContext's value, "
                + "which is the model's.",
                nameof(dateSystem));
        }

        // EvalOptions is built here rather than at the first ask, deliberately: it is a pure
        // function of three values the caller has already resolved, so building it now is free and
        // keeps the date-system disagreement above an argument error on the composing call rather
        // than a fault raised somewhere inside a sheet's collection.
        return new FormattingEvaluation(
            engineSource,
            workbook,
            profile,
            EvalOptions.For(referenceDate, dateSystem, governor.Limits),
            governor,
            spend,
            engineFailure: null,
            workbook.Sheets.Count);
    }

    /// <summary>
    /// FS-11 §2.7 (g) <b>case 1</b>: no engine instance was ever produced, so every rule that needs
    /// one is refused and the conversion continues.
    /// </summary>
    /// <param name="detail">Why no engine exists — the load or initialisation failure.</param>
    /// <returns>An evaluation that refuses every <see cref="Prepare"/> and reports null identity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="detail"/> is null.</exception>
    /// <remarks>
    /// <b>Not an exit 5, and not a W6107.</b> FS-11 §3.7's exit 5 is right for strict-v1 because
    /// that run was asked to produce recalculated values and cannot; here the run was asked to
    /// render a workbook, and the cached-value rendering of everything other than those rules is
    /// still faithful. W6107's row is narrowed rather than reused: in formatting evaluation the
    /// same failure is reported through FS-04's refusal path, and the run continues.
    /// </remarks>
    public static FormattingEvaluation Unavailable(string detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        // No source, no model, no profile, no options, no governor and no budget hook: every one of
        // them is read on a path this state cannot reach. Prepare refuses before it looks at any of
        // them, so no PreparedRuleExpression this instance owns can exist and Evaluate is
        // unreachable. Naming a reference date here to fill EvalOptions would put a date on the
        // record that no run resolved, which is the one thing FS-11 §2.7 (d) is written to prevent.
        return new FormattingEvaluation(
            engineSource: null,
            model: null,
            profile: null,
            options: null,
            governor: null,
            spend: null,
            NoEngine(detail),
            sheetCount: 0);
    }

    /// <summary>
    /// Opens one rule's ask — the unit FS-11 §2.7 (h) rule 3's four counts are defined over.
    /// </summary>
    /// <param name="sheetIndex">The sheet the rule is on, indexing <see cref="WorkbookModel.Sheets"/>.</param>
    /// <param name="origin">
    /// The rule's anchor — FS-04 §5.1's, the top-left cell of the ranges in <c>sqref</c>.
    /// </param>
    /// <returns>The handle every formula of that rule is prepared through.</returns>
    /// <exception cref="ObjectDisposedException">This evaluation has been disposed.</exception>
    /// <remarks>
    /// Opening one asks nothing and counts nothing: the ask (h) rule 1 records is the first
    /// <see cref="Prepare"/> call on it. What the handle does is carry the rule's identity across
    /// the several formulas one rule can state, so a two-operand <c>cellIs</c> rule counts as one
    /// rule in every one of (h)'s fields.
    /// </remarks>
    public PreparedRule Rule(int sheetIndex, CellRef origin)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return new PreparedRule(this, sheetIndex, origin);
    }

    /// <summary>
    /// FS-11 §2.7 (c)'s preflight, for one formula of one rule: the engine's analysis of it, checked
    /// against the published profile.
    /// </summary>
    /// <param name="rule">The rule's handle, from <see cref="Rule"/>.</param>
    /// <param name="formulaText">The expression, verbatim from the file.</param>
    /// <param name="refusal">
    /// Why the rule was refused, when the return is <see langword="null"/>; <see langword="null"/>
    /// when it is not.
    /// </param>
    /// <returns>The prepared expression, or <see langword="null"/> when the rule is refused.</returns>
    /// <exception cref="ArgumentNullException">Either reference argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="rule"/> came from another evaluation.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The rule's sheet index names no sheet.</exception>
    /// <exception cref="ObjectDisposedException">This evaluation has been disposed.</exception>
    /// <exception cref="OperationCanceledException">
    /// The run was cancelled while this conversion's engine was being created or its workbook
    /// loaded (FS-12 §9) — which FS-11 §2.7 (b) puts on the first rule that asks. It is the one
    /// failure of that load that is <b>not</b> turned into one of (g)'s shapes: those refuse the
    /// rule and let the conversion finish, which is the opposite of what a stopped run must do. Any
    /// engine and handle already produced are released before this leaves the method.
    /// </exception>
    /// <remarks>
    /// <para><b>Refuses the rule, never the conversion and never another rule.</b> That is the
    /// deliberate contrast with FS-11 §3.3, where one violation anywhere in the closure refuses the
    /// whole workbook: here nothing is substituted, so a refused rule costs exactly its own
    /// formatting and the page is otherwise faithful. It refuses the <em>rule</em> and not the
    /// formula, which is why the handle records it however many of the rule's other formulas
    /// prepared cleanly — FS-04 §5.11 and §5.1 both take the whole rule for one unevaluable
    /// formula.</para>
    /// <para><b>Order of the checks, and why.</b> The engine is asked first, because "the rules the
    /// engine was asked to prepare" is what (h)'s <c>prepared</c> counts and a Rendlio-side refusal
    /// taken ahead of the call would leave a rule in none of (h) rule 3's buckets. Then the
    /// engine's own refusal (rows 3–8) is passed through unchanged; then the length half of row 8;
    /// then FS-11 §3.4's excluded-by-design list, and only then the scope. §3.4 before the scope
    /// because a function on that list is outside every profile <em>by definition</em> and can
    /// never be added to v1.x, so reporting it as merely outside the scope would publish a cause
    /// that implies a certification could fix it — and row 1 taken first would leave row 2 with no
    /// reachable case at all. <b>That precedence is not stated by either module</b>: FS-04 §5.11's
    /// worked example spells <c>INDIRECT</c> with the scope wording while <c>INDIRECT</c> sits on
    /// §3.4's list, and FS-11 §5.2's sentence settles which <em>side</em> decides the kind rather
    /// than which of two matching rows wins. It is filed as FS-11 <b>OPEN-16</b> with this reading
    /// as its documented fallback, and what a run reports for a §3.4 function moves with that
    /// row.</para>
    /// </remarks>
    public PreparedRuleExpression? Prepare(
        PreparedRule rule,
        string formulaText,
        out ExpressionRefusal? refusal)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(formulaText);

        if (!ReferenceEquals(rule.Owner, this))
        {
            throw new ArgumentException(
                "The rule handle was opened by another evaluation, so counting its formulas here "
                + "would split one rule across two reports (FS-11 §2.7 (h) rule 3).",
                nameof(rule));
        }

        int sheetIndex = rule.SheetIndex;
        CellRef origin = rule.Origin;

        // FS-11 §2.7 (b)'s load, on the first rule that asks, and BEFORE the ask is counted. Both
        // of (g)'s failures return from it, so an ask that failed at load is still counted below —
        // which is (h) rule 1's own sentence. The one thing that leaves by an exception is FS-12
        // §9's cancellation, and a run that stopped has no report for the ask to appear in.
        EnsureEngine();

        if (!rule.Needed)
        {
            rule.Needed = true;
            _needed++;
        }

        if (_engineFailure is not null)
        {
            // (g)'s two cases: no handle at all, or a workbook that never loaded. Either way the
            // adapter constructs the refusal, because PrepareExpression is not reachable. The
            // sheet index is not range-checked here: case 1 holds no model to check it against,
            // and refusing the rule is the answer whatever sheet it sits on.
            return Refuse(rule, _engineFailure, out refusal);
        }

        IRecalcEngine engine = _engine ?? throw Unreachable(nameof(_engine));
        IWorkbookHandle workbook = _workbook ?? throw Unreachable(nameof(_workbook));

        ArgumentOutOfRangeException.ThrowIfNegative(sheetIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sheetIndex, _sheetCount);

        PreparedExpression prepared;
        try
        {
            prepared = engine.PrepareExpression(workbook, sheetIndex, origin, formulaText);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception failure)
        {
            // (g) case 2, the per-call half: this rule only, and the pass goes on to the next.
            // Deliberately not counted in `prepared` — (h) rule 3 names "a rule whose own prepare
            // call faulted" as one of the three shapes where that count falls short.
            return Refuse(
                rule,
                new ExpressionRefusal(ExpressionRefusalKind.EngineFault, string.Empty, Describe(failure)),
                out refusal);
        }

        if (!rule.Prepared)
        {
            rule.Prepared = true;
            _prepared++;
        }

        if (prepared.Refusal is { } engineRefusal)
        {
            return Refuse(rule, engineRefusal, out refusal);
        }

        if (Contradiction(prepared) is { } contradiction)
        {
            return Refuse(
                rule,
                new ExpressionRefusal(ExpressionRefusalKind.EngineFault, string.Empty, contradiction),
                out refusal);
        }

        if (formulaText.Length > MaxFormulaTextLength)
        {
            return Refuse(
                rule,
                new ExpressionRefusal(
                    ExpressionRefusalKind.StructuralLimit,
                    string.Empty,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"formula text is {formulaText.Length} characters; the maximum is {MaxFormulaTextLength}")),
                out refusal);
        }

        if ((OutOfProfile(prepared.Functions) ?? OutOfForm(prepared.Calls)) is { } outOfProfile)
        {
            return Refuse(rule, outOfProfile, out refusal);
        }

        refusal = null;
        return new PreparedRuleExpression(rule, formulaText, prepared);
    }

    /// <summary>
    /// Evaluates one prepared rule at every cell it covers, in batches (FS-11 §2.7 (b), (f), (g)).
    /// </summary>
    /// <param name="expression">A <see cref="Prepare"/> result from <em>this</em> evaluation.</param>
    /// <param name="cells">
    /// Every cell of the rule's applied range the run renders, in the order FS-04 §7 walks them.
    /// Deliberately <b>not</b> pruned by <c>stopIfTrue</c> — the claimed set is a product of the
    /// very walk this pass runs ahead of, and FS-11 <b>OPEN-14</b> holds the measurement that would
    /// change it.
    /// </param>
    /// <param name="cancellationToken">The run's token, observed between batches.</param>
    /// <returns>The values, the refusal if the engine faulted, and the rule's disposition.</returns>
    /// <exception cref="ArgumentNullException">Either reference argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="expression"/> came from another evaluation.</exception>
    /// <exception cref="ObjectDisposedException">This evaluation has been disposed.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled (FS-12 §9).</exception>
    /// <remarks>
    /// <para><b>One unit of FS-04 §8's budget per (rule, cell) pair, charged as the batch is
    /// issued</b> (FS-11 §2.7 (f)). No new FS-12 §5 row is registered: an evaluation performed by
    /// the engine is the same work the same cap already bounds, and a second meter for it would be
    /// a second limits mechanism over one quantity. The <c>spend</c> hook is asked for a number of
    /// units and answers whether all of them were charged; this method asks for <b>one at a
    /// time</b>, which is how it learns the budget's remainder without a second member — and (f)
    /// requires that "no batch is ever issued larger than the budget's remainder, so the cap is
    /// never overspent".</para>
    /// <para><b>A budget cut keeps what returned; a fault keeps nothing.</b> §8's own reading of a
    /// cut rule is that it "ran for the cells before the breach and not for the cells after", so
    /// the answered batches are applied and the disposition is
    /// <see cref="ExpressionDisposition.Partial"/>. A rule's batches are a <em>unit</em> against a
    /// fault ((g) case 2), so a fault on the second batch of three refuses the whole rule and
    /// paints none of its cells — the first batch's answers included. Half a painted range reads as
    /// a rendering defect rather than as a refusal.</para>
    /// <para><b>Checkpoints are between batches</b>, which is the granularity FS-11 §4's rule
    /// requires of every adapter call: the token first, then the run's FS-12 §6 governor — host
    /// cancellation, wall-clock deadline, memory.</para>
    /// </remarks>
    public ExpressionEvaluation Evaluate(
        PreparedRuleExpression expression,
        IReadOnlyList<CellRef> cells,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(cells);

        if (!ReferenceEquals(expression.Owner, this))
        {
            throw new ArgumentException(
                "The prepared expression carries another engine's parse (FS-11 §4: EngineAst is the "
                + "engine's own), so evaluating it here would hand one engine's AST to another.",
                nameof(expression));
        }

        // Every one of these is non-null wherever a PreparedRuleExpression owned by this instance
        // exists, which the check above has just established: FS-11 §2.7 (g) case 1 produces none,
        // and a load_workbook fault refuses every rule before one is made.
        IRecalcEngine engine = _engine ?? throw Unreachable(nameof(_engine));
        IWorkbookHandle workbook = _workbook ?? throw Unreachable(nameof(_workbook));
        EvalOptions options = _options ?? throw Unreachable(nameof(_options));
        Func<int, bool> spend = _spend ?? throw Unreachable(nameof(_spend));

        List<CellValue> values = new(cells.Count);
        bool budgetSpent = false;
        while (values.Count < cells.Count && !budgetSpent)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _governor?.Checkpoint(PipelineStage.Recalc);

            int start = values.Count;
            int wanted = Math.Min(BatchSize, cells.Count - start);
            int granted = 0;
            while (granted < wanted && spend(1))
            {
                granted++;
            }

            // A refused ask is the breach, and it is asked once. FS-04 §8's meter is the sheet's
            // and this rule is only one of its callers, so re-asking it for the batch after the
            // one the remainder ran out in would put a second refusal on a cap that has already
            // answered — and W2512's cadence is the breach, not the number of times it is probed.
            budgetSpent = granted < wanted;

            if (granted == 0)
            {
                break;
            }

            var batch = new CellRef[granted];
            for (int at = 0; at < granted; at++)
            {
                batch[at] = cells[start + at];
            }

            IReadOnlyList<EngineValue> answered;
            try
            {
                answered = engine.EvaluateExpressions(
                    workbook,
                    expression.Prepared,
                    batch,
                    options,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception failure)
            {
                return Faulted(expression.Rule, Refusal(failure));
            }

            if (answered.Count != batch.Length)
            {
                return Faulted(expression.Rule, Fault(string.Create(
                    CultureInfo.InvariantCulture,
                    $"the engine answered {answered.Count} of {batch.Length} cells; FS-11 §4 rule 2 makes the results positional and exactly one per requested cell")));
            }

            foreach (EngineValue value in answered)
            {
                values.Add(value.ToCellValue());
            }
        }

        PreparedRule rule = expression.Rule;

        if (values.Count == cells.Count)
        {
            rule.AnyWhole = true;
            return new ExpressionEvaluation(values, null, Repost(rule));
        }

        if (values.Count > 0)
        {
            rule.AnyPartial = true;
            return new ExpressionEvaluation(values, null, Repost(rule));
        }

        rule.AnyNone = true;
        return new ExpressionEvaluation([], null, Repost(rule));
    }

    /// <summary>
    /// Evaluates one prepared rule at <b>one</b> cell, outside FS-11 §2.7 (b)'s pass and without
    /// moving the rule into any of (h) rule 3's buckets.
    /// </summary>
    /// <param name="expression">A <see cref="Prepare"/> result from <em>this</em> evaluation.</param>
    /// <param name="cell">The cell to answer for, a Δ from <see cref="PreparedRule.Origin"/>.</param>
    /// <param name="cancellationToken">The run's token (FS-12 §9).</param>
    /// <returns>The value, or the refusal an engine fault put on the rule.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="expression"/> came from another evaluation.</exception>
    /// <exception cref="ObjectDisposedException">This evaluation has been disposed.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled (FS-12 §9).</exception>
    /// <remarks>
    /// <para><b>Why a second member rather than <see cref="Evaluate"/> with a one-cell list.</b> (h)
    /// rule 3 measures <c>evaluated</c>, <c>partial</c>, <c>skipped</c> and <c>refused</c> over
    /// <em>evaluation coverage</em> — "the cells of a rule's applied range the run renders, which is
    /// (b)'s cell list for it" — and <see cref="Evaluate"/> decides the rule's bucket by comparing
    /// what the engine returned against the list it was handed, which is the same set only for the
    /// pass. A caller that asks about one cell has no coverage list at all; a one-cell list through <see cref="Evaluate"/> satisfies
    /// <c>values.Count == cells.Count</c> and would report a rule <c>evaluated</c> on the strength of
    /// one cell of five hundred. So the two callers are two members, and the ask that is not coverage
    /// cannot be spelled as one.</para>
    /// <para><b>What a rule asked about only here is counted as.</b> <c>prepared</c>, and none of the
    /// four: no bucket's definition is true of it (FS-11 §2.7 (h) rule 3).</para>
    /// <para><b>A fault still refuses the rule</b> ((g) case 2), because that is a fact about the
    /// rule and not about the cells it was asked about. The caller is told, and FS-11 §2.7 (g) case 2
    /// requires it to paint none of the rule's cells — "the first batch's answers included".</para>
    /// <para><b>It spends nothing.</b> Such a caller is charged against FS-04 §8's third cap at the cell (<c>CfCaps.MayEvaluate</c>)
    /// rather than through this instance's hook, which is the sheet meter the pass charges.</para>
    /// </remarks>
    public ExpressionAnswer EvaluateAt(
        PreparedRuleExpression expression,
        CellRef cell,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(expression);

        if (!ReferenceEquals(expression.Owner, this))
        {
            throw new ArgumentException(
                "The prepared expression carries another engine's parse (FS-11 §4: EngineAst is the "
                + "engine's own), so evaluating it here would hand one engine's AST to another.",
                nameof(expression));
        }

        // Non-null wherever a PreparedRuleExpression owned by this instance exists — see Evaluate.
        IRecalcEngine engine = _engine ?? throw Unreachable(nameof(_engine));
        IWorkbookHandle workbook = _workbook ?? throw Unreachable(nameof(_workbook));
        EvalOptions options = _options ?? throw Unreachable(nameof(_options));

        cancellationToken.ThrowIfCancellationRequested();
        _governor?.Checkpoint(PipelineStage.Recalc);

        IReadOnlyList<EngineValue> answered;
        try
        {
            answered = engine.EvaluateExpressions(
                workbook,
                expression.Prepared,
                [cell],
                options,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception failure)
        {
            return Refused(expression.Rule, Refusal(failure));
        }

        if (answered.Count != 1)
        {
            return Refused(expression.Rule, Fault(string.Create(
                CultureInfo.InvariantCulture,
                $"the engine answered {answered.Count} of 1 cells; FS-11 §4 rule 2 makes the results positional and exactly one per requested cell")));
        }

        return new ExpressionAnswer(answered[0].ToCellValue(), null);
    }

    /// <summary>Releases the workbook handle and the engine, in that order.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _workbook?.Dispose();
        _engine?.Dispose();
    }

    /// <summary>
    /// FS-11 §2.7 (b)'s load, performed once, on the first rule that asks.
    /// </summary>
    /// <exception cref="OperationCanceledException">
    /// The run was cancelled during the load, or has already been (see the re-entry arm).
    /// </exception>
    /// <remarks>
    /// <para><b>One attempt per instance, whatever it produces</b> — <c>_loaded</c> is set before
    /// the source is called rather than after it succeeds. A second attempt would hand the same
    /// source's already-transferred engine out twice, and on the cancellation path it would ask for
    /// an engine this method has just disposed.</para>
    /// <para><b>The steps are the ones <c>Create</c> used to take, in the same order and with the
    /// same arms.</b> The order is load-then-identity and is load-bearing: <c>SafeInfo</c> lets an
    /// <see cref="OperationCanceledException"/> out, and by the time it is read a handle exists, so
    /// what nothing could otherwise reach is the handle <b>and</b> the engine under it. From the
    /// source's return until the fields take it the engine is this method's to release: in a build
    /// carrying the phase 2a adapter that is <c>rendlio_recalc_v1_create</c>'s native handle, one
    /// per cancelled conversion in a host that embeds Rendlio Sheets.</para>
    /// </remarks>
    private void EnsureEngine()
    {
        if (_loadCancelled)
        {
            // The one attempt ended in a cancellation, which is not a refusal and must not become
            // one on a second ask: the engine and any handle went with that exception, so there is
            // nothing here to prepare a rule against and nothing to report either. FS-12 §9's
            // answer is the same answer the first ask received.
            throw new OperationCanceledException(
                "The run was cancelled while this conversion's formula engine was being loaded "
                + "(FS-11 §2.7 (b), FS-12 §9). The engine and its workbook handle were released "
                + "with that cancellation, so there is nothing left here to prepare a rule "
                + "against.");
        }

        if (_loaded)
        {
            return;
        }

        _loaded = true;

        EngineSource source = _engineSource ?? throw Unreachable(nameof(_engineSource));
        WorkbookModel model = _model ?? throw Unreachable(nameof(_model));
        ResourceGovernor governor = _governor ?? throw Unreachable(nameof(_governor));

        // Neither is read again, and the model is the whole parsed workbook: holding it past the
        // one load would keep FS-01's model alive for the life of the evaluation, which outlives
        // LAYOUT in a conversion.
        _engineSource = null;
        _model = null;

        IRecalcEngine? engine;
        string? unavailableDetail;

        try
        {
            engine = source(out unavailableDetail);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            _engineFailure = NoEngine(Describe(failure));
            return;
        }
        catch
        {
            _loadCancelled = true;
            throw;
        }

        if (engine is null)
        {
            // (g) case 1. The source's own detail where it gave one — the probed locations and the
            // build that would produce a library — and this sentence only for a source that
            // answered no engine and said nothing about why.
            _engineFailure = NoEngine(
                string.IsNullOrEmpty(unavailableDetail)
                    ? "the engine factory produced no engine"
                    : unavailableDetail);
            return;
        }

        IWorkbookHandle? handle = null;
        ExpressionRefusal? loadFailure = null;

        try
        {
            handle = engine.LoadWorkbook(model, governor.Token);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // (g) case 2, the load_workbook half: no workbook handle to prepare against, so every
            // rule that needs the engine is refused — with the identity reported, because the
            // engine handle exists.
            loadFailure = new ExpressionRefusal(
                ExpressionRefusalKind.EngineFault,
                string.Empty,
                Describe(failure));
        }
        catch
        {
            // Deliberately NOT (g) case 2: a cancelled run must not go on refusing rules and
            // finish. The engine goes with the exception because nothing else can still reach it.
            _loadCancelled = true;
            engine.Dispose();
            throw;
        }

        try
        {
            EngineIdentity = SafeInfo(engine);
        }
        catch
        {
            // SafeInfo lets a cancellation out. The handle LoadWorkbook produced has not reached
            // an owner either, so both close here.
            _loadCancelled = true;
            handle?.Dispose();
            engine.Dispose();
            throw;
        }

        // The one ownership transfer, for both of (g)'s shapes and for the ordinary one: handle is
        // null exactly when loadFailure is not. From here Dispose releases them.
        _engine = engine;
        _workbook = handle;
        _engineFailure = loadFailure;
    }

    /// <summary>FS-11 §2.7 (g) case 1's refusal, with the cause the caller established.</summary>
    private static ExpressionRefusal NoEngine(string detail) =>
        new(ExpressionRefusalKind.EngineUnavailable, string.Empty, detail);

    /// <summary>Records a refusal against (h)'s <c>refused</c> bucket and hands it to the caller.</summary>
    private PreparedRuleExpression? Refuse(
        PreparedRule rule,
        ExpressionRefusal cause,
        out ExpressionRefusal? refusal)
    {
        rule.AnyRefused = true;
        Repost(rule);
        refusal = cause;
        return null;
    }

    /// <summary>Ends a rule on an engine fault, discarding every batch it had already answered.</summary>
    private ExpressionEvaluation Faulted(PreparedRule rule, ExpressionRefusal cause)
    {
        rule.AnyRefused = true;

        return new ExpressionEvaluation([], cause, Repost(rule));
    }

    /// <summary>
    /// Why the engine did not answer: a fault, or a question it refused because Excel reads the
    /// values that came up in a way nothing here reproduces (FS-11 §5.2). Both end the rule.
    /// </summary>
    private static ExpressionRefusal Refusal(Exception failure) =>
        failure is RecalcEngineException { Status: ShimAbi.ErrRefused }
            ? new ExpressionRefusal(ExpressionRefusalKind.UncertifiedForm, failure.Message, string.Empty)
            : Fault(Describe(failure));

    private static ExpressionRefusal Fault(string detail) =>
        new(ExpressionRefusalKind.EngineFault, string.Empty, detail);

    /// <summary>
    /// <see cref="Faulted"/> for <see cref="EvaluateAt"/>: the same (g) case 2 refusal, told to a
    /// caller that asked about one cell and has no cell list to truncate.
    /// </summary>
    private ExpressionAnswer Refused(PreparedRule rule, ExpressionRefusal cause)
    {
        rule.AnyRefused = true;
        Repost(rule);

        return new ExpressionAnswer(null, cause);
    }

    /// <summary>
    /// Moves one rule into the bucket its flags now add up to, taking it out of the one it was in.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The bucket it is now counted in.</returns>
    /// <remarks>
    /// <para><b>Retract and re-post, because a rule's disposition can be learnt in pieces.</b> A
    /// two-operand <c>cellIs</c> rule is two asks of the engine about one rule: the first may answer
    /// whole and the second be cut by the budget, and (h) rule 3 puts the <em>rule</em> in one
    /// bucket — <c>partial</c>, here — rather than one of its formulas in each. So the count the
    /// last call posted is withdrawn and the new one posted, which keeps
    /// <c>evaluated + partial + refused + skipped</c> equal to the rules that needed the engine
    /// after every call rather than only at the end.</para>
    /// <para>A refusal is the one flag that cannot be undone: FS-04 §5.11 and §5.1 both refuse the
    /// whole rule for one unevaluable formula, and (g) case 2 makes a rule's batches "a unit against
    /// a fault", so a rule that was refused anywhere is refused — even where an earlier formula of
    /// it had already been answered at every cell.</para>
    /// </remarks>
    private ExpressionDisposition Repost(PreparedRule rule)
    {
        ExpressionDisposition? now = rule.Decided;

        if (now == rule.Disposition)
        {
            return now ?? ExpressionDisposition.Skipped;
        }

        if (rule.Disposition is { } was)
        {
            Count(was, -1);
        }

        rule.Disposition = now;

        if (now is { } bucket)
        {
            Count(bucket, +1);
            return bucket;
        }

        return ExpressionDisposition.Skipped;
    }

    /// <summary>Adds <paramref name="delta"/> to one of (h) rule 3's four counts.</summary>
    private void Count(ExpressionDisposition disposition, int delta)
    {
        switch (disposition)
        {
            case ExpressionDisposition.Evaluated:
                _evaluated += delta;
                break;

            case ExpressionDisposition.Partial:
                _partial += delta;
                break;

            case ExpressionDisposition.Refused:
                _refused += delta;
                break;

            case ExpressionDisposition.Skipped:
                _skipped += delta;
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(disposition),
                    disposition,
                    "FS-11 §2.7 (h) rule 3 states four dispositions and this enum has four members.");
        }
    }

    /// <summary>
    /// FS-11 §2.7 (c) rows 1 and 2, decided from the engine's function list against the published
    /// profile — the first offender in the engine's own order, which is the order the formula uses
    /// them in.
    /// </summary>
    private ExpressionRefusal? OutOfProfile(IReadOnlyList<string> functions)
    {
        RecalcProfile profile = _profile ?? throw Unreachable(nameof(_profile));

        foreach (string function in functions)
        {
            if (profile.IsExcludedByDesign(function))
            {
                return new ExpressionRefusal(
                    ExpressionRefusalKind.ExcludedByDesign,
                    function,
                    "FS-11 §3.4 excludes it by definition; it can never be added to profile v1.x");
            }

            if (!_formattingScope.Contains(function))
            {
                return new ExpressionRefusal(
                    ExpressionRefusalKind.OutsideProfile,
                    function,
                    "the formatting scope of " + RecalcProfile.SourcePath + " does not name it");
            }
        }

        return null;
    }

    /// <summary>
    /// FS-11 §2.7 (c) row 1 for the form of a call: §6's <c>argForms</c> state what a passing row
    /// covers, and a form with no row is not certified even where its function is.
    /// </summary>
    private ExpressionRefusal? OutOfForm(IReadOnlyList<FunctionCall> calls)
    {
        RecalcProfile profile = _profile ?? throw Unreachable(nameof(_profile));

        foreach (FunctionCall call in calls)
        {
            if (profile.OutsideForms(RecalcProfile.FormattingScope, call) is { } with)
            {
                return new ExpressionRefusal(
                    ExpressionRefusalKind.UncertifiedForm,
                    "function " + call.Function + " with " + with,
                    "no row of its certification in " + RecalcProfile.SourcePath + " covers it");
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the engine answered without a refusal while flagging a construct FS-11 §2.7 (c)
    /// refuses — which §4 rule 1 and §5's return-code rule make impossible for a conforming shim.
    /// </summary>
    /// <remarks>
    /// An engine that contradicts itself is a fault and not a tenth cause: the flags are
    /// "unspecified" wherever a refusal is populated (§4 rule 1), so the only reading of a set flag
    /// beside a null refusal is that the shim reported the construct and forgot the status. Passing
    /// it through would evaluate an expression FS-11 refuses to evaluate.
    /// </remarks>
    private static string? Contradiction(PreparedExpression prepared)
    {
        string? construct = prepared switch
        {
            { HasExternalRef: true } => "an external reference",
            { IsArrayFormula: true } => "an array formula",
            { HasStructuredRef: true } => "a structured reference",
            _ => null,
        };

        return construct is null
            ? null
            : $"the engine reported {construct} and no refusal; FS-11 §4 rule 1 makes rows 3 to 5 a "
                + "populated Refusal, so this answer states two different things about one expression";
    }

    /// <summary>The engine's identity, with a fault reading it treated as no identity at all.</summary>
    private static EngineInfo? SafeInfo(IRecalcEngine engine)
    {
        try
        {
            return engine.Info;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // (h) rule 2 makes the nulls mean "no handle was ever produced". A handle that cannot
            // answer for itself is the nearest thing to that, and inventing a placeholder string
            // would be worse: rule 4 of FS-09 §2 says no placeholder is emitted in null's place.
            return null;
        }
    }

    private static string Describe(Exception failure) =>
        failure.Message.Length > 0 ? failure.Message : failure.GetType().Name;

    /// <summary>
    /// The one shape this class does not admit: a member reached in the FS-11 §2.7 (g) case 1
    /// state, which refuses every rule before any of them can be prepared.
    /// </summary>
    private static InvalidOperationException Unreachable(string member) =>
        new($"'{member}' is unset, which is FormattingEvaluation.Unavailable's state (FS-11 §2.7 (g) "
            + "case 1). Nothing in that state prepares a rule, so no member that reads it can be "
            + "reached — this is a defect in this class and not in its caller.");
}
