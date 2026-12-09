using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <see cref="RecalcCfExpressionEvaluator"/>'s own contract — the shipped adapter, held to what its
/// documentation promises a caller rather than to what one conversion happens to ask of it.
/// </summary>
/// <remarks>
/// <para><b>Why the type directly and not only through a conversion.</b>
/// <see cref="CfExpressionConversionTests"/> runs the bytes a user would hand the CLI, which is the
/// claim that matters and the one no unit test can make. What it cannot reach is the half of this
/// class's surface the pipeline never exercises: the lifetime, which the pipeline only ever walks in
/// the one legal order, and the argument checks, which the pipeline is written not to trip. This is
/// a <c>public sealed</c> type on a shipped assembly, so both are a consumer's contract and neither
/// had an assertion.</para>
/// <para><b>What "the engine is unavailable" means here, and why it is stated rather than
/// assumed.</b> Every test below but one composes the evaluator over
/// <see cref="RecalcEngineSources.None"/> — FS-11 §2.7 (g) case 1 by construction — so every formula
/// is refused at preflight whatever is on the box. That is deliberate:
/// <see cref="RecalcCfExpressionEvaluator.Create"/> with no factory composes the shipped native
/// adapter, whose probe finds a library or does not depending on whether a container build has run,
/// and <see cref="RecalcEngineSources"/> sets out why a suite inside <c>rendlio.sln</c> may not let
/// that decide a verdict. Where a member's behaviour would differ with an engine behind it the test
/// says so rather than pretending to cover the other side.</para>
/// <para><b>The one exception is the guard on the composition itself.</b>
/// <see cref="The_default_composition_reaches_the_native_engine_rather_than_refusing_unprobed"/>
/// uses no factory, because its whole subject is what the shipped default does — and it is written
/// to hold in both worlds.</para>
/// </remarks>
public sealed class RecalcCfExpressionEvaluatorContractTests
{
    /// <summary>FS-04 §5.11's origin for these tests — any anchor; none of them is about which.</summary>
    private static readonly CellRef Anchor = new(1, 1);

    /// <summary>A formula, verbatim. Never parsed here: the preflight refuses it before anything reads it.</summary>
    private const string Expression = "=WEEKDAY(D$1,2)>5";

    [Fact]
    public void Create_refuses_a_null_workbook_or_a_null_governor()
    {
        // Both are documented `ArgumentNullException`, and both are things a composition root could
        // plausibly hand over unset — the model before the load ran, the governor before the run
        // was armed. A NullReferenceException out of FormattingEvaluation.Create instead would name
        // neither.
        using ResourceGovernor governor = Governor();

        Should.Throw<ArgumentNullException>(
            () => RecalcCfExpressionEvaluator.Create(null!, ReferenceDate, governor))
            .ParamName.ShouldBe("workbook");

        Should.Throw<ArgumentNullException>(
            () => RecalcCfExpressionEvaluator.Create(Workbook(), ReferenceDate, null!))
            .ParamName.ShouldBe("governor");
    }

    [Fact]
    public void A_rule_nothing_was_prepared_for_leaves_the_report_object_absent()
    {
        // FS-11 §2.7 (h) rule 1: the object is present "whenever the engine was *asked* for
        // something", and `Rule` is not that ask — it opens the handle the ask is made through.
        // Publishing an `expressionEvaluator` object here would say the engine had been asked about
        // a rule that turned out to need no formula evaluated.
        using ResourceGovernor governor = Governor();
        using RecalcCfExpressionEvaluator evaluator = Create(governor);

        evaluator.ExpressionEvaluator.ShouldBeNull();

        evaluator.Rule(0, Anchor);

        evaluator.ExpressionEvaluator.ShouldBeNull(
            "opening a handle asks the engine for nothing, so it records nothing");
    }

