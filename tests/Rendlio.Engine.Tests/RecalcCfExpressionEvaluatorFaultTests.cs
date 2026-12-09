using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Recalc;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <see cref="RecalcCfExpressionEvaluator"/>'s half of FS-11 §2.7 (g) case 2: the fault the adapter
/// constructs, as FS-04 §5.11's later moment receives it.
/// </summary>
/// <remarks>
/// <para><b>Why this needs an engine where
/// <see cref="RecalcCfExpressionEvaluatorContractTests"/> deliberately has none.</b> Every
/// evaluator that class exercises but one is composed over <see cref="RecalcEngineSources.None"/>
/// — a factory that answers nothing, which is FS-11 §2.7 (g) case 1 <em>by construction</em> — so
/// every formula it prepares is refused at preflight whatever is on the box; the exception, its
/// guard on the shipped default composition, prepares and asks for no evaluation either. Both
/// evaluating members are called in that class, but only to be turned back by an argument or a
/// lifetime guard standing in front of the engine, so the mapping below is unreachable from it.
/// That refusal is a property of the source that class injects and not of this build: the shipped
/// default composes FS-11 §4's native adapter and probes for the library, which is absent on a
/// fresh checkout and present in CI, and <see cref="RecalcEngineSources"/> sets out why a suite
/// inside <c>rendlio.sln</c> may not let that decide a verdict. (g) case 2 is by definition the
/// state where a handle exists, so the only way to assert it is to hand
/// <see cref="RecalcCfExpressionEvaluator"/> a factory, which its signature takes for exactly
/// this.</para>
/// <para><b>What it is asserting, and why a fake engine is enough for it.</b> Not that a native
/// shim faults on anything — that is the native lane's, and nothing in <c>rendlio.sln</c> may need
/// the library present. What is under test is the adapter's own translation: an
/// <see cref="ExpressionRefusal"/> of kind <see cref="ExpressionRefusalKind.EngineFault"/> becoming
/// the <see cref="CfExpressionRefusal"/> FS-04 spends on W2502's <c>{reason}</c>. Everything on the
/// FS-04 side of that seam is asserted against a test double, so without this file the cause a
/// consumer actually reads is composed by production code no test runs.</para>
/// </remarks>
public sealed class RecalcCfExpressionEvaluatorFaultTests
{
    /// <summary>FS-04 §5.11's origin for these tests — any anchor; none of them is about which.</summary>
    private static readonly CellRef Anchor = new(1, 1);

    /// <summary>A formula. The fake engine reports it uses no function, so the preflight passes it.</summary>
    private const string Expression = "=WEEKDAY(D$1,2)>5";

    /// <summary>What the engine throws, and the half of <c>{reason}</c> the adapter puts after its head.</summary>
    private const string Detail = "shim returned ERR_INTERNAL";

    /// <summary>
    /// The whole cause FS-04 §5.11 states alone for (g) case 2 — <see cref="ExpressionRefusal"/>'s
    /// own composition for an <see cref="ExpressionRefusalKind.EngineFault"/> carrying a detail.
    /// </summary>
    private const string Cause = "engine fault: " + Detail;

    [Fact]
    public void A_fault_in_the_pass_travels_out_beside_an_empty_list()
    {
        // FS-11 §2.7 (g) case 2 through the member FS-11 §2.7 (b)'s pass calls. The short list is
        // NOT the signal — §8's budget cuts the same list short and FS-04 owes the two different
        // records — so the refusal is what tells them apart, and this is the only assertion that
        // the shipped adapter constructs one at all.
        using ResourceGovernor governor = Governor();
        using FaultingRecalcEngine engine = Faulting();
        using RecalcCfExpressionEvaluator evaluator = Create(governor, engine);

        CfPreparedExpression prepared = Prepared(evaluator);

        IReadOnlyList<CellValue> answered = evaluator.Evaluate(
            prepared,
            [Anchor, new CellRef(2, 1)],
            static _ => true,
            CancellationToken.None,
            out CfExpressionRefusal? refusal);

        // "A fault keeps nothing", (g) case 2 — the first batch's answers included. The interface
        // documents the list as empty whenever the refusal is non-null, and that is the property
        // `CfExpressionValues.Pass` relies on when it latches the rule and goes on to memoise.
        answered.ShouldBeEmpty();

        refusal.ShouldNotBeNull();
        refusal.Reason.ShouldBe(Cause);

        // Stated alone by FS-04 §5.11, because (g) case 2 makes a fault "a fact about the rule
        // rather than about the cells it was asked about".
        refusal.BelongsToTheWholeRule.ShouldBeTrue();

        // And it is the rule's `refused` disposition in (h)'s block, not `partial`: a fault is not
        // a budget cut, which is the distinction (g) case 2's batch rule exists to keep.
        evaluator.ExpressionEvaluator.ShouldNotBeNull().Refused.ShouldBe(1);
        evaluator.ExpressionEvaluator.Partial.ShouldBe(0);
    }

