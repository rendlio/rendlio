using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/time-period</c> — FS-04 §5.7's ten windows, end to end through the FS-01
/// parse, against the reference date the fixture's README pins.
/// </summary>
/// <remarks>
/// <para><b>R is passed in, not read from the file.</b> §5.7 resolves the reference date from the
/// run's options, so the workbook carries only serials and every run below states
/// <see cref="CfFixtureNames.TimePeriodReference"/> explicitly. That is what makes this fixture's
/// expected output fixed geometry: a test that let R float would answer differently tomorrow, and
/// the double-emission byte compare would flap.</para>
/// <para><b>Priority n is row n of §5.7's table.</b> The ten rules are stated in the section's own
/// order at priorities 1–10, none of them carrying <c>stopIfTrue</c>, so the set of priorities that
/// matched a cell is the answer to all ten questions at once.</para>
/// </remarks>
public sealed class TimePeriodFixtureTests
{
    /// <summary>The sqref every rule of the fixture shares, and so every report entry's location.</summary>
    private const string Range = "A1:A27";

    [Fact]
    public void The_ten_rules_arrive_in_FS_04_5_7s_own_table_order()
    {
        CfRunResult run = Run();

        run.Rules.Select(static rule => (rule.Priority, rule.Type, rule.TimePeriod)).ShouldBe(
        [
            (1, CfRuleType.TimePeriod, TimePeriod.Today),
            (2, CfRuleType.TimePeriod, TimePeriod.Yesterday),
            (3, CfRuleType.TimePeriod, TimePeriod.Tomorrow),
            (4, CfRuleType.TimePeriod, TimePeriod.Last7Days),
            (5, CfRuleType.TimePeriod, TimePeriod.ThisWeek),
            (6, CfRuleType.TimePeriod, TimePeriod.LastWeek),
            (7, CfRuleType.TimePeriod, TimePeriod.NextWeek),
            (8, CfRuleType.TimePeriod, TimePeriod.ThisMonth),
            (9, CfRuleType.TimePeriod, TimePeriod.LastMonth),
            (10, CfRuleType.TimePeriod, TimePeriod.NextMonth),
        ]);
    }

    [Theory]

    // 1  2023-12-01 — well inside lastMonth
    [InlineData("A1", new[] { 9 })]

    // 2  2023-12-31 — lastMonth's last day
    [InlineData("A2", new[] { 9 })]

    // 3  2024-01-06 — thisMonth only: the day before lastWeek opens
    [InlineData("A3", new[] { 8 })]

    // 4  2024-01-07 — lastWeek's first day, a Sunday
    [InlineData("A4", new[] { 6, 8 })]

    // 5  2024-01-10 — inside lastWeek, one day before last7Days opens
    [InlineData("A5", new[] { 6, 8 })]

    // 6  2024-01-11 — last7Days' first day, R − 6
    [InlineData("A6", new[] { 4, 6, 8 })]

    // 7  2024-01-13 — lastWeek's last day, a Saturday
    [InlineData("A7", new[] { 4, 6, 8 })]

    // 8  2024-01-14 — thisWeek's first day, a Sunday
    [InlineData("A8", new[] { 4, 5, 8 })]

    // 9  2024-01-16 — yesterday
    [InlineData("A9", new[] { 2, 4, 5, 8 })]

    // 10 2024-01-17 — R itself
    [InlineData("A10", new[] { 1, 4, 5, 8 })]

    // 11 2024-01-17 13:45 — the same day once §5.7's floor(serial) has run
    [InlineData("A11", new[] { 1, 4, 5, 8 })]

    // 12 2024-01-18 — tomorrow, and past last7Days, whose window ends at R
    [InlineData("A12", new[] { 3, 5, 8 })]

    // 13 2024-01-20 — thisWeek's last day, a Saturday
    [InlineData("A13", new[] { 5, 8 })]

    // 14 2024-01-21 — nextWeek's first day, a Sunday
    [InlineData("A14", new[] { 7, 8 })]