    [Fact]
    public void Preflight_refuses_every_formula_and_names_this_build_as_the_cause()
    {
        // FS-11 §2.7 (g) case 1 at the adapter. The conversion test asserts the same cause off the
        // report's W2502 text; this asserts it at the seam, where the two halves FS-04 §5.11 splits
        // {reason} into are still separate values — so a refusal that carried the right words with
        // the wrong split would be caught here rather than read as prose.
        using ResourceGovernor governor = Governor();
        using RecalcCfExpressionEvaluator evaluator = Create(governor);

        CfPreparedExpression? prepared =
            evaluator.Prepare(evaluator.Rule(0, Anchor), Expression, out CfExpressionRefusal? refusal);

        prepared.ShouldBeNull();
        refusal.ShouldNotBeNull();
        refusal.Reason.ShouldBe("engine unavailable: " + RecalcEngineSources.NoneDetail);
        refusal.BelongsToTheWholeRule.ShouldBeTrue(
            "FS-04 §5.11 states a cause that belongs to the rule as a whole alone, because naming a "
            + "construct would suggest the rule's other formulas were fine");
    }

    [Fact]
    public void The_default_composition_reaches_the_native_engine_rather_than_refusing_unprobed()
    {
        // RE-1460, and the only test in this file that uses the shipped default. FS-11 §2.7's
        // opening sentence makes the formatting scope run "with no flag, whenever the native engine
        // is available", and what this build did instead was decide there was none WITHOUT LOOKING:
        // `Create` took the null-factory branch and reported the engine unavailable before anything
        // probed `runtimes/<rid>/native/`. So a shim built and staged beside the binary changed
        // nothing, on either shipped pipeline.
        //
        // The claim is asserted in a form that holds in BOTH worlds, because which one this host is
        // in depends on whether a container build has run and must never decide a verdict inside
        // rendlio.sln (see RecalcEngineSources). Either the probe found a library and the engine
        // names itself — FS-11 §2.7 (h) rule 2's non-null identity — or it did not and the refusal
        // carries the adapter's own cause, which names the library, the export or the assembly that
        // could not answer. Refusing with neither is the defect, and is what this test fails on.
        using ResourceGovernor governor = Governor();
        using var evaluator = RecalcCfExpressionEvaluator.Create(Workbook(), ReferenceDate, governor);

        evaluator.Prepare(evaluator.Rule(0, Anchor), Expression, out CfExpressionRefusal? refusal);

        ExpressionEvaluatorReport report = evaluator.ExpressionEvaluator.ShouldNotBeNull(
            "FS-11 §2.7 (h) rule 1: the object is present whenever the engine was asked for "
            + "something, and an ask that failed at load is still an ask.");

        string cause = refusal?.Reason ?? string.Empty;

        cause.ShouldNotBe(
            "engine unavailable: " + RecalcCfExpressionEvaluator.NoEngineDetail,
            "that constant is the composition's last resort for an adapter that answered 'no "
            + "engine' with no reason. Reading it back here means the adapter was never asked — "
            + "which is the state RE-1460 fixed.");

        cause.ShouldNotBe(
            "engine unavailable: " + RecalcEngineSources.NoneDetail,
            "the shipped default is not a factory that answers nothing; it is one that looks.");

        // And whatever it says, it says it without naming this machine. The cause reaches the
        // compat report as FS-04 §5.11's {reason}, and FS-00 §3 R4 makes a report a function of the
        // input bytes and the options alone — an application base in it would make one file's report
        // differ between two boxes, and would put a host path in a user-facing artefact that
        // FS-10 §7.1 keeps every other path out of. ShimLibrary names the probed locations relative
        // to that base for this reason.
        cause.ShouldNotContain(AppContext.BaseDirectory, Case.Sensitive);

        (report.Name is not null || cause.Contains("recalc", StringComparison.OrdinalIgnoreCase))
            .ShouldBeTrue(
                "the shipped composition either produced an engine and named it, or looked for one "
                + "and said what it could not use — every cause the adapter builds names the "
                + "library, the ABI export or the assembly. A refusal naming none of them is a "
                + "composition that never probed. (A third reading of a red here: a shim IS beside "
                + "this test host and is broken — a truncated artefact, the wrong architecture, a "
                + "wrong ABI revision. The message above carries which.)");
    }