    [Fact]
    public void A_fault_at_one_cell_travels_out_beside_a_null_value()
    {
        // The same mapping through the member FS-03 §4.2(d)'s sweep calls, where the caller has one
        // cell and no list to truncate. Both are needed: the two are separate `out` parameters
        // filled by separate statements, and FS-04 reaches the seam through both.
        using ResourceGovernor governor = Governor();
        using FaultingRecalcEngine engine = Faulting();
        using RecalcCfExpressionEvaluator evaluator = Create(governor, engine);

        CfPreparedExpression prepared = Prepared(evaluator);

        CellValue? value = evaluator.EvaluateAt(prepared, Anchor, out CfExpressionRefusal? refusal);

        value.ShouldBeNull();
        refusal.ShouldNotBeNull();
        refusal.Reason.ShouldBe(Cause);
        refusal.BelongsToTheWholeRule.ShouldBeTrue();
    }

    [Fact]
    public void An_engine_that_answers_hands_back_no_refusal_through_either_member()
    {
        // The control, and what keeps the two above from passing on an adapter that reported a
        // fault for every ask. One engine, one prepared expression, both members reached — and the
        // seam's `out` is null on each, with the values the engine gave.
        using ResourceGovernor governor = Governor();
        using FaultingRecalcEngine engine = Answering();
        using RecalcCfExpressionEvaluator evaluator = Create(governor, engine);

        CfPreparedExpression prepared = Prepared(evaluator);

        IReadOnlyList<CellValue> answered = evaluator.Evaluate(
            prepared,
            [Anchor, new CellRef(2, 1)],
            static _ => true,
            CancellationToken.None,
            out CfExpressionRefusal? passRefusal);

        answered.Count.ShouldBe(2);
        passRefusal.ShouldBeNull();

        evaluator.EvaluateAt(prepared, Anchor, out CfExpressionRefusal? cellRefusal).ShouldNotBeNull();
        cellRefusal.ShouldBeNull();
    }

    /// <summary>FS-04 §5.7's R for these tests — a stated date, which is §5.7's first branch.</summary>
    private static DateOnly ReferenceDate { get; } = new(2026, 9, 11);

    /// <summary>The adapter over a stated engine, which is the only way to reach (g) case 2.</summary>
    private static RecalcCfExpressionEvaluator Create(ResourceGovernor governor, IRecalcEngine engine) =>
        RecalcCfExpressionEvaluator.Create(Workbook(), ReferenceDate, governor, () => engine);

    /// <summary>One rule's one formula, preflighted and accepted — the state a fault arrives in.</summary>
    /// <param name="evaluator">The adapter.</param>
    /// <returns>The prepared expression.</returns>
    private static CfPreparedExpression Prepared(RecalcCfExpressionEvaluator evaluator)
    {
        CfPreparedExpression? prepared = evaluator.Prepare(
            evaluator.Rule(0, Anchor),
            Expression,
            out CfExpressionRefusal? refusal);

        // A refusal here would be the preflight's, and every assertion in this class would then be
        // about a state (g) case 2 is not: "a rule whose `PrepareExpression` already returned".
        refusal.ShouldBeNull();
        return prepared.ShouldNotBeNull();
    }

    /// <summary>A governor over the default FS-12 §5 limits. The caller disposes it.</summary>
    private static ResourceGovernor Governor() => new(ResourceLimits.Defaults, CancellationToken.None);

