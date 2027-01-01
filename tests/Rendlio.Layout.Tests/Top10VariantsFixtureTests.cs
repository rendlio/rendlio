using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/top10-variants</c> — FS-04 §5.5 asserted against the committed bytes: both
/// branches of <c>k</c>, both sort directions, the ties beyond the threshold, and the domain the
/// threshold is taken over.
/// </summary>
/// <remarks>
/// Eleven rules over three scopes, none carrying <c>stopIfTrue</c>, so a cell's matched list is the
/// answer to all eleven questions at once. Column A holds <c>10 9 8 8 7 1 1</c> and four cells of
/// the classes §5.5 excludes; column C is reached only by the union rule and by its own.
/// </remarks>
public sealed class Top10VariantsFixtureTests
{
    /// <summary>The eleven rules, by the priority each states.</summary>
    private const int RankThree = 1;
    private const int BottomRankOne = 2;
    private const int PercentEighty = 3;
    private const int PercentTen = 4;
    private const int RankPastN = 5;
    private const int RankZero = 6;
    private const int PercentRankZero = 7;
    private const int BottomPercentEighty = 8;
    private const int OverTheUnion = 9;
    private const int OverColumnC = 10;
    private const int NoRankAtAll = 11;

    /// <summary>The seven numeric cells column A's rules see, in the order the sheet writes them.</summary>
    private static readonly (string Reference, double Value)[] Numbers =
    [
        ("A1", 10),
        ("A2", 9),
        ("A3", 8),
        ("A4", 8),
        ("A5", 7),
        ("A6", 1),
        ("A7", 1),
    ];

    /// <summary>The four cells in column A's scope that hold no number.</summary>
    private static readonly string[] NonNumeric = ["A8", "A9", "A10", "A11"];

    [Fact]
    public void The_sheet_states_eleven_top10_rules_over_three_scopes()
    {
        CfRunResult run = Run();

        run.Rules.Select(static rule => rule.Priority).ShouldBe(
            [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]);
        run.Rules.ShouldAllBe(static rule => rule.Type == CfRuleType.Top10);

        // The scopes, because §5.5's n — and so every threshold below — is a fact about them.
        Ranges(run, RankThree).ShouldBe(["A1:A11"]);
        Ranges(run, OverTheUnion).ShouldBe(["A1:A11", "C1:C4"]);
        Ranges(run, OverColumnC).ShouldBe(["C1:C4"]);
    }

    [Fact]
    public void Column_A_holds_the_seven_numbers_the_thresholds_are_taken_over()
    {
        // Every expectation in this class is arithmetic over these seven, so they are asserted from
        // the parse rather than trusted: an edit to the generator that changed one would otherwise
        // move a threshold and leave the rows below asserting the wrong thing for the right reason.
        CfRunResult run = Run();

        foreach ((string reference, double value) in Numbers)
        {
            ValueAt(run, reference).ShouldBe(new CellValue.Number(value), reference);
        }

        run.Evaluator.StatisticsFor(run.Rules[RankThree - 1]).Count.ShouldBe(7);
    }

    [Theory]
    [InlineData("A1", 10)]
    [InlineData("A2", 9)]
    [InlineData("A3", 8)]
    [InlineData("A4", 8)]
    public void A_rank_of_three_matches_four_cells_because_the_ties_beyond_k_are_included(
        string reference,
        double value)
    {
        // §5.5: "threshold = k-th element; match: v ≥ threshold … Ties beyond k are INCLUDED".
        // The third of `10 9 8 8 7 1 1` descending is 8, and BOTH eights match — so a rule that
        // took the top k *cells* rather than the k-th *value* answers three here and fails on
        // whichever eight it dropped.
        Run().MatchedPriorities(reference)
            .ShouldContain(RankThree, customMessage: $"{reference} holds {value}");

        Matching(RankThree).ShouldBe(["A1", "A2", "A3", "A4"]);
    }

    [Fact]
    public void The_bottom_flag_sorts_the_other_way_and_carries_its_ties_too()
    {
        // §5.5: "@bottom=1: ascending … match v ≤ threshold". The first of `1 1 7 8 8 9 10`
        // ascending is 1, and both ones match — the mirror of the row above, at k = 1, where a
        // matcher that dropped ties would answer with exactly one cell.
        Matching(BottomRankOne).ShouldBe(["A6", "A7"]);
    }

    [Fact]
    public void The_percent_branch_takes_the_floor_of_n_times_rank_over_a_hundred()
    {
        // n = 7, @rank = 80: 5.6 floored is 5, and the fifth descending is 7 — five cells. Ceiling
        // and round-to-nearest both give 6, whose threshold is 1 and whose answer is all seven, so
        // this row separates §5.5's floor from both of them rather than merely stating it.
        Matching(PercentEighty).ShouldBe(["A1", "A2", "A3", "A4", "A5"]);
    }