    [Fact]
    public void A_rule_stating_several_formulas_is_one_rule_in_the_report()
    {
        // FS-11 §2.7 (h) rule 3, at the level the count is taken: `prepared` counts rules and the
        // other four are "dispositions of a rule, one each and none in two". A `between` rule states
        // two computed operands and a colour scale up to three `formula` thresholds, so a count
        // taken per *call* would put this one rule in `refused` three times.
        //
        // The conversion-level assertion of the same rule is on CF/cfvo-formula, whose blocks state
        // five formulas across three rules. This one needs no workbook to state the shape, which is
        // what makes it the regression pin: it fails on the arithmetic alone.
        using ResourceGovernor governor = Governor();
        using RecalcCfExpressionEvaluator evaluator = Create(governor);

        CfExpressionAsk rule = evaluator.Rule(0, Anchor);
        evaluator.Prepare(rule, Expression, out _);
        evaluator.Prepare(rule, "=$A$1", out _);
        evaluator.Prepare(rule, "=$B$1", out _);

        ExpressionEvaluatorReport report = evaluator.ExpressionEvaluator.ShouldNotBeNull();

        report.Refused.ShouldBe(1, "three formulas, one rule");
        report.Prepared.ShouldBe(0, "no rule got past the preflight on this build");
        (report.Evaluated + report.Partial + report.Refused + report.Skipped).ShouldBe(1);
    }

    [Fact]
    public void Two_rules_are_two_asks()
    {
        // The other direction of the same arithmetic, and the control that stops the assertion above
        // from passing against a counter that never moves past one.
        using ResourceGovernor governor = Governor();
        using RecalcCfExpressionEvaluator evaluator = Create(governor);

        evaluator.Prepare(evaluator.Rule(0, Anchor), Expression, out _);
        evaluator.Prepare(evaluator.Rule(0, new CellRef(4, 2)), Expression, out _);

        evaluator.ExpressionEvaluator.ShouldNotBeNull().Refused.ShouldBe(2);
    }

    [Fact]
    public void Every_member_refuses_a_disposed_evaluator_and_a_second_dispose_is_a_no_op()
    {
        // The evaluation behind this adapter holds the engine and the workbook handle, which are
        // native resources at every milestone that has one — so a call after Dispose would hand a
        // freed handle to the shim. All four members state `ObjectDisposedException` and all four
        // are asserted, because a guard is per member and three of four is a hole rather than a
        // pattern.
        using ResourceGovernor governor = Governor();
        RecalcCfExpressionEvaluator evaluator = Create(governor);
        CfExpressionAsk rule = evaluator.Rule(0, Anchor);

        evaluator.Dispose();

        Should.Throw<ObjectDisposedException>(() => evaluator.Rule(0, Anchor));
        Should.Throw<ObjectDisposedException>(() => evaluator.Prepare(rule, Expression, out _));
        Should.Throw<ObjectDisposedException>(
            () => evaluator.Evaluate(Foreign(), [Anchor], static _ => true, CancellationToken.None, out _));
        Should.Throw<ObjectDisposedException>(() => evaluator.EvaluateAt(Foreign(), Anchor, out _));

        // The last two are handed an expression this evaluator did not prepare — which it would
        // otherwise reject as foreign — and still answer `ObjectDisposedException`, because the
        // disposal guard runs first. It has to: a freed handle is not something to reach past.

        // And the second Dispose releases nothing a second time. The conversion disposes this in a
        // `finally` after LAYOUT, so a `using` around it in a caller that also disposes explicitly
        // is the ordinary shape rather than a misuse.
        Should.NotThrow(evaluator.Dispose);
    }

    [Fact]
    public void A_handle_or_an_expression_from_another_evaluator_is_refused()
    {
        // FS-11 §4 makes the parse the engine's own and binds it to that engine's workbook handle,
        // so a token from elsewhere has nothing here to evaluate against. Counting its rule here
        // would also split one rule across two reports, which is what (h) rule 3's "one each and
        // none in two" forbids.
        using ResourceGovernor governor = Governor();
        using RecalcCfExpressionEvaluator evaluator = Create(governor);

        Should.Throw<ArgumentException>(() => evaluator.Prepare(new ForeignAsk(), Expression, out _))
            .ParamName.ShouldBe("rule");

        Should.Throw<ArgumentException>(
            () => evaluator.Evaluate(Foreign(), [Anchor], static _ => true, CancellationToken.None, out _))
            .ParamName.ShouldBe("expression");

        Should.Throw<ArgumentException>(() => evaluator.EvaluateAt(Foreign(), Anchor, out _))
            .ParamName.ShouldBe("expression");

        // The foreign handle is rejected rather than silently counted, so it moves no count either.
        evaluator.ExpressionEvaluator.ShouldBeNull();
    }

