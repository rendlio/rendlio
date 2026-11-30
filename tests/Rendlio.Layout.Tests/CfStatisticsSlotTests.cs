using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §7's per-rule statistics slot — <c>for r in rules: r.Stats = Lazy(ComputeStats(r))</c> — as
/// <see cref="CfEvaluator"/> holds it: at most once per rule, and only when something asks.
/// </summary>
/// <remarks>
/// §4 says the statistics are "computed once", and §7 says how: a lazy slot per rule. Both halves
/// are load-bearing and neither is visible in an answer — a walk repeated per cell and a walk done
/// eagerly for every rule of a sheet both give the same numbers — so the slot itself is what these
/// assert, through the module's own internal view of its compiled rules.
/// </remarks>
public sealed class CfStatisticsSlotTests
{
    /// <summary>B1:B3 of the fixture sheet, which holds the numbers 0, 5 and 10.</summary>
    private static readonly CellRange Column = new(new CellRef(1, 2), new CellRef(3, 2));

    [Fact]
    public void Collecting_a_sheets_rules_walks_no_cell_for_statistics()
    {
        // Everything §3 decides about a rule — the sort, the @dxfId resolution, §5's detect-only
        // reporting and §4's own cfvo refusal — is decided without a statistic, which is what lets
        // a workbook of rules that need none be collected without touching a cell twice.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        run.Evaluator.Compiled.ShouldNotBeEmpty();
        run.Evaluator.Compiled.ShouldAllBe(static compiled => !compiled.Statistics.IsValueCreated);
    }

    [Fact]
    public void Evaluating_every_cell_forces_only_the_slots_a_landed_section_reads()
    {
        // §4's "only when a matcher needs it", now that three sections do. No MATCHER reads a
        // statistic — §5.3's four are per-cell predicates and §5.8–§5.10's is "the value is a number"
        // — but §5.9's first sentence is "resolve barMin, barMax per §4", §5.8 resolves its
        // thresholds against the same statistics, and §5.10's threshold walk resolves its cfvos
        // through §4 for a rule that has already matched a numeric cell. So a sweep forces exactly
        // the slots of the rules that actually painted with one — a bar, a fill or an icon — and
        // nothing else: a slot forced for any other rule would be a walk of the sheet nobody asked
        // for.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        HashSet<CfRule> painted = new(ReferenceEqualityComparer.Instance);

        for (int row = 1; row <= 6; row++)
        {
            for (int column = 1; column <= 7; column++)
            {
                CfResolvedFacets facets = run.Evaluator.Evaluate(new CellRef(row, column));

                if (facets.DataBar is CfDataBarPlan bar)
                {
                    painted.Add(bar.Rule);
                }

                if (facets.Icon is CfIconPlan icon)
                {
                    painted.Add(icon.Rule);
                }

                // §5.8's half: a claim carrying an interpolated colour is a colour scale that
                // resolved its thresholds, which is the same walk under a different section.
                foreach (CfFacetClaim claim in facets.Claims)
                {
                    if (claim.ScaleFill is not null)
                    {
                        painted.Add(claim.Rule);
                    }
                }
            }
        }

        // Derived from the sweep rather than spelled out, so this stays true of whatever this
        // fixture's blocks come to say — and still fails if a slot is forced for a rule that painted
        // nothing.
        painted.ShouldNotBeEmpty();
        run.Evaluator.Compiled
            .ShouldAllBe(compiled => compiled.Statistics.IsValueCreated == painted.Contains(compiled.Rule));
    }

    [Fact]
    public void A_data_bar_rule_that_never_took_a_slot_keeps_its_own_slot_cold()
    {
        // The other half, and the reason §3 step 5's short-circuit is worth having here: this sheet
        // states two dataBars over one block, and the second is ignored for every cell the first
        // claimed. It is still reported (once per rule), but nothing ever asks it for a bar — so it
        // must not pay §4's walk either.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        for (int row = 1; row <= 6; row++)
        {
            for (int column = 1; column <= 7; column++)
            {
                run.Evaluator.Evaluate(new CellRef(row, column));
            }
        }

        run.Evaluator.Compiled
            .Where(static compiled => compiled.Rule.Type == CfRuleType.DataBar)
            .Count(static compiled => compiled.Statistics.IsValueCreated)
            .ShouldBe(1);
    }