    /// <summary>An engine that throws from the one entry point FS-11 §5.2 gives the formatting scope.</summary>
    private static FaultingRecalcEngine Faulting() =>
        new(_ => throw new InvalidOperationException(Detail));

    /// <summary>An engine that answers every cell, positionally, as §4 rule 2 requires.</summary>
    private static FaultingRecalcEngine Answering() =>
        new(cells => [.. cells.Select(static cell => EngineValue.OfNumber(cell.Row1))]);

    /// <summary>
    /// A model with one empty sheet — enough to index and to carry a date system, which is all
    /// <see cref="RecalcCfExpressionEvaluator.Create"/> reads off it.
    /// </summary>
    private static WorkbookModel Workbook() => new(
        DateSystem.Date1900,
        [
            new Sheet(
                0,
                1,
                "Sheet1",
                SheetKind.Worksheet,
                SheetVisibility.Visible,
                RightToLeft: false,
                SheetFormat.Unspecified,
                Columns: [],
                Rows: [],
                Merges: [],
                Hyperlinks: [],
                ConditionalFormatting: [],
                ConditionalFormattingExtensions: [],
                SparklineGroups: [],
                Print: null,
                SheetDetections.None,
                Drawings: []),
        ],
        DefinedNames: [],
        DocProps: null,
        new WorkbookDetections(false, false, false, false, false, false, false, false));

    /// <summary>
    /// An <see cref="IRecalcEngine"/> whose only stated behaviour is what it answers a batch with.
    /// </summary>
    /// <remarks>
    /// <para>Its own, and not <c>Rendlio.Recalc.Tests</c>'s <c>FakeRecalcEngine</c>, which is
    /// internal to that assembly. The surface this file needs is one member's answer; the rest
    /// throw, because FS-11 §5.2 gives the formatting scope one entry point and a double that
    /// answered the strict-v1 members would be asserting a contract M1 has not written.</para>
    /// </remarks>
    /// <param name="evaluate">What a batch is answered with, or what it throws.</param>
    private sealed class FaultingRecalcEngine(
        Func<IReadOnlyList<CellRef>, IReadOnlyList<EngineValue>> evaluate) : IRecalcEngine
    {
        public EngineInfo Info { get; } = new("fakecalc", "1.2.3", 1);

        public RecalcProfile SupportedFunctions() => RecalcProfile.Published;

        public IWorkbookHandle LoadWorkbook(WorkbookModel model, CancellationToken cancellationToken) =>
            new Handle();

        public ParsedFormula ParseFormula(
            IWorkbookHandle workbook,
            int sheetIndex,
            CellRef cell,
            string formulaText) =>
            throw new NotSupportedException("strict-v1 (FS-11 §3) is M4; the formatting scope parses no cell.");

        public IReadOnlyList<DependencyRef> GetDependencies(IWorkbookHandle workbook, ParsedFormula formula) =>
            throw new NotSupportedException("strict-v1 (FS-11 §3) is M4; the formatting scope walks no closure.");

        public EvaluationResult EvaluateClosure(
            IWorkbookHandle workbook,
            IReadOnlySet<CellRef> closure,
            EvalOptions options,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException(
                "strict-v1 (FS-11 §3) is M4; the formatting scope evaluates no closure.");

        /// <summary>The preflight's rows 1 and 2 are Rendlio's (FS-11 §4 rule 4), so this reports and decides nothing.</summary>
        public PreparedExpression PrepareExpression(
            IWorkbookHandle workbook,
            int sheetIndex,
            CellRef origin,
            string formulaText) => new(
            Functions: [],
            NamesReferenced: [],
            RelativeExtent.None,
            HasExternalRef: false,
            IsArrayFormula: false,
            HasStructuredRef: false,
            Refusal: null,
            EngineAst: new object());

        public IReadOnlyList<EngineValue> EvaluateExpressions(
            IWorkbookHandle workbook,
            PreparedExpression expression,
            IReadOnlyList<CellRef> cells,
            EvalOptions options,
            CancellationToken cancellationToken) => evaluate(cells);

        public void Dispose()
        {
        }

        private sealed class Handle : IWorkbookHandle
        {
            public void Dispose()
            {
            }
        }
    }
}
