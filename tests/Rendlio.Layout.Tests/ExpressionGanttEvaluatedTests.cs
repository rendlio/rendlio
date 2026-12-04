using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/expression-gantt</c> with FS-04 §5.11's engine seam filled — the half of that
/// fixture's expectation this front can reach, and the shape the native adapter has to satisfy.
/// </summary>
/// <remarks>
/// <para><b>The fake looks values up; it does not evaluate anything.</b> Every answer it gives comes
/// out of the workbook's own Excel-saved helper block — three blocks restating the three conditions
/// with <c>refdate</c> in place of <c>today</c>, which <c>ExpressionGanttFixtureTests</c> holds to
/// the rules they stand for. So what is asserted below is FS-04 §3's walk, §5.11's coercion and §6's
/// claiming over Excel's own TRUE/FALSE, and not this assembly's arithmetic: FS-11 §1 constraint 1
/// forbids this codebase an evaluator, and a fake that read <c>WEEKDAY(D$1,2)&gt;5</c> would be one.</para>
/// <para><b>What this cannot claim, and where that claim lives.</b> "The highlight set rendered
/// through the real engine" needs the native adapter and the certified profile, and the fixture's
/// own README puts it at the programme's acceptance phase. Nothing here says a real engine agrees
/// with the helper block — that is the certification measurement — and no assertion needing the
/// native library present may live in a <c>rendlio.sln</c> assembly.</para>
/// <para><b>Why it is a class of its own.</b> <c>ExpressionGanttFixtureTests</c> asserts what a run
/// that composes <em>no</em> engine does with these bytes — the per-rule refusal, its reason and its
/// cadence — and that is the state every conversion on this build is in. Keeping the two apart is
/// what stops a reader taking one for the other.</para>
/// </remarks>
public sealed class ExpressionGanttEvaluatedTests
{
    /// <summary>The day the fixture is pinned to — the <c>--reference-date</c> a run states.</summary>
    private static readonly DateOnly Reference = new(2026, 9, 11);

    /// <summary>The task block: twelve rows from row 2, twenty day columns from column D.</summary>
    private const int FirstTaskRow = 2;

    private const int TaskRows = 12;

    private const int FirstDayColumn = 4;

    private const int Days = 20;

    /// <summary>
    /// Each rule's helper block, by the rule's index in FS-04 §3 step 2's order — the top-left cell
    /// Excel was given the restated formula in, and the first row of the rule's own range.
    /// </summary>
    /// <remarks>
    /// The fourth rule's block starts at row 15 because its <c>@sqref</c> does: FS-04 <b>Open 42</b>
    /// anchors every cell of a multi-area rule at the FIRST area's top-left, and <c>Z15:AS17</c> was
    /// filled from <c>Z15</c> so that each of its rows carries the value that anchor predicts.
    /// A field rather than an array at the call site because CA1861 is on.
    /// </remarks>
    private static readonly (string Helper, int FirstRow, int Rows)[] Blocks =
    [
        ("Z2", FirstTaskRow, TaskRows),
        ("AU2", FirstTaskRow, TaskRows),
        ("BP2", FirstTaskRow, TaskRows),
        ("Z15", 15, 3),
    ];

