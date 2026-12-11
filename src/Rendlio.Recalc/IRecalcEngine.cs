using Rendlio.Model;

namespace Rendlio.Recalc;

/// <summary>
/// FS-11 §4's adapter contract: everything Rendlio asks of the external formula engine, in one
/// interface, so that swapping engines is a shim rebuild and no C# above this line changes.
/// </summary>
/// <remarks>
/// <para><b>Rendlio never implements this against a grammar of its own.</b> FS-11 §1 constraint 1
/// is a permanent URS exclusion: all parsing and evaluation of formula semantics is delegated, and
/// "a bounded in-house expression evaluator is not a narrower version of this rule but a breach of
/// it". The only implementations that may exist are the P/Invoke adapter over
/// <c>rendlio-recalc-shim</c> and test doubles.</para>
/// <para><b>Two milestones share it.</b> <see cref="LoadWorkbook"/>, <see cref="ParseFormula"/>,
/// <see cref="GetDependencies"/> and <see cref="EvaluateClosure"/> are strict-v1's (FS-11 §3, M4).
/// <see cref="PrepareExpression"/> and <see cref="EvaluateExpressions"/> are the formatting scope's
/// (FS-11 §2.7), reached in the default mode whenever the native engine is available. Both halves
/// read one <see cref="EvalOptions"/>, which is what makes the clock binding one binding rather
/// than two (§4 rule 3).</para>
/// <para><b>Both §2.7 members ride one C export</b> — §5.2's
/// <c>rendlio_recalc_v1_evaluate_formatting</c>, ruled by ADR-019's <c>OPEN-E</c> and recorded as
/// FS-11 <c>OPEN-15</c>. <see cref="PrepareExpression"/> is the request whose cell list is empty,
/// <see cref="EvaluateExpressions"/> the request that carries one, so the prepare/evaluate split
/// is this adapter's rather than the ABI's. An adapter written to one export per member would be
/// a shim §5.2 does not describe.</para>
/// <para><b>Cancellation and the governor.</b> §4's rule: "All adapter calls honour
/// <c>CancellationToken</c> and the FS-12 resource governor checkpoints between batches." The
/// checkpoints are the caller's — <see cref="FormattingEvaluation"/> takes one between batches —
/// and what this interface owes is that a member observes the token it is handed.</para>
/// <para><b>Two type names in FS-11 §4's sketch are not the ones used here</b>, and the
/// substitution is deliberate rather than an oversight. §4 spells its own
/// <c>CellRef(int SheetIndex, int Row, int Col)</c> and its own <c>CellErrorKind</c>;
/// <see cref="Rendlio.Model.CellRef"/> (1-based, sheet-less) and
/// <see cref="Rendlio.Model.CellError"/> already exist and are what every other stage speaks, so a
/// second address type and a second error vocabulary would be two representations of one thing
/// with nothing joining them. The sheet a call is about therefore travels as its own parameter —
/// which §4's own <see cref="PrepareExpression"/> signature already does — and FS-11's owner
/// amends the sketch if the substitution is wrong. The one place this costs something is
/// <see cref="EvaluateClosure"/>: a print closure spans sheets and its members carry no sheet
/// index, so M4's closure front has a sheet-qualified address to introduce before it can use this
/// member. Nothing in the formatting scope is affected — a conditional-formatting rule's
/// <c>@sqref</c> is one sheet's.</para>
/// </remarks>
public interface IRecalcEngine : IDisposable
{
    /// <summary>The engine's identity: name, semver and ABI version.</summary>
    /// <remarks>
    /// Readable from the moment a handle exists, and that is load-bearing rather than incidental:
    /// FS-11 §2.7 (h) rule 2 makes <c>null</c> identity fields mark the one state in which no
    /// handle was ever produced, so an engine that loaded and then faulted — including one whose
    /// <c>load_workbook</c> faulted and left no workbook at all — has an identity and reports it.
    /// </remarks>
    public EngineInfo Info { get; }

    /// <summary>
    /// The functions this engine can evaluate, as a profile document (FS-11 §4).
    /// </summary>
    /// <returns>The engine's own profile.</returns>
    /// <remarks>
    /// Queried once at startup and cached. It is the runtime source of truth and CI asserts it is
    /// a <em>superset</em> of <c>spec/recalc-profile-v1.yaml</c>: the YAML is the <em>published</em>
    /// promise, the engine may support more, and Rendlio still refuses anything outside the YAML.
    /// <see cref="RecalcProfile.FunctionsMissingFrom"/> is that assertion.
    /// </remarks>
    public RecalcProfile SupportedFunctions();