    // 15 2024-01-27 — nextWeek's last day, a Saturday
    [InlineData("A15", new[] { 7, 8 })]

    // 16 2024-01-28 — thisMonth only: the day after nextWeek closes
    [InlineData("A16", new[] { 8 })]

    // 17 2024-01-31 — thisMonth's last day
    [InlineData("A17", new[] { 8 })]

    // 18 2024-02-01 — nextMonth's first day
    [InlineData("A18", new[] { 10 })]

    // 19 2024-02-29 — a real leap day, inside nextMonth
    [InlineData("A19", new[] { 10 })]

    // 20 2024-03-01 — past nextMonth: on no window at all
    [InlineData("A20", new int[0])]
    public void Every_row_matches_exactly_the_windows_FS_04_5_7_puts_it_in(string cell, int[] priorities)
    {
        // The whole of §5.7's table in one statement, read against R = 2024-01-17 (a Wednesday):
        // every window has a row just inside each of its ends and a row just outside, so a boundary
        // that moved by a day shows up on the row it is wrong about. The priorities are §5.7's own
        // ten rows in order — 1 today … 10 nextMonth.
        Run().MatchedPriorities(cell).ShouldBe(priorities, cell);
    }

    [Theory]
    [InlineData("A21", "serial 0 — FS-01 §4.4's day zero of January 1900")]
    [InlineData("A22", "serial 60 — FS-01 §4.4's fictitious 1900 leap day")]
    [InlineData("A23", "serial −5 — FS-01 §4.4's InvalidDate")]
    [InlineData("A24", "the text '2024-01-17', which is not numeric")]
    [InlineData("A25", "a boolean")]
    [InlineData("A26", "an error")]
    [InlineData("A27", "an absent cell, which FS-01 §4.1 makes Blank")]
    public void The_rows_no_window_can_hold_match_nothing(string cell, string what)
    {
        // Two different reasons, both ending in silence. A24–A27 are §5.7's "when it is numeric":
        // a cell a human reads as a date is still not a serial. A21–A23 are FS-04 OPEN 21's three
        // shapes, which CfTimePeriodTests pins one by one against a reference date that could have
        // reached them; here they are simply on none of the ten windows R = 2024-01-17 opens.
        Run().MatchedPriorities(cell).ShouldBeEmpty(what);
    }

    [Fact]
    public void The_identical_derived_formula_on_all_ten_rules_is_ignored()
    {
        // FS-04 §5: "For types other than cellIs and expression, any formula children … are
        // IGNORED; semantics come from attributes only." The fixture states the same formula text
        // on every one of the ten rules, so a matcher that read it would give all ten the same
        // answer — and the table above is ten different answers.
        CfRunResult run = Run();

        run.Rules.Select(static rule => rule.Operands.Single().Str ?? string.Empty)
            .Distinct(StringComparer.Ordinal)
            .ToList()
            .ShouldHaveSingleItem()
            .ShouldBe("FLOOR(A1,1)=TODAY()");

        run.MatchedPriorities("A10").ShouldBe([1, 4, 5, 8]);
        run.MatchedPriorities("A1").ShouldBe([9]);
    }

    [Fact]
    public void The_matched_rules_claim_their_dxfs_facets_in_priority_order()
    {
        // §6 step 2 over a cell four rules match: the claims are recorded in priority order, so a
        // timePeriod rule is an ordinary claimant once it has matched. The facets themselves belong
        // to CF/dxf-merge; what is this fixture's is *which priorities* got to claim.
        Run().ClaimedBy("A10")
            .Select(static claim => claim.Priority)
            .Distinct()
            .ShouldBe([1, 4, 5, 8]);
    }

