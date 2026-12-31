using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §8's three caps, end to end: <c>CF/cap-rules</c>, <c>CF/cap-stats-domain</c> and
/// <c>CF/cap-evaluations</c> through the real FS-01 parse and the real evaluator, under the
/// published caps and under overrides.
/// </summary>
/// <remarks>
/// <para>§8 states one consequence for all three — "exceeding any cap: remaining rules are skipped,
/// W2512 (error), affected features reported status=skipped" — and the conversion <em>continues</em>.
/// So every fixture below asserts the same five things: the run finishes, W2512 is raised once and
/// names the cap and its variable, the rules past the skip point are reported <c>skipped</c>, the
/// rules before it are untouched, and the work the run does is bounded by the cap rather than by
/// the file.</para>
/// <para><b>Exit code.</b> §8's sentence ends "exit code ≥ 2", and that is the one half of it this
/// front cannot deliver: FS-09 §4's second disjunct is <c>warnings</c> / 1 for any <c>warn</c> or
/// <c>error</c> warning, so a W2512 at <c>error</c> plus <c>skipped</c> occurrences resolves to 1
/// and no further — exit 2 needs an <c>unsupported</c> occurrence, and §8 says <c>skipped</c>.
/// (RE-1148's floor is below this: it sits between <c>info</c> and <c>warn</c>, and W2512 is
/// <c>error</c>, so nothing about this row moved with it.) FS-09 §4 also settles the
/// general case against the module ("no module exempts its own code from this"), so this is not
/// FS-04's to decide. Filed as <b>FS-04 Open 29</b> and pinned by
/// <see cref="A_capped_run_gets_the_verdict_FS_09s_ladder_gives_it(string)"/>, which reads the
/// verdict off a swept report for all three fixtures — so the day the row is settled that test
/// fails rather than this remark, the row and the three READMEs drifting apart in silence.</para>
/// <para><b>If that test has just reddened, read
/// <c>docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md</c> before changing it.</b> That document
/// (RE-797) puts the row's exit-code half in front of the FS-09 owner, prices all three
/// resolutions and writes the day-of edit for each; this class is edit (e) of its §2.7. Which
/// assertions below are supposed to move depends on which was ruled, and the test was written to
/// fail under two of the three.</para>
/// </remarks>
public sealed class CapFixtureTests
{
    /// <summary>The caps as an unconfigured run resolves them (FS-12 §5's Default column).</summary>
    private static ResourceLimits Caps => CfRun.Limits;

    [Fact]
    public void The_rule_count_fixture_skips_exactly_the_rule_past_the_cap()
    {
        // §8's first cap, and the only one decided before a cell is looked at: 65 537 rules against
        // a cap of 65 536. One rule over, so the report's `count` has exactly one possible cause.
        CfRunResult run = Run(CfCapFixtures.CapRules);

        run.Rules.Count.ShouldBe(CfCapFixtures.RuleCount);
        run.Evaluator.Caps.SkipFrom.ShouldBe(Caps.MaxCfRulesPerSheet);

        run.Warning(CfWarnings.LimitExceeded).Message.ShouldBe(
            "CF limit exceeded (65537 cfRules on the sheet; limit is 65536 "
            + "(RENDLIO_MAX_CF_RULES)); remaining rules skipped");

        FeatureEntry skipped = run.Feature(Features.F_CF_Blanks, FeatureStatus.Skipped);
        skipped.Count.ShouldBe(1);
        skipped.Detail.ShouldBe(CfCaps.SkippedDetail);

        // And the 65 536 rules inside the cap are untouched: each is `rendered`, and nothing else is
        // said of them. Only the FS-04 rows — the parse and style stages record their own occurrences
        // over the same builder, and those are not this front's.
        ConditionalFormatting(run.Report)
            .Single(static entry => entry.Status != FeatureStatus.Skipped)
            .ShouldSatisfyAllConditions(
                entry => entry.Status.ShouldBe(FeatureStatus.Rendered),
                entry => entry.Count.ShouldBe(Caps.MaxCfRulesPerSheet));
    }