    /// <summary>Loads a workbook's values into the engine (FS-11 §2.7 (b), §3.1).</summary>
    /// <param name="model">The model, as FS-01's parse left it. Values only — §5.4's isolation.</param>
    /// <param name="cancellationToken">The run's token.</param>
    /// <returns>The handle every later call is made against.</returns>
    /// <remarks>
    /// One instance and one handle per conversion. A fault here is FS-11 §2.7 (g) <b>case 2</b> and
    /// not case 1, even though it refuses every rule: the engine handle
    /// <c>rendlio_recalc_v1_create</c> returned is sitting right there, so the identity is readable
    /// and is reported, and what records the failure is <c>prepared: 0</c> rather than a withheld
    /// name.
    /// </remarks>
    public IWorkbookHandle LoadWorkbook(WorkbookModel model, CancellationToken cancellationToken);

    /// <summary>Parses one cell's formula text (FS-11 §3.2 step 2). Strict-v1, M4.</summary>
    /// <param name="workbook">The handle from <see cref="LoadWorkbook"/>.</param>
    /// <param name="sheetIndex">The sheet the cell is on, indexing <see cref="WorkbookModel.Sheets"/>.</param>
    /// <param name="cell">The cell the formula is anchored at.</param>
    /// <param name="formulaText">The <c>f</c> element's text.</param>
    /// <returns>What the formula uses, plus the engine's own parse.</returns>
    public ParsedFormula ParseFormula(IWorkbookHandle workbook, int sheetIndex, CellRef cell, string formulaText);

    /// <summary>The ranges a parsed formula reads (FS-11 §3.2 step 2). Strict-v1, M4.</summary>
    /// <param name="workbook">The handle from <see cref="LoadWorkbook"/>.</param>
    /// <param name="formula">A formula from <see cref="ParseFormula"/>.</param>
    /// <returns>The dependencies, in the engine's own order.</returns>
    public IReadOnlyList<DependencyRef> GetDependencies(IWorkbookHandle workbook, ParsedFormula formula);

    /// <summary>Evaluates a print closure (FS-11 §3.6). Strict-v1, M4.</summary>
    /// <param name="workbook">The handle from <see cref="LoadWorkbook"/>.</param>
    /// <param name="closure">The cells to evaluate.</param>
    /// <param name="options">The frozen evaluation parameters (§3.5).</param>
    /// <param name="cancellationToken">The run's token.</param>
    /// <returns>One value per closure cell.</returns>
    /// <remarks>
    /// <see cref="Rendlio.Model.CellRef"/> carries no sheet index, so a closure spanning sheets
    /// needs an address this module has not introduced yet — see the type remarks. The member is
    /// declared because FS-11 §4 declares it and because an engine that cannot answer it cannot
    /// serve strict-v1; nothing in the formatting scope calls it.
    /// </remarks>
    public EvaluationResult EvaluateClosure(
        IWorkbookHandle workbook,
        IReadOnlySet<CellRef> closure,
        EvalOptions options,
        CancellationToken cancellationToken);

    /// <summary>
    /// Analyses one formatting expression, once per rule (FS-11 §2.7 (b), §4 rule 1).
    /// </summary>
    /// <param name="workbook">The handle from <see cref="LoadWorkbook"/>.</param>
    /// <param name="sheetIndex">The sheet the rule is on, indexing <see cref="WorkbookModel.Sheets"/>.</param>
    /// <param name="origin">
    /// The rule's anchor — FS-04 §5.1's, the top-left cell of the first range in <c>sqref</c>.
    /// Every cell handed to <see cref="EvaluateExpressions"/> is a Δ from this.
    /// </param>
    /// <param name="formulaText">The expression, verbatim from the file.</param>
    /// <returns>
    /// What the expression uses and where its relative references reach — or a populated
    /// <see cref="PreparedExpression.Refusal"/>.
    /// </returns>
    /// <remarks>
    /// <b>Never throws on unsupported content</b> (§4 rule 1). Everything FS-11 §2.7 (c) rows 3–8
    /// lists arrives as a populated <see cref="PreparedExpression.Refusal"/> with the offending
    /// identifier in <see cref="ExpressionRefusal.Subject"/>, because a per-rule refusal is an
    /// ordinary outcome of this call rather than a fault: a rule the engine cannot prepare still
    /// has to be reported by FS-04 and still leaves the other rules running. Rows 1, 2 and 9 are
    /// Rendlio's and are decided from the returned <see cref="PreparedExpression.Functions"/> and
    /// <see cref="PreparedExpression.RelativeExtent"/> — the engine reports what a formula uses and
    /// where its relative references reach; the published promise and the sheet's own bounds decide
    /// what is allowed. A genuine fault is an exception, and
    /// <see cref="FormattingEvaluation.Prepare"/> turns it into §2.7 (g) case 2's per-rule refusal.
    /// </remarks>
    public PreparedExpression PrepareExpression(
        IWorkbookHandle workbook,
        int sheetIndex,
        CellRef origin,
        string formulaText);