    [Fact]
    public void W2503_fires_once_for_every_rule_with_FS_04s_own_wording_and_the_resolved_date()
    {
        // §5.7's cadence is "every timePeriod rule" — ten rules, ten entries, whatever they match.
        // The {date} hole is the resolved R, which is the only thing in the message that tells a
        // reader the output is date-dependent and what date it depended on.
        CfRunResult run = Run();

        // Nothing else is reported for this workbook: an ordinary package, ordinary serials, and
        // ten rules the module evaluates. So the whole warning list is the ten.
        run.Warnings.Count.ShouldBe(10);
        run.Count(CfWarnings.TimePeriodReferenceDate).ShouldBe(10);

        foreach (ReportWarning warning in run.Warnings)
        {
            warning.Severity.ShouldBe(WarningSeverity.Info);
            warning.Message.ShouldBe(
                "timePeriod rule evaluated against reference date 2024-01-17; result is date-dependent");
            warning.Location.ShouldBe(ReportLocation.ForCell(CfFixtureNames.TimePeriodSheet, Range));
        }
    }

    [Fact]
    public void Every_rule_is_recorded_approximated_against_its_registered_feature()
    {
        // §5.7's heading: "always status=approximated". The rule *is* applied — this is not an
        // unsupported row — and the deviation is that the answer depends on a date the file does
        // not carry, which is what the detail has to say (FS-00 §7: no silent approximation).
        CfRunResult run = Run();
        FeatureEntry entry = run.Feature(Features.F_CF_TimePeriod, FeatureStatus.Approximated);

        entry.Count.ShouldBe(10);
        entry.Detail.ShouldNotBeNull().ShouldContain("2024-01-17");
        entry.Detail.ShouldBe(CfRuleCollection.TimePeriodDetail(
            new CfEvaluationContext(CfFixtureNames.TimePeriodReference, DateSystem.Date1900)));

        // One location per occurrence, and every rule of this fixture shares its block's sqref — so
        // ten identical entries rather than one, which is what makes the count and the locations two
        // separate statements about the same ten rules.
        entry.Locations.Count.ShouldBe(10);
        entry.Locations.Distinct().ShouldBe([ReportLocation.ForCell(CfFixtureNames.TimePeriodSheet, Range)]);

        // And no other status for the id: an "approximated" that also reported "rendered" would let
        // a consumer filtering on the second miss the deviation entirely.
        run.HasFeature(Features.F_CF_TimePeriod, FeatureStatus.Rendered).ShouldBeFalse();
        run.HasFeature(Features.F_CF_TimePeriod, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    [Fact]
    public void A_reference_date_no_row_matches_reports_exactly_the_same_ten_times()
    {
        // "Always, on every timePeriod rule, even when nothing matches." Under the deterministic
        // default the fixture's serials are four and a half years past R, so not one of the ten
        // rules highlights anything — and all ten are still reported, because the report's counts
        // are of rules and not of highlights. A reporter that fired from the matching path would
        // fall silent here and the file's date-dependence would go unsaid.
        CfRunResult quiet = CfRun.Of(CfFixtureNames.TimePeriod);

        quiet.Count(CfWarnings.TimePeriodReferenceDate).ShouldBe(10);
        quiet.Feature(Features.F_CF_TimePeriod, FeatureStatus.Approximated).Count.ShouldBe(10);
        quiet.Warnings.ShouldAllBe(static warning => warning.Message.Contains("2000-01-01", StringComparison.Ordinal));

        for (int row = 1; row <= 27; row++)
        {
            string cell = "A" + row.ToString(CultureInfo.InvariantCulture);
            quiet.MatchedPriorities(cell).ShouldBeEmpty(cell);
        }
    }

    [Fact]
    public void Moving_the_reference_date_moves_every_window_with_it()
    {
        // The other half of the same claim: R is the only thing that changed between these two
        // runs, and it changes which rows match. Together with the test above this separates
        // "reads R" from "ignores R" in both directions.
        CfRunResult week = CfRun.Of(CfFixtureNames.TimePeriod, referenceDate: new DateOnly(2024, 1, 10));

        // R is now the Wednesday a week earlier, so A5 is today and A10 is next week's Wednesday.
        week.MatchedPriorities("A5").ShouldBe([1, 4, 5, 8]);
        week.MatchedPriorities("A10").ShouldBe([7, 8]);
        week.Warnings.ShouldAllBe(static warning => warning.Message.Contains("2024-01-10", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_runs_at_the_same_pinned_date_produce_an_identical_report()
    {
        // FS-00 §3 R4, and this fixture is the front's flap risk: the one input §5.7 takes that is
        // not in the file is a date, so a reference date resolved twice — or resolved once and read
        // from a clock later — would show up here as two different reports for one workbook.
        CompatibilityReportSerializer.ToJson(Run().Report)
            .ShouldBe(CompatibilityReportSerializer.ToJson(Run().Report));
    }

    [Fact]
    public void A_matched_timePeriod_rule_truncates_the_cell_when_it_carries_stopIfTrue()
    {
        // §3 step 4: "When a rule matches and has stopIfTrue=1, evaluation for C stops after that
        // rule (no later rule may match or claim facets)." §5.7's heading is "always
        // status=approximated", not unsupported — the rule *is* applied — so a timePeriod rule is an
        // ordinary claimant of step 4, unlike §5's `expression`, which is detected, never matches,
        // and therefore can never truncate anything (CfTwinMergeEffectTests pins that side).
        // Nothing else pins this side: the fixture's own ten rules all carry stopIfTrue=0, so the
        // whole of §5.7's evidence so far comes from cells that ran the entire list.
        CfRunResult run = Run();

        // A10 is R itself, which four of the ten windows hold — [1, 4, 5, 8] above. Stopping at the
        // first of them has to leave exactly one, and drop the three facet claims with it.
        CfResolvedFacets resolved =
            Over(run, Stop(Window(run, TimePeriod.Today), 1), Free(Window(run, TimePeriod.Last7Days), 2))
                .Evaluate(A1.Parse("A10"));

        resolved.Matched.Select(static rule => rule.Priority).ShouldBe([1]);
        resolved.Claims.Select(static claim => claim.Priority).Distinct().ShouldBe([1]);
    }

    [Fact]
    public void A_timePeriod_rule_whose_window_missed_the_cell_truncates_nothing()
    {
        // The control, and it is the half that carries the claim: without it the test above would
        // also pass an evaluator that truncated on the first *candidate* rather than on the first
        // *match*. Same two rules, same cell, same stopIfTrue — only the window on the stopping rule
        // changes, and `yesterday` does not hold R.
        CfRunResult run = Run();

        Over(run, Stop(Window(run, TimePeriod.Yesterday), 1), Free(Window(run, TimePeriod.Today), 2))
            .Evaluate(A1.Parse("A10"))
            .Matched.Select(static rule => rule.Priority)
            .ShouldBe([2]);
    }

    private static CfRunResult Run() =>
        CfRun.Of(CfFixtureNames.TimePeriod, referenceDate: CfFixtureNames.TimePeriodReference);

    /// <summary>The fixture's own rule for one of §5.7's ten windows.</summary>
    /// <remarks>
    /// Taken from the parsed fixture rather than constructed, so the shape under test is one FS-01
    /// actually produced from the committed bytes — including the derived formula all ten carry.
    /// </remarks>
    private static CfRule Window(CfRunResult run, TimePeriod window) =>
        run.Rules.Single(rule => rule.TimePeriod == window);

    /// <summary>The rule at one priority, with §3 step 4 out of play.</summary>
    private static CfRule Free(CfRule rule, int priority) =>
        rule with { Priority = priority, StopIfTrue = false };

    /// <summary>The rule at one priority, carrying §3 step 4's flag.</summary>
    private static CfRule Stop(CfRule rule, int priority) =>
        rule with { Priority = priority, StopIfTrue = true };

    /// <summary>An evaluator over the fixture's sheet carrying only the rules given, at the pinned R.</summary>
    private static CfEvaluator Over(CfRunResult run, params CfRule[] rules) => CfEvaluator.Create(
        run.Sheet with { ConditionalFormatting = [new CfBlock(rules[0].Ranges, rules, Pivot: false)] },
        run.Styles,
        new ReportBuilder(CfWarnings.Messages),
        new CfEvaluationContext(CfFixtureNames.TimePeriodReference, DateSystem.Date1900),
        CfRun.Limits);
}
