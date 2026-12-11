using Rendlio.Model;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// An in-memory <see cref="IRecalcEngine"/> that records what it was asked.
/// </summary>
/// <remarks>
/// <para>The managed half of FS-11 §2.7 is engine-agnostic by construction — §4 is the whole of
/// what it knows about an engine — so everything <see cref="FormattingEvaluation"/> decides is
/// testable without a native library. What this double must not do is decide anything itself: the
/// preflight's rows 1 and 2 are Rendlio's (§4 rule 4), so the fake reports functions and refusals
/// and never reads the profile.</para>
/// <para>Strict-v1's three members throw. They are declared because FS-11 §4 declares them and
/// because an engine that cannot answer them cannot serve M4; nothing in the formatting scope
/// reaches them, and a fake that answered would be asserting a contract this milestone has not
/// written.</para>
/// </remarks>
internal sealed class FakeRecalcEngine : IRecalcEngine
{
    private readonly Func<string, PreparedExpression> _prepare;
    private readonly Func<IReadOnlyList<CellRef>, IReadOnlyList<EngineValue>> _evaluate;

    internal FakeRecalcEngine(
        Func<string, PreparedExpression>? prepare = null,
        Func<IReadOnlyList<CellRef>, IReadOnlyList<EngineValue>>? evaluate = null)
    {
        _prepare = prepare ?? (_ => Accepted());
        _evaluate = evaluate ?? (cells => [.. cells.Select(Serial)]);
    }

    /// <summary>The identity FS-11 §2.7 (h) rule 2 reports when a handle exists.</summary>
    public EngineInfo Info => InfoFailure is null ? Identity : throw InfoFailure();

    /// <summary>What <see cref="Info"/> answers on the runs where it answers at all.</summary>
    internal EngineInfo Identity { get; init; } = new("fakecalc", "1.2.3", 1);

    /// <summary>
    /// Thrown from <see cref="Info"/> when set — an engine holding a handle that cannot name
    /// itself, which FS-11 §2.7 (h) rule 2 has an answer for.
    /// </summary>
    internal Func<Exception>? InfoFailure { get; init; }

    /// <summary>What <see cref="SupportedFunctions"/> answers.</summary>
    internal RecalcProfile Capabilities { get; init; } = RecalcProfile.Published;

    /// <summary>Thrown from <see cref="LoadWorkbook"/> when set — FS-11 §2.7 (g) case 2's other half.</summary>
    internal Func<Exception>? LoadFailure { get; init; }

    /// <summary>Every <see cref="PrepareExpression"/> call, in order.</summary>
    internal List<(int SheetIndex, CellRef Origin, string FormulaText)> Prepares { get; } = [];

    /// <summary>The size of every batch <see cref="EvaluateExpressions"/> was handed, in order.</summary>
    internal List<int> BatchSizes { get; } = [];

    /// <summary>Every cell asked about, concatenated across batches.</summary>
    internal List<CellRef> CellsAsked { get; } = [];

    /// <summary>The options each batch carried.</summary>
    internal List<EvalOptions> OptionsSeen { get; } = [];

    /// <summary>Runs at the end of each <see cref="EvaluateExpressions"/> call, after the values are built.</summary>
    internal Action<int>? AfterBatch { get; init; }

    /// <summary>Whether the engine was disposed.</summary>
    internal bool Disposed { get; private set; }

    /// <summary>The handle <see cref="LoadWorkbook"/> produced, for the disposal assertions.</summary>
    internal FakeWorkbookHandle? Handle { get; private set; }

    /// <summary>
    /// How many times <see cref="LoadWorkbook"/> was reached — FS-11 &#167;2.7 (b)'s "loaded once",
    /// and the counter that tells a deferred load apart from one that merely has not faulted yet.
    /// It counts the calls that <em>threw</em> too, which is what makes "at most once" assertable
    /// on the cancellation rows.
    /// </summary>
    internal int Loads { get; private set; }

    /// <summary>A preparation the preflight will accept, reporting <paramref name="functions"/>.</summary>
    /// <param name="functions">The function identifiers the expression uses.</param>
    /// <returns>A refusal-free analysis.</returns>
    internal static PreparedExpression Accepted(params string[] functions) => new(
        functions,
        NamesReferenced: [],
        RelativeExtent.None,
        HasExternalRef: false,
        IsArrayFormula: false,
        HasStructuredRef: false,
        Refusal: null,
        EngineAst: new object());

    /// <summary>A deterministic value for a cell, so a positional mix-up is visible.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>Its row and column packed into one double.</returns>
    internal static EngineValue Serial(CellRef cell) =>
        EngineValue.OfNumber((cell.Row1 * 1_000d) + cell.Col1);

    public RecalcProfile SupportedFunctions() => Capabilities;

    public IWorkbookHandle LoadWorkbook(WorkbookModel model, CancellationToken cancellationToken)
    {
        Loads++;

        if (LoadFailure is not null)
        {
            throw LoadFailure();
        }

        Handle = new FakeWorkbookHandle();
        return Handle;
    }

    public ParsedFormula ParseFormula(IWorkbookHandle workbook, int sheetIndex, CellRef cell, string formulaText) =>
        throw new NotSupportedException("strict-v1 (FS-11 §3) is M4; the formatting scope never parses a cell.");

    public IReadOnlyList<DependencyRef> GetDependencies(IWorkbookHandle workbook, ParsedFormula formula) =>
        throw new NotSupportedException("strict-v1 (FS-11 §3) is M4; the formatting scope walks no closure.");

    public EvaluationResult EvaluateClosure(
        IWorkbookHandle workbook,
        IReadOnlySet<CellRef> closure,
        EvalOptions options,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("strict-v1 (FS-11 §3) is M4; the formatting scope evaluates no closure.");

    public PreparedExpression PrepareExpression(
        IWorkbookHandle workbook,
        int sheetIndex,
        CellRef origin,
        string formulaText)
    {
        Prepares.Add((sheetIndex, origin, formulaText));
        return _prepare(formulaText);
    }

    public IReadOnlyList<EngineValue> EvaluateExpressions(
        IWorkbookHandle workbook,
        PreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        EvalOptions options,
        CancellationToken cancellationToken)
    {
        BatchSizes.Add(cells.Count);
        CellsAsked.AddRange(cells);
        OptionsSeen.Add(options);

        IReadOnlyList<EngineValue> values = _evaluate(cells);
        AfterBatch?.Invoke(BatchSizes.Count);
        return values;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>The workbook handle <see cref="FakeRecalcEngine"/> hands out.</summary>
internal sealed class FakeWorkbookHandle : IWorkbookHandle
{
    /// <summary>Whether the handle was disposed.</summary>
    internal bool Disposed { get; private set; }

    public void Dispose() => Disposed = true;
}