    [Fact]
    public void The_percent_branch_never_yields_zero_so_a_floor_of_zero_still_matches_one_cell()
    {
        // FS-04 Open 5, resolved: k = max(1, floor(n × rank / 100)). n = 7 and @rank = 10 give
        // floor(0.7) = 0, and the rule matches the maximum alone. A plain floor — the reading this
        // module carried before the probe — would match NOTHING here, so the row is the difference
        // between the two readings and not an illustration of one.
        Matching(PercentTen).ShouldBe(["A1"]);
    }

    [Fact]
    public void A_rank_at_or_past_n_matches_every_numeric_cell_in_scope()
    {
        // §5.5: "k ≥ n → all numeric cells match". @rank = 100 over seven values.
        Matching(RankPastN).ShouldBe(["A1", "A2", "A3", "A4", "A5", "A6", "A7"]);
    }

    [Fact]
    public void A_stated_rank_of_zero_means_zero_on_both_branches_and_the_two_branches_disagree()
    {
        // Open 5's second correction, and the pair that carries it: the SAME @rank="0" matches
        // every numeric cell on the plain branch — "a plain k = 0 behaves as k ≥ n does" — and
        // exactly one on the percent branch, where max(1, ·) lifts it. A reader that substituted a
        // default for a stated zero would make these two rules identical, whichever default it
        // picked.
        Matching(RankZero).ShouldBe(["A1", "A2", "A3", "A4", "A5", "A6", "A7"]);
        Matching(PercentRankZero).ShouldBe(["A1"]);
    }

    [Fact]
    public void The_percent_branch_and_the_bottom_flag_compose()
    {
        // The two attributes are read independently: k comes from @percent (5, as in the floor row
        // above) and the direction from @bottom, so the fifth ASCENDING element — 8 — is the
        // threshold and everything at or below it matches. Both eights again, at a k that is exact
        // rather than over-full.
        Matching(BottomPercentEighty).ShouldBe(["A3", "A4", "A5", "A6", "A7"]);
    }

    [Theory]
    [InlineData("A8", "the text 12, larger than every number in the column")]
    [InlineData("A9", "TRUE, which coerces to the 1 that ties at the bottom")]
    [InlineData("A10", "#N/A")]
    [InlineData("A11", "an absent cell — Blank")]
    public void Non_numeric_cells_never_match_even_the_rule_that_matches_everything(
        string reference,
        string what)
    {
        // §5.5: "Non-numeric cells never match". The rule at RankZero matches every numeric cell in
        // scope, so these four are the only cells it can leave out — which is what makes the
        // sentence falsifiable rather than vacuous. Both values are chosen to be reachable by a
        // coercion: the text would top every descending sort and the boolean would tie at the
        // bottom.
        Run().MatchedPriorities(reference).ShouldBeEmpty(customMessage: what);
    }

    [Fact]
    public void The_threshold_is_taken_over_the_rules_own_range_union_and_not_the_sheet()
    {
        // B1 holds 1000 and no rule covers it. A domain read as "the sheet" puts it at the top of
        // every descending sort, and PercentTen — whose k is 1 — stops matching A1. So the control
        // fails in the direction a used-range optimisation would drift.
        CfRunResult run = Run();

        ValueAt(run, "B1").ShouldBe(new CellValue.Number(1000));
        run.Evaluator.Candidates(A1.Parse("B1")).ShouldBeEmpty();
        run.MatchedPriorities("B1").ShouldBeEmpty();
    }

    [Fact]
    public void A_union_of_two_ranges_is_one_domain_with_one_threshold()
    {
        // The same @rank="3" as the first rule, over A1:A11 *and* C1:C4. n is 11, not 7, and the
        // third descending is 9 rather than 8 — so A3 and A4 match the column rule and not this
        // one, and C1's 9.5 matches this one and no other rule of column A's scope.
        CfRunResult run = Run();

        run.Evaluator.StatisticsFor(run.Rules[OverTheUnion - 1]).Count.ShouldBe(11);
        Matching(OverTheUnion).ShouldBe(["A1", "A2", "C1"]);

        run.MatchedPriorities("A3").ShouldNotContain(OverTheUnion);
        run.MatchedPriorities("A3").ShouldContain(RankThree);
    }

    [Fact]
    public void A_second_rule_over_the_smaller_scope_answers_from_its_own_four_values()
    {
        // C1:C4 alone is `9.5 8.5 0.5 0.5`, whose second descending is 8.5 — so C2 matches this
        // rule and not the union's, and the two rules covering C1 disagree about C2 for the reason
        // §5.5 gives: the domain is the rule's own range union.
        Matching(OverColumnC).ShouldBe(["C1", "C2"]);

        Run().MatchedPriorities("C2").ShouldBe([OverColumnC]);
    }

