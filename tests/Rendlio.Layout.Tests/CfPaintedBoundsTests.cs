using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfPaintedBounds"/> — FS-03 §4.2(d) as a traversal: which cells it is taken over
/// (OPEN-23), and why a whole-column <c>@sqref</c> cannot make it unbounded.
/// </summary>
/// <remarks>
/// Hand-built sheets, deliberately. The A/B over a committed workbook is
/// <see cref="UsedRangeCfFixtureTests"/>; what these assert is the <em>shape of the walk</em> — a
/// rule aimed past the sheet's cells, a rule aimed at 1 048 576 of them, and the meter that ends the
/// second — and each of those wants a sheet whose extent is stated in one line rather than read out
/// of a package.
/// </remarks>
public sealed class CfPaintedBoundsTests
{
    /// <summary>
    /// The style table the fixture declares: <c>dxfs</c> 0 claims a fill, 1 claims a font and
    /// nothing §4.2(d) names.
    /// </summary>
    private static StyleTable Styles => LayoutFixtures.Styles(LayoutFixtures.UsedRangeCf);

    [Fact]
    public void A_rule_aimed_past_the_sheets_cells_paints_nothing()
    {
        // FS-03 OPEN-23's clip, on its own. The rule's `@sqref` is well outside the extent the
        // sheet's cells span, so under the reading implemented it covers no cell of it — and the
        // trimmed rectangle is the data block, not a rectangle stretched out to D12.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "D10:D12")],
            TestSheets.Text("A1", "Alpha"),
            Number("B2", 7));