    [Fact]
    public void Evaluating_every_cell_forces_the_winning_colour_scales_slot_and_no_other()
    {
        // §4's "only when a matcher needs it". §5.8 resolves its thresholds against the
        // statistics, so a colour scale that fills a cell forces its own slot and has to. Scoped to
        // the colour scales because that is this test's subject: §5.9 landed and forces a slot of
        // its own, and the property that NO rule outside the sections that paint forces one is
        // asserted whole by Evaluating_every_cell_forces_only_the_slots_a_landed_section_reads.
        //
        // ONE slot, not two: the fixture states two colour scales over the same cells and §3 step
        // 5 gives the fill to the first, so the second never builds a ramp. A second forced slot
        // here would be a walk of the sheet for a colour that would have been discarded.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        for (int row = 1; row <= 6; row++)
        {
            for (int column = 1; column <= 7; column++)
            {
                run.Evaluator.Evaluate(new CellRef(row, column));
            }
        }

        run.Evaluator.Compiled
            .Where(static compiled => compiled.Rule.Type == CfRuleType.ColorScale)
            .Where(static compiled => compiled.Statistics.IsValueCreated)
            .Select(static compiled => (compiled.Rule.Priority, compiled.Rule.Type))
            .ShouldBe([(11, CfRuleType.ColorScale)]);
    }

    [Fact]
    public void A_second_sweep_forces_nothing_further()
    {
        // "Computed once" over a whole sheet rather than over one rule: §5.10 resolves its
        // thresholds per cell and the slot is what keeps that from being a walk of the sheet per
        // cell. Two sweeps of the same evaluator therefore leave the same slots forced, and the
        // count is the number of sections that paint from a statistic on this fixture — §5.8's
        // colour scale, §5.9's bar and §5.10's icon rule, one slot apiece.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        for (int pass = 0; pass < 2; pass++)
        {
            for (int row = 1; row <= 6; row++)
            {
                for (int column = 1; column <= 7; column++)
                {
                    run.Evaluator.Evaluate(new CellRef(row, column));
                }
            }
        }

        run.Evaluator.Compiled.Count(static compiled => compiled.Statistics.IsValueCreated).ShouldBe(3);
    }

    [Fact]
    public void An_icon_rule_that_matches_no_numeric_cell_leaves_its_slot_cold()
    {
        // The other side of the sentence above: §5.10 applies only to a numeric cell, so a sweep
        // that never hands one to an iconSet rule resolves no threshold and walks nothing. Column A
        // of the fixture is blanks and text, and its rules are the ones the priority sort puts
        // first — none of them an iconSet — so this asks the whole sheet's rules about cells the
        // icon rules do not cover.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        for (int row = 1; row <= 6; row++)
        {
            run.Evaluator.Evaluate(new CellRef(row, 1));
        }

        run.Evaluator.Compiled.ShouldAllBe(static compiled => !compiled.Statistics.IsValueCreated);
    }

    [Fact]
    public void Collecting_a_sheet_of_icon_rules_walks_no_cell_either()
    {
        // §5.10's two whole-rule decisions — the set lookup and the cfvo count — are facts about
        // the rule, so `CfRuleCollection.ReportIconSetRule` answers both without a statistic and
        // the `rendered` entry it hands each applied rule costs no walk. Asserted over
        // CF/icon-sets-all rather than CF/priority-stop because that fixture is twenty-nine iconSet
        // rules and nothing else: an implementation that resolved a rule's thresholds to report it
        // would force every slot on this sheet and none on the other.
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsAll);