    [Fact]
    public void The_rule_past_the_cap_is_evaluated_for_no_cell_at_all()
    {
        // What "skipped" costs, read off an answer rather than off the report: the rule the cap
        // takes out never matches, and the ones inside it still do. The three cells hold numbers,
        // so `containsBlanks` matches none of them — which is what makes the *count* of matched
        // rules the subject here and not the rules' verdicts.
        CfRunResult run = Run(CfCapFixtures.CapRules);
        CfRule last = run.Rules[^1];

        run.Evaluator.Candidates(A1.Parse("A1")).Count.ShouldBe(CfCapFixtures.RuleCount);
        run.Evaluator.Evaluate(A1.Parse("A1")).Matched.ShouldBeEmpty();

        // §8 skipped it, so §7's slot is refused rather than walked — the same refusal the
        // evaluation loop applies, reachable through the public accessor.
        Should.Throw<InvalidOperationException>(() => run.Evaluator.StatisticsFor(last));
    }

    [Fact]
    public void The_stats_domain_fixture_skips_the_rule_whose_domain_is_over_the_cap()
    {
        // §8's second cap. FS-01 §3 ignores `dimension` and computes the used range from actual
        // cells, so the fixture puts a real cell in the far corner: 16 384 × 300 = 4 915 200 cells,
        // 915 200 past the cap. The rule is metered before its first match, so the walk the cap
        // exists to refuse never starts.
        CfRunResult run = Run(CfCapFixtures.CapStats);
        CfRule rule = run.Rules.ShouldHaveSingleItem();

        run.Evaluator.Domain.CellsFor(rule.Ranges).ShouldBe(4_915_200L);
        run.Evaluator.Caps.SkipFrom.ShouldBe(int.MaxValue);

        run.Evaluator.Evaluate(A1.Parse("A1")).IsEmpty.ShouldBeTrue();

        run.Evaluator.Caps.SkipFrom.ShouldBe(0);
        Warning(run, CfWarnings.LimitExceeded).Message.ShouldBe(
            "CF limit exceeded (4915200 cells in one rule's statistics domain; limit is 4000000 "
            + "(RENDLIO_MAX_CF_STATS_CELLS)); remaining rules skipped");

        Feature(run, Features.F_CF_Blanks, FeatureStatus.Skipped).Count.ShouldBe(1);

        // Not an evaluation: the domain meter runs ahead of the counter, so a rule refused for its
        // domain never spends against §8's third cap.
        run.Evaluator.Caps.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void The_statistics_accessor_trips_the_domain_cap_it_is_the_other_way_into()
    {
        // §7's slot has two callers — the evaluation loop and this public accessor — and the cap has
        // to be the same one on both, or a caller that asked for a rule's statistics directly would
        // buy the multi-million-cell walk §8 exists to refuse.
        // `The_rule_past_the_cap_is_evaluated_for_no_cell_at_all` reaches the accessor for a rule
        // some *other* cap had already skipped, so it pins only the cheap `at >= SkipFrom` half.
        // Here nothing has looked at the rule yet: the measurement, the refusal, W2512 and the
        // `skipped` occurrence all have to come out of this one call, or they do not happen at all.
        CfRunResult run = Run(CfCapFixtures.CapStats);
        CfRule rule = run.Rules.ShouldHaveSingleItem();

        run.Evaluator.Caps.Tripped.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => run.Evaluator.StatisticsFor(rule));

        run.Evaluator.Caps.SkipFrom.ShouldBe(0);
        run.Evaluator.Caps.Evaluations.ShouldBe(0);

        Warning(run, CfWarnings.LimitExceeded).Message
            .ShouldContain("cells in one rule's statistics domain");
        Feature(run, Features.F_CF_Blanks, FeatureStatus.Skipped).Count.ShouldBe(1);

        // Idempotent: the rule is out of the run, so a second call refuses on the skip point rather
        // than measuring again — one breach, one warning, one occurrence.
        Should.Throw<InvalidOperationException>(() => run.Evaluator.StatisticsFor(rule));
        Feature(run, Features.F_CF_Blanks, FeatureStatus.Skipped).Count.ShouldBe(1);
    }

