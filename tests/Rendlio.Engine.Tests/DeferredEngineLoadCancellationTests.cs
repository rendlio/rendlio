using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-12 §9's cancellation arriving while FS-11 §2.7 (b)'s engine is being created and the workbook
/// loaded — through both shipped pipelines, because since RE-1480 that load belongs to the first
/// rule that asks and no longer to the composition.
/// </summary>
/// <remarks>
/// <para><b>What moved, and why it takes a whole run to see.</b> The engine used to be created and
/// the model marshalled when the evaluator was composed, so a cancellation during that load left by
/// the composing call. It now leaves by <c>Prepare</c>, from inside LAYOUT's rule collection, and
/// crosses FS-04's collection on its way to FS-12 §10's handler. <c>Rendlio.Recalc.Tests</c> pins
/// that the evaluation lets it out; only a conversion can show that nothing between there and the
/// handler turns it into FS-11 §2.7 (g)'s refusal. That refusal would not even change the verdict
/// — the host's token stays cancelled, so the next checkpoint stops the run anyway — which is
/// exactly why it would go unseen: the report would carry W8111 with a W2502 beside it, refusing a
/// rule nobody declined to evaluate.</para>
/// <para><b>The engine is this file's own</b>, for the reason
/// <see cref="RecalcCfExpressionEvaluatorFaultTests"/> gives for its: the double in
/// <c>Rendlio.Recalc.Tests</c> is internal to that assembly, and the shipped probe answers
/// differently depending on whether a container build has run beside this host
/// (<see cref="RecalcEngineSources"/>).</para>
/// </remarks>
public sealed class DeferredEngineLoadCancellationTests
{
    /// <summary>FS-04 §5.11's own fixture: one <c>expression</c> rule, so exactly one rule asks.</summary>
    private const string Fixture = "CF/expression-detect";

    /// <summary>
    /// The load's cancellation ends the run as cancelled on both verbs — W8111, exit 4, nothing
    /// written — and the rule that asked is never refused for it.
    /// </summary>
    /// <param name="verb">Which shipped pipeline composes the evaluator.</param>
    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    public void A_cancellation_during_the_load_stops_the_run_rather_than_refusing_the_rule(string verb)
    {
        using var host = new CancellationTokenSource();
        using var engine = new CancellingRecalcEngine(host);
        using var output = new OutputDirectory();

        ConversionOutcome outcome = Run(verb, Input(Fixture), output, () => engine, host.Token);

        engine.Loads.ShouldBe(1, "the fixture's expression rule asked, and that ask is what reached the load.");
        engine.Disposed.ShouldBeTrue(
            "the load owns the engine from the moment the source returns it, so its cancellation "
            + "releases it — nothing else in the run ever held it.");

        outcome.Failure.ShouldBeOfType<OperationCanceledException>();
        outcome.FailureCode.ShouldBe(SecurityWarnings.Cancelled);
        outcome.Status.ShouldBe(ReportStatus.ResourceLimit);
        outcome.ExitCode.ShouldBe(4);
        outcome.Outputs.ShouldBeEmpty();
        output.FileNames().ShouldBeEmpty();

        outcome.Report.Warnings.ShouldNotContain(
            static entry => string.Equals(entry.Code, "W2502", StringComparison.Ordinal),
            "a cancelled load is not FS-11 §2.7 (g)'s unavailable or faulted engine: refusing the "
            + "rule for it would report a refusal nobody made, on a run the host asked to stop.");
    }

    /// <summary>
    /// The control: the same engine over a workbook stating no conditional formatting is never
    /// handed over, so nothing is loaded and nothing cancels — the run completes.
    /// </summary>
    /// <param name="verb">Which shipped pipeline composes the evaluator.</param>
    /// <remarks>
    /// It is what makes the test above about the load its rule asked for rather than about anything
    /// else a pipeline does with an engine source, and it is FS-11 §2.7 (b)'s deferral on the
    /// <c>diagnose</c> root too, which <see cref="CfExpressionConversionTests"/>' counting factory
    /// asserts for <c>convert</c> only. Under an eager composition the source would be called at
    /// composition, and this run would be cancelled before it laid out a page.
    /// </remarks>
    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    public void The_same_engine_is_never_reached_by_a_workbook_stating_no_conditional_formatting(string verb)
    {
        using var host = new CancellationTokenSource();
        using var engine = new CancellingRecalcEngine(host);
        using var output = new OutputDirectory();

        int asked = 0;

        ConversionOutcome outcome = Run(
            verb,
            ConversionRun.InputPath,
            output,
            () =>
            {
                asked++;
                return engine;
            },
            host.Token);

        outcome.Failure.ShouldBeNull();
        asked.ShouldBe(0, "no rule asks, so FS-11 §2.7 (b) never calls the source.");
        engine.Loads.ShouldBe(0);
        host.IsCancellationRequested.ShouldBeFalse(
            "the only thing in this run that cancels is the load, and nothing reached it.");
        outcome.Report.Formulas.ExpressionEvaluator.ShouldBeNull();
    }

