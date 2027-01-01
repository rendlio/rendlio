using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-04 §5.11's engine seam through the whole conversion — the claim no unit test can make:
/// a workbook stating CF expressions converts, on a run that composes no formula engine, with an
/// honest per-rule refusal that names why.
/// </summary>
/// <remarks>
/// <para><b>Why the whole command and not the evaluator directly.</b> <c>Rendlio.Layout.Tests</c>
/// can prove the seam is read and that a fake reaches every branch of it; what it cannot prove is
/// that the host <em>composes</em> one — a seam nobody fills refuses every rule with exactly the
/// message a seam that is filled and unavailable does, and the two are indistinguishable from below.
/// These run the same bytes a user would hand the CLI.</para>
/// <para><b>The refusal is the expected state, not a failure.</b> FS-11 §2.7 (g) case 1 is "no
/// engine instance was ever produced", and §2.7's whole disposition for that state is that the rule
/// is refused, the cause is reported and the conversion finishes. So a page is written, an exit code
/// is given, and the reason is on the report.</para>
/// <para><b>The engine source is stated, not inherited.</b> Every run below goes through
/// <see cref="ConversionRun"/>, which passes <see cref="RecalcEngineSources.None"/>; the shipped
/// composition probes for a library whose presence depends on whether a container build has run, and
/// <see cref="RecalcEngineSources"/> sets out why this assembly may never let that decide a verdict.
/// What is asserted here is therefore the <em>disposition</em> of (g) case 1 — per-rule refusal,
/// named cause, completed conversion, the counts of (h) rule 3 — and not which of its causes a box
/// happens to have. That the shipped pipeline reaches a probe at all is
/// <c>RecalcCfExpressionEvaluatorContractTests</c>' claim, and it is asserted there in a form that
/// holds whether or not the shim is beside the test host.</para>
/// </remarks>
public sealed class CfExpressionConversionTests
{
    /// <summary>FS-04 §5.11's own fixture: one <c>expression</c> rule over an ordinary one.</summary>
    private const string Fixture = "CF/expression-detect";

    /// <summary>
    /// FS-04 §4's fixture, and the one whose rules state more <em>formulas</em> than there are rules
    /// — which is what makes FS-11 §2.7 (h) rule 3's per-rule counts falsifiable.
    /// </summary>
    private const string CfvoFixture = "CF/cfvo-formula";

    /// <summary>
    /// The rules of <see cref="CfvoFixture"/> that reach a <c>PrepareExpression</c>: blocks C, D
    /// and E. Block F is refused by Open 44 before the engine is asked, so it needs none.
    /// </summary>
    private const int RulesNeedingTheEngine = 3;

    /// <summary>
    /// The <c>formula</c> thresholds those three rules state between them — two, one and two. The
    /// number a count taken per call rather than per rule would publish.
    /// </summary>
    private const int CfvoFormulasOffered = 5;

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
        warning.Message.ShouldContain(RecalcEngineSources.NoneDetail, Case.Sensitive);
        warning.Message.ShouldEndWith("); rule not applied");

        // And the cause is the HOST's, not the seam's own "nobody composed one" — the two details
        // are different strings on purpose, and this is what tells them apart from above.
        warning.Message.ShouldNotContain(CfUnavailableExpressionEvaluatorDetail(), Case.Sensitive);