    /// <summary>
    /// Evaluates one prepared expression at a batch of re-anchored cells (FS-11 §2.7 (b), §4 rule 2).
    /// </summary>
    /// <param name="workbook">The handle from <see cref="LoadWorkbook"/>.</param>
    /// <param name="expression">A refusal-free result of <see cref="PrepareExpression"/>.</param>
    /// <param name="cells">The cells to re-anchor to, on the sheet the expression was prepared for.</param>
    /// <param name="options">The frozen evaluation parameters (§2.7 (d), §3.5).</param>
    /// <param name="cancellationToken">The run's token.</param>
    /// <returns>
    /// Exactly <c>cells.Count</c> values, <c>result[i]</c> being the value at <c>cells[i]</c>.
    /// </returns>
    /// <remarks>
    /// <b>Positional, and not a dictionary</b> (§4 rule 2): the same prepared expression is
    /// evaluated at many origins and a <see cref="Rendlio.Model.CellRef"/> key would lose the
    /// re-anchoring that distinguishes them. The Δ is applied <em>inside the shim</em>, to the
    /// references the engine parsed — Rendlio rewriting the formula text per cell would be Rendlio
    /// parsing it, which §1 constraint 1 forbids — and the shim applies FS-04 §5.1's wrap
    /// (<c>row' = ((row−1+Δr) mod 1048576) + 1</c>, mod result non-negative), which an engine
    /// re-anchoring for its own purposes answers with <c>#REF!</c> instead.
    /// </remarks>
    public IReadOnlyList<EngineValue> EvaluateExpressions(
        IWorkbookHandle workbook,
        PreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        EvalOptions options,
        CancellationToken cancellationToken);
}

/// <summary>
/// One workbook loaded into the engine (FS-11 §4). One per conversion, disposed with the run.
/// </summary>
/// <remarks>
/// Opaque by design: what it holds is the engine's business, and the only thing Rendlio knows
/// about it is that every call naming it was made against the same
/// <see cref="IRecalcEngine.LoadWorkbook"/> result.
/// </remarks>
public interface IWorkbookHandle : IDisposable
{
}

/// <summary>The engine's identity (FS-11 §4).</summary>
/// <param name="Name">The engine's name — the wrapped engine, not the shim.</param>
/// <param name="Version">The engine's semver, part of the build (FS-11 §2.7 (e)).</param>
/// <param name="AbiVersion">The C ABI revision the shim exports.</param>
/// <remarks>
/// <para>Both string fields reach the compat report as
/// <c>formulas.expressionEvaluator.name</c>/<c>.version</c> (FS-11 §2.7 (h)), which is why they
/// are on the <em>engine handle</em>: their <c>null</c> marks the absence of a handle, not the
/// presence of a failure.</para>
/// <para><b>Not <see cref="Rendlio.Report.EngineInfo"/>.</b> That record is Rendlio Sheets'
/// own identity in the report envelope; this one is the third-party engine's. FS-11 §4 names
/// both <c>EngineInfo</c> and the two namespaces keep them apart — a file needing the report's
/// must spell it out.</para>
/// </remarks>
public sealed record EngineInfo(string Name, string Version, int AbiVersion);

/// <summary>
/// How one conversion obtains its engine (FS-11 §2.7 (b)): produced on the first ask, or reported
/// absent with the reason FS-11 §2.7 (g) case 1 publishes.
/// </summary>
/// <param name="unavailableDetail">
/// Why no engine exists, when the return is <see langword="null"/> — the text FS-04's W2502 prints
/// after <c>engine unavailable:</c>. <see langword="null"/> when an engine was produced, and also
/// permitted on a <see langword="null"/> return by a source that has no reason to give: the caller
/// then names the absence itself rather than publishing an empty cause.
/// </param>
/// <returns>The engine, or <see langword="null"/> when none could be produced.</returns>
/// <remarks>
/// <para><b>Not <c>Func&lt;IRecalcEngine?&gt;</c>, and the out parameter is the whole reason.</b>
/// The four causes FS-11 §2.7 (g) case 1 covers — a library that is missing, that will not load,
/// that answers with the wrong ABI version, or that reports an empty registry — are the ordinary
/// state of a checkout carrying no shim, not failures:
/// <see cref="NativeRecalcEngine.TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/>
/// documents that it "never throws" for any of them, precisely so that the cause does not have to
/// be recovered from an exception. A delegate that could only answer <see langword="null"/> would
/// force one of the two back: either an exception thrown for the normal case, or the probe's own
/// detail — the locations searched and the build command that would produce a library — dropped
/// and replaced by a sentence the caller invented.</para>
/// <para><b>Called at most once per <see cref="FormattingEvaluation"/></b>, and not before a rule
/// asks (FS-11 §2.7 (b)). Ownership of what it returns passes to the evaluation, which releases it
/// in <see cref="FormattingEvaluation.Dispose"/>.</para>
/// </remarks>
public delegate IRecalcEngine? EngineSource(out string? unavailableDetail);
