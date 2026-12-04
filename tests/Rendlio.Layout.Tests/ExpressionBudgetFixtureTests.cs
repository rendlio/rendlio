using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/expression-budget</c> — FS-04 §8's third cap seen from the side that spends
/// it: "an engine evaluation of a (rule, cell) pair is one of those pairs and costs one unit …
/// preparing a rule's formula, preflighting it and resolving its <c>formula</c> cfvos are per-rule
/// work done before the walk and cost this cap nothing. A rule refused at preflight never enters
/// the walk and spends nothing at all."
/// </summary>
/// <remarks>
/// <para><b>Three claims, and the run each one is readable in.</b> The cap is a budget for the
/// sheet, so once it is crossed the walk stops and every later number is the cap's rather than the
/// file's. The metering claim is therefore asserted under a cap nothing crosses — where the counter
/// after a full sweep is the product and nothing else — and the reporting claim under a lowered one.
/// <see cref="CapFixtureTests"/> does the same for the three published-cap fixtures.</para>
/// <para><b>The preflight has landed, and it splits this file's runs in two.</b> §5.11's refusal is
/// now settled at collection and sets the same flag §4's malformed cfvo does, which the evaluation
/// loop tests <em>before</em> metering — so on a run that composes no engine all five
/// <c>expression</c> rules are refused and the sheet spends <b>nothing</b>
/// (<see cref="A_run_that_composes_no_engine_spends_nothing_on_any_expression_rule"/>). That is what
/// every conversion on this build does, and it is the first time §8's "a rule refused at preflight …
/// spends nothing at all" is true of an <c>expression</c> rule.</para>
/// <para>The <em>cost</em> claims therefore run under an injected evaluator that accepts the five
/// conditions and answers a stated constant. That is not a weaker assertion than an engine would
/// give: §8 counts (rule, cell) pairs and has nothing to say about what a condition answered, so the
/// hundred pairs, the cap crossed at the sixty-first, and the one request per pair each granted one
/// unit are the whole of what the section states. What a real engine adds is whether those hundred
/// answers are <em>right</em>, which is the certification phase's measurement and not this cap's —
/// and an assertion needing the native library present belongs in the native lane, never in a
/// <c>rendlio.sln</c> assembly.</para>
/// <para><b>Generated, so there is nothing to probe.</b> No <c>input.xlsx</c>, no
/// <c>spec/excel-verdicts.json</c> row; <c>gen.json</c> is the fixture and
/// <see cref="The_gen_json_describes_the_fixture_the_generator_writes"/> holds every field of it to
/// the thing it names.</para>
/// </remarks>
public sealed class ExpressionBudgetFixtureTests
{
    /// <summary>The caps as an unconfigured run resolves them (FS-12 §5's Default column).</summary>
    private static ResourceLimits Caps => CfRun.Limits;

    /// <summary>FS-12 §5's row §8's third cap is, and the variable that raises it.</summary>
    private static string Variable =>
        ResourceLimitRegistry.For(LimitKind.CfEvaluations).EnvironmentVariable;

    [Fact]
    public void The_sheet_states_five_expression_rules_under_one_this_front_refuses()
    {
        // The shape every number below is arithmetic over, read off the parsed model rather than
        // taken from the generator's constants: five `expression` rules and one `colorScale`, all
        // six over the same twenty cells, the refused one at the top of the priority order.
        CfRunResult run = Run(Raised());

        run.Rules.Select(static rule => rule.Type).ShouldBe(
        [
            CfRuleType.ColorScale,
            .. Enumerable.Repeat(CfRuleType.Expression, CfExpressionBudgetFixture.ExpressionRules),
        ]);

        run.Rules[0].Priority.ShouldBe(CfExpressionBudgetFixture.RefusedRulePriority);
        run.Rules.Select(static rule => rule.Operands.SingleOrDefault()?.Str).Skip(1)
            .ShouldBe(CfExpressionBudgetFixture.Conditions);

        // Every rule over every populated cell, which is what makes the metered quantity a product.
        foreach (CfRule rule in run.Rules)
        {
            run.Evaluator.Domain.CellsFor(rule.Ranges)
                .ShouldBe(CfExpressionBudgetFixture.PopulatedRows);
        }

        run.Evaluator.Domain.UsedRange.ShouldNotBeNull();
    }