        Bounds(sheet).ShouldBeNull();
    }

    [Fact]
    public void A_rule_reaching_inside_the_extent_paints_the_cell_with_no_c_element()
    {
        // The same rule moved inside the extent, over a column whose third cell is not in the file
        // at all. That is the case §4.2's clauses (a) and (b) cannot reach and (d) exists for — and
        // the two cells above it, which do hold values, are the negative that keeps the rectangle
        // to one cell rather than to the whole range.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A3")],
            TestSheets.Text("A1", "Alpha"),
            Number("A2", 7),
            Number("B3", 1));

        Bounds(sheet).ShouldBe(TestSheets.Range("A3", "A3"));
    }

    [Fact]
    public void A_font_only_dxf_claims_no_facet_4_2_d_names()
    {
        // (d)'s four are "a fill, border, icon, or data bar". A rule that matches every blank cell
        // of the block and claims bold is a rule that changes nothing about an empty cell, which is
        // the same distinction §4.2(b) makes for a cell's own style.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFontOnlyDxf, "A1:B2")],
            TestSheets.Text("A1", "Alpha"),
            Number("B2", 7));

        Bounds(sheet).ShouldBeNull();
    }

    [Fact]
    public void A_whole_column_sqref_costs_the_extent_and_not_the_column()
    {
        // The hazard the seam was left open for, measured. The rule covers 1 048 576 cells; the
        // sheet's extent covers three of them in that column, and the walk pays for three.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A1048576")],
            TestSheets.Text("A1", "Alpha"),
            Number("B3", 7));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        // A2 and A3 hold no `c` element; A1 holds text, so containsBlanks declines it.
        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A2", "A3"));

        // The three rows of the extent that lie in column A. Not 1 048 576, and not a number that
        // grows with the `@sqref`. Read off the walk itself rather than off the budget: no cap fires
        // here so the two agree, but they do not always, and the work is what the claim is about.
        facets.CellsWalked.ShouldBe(3);
        evaluator.Caps.Evaluations.ShouldBe(3);
        evaluator.Caps.Tripped.ShouldBeFalse();

        // The same claim one level up, because the row loop has its own way to degenerate: the
        // clipped rectangle is three rows tall, not 1 048 576.
        facets.RowsVisited.ShouldBe(3);
    }

    [Fact]
    public void The_evaluation_budget_ends_a_walk_the_extent_cannot_bound()
    {
        // The other half of the bound, on the one sheet where the clip does not help: a cell in row
        // 1 048 576 makes the extent the whole column, so the rule's own ranges and the extent agree
        // and the candidate set really is a million cells. FS-04 §8's third cap is what stops it,
        // and the assertion is the measured spend against a cap this test lowers so the run is
        // quick — the published 10 000 000 works the same way and takes a thousand times as long.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A1048576")],
            Blank("A1"),
            Blank("A1048576"));

        ResourceLimits limits = ResourceLimits.Defaults with { MaxCfEvaluations = 500 };
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluator(sheet, report, limits);
        var facets = new CfPaintedBounds(evaluator);

        CellRange? painted = facets.PaintedBounds(sheet);

        // Every cell the walk reached did paint — they are all blank and the rule covers them all —
        // so the answer is a prefix of the column rather than the whole of it. That it is a prefix
        // is the point: the pass stopped, and said so.
        painted.ShouldNotBeNull();
        painted.Value.From.ShouldBe(TestSheets.Ref("A1"));
        painted.Value.To.Row1.ShouldBeLessThan(CellRef.MaxRow);

        // The bound, stated as the inequality it is: the budget plus the one evaluation that
        // discovers it is spent. Asserted on the walk as well as on the meter, because this cap is
        // the one for which the two do agree — it charges before it refuses — and the domain cap
        // above is the one for which they do not.
        facets.CellsWalked.ShouldBeLessThanOrEqualTo(limits.MaxCfEvaluations + 1);
        evaluator.Caps.Evaluations.ShouldBeLessThanOrEqualTo(limits.MaxCfEvaluations + 1);
        evaluator.Caps.Exhausted.ShouldBeTrue();

        // And the breach is reported rather than absorbed — FS-04 §8's W2512, once for the sheet.
        CfRun.Seal(report).Warnings
            .Count(warning => string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void A_second_rule_over_a_block_already_painted_costs_no_second_walk()
    {
        // The running-bounds prune, measured. Nine cells and two rules that both cover all of them,
        // so an unpruned walk is 9 cells × 2 rules × 2 walks = 36 rule-by-cell evaluations. What it
        // costs is 10: the first rule's walk stops evaluating a row once the rectangle covers it —
        // A1, B1, C1, A2, A3 and no others — and the second rule's whole range then lies inside the
        // rectangle the first produced, so every row of it is skipped as a unit.
        Sheet sheet = Painted(
            [
                Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:C3"),
                Rule(priority: 2, LayoutFixtures.CfFillDxf, "A1:C3"),
            ],
            Blank("A1"),
            Blank("C3"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "C3"));
        evaluator.Caps.Evaluations.ShouldBe(10);

        // The five cells the comment above names, and the four row-loop steps taken to reach them:
        // the first rule's three, and then ONE for the second rule, whose whole range lies inside
        // the rectangle the first produced and is therefore left as a band rather than a row at a
        // time. Both halves of that number are pinned here.
        //
        // Three, because this is the only arrangement in the file where the prune runs while the
        // walk continues, so it is the only one that can see WHERE `RowsVisited` is counted: above
        // the prune, so a skipped band still counts as one step. That position is what lets the
        // counter see the per-row `Spent` check at all — move the increment below the prune and
        // this reads 3 while every other assertion in this file, and the whole rest of the
        // solution, holds still, which would return the tree to a per-row check pinned by nothing.
        //
        // And one rather than three, because the band is left in a single step. Restore the
        // row-at-a-time `continue` and this reads 6 — which is the amplification the multi-area
        // tests below measure at the scale that makes it a hazard.
        facets.CellsWalked.ShouldBe(5);
        facets.RowsVisited.ShouldBe(4);

        // The column loop's counterpart, in the one row where it runs: rule 1's rows 2 and 3 each
        // walk column A and then meet a covered run over B and C, which costs one step apiece
        // rather than two. Nine steps a column at a time, seven as runs.
        facets.ColumnsVisited.ShouldBe(7);
    }

    [Fact]
    public void A_rule_that_can_claim_nothing_4_2_d_names_is_never_walked()
    {
        // A whole-column `expression` rule over an extent that really is a whole column, on a run
        // that composes no evaluator — FS-11 §2.7 (g) case 1, which is every conversion on this
        // build. §5.11's preflight refuses the rule at collection and marks it refused, so CanPaint
        // declines it on the `Refused` check and the walk spends none of the 1 048 576 evaluations
        // it would take to discover the same thing a cell at a time.
        //
        // **It is no longer declined on its TYPE**, and that is the change the accepting run below
        // states: while §5.11 had no engine seam, `CfMatcher` answered false for every
        // `expression` rule at every cell and the arm could be taken on the type alone. It now
        // evaluates one, so a rule whose dxf paints can move this rectangle.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A1048576", CfRuleType.Expression)],
            Blank("A1"),
            Blank("A1048576"));

        CfEvaluator evaluator = Evaluator(sheet);

        new CfPaintedBounds(evaluator).PaintedBounds(sheet).ShouldBeNull();
        evaluator.Caps.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void An_evaluated_expression_rule_moves_the_rectangle_and_is_no_longer_pruned_on_its_type()
    {
        // FS-03 §4.2(d) "counts a cell as significant when an evaluated CF rule formats it", and an
        // `expression` rule claims facets from its own `@dxfId` like every other non-visual kind. So
        // once §5.11's seam is filled and the rule is NOT refused, declining it on its type would
        // trim the print range by a cell (d) counts — silently, which FS-00 §7 makes the defect.
        //
        // The fill is at C3 and nowhere else, so the rectangle is that one cell: a front still
        // pruning the type answers null here, and one that walked but ignored the condition would
        // answer the whole A1:C3.
        const string Condition = "$A1>0";

        var painted = new CellRef(3, 3);
        CellRange range = TestSheets.Range("A1", "C3");
        CfRule rule = Bare(priority: 1, CfRuleType.Expression, LayoutFixtures.CfFillDxf, range) with
        {
            Operands = [new CfOperand(CfOperandKind.Expression, null, Condition, null, null, false, false)],
        };

        Sheet sheet = Painted(
            [new CfBlock([range], [rule], Pivot: false)],
            Blank("A1"),
            Blank("C3"));

        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Boolean(false))
            .Answering(Condition, painted, new CellValue.Boolean(true));

        var evaluator = CfEvaluator.Create(
            sheet,
            Styles,
            new ReportBuilder(CfWarnings.Messages),
            CfRun.Context,
            ResourceLimits.Defaults,
            twinMerge: null,
            fake);

        new CfPaintedBounds(evaluator).PaintedBounds(sheet).ShouldBe(new CellRange(painted, painted));

        // And it cost the sheet's budget, which is FS-11 §2.7 (f)'s second caller paying the price
        // that section states: (d)'s sweep asks one cell at a time, so the count is the cells it
        // walked rather than the rule's whole range.
        evaluator.Caps.Evaluations.ShouldBeGreaterThan(0);
        fake.Evaluations.ShouldAllBe(static request => request.Cells.Count == 1);
    }

    [Fact]
    public void A_font_only_rule_over_a_whole_column_is_never_walked_either()
    {
        // The same prune reading the dxf rather than the type — the shape the committed fixture's
        // negative arm has, at the size that makes skipping it worth stating.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFontOnlyDxf, "A1:A1048576")],
            Blank("A1"),
            Blank("A1048576"));

        CfEvaluator evaluator = Evaluator(sheet);

        new CfPaintedBounds(evaluator).PaintedBounds(sheet).ShouldBeNull();
        evaluator.Caps.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void A_sheet_with_no_cell_at_all_has_no_extent_to_paint_inside()
    {
        Sheet sheet = Painted([Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:C3")]);

        Bounds(sheet).ShouldBeNull();
    }

    [Fact]
    public void The_answer_is_computed_once_however_often_it_is_asked()
    {
        // Not an optimisation: the walk spends FS-04 §8's per-sheet budget, so a second walk would
        // charge §7's paint pass twice for one question — and, once a cap had fired, could answer
        // differently the second time.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:B2")],
            TestSheets.Text("A1", "Alpha"),
            Number("B2", 7));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        CellRange? first = facets.PaintedBounds(sheet);
        long spent = evaluator.Caps.Evaluations;

        facets.PaintedBounds(sheet).ShouldBe(first);
        evaluator.Caps.Evaluations.ShouldBe(spent);
    }

    [Fact]
    public void The_facets_refuse_a_null_evaluator_a_null_sheet_and_a_sheet_that_is_not_theirs()
    {
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:B2")],
            TestSheets.Text("A1", "Alpha"));

        Should.Throw<ArgumentNullException>(() => new CfPaintedBounds(null!));

        var facets = new CfPaintedBounds(Evaluator(sheet));
        Should.Throw<ArgumentNullException>(() => facets.PaintedBounds(null!));

        // A different instance of the same shape: the guard is on identity, because the rules,
        // statistics and caps behind the answer all belong to the sheet the evaluator was built
        // over and none of them would notice the substitution.
        Should.Throw<ArgumentException>(() => facets.PaintedBounds(sheet with { }));
    }

    [Fact]
    public void The_rectangle_is_unioned_into_4_2s_answer_rather_than_replacing_it()
    {
        // §4.2 end to end with the real seam: the data block is (a)'s and the painted cell is (d)'s,
        // and the rectangle is the union — which is what makes (d) able to extend the range and
        // unable to shrink it.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "D4:D4")],
            TestSheets.Text("A1", "Alpha"),
            Number("B2", 7),
            Blank("D4"));

        PrintRegions.For(
                sheet,
                [],
                Styles,
                new CfPaintedBounds(Evaluator(sheet)),
                NoDrawingFacets.Instance,
                LayoutReport.Builder())
            .Areas.ShouldHaveSingleItem()
            .ShouldBe(TestSheets.Range("A1", "D4"));
    }

    [Fact]
    public void The_domain_cap_ends_the_walk_of_the_rule_it_fired_on()
    {
        // Round 1's High finding. The three caps do not end a walk the same way, and the domain cap
        // is the one that matters most here: a rule's rectangle is huge *because* its domain is, so
        // for the shape this pass has to survive the domain cap is the only guard that fires.
        //
        // It fires through CfCaps.MeterDomain, which refuses the rule BEFORE
        // Interlocked.Increment(_evaluations) — so it charges nothing, and a guard that reads
        // "SkipFrom == 0 || Exhausted" sees neither: SkipFrom lands on the tripping rule's own
        // index, which is 1 here and not 0. The walk of that rule's own rectangle then runs to the
        // end for free.
        //
        // Rule 0's range is disjoint from rule 1's ON PURPOSE. It is what lets the outer loop reach
        // at = 1 with SkipFrom still unset, which is the only way the walk gets inside the huge
        // rectangle at all — see the test below for the near-miss that does not reproduce.
        Sheet sheet = Painted(
            [
                Rule(priority: 1, LayoutFixtures.CfFillDxf, "E1:E1"),
                Rule(priority: 2, LayoutFixtures.CfFillDxf, "A1:D100"),
            ],
            Blank("A1"),
            Blank("E100"));

        // 400 cells in rule 1's domain against a cap of 100. Lowered rather than sized up to the
        // published 4 000 000, for the reason the evaluation-budget test lowers its own.
        ResourceLimits limits = ResourceLimits.Defaults with { MaxCfStatsDomainCells = 100 };
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluator(sheet, report, limits);
        var facets = new CfPaintedBounds(evaluator);

        // E1 from rule 0, and nothing from rule 1 — which the cap took out of the run before it
        // matched a cell. The answer is the same either way: this is a bound on the WORK, and the
        // walk that runs on past the cap paints exactly nothing extra while it does so.
        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("E1", "E1"));

        // E1 for rule 0, then A1 for rule 1 — the cell whose evaluation trips the cap. Rule 1's
        // remaining 399 cells are not walked. Before the fix this was 401.
        facets.CellsWalked.ShouldBe(2);

        // And the reason the walk could not see it: the budget never moved. One charge, for E1.
        // A_whole_column_sqref_costs_the_extent_and_not_the_column reads Caps.Evaluations as a
        // proxy for work and is right to, because no cap fires there; here the two come apart, and
        // that is the whole finding.
        evaluator.Caps.Evaluations.ShouldBe(1);
        evaluator.Caps.Tripped.ShouldBeTrue();
        evaluator.Caps.Exhausted.ShouldBeFalse();

        // FS-04 §8's breach is still reported — the walk stopping is not the walk hiding it.
        CfRun.Seal(report).Warnings
            .Count(warning => string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void A_domain_cap_that_fires_while_an_earlier_rule_is_walked_never_reaches_the_big_rectangle()
    {
        // The near-miss, pinned so nobody rebuilds the regression above out of it. Round 1's finding
        // described this arrangement — rule 0 over A1:A1, rule 1 over the big rectangle — and it
        // does NOT reproduce: A1 is inside rule 1's range, so rule 1's domain is metered while rule
        // 0's own one-cell rectangle is being walked, SkipFrom becomes 1, and the outer loop's
        // `at >= SkipFrom` break stops rule 1 before its rectangle is entered.
        //
        // Both guards are load-bearing and they catch different orders. This one is the outer.
        Sheet sheet = Painted(
            [
                Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A1"),
                Rule(priority: 2, LayoutFixtures.CfFillDxf, "A1:D100"),
            ],
            Blank("A1"),
            Blank("D100"));

        ResourceLimits limits = ResourceLimits.Defaults with { MaxCfStatsDomainCells = 100 };
        CfEvaluator evaluator = Evaluator(sheet, limits: limits);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "A1"));
        facets.CellsWalked.ShouldBe(1);
        evaluator.Caps.Tripped.ShouldBeTrue();
    }

    [Fact]
    public void A_budget_spent_by_a_later_rule_ends_the_walk_of_the_rule_above_it()
    {
        // `Spent`'s second arm, which the two tests above cannot reach. Both of them stop on
        // `at >= SkipFrom`: the domain cap refuses a rule *before* it charges an evaluation, so
        // SkipFrom lands on the tripping rule's own index and the outer loop reads it there. The
        // evaluation budget is the one that comes apart, because it is spent inside
        // CfEvaluator.Evaluate, which runs the whole priority order for a single cell -- so it can
        // breach at a rule BELOW the one whose rectangle is being walked. SkipFrom then lands on
        // that lower-priority index, `at >= SkipFrom` is false at the rule still being walked, and
        // `Exhausted` is the only guard left that can end the sheet.
        //
        // Two rules over the same four cells, so every cell costs two evaluations against a budget
        // of three: A1 charges the 1st and 2nd, A2 charges the 3rd and then the 4th, which breaches
        // at index 1 while the outer loop is still at index 0.
        Sheet sheet = Painted(
            [
                Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A4"),
                Rule(priority: 2, LayoutFixtures.CfFillDxf, "A1:A4"),
            ],
            Blank("A1"),
            Blank("A4"));

        ResourceLimits limits = ResourceLimits.Defaults with { MaxCfEvaluations = 3 };
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluator(sheet, report, limits);
        var facets = new CfPaintedBounds(evaluator);

        // A1 and A2 are painted by the higher-priority rule before the breach; A3 and A4 are never
        // evaluated, so the answer is a prefix of the rule's range rather than the whole of it.
        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "A2"));

        // The assertion that pins the arm: two cells walked, not three. With `|| caps.Exhausted`
        // removed the row loop reads `0 >= 1` as false, walks A3, and only then stops -- because
        // A3's own evaluation lowers SkipFrom to 0. Every other assertion in this test is green
        // under that mutation, including the rectangle and the warning count, which is why the
        // walk is what this one reads.
        facets.CellsWalked.ShouldBe(2);

        // And the configuration that leaves the arm as the only live guard: the budget is gone
        // while the index the caps skip from is still below the rule being walked.
        evaluator.Caps.Exhausted.ShouldBeTrue();
        evaluator.Caps.SkipFrom.ShouldBe(1);

        // FS-04 section 8's breach is still reported once for the sheet.
        CfRun.Seal(report).Warnings
            .Count(warning => string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_caps_end_a_walk_whose_remaining_rows_are_already_covered()
    {
        // The *per-row* `Spent` check, which nothing in this file could reach until `RowsVisited`
        // existed. Its own comment names the shape it exists for: a row whose whole span is already
        // inside the rectangle is skipped as a unit and never enters the column loop, so with the
        // check removed the walk runs to the last row of the rectangle while `CellsWalked`,
        // `Caps.Evaluations`, the rectangle and the warning count all stay exactly where they are.
        // Every assertion below except `RowsVisited` is green under that mutation.
        //
        // The arrangement, and every number in it is forced. Rule 1 covers A3:A10 and rule 2 covers
        // A1:A10, so A3..A10 charge two evaluations each while A1 and A2 charge one. Rule 1's walk
        // costs 8 cells x 2 = 16 and leaves the rectangle at A3:A10 -- each of its rows extends the
        // rectangle by exactly one, so none of them is ever covered. A budget of 17 is therefore
        // still unspent when rule 2 is reached. Rule 2's rows 1 and 2 lie above the rectangle, so
        // both are walked: A1 charges the 17th evaluation and A2 the 18th, which breaches. Rows
        // 3..10 of rule 2 are all inside A3:A10, so the row-span prune -- not the column loop -- is
        // what they would meet.
        //
        // A1 and A2 hold text, which containsBlanks declines. That is load-bearing twice over: it
        // keeps the rectangle at A3:A10 whatever the budget does, so the answer assertion is not a
        // second reading of the cap; and had A1 painted, the rectangle would have grown to A1:A10
        // and covered row 2, which would have pruned the very cell whose evaluation breaches.
        Sheet sheet = Painted(
            [
                Rule(priority: 1, LayoutFixtures.CfFillDxf, "A3:A10"),
                Rule(priority: 2, LayoutFixtures.CfFillDxf, "A1:A10"),
            ],
            TestSheets.Text("A1", "Alpha"),
            TestSheets.Text("A2", "Beta"),
            Blank("A10"));

        ResourceLimits limits = ResourceLimits.Defaults with { MaxCfEvaluations = 17 };
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluator(sheet, report, limits);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A3", "A10"));

        // The assertion that pins the check: rule 1's eight rows, then rule 2's rows 1 and 2. Row 3
        // of rule 2 is where it fires. With the per-row `Spent` removed the walk reaches `Covers`
        // instead and leaves rows 3..10 as one band, so this reads 11 — one step, and the only
        // margin this check has left now that a covered band costs one step rather than eight. It
        // is still the only quantity that can see it: `CellsWalked`, `Caps.Evaluations`, the
        // rectangle and the warning count are all green under that mutation.
        facets.RowsVisited.ShouldBe(10);

        // And the two quantities the other bound tests read, neither of which can see it: the
        // column loop is never entered for a covered row, so no further cell is walked or charged.
        facets.CellsWalked.ShouldBe(10);
        evaluator.Caps.Evaluations.ShouldBe(18);

        // The configuration that leaves the per-row check as the only exit from the row loop.
        evaluator.Caps.Exhausted.ShouldBeTrue();

        CfRun.Seal(report).Warnings
            .Count(warning => string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void A_colour_scale_stating_no_ramp_of_its_own_is_never_walked()
    {
        // Round 1's Medium finding. FS-04 §5.8 defines a scale's thresholds for 2 or 3 cfvos with a
        // matching colour count and for nothing else (OPEN-30), and a rule outside that is reported
        // unsupported WITHOUT being marked refused — so it reaches the walk, and Evaluate's
        // ColorScale arm then declines it at every cell because the ramp is null. Over a whole
        // column that is 1 048 576 charged evaluations of the shared per-sheet budget spent on an
        // answer settled before the first of them, which is the shape the expression arm beside it
        // already exists for.
        Sheet sheet = Painted(
            [ColourScale(priority: 1, "A1:A1048576", cfvos: 0)],
            Blank("A1"),
            Blank("A1048576"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBeNull();
        facets.CellsWalked.ShouldBe(0);
        evaluator.Caps.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void A_colour_scale_whose_stop_count_is_outside_5_8s_two_or_three_is_never_walked_either()
    {
        // The same arm reading the count rather than the element's presence — the half a bare
        // `is not null` would miss. One cfvo is inside FS-01's parse and outside §5.8's `m`.
        Sheet sheet = Painted(
            [ColourScale(priority: 1, "A1:A1048576", cfvos: 1)],
            Blank("A1"),
            Blank("A1048576"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBeNull();
        facets.CellsWalked.ShouldBe(0);
    }

    [Fact]
    public void A_colour_scale_5_8_does_define_a_ramp_for_is_still_walked()
    {
        // The other direction, so the arm above is a filter and not a blanket refusal: two cfvos and
        // two colours is §5.8's `m = 2`, the rule can claim the fill facet, and the walk takes it.
        Sheet sheet = Painted(
            [ColourScale(priority: 1, "A1:A2", cfvos: 2)],
            Number("A1", 1),
            Number("A2", 9));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "A2"));
        facets.CellsWalked.ShouldBe(2);
    }

    [Fact]
    public void A_data_bar_rule_stating_no_child_element_is_never_walked()
    {
        // CanPaint's DataBar arm, which the round-1 fix left as the one visual kind nothing asserts.
        // FS-04 §3 step 5 gives dataBar its own arm in Evaluate and that arm reads the rule's own
        // child element, never a dxf — so a `dataBar` rule stating none paints nothing at every cell
        // it covers, and it is not `Refused` on the way in (CfCfvo.Of returns no cfvo for an absent
        // child, so §4 finds nothing malformed to refuse it for). Over a whole column that is
        // 1 048 576 charged evaluations of the shared per-sheet budget for an answer settled before
        // the first of them — the shape the expression and colour-scale arms beside it exist for.
        Sheet sheet = Painted(
            [Visual(priority: 1, CfRuleType.DataBar, "A1:A1048576")],
            Blank("A1"),
            Blank("A1048576"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBeNull();
        facets.CellsWalked.ShouldBe(0);
        evaluator.Caps.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void A_data_bar_rule_that_states_its_child_element_is_walked()
    {
        // The other direction, so the arm above is a filter and not a blanket refusal — the same
        // pairing A_colour_scale_5_8_does_define_a_ramp_for_is_still_walked gives the scale arm.
        // §4.2(d) names the data bar among its four, and CfResolvedFacets carries it as its own
        // member rather than as a facet claim, so this is also the half of AppliesVisibleFormatting
        // that PaintsUnderUsedRangeTrimming does not spell.
        Sheet sheet = Painted(
            [Visual(priority: 1, CfRuleType.DataBar, "A1:A2", bar: ClassicBar())],
            Number("A1", 1),
            Number("A2", 9));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "A2"));
        facets.CellsWalked.ShouldBe(2);
    }

    [Fact]
    public void An_icon_set_rule_stating_no_child_element_is_never_walked()
    {
        // CanPaint's IconSet arm, the third of the three visual kinds and the last one unasserted.
        // §5.10 withholds a rule whose `@iconSet` names no built-in set, or whose cfvo count that
        // set does not take — but a rule stating no `iconSet` child at all reaches neither test
        // (ReportIconSetRule returns early on `rule.IconSet is not IconSetSpec`), so it is not
        // Refused and this arm is what declines it.
        Sheet sheet = Painted(
            [Visual(priority: 1, CfRuleType.IconSet, "A1:A1048576")],
            Blank("A1"),
            Blank("A1048576"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBeNull();
        facets.CellsWalked.ShouldBe(0);
        evaluator.Caps.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void A_rule_5_10_refused_outright_is_never_walked()
    {
        // CanPaint's first line — `compiled.Refused` — which no test reached, because every rule the
        // other arms decline is one FS-04 leaves un-refused on purpose. This one is refused: the
        // `@iconSet` names no set in §5.10's table, so CfIconSelection.Refusal returns W2508's and
        // CfRuleCollection marks the rule.
        //
        // It is the arm's own regression rather than a duplicate of the one above it, because the
        // rule does state an `iconSet` child: without the Refused line the IconSet arm answers true
        // and the walk takes the whole column.
        Sheet sheet = Painted(
            [
                Visual(
                    priority: 1,
                    CfRuleType.IconSet,
                    "A1:A1048576",
                    icons: new IconSetSpec("NoSuchIconSetName", [], ShowValue: true, Reverse: false)),
            ],
            Blank("A1"),
            Blank("A1048576"));

        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluator(sheet, report);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBeNull();
        facets.CellsWalked.ShouldBe(0);
        evaluator.Caps.Evaluations.ShouldBe(0);

        // And the rule really is the refused shape rather than an arm of convenience: §5.10 said so
        // in the report, once, before a cell was looked at.
        CfRun.Seal(report).Warnings
            .Count(warning => string.Equals(warning.Code, CfWarnings.UnknownIconSet, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void A_rule_stating_several_areas_is_walked_over_every_one_of_them()
    {
        // An `@sqref` is a space-separated list of areas (FS-01 §4.6) and Walk loops over
        // `Rule.Ranges`, but every other test here states one area — so a walk that read only the
        // first would answer a rectangle that is right at its top-left corner and short everywhere
        // else, which is the failure mode a bounding box is worst at showing.
        //
        // Two disjoint one-cell areas, so the rectangle they force is a corner-to-corner union that
        // neither area produces alone.
        Sheet sheet = Painted(
            [RuleOverAreas(priority: 1, LayoutFixtures.CfFillDxf, "A1", "C3")],
            Blank("A1"),
            Blank("C3"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "C3"));

        // One cell per area and nothing between them: the union is a rectangle, the walk is not.
        facets.CellsWalked.ShouldBe(2);
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 11)]
    [InlineData(5, 14)]
    [InlineData(200, 209)]
    public void A_rule_restating_one_area_pays_one_step_for_each_restatement(int areas, int steps)
    {
        // The amplification the caps could not see. `@sqref` is a space-separated list (FS-01 §4.6)
        // with no dedup and no cap on how many areas it names, and `Walk` walks one rectangle per
        // area — so restating the SAME area N times used to cost N walks of it. Every walk after
        // the first found each row already inside the rectangle and skipped it one row at a time,
        // which charges nothing: `CellsWalked`, `Caps.Evaluations`, the rectangle and the warning
        // count all stand still while the row loop runs `N x extent-rows` times. At the extent's
        // ceiling that is 1 048 576 free iterations per unit of §8's budget, bought with about
        // twelve bytes of `@sqref` apiece.
        //
        // What it costs now is one step per restatement. The extent is ten rows, so the first area
        // pays ten and each of the others pays one: `9 + N`, against `10 x N` a row at a time.
        Sheet sheet = Painted(
            [RuleOverAreas(priority: 1, LayoutFixtures.CfFillDxf, Restated("A1:A10", areas))],
            Blank("A1"),
            Blank("A10"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        // The answer does not move — the band a jump skips is exactly the run of rows the
        // row-at-a-time skip skipped, because `Covers` reads the row as an interval and the
        // rectangle only ever grows.
        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "A10"));

        facets.RowsVisited.ShouldBe(steps);

        // And the quantities that could not see the defect, held here so this test cannot be
        // mistaken for a second reading of them: the walk reaches the extent's ten cells once,
        // however many times the rule names them.
        facets.CellsWalked.ShouldBe(10);
        facets.ColumnsVisited.ShouldBe(10);
        evaluator.Caps.Evaluations.ShouldBe(10);
        evaluator.Caps.Tripped.ShouldBeFalse();
    }

    [Theory]
    [InlineData(1, 1000, 1000)]
    [InlineData(2, 1003, 1002)]
    [InlineData(6, 1015, 1010)]
    [InlineData(50, 1147, 1098)]
    public void A_restated_area_the_rectangle_never_covers_is_still_left_as_a_band(
        int areas,
        int steps,
        int cells)
    {
        // The same defect in the arrangement that defeats the cheap fix for it. Hoisting `Covers`
        // to the rectangle — "skip this area if the running rectangle already contains it" — is the
        // first repair that suggests itself, and it fires only on a FULLY covered area. Give the
        // extent two ends that never paint and no area is ever fully covered: the rectangle is
        // A2:A999 for ever, every one of the `A1:A1000` restatements fails the containment test,
        // and the row loop is back to walking a thousand rows for the two cells it charges.
        //
        // The band jump does not care. Row 1 is above the rectangle and charges; row 2 is inside it
        // and carries the walk to row 999 in one step; row 1000 is below it and charges. Three
        // steps and two cells per restatement, against a thousand steps for the same two cells.
        Sheet sheet = Painted(
            [RuleOverAreas(priority: 1, LayoutFixtures.CfFillDxf, Restated("A1:A1000", areas))],
            TestSheets.Text("A1", "Alpha"),
            TestSheets.Text("A1000", "Omega"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        // A1 and A1000 hold text, which containsBlanks declines — which is what keeps the
        // rectangle short of the area at both ends, and is therefore the whole arrangement.
        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A2", "A999"));

        // `997 + 3N` steps for `998 + 2N` charges: a constant per restatement, and the constant is
        // not the extent. A row at a time this reads `1000 x N`.
        facets.RowsVisited.ShouldBe(steps);
        facets.CellsWalked.ShouldBe(cells);
        evaluator.Caps.Tripped.ShouldBeFalse();
    }

    [Fact]
    public void A_row_running_one_column_past_the_rectangle_leaves_the_covered_run_in_one_step()
    {
        // The column loop's own way to degenerate, which `CellsWalked` cannot see for the reason
        // `RowsVisited` exists: a covered column is skipped BEFORE the counter is incremented. Take
        // a row whose span runs one column past the rectangle's right edge. The row-span test fails
        // on that one column, so the walk enters the column loop and meets the covered run — every
        // column of it — for the single cell it charges. The run is as wide as the rectangle, so
        // the ratio goes to 16 383:1 on a full-width sheet, and it multiplies the row loop's.
        //
        // Two rules over the same three rows, the second one column wider. Rule 1 paints A1:Y3;
        // rule 2's row 1 then meets a 25-column covered run before column Z.
        Sheet sheet = Painted(
            [
                Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:Y3"),
                Rule(priority: 2, LayoutFixtures.CfFillDxf, "A1:Z3"),
            ],
            Blank("A1"),
            Blank("Z3"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "Z3"));

        // Rule 1: twenty-five columns across row 1, then column A and one covered run in each of
        // rows 2 and 3 — twenty-nine. Rule 2: one covered run and column Z in row 1 — thirty-one.
        // A column at a time this reads 101, for the same twenty-eight charged cells.
        facets.ColumnsVisited.ShouldBe(31);
        facets.CellsWalked.ShouldBe(28);

        // The row loop's share of the same arrangement, so that reverting either jump alone is
        // visible: rule 1's three rows, rule 2's row 1, and rows 2-3 of rule 2 as one band.
        facets.RowsVisited.ShouldBe(5);
    }

    [Fact]
    public void A_jumped_band_ends_at_its_last_row_and_the_row_below_it_is_still_walked()
    {
        // Where the band jump LANDS, asserted on the rectangle rather than on a step count.
        //
        // The column jump above is already pinned that way: overshoot its run by one and column Z
        // is never walked, so the answer loses a column and `PaintedBounds` is the assertion that
        // reds. The row jump is not, and a bounding box is why — a row skipped between two rows
        // that paint moves no corner, so every rectangle in this file holds still while the walk
        // silently drops a row. Overshooting the band (`band.To.Row1 + 1`), or landing on the
        // clipped rectangle's own last row (`clipped.To.Row1`) rather than the band's, reds the
        // suite only in `RowsVisited` — which leaves the landing position resting entirely on a
        // work counter, and work counters are the thing a later round is most likely to relax.
        //
        // This is the one arrangement where the row after the band is the only cell left that can
        // move a corner. Rule 1 paints A1:A3; rule 2 runs one row further, so its row 1 is inside
        // that rectangle and carries the walk to row 3 in one step, and the loop's own increment
        // lands on row 4. Land anywhere past it and the walk ends with the answer a row short.
        Sheet sheet = Painted(
            [
                Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A3"),
                Rule(priority: 2, LayoutFixtures.CfFillDxf, "A1:A4"),
            ],
            Blank("A1"),
            Blank("A4"));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        facets.PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "A4"));

        // And the walk that produced it, so the answer above cannot be reached the long way round:
        // rule 1's three rows, then ONE step for rule 2's band and one for the row below it. Restore
        // the row-at-a-time `continue` and this reads 7 while the rectangle stays right, which is
        // the other direction the same line can be wrong in.
        facets.RowsVisited.ShouldBe(5);
        facets.CellsWalked.ShouldBe(4);
    }

    [Fact]
    public void An_area_stating_its_corners_the_other_way_round_is_clipped_rather_than_dropped()
    {
        // Clip reads both corners either way round, for the reason CfRanges.Contains does:
        // CellRange is a public struct over two CellRefs with no ordering invariant, so a clip that
        // took `From` for the smaller corner would intersect an inverted area to nothing and drop it
        // in silence — a rule that paints, reported as painting nowhere.
        //
        // Stated as the A/B against the upright spelling of the same rectangle, so what is asserted
        // is "the two agree" rather than a second copy of the answer.
        CellRange upright = Bounds(
            Painted(
                [Corners(priority: 1, LayoutFixtures.CfFillDxf, from: "A1", to: "A3")],
                TestSheets.Text("A1", "Alpha"),
                Number("A2", 7),
                Number("B3", 1)))
            .ShouldNotBeNull();

        CellRange? inverted = Bounds(
            Painted(
                [Corners(priority: 1, LayoutFixtures.CfFillDxf, from: "A3", to: "A1")],
                TestSheets.Text("A1", "Alpha"),
                Number("A2", 7),
                Number("B3", 1)));

        upright.ShouldBe(TestSheets.Range("A3", "A3"));
        inverted.ShouldBe(upright);
    }

    [Fact]
    public void An_inverted_area_is_clipped_to_the_rectangle_it_names_and_not_to_one_corner()
    {
        // The test above states its inverted area down one column, and its painted cell sits on the
        // row a clip that dropped the corner normalisation would collapse to — so the two spellings
        // agree there even when the normalisation is gone. Clip normalises BOTH pairs, and a
        // bounding box is at its least sensitive exactly where the answer is one cell: the union of
        // "the whole area" and the union of "its bottom-right corner alone" are the same rectangle
        // whenever nothing between them paints.
        //
        // So: invert both axes over a 3x3, and put the one blank the containsBlanks rule can claim
        // at A1 — the corner furthest from the one a lost normalisation collapses to. Every other
        // cell of the area holds a number, so the answer is one cell and it is the cell the mutant
        // never reaches.
        static Sheet Area(string from, string to) => Painted(
            [Corners(priority: 1, LayoutFixtures.CfFillDxf, from, to)],
            Blank("A1"),
            Number("A2", 1),
            Number("A3", 2),
            Number("B1", 3),
            Number("B2", 4),
            Number("B3", 5),
            Number("C1", 6),
            Number("C2", 7),
            Number("C3", 8));

        Sheet upright = Area(from: "A1", to: "C3");
        Sheet inverted = Area(from: "C3", to: "A1");

        var uprightFacets = new CfPaintedBounds(Evaluator(upright));
        var invertedFacets = new CfPaintedBounds(Evaluator(inverted));

        uprightFacets.PaintedBounds(upright).ShouldBe(TestSheets.Range("A1", "A1"));
        invertedFacets.PaintedBounds(inverted).ShouldBe(uprightFacets.PaintedBounds(upright));

        // And the same rectangle rather than merely the same union: the clip has to hand the walk
        // all nine cells of the area either way round. Reading the work is the only thing that
        // separates "clipped to A1:C3" from "clipped to a corner that happened to answer the same".
        uprightFacets.CellsWalked.ShouldBe(9);
        invertedFacets.CellsWalked.ShouldBe(uprightFacets.CellsWalked);
    }

    private static CellRange? Bounds(Sheet sheet) =>
        new CfPaintedBounds(Evaluator(sheet)).PaintedBounds(sheet);

    private static CfEvaluator Evaluator(
        Sheet sheet,
        ReportBuilder? report = null,
        ResourceLimits? limits = null) =>
        CfEvaluator.Create(
            sheet,
            Styles,
            report ?? new ReportBuilder(CfWarnings.Messages),
            CfRun.Context,
            limits ?? ResourceLimits.Defaults);

    /// <summary>A sheet holding the given cells, with the given conditional-formatting blocks.</summary>
    private static Sheet Painted(IReadOnlyList<CfBlock> blocks, params Cell[] cells) =>
        TestSheets.Of(
            [
                .. cells
                    .GroupBy(static cell => cell.Ref.Row1)
                    .OrderBy(static row => row.Key)
                    .Select(static row => TestSheets.PlainRow(
                        row.Key,
                        [.. row.OrderBy(static cell => cell.Ref.Col1)])),
            ]) with
        {
            ConditionalFormatting = blocks,
        };

    /// <summary>One block holding one rule over one range — the shape every test here states.</summary>
    private static CfBlock Rule(
        int priority,
        int dxfId,
        string sqref,
        CfRuleType type = CfRuleType.ContainsBlanks)
    {
        CellRange range = ParseRange(sqref);
        return new CfBlock([range], [Bare(priority, type, dxfId, range)], Pivot: false);
    }

    /// <summary>One rule stating nothing but its type, its priority, its dxf and its range.</summary>
    private static CfRule Bare(int priority, CfRuleType type, int? dxfId, CellRange range) => new(
        priority,
        type,
        StopIfTrue: false,
        dxfId,
        [range],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: false,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);

    /// <summary>An <c>A1</c> or <c>A1:B2</c> reference as a range.</summary>
    private static CellRange ParseRange(string sqref)
    {
        string[] corners = sqref.Split(':');
        return corners.Length == 2
            ? TestSheets.Range(corners[0], corners[1])
            : TestSheets.Range(corners[0], corners[0]);
    }

    /// <summary>
    /// One block holding one <c>colorScale</c> rule, with a stated number of <c>cfvo</c>/colour
    /// pairs — <c>0</c> for a rule whose <c>colorScale</c> child is absent altogether.
    /// </summary>
    /// <remarks>
    /// The count is the whole variable: FS-04 §5.8 defines <c>m</c> for 2 and 3 and for nothing
    /// else, and FS-01's reader keeps the rest of the shapes so that §5.8 is the one that decides.
    /// A <c>colorScale</c> rule carries no <c>@dxfId</c> — it paints from its own child — so
    /// <see cref="CfRule.DxfId"/> stays null.
    /// </remarks>
    private static CfBlock ColourScale(int priority, string sqref, int cfvos)
    {
        CellRange range = ParseRange(sqref);
        ColorScaleSpec? scale = cfvos == 0
            ? null
            : new ColorScaleSpec(
                [.. Enumerable.Range(0, cfvos).Select(static at => new Cfvo(
                    at == 0 ? CfvoType.Min : CfvoType.Max,
                    Val: null,
                    Gte: true,
                    Formula: null))],
                [.. Enumerable.Range(0, cfvos).Select(static at => at == 0 ? Rgba.White : Rgba.Black)]);

        return new CfBlock(
            [range],
            [
                Bare(priority, CfRuleType.ColorScale, dxfId: null, range) with { ColorScale = scale },
            ],
            Pivot: false);
    }


    /// <summary>
    /// One block holding one rule of a visual kind — <c>dataBar</c> or <c>iconSet</c> — which paints
    /// from its own child element and therefore carries no <c>@dxfId</c>.
    /// </summary>
    /// <remarks>
    /// The child element is the variable, exactly as the stop count is <see cref="ColourScale"/>'s:
    /// FS-04 §3 step 5 gives each of the three visual kinds its own arm in <c>Evaluate</c> and none
    /// of those arms reads a dxf, so a rule of one of these types stating no child paints nothing.
    /// </remarks>
    private static CfBlock Visual(
        int priority,
        CfRuleType type,
        string sqref,
        DataBarSpec? bar = null,
        IconSetSpec? icons = null)
    {
        CellRange range = ParseRange(sqref);
        return new CfBlock(
            [range],
            [Bare(priority, type, dxfId: null, range) with { DataBar = bar, IconSet = icons }],
            Pivot: false);
    }

    /// <summary>FS-04 §1's classic default column, as the parse leaves a <c>dataBar</c> with no twin.</summary>
    private static DataBarSpec ClassicBar() => new(
        Min: new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null),
        Max: new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null),
        Fill: Rgba.FromRgb(0x00_638EC6u),
        MinLength: 10,
        MaxLength: 90,
        ShowValue: true,
        Gradient: true,
        Border: false,
        BorderColor: null,
        NegativeFill: null,
        NegativeBorderColor: null,
        AxisColor: null,
        Direction: DataBarDirection.Context,
        AxisPosition: DataBarAxisPosition.None,
        NegativeSameAsPositive: true,
        NegativeBorderSameAsPositive: true);

    /// <summary>One block holding one rule whose <c>@sqref</c> states more than one area.</summary>
    private static CfBlock RuleOverAreas(int priority, int dxfId, params string[] sqrefs)
    {
        CellRange[] ranges = [.. sqrefs.Select(ParseRange)];
        return new CfBlock(
            ranges,
            [Bare(priority, CfRuleType.ContainsBlanks, dxfId, ranges[0]) with { Ranges = ranges }],
            Pivot: false);
    }

    /// <summary>One <c>@sqref</c>'s worth of areas: the same area, named the given number of times.</summary>
    /// <remarks>
    /// <c>ConditionalFormattingReader.ReadSqref</c> splits <c>@sqref</c> on whitespace and keeps
    /// every token — no dedup, no cap — so this is a shape an ordinary <c>.xlsx</c> reaches, and the
    /// cheapest one that used to multiply the walk by the extent.
    /// </remarks>
    private static string[] Restated(string sqref, int areas) =>
        [.. Enumerable.Repeat(sqref, areas)];

    /// <summary>
    /// One block holding one rule over the area two corners name, in the order given — so a caller
    /// can state the bottom-right one first.
    /// </summary>
    private static CfBlock Corners(int priority, int dxfId, string from, string to)
    {
        var range = new CellRange(TestSheets.Ref(from), TestSheets.Ref(to));
        return new CfBlock([range], [Bare(priority, CfRuleType.ContainsBlanks, dxfId, range)], Pivot: false);
    }
    private static Cell Blank(string a1) => TestSheets.Blank(a1, style: null);

    private static Cell Number(string a1, double value) => TestSheets.Number(a1, value);
}