    [Fact]
    public void A_top10_rule_stating_no_rank_at_all_is_not_applied_and_says_so()
    {
        // FS-04 OPEN-26's documented fallback. §5.5 defines k as @rank and states no rule for its
        // absence, and the two candidate readings — absent as 0, which under Open 5 matches every
        // numeric cell, and absent as Excel's dialog default of 10 — differ on nearly every cell of
        // the range. So the rule is not applied: it matches nothing, and the report says so rather
        // than leaving the silence unexplained.
        CfRunResult run = Run();

        Matching(NoRankAtAll).ShouldBeEmpty();
        run.Rules[NoRankAtAll - 1].Rank.ShouldBeNull();

        FeatureEntry refused = run.Feature(Features.F_CF_Top10, FeatureStatus.Unsupported);
        refused.Count.ShouldBe(1);
        refused.Detail.ShouldNotBeNull().ShouldContain("no usable @rank");
    }

    [Fact]
    public void Evaluating_the_sheet_reports_ten_rendered_rules_and_warns_about_nothing()
    {
        // FS-09 §3, at the cadence §3 step 6 and W2503 already use: the occurrence count is the
        // number of RULES, not of the cells they matched. §5.5 owns no warning code, so a warning
        // here would be one this module invented.
        CfRunResult run = Run();

        run.Feature(Features.F_CF_Top10, FeatureStatus.Rendered).Count.ShouldBe(10);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_one_declined_rule_moves_the_file_to_FS_09_4s_unsupported_content_verdict()
    {
        // The other half of OPEN-26 being reported rather than silent: one `unsupported`
        // occurrence is enough to take the run off the success verdict, which is what an operator
        // sees without reading the feature list. `CF/above-average` is the control — same front,
        // nothing declined, exit 0.
        ConversionResult result = Run().Report.Result;

        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void The_same_sheet_evaluates_the_same_way_twice()
    {
        // FS-00 §3 R4, and not a formality here: §4's statistics are built lazily on the first cell
        // that asks and the buffer is sorted IN PLACE, so "the values were already sorted" is a
        // second path through this code.
        Describe().ShouldBe(Describe());
    }

    [Fact]
    public void The_thresholds_do_not_depend_on_which_cell_asked_first()
    {
        // The other half of the laziness: one evaluator answering the whole scope must agree with
        // one evaluator per cell. A threshold accumulated as cells were visited, rather than taken
        // over the domain, would differ here and nowhere else.
        CfRunResult shared = Run();

        foreach (string reference in Scope())
        {
            CfRun.Of(CfFixtureNames.Top10Variants)
                .MatchedPriorities(reference)
                .ShouldBe(shared.MatchedPriorities(reference), customMessage: reference);
        }
    }

    [Fact]
    public void One_evaluator_answers_the_scope_the_same_from_every_thread()
    {
        // §4's statistics slot is a Lazy for the same reason §5.4's key index is: the domain is
        // walked on the FIRST cell that asks, so that ask is a write every later reader depends on.
        // A slot narrowed to LazyThreadSafetyMode.None — a one-word edit — hands some thread a
        // half-filled buffer, and the cell it was asking about comes back below the threshold.
        string[] scope = [.. Scope()];
        IReadOnlyList<int>[] expected = [.. scope.Select(Run().MatchedPriorities)];

        CfRunResult shared = Run();
        var concurrent = new IReadOnlyList<int>[scope.Length];
        Parallel.For(0, scope.Length, index => concurrent[index] = shared.MatchedPriorities(scope[index]));

        for (int index = 0; index < scope.Length; index++)
        {
            concurrent[index].ShouldBe(expected[index], customMessage: scope[index]);
        }
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.Top10Variants);

    /// <summary>The cells of the scope one rule matches, in address order.</summary>
    private static IReadOnlyList<string> Matching(int priority)
    {
        CfRunResult run = Run();
        return [.. Scope().Where(reference => run.MatchedPriorities(reference).Contains(priority))];
    }

    /// <summary>Every cell any rule of the sheet covers, plus the out-of-scope control.</summary>
    private static IEnumerable<string> Scope() =>
        Numbers.Select(static cell => cell.Reference)
            .Concat(NonNumeric)
            .Concat(["B1", "C1", "C2", "C3", "C4"]);

    /// <summary>The scope's matched sets as one string — the determinism check's subject.</summary>
    private static string Describe()
    {
        CfRunResult run = Run();
        return string.Join(
            '\n',
            Scope().Select(reference => reference + " " + string.Join(',', run.MatchedPriorities(reference))));
    }

    private static IReadOnlyList<string> Ranges(CfRunResult run, int priority) =>
    [
        .. run.Rules.Single(rule => rule.Priority == priority).Ranges.Select(CfRangeText),
    ];

    private static string CfRangeText(CellRange range) =>
        range.From == range.To ? range.From.ToA1() : range.From.ToA1() + ":" + range.To.ToA1();

    private static CellValue ValueAt(CfRunResult run, string reference)
    {
        CellRef address = A1.Parse(reference);
        return run.Sheet.Rows
            .SelectMany(static row => row.Cells)
            .FirstOrDefault(cell => cell.Ref == address)
            ?.Value
            ?? CellValue.Blank.Instance;
    }
}