    [Fact]
    public void Preparing_the_rules_costs_the_budget_nothing()
    {
        // §8: "preparing a rule's formula, preflighting it and resolving its `formula` cfvos are
        // per-rule work done before the walk and cost this cap nothing, for the same reason the
        // statistics domain is measured off the ranges rather than off the walk: a cap on a walk
        // has to be decidable before it."
        //
        // Collection is all of that work: six rules compiled, six dxf slots resolved, the refused
        // rule's two cfvos read, and W2502 raised five times. The counter is still zero — and it is
        // asserted *with* the evidence that the work happened, because a run that had collected
        // nothing would also show zero.
        CfRunResult run = Run(Raised());

        run.Rules.Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules + 1);
        run.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(CfExpressionBudgetFixture.ExpressionRules);
        run.Count(CfWarnings.MalformedCfvo).ShouldBe(1);

        run.Evaluator.Caps.Evaluations.ShouldBe(0);
        run.Evaluator.Caps.Tripped.ShouldBeFalse();
    }

    [Fact]
    public void Each_expression_rule_spends_one_unit_per_cell()
    {
        // §8's "one unit per (rule, cell) pair", measured where it is measurable: under a cap
        // nothing crosses, so the counter after a full sweep is the product itself rather than the
        // cap plus a remainder — and under an evaluator that ACCEPTS all five conditions, because a
        // refused rule spends nothing and there is no engine on this build to accept them for real.
        //
        // The number is the *whole* claim. 100 is five rules over twenty cells; 120 would be six,
        // which is what the sheet would cost if the refused rule spent; 20 would be a per-cell
        // meter; 5 would be a per-rule one. Only the product explains it.
        CfFakeExpressionEvaluator fake = Accepting();
        CfRunResult run = Run(Raised(), fake);
        Sweep(run);

        run.Evaluator.Caps.Evaluations.ShouldBe(CfExpressionBudgetFixture.Pairs);
        run.Evaluator.Caps.Tripped.ShouldBeFalse();

        // And the engine saw the same hundred, one ask per pair. **Which shape that is, and why it
        // is not the one the adapter's contract is stated in:** `Sweep` is FS-03 §4.2(d)'s sweep,
        // the second cap caller FS-11 §2.7 (f) admits — it asks whether CF paints a cell *before*
        // the run knows which cells are rendered, so it cannot be served from a pass over the
        // rendered set and asks one cell at a time, through `EvaluateAt`. FS-11 §2.7 (b)'s pass is
        // the batched one and goes through `Evaluate`; its shape is asserted in
        // The_pass_asks_the_engine_once_per_rule_with_that_rules_whole_cell_list below, and that is
        // the request shape 2a-ii has to satisfy. What both shapes share is the number: §8 charges
        // the pair once, however the pair was asked for.
        //
        // The empty `Evaluations` is the half of this that (h) rule 3 needs. Its four dispositions
        // are measured over evaluation coverage — "the cells of a rule's applied range the run
        // renders" — so a sweep ask reaching the member the pass uses, with a one-cell list, would
        // satisfy `values.Count == cells.Count` inside an implementation and report a rule
        // `evaluated` on the strength of one cell of twenty.
        fake.SingleAsks.Count.ShouldBe(CfExpressionBudgetFixture.Pairs);
        fake.AnsweredPairs.ShouldBe(CfExpressionBudgetFixture.Pairs);
        fake.Evaluations.ShouldBeEmpty();

        // One prepare per rule and no more: §8 says "preparing a rule's formula … costs this cap
        // nothing", and a prepare per cell would be twenty times this number.
        fake.Prepares.Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);

        // Nothing was skipped and nothing was capped, so the report carries what collection put
        // there and no more — the `skipped` occurrences below are the lowered cap's alone.
        run.Resealed().Features.ShouldNotContain(
            static entry => entry.Status == FeatureStatus.Skipped);
    }

    [Fact]
    public void Every_request_is_anchored_at_the_rules_own_origin()
    {
        // FS-04 §5.11's re-anchoring contract, from this side of the seam: the module hands over the
        // origin once and a cell list after it, "and never rewrites a formula itself". So every
        // request for a rule carries that rule's own `@sqref` anchor — A1 here, the top-left of
        // `A1:A20` — while the cell moves down the column. A front that had shifted the ORIGIN per
        // cell would produce a Δ of zero everywhere and a picture that looked plausible.
        //
        // **Both members, on two runs.** The seam states the pass and FS-03 §4.2(d)'s sweep as two
        // members precisely because they are different contracts, and the anchor is the one thing
        // they must agree about — so it is asserted of each. Two runs and not one: a pass that had
        // already answered every pair would serve the sweep from its own memo and leave the second
        // member unexercised, which is the way this could pass while saying nothing.
        CfFakeExpressionEvaluator swept = Accepting();
        Sweep(Run(Raised(), swept));

        CfFakeExpressionEvaluator passed = Accepting();
        Pass(Run(Raised(), passed));

        CellRef anchor = new(1, 1);

        swept.Prepares.ShouldAllBe(request => request.Origin == anchor);
        swept.SingleAsks.ShouldAllBe(request => request.Origin == anchor);
        passed.Prepares.ShouldAllBe(request => request.Origin == anchor);
        passed.Evaluations.ShouldAllBe(request => request.Origin == anchor);

        // And the cells are the sheet's rows, each asked about once per rule.
        swept.SingleAsks
            .Where(request => string.Equals(
                request.FormulaText,
                CfExpressionBudgetFixture.Conditions[0],
                StringComparison.Ordinal))
            .Select(static request => request.Cell.Row1)
            .ShouldBe(Enumerable.Range(1, CfExpressionBudgetFixture.PopulatedRows));
    }

    [Fact]
    public void The_pass_asks_the_engine_once_per_rule_with_that_rules_whole_cell_list()
    {
        // FS-11 §2.7 (b), the shape 2a-ii has to satisfy: the evaluation "happens ahead of that walk
        // rather than inside it, rules taken in FS-04 §3 step 2's ascending priority order and each
        // rule's batches held whole before the next rule is started", over "every cell of its
        // applied range the run renders" and deliberately not pruned by `stopIfTrue` (OPEN-14).
        //
        // So five requests and not a hundred — one per rule, each naming that rule's twenty cells —
        // while the metered quantity is the same hundred pairs. The two numbers together are the
        // claim: five requests with a hundred pairs is the batched shape; a hundred requests is the
        // per-cell one (which FS-03 §4.2(d)'s sweep still is, and says so above); five requests with
        // five pairs would be a per-rule meter.
        CfFakeExpressionEvaluator fake = Accepting();
        CfRunResult run = Run(Raised(), fake);
        Pass(run);

        fake.Evaluations.Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);
        fake.Evaluations.ShouldAllBe(static request =>
            request.Cells.Count == CfExpressionBudgetFixture.PopulatedRows
            && request.Granted == CfExpressionBudgetFixture.PopulatedRows);
        fake.AnsweredPairs.ShouldBe(CfExpressionBudgetFixture.Pairs);
        run.Evaluator.Caps.Evaluations.ShouldBe(CfExpressionBudgetFixture.Pairs);

        // One rule handle per rule that needed the engine, whatever it went on to state: FS-11 §2.7
        // (h) rule 3's counts are per rule, and five handles for five rules is what makes
        // `prepared`, `refused` and the four dispositions countable at all. The refused `colorScale`
        // opens none — its cfvos are refused by §4 before a formula is prepared.
        fake.Rules.Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);
        fake.Prepares.Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);

        // Each rule's list is the sheet's twenty rows in FS-04 §7's order — the order the pass was
        // handed, not a set. A front that had sorted or de-duplicated them would still pass the
        // counts above.
        fake.Evaluations.ShouldAllBe(request =>
            request.Cells.Select(cell => cell.Row1)
                .SequenceEqual(Enumerable.Range(1, CfExpressionBudgetFixture.PopulatedRows)));
    }

    [Fact]
    public void A_rule_the_pass_reaches_no_cell_of_is_still_asked_about_so_it_reaches_a_bucket()
    {
        // FS-11 §2.7's own contract on the pass: "call Evaluate for every rule Prepare accepted …
        // the four buckets are a partition of the rules that needed the engine only if it holds".
        // A rule the run renders no cell of is the case that tests it — FS-04 §5.11 already says
        // "a rule covering no rendered cell is still reported", and (h) rule 3 measures coverage
        // over "the cells of a rule's applied range the run renders", which here is none. Answered
        // at every cell it covers, vacuously, and charged nothing.
        //
        // A front that had skipped such a rule would leave it counted in `prepared` and in none of
        // the four dispositions, which is the shape FormattingEvaluation's remarks forbid in so
        // many words — and it is reachable without a cap: a sheet whose print area excludes the
        // rule's range renders no cell of it.
        CfFakeExpressionEvaluator fake = Accepting();
        CfRunResult run = Run(Raised(), fake);

        run.Evaluator.RunFormattingPass([]);

        fake.Evaluations.Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);
        fake.Evaluations.ShouldAllBe(static request => request.Cells.Count == 0);
        fake.AnsweredPairs.ShouldBe(0);
        run.Evaluator.Caps.Evaluations.ShouldBe(0);
        run.Evaluator.Caps.Tripped.ShouldBeFalse();
    }

    [Fact]
    public void The_walk_after_the_pass_charges_no_pair_a_second_time()
    {
        // FS-11 §2.7 (f): "a pair is charged **once**, here, and §7's walk spends nothing again when
        // it reads a value this pass already computed". So the pass charges the hundred and the full
        // sweep after it charges nothing — the same hundred, not two hundred.
        CfFakeExpressionEvaluator fake = Accepting();
        CfRunResult run = Run(Raised(), fake);

        Pass(run);
        run.Evaluator.Caps.Evaluations.ShouldBe(CfExpressionBudgetFixture.Pairs);

        Sweep(run);

        run.Evaluator.Caps.Evaluations.ShouldBe(CfExpressionBudgetFixture.Pairs);
        run.Evaluator.Caps.Tripped.ShouldBeFalse();

        // And the engine was not asked again either: the values the pass computed are what the walk
        // read, so the request count is still the pass's five.
        fake.Evaluations.Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);
    }

    [Fact]
    public void The_pass_takes_rules_in_priority_order_and_cuts_every_rule_it_never_reached_whole()
    {
        // FS-11 §2.7 (f): "because the pass takes rules in priority order, at most one rule per
        // sheet is cut partway through and every rule the pass had not yet reached is cut whole".
        //
        // The lowered cap is sixty and each rule costs twenty, so the first three `expression` rules
        // are answered whole, the fourth is refused its first unit and the fifth is never reached.
        // That is the priority-major arithmetic and it is a different number from the cell-major
        // one the per-cell sweep produces (`The_lowered_cap_is_crossed_and_reported_once` asserts
        // `SkipFrom` 1 there, because interleaving reaches every rule inside row 13): here the skip
        // point is the FOURTH expression rule's index, which is 4 with the refused colorScale at 0.
        CfFakeExpressionEvaluator fake = Accepting();
        CfRunResult run = Run(Lowered(), fake);
        Pass(run);

        run.Evaluator.Caps.Evaluations.ShouldBe(CfExpressionBudgetFixture.LoweredCap + 1);
        run.Evaluator.Caps.SkipFrom.ShouldBe(4);

        // Three whole lists, then one asked for and granted nothing, then one the pass still asked
        // about — (b) requires every prepared rule to be evaluated so it reaches a bucket, and the
        // empty grant is how it lands in `skipped` rather than falling out of the counts.
        fake.Evaluations.Select(static request => request.Granted).ShouldBe(
            [CfExpressionBudgetFixture.PopulatedRows, CfExpressionBudgetFixture.PopulatedRows,
             CfExpressionBudgetFixture.PopulatedRows, 0, 0]);
        fake.AnsweredPairs.ShouldBe((int)CfExpressionBudgetFixture.LoweredCap);
    }

    [Fact]
    public void Only_a_rule_the_front_refuses_spends_nothing()
    {
        // §8's last sentence — "a rule refused at preflight never enters the walk and spends
        // nothing at all" — as the difference between two numbers rather than as a claim about one.
        // The refused `colorScale` is at the top of the priority order, so every one of the twenty
        // cells meets it first: a build that let it spend would cost twenty more units, and this is
        // the subtraction that says it did not.
        //
        // **And the sentence is now true of an `expression` rule too, which is what this front
        // changed.** A CF expression the preflight refuses sets the same flag §4's malformed cfvo
        // does, and the evaluation loop tests that flag *before* metering — where before this front
        // an `expression` rule was refused by the matcher answering false, which happens after. So
        // the five rules under the fake below spend their pairs, and the same five spend nothing at
        // all on a run that composes no engine.
        CfRunResult run = Run(Raised(), Accepting());
        Sweep(run);

        int wouldCost = (CfExpressionBudgetFixture.ExpressionRules + 1)
            * CfExpressionBudgetFixture.PopulatedRows;

        run.Evaluator.Caps.Evaluations.ShouldBe(wouldCost - CfExpressionBudgetFixture.PopulatedRows);

        // And it is refused rather than merely unmatched: FS-04 §4's own occurrence, at `unsupported`,
        // against the feature its type is registered under (Open 24).
        CompatibilityReport report = run.Resealed();
        Entry(report, Features.F_CF_ColorScale, FeatureStatus.Unsupported).Count.ShouldBe(1);
        report.Warnings
            .Count(static warning => string.Equals(
                warning.Code, CfWarnings.MalformedCfvo, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void A_run_that_composes_no_engine_spends_nothing_on_any_expression_rule()
    {
        // The other half of the same sentence, and the state every conversion on this build is in:
        // no engine, so §5.11's preflight refuses all five rules at collection, all five carry the
        // refused flag, and the walk meets six refused rules and meters none of them. Zero after a
        // FULL sweep — asserted with the evidence that the sweep happened, because a run that
        // evaluated nothing would also show zero.
        CfRunResult run = Run(Raised());
        Sweep(run);

        run.Evaluator.Caps.Evaluations.ShouldBe(0);
        run.Evaluator.Caps.Tripped.ShouldBeFalse();

        CompatibilityReport report = run.Resealed();
        Entry(report, Features.F_CF_Expression, FeatureStatus.Unsupported)
            .Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);
        report.Warnings
            .Count(static warning => string.Equals(
                warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal))
            .ShouldBe(CfExpressionBudgetFixture.ExpressionRules);

        // The sweep really visited every cell: the used range is the fixture's twenty rows, and a
        // run that had stopped early would leave a shorter one behind.
        run.Evaluator.Domain.UsedRange.ShouldNotBeNull().To.Row1
            .ShouldBe(CfExpressionBudgetFixture.PopulatedRows);
    }

    [Fact]
    public void The_lowered_cap_is_crossed_and_reported_once()
    {
        // FS-04 Open 29's cadence: "W2512 once per cap passed, naming the measured quantity, the
        // configured cap and the variable that raises it (FS-12 §10.4)". Under an evaluator that
        // accepts, for the reason the metering test above gives.
        //
        // Where the breach lands is arithmetic, not observation. Each cell costs five — the refused
        // rule spends nothing — so twelve whole cells spend sixty, and the first `expression` rule
        // of the thirteenth takes the sixty-first. The walk then stops at that rule's index, and on
        // the next cell the refused rule is still free and the rule after it is already past the
        // skip point: so the run ends on **cap + 1**, not the cap + 2 a sheet whose first rule
        // spends would reach (`CapFixtureTests.The_evaluation_fixture_stops_the_sheet_once_its_budget_is_spent`
        // is that sheet). The difference between those two numbers is the refused rule again.
        CfRunResult run = Run(Lowered(), Accepting());
        Sweep(run);

        long measured = CfExpressionBudgetFixture.LoweredCap + 1;

        run.Evaluator.Caps.Evaluations.ShouldBe(measured);
        run.Evaluator.Caps.SkipFrom.ShouldBe(1);

        string expected = string.Create(
                CultureInfo.InvariantCulture,
                $"CF limit exceeded ({measured} rule-by-cell evaluations on the sheet; ")
            + string.Create(
                CultureInfo.InvariantCulture,
                $"limit is {CfExpressionBudgetFixture.LoweredCap} ({Variable})); remaining rules skipped");

        Warning(run, CfWarnings.LimitExceeded).Message.ShouldBe(expected);
    }

    [Fact]
    public void The_breach_skips_the_expression_rules_and_leaves_the_refused_one_alone()
    {
        // Open 29's other half: "one `skipped` occurrence per rule the breach takes out of the run,
        // under the feature its own type is registered against", and "a rule cut mid-sheet keeps
        // the occurrence its type already earned and gains a `skipped` one, because it ran for the
        // cells before the breach and not for the cells after".
        //
        // Five rules are cut and the refused one is not — the skip point stops at index 1 and never
        // reaches index 0 — so `F-CF-expression` carries both statuses and `F-CF-color-scale`
        // carries only the `unsupported` §4 gave it. That asymmetry is the cadence stated in full:
        // a run that skipped the whole sheet, or that reported the cut rules only once, fails here.
        CfRunResult run = Run(Lowered(), Accepting());
        Sweep(run);

        CompatibilityReport report = run.Resealed();

        Entry(report, Features.F_CF_Expression, FeatureStatus.Skipped)
            .Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);

        // The second status these five carry is `rendered` and no longer `unsupported`: the
        // evaluator accepted all five at collection, so each was recorded as a rule that runs, and
        // the cap then cut it. Open 29's "a rule cut mid-sheet keeps the occurrence its type already
        // earned and gains a `skipped` one" is the same sentence read against the occurrence a rule
        // that RAN earns.
        Entry(report, Features.F_CF_Expression, FeatureStatus.Rendered)
            .Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);
        report.Features.ShouldNotContain(static entry =>
            string.Equals(entry.Id, Features.F_CF_Expression, StringComparison.Ordinal)
            && entry.Status == FeatureStatus.Unsupported);

        Entry(report, Features.F_CF_ColorScale, FeatureStatus.Unsupported).Count.ShouldBe(1);
        report.Features.ShouldNotContain(static entry =>
            string.Equals(entry.Id, Features.F_CF_ColorScale, StringComparison.Ordinal)
            && entry.Status == FeatureStatus.Skipped);
    }

    [Fact]
    public void The_run_continues_past_the_breach_and_answers_every_remaining_cell()
    {
        // "Exceeding any cap: remaining rules are skipped … and the conversion continues." The
        // cells after the breach cost nothing and are still answered — which is what "no hang"
        // means for a budget that is spent rather than a file that is refused.
        CfRunResult run = Run(Lowered(), Accepting());
        Sweep(run);

        long spent = run.Evaluator.Caps.Evaluations;

        for (int row = 1; row <= CfExpressionBudgetFixture.PopulatedRows; row++)
        {
            run.Evaluator.Evaluate(new CellRef(row, 1)).IsEmpty.ShouldBeTrue();
        }

        // A second whole sweep past a spent budget buys nothing at all.
        run.Evaluator.Caps.Evaluations.ShouldBe(spent);
    }

    [Fact]
    public void A_capped_run_gets_the_verdict_FS_09s_ladder_gives_it()
    {
        // FS-09 §4, with the causes named beside the verdict. Two `unsupported` occurrences reach
        // it here — the five `expression` rules §5.11 refuses and the one `colorScale` §4 does —
        // so this file exits **2**, and it would exit 2 with no cap in sight.
        //
        // That is worth stating rather than leaving implicit: §8's own half of the verdict is
        // `warnings` / 1, because W2512 takes no severity in the ladder and §8 asks for `skipped`
        // (FS-04 Open 29, and `docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md`). The 2 below is the
        // refusals' and not the cap's, which is why the occurrence list is asserted first.
        CfRunResult run = Run(Lowered());
        Sweep(run);

        CompatibilityReport report = run.Resealed();

        report.Features
            .Where(static entry => entry.Status == FeatureStatus.Unsupported)
            .Select(static entry => entry.Id)
            .OrderBy(static id => id, StringComparer.Ordinal)
            .ShouldBe([Features.F_CF_ColorScale, Features.F_CF_Expression]);

        report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);
        report.Result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void A_capped_run_says_the_same_thing_twice()
    {
        // FS-00 §3 R4 over the one piece of state in this module that is not a pure function of the
        // file: §8's evaluation counter. FS-04 §7 fixes the order cells are visited in, so two runs
        // of these bytes have to spend the same budget, skip the same rules and print the same
        // report.
        CompatibilityReportSerializer.ToJson(Swept())
            .ShouldBe(CompatibilityReportSerializer.ToJson(Swept()));
    }

    [Fact]
    public void Raising_the_cap_converts_the_same_bytes_untouched()
    {
        // The override path in the direction that matters: the registry row is wired to the meter,
        // so a run that resolved a larger cap does the work the smaller one refused. No W2512, and
        // nothing skipped — the `unsupported` occurrences stay, because those are what the file
        // states rather than what the cap decided.
        CfRunResult run = Run(Raised());
        Sweep(run);

        CompatibilityReport report = run.Resealed();

        run.Evaluator.Caps.Tripped.ShouldBeFalse();
        report.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal));
        report.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Skipped);
    }

    [Fact]
    public void The_fixture_directory_carries_the_generated_shape()
    {
        // FS-00 §11's layout for a generated fixture, the shape `SEC/cells-cap` set and the three
        // `CF/cap-*` fixtures follow: a README and a `gen.json` naming the parameters, and no
        // `input.xlsx` — so no `spec/excel-verdicts.json` row either, because there are no
        // committed bytes for a verdict to be pinned to.
        string directory = LayoutRepoPaths.Fixture(CfExpressionBudgetFixture.Fixture);

        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "gen.json")).ShouldBeTrue();
        File.Exists(LayoutRepoPaths.FixtureInput(CfExpressionBudgetFixture.Fixture)).ShouldBeFalse();

        LayoutRepoPaths.Doc("spec/excel-verdicts.json")
            .ShouldNotContain(CfExpressionBudgetFixture.Fixture, Case.Sensitive);
    }

    [Fact]
    public void The_gen_json_describes_the_fixture_the_generator_writes()
    {
        // For a generated fixture the `gen.json` *is* the fixture — there are no bytes in the tree
        // for a reader to fall back on — so every field is held to the thing it names rather than
        // left as a literal. Retune the generator, rename the `RENDLIO_MAX_CF_*` row or move W2512,
        // and this fails instead of a declaration quietly describing a workbook that no longer
        // crosses anything.
        JsonObject gen = GenJson();

        gen["generator"]!.GetValue<string>().ShouldBe(typeof(CfExpressionBudgetFixture).FullName);
        gen["fixture"]!.GetValue<string>().ShouldBe(CfExpressionBudgetFixture.Fixture);
        gen["limit"]!.GetValue<string>().ShouldBe(Variable);
        gen["warning"]!.GetValue<string>().ShouldBe(CfWarnings.LimitExceeded);

        JsonObject parameters = gen["parameters"]!.AsObject();
        Dictionary<string, int> numbers = new(StringComparer.Ordinal)
        {
            ["expressionRules"] = CfExpressionBudgetFixture.ExpressionRules,
            ["populatedRows"] = CfExpressionBudgetFixture.PopulatedRows,
            ["evaluatedPairs"] = CfExpressionBudgetFixture.Pairs,
            ["loweredCap"] = (int)CfExpressionBudgetFixture.LoweredCap,
            ["refusedRulePriority"] = CfExpressionBudgetFixture.RefusedRulePriority,
        };

        // Every parameter and only these: one this test does not hold to a constant is one that can
        // drift. `sqref`, `ruleType` and `refusedRuleType` are the three that are not counts.
        parameters.Select(static pair => pair.Key).OrderBy(static key => key, StringComparer.Ordinal)
            .ShouldBe(
                [.. numbers.Keys.Concat(["sqref", "ruleType", "refusedRuleType"])
                    .OrderBy(static key => key, StringComparer.Ordinal)],
                Case.Sensitive);

        foreach ((string name, int value) in numbers)
        {
            parameters[name]!.GetValue<int>().ShouldBe(value, name);
        }

        parameters["sqref"]!.GetValue<string>().ShouldBe(CfExpressionBudgetFixture.Sqref);
        parameters["ruleType"]!.GetValue<string>().ShouldBe("expression");
        parameters["refusedRuleType"]!.GetValue<string>().ShouldBe("colorScale");

        // The declaration's own arithmetic: the product is the two counts, and the cap sits inside
        // it at a whole number of cells — which is what makes the breach land on one nameable rule.
        CfExpressionBudgetFixture.Pairs.ShouldBeGreaterThan((int)CfExpressionBudgetFixture.LoweredCap);
        (CfExpressionBudgetFixture.LoweredCap % CfExpressionBudgetFixture.ExpressionRules).ShouldBe(0);
    }

    [Fact]
    public void The_README_names_both_phases_that_move_these_expectations()
    {
        // The guards above assert today's behaviour and say which phase reddens each; a reader who
        // starts at the fixture rather than at the test has to find the same two. This is what
        // stops the README describing a milestone the suite has already left.
        string readme = File.ReadAllText(
            Path.Combine(LayoutRepoPaths.Fixture(CfExpressionBudgetFixture.Fixture), "README.md"));

        readme.ShouldContain("phase 3d", Case.Sensitive);
        readme.ShouldContain("phase 3f", Case.Sensitive);
        readme.ShouldContain(Variable, Case.Sensitive);
        readme.ShouldContain(CfWarnings.LimitExceeded, Case.Sensitive);
    }

    /// <summary>The fixture's declaration, parsed.</summary>
    private static JsonObject GenJson()
    {
        using FileStream stream = File.OpenRead(Path.Combine(
            LayoutRepoPaths.Fixture(CfExpressionBudgetFixture.Fixture),
            "gen.json"));

        return JsonNode.Parse(stream)!.AsObject();
    }

    /// <summary>The published caps, with §8's third row lowered to the fixture.</summary>
    private static ResourceLimits Lowered() =>
        Caps with { MaxCfEvaluations = CfExpressionBudgetFixture.LoweredCap };

    /// <summary>
    /// The published caps unchanged — this fixture is far inside all three, which is why a run
    /// under them is where the product is readable.
    /// </summary>
    private static ResourceLimits Raised() => Caps;

    private static CfRunResult Run(ResourceLimits limits) =>
        CfRun.Of(CfExpressionBudgetFixture.Workbook(), limits);

    /// <summary>The fixture with an evaluator injected — FS-04 §5.11's seam under a stand-in.</summary>
    /// <param name="limits">The run's caps.</param>
    /// <param name="expressions">The stand-in engine.</param>
    /// <returns>The outcome.</returns>
    private static CfRunResult Run(ResourceLimits limits, ICfExpressionEvaluator expressions) =>
        CfRun.Of(CfExpressionBudgetFixture.Workbook(), limits, expressions: expressions);

    /// <summary>
    /// An evaluator that accepts every one of the five conditions and answers FALSE everywhere.
    /// </summary>
    /// <returns>The fake.</returns>
    /// <remarks>
    /// <para><b>FALSE is stated, not computed.</b> This fixture's subject is what an evaluation
    /// <em>costs</em>, not which cells it highlights, so the answer is a constant the test states
    /// rather than a formula anything interprets — FS-11 §1 constraint 1 forbids this codebase an
    /// evaluator and a fake that read <c>$A1&gt;3</c> would be one.</para>
    /// <para><b>And an accepting evaluator is what makes the cost visible at all.</b> A rule the
    /// preflight refuses never enters the walk (§8), so on a run that composes no engine — which is
    /// every conversion on this build — the counter is zero and there is no product to measure.
    /// <see cref="A_run_that_composes_no_engine_spends_nothing_on_any_expression_rule"/> is that
    /// state asserted in its own right.</para>
    /// </remarks>
    private static CfFakeExpressionEvaluator Accepting() =>
        new CfFakeExpressionEvaluator().Defaulting(new CellValue.Boolean(false));

    /// <summary>Evaluates every cell of the fixture's used range, in FS-04 §7's order.</summary>
    private static void Sweep(CfRunResult run)
    {
        foreach (CellRef cell in Rendered(run))
        {
            run.Evaluator.Evaluate(cell);
        }
    }

    /// <summary>
    /// FS-11 §2.7 (b)'s pass over the same cells — what <see cref="CfSheetEvaluation.Walk"/> runs
    /// before FS-04 §7's walk reaches the first of them.
    /// </summary>
    /// <param name="run">The run.</param>
    private static void Pass(CfRunResult run) => run.Evaluator.RunFormattingPass(Rendered(run));

    /// <summary>
    /// The sheet's cells in FS-04 §7's order — the used range, row-major, which for this generated
    /// fixture is every cell FS-03 would render.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>The cell list.</returns>
    private static List<CellRef> Rendered(CfRunResult run)
    {
        CellRange used = run.Evaluator.Domain.UsedRange.ShouldNotBeNull();
        List<CellRef> cells = [];

        for (int row = used.From.Row1; row <= used.To.Row1; row++)
        {
            for (int column = used.From.Col1; column <= used.To.Col1; column++)
            {
                cells.Add(new CellRef(row, column));
            }
        }

        return cells;
    }

    private static CompatibilityReport Swept()
    {
        CfRunResult run = Run(Lowered());
        Sweep(run);
        return run.Resealed();
    }

    private static ReportWarning Warning(CfRunResult run, string code) =>
        run.Resealed().Warnings
            .Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    private static FeatureEntry Entry(CompatibilityReport report, string id, FeatureStatus status) =>
        report.Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();
}