        run.Evaluator.Compiled.Count.ShouldBe(29);
        run.Evaluator.Compiled.ShouldAllBe(static compiled => !compiled.Statistics.IsValueCreated);
    }

    [Fact]
    public void A_rule_section_5_10_withheld_keeps_its_slot_cold_through_a_whole_sweep()
    {
        // §4's "computed once … only when a matcher needs it", for the two rules §5.10 will never
        // apply: CF/icon-sets-all's W2508 row and Open 32's count mismatch. Both are skipped before
        // the match (CfEvaluator's `compiled.Refused` guard), so no cell of theirs ever reaches
        // §5.10's threshold walk and neither pays §4's walk of its domain.
        //
        // Stated as the equivalence rather than as two counts, so it still holds whatever this
        // fixture's rules come to be — and still fails if a withheld rule warms a slot or an
        // applied one stops needing its own.
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsAll);

        for (int row = 1; row <= 29; row++)
        {
            for (int column = 1; column <= 5; column++)
            {
                run.Evaluator.Evaluate(new CellRef(row, column));
            }
        }

        run.Evaluator.Compiled.Count(static compiled => compiled.Refused).ShouldBe(2);
        run.Evaluator.Compiled.ShouldAllBe(static compiled =>
            compiled.Statistics.IsValueCreated != compiled.Refused);
    }

    [Fact]
    public void Asking_forces_one_slot_and_leaves_the_others_cold()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule bar = run.Rules.First(static rule => rule.Type == CfRuleType.DataBar);

        run.Evaluator.StatisticsFor(bar);

        run.Evaluator.Compiled
            .Count(static compiled => compiled.Statistics.IsValueCreated)
            .ShouldBe(1);
    }

    [Fact]
    public void A_rules_statistics_are_the_same_object_however_often_they_are_asked_for()
    {
        // "Computed once", read as: the second caller gets the first walk's answer rather than an
        // equal one. §5.5, §5.6 and §5.8–§5.10 can all want a statistic for the same rule, and on a
        // four-million-cell domain the difference between one walk and four is the conversion.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule bar = run.Rules.First(static rule => rule.Type == CfRuleType.DataBar);

        run.Evaluator.StatisticsFor(bar).ShouldBeSameAs(run.Evaluator.StatisticsFor(bar));
    }

    [Fact]
    public void A_slot_holds_the_statistics_of_its_own_rules_range_union()
    {
        // The slot is per rule and the ranges are the rule's, so the numbers have to be its own.
        // The fixture's data bars cover B1:B4 — three numbers, 0, 5 and 10, and a fourth cell that
        // holds none — which distinguishes the rule's domain from the sheet's on both members.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule bar = run.Rules.First(static rule => rule.Type == CfRuleType.DataBar);

        CfRangeStatistics statistics = run.Evaluator.StatisticsFor(bar);

        statistics.DomainCells.ShouldBe(4);
        statistics.Count.ShouldBe(3);
        statistics.Min.ShouldBe(0);
        statistics.Max.ShouldBe(10);
        statistics.Mean.ShouldBe(5);

        // Σ(v−5)² = 25 + 0 + 25 = 50 over n−1 = 2, so §4's sample stddev is exactly 5.
        statistics.StandardDeviation.ShouldBe(5);
    }

    [Fact]
    public void A_refused_rule_is_not_a_reason_to_walk_the_sheet()
    {
        // §4's refusal needs no statistic — it is decided from the cfvo alone — and the rule it
        // refuses is not applied, so forcing its slot would be a walk done for a rule that will
        // never format a cell.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule scale = run.Rules.First(static rule => rule.Type == CfRuleType.ColorScale);
        ColorScaleSpec spec = scale.ColorScale.ShouldNotBeNull();

        CfEvaluator evaluator = Over(
            run,
            scale with
            {
                ColorScale = spec with
                {
                    Cfvos = [new Cfvo(CfvoType.Num, null, true, null), spec.Cfvos[1]],
                },
            });

        evaluator.Compiled.ShouldHaveSingleItem().Refused.ShouldBeTrue();
        evaluator.Evaluate(A1.Parse("B2"));
        evaluator.Compiled.ShouldAllBe(static compiled => !compiled.Statistics.IsValueCreated);
    }

    [Fact]
    public void Two_rules_that_compare_equal_keep_slots_of_their_own()
    {
        // CfRule is a record, so two rules of a sheet that state the same everything — and share
        // the range list §2 gives them — compare equal while being different rules. The lookup
        // matches on reference for that reason: an equality lookup would hand both callers the
        // first rule's slot, which is right for the numbers and wrong the moment §8's caps child
        // meters a domain per rule.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule first = run.Rules.First(static rule => rule.Type == CfRuleType.DataBar) with
        {
            Priority = 1,
            Ranges = [Column],
        };

        CfRule second = first with { };

        second.ShouldBe(first);
        ReferenceEquals(first, second).ShouldBeFalse();

        CfEvaluator evaluator = Over(run, first, second);
        evaluator.StatisticsFor(second);

        evaluator.Compiled[0].Statistics.IsValueCreated.ShouldBeFalse();
        evaluator.Compiled[1].Statistics.IsValueCreated.ShouldBeTrue();
    }

    [Fact]
    public void Statistics_are_refused_for_a_rule_the_sheet_does_not_declare()
    {
        // The statistics are computed over the sheet the rule was collected from, so a rule from
        // somewhere else has no domain here — and answering with a walk over this sheet's cells
        // would be a number about the wrong workbook.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule foreign = run.Rules[0] with { Priority = 9999 };

        Should.Throw<ArgumentNullException>(() => run.Evaluator.StatisticsFor(null!));
        Should.Throw<ArgumentException>(() => run.Evaluator.StatisticsFor(foreign));
    }

    private static CfEvaluator Over(CfRunResult run, params CfRule[] rules) => CfEvaluator.Create(
        run.Sheet with { ConditionalFormatting = [new CfBlock([Column], rules, Pivot: false)] },
        run.Styles,
        new ReportBuilder(CfWarnings.Messages),
        CfRun.Context,
        CfRun.Limits);
}