    [Fact]
    public void The_reference_arguments_each_member_documents_are_checked()
    {
        using ResourceGovernor governor = Governor();
        using RecalcCfExpressionEvaluator evaluator = Create(governor);

        CfExpressionAsk rule = evaluator.Rule(0, Anchor);

        Should.Throw<ArgumentNullException>(() => evaluator.Prepare(null!, Expression, out _))
            .ParamName.ShouldBe("rule");
        Should.Throw<ArgumentNullException>(() => evaluator.Prepare(rule, null!, out _))
            .ParamName.ShouldBe("formulaText");
        Should.Throw<ArgumentNullException>(
            () => evaluator.Evaluate(null!, [Anchor], static _ => true, CancellationToken.None, out _))
            .ParamName.ShouldBe("expression");
        Should.Throw<ArgumentNullException>(
            () => evaluator.Evaluate(Foreign(), null!, static _ => true, CancellationToken.None, out _))
            .ParamName.ShouldBe("cells");
        Should.Throw<ArgumentNullException>(
            () => evaluator.Evaluate(Foreign(), [Anchor], null!, CancellationToken.None, out _))
            .ParamName.ShouldBe("spend");
        Should.Throw<ArgumentNullException>(() => evaluator.EvaluateAt(null!, Anchor, out _))
            .ParamName.ShouldBe("expression");
    }

    [Fact]
    public void The_same_inputs_compose_the_same_refusal_twice()
    {
        // FS-00 §3 R4 at the seam. The adapter reads no clock and no locale — FS-04 §5.7's R arrives
        // resolved — so two evaluators over one model say the same thing about the same formula,
        // cause included.
        using ResourceGovernor governor = Governor();
        using RecalcCfExpressionEvaluator first = Create(governor);
        using RecalcCfExpressionEvaluator second = Create(governor);

        first.Prepare(first.Rule(0, Anchor), Expression, out CfExpressionRefusal? one);
        second.Prepare(second.Rule(0, Anchor), Expression, out CfExpressionRefusal? two);

        one.ShouldBe(two);
        first.ExpressionEvaluator.ShouldBe(second.ExpressionEvaluator);
    }

    /// <summary>FS-04 §5.7's R for these tests — a stated date, which is §5.7's first branch.</summary>
    private static DateOnly ReferenceDate { get; } = new(2026, 9, 11);

    /// <summary>
    /// The adapter over a stated FS-11 §2.7 (g) case 1: a factory that produces no engine, so the
    /// tests below read the same on a box carrying the shim and on one that does not.
    /// </summary>
    /// <param name="governor">The run's governor.</param>
    /// <returns>The evaluator. The caller disposes it.</returns>
    private static RecalcCfExpressionEvaluator Create(ResourceGovernor governor) =>
        RecalcCfExpressionEvaluator.Create(
            Workbook(),
            ReferenceDate,
            governor,
            RecalcEngineSources.None);

    /// <summary>A governor over the default FS-12 §5 limits. The caller disposes it.</summary>
    private static ResourceGovernor Governor() => new(ResourceLimits.Defaults, CancellationToken.None);

    /// <summary>
    /// A model with one empty sheet — enough to index and to carry a date system, which is all
    /// <see cref="RecalcCfExpressionEvaluator.Create"/> reads off it on this build.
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

    /// <summary>An expression no evaluator here produced — FS-11 §4's "the engine's own" from outside.</summary>
    private static ForeignExpression Foreign() => new(new ForeignAsk(), Expression);

    /// <summary>A handle from nowhere. The seam's types are abstract, which is what makes one possible.</summary>
    private sealed class ForeignAsk() : CfExpressionAsk(0, Anchor);

    /// <summary>An expression bound to <see cref="ForeignAsk"/> and to no evaluator.</summary>
    private sealed class ForeignExpression(CfExpressionAsk ask, string formulaText)
        : CfPreparedExpression(ask, formulaText);
}
