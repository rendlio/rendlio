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
/// <para><b>Guard style: these assertions are today's behaviour, and they name the two phases of
/// RE-1153 that move them.</b> Today an <c>expression</c> rule spends, and it spends for a reason
/// that will not survive: <c>CfMatcher</c> answers <see langword="false"/> for the type
/// unconditionally, but it answers <em>after</em> <c>CfCaps.MayEvaluate</c> has already taken the
/// unit. So the number is right and the mechanism behind it is temporary.</para>
/// <list type="bullet">
/// <item><description><b>Phase 3d</b>, the layout child, brings FS-11 §3.3's per-rule preflight in
/// — and at its merge point there is no native library and the certified profile's
/// <c>formatting</c> scope is empty, so every <c>expression</c> rule is refused at preflight. A
/// refused rule is skipped <em>before</em> the meter, so the counter goes to zero and the lowered
/// cap is never crossed: <see cref="Each_expression_rule_spends_one_unit_per_cell"/> and
/// <see cref="The_lowered_cap_is_crossed_and_reported_once"/> are what redden on it. That is the
/// dip, not the destination — it is the same phase that makes
/// <see cref="Only_a_rule_the_front_refuses_spends_nothing"/> true of an <c>expression</c> rule for
/// the first time.</description></item>
/// <item><description><b>Phase 3f</b>, the programme acceptance that joins the adapter and the
/// certified profile, is where the five conditions are evaluated for real and the same two numbers
/// come back — a hundred pairs, a cap crossed at the sixty-first — this time because an engine was
/// asked a hundred questions.</description></item>
/// </list>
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
        // **A guard phase 3d reddens, and phase 3f restores.** §8's "one unit per (rule, cell)
        // pair", measured where it is measurable: under a cap nothing crosses, so the counter after
        // a full sweep is the product itself rather than the cap plus a remainder.
        //
        // The number is the *whole* claim. 100 is five rules over twenty cells; 120 would be six,
        // which is what the sheet would cost if the refused rule spent; 20 would be a per-cell
        // meter; 5 would be a per-rule one. Only the product explains it.
        CfRunResult run = Run(Raised());
        Sweep(run);

        run.Evaluator.Caps.Evaluations.ShouldBe(CfExpressionBudgetFixture.Pairs);
        run.Evaluator.Caps.Tripped.ShouldBeFalse();

        // Nothing was skipped and nothing was capped, so the report carries what collection put
        // there and no more — the `skipped` occurrences below are the lowered cap's alone.
        run.Resealed().Features.ShouldNotContain(
            static entry => entry.Status == FeatureStatus.Skipped);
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
        // **It is a `colorScale` and not an `expression` rule because today's code has no
        // preflight.** FS-04 §4 refuses a cfvo stating `percentile @val=150` and sets the flag the
        // evaluation loop tests *before* metering; an `expression` rule is refused by `CfMatcher`
        // answering false, which happens *after*. So this pins the mechanism the claim is about,
        // and phase 3d is where `expression` rules start arriving through the same flag — at which
        // point this test keeps passing and the two above redden.
        CfRunResult run = Run(Raised());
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
    public void The_lowered_cap_is_crossed_and_reported_once()
    {
        // **A guard phase 3d reddens, and phase 3f restores.** FS-04 Open 29's cadence: "W2512 once
        // per cap passed, naming the measured quantity, the configured cap and the variable that
        // raises it (FS-12 §10.4)".
        //
        // Where the breach lands is arithmetic, not observation. Each cell costs five — the refused
        // rule spends nothing — so twelve whole cells spend sixty, and the first `expression` rule
        // of the thirteenth takes the sixty-first. The walk then stops at that rule's index, and on
        // the next cell the refused rule is still free and the rule after it is already past the
        // skip point: so the run ends on **cap + 1**, not the cap + 2 a sheet whose first rule
        // spends would reach (`CapFixtureTests.The_evaluation_fixture_stops_the_sheet_once_its_budget_is_spent`
        // is that sheet). The difference between those two numbers is the refused rule again.
        CfRunResult run = Run(Lowered());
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
        CfRunResult run = Run(Lowered());
        Sweep(run);

        CompatibilityReport report = run.Resealed();

        Entry(report, Features.F_CF_Expression, FeatureStatus.Skipped)
            .Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);
        Entry(report, Features.F_CF_Expression, FeatureStatus.Unsupported)
            .Count.ShouldBe(CfExpressionBudgetFixture.ExpressionRules);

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
        CfRunResult run = Run(Lowered());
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

    /// <summary>Evaluates every cell of the fixture's used range, in FS-04 §7's order.</summary>
    private static void Sweep(CfRunResult run)
    {
        CellRange used = run.Evaluator.Domain.UsedRange.ShouldNotBeNull();

        for (int row = used.From.Row1; row <= used.To.Row1; row++)
        {
            for (int column = used.From.Col1; column <= used.To.Col1; column++)
            {
                run.Evaluator.Evaluate(new CellRef(row, column));
            }
        }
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