    [Fact]
    public void The_evaluation_fixture_stops_the_sheet_once_its_budget_is_spent()
    {
        // §8's third cap: 501 rules over 20 000 cells is 10 020 000 (rule × cell) pairs against a
        // cap of 10 000 000. The counter is per sheet, so passing it is not a fact about one rule —
        // the breach skips the rest of the priority order for that cell, and the next cell's first
        // rule then passes it again and takes the rest. Two steps, and the sheet is done.
        CfRunResult run = Run(CfCapFixtures.CapEvaluations);
        run.Rules.Count.ShouldBe(CfCapFixtures.EvaluationRules);

        Sweep(run);

        // Bounded by the cap and not by the file: the fixture would cost 10 020 000 pairs and the
        // run spent 10 000 002 — the breaching pair, and the one on the next cell that took the
        // whole order out. Every remaining cell costs nothing at all, which is why this finishes.
        run.Evaluator.Caps.Evaluations.ShouldBe(Caps.MaxCfEvaluations + 2);
        run.Evaluator.Caps.SkipFrom.ShouldBe(0);

        Warning(run, CfWarnings.LimitExceeded).Message.ShouldBe(
            "CF limit exceeded (10000001 rule-by-cell evaluations on the sheet; limit is 10000000 "
            + "(RENDLIO_MAX_CF_EVALUATIONS)); remaining rules skipped");

        // Every rule of the sheet, because the sheet's budget is what ran out.
        Feature(run, Features.F_CF_Blanks, FeatureStatus.Skipped)
            .Count.ShouldBe(CfCapFixtures.EvaluationRules);
    }

    [Fact]
    public void A_capped_run_says_the_same_thing_twice()
    {
        // FS-00 §3 R4 over the one path in this module whose state is not a pure function of the
        // file: §8's evaluation counter. FS-04 §7 fixes the order cells are evaluated in, so two
        // runs of one workbook have to skip the same rules and print the same report.
        foreach (string fixture in CfCapFixtures.All)
        {
            CompatibilityReportSerializer.ToJson(Swept(fixture))
                .ShouldBe(CompatibilityReportSerializer.ToJson(Swept(fixture)), fixture);
        }
    }

    [Theory]
    [InlineData(CfCapFixtures.CapRules)]
    [InlineData(CfCapFixtures.CapStats)]
    [InlineData(CfCapFixtures.CapEvaluations)]
    public void A_capped_run_gets_the_verdict_FS_09s_ladder_gives_it(string fixture)
    {
        // The half of §8's sentence this front does not deliver — "exit code ≥ 2" — measured off
        // the report rather than argued about in prose. This is what **FS-04 Open 29** rests on:
        // the row, the three fixture READMEs and the class remark above all state that a capped run
        // exits 1, and without an assertion the day the row is settled they would drift instead of
        // failing. Settling it in either documented direction reddens this: §8's status becoming
        // `unsupported` fails the first assertion below and the last three; FS-09 §4 gaining a rule
        // for `skipped` fails the last two, which is why the verdict is read as a status *and* as a
        // number. The row cannot be closed with this test still green.
        //
        // The cause is asserted beside the verdict: a run that never tripped a cap would reach
        // `warnings` too, off some other stage's warning, and pin nothing.
        CompatibilityReport report = Swept(fixture);

        ConditionalFormatting(report)
            .ShouldContain(entry => entry.Status == FeatureStatus.Skipped, fixture);
        report.Warnings.ShouldContain(
            warning => string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal),
            fixture);

