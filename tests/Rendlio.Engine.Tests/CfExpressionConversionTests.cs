using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-04 §5.11's engine seam through the whole conversion — the claim no unit test can make:
/// a workbook stating CF expressions converts, on a build with no formula engine, with an honest
/// per-rule refusal that names why.
/// </summary>
/// <remarks>
/// <para><b>Why the whole command and not the evaluator directly.</b> <c>Rendlio.Layout.Tests</c>
/// can prove the seam is read and that a fake reaches every branch of it; what it cannot prove is
/// that the host <em>composes</em> one — a seam nobody fills refuses every rule with exactly the
/// message a seam that is filled and unavailable does, and the two are indistinguishable from below.
/// These run the same bytes a user would hand the CLI.</para>
/// <para><b>The refusal is the expected state, not a failure.</b> FS-11 §2.7 (g) case 1 is "no
/// engine instance was ever produced", the adapter that produces one is a different phase of
/// RE-1153, and §2.7's whole disposition for that state is that the rule is refused, the cause is
/// reported and the conversion finishes. So a page is written, an exit code is given, and the reason
/// is on the report.</para>
/// </remarks>
public sealed class CfExpressionConversionTests
{
    /// <summary>FS-04 §5.11's own fixture: one <c>expression</c> rule over an ordinary one.</summary>
    private const string Fixture = "CF/expression-detect";

    [Fact]
    public void A_conversion_with_no_formula_engine_completes_and_names_the_cause()
    {
        // The DoD sentence of the front that landed the seam, asserted end to end: the document is
        // written, the rule is refused once, and W2502's {reason} says why rather than leaving
        // FS-04 §5.11's hole empty.
        using ConversionRunResult run = ConversionRun.Run(path: Input());

        run.Outcome.Failure.ShouldBeNull();
        File.Exists(run.Output.PathTo(ConversionRun.DocumentName)).ShouldBeTrue();

        ReportWarning warning = run.Report.Warnings
            .Where(static entry => string.Equals(entry.Code, "W2502", StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldStartWith("CF expression not evaluated (engine unavailable: ");
        warning.Message.ShouldContain(RecalcCfExpressionEvaluator.NoEngineDetail, Case.Sensitive);
        warning.Message.ShouldEndWith("); rule not applied");

        // And the cause is the HOST's, not the seam's own "nobody composed one" — the two details
        // are different strings on purpose, and this is what tells them apart from above.
        warning.Message.ShouldNotContain(CfUnavailableExpressionEvaluatorDetail(), Case.Sensitive);
    }

    [Fact]
    public void The_refused_rule_is_unsupported_and_takes_the_run_to_exit_2()
    {
        // FS-09 §4's ladder over §5.11's disposition: "present in the file, not rendered" is
        // `unsupported`, and an `unsupported` occurrence is exit 2. The neighbouring ordinary rule
        // still claims its facets, which is what makes the refusal per rule rather than per file.
        using ConversionRunResult run = ConversionRun.Run(path: Input());

        FeatureEntry entry = run.Report.Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_CF_Expression, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);

        run.Report.Result.ExitCode.ShouldBe(2);
        run.Report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Fact]
    public void The_formula_block_carries_FS_11s_expression_evaluator_object()
    {
        // FS-11 §2.7 (h) rule 1: "the object is present whenever the engine was *asked* for
        // something, and an ask that failed at load is still an ask". One rule needed the engine, so
        // the object is there; rule 2 makes the identity fields null in (g) case 1 — "the one state
        // in which no handle was ever produced" — and `refused: 1` is what records the ask.
        using ConversionRunResult run = ConversionRun.Run(path: Input());

        ExpressionEvaluatorReport evaluator = run.Report.Formulas.ExpressionEvaluator.ShouldNotBeNull();

        evaluator.Name.ShouldBeNull();
        evaluator.Version.ShouldBeNull();
        evaluator.Prepared.ShouldBe(0);
        evaluator.Evaluated.ShouldBe(0);
        evaluator.Partial.ShouldBe(0);
        evaluator.Refused.ShouldBe(1);
        evaluator.Skipped.ShouldBe(0);
    }

    [Fact]
    public void A_workbook_with_no_expression_formatting_carries_no_such_object()
    {
        // (h) rule 1's other half: "It is absent only when no rule needed it, so a workbook with no
        // expression formatting produces the report it produces today, byte for byte." The default
        // fixture states no CF at all, so nothing ever asks.
        using ConversionRunResult run = ConversionRun.Run();

        run.Report.Formulas.ExpressionEvaluator.ShouldBeNull();
        run.Report.Warnings.ShouldNotContain(static entry =>
            string.Equals(entry.Code, "W2502", StringComparison.Ordinal));
    }

    [Fact]
    public void The_same_bytes_refuse_the_same_way_twice()
    {
        // FS-00 §3 R4. The seam reads no clock and no locale, and FS-11 §2.7 (d) binds the run's
        // reference date rather than a host one — so two conversions of one file say the same thing
        // about the same rule, including the cause.
        using ConversionRunResult first = ConversionRun.Run(path: Input());
        using ConversionRunResult second = ConversionRun.Run(path: Input());

        Messages(first).ShouldBe(Messages(second), Case.Sensitive);
        first.Report.Formulas.ExpressionEvaluator.ShouldBe(second.Report.Formulas.ExpressionEvaluator);
    }

    /// <summary>
    /// The tail of the detail <c>Rendlio.Layout</c> puts on a run that composed <em>no</em>
    /// evaluator at all — the state this test exists to rule out.
    /// </summary>
    /// <remarks>
    /// Quoted rather than named because the constant is <c>internal</c> to that assembly and this
    /// one is not its friend. It is a short distinctive phrase, and the two details are deliberately
    /// different strings: one says the host composed nothing, the other says the host composed an
    /// evaluator with no engine behind it, and only the second is true here.
    /// </remarks>
    private static string CfUnavailableExpressionEvaluatorDetail() => "composed for this run";

    private static IReadOnlyList<string> Messages(ConversionRunResult run) =>
    [
        .. run.Report.Warnings
            .Where(static entry => string.Equals(entry.Code, "W2502", StringComparison.Ordinal))
            .Select(static entry => entry.Message),
    ];

    private static string Input() => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");
}
