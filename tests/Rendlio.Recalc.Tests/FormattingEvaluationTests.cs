using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// FS-11 §2.7 (b), (d), (e), (f) and (h): how a prepared rule is evaluated — batched, metered
/// against FS-04 §8's budget, checkpointed between batches, converted without rounding, and
/// counted into the report object.
/// </summary>
public sealed class FormattingEvaluationTests
{
    private const string Expression = "=WEEKDAY(D$1,2)>5";

    /// <summary>
    /// FS-11 §2.7 (b): "evaluations are batched per rule so the adapter crosses the ABI once per
    /// batch rather than once per cell", and §5.2 prices that as the whole reason the entry point
    /// takes a cell list. The last batch is the remainder.
    /// </summary>
    [Fact]
    public void A_rules_cells_are_asked_for_in_batches()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        CellRef[] cells = RecalcFixtures.Column((FormattingEvaluation.BatchSize * 2) + 7);
        ExpressionEvaluation answered = Evaluate(evaluation, cells);

        answered.Disposition.ShouldBe(ExpressionDisposition.Evaluated);
        engine.BatchSizes.ShouldBe(
            [FormattingEvaluation.BatchSize, FormattingEvaluation.BatchSize, 7],
            "One crossing per batch and one batch per BatchSize cells, with the remainder last.");
        engine.CellsAsked.Count.ShouldBe(cells.Length);
        engine.CellsAsked.SequenceEqual(cells).ShouldBeTrue(
            "Every cell of the rule's range, once each, in the caller's order.");
    }

    /// <summary>
    /// FS-11 §4 rule 2: the results are positional — <c>result[i]</c> is the value at
    /// <c>cells[i]</c> — because the same prepared expression is evaluated at many origins and a
    /// <c>CellRef</c> key would lose the re-anchoring that distinguishes them.
    /// </summary>
    [Fact]
    public void The_values_come_back_positional_against_the_cells()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        CellRef[] cells = RecalcFixtures.Column(FormattingEvaluation.BatchSize + 3);
        ExpressionEvaluation answered = Evaluate(evaluation, cells);

        answered.Values.Count.ShouldBe(cells.Length);
        for (int at = 0; at < cells.Length; at++)
        {
            answered.Values[at].ShouldBe(FakeRecalcEngine.Serial(cells[at]).ToCellValue());
        }
    }

    /// <summary>
    /// FS-11 §2.7 (f): "every engine evaluation of a (rule, cell) pair spends one unit" of FS-04
    /// §8's existing per-sheet budget, and no new FS-12 §5 row is registered — "a second meter for
    /// it would be a second limits mechanism over one quantity".
    /// </summary>
    [Fact]
    public void One_budget_unit_is_spent_per_rule_cell_pair()
    {
        List<int> asks = [];
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, RecalcFixtures.Budget(10_000, asks));

        Evaluate(evaluation, RecalcFixtures.Column(1_500)).Disposition
            .ShouldBe(ExpressionDisposition.Evaluated);

        asks.Count.ShouldBe(1_500, "One ask per pair, and no pair charged twice.");
        asks.ShouldAllBe(static ask => ask == 1);
    }

    /// <summary>
    /// FS-11 §2.7 (f): "no batch is ever issued larger than the budget's remainder, so the cap is
    /// never overspent and the rule the breach lands in is the rule whose batch the remainder ran
    /// out in". What the cut rule keeps is what returned — FS-04 §8's own reading — so the
    /// disposition is <c>partial</c> and the answered cells are applied.
    /// </summary>
    [Fact]
    public void A_budget_that_runs_out_mid_rule_cuts_it_partial_and_keeps_what_returned()
    {
        const int Budget = 1_100;

        List<int> asks = [];
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(
            governor,
            engine,
            RecalcFixtures.Budget(Budget, asks));

        CellRef[] cells = RecalcFixtures.Column(3_000);
        ExpressionEvaluation answered = Evaluate(evaluation, cells);

        answered.Disposition.ShouldBe(ExpressionDisposition.Partial);
        answered.Refusal.ShouldBeNull("A cap is not a fault, and FS-04 §8 reports it as W2512.");
        answered.Values.Count.ShouldBe(Budget);
        engine.CellsAsked.Count.ShouldBe(
            Budget,
            "The cap is never overspent: the engine is asked for exactly the pairs the budget took.");
        engine.BatchSizes.ShouldBe([FormattingEvaluation.BatchSize, Budget - FormattingEvaluation.BatchSize]);
        asks.Count.ShouldBe(Budget + 1, "The refusal is the ask past the remainder.");

        evaluation.ExpressionEvaluator!.Partial.ShouldBe(1);
        evaluation.ExpressionEvaluator.Evaluated.ShouldBe(0);
    }

    /// <summary>
    /// FS-11 §2.7 (f): a rule the breach cuts "before the engine was asked for any cell of theirs"
    /// is a third disposition — FS-04 reports it under W2512 with status <c>skipped</c>, "a
    /// different code, a different status and a different word from a refusal", and this section
    /// counts it without refusing or re-reporting it.
    /// </summary>
    [Fact]
    public void A_rule_the_budget_cuts_before_any_cell_is_skipped_and_never_refused()
    {
        List<int> asks = [];
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, RecalcFixtures.Budget(0, asks));

        ExpressionEvaluation answered = Evaluate(evaluation, RecalcFixtures.Column(40));

        answered.Disposition.ShouldBe(ExpressionDisposition.Skipped);
        answered.Values.ShouldBeEmpty();
        answered.Refusal.ShouldBeNull();
        engine.BatchSizes.ShouldBeEmpty("The ABI is not crossed for a rule the cap already cut.");

        evaluation.ExpressionEvaluator!.Skipped.ShouldBe(1);
        evaluation.ExpressionEvaluator.Refused.ShouldBe(0);
    }

    /// <summary>
    /// FS-11 §2.7 (f): "every adapter call honours the FS-12 §8 watchdog and §9 cancellation
    /// through <c>CancellationToken</c> checkpoints <b>between batches</b>, which is the
    /// granularity §4's rule already requires". So a run cancelled during the first batch stops at
    /// the next boundary rather than after the rule.
    /// </summary>
    [Fact]
    public void Cancellation_is_observed_between_batches()
    {
        using var cancellation = new CancellationTokenSource();
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"))
        {
            AfterBatch = batch =>
            {
                if (batch == 1)
                {
                    cancellation.Cancel();
                }
            },
        };

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        PreparedRuleExpression prepared = Prepare(evaluation);
        CellRef[] cells = RecalcFixtures.Column(FormattingEvaluation.BatchSize * 4);

        Should.Throw<OperationCanceledException>(
            () => evaluation.Evaluate(prepared, cells, cancellation.Token));

        engine.BatchSizes.Count.ShouldBe(1, "The checkpoint is taken before the second batch.");
    }

    /// <summary>
    /// FS-11 §2.7 (g) case 2: "a rule's batches are a unit against a fault — its values are held
    /// until the rule ends, and a fault ends it by discarding all of them, so a fault on the second
    /// batch of a three-batch rule refuses the whole rule and paints none of its cells, the first
    /// batch's answers included". Half a painted range reads as a rendering defect rather than as
    /// a refusal.
    /// </summary>
    [Fact]
    public void A_fault_mid_rule_discards_every_batch_that_had_already_answered()
    {
        int batch = 0;
        using var engine = new FakeRecalcEngine(
            _ => FakeRecalcEngine.Accepted("WEEKDAY"),
            cells => ++batch == 2
                ? throw new InvalidOperationException("shim returned ERR_INTERNAL")
                : [.. cells.Select(FakeRecalcEngine.Serial)]);

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        ExpressionEvaluation answered = Evaluate(
            evaluation,
            RecalcFixtures.Column(FormattingEvaluation.BatchSize * 3));

        answered.Disposition.ShouldBe(ExpressionDisposition.Refused);
        answered.Values.ShouldBeEmpty();
        answered.Refusal!.Kind.ShouldBe(ExpressionRefusalKind.EngineFault);
        answered.Refusal.Reason.ShouldBe("engine fault: shim returned ERR_INTERNAL");

        evaluation.ExpressionEvaluator!.Refused.ShouldBe(1);
        evaluation.ExpressionEvaluator.Partial.ShouldBe(
            0,
            "(g) case 2's batch rule is what keeps an engine fault out of (h) rule 3's `partial`, "
            + "which the budget breach is then the only way to reach.");
    }

    /// <summary>
    /// An engine answering a different number of cells than it was asked about has broken §4
    /// rule 2's positional contract, and a positional list read against the wrong cells would paint
    /// the wrong ones. That is a fault, not a silent truncation.
    /// </summary>
    [Fact]
    public void An_answer_that_is_not_one_value_per_requested_cell_is_a_fault()
    {
        using var engine = new FakeRecalcEngine(
            _ => FakeRecalcEngine.Accepted("WEEKDAY"),
            cells => [.. cells.Skip(1).Select(FakeRecalcEngine.Serial)]);
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        ExpressionEvaluation answered = Evaluate(evaluation, RecalcFixtures.Column(10));

        answered.Disposition.ShouldBe(ExpressionDisposition.Refused);
        answered.Refusal!.Kind.ShouldBe(ExpressionRefusalKind.EngineFault);
        answered.Refusal.Reason.ShouldContain("positional");
    }

    /// <summary>
    /// FS-11 §2.7 (d) and §4 rule 3: <c>ReferenceDate</c> is R, <c>FrozenNow</c> is that date at
    /// midnight UTC and the adapter constructs the record so the two can never disagree, the date
    /// system is the workbook's, and §3.5's other two parameters are fixed in both modes.
    /// <c>MaxEvalCells</c> is FS-04 §8's own cap rather than a new FS-12 §5 row.
    /// </summary>
    [Theory]
    [InlineData(DateSystem.Date1900)]
    [InlineData(DateSystem.Date1904)]
    public void The_clock_binding_reaches_the_engine_as_a_date_and_a_date_system(DateSystem dateSystem)
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor(maxCfEvaluations: 4_321);
        using var evaluation = FormattingEvaluation.Create(
            RecalcFixtures.Source(engine),
            RecalcFixtures.Workbook(dateSystem),
            RecalcFixtures.ReferenceDate,
            dateSystem,
            FormattingPreflightTests.CertifyingProfile("WEEKDAY"),
            governor,
            RecalcFixtures.Unlimited());

        Evaluate(evaluation, RecalcFixtures.Column(3));

        EvalOptions options = engine.OptionsSeen.ShouldHaveSingleItem();
        options.ReferenceDate.ShouldBe(RecalcFixtures.ReferenceDate);
        options.DateSystem.ShouldBe(dateSystem);
        options.FrozenNow.ShouldBe(
            new DateTimeOffset(RecalcFixtures.ReferenceDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
            "FS-11 §4 rule 3 derives FrozenNow from ReferenceDate — that date at 00:00:00Z.");
        options.TimeZoneId.ShouldBe(EvalOptions.UtcTimeZoneId);
        options.RandSeed.ShouldBe(EvalOptions.FrozenRandSeed);
        options.MaxEvalCells.ShouldBe(4_321, "FS-04 §8's cap: one budget, two callers.");
        options.MaxEvalMs.ShouldBe((int)ResourceLimits.Defaults.Timeout.TotalMilliseconds);
    }

    /// <summary>
    /// FS-11 §2.7 (e): identical input bytes and identical options produce identical results. The
    /// two runs share nothing but the inputs — separate engines, separate governors, separate
    /// evaluations.
    /// </summary>
    [Fact]
    public void Two_runs_over_the_same_inputs_agree()
    {
        static (IReadOnlyList<CellValue> Values, ExpressionEvaluatorReport Report) Run()
        {
            using ResourceGovernor governor = RecalcFixtures.Governor();
            using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
            using var evaluation = FormattingEvaluation.Create(
                RecalcFixtures.Source(engine),
                RecalcFixtures.Workbook(),
                RecalcFixtures.ReferenceDate,
                DateSystem.Date1900,
                FormattingPreflightTests.CertifyingProfile("WEEKDAY"),
                governor,
                RecalcFixtures.Unlimited());

            PreparedRuleExpression prepared = evaluation.Prepare(
                0,
                new CellRef(1, 4),
                Expression,
                out _) ?? throw new InvalidOperationException("the preflight refused a certified function");

            ExpressionEvaluation answered = evaluation.Evaluate(
                prepared,
                RecalcFixtures.Column(2_500),
                CancellationToken.None);

            return (answered.Values, evaluation.ExpressionEvaluator!);
        }

        (IReadOnlyList<CellValue> first, ExpressionEvaluatorReport firstReport) = Run();
        (IReadOnlyList<CellValue> second, ExpressionEvaluatorReport secondReport) = Run();

        first.ShouldBe(second);
        firstReport.ShouldBe(secondReport);
    }

    /// <summary>
    /// FS-11 §2.7 (h) rule 3: the four dispositions "are a partition of the rules that needed the
    /// engine", and <c>evaluated + partial ≤ prepared</c> is what a consumer may rely on
    /// everywhere. One run carrying all four buckets is what makes that checkable at all.
    /// </summary>
    [Fact]
    public void The_four_dispositions_partition_the_rules_that_needed_the_engine()
    {
        const int Budget = 30;

        List<int> asks = [];
        using var engine = new FakeRecalcEngine(
            text => text.Contains("INDIRECT", StringComparison.Ordinal)
                ? FakeRecalcEngine.Accepted("INDIRECT")
                : FakeRecalcEngine.Accepted("WEEKDAY"));

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, RecalcFixtures.Budget(Budget, asks));

        // Refused: a function the profile cannot promise.
        evaluation.Prepare(0, new CellRef(1, 4), "=INDIRECT(\"A1\")", out _).ShouldBeNull();

        // Evaluated: inside the budget at every cell it covers.
        Evaluate(evaluation, RecalcFixtures.Column(20)).Disposition
            .ShouldBe(ExpressionDisposition.Evaluated);

        // Partial: the budget runs out inside the rule.
        Evaluate(evaluation, RecalcFixtures.Column(20)).Disposition
            .ShouldBe(ExpressionDisposition.Partial);

        // Skipped: nothing left at all, and the rule is still handed over so it reaches a bucket.
        Evaluate(evaluation, RecalcFixtures.Column(20)).Disposition
            .ShouldBe(ExpressionDisposition.Skipped);

        ExpressionEvaluatorReport report = evaluation.ExpressionEvaluator!;
        report.ShouldBe(new ExpressionEvaluatorReport("fakecalc", "1.2.3", 4, 1, 1, 1, 1));
        (report.Evaluated + report.Partial + report.Refused + report.Skipped).ShouldBe(4);
        (report.Evaluated + report.Partial).ShouldBeLessThanOrEqualTo(report.Prepared);
    }

    /// <summary>
    /// FS-11 §2.7 (h) rule 3's counts are dispositions of a <b>rule</b>, "one each and none in two"
    /// — so a rule stating several formulas moves them once, and what it moves them to is the
    /// rule's state rather than its last formula's.
    /// </summary>
    /// <remarks>
    /// The shape FS-04 puts through this: §5.1's <c>between</c> states two computed operands and §4's
    /// colour scale up to three <c>formula</c> thresholds. A count taken per
    /// <see cref="FormattingEvaluation.Prepare"/> or <see cref="FormattingEvaluation.Evaluate"/> call
    /// would report such a rule two or three times over and (h)'s identity would be false —
    /// measured on the real path by
    /// <c>Rendlio.Engine.Tests.CfExpressionConversionTests.A_rule_stating_several_formulas_is_one_rule_in_every_count</c>.
    /// </remarks>
    [Fact]
    public void A_rule_stating_two_formulas_lands_in_one_bucket_and_it_is_the_worse_of_the_two()
    {
        // Budget for thirty pairs, two formulas of one rule over twenty cells each: the first is
        // answered whole and the second is cut at ten. The rule "returned a value at some of their
        // cells and not the rest", which (h) rule 3 calls `partial` — so the count that was posted
        // for the first formula is withdrawn and one `partial` stands in its place. Not one
        // `evaluated` and one `partial`, which is two rules; and not `evaluated` alone, which is the
        // first formula's answer standing for the rule's.
        const int Budget = 30;

        List<int> asks = [];
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, RecalcFixtures.Budget(Budget, asks));

        PreparedRule rule = evaluation.Rule(0, new CellRef(1, 4));
        PreparedRuleExpression first = evaluation.Prepare(rule, Expression, out _).ShouldNotBeNull();
        PreparedRuleExpression second = evaluation.Prepare(rule, Expression + "+0", out _).ShouldNotBeNull();

        evaluation.Evaluate(first, RecalcFixtures.Column(20), CancellationToken.None)
            .Disposition.ShouldBe(ExpressionDisposition.Evaluated);
        evaluation.Evaluate(second, RecalcFixtures.Column(20), CancellationToken.None)
            .Disposition.ShouldBe(ExpressionDisposition.Partial);

        // One rule, in one bucket, with `prepared` counting the rule and not its two formulas.
        evaluation.ExpressionEvaluator.ShouldBe(
            new ExpressionEvaluatorReport("fakecalc", "1.2.3", 1, 0, 1, 0, 0));

        // And the handle says so too, which is what the adapter above reads to place the rule.
        rule.Disposition.ShouldBe(ExpressionDisposition.Partial);
    }

    /// <summary>
    /// A refusal takes the whole rule however many of its formulas had already been answered —
    /// FS-04 §5.11 and §5.1 both refuse the rule for one unevaluable formula, and FS-11 §2.7 (g)
    /// case 2 makes a rule's batches "a unit against a fault".
    /// </summary>
    [Fact]
    public void A_refusal_on_a_later_formula_withdraws_the_rules_earlier_disposition()
    {
        List<int> asks = [];
        using var engine = new FakeRecalcEngine(
            text => text.Contains("INDIRECT", StringComparison.Ordinal)
                ? FakeRecalcEngine.Accepted("INDIRECT")
                : FakeRecalcEngine.Accepted("WEEKDAY"));

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, RecalcFixtures.Budget(100, asks));

        PreparedRule rule = evaluation.Rule(0, new CellRef(1, 4));
        PreparedRuleExpression first = evaluation.Prepare(rule, Expression, out _).ShouldNotBeNull();

        evaluation.Evaluate(first, RecalcFixtures.Column(20), CancellationToken.None)
            .Disposition.ShouldBe(ExpressionDisposition.Evaluated);
        evaluation.ExpressionEvaluator!.Evaluated.ShouldBe(1);

        // The rule's second operand is outside the profile, so the rule is refused — and the
        // `evaluated` it was counted in is withdrawn rather than left standing beside the refusal.
        evaluation.Prepare(rule, "=INDIRECT(\"A1\")", out ExpressionRefusal? refusal).ShouldBeNull();
        refusal.ShouldNotBeNull();

        evaluation.ExpressionEvaluator.ShouldBe(
            new ExpressionEvaluatorReport("fakecalc", "1.2.3", 1, 0, 0, 1, 0));
        rule.Disposition.ShouldBe(ExpressionDisposition.Refused);
    }

    /// <summary>
    /// A handle another evaluation opened is refused rather than counted here: FS-11 §2.7 (h)'s
    /// object is one run's record, and a rule split across two of them is in neither's partition.
    /// </summary>
    [Fact]
    public void A_rule_handle_from_another_evaluation_is_refused()
    {
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation mine = Create(governor, engine);
        using FormattingEvaluation theirs = Create(governor, engine);

        Should.Throw<ArgumentException>(() => mine.Prepare(theirs.Rule(0, new CellRef(1, 4)), Expression, out _))
            .ParamName.ShouldBe("rule");

        mine.ExpressionEvaluator.ShouldBeNull();
    }

    /// <summary>
    /// A rule covering no rendered cell is evaluated vacuously and spends nothing: FS-04 §5.11
    /// still reports it at collection, and the engine has nothing to be asked.
    /// </summary>
    [Fact]
    public void A_rule_covering_no_rendered_cell_costs_nothing()
    {
        List<int> asks = [];
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, RecalcFixtures.Budget(10, asks));

        ExpressionEvaluation answered = evaluation.Evaluate(
            Prepare(evaluation),
            [],
            CancellationToken.None);

        answered.Disposition.ShouldBe(ExpressionDisposition.Evaluated);
        answered.Values.ShouldBeEmpty();
        asks.ShouldBeEmpty();
        engine.BatchSizes.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-11 §2.7 (h) rule 3 measures all four dispositions over <b>evaluation coverage</b> — "the
    /// cells of a rule's applied range the run renders, which is (b)'s cell list for it" — so an ask
    /// that is not over that list decides nothing about the rule's bucket. FS-03 §4.2(d)'s sweep is
    /// that ask: it runs before the rendered set exists, which is what it computes.
    /// </summary>
    [Fact]
    public void A_single_cell_ask_answers_without_moving_the_rules_disposition()
    {
        List<int> asks = [];
        using var engine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine, RecalcFixtures.Budget(100, asks));

        PreparedRuleExpression prepared = Prepare(evaluation);
        CellRef[] coverage = RecalcFixtures.Column(20);

        ExpressionAnswer answer = evaluation.EvaluateAt(prepared, coverage[3], CancellationToken.None);

        answer.Value.ShouldBe(FakeRecalcEngine.Serial(coverage[3]).ToCellValue());
        answer.Refusal.ShouldBeNull();

        // The rule was asked about and answered, so `prepared` counts it — and NONE of the four
        // does. `evaluated` is the one this guards: a rule covering twenty cells that answered at
        // one of them has not "returned a value at every cell it covers", and a member deciding the
        // bucket from the list it was handed would read 1 == 1 and say it had. FS-11 OPEN-17 carries
        // what such a rule should eventually be counted as; undisposed is the documented fallback.
        ExpressionEvaluatorReport probed = evaluation.ExpressionEvaluator!;
        probed.Prepared.ShouldBe(1);
        probed.Evaluated.ShouldBe(0);
        probed.Partial.ShouldBe(0);
        probed.Refused.ShouldBe(0);
        probed.Skipped.ShouldBe(0);

        // And it charged this instance's meter nothing: FS-11 §2.7 (f) makes the sweep a caller of
        // FS-04 §8's third cap in its own right, metered at the cell by that caller, so a unit taken
        // here would charge one pair twice.
        asks.ShouldBeEmpty();

        // Non-vacuous from the other side: the SAME rule, asked over its coverage, does land in
        // `evaluated` — so the zero above is the ask's shape and not a counter that never moves.
        evaluation.Evaluate(prepared, coverage, CancellationToken.None)
            .Disposition.ShouldBe(ExpressionDisposition.Evaluated);

        evaluation.ExpressionEvaluator!.Evaluated.ShouldBe(1);
    }

    /// <summary>
    /// FS-11 §2.7 (g) case 2 is a fact about the <b>rule</b> and not about the cells it was asked
    /// about, so the one disposition a single-cell ask can establish is <c>refused</c> — and it
    /// establishes it whichever member saw the fault.
    /// </summary>
    [Fact]
    public void A_fault_on_a_single_cell_ask_refuses_the_whole_rule()
    {
        using var engine = new FakeRecalcEngine(
            _ => FakeRecalcEngine.Accepted("WEEKDAY"),
            _ => throw new InvalidOperationException("shim returned ERR_INTERNAL"));

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        ExpressionAnswer answer = evaluation.EvaluateAt(
            Prepare(evaluation),
            new CellRef(4, 4),
            CancellationToken.None);

        answer.Value.ShouldBeNull();
        answer.Refusal!.Kind.ShouldBe(ExpressionRefusalKind.EngineFault);
        answer.Refusal.Reason.ShouldBe("engine fault: shim returned ERR_INTERNAL");

        evaluation.ExpressionEvaluator!.Refused.ShouldBe(1);
        evaluation.ExpressionEvaluator.Evaluated.ShouldBe(0);
    }

    /// <summary>
    /// §4 rule 2's positional contract holds for a one-cell ask exactly as it does for a batch: an
    /// engine answering a different number of values has broken it, and a caller reading the first
    /// of two would paint a cell from an answer about another one.
    /// </summary>
    [Fact]
    public void A_single_cell_ask_answered_with_the_wrong_number_of_values_is_a_fault()
    {
        using var engine = new FakeRecalcEngine(
            _ => FakeRecalcEngine.Accepted("WEEKDAY"),
            cells => [.. cells.Concat(cells).Select(FakeRecalcEngine.Serial)]);

        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation evaluation = Create(governor, engine);

        ExpressionAnswer answer = evaluation.EvaluateAt(
            Prepare(evaluation),
            new CellRef(4, 4),
            CancellationToken.None);

        answer.Value.ShouldBeNull();
        answer.Refusal!.Kind.ShouldBe(ExpressionRefusalKind.EngineFault);
        answer.Refusal.Reason.ShouldContain("positional");

        evaluation.ExpressionEvaluator!.Refused.ShouldBe(1);
    }

    /// <summary>
    /// A prepared expression carries the engine's own parse (§4's <c>EngineAst</c>), so handing it
    /// to another evaluation would hand one engine's AST to another.
    /// </summary>
    [Fact]
    public void An_expression_prepared_elsewhere_is_refused()
    {
        using var firstEngine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using var secondEngine = new FakeRecalcEngine(_ => FakeRecalcEngine.Accepted("WEEKDAY"));
        using ResourceGovernor governor = RecalcFixtures.Governor();
        using FormattingEvaluation first = Create(governor, firstEngine);
        using FormattingEvaluation second = Create(governor, secondEngine);

        Should.Throw<ArgumentException>(
            () => second.Evaluate(Prepare(first), RecalcFixtures.Column(1), CancellationToken.None));

        Should.Throw<ArgumentException>(
            () => second.EvaluateAt(Prepare(first), new CellRef(1, 4), CancellationToken.None));
    }

    /// <summary>
    /// FS-11 §2.7 leaves <c>--recalculate=off</c> exactly where it was: nothing here recalculates a
    /// cell, so the mode token stays <c>off</c> and a workbook with no expression formatting
    /// produces the formula block it produced before (FS-09 §2 rule 1 and rule 2).
    /// </summary>
    [Fact]
    public void Off_mode_is_untouched_by_the_formatting_scope()
    {
        var report = new ReportBuilder(RecalcWarnings.Messages);
        FormulaReport formulas = CachedValues.ReportOffMode(RecalcFixtures.Workbook(), report);

        formulas.RecalcMode.ShouldBe(RecalcMode.Off);
        formulas.ClosureSize.ShouldBeNull();
        formulas.ExpressionEvaluator.ShouldBeNull();
        formulas.ShouldBe(FormulaReport.None);
    }

    private static FormattingEvaluation Create(
        ResourceGovernor governor,
        FakeRecalcEngine engine,
        Func<int, bool>? spend = null) =>
        FormattingEvaluation.Create(
            RecalcFixtures.Source(engine),
            RecalcFixtures.Workbook(),
            RecalcFixtures.ReferenceDate,
            DateSystem.Date1900,
            FormattingPreflightTests.CertifyingProfile("WEEKDAY"),
            governor,
            spend ?? RecalcFixtures.Unlimited());

    private static PreparedRuleExpression Prepare(FormattingEvaluation evaluation) =>
        evaluation.Prepare(0, new CellRef(1, 4), Expression, out _)
        ?? throw new InvalidOperationException("the preflight refused a certified function");

    private static ExpressionEvaluation Evaluate(FormattingEvaluation evaluation, IReadOnlyList<CellRef> cells) =>
        evaluation.Evaluate(Prepare(evaluation), cells, CancellationToken.None);
}