    /// <summary>One run of <paramref name="verb"/> over <paramref name="input"/>, under the host's token.</summary>
    /// <param name="verb"><c>convert</c> or <c>diagnose</c>.</param>
    /// <param name="input">The workbook.</param>
    /// <param name="output">Where a <c>convert</c> writes; <c>diagnose</c> writes nothing.</param>
    /// <param name="engineFactory">FS-11 §2.7's engine source, through the pipeline's own overload.</param>
    /// <param name="hostToken">FS-12 §9's host cancellation.</param>
    /// <returns>The protocol's outcome.</returns>
    private static ConversionOutcome Run(
        string verb,
        string input,
        OutputDirectory output,
        Func<IRecalcEngine?> engineFactory,
        CancellationToken hostToken) => verb switch
        {
            "convert" => ConversionEngine.Convert(
                ConversionRun.Request(input, ConversionRun.Options()),
                WorkbookConversion.ForFile(
                    input,
                    ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName)),
                    ConversionRun.Unlicensed,
                    engineFactory),
                static _ => { },
                hostToken),
            "diagnose" => ConversionEngine.Convert(
                new ConversionRequest
                {
                    Input = new InputInfo(new string('0', 64), new FileInfo(input).Length, Path.GetFileName(input)),
                    Mode = ReportMode.Diagnose,
                    Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
                },
                WorkbookInspection.ForFile(input, engineFactory),
                static _ => { },
                hostToken),
            _ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "convert or diagnose"),
        };

    private static string Input(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    /// <summary>
    /// An engine whose workbook load is where the host's interrupt lands — the window RE-1480 moved
    /// from the composition into LAYOUT's rule collection.
    /// </summary>
    /// <param name="host">The host's cancellation, which the load trips before observing the run's token.</param>
    /// <remarks>
    /// The load observes the token it is handed, as FS-11 §4 requires of every adapter call, and
    /// that token is the run's governor's — linked to the host's, so tripping the host is what
    /// cancels it. A load that found the token uncancelled would fault instead, which the
    /// evaluation reports as (g) case 2: the first test above would then fail on the refusal it
    /// forbids, rather than pass on a cancellation that never happened.
    /// </remarks>
    private sealed class CancellingRecalcEngine(CancellationTokenSource host) : IRecalcEngine
    {
        /// <summary>How many times <see cref="LoadWorkbook"/> was reached.</summary>
        internal int Loads { get; private set; }

        /// <summary>Whether <see cref="Dispose"/> ran.</summary>
        internal bool Disposed { get; private set; }

        public Rendlio.Recalc.EngineInfo Info { get; } = new("fakecalc", "1.2.3", 1);

        public RecalcProfile SupportedFunctions() => RecalcProfile.Published;

        public IWorkbookHandle LoadWorkbook(WorkbookModel model, CancellationToken cancellationToken)
        {
            Loads++;
            host.Cancel();
            cancellationToken.ThrowIfCancellationRequested();

            throw new InvalidOperationException(
                "the run's token was not cancelled with the host's, so this load faulted instead");
        }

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

        public PreparedExpression PrepareExpression(
            IWorkbookHandle workbook,
            int sheetIndex,
            CellRef origin,
            string formulaText) =>
            throw new NotSupportedException("never reached: the load ahead of it is cancelled.");

        public IReadOnlyList<EngineValue> EvaluateExpressions(
            IWorkbookHandle workbook,
            PreparedExpression expression,
            IReadOnlyList<CellRef> cells,
            EvalOptions options,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException("never reached: the load ahead of it is cancelled.");

        public void Dispose() => Disposed = true;
    }
}
