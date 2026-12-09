using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-11 §2.7's engine source as the two <b>shipped</b> composition roots choose it — the claim
/// RE-1460 is about, asserted through the public overloads a consumer and the CLI actually call.
/// </summary>
/// <remarks>
/// <para><b>Why this is not covered by the evaluator's own contract suite.</b>
/// <c>RecalcCfExpressionEvaluatorContractTests</c> pins that
/// <see cref="RecalcCfExpressionEvaluator.Create"/> <em>with no factory</em> reaches the native
/// adapter. What it cannot see is which factory a pipeline hands it: the internal overloads
/// <see cref="RecalcEngineSources"/> exists for take one, every other run in this assembly states
/// <see cref="RecalcEngineSources.None"/> through them, and the public overloads that pass
/// <see langword="null"/> — the shipped composition, and the line the defect lived on — are then
/// reached by no run that converts anything. Rewiring all four of them to supply a factory
/// answering <see langword="null"/> restores the reported defect in full (every <c>expression</c>
/// rule refused on both verbs whatever is staged) and leaves this solution green, which is what
/// these two tests are here to stop.</para>
/// <para><b>Why they may use the shipped default at all.</b>
/// <see cref="RecalcEngineSources"/> states the rule as a choice — state the source, <em>or</em>
/// assert something true in both worlds — and these take the second arm, for the same reason its
/// one existing exception does: the subject <em>is</em> the default. <c>artifacts/native/</c> is
/// git-ignored, so a fresh checkout finds no library and a CI runner finds one, and everything
/// asserted below holds either way. What is ruled out is the third state, which is neither world:
/// a root that composed a factory of its own, or one that reported the engine unavailable without
/// probing for it.</para>
/// </remarks>
public sealed class ShippedEngineCompositionTests
{
    /// <summary>FS-04 §5.11's own fixture: one <c>expression</c> rule, so exactly one rule asks.</summary>
    private const string Fixture = "CF/expression-detect";

    [Fact]
    public void The_shipped_convert_root_reaches_the_native_adapter()
    {
        // WorkbookConversion.ForFile's THREE-argument overload — the one Rendlio.Cli's convert verb
        // calls, and the one whose engineFactory RE-1460 wired.
        using var output = new OutputDirectory();
        string input = Input();

        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(input, ConversionRun.Options()),
            WorkbookConversion.ForFile(
                input,
                ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName)),
                ConversionRun.Unlicensed),
            static _ => { });

        outcome.Failure.ShouldBeNull();
        TheEngineWasProbedFor(outcome.Report);
    }

    [Fact]
    public void The_shipped_diagnose_root_reaches_it_the_same_way()
    {
        // WorkbookInspection.ForFile's ONE-argument overload, and the half of the defect a convert
        // test cannot see: FS-11 §2.7's two pipelines compose the evaluator separately, so one file's
        // bytes reaching a different rung from `diagnose` than from `convert` is a wiring both roots
        // have to be asserted for. It was the second of the two sites RE-1460 named.
        string input = Input();

        ConversionOutcome outcome = ConversionEngine.Convert(
            new ConversionRequest
            {
                Input = new InputInfo(new string('0', 64), new FileInfo(input).Length, Path.GetFileName(input)),
                Mode = ReportMode.Diagnose,
                Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
            },
            WorkbookInspection.ForFile(input),
            static _ => { });

        outcome.Failure.ShouldBeNull();
        TheEngineWasProbedFor(outcome.Report);
    }

    /// <summary>
    /// FS-11 §2.7's disposition for a root that composed the shipped adapter, in the one form that
    /// holds whether or not a library is beside this test host.
    /// </summary>
    /// <param name="report">The sealed report of a run over <see cref="Fixture"/>.</param>
    /// <remarks>
    /// Either the probe found a library and §2.7 (h) rule 2's identity is filled, or it found none
    /// and (g) case 1's cause is the adapter's own — which names what it looked for. Neither is true
    /// of a root that supplied a factory answering nothing, and neither is true of one that reported
    /// the engine unavailable before looking; those are the two shapes the negatives below name.
    /// </remarks>
    private static void TheEngineWasProbedFor(CompatibilityReport report)
    {
        // FS-11 §2.7 (h) rule 1: the fixture states an expression rule, so the engine was asked for
        // something on either pipeline and the object is present. Without this the two disjuncts
        // below could both be satisfied by a run that never reached the seam at all.
        ExpressionEvaluatorReport evaluator = report.Formulas.ExpressionEvaluator.ShouldNotBeNull(
            "CF/expression-detect states one `expression` rule, and an ask that failed at load is "
            + "still an ask — a null object here means the run never reached FS-04 §5.11's seam.");

        IReadOnlyList<string> causes =
        [
            .. report.Warnings
                .Where(static entry => string.Equals(entry.Code, "W2502", StringComparison.Ordinal))
                .Select(static entry => entry.Message),
        ];

        foreach (string cause in causes)
        {
            // The string RecalcEngineSources.None earns. It can only reach a report through a
            // factory that was CALLED and answered null — so reading it back off a run made through
            // a public overload means that overload composed a factory rather than the adapter,
            // which is the defect restored.
            cause.ShouldNotContain(
                RecalcEngineSources.NoneDetail,
                Case.Sensitive,
                "the shipped roots pass no factory of their own; this cause belongs to a supplied "
                + "one that answered nothing.");

            // And the composition's last resort, which is what an adapter answering "no engine"
            // with no reason earns — including a `Create` that decided against the engine without
            // probing, which is the state RE-1460 fixed.
            cause.ShouldNotContain(
                RecalcCfExpressionEvaluator.NoEngineDetail,
                Case.Sensitive,
                "the adapter documents a detail on every false; this one means it was not asked.");

            // FS-00 §3 R4: the cause is published as FS-04 §5.11's {reason}, so it may not name the
            // machine that produced it. FS-10 §7.1 keeps every other path out of the report.
            cause.ShouldNotContain(AppContext.BaseDirectory, Case.Sensitive);
        }

        bool named = evaluator.Name is not null;
        bool probed = causes.Count > 0
            && causes.All(static cause => cause.Contains("recalc", StringComparison.OrdinalIgnoreCase));

        (named || probed).ShouldBeTrue(
            "the shipped root either produced an engine and named it (FS-11 §2.7 (h) rule 2) or "
            + "looked for one and said what it could not use — every cause the adapter builds names "
            + "the library, the ABI export or the assembly. Neither means this root composed "
            + "something else, or refused unprobed. (A third reading of a red: a shim IS beside this "
            + "test host and is broken — the causes above carry which.)");
    }

    private static string Input() => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");
}
