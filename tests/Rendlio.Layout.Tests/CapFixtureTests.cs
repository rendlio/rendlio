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
/// front cannot deliver: FS-09 §4 is normative that "severity is not an input to this ladder", so a
/// W2512 at <c>error</c> plus <c>skipped</c> occurrences resolves to <c>warnings</c> / 1 — exit 2
/// needs an <c>unsupported</c> occurrence, and §8 says <c>skipped</c>. FS-09 §4 also settles the
/// general case against the module ("no module exempts its own code from this"), so this is not
/// FS-04's to decide. Filed as <b>FS-04 Open 28</b>; the assertions below pin what the ladder
/// actually returns, so the day the row is settled they fail rather than drift.</para>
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

        // And the 65 536 rules inside the cap are untouched: none of them is reported at all,
        // because `containsBlanks` earns no occurrence from its type and claims no dxf. A skip that
        // had run away would show up here as a second entry rather than as a missing one. Only the
        // FS-04 rows — the parse and style stages record their own `rendered` occurrences over the
        // same builder, and those are not this front's.
        ConditionalFormatting(run.Report).ShouldHaveSingleItem();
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
        report.Warnings.ShouldBeEmpty(fixture);
        ConditionalFormatting(report).ShouldBeEmpty(fixture);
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
        // quantity that makes the second fixture plausible: its used range is inside FS-12 §5's
        // fifty-million cap while being outside FS-04 §8's four-million one.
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

    /// <summary>
    /// The report's FS-04 rows. The parse and style stages write their own <c>rendered</c>
    /// occurrences to the same builder — <c>F-PARSE-*</c>, <c>F-STY-*</c> — and a §8 assertion that
    /// counted those would be reading the whole pipeline's report as if it were this front's.
    /// </summary>
    private static IReadOnlyList<FeatureEntry> ConditionalFormatting(CompatibilityReport report) =>
        [.. report.Features.Where(static entry => entry.Id.StartsWith("F-CF-", StringComparison.Ordinal))];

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
