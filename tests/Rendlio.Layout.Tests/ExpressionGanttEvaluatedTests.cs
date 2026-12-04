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
    public void One_request_per_matched_pair_and_never_one_per_rule_or_per_sheet()
    {
        // FS-04 §8 counts (rule, cell) pairs, and the seam's request shape is what makes that
        // countable: one cell per request, one unit granted for it, and the origin unmoved. A front
        // that asked for a rule's whole range at the first cell would still paint the right picture
        // and would spend the sheet's budget on cells §7 never reaches.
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