        // FS-09 §4 takes no severity, so W2512 at `error` is still just "a warning was recorded";
        // exit 2 needs an `unsupported` occurrence and §8 asks for `skipped`. Hence `warnings`, and
        // FS-00 §8 maps that to 1.
        report.Features.ShouldNotContain(entry => entry.Status == FeatureStatus.Unsupported, fixture);
        report.Result.Status.ShouldBe(ReportStatus.Warnings, fixture);
        report.Result.ExitCode.ShouldBe(1, fixture);
    }

    [Theory]
    [InlineData(CfCapFixtures.CapRules)]
    [InlineData(CfCapFixtures.CapStats)]
    [InlineData(CfCapFixtures.CapEvaluations)]
    public void Raising_the_cap_it_breaches_converts_the_same_file_untouched(string fixture)
    {
        // The override path, end to end and in the direction that matters: the registry row is
        // wired to the meter, so a run that resolved a larger cap does the work the smaller one
        // refused. FS-12 §5's precedence is applied by the host, so the record arrives already
        // resolved — which is what lets this be asserted without a process environment.
        CfRunResult run = Run(fixture, Raised());
        Sweep(run);

        CompatibilityReport report = run.Resealed();

        run.Evaluator.Caps.Tripped.ShouldBeFalse(fixture);
        ConditionalFormatting(report).ShouldAllBe(static entry => entry.Status == FeatureStatus.Rendered);

        // "Untouched" means no cap was passed, not that the file earns no report line at all: one of
        // these three states a whole-row `@sqref` (`CF/cap-stats-domain`'s `A1:XFD300`, which is what
        // makes its domain 4 915 200 cells), and FS-04's W2509 is raised for exactly that shape
        // whatever the caps are. So the expectation is read off the rule's own ranges rather than
        // stated per fixture — a generator that changed a sqref would move both sides together, and a
        // W2509 that started firing on a rectangle would fail here.
        int wholeColumn = run.Rules.Count(static rule => CfRanges.CoversWholeRowsOrColumns(rule.Ranges));

        report.Warnings.Select(static warning => warning.Code)
            .ShouldBe(Enumerable.Repeat(CfWarnings.WholeColumnRange, wholeColumn), fixture);
    }

    [Fact]
    public void Lowering_a_cap_trips_a_workbook_that_is_far_inside_it()
    {
        // The other direction, over a committed fixture that breaches nothing at the published
        // caps: each row is read at the meter rather than baked in, so a smaller cap refuses a
        // smaller file. Three assertions, one per row, because a meter wired to the wrong registry
        // row would still pass any one of them.
        CfRunResult rules = Run(CfFixtureNames.PriorityStop, Caps with { MaxCfRulesPerSheet = 5 });
        rules.Evaluator.Caps.SkipFrom.ShouldBe(5);
        Warning(rules, CfWarnings.LimitExceeded).Message.ShouldContain("RENDLIO_MAX_CF_RULES");

        // The two per-cell rows trip at whichever rule the cell reaches first, which is a fact
        // about that workbook's priority order and not about the cap — so the assertion is that
        // the sheet stopped short of its own rules, and which variable said so.
        CfRunResult domain = Run(CfFixtureNames.PriorityStop, Caps with { MaxCfStatsDomainCells = 1 });
        domain.Evaluator.Evaluate(A1.Parse("B2"));
        domain.Evaluator.Caps.SkipFrom.ShouldBeLessThan(domain.Rules.Count);
        Warning(domain, CfWarnings.LimitExceeded).Message.ShouldContain("RENDLIO_MAX_CF_STATS_CELLS");

        CfRunResult evaluations = Run(CfFixtureNames.PriorityStop, Caps with { MaxCfEvaluations = 1 });
        evaluations.Evaluator.Evaluate(A1.Parse("B2"));
        evaluations.Evaluator.Evaluate(A1.Parse("B3"));
        evaluations.Evaluator.Caps.SkipFrom.ShouldBeLessThan(evaluations.Rules.Count);
        Warning(evaluations, CfWarnings.LimitExceeded).Message.ShouldContain("RENDLIO_MAX_CF_EVALUATIONS");
    }

    [Theory]
    [InlineData(CfCapFixtures.CapRules)]
    [InlineData(CfCapFixtures.CapStats)]
    [InlineData(CfCapFixtures.CapEvaluations)]
    public void Each_fixture_is_over_one_cap_and_under_the_other_two(string fixture)
    {
        // A workbook over two caps would pass whichever meter ran first, and no assertion in this
        // file could tell which — so each fixture's separation is read off its own parsed model.
        // §8 says the three "do not compose on their own", which is the property this asserts.
        CfRunResult run = Run(fixture, Raised());
        long rules = run.Rules.Count;
        long widest = 0;
        long pairs = 0;

        foreach (CfRule rule in run.Rules)
        {
            long cells = run.Evaluator.Domain.CellsFor(rule.Ranges);
            widest = Math.Max(widest, cells);
            pairs += cells;
        }

        (long Measured, long Cap)[] measured =
        [
            (rules, Caps.MaxCfRulesPerSheet),
            (widest, Caps.MaxCfStatsDomainCells),
            (pairs, Caps.MaxCfEvaluations),
        ];

        measured.Count(pair => pair.Measured > pair.Cap).ShouldBe(1, fixture);
    }

    [Fact]
    public void The_container_guards_pass_every_cap_fixture_through_to_FS_04()
    {
        // A generated hostile workbook that tripped an FS-12 §5 container limit would never reach
        // §8 at all, and every assertion above would then be asserting the wrong refusal. Run() has
        // already proved it for the published caps — the packages parse — so what is left is the
        // quantity that makes the second fixture plausible: its used range is inside the
        // fifty million cells FS-12 §5 lets a workbook print while being outside FS-04 §8's four million.
        CfRunResult run = Run(CfCapFixtures.CapStats, Raised());
        CellRange used = run.Evaluator.Domain.UsedRange.ShouldNotBeNull();

        long cells = (long)(used.To.Row1 - used.From.Row1 + 1) * (used.To.Col1 - used.From.Col1 + 1);
        cells.ShouldBe(4_915_200L);
        cells.ShouldBeLessThan(Caps.MaxUsedRangeCells);
        cells.ShouldBeGreaterThan(Caps.MaxCfStatsDomainCells);
    }

    [Theory]
    [InlineData(CfCapFixtures.CapRules)]
    [InlineData(CfCapFixtures.CapStats)]
    [InlineData(CfCapFixtures.CapEvaluations)]
    public void Each_fixture_directory_carries_the_generated_shape(string fixture)
    {
        // FS-00 §11's layout for a generated fixture, the shape `SEC/cells-cap` set: a README and a
        // `gen.json` naming the parameters, and no `input.xlsx` — because there are no bytes in the
        // tree to keep in step with anything.
        File.Exists(Path.Combine(LayoutRepoPaths.Fixture(fixture), "README.md")).ShouldBeTrue(fixture);
        File.Exists(Path.Combine(LayoutRepoPaths.Fixture(fixture), "gen.json")).ShouldBeTrue(fixture);
        File.Exists(LayoutRepoPaths.FixtureInput(fixture)).ShouldBeFalse(fixture);
    }

    [Theory]
    [InlineData(CfCapFixtures.CapRules, LimitKind.CfRulesPerSheet)]
    [InlineData(CfCapFixtures.CapStats, LimitKind.CfStatsDomainCells)]
    [InlineData(CfCapFixtures.CapEvaluations, LimitKind.CfEvaluations)]
    public void Each_gen_json_describes_the_fixture_the_generator_writes(string fixture, LimitKind kind)
    {
        // For a generated fixture the `gen.json` *is* the fixture — there are no bytes in the tree
        // for a reader to fall back on — so every field of it is held to the thing it names rather
        // than left as a literal. Retune `CfCapFixtures`, rename a `RENDLIO_MAX_CF_*` row or move
        // W2512, and one of these fails instead of three declarations quietly describing a workbook
        // that no longer exists. The shape `SEC/cells-cap` set:
        // `Rendlio.Ooxml.Tests.MemoryCapFixtureTests` parses its own for the same stated reason.
        JsonObject gen = GenJson(fixture);

        gen["generator"]!.GetValue<string>().ShouldBe(typeof(CfCapFixtures).FullName, fixture);
        gen["fixture"]!.GetValue<string>().ShouldBe(fixture);
        gen["limit"]!.GetValue<string>()
            .ShouldBe(ResourceLimitRegistry.For(kind).EnvironmentVariable, fixture);
        gen["warning"]!.GetValue<string>().ShouldBe(CfWarnings.LimitExceeded, fixture);

        JsonObject parameters = gen["parameters"]!.AsObject();
        Dictionary<string, int> numbers = Parameters(fixture);

        // Every parameter and only these: one this test does not hold to a constant is one that can
        // drift. `ruleType` and `sqref` are the two that are not counts.
        parameters.Select(static pair => pair.Key).OrderBy(static key => key, StringComparer.Ordinal)
            .ShouldBe(
                [.. numbers.Keys.Concat(["ruleType", "sqref"]).OrderBy(static key => key, StringComparer.Ordinal)],
                Case.Sensitive,
                fixture);

        foreach ((string name, int value) in numbers)
        {
            parameters[name]!.GetValue<int>().ShouldBe(value, $"{fixture} {name}");
        }

        parameters["ruleType"]!.GetValue<string>().ShouldBe(CfCapFixtures.RuleType, fixture);
        parameters["sqref"]!.GetValue<string>().ShouldBe(CfCapFixtures.SqrefOf(fixture), fixture);
    }

    /// <summary>
    /// The report's FS-04 rows. The parse and style stages write their own <c>rendered</c>
    /// occurrences to the same builder — <c>F-PARSE-*</c>, <c>F-STY-*</c> — and a §8 assertion that
    /// counted those would be reading the whole pipeline's report as if it were this front's.
    /// </summary>
    private static IReadOnlyList<FeatureEntry> ConditionalFormatting(CompatibilityReport report) =>
        [.. report.Features.Where(static entry => entry.Id.StartsWith("F-CF-", StringComparison.Ordinal))];

    /// <summary>A fixture's declaration, parsed.</summary>
    private static JsonObject GenJson(string fixture)
    {
        using FileStream stream = File.OpenRead(Path.Combine(LayoutRepoPaths.Fixture(fixture), "gen.json"));
        return JsonNode.Parse(stream)!.AsObject();
    }

    /// <summary>
    /// The counts a fixture's <c>gen.json</c> publishes, taken from the generator that writes the
    /// bytes — the numbers, and their names in the declaration.
    /// </summary>
    /// <remarks>
    /// Per fixture rather than one shape for all three, because each one is a different quantity:
    /// the rule cap is breached by rules, the domain cap by the used range, and the evaluation cap
    /// by the product of the two.
    /// </remarks>
    private static Dictionary<string, int> Parameters(string fixture) => fixture switch
    {
        CfCapFixtures.CapRules => new(StringComparer.Ordinal)
        {
            ["cfRules"] = CfCapFixtures.RuleCount,
        },
        CfCapFixtures.CapStats => new(StringComparer.Ordinal)
        {
            ["usedRangeColumns"] = CfCapFixtures.StatsColumns,
            ["usedRangeRows"] = CfCapFixtures.StatsRows,
        },
        CfCapFixtures.CapEvaluations => new(StringComparer.Ordinal)
        {
            ["cfRules"] = CfCapFixtures.EvaluationRules,
            ["populatedColumns"] = CfCapFixtures.EvaluationColumns,
            ["populatedRows"] = CfCapFixtures.EvaluationRows,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown CF cap fixture."),
    };

    private static ReportWarning Warning(CfRunResult run, string code) =>
        run.Resealed().Warnings
            .Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    private static FeatureEntry Feature(CfRunResult run, string id, FeatureStatus status) =>
        run.Resealed().Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>The published caps with all three of §8's rows raised past every fixture.</summary>
    /// <remarks>
    /// One record for all three fixtures, so a test that means "this file is inside every cap"
    /// cannot accidentally raise only the one it breaches.
    /// </remarks>
    private static ResourceLimits Raised() => Caps with
    {
        MaxCfRulesPerSheet = 100_000,
        MaxCfStatsDomainCells = 10_000_000L,
        MaxCfEvaluations = 100_000_000L,
    };

    private static CfRunResult Run(string fixture, ResourceLimits? limits = null) =>
        CfCapFixtures.All.Contains(fixture, StringComparer.Ordinal)
            ? CfRun.Of(CfCapFixtures.Workbook(fixture), limits ?? Caps)
            : CfRun.Of(File.ReadAllBytes(LayoutRepoPaths.FixtureInput(fixture)), limits ?? Caps);

    /// <summary>Evaluates every cell of a fixture's used range, in FS-04 §7's order.</summary>
    private static void Sweep(CfRunResult run)
    {
        if (run.Evaluator.Domain.UsedRange is not CellRange used)
        {
            return;
        }

        for (int row = used.From.Row1; row <= used.To.Row1; row++)
        {
            for (int column = used.From.Col1; column <= used.To.Col1; column++)
            {
                run.Evaluator.Evaluate(new CellRef(row, column));
            }
        }
    }

    private static CompatibilityReport Swept(string fixture)
    {
        CfRunResult run = Run(fixture);
        Sweep(run);
        return run.Resealed();
    }
}