    [Fact]
    public void Every_rule_is_prepared_once_at_its_own_origin_and_none_is_refused()
    {
        // FS-04 §7: "one prepare call per rule", at §5.11's origin — "the top-left cell of the FIRST
        // range in @sqref". Three rules anchor at D2 and the two-area one at D15, which is Open 42's
        // documented fallback rather than the area each cell sits in.
        (CfRunResult run, CfFakeExpressionEvaluator fake) = Evaluated();

        fake.Prepares.Select(static request => request.FormulaText).ShouldBe(
            [.. run.Rules.Select(static rule => rule.Operands.Single().Str.ShouldNotBeNull())],
            Case.Sensitive);

        fake.Prepares.Select(static request => Address(request.Origin))
            .ShouldBe(["D2", "D2", "D2", "D15"], Case.Sensitive);

        // The sheet index the seam carries is the model's, not a placeholder.
        fake.Prepares.Select(static request => request.SheetIndex)
            .Distinct()
            .ShouldBe([run.Sheet.Index]);

        // No refusal anywhere: W2502 is raised only with a reason, and there is no reason here.
        run.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(0);
        run.Feature(Features.F_CF_Expression, FeatureStatus.Rendered).Count.ShouldBe(4);
        run.HasFeature(Features.F_CF_Expression, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    [Fact]
    public void The_highlighted_set_is_the_one_the_helper_block_records()
    {
        // §3's walk over §5.11's answers, cell by cell, against Excel's own verdict on the same
        // three conditions. Two hundred and forty cells, each compared to the block that restates
        // the rule — so a Δ applied on the wrong axis, a rule read at the wrong priority or a
        // coercion that treated FALSE as a match is visible as a cell, not as a total.
        (CfRunResult run, _) = Evaluated();

        List<string> wrong = [];
        for (int row = 0; row < TaskRows; row++)
        {
            for (int day = 0; day < Days; day++)
            {
                string at = Address(new CellRef(FirstTaskRow + row, FirstDayColumn + day));
                IReadOnlyList<int> matched = run.MatchedPriorities(at);
                IReadOnlyList<int> expected = Expected(run, row, day);

                if (!matched.SequenceEqual(expected))
                {
                    wrong.Add($"{at}: matched [{string.Join(',', matched)}], helper says [{string.Join(',', expected)}]");
                }
            }
        }

        wrong.ShouldBeEmpty();
    }

    [Fact]
    public void The_set_is_not_vacuous_and_carries_the_three_overlaps_the_fixture_is_for()
    {
        // A run that matched nothing would satisfy the comparison above if the helper block were
        // read wrongly on both sides. These are the properties the fixture was built to have.
        (CfRunResult run, _) = Evaluated();

        int today = 0;
        int weekend = 0;
        int bars = 0;
        for (int row = 0; row < TaskRows; row++)
        {
            for (int day = 0; day < Days; day++)
            {
                IReadOnlyList<int> matched =
                    run.MatchedPriorities(Address(new CellRef(FirstTaskRow + row, FirstDayColumn + day)));

                today += matched.Contains(1) ? 1 : 0;
                weekend += matched.Contains(2) ? 1 : 0;
                bars += matched.Contains(3) ? 1 : 0;
            }
        }

        // One today column across twelve rows, six weekend days across twelve rows, and a bar run
        // per task — the same three counts the README's match grid carries.
        today.ShouldBe(TaskRows);
        weekend.ShouldBe(6 * TaskRows);
        bars.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void The_today_rules_stopIfTrue_truncates_the_candidates_below_it()
    {
        // §3 step 4: "when a rule matches and has stopIfTrue=1, evaluation for C stops after that
        // rule". The today rule is priority 1 and the only one carrying the flag, so a cell in the
        // today column matches IT and nothing under it — including a weekend or a bar cell whose own
        // condition the helper block says is TRUE. That is the property a walk which evaluated every
        // rule and then sorted would lose.
        (CfRunResult run, _) = Evaluated();

        run.Rules.Select(static rule => rule.StopIfTrue).ShouldBe([true, false, false, false]);

        bool sawTruncation = false;
        for (int row = 0; row < TaskRows; row++)
        {
            for (int day = 0; day < Days; day++)
            {
                List<int> conditions = Conditions(run, row, day);
                if (conditions.Count == 0 || conditions[0] != 1)
                {
                    continue;
                }

                string at = Address(new CellRef(FirstTaskRow + row, FirstDayColumn + day));
                run.MatchedPriorities(at).ShouldBe([1], $"{at} is in the today column");
                sawTruncation |= conditions.Count > 1;
            }
        }

        sawTruncation.ShouldBeTrue(
            "the today column has to cross at least one bar or weekend cell, or the truncation "
            + "above is asserted over a set where nothing was there to truncate");
    }

    [Fact]
    public void A_matched_rule_claims_its_own_dxfs_facets_in_priority_order()
    {
        // §6 step 2's first-claim-wins over an `expression` rule's dxf, which §7 composes in its
        // `default` arm like any other non-visual kind. The four rules carry dxfIds 3, 2, 1 and 0,
        // and a cell claimed by the weekend rule and the bar rule takes the weekend's facets first
        // because it has the lower priority number.
        (CfRunResult run, _) = Evaluated();

        (int Row, int Day)? both = null;
        for (int row = 0; row < TaskRows && both is null; row++)
        {
            for (int day = 0; day < Days; day++)
            {
                if (Expected(run, row, day).SequenceEqual([2, 3]))
                {
                    both = (row, day);
                    break;
                }
            }
        }

        (int taskRow, int weekendDay) = both.ShouldNotBeNull(
            "the fixture's bars are meant to cross a weekend, and this claim is about that cell");

        string at = Address(new CellRef(FirstTaskRow + taskRow, FirstDayColumn + weekendDay));
        IReadOnlyList<(CfFacet Facet, int Priority)> claims = run.ClaimedBy(at);

        claims.ShouldNotBeEmpty(at);

        int[] priorities = [.. claims.Select(static claim => claim.Priority)];
        priorities.ShouldBe([.. priorities.Order()], $"{at}: §6 step 2 claims in priority order");
        priorities[0].ShouldBe(2);

        // And the dxf of a rule that RAN is graded, which it was not while every expression rule was
        // refused before the grader saw it.
        run.HasFeature(Features.F_CF_Dxf, FeatureStatus.Rendered).ShouldBeTrue();
    }

    [Fact]
    public void The_pass_asks_for_each_rules_whole_cell_list_and_prunes_nothing_stopIfTrue_claimed()
    {
        // FS-11 §2.7 (b), the request shape 2a-ii has to satisfy: the evaluation "happens ahead of
        // that walk rather than inside it, rules taken in FS-04 §3 step 2's ascending priority order
        // and each rule's batches held whole before the next rule is started". A rule's cell list is
        // "every cell of its applied range the run renders", and it is "deliberately **not** pruned
        // by stopIfTrue" — because "the claimed set is a product of the very walk this pass runs
        // ahead of". FS-11 OPEN-14 records that as the documented state, "unpruned, charged as (f)
        // states, and what phases 2–3 build", and reserves the change to FS-04 §7's loop nest.
        //
        // This fixture is where the second half is measurable rather than merely stated: its
        // priority-1 rule carries stopIfTrue and claims cells whose own condition the lower rules'
        // helper blocks say is TRUE (The_today_rules_stopIfTrue_truncates_the_candidates_below_it
        // asserts that overlap is non-empty). A pruning front would paint the same picture and ask
        // for fewer cells — the trade (f) prices and OPEN-14 holds open.
        (CfRunResult run, CfFakeExpressionEvaluator fake) = Evaluated();
        run.Evaluator.RunFormattingPass(Rendered());

        // One request per rule, not one per pair — and each list is exactly the cells of the pass's
        // sequence that the rule's own ranges contain. Stated as that intersection rather than as
        // four numbers, because the numbers are what the claim is about: the fourth rule's
        // two-area @sqref covers fewer of its three rows than the day block spans, and a front that
        // handed every rule the whole sequence would pass a count test written the other way.
        fake.Evaluations.Count.ShouldBe(run.Rules.Count);
        fake.Evaluations.ShouldAllBe(static request => request.Granted == request.Cells.Count);

        for (int at = 0; at < run.Rules.Count; at++)
        {
            CfRule rule = run.Rules[at];
            fake.Evaluations[at].Cells.ShouldBe(
                [.. Rendered().Where(cell => rule.Ranges.Any(range => CfRanges.Contains(range, cell)))],
                $"rule {at} (@priority {rule.Priority})");
        }

        // Non-vacuous in the one way the loop above cannot see: the fourth rule's list is SHORTER
        // than the first three's, so the intersection is doing something.
        fake.Evaluations[3].Cells.Count.ShouldBeLessThan(fake.Evaluations[0].Cells.Count);
        fake.Evaluations[3].Cells.ShouldNotBeEmpty();

        // Each rule's own anchor, unmoved across its whole list — the Δ is the engine's to apply.
        fake.Evaluations.Take(3).ShouldAllBe(request => Address(request.Origin) == "D2");
        Address(fake.Evaluations[3].Origin).ShouldBe("D15");

        // And the unpruned claim itself: the cells the today rule claims are IN the lower rules'
        // lists. `Conditions` reads the helper blocks, so this compares the pass's demand against
        // the fixture's own record of what each rule answers rather than against the picture.
        int claimedAndStillAsked = 0;
        for (int row = 0; row < TaskRows; row++)
        {
            for (int day = 0; day < Days; day++)
            {
                if (Conditions(run, row, day) is not [1, _, ..])
                {
                    continue;
                }

                CellRef claimed = new(FirstTaskRow + row, FirstDayColumn + day);
                fake.Evaluations.Skip(1).Take(2).ShouldAllBe(request => request.Cells.Contains(claimed));
                claimedAndStillAsked++;
            }
        }

        claimedAndStillAsked.ShouldBeGreaterThan(
            0,
            "no cell is both claimed by the stopIfTrue rule and TRUE for a rule below it, so the "
            + "unpruned claim above was asserted over an empty set");
    }

    [Fact]
    public void The_used_range_sweep_asks_one_cell_at_a_time_and_each_pair_only_once()
    {
        // FS-03 §4.2(d)'s sweep — the second cap caller FS-11 §2.7 (f) admits, and the one the
        // shipped conversion takes today, since §7's walk reaches no page yet. It asks whether CF
        // paints a cell *before* the run knows which cells are rendered, so it cannot be served from
        // a pass over the rendered set and asks one cell at a time. (b)'s batched shape is the test
        // above; what these two share is §8's number, one unit per (rule, cell) pair.
        (CfRunResult run, CfFakeExpressionEvaluator fake) = Evaluated();

        for (int row = 0; row < TaskRows; row++)
        {
            for (int day = 0; day < Days; day++)
            {
                run.At(Address(new CellRef(FirstTaskRow + row, FirstDayColumn + day)));
            }
        }

        fake.Evaluations.ShouldAllBe(static request => request.Cells.Count == 1 && request.Granted == 1);
        fake.Evaluations.ShouldAllBe(request => Address(request.Origin) == "D2");

        // The memo is what keeps it one request per PAIR rather than one per ask: the loop above
        // asked about every cell twice, once through MatchedPriorities and once here.
        fake.Evaluations
            .GroupBy(static request => (request.FormulaText, request.Cells[0]))
            .ShouldAllBe(static group => group.Count() == 1);
    }

    /// <summary>
    /// The cells the fixture's rules cover — FS-04 §7's order over the task block and the
    /// two-area rule's own rows, which is every cell the <c>Blocks</c> table teaches the fake about.
    /// </summary>
    /// <returns>The cell list the pass is given.</returns>
    private static List<CellRef> Rendered()
    {
        List<CellRef> cells = [];

        foreach ((_, int firstRow, int rows) in Blocks.DistinctBy(static block => block.FirstRow))
        {
            for (int row = 0; row < rows; row++)
            {
                for (int day = 0; day < Days; day++)
                {
                    cells.Add(new CellRef(firstRow + row, FirstDayColumn + day));
                }
            }
        }

        return cells;
    }

    /// <summary>
    /// The fixture evaluated through a fake taught from its own helper blocks.
    /// </summary>
    /// <returns>The run and the fake, so a test can read the request shape as well as the picture.</returns>
    private static (CfRunResult Run, CfFakeExpressionEvaluator Fake) Evaluated()
    {
        CfRunResult source = CfRun.Of(CfFixtureNames.ExpressionGantt, referenceDate: Reference);
        CfFakeExpressionEvaluator fake = new();

        for (int at = 0; at < Blocks.Length; at++)
        {
            (string helper, int firstRow, int rows) = Blocks[at];
            string formula = source.Rules[at].Operands.Single().Str.ShouldNotBeNull();
            CellRef origin = A1.Parse(helper);

            for (int row = 0; row < rows; row++)
            {
                for (int day = 0; day < Days; day++)
                {
                    CellRef target = new(firstRow + row, FirstDayColumn + day);
                    CellRef source_ = new(origin.Row1 + row, origin.Col1 + day);
                    fake.Answering(formula, target, new CellValue.Boolean(Helper(source, source_)));
                }
            }
        }

        return (
            CfRun.Of(CfFixtureNames.ExpressionGantt, referenceDate: Reference, expressions: fake),
            fake);
    }

    /// <summary>
    /// Every rule the helper blocks say is TRUE at one cell of the task block, in priority order and
    /// <b>before</b> §3 step 4's truncation.
    /// </summary>
    private static List<int> Conditions(CfRunResult run, int row, int day)
    {
        List<int> matched = [];
        for (int at = 0; at < 3; at++)
        {
            CellRef origin = A1.Parse(Blocks[at].Helper);
            if (Helper(run, new CellRef(origin.Row1 + row, origin.Col1 + day)))
            {
                matched.Add(run.Rules[at].Priority);
            }
        }

        return matched;
    }

    /// <summary>The priorities the walk should end with — <see cref="Conditions"/> truncated.</summary>
    /// <remarks>
    /// §3 step 4: the today rule is priority 1 and the only one carrying <c>stopIfTrue</c>, so
    /// nothing below it can be claimed at a cell it matched.
    /// </remarks>
    private static List<int> Expected(CfRunResult run, int row, int day)
    {
        List<int> matched = Conditions(run, row, day);
        return matched.Count > 0 && matched[0] == 1 ? [1] : matched;
    }

    /// <summary>One helper cell's cached value — what Excel computed and saved there.</summary>
    private static bool Helper(CfRunResult run, CellRef at)
    {
        Row line = run.Sheet.Rows.Single(candidate => candidate.Index1 == at.Row1);
        Cell cell = line.Cells.Single(candidate => candidate.Ref == at);

        return cell.Value.ShouldBeOfType<CellValue.Boolean>().Value;
    }

    /// <summary>An A1 address, for an assertion that reads like the workbook.</summary>
    private static string Address(CellRef cell) =>
        CfRanges.Locate("s", [new CellRange(cell, cell)]).Ref.ShouldNotBeNull();
}