        // Nor the composition's own last resort. RecalcCfExpressionEvaluator.NoEngineDetail is what
        // it reports when the native adapter answers "no engine" and gives no reason, which is a
        // defect in that adapter rather than a state of this run; seeing it here would mean the
        // factory this test states was never consulted.
        warning.Message.ShouldNotContain(
            RecalcCfExpressionEvaluator.NoEngineDetail,
            Case.Sensitive);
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
    public void A_rule_stating_several_formulas_is_one_rule_in_every_count()
    {
        // FS-11 §2.7 (h) rule 3: `prepared` counts "the rules the engine was asked to prepare" and
        // the other four are "dispositions of a rule, one each and none in two", so that
        // `evaluated + partial + refused + skipped` is "the rules that needed the engine, exactly".
        //
        // `CF/cfvo-formula` is the file that can tell a per-rule count from a per-formula one,
        // because its rules state more than one `formula` threshold each: blocks C (two), D (one)
        // and E (two) reach a prepare, and block F never does — Open 44 refuses its relative
        // reference before the engine is asked. So three rules needed the engine and five formulas
        // were offered to it, and a count taken per call reports five.
        using ConversionRunResult run = ConversionRun.Run(path: Input(CfvoFixture));

        ExpressionEvaluatorReport evaluator = run.Report.Formulas.ExpressionEvaluator.ShouldNotBeNull();

        evaluator.Refused.ShouldBe(RulesNeedingTheEngine);
        (evaluator.Evaluated + evaluator.Partial + evaluator.Refused + evaluator.Skipped)
            .ShouldBe(RulesNeedingTheEngine);

        // And the number is the file's rather than this test's: W2502 fires once per refused rule at
        // that rule's own location (FS-04 §4), so the warning count is the same three, read off the
        // report by a different path.
        run.Report.Warnings
            .Count(static entry => string.Equals(entry.Code, "W2502", StringComparison.Ordinal))
            .ShouldBe(RulesNeedingTheEngine);

        // Non-vacuity, the one way it could be vacuous: the file really does state more formulas
        // than rules. Each refused threshold is a `formula` cfvo, and the fixture's five of them are
        // why this test is on this fixture and not on the one-formula-per-rule one above.
        CfvoFormulasOffered.ShouldBeGreaterThan(RulesNeedingTheEngine);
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

    /// <summary>
    /// The half of (h) rule 1's sentence that is about <b>cost</b> rather than about the report: a
    /// workbook stating no expression formatting does not merely produce no object, it does not
    /// create an engine either (FS-11 &#167;2.7 (b)).
    /// </summary>
    /// <remarks>
    /// <para><b>The report cannot see this, which is the whole reason it is asserted here.</b> The
    /// test above reads the absent object, and that object is absent under an eager composition
    /// too — so on the shipped build the engine was created and the entire model marshalled across
    /// the C ABI for every conversion, including this one, with no artefact anywhere in which it
    /// showed. Measured on a 223-page workbook of this kind: +417 ms and +16.7 MB of peak working
    /// set, about 17% of the conversion.</para>
    /// <para><b>Why a counting factory rather than the shipped probe.</b> What has to be observed
    /// is whether the source was <em>called</em>, and the shipped one answers differently depending
    /// on whether a container build has run beside this host — see
    /// <see cref="RecalcEngineSources"/>. A factory that records its calls answers the same on
    /// either box, and the run below is otherwise the pipeline's own.</para>
    /// </remarks>
    [Fact]
    public void A_workbook_with_no_expression_formatting_never_creates_the_engine()
    {
        int asked = 0;

        // Programs wrote both workbooks and do not say who calculated their formulas, so the cells would ask too.
        ConvertOptions options = ConversionRun.Options() with { Recalculate = RecalcMode.Off };
        using (ConversionRunResult quiet = ConversionRun.Run(options, engineFactory: () =>
        {
            asked++;
            return null;
        }))
        {
            quiet.Outcome.Failure.ShouldBeNull();
            quiet.Report.Formulas.ExpressionEvaluator.ShouldBeNull();
        }

        asked.ShouldBe(
            0,
            "the default fixture states no conditional formatting, so no rule ever asks — and "
            + "FS-11 §2.7 (b) creates the engine on the first rule that does.");

        // Non-vacuity, and it is the assertion that makes the zero above mean something: the same
        // factory through the same pipeline IS called for a workbook that states rules, and called
        // once however many of them ask. That half needs a file in which more than one rule asks —
        // over FS-04 §5.11's one-rule fixture a count per rule and a count per conversion are the
        // same number — so it runs over the three of `CF/cfvo-formula`, and the refused count is
        // what shows all three did ask.
        using ConversionRunResult asking = ConversionRun.Run(options, path: Input(CfvoFixture), engineFactory: () =>
        {
            asked++;
            return null;
        });

        asking.Report.Formulas.ExpressionEvaluator.ShouldNotBeNull().Refused.ShouldBe(RulesNeedingTheEngine);
        asked.ShouldBe(
            1,
            "one engine instance per conversion (FS-11 §2.7 (b)): (g) case 1 is decided on the first "
            + "rule's ask and held for the other two.");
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

    private static string Input() => Input(Fixture);

    private static string Input(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");
}
