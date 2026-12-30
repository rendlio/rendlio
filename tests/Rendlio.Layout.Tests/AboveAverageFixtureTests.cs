using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/above-average</c> — FS-04 §5.6 asserted against the committed bytes: the
/// four attribute variants, <c>@stdDev</c> 1–3 on both sides of the mean, a domain of one number and one
/// of none, and the values Excel was asked about.
/// </summary>
/// <remarks>
/// Seventeen rules over six scopes, none carrying <c>stopIfTrue</c>. Column A is the mean followed
/// by symmetric pairs, so §4's Welford pass lands on <c>m = 10</c> exactly and the cell holding 10
/// is where <c>@equalAverage</c> is decided.
/// </remarks>
public sealed class AboveAverageFixtureTests
{
    /// <summary>The rules, by the priority each states.</summary>
    private const int Above = 1;
    private const int AboveOrEqual = 2;
    private const int Below = 3;
    private const int BelowOrEqual = 4;
    private const int AboveOneDeviation = 5;
    private const int AboveTwoDeviations = 6;
    private const int AboveThreeDeviations = 7;
    private const int BelowOneDeviation = 8;
    private const int BelowTwoDeviations = 9;
    private const int BelowThreeDeviations = 10;
    private const int AboveOneDeviationEqualAverage = 11;
    private const int OverOneNumber = 12;
    private const int OverOneNumberPlain = 13;
    private const int OverNoNumber = 14;
    private const int MeasuredAbove = 15;
    private const int MeasuredBelow = 16;
    private const int BesideAnError = 17;

    /// <summary>§4's <c>m</c> for column A — the value <c>A1</c> itself holds.</summary>
    private const double Mean = 10;

    /// <summary>
    /// The seventeen numeric cells of column A, in the order the sheet writes them: the mean, then
    /// the symmetric pairs.
    /// </summary>
    private static readonly (string Reference, double Value)[] Numbers =
    [
        ("A1", 10),
        ("A2", 9), ("A3", 11),
        ("A4", 9), ("A5", 11),
        ("A6", 9), ("A7", 11),
        ("A8", 9), ("A9", 11),
        ("A10", 7), ("A11", 13),
        ("A12", 7), ("A13", 13),
        ("A14", 5), ("A15", 15),
        ("A16", 1), ("A17", 19),
    ];

    /// <summary>The four cells in column A's scope that hold no number.</summary>
    private static readonly string[] NonNumeric = ["A18", "A19", "A20", "A21"];

    [Fact]
    public void The_sheet_states_seventeen_aboveAverage_rules_over_six_scopes()
    {
        CfRunResult run = Run();

        run.Rules.Select(static rule => rule.Priority).ShouldBe(
            [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17]);
        run.Rules.ShouldAllBe(static rule => rule.Type == CfRuleType.AboveAverage);

        Ranges(run, Above).ShouldBe(["A1:A21"]);
        Ranges(run, AboveOneDeviation).ShouldBe(["A1:A19"]);
        Ranges(run, OverOneNumber).ShouldBe(["C1:C3"]);
        Ranges(run, OverNoNumber).ShouldBe(["D1:D2"]);
        Ranges(run, MeasuredAbove).ShouldBe(["E1:E7"]);
        Ranges(run, BesideAnError).ShouldBe(["F1:F8"]);
    }

    [Fact]
    public void The_first_rule_states_neither_attribute_and_is_read_under_FS_04_1s_defaults()
    {
        // §1: "@aboveAverage (default 1), @equalAverage (default 0)". The fixture writes a bare
        // <cfRule type="aboveAverage"/>, so the strict above-the-mean reading below is the defaults
        // arriving rather than the file stating them.
        CfRule rule = Run().Rules[Above - 1];

        rule.AboveAverage.ShouldBeTrue();
        rule.EqualAverage.ShouldBeFalse();
        rule.StdDev.ShouldBeNull();
    }

    [Fact]
    public void The_column_has_an_exact_mean_of_ten()
    {
        // Everything below is arithmetic over it, so it is asserted rather than trusted. Exactness is the fixture's own design: the column is the mean followed by
        // symmetric pairs precisely so that the Welford pass returns to 10 after each pair, and the
        // ascending spelling of the same seventeen values comes out at 10.000000000000002 — which
        // would make A1 fail BOTH readings of @equalAverage and leave the attribute untestable.
        CfRunResult run = Run();
        CfRangeStatistics statistics = run.Evaluator.StatisticsFor(run.Rules[Above - 1]);

        statistics.Count.ShouldBe(17);
        statistics.Mean.ShouldBe(Mean);
        statistics.StandardDeviation.ShouldNotBeNull().ShouldBe(Math.Sqrt(256d / 17d), 1e-12);

        foreach ((string reference, double value) in Numbers)
        {
            ValueAt(run, reference).ShouldBe(new CellValue.Number(value), reference);
        }
    }

    [Fact]
    public void The_four_attribute_variants_differ_by_exactly_the_cell_holding_the_mean()
    {
        // §5.6 without stdDev: "aboveAverage=1: v > m (v ≥ m if equalAverage=1); aboveAverage=0:
        // v < m (v ≤ m if equalAverage=1)". A1 holds m, so it is the one cell the equalAverage pair
        // can disagree about — and the two strict rules partition every other numeric cell between
        // them, which is what makes a mis-read attribute impossible to hide.
        Matching(Above).ShouldBe(["A3", "A5", "A7", "A9", "A11", "A13", "A15", "A17"]);
        Matching(Below).ShouldBe(["A2", "A4", "A6", "A8", "A10", "A12", "A14", "A16"]);

        // The same two lists with A1 in front — every other cell is unmoved, which is the whole of
        // what §5.6's equalAverage says.
        Matching(AboveOrEqual).ShouldBe(["A1", "A3", "A5", "A7", "A9", "A11", "A13", "A15", "A17"]);
        Matching(BelowOrEqual).ShouldBe(["A1", "A2", "A4", "A6", "A8", "A10", "A12", "A14", "A16"]);
    }

    [Fact]
    public void The_cell_holding_the_mean_is_matched_by_the_two_equalAverage_rules_and_no_other()
    {
        // The same fact read off one cell: A1 answers false to both strict comparisons and true to
        // both non-strict ones. A matcher that compared with an epsilon, or that took the mean of a
        // domain a fraction off 10, gives four falses here and nothing else in this class moves.
        Run().MatchedPriorities("A1").ShouldBe([AboveOrEqual, BelowOrEqual]);
    }

    [Fact]
    public void The_stdDev_rules_count_whole_deviations_off_the_mean_and_nest()
    {
        // With m = 10 and a deviation of 3.88 the three thresholds are 13.9, 17.8 and 21.6, so the
        // answers nest strictly — two cells, then one of
        // those two, then none. Three rules differing in one digit that answer three different
        // ways is what pins the multiplication rather than the mere presence of the attribute.
        Matching(AboveOneDeviation).ShouldBe(["A15", "A17"]);
        Matching(AboveTwoDeviations).ShouldBe(["A17"]);
        Matching(AboveThreeDeviations).ShouldBeEmpty();
    }

    [Fact]
    public void The_stdDev_rules_mirror_below_the_mean()
    {
        // Thresholds 6.1, 2.2 and −1.6. The third is below every value in
        // the column and matches nothing, which is the sign the subtraction is real: a rule that
        // added where it should subtract would match the whole lower half instead.
        Matching(BelowOneDeviation).ShouldBe(["A14", "A16"]);
        Matching(BelowTwoDeviations).ShouldBe(["A16"]);
        Matching(BelowThreeDeviations).ShouldBeEmpty();
    }

    [Fact]
    public void An_equalAverage_beside_a_stdDev_is_ignored()
    {
        // §5.6: "@equalAverage is ignored" when @stdDev is present. The rule at priority 11 states
        // both and must answer exactly as priority 5 does.
        CfRunResult run = Run();

        run.Rules[AboveOneDeviationEqualAverage - 1].EqualAverage.ShouldBeTrue();
        run.Rules[AboveOneDeviation - 1].EqualAverage.ShouldBeFalse();
        Matching(AboveOneDeviationEqualAverage).ShouldBe(Matching(AboveOneDeviation));
    }

    [Theory]
    [InlineData("A18", "the text 100, which would move the mean from 10 to 15")]
    [InlineData("A19", "TRUE, which coerces to 1 and would move it to 9.5")]
    [InlineData("A20", "#DIV/0!, which the four rules that reach it leave out of the sum")]
    [InlineData("A21", "an absent cell — Blank")]
    public void Non_numeric_cells_never_match_and_never_reach_the_mean(string reference, string what)
    {
        // §5.6: "Non-numeric cells never match" — and the numbers above already prove the second
        // half, because a mean of 15 or 9.5 would move every one of column A's answers in this
        // class rather than this cell alone.
        Run().MatchedPriorities(reference).ShouldBeEmpty(customMessage: what);
    }

    [Fact]
    public void The_mean_is_taken_over_the_rules_own_range_union_and_not_the_sheet()
    {
        // B1 holds 1000 and no rule covers it. A domain read as "the sheet" makes m 65, which puts
        // every cell of column A below the mean — so the control fails in the direction a used-range
        // optimisation would drift, and it fails loudly.
        CfRunResult run = Run();

        ValueAt(run, "B1").ShouldBe(new CellValue.Number(1000));
        run.Evaluator.Candidates(A1.Parse("B1")).ShouldBeEmpty();
        run.MatchedPriorities("B1").ShouldBeEmpty();
    }

    [Fact]
    public void One_number_is_the_mean_and_stands_on_both_bounds()
    {
        // The deviation of one number is zero, and a value on the bound is in: Excel marks it.
        CfRunResult run = Run();
        CfRangeStatistics statistics = run.Evaluator.StatisticsFor(run.Rules[OverOneNumber - 1]);

        statistics.Count.ShouldBe(1);
        statistics.Mean.ShouldBe(42);
        statistics.StandardDeviation.ShouldBe(0);

        run.MatchedPriorities("C1").ShouldBe([OverOneNumber, OverOneNumberPlain]);
    }

    [Fact]
    public void Excel_marks_what_is_a_deviation_of_the_population_from_the_mean()
    {
        // 10, 19, 30, 40, 50, 61, 70: the mean is 40, and the deviation 20.4 over n and 22.0 over n − 1.
        // So 19 and 61 are out at the second, and Excel marks both.
        Matching(MeasuredAbove).ShouldBe(["E6", "E7"]);
        Matching(MeasuredBelow).ShouldBe(["E1", "E2"]);
    }

    [Fact]
    public void An_error_in_the_range_takes_a_rule_with_deviations_out()
    {
        CfRunResult run = Run();

        run.Evaluator.StatisticsFor(run.Rules[BesideAnError - 1]).HoldsAnError.ShouldBeTrue();
        Matching(BesideAnError).ShouldBeEmpty();

        // The plain average leaves the error of column A out of its sum, and goes on.
        run.Evaluator.StatisticsFor(run.Rules[Above - 1]).HoldsAnError.ShouldBeTrue();
        Matching(Above).ShouldNotBeEmpty();
    }

    [Fact]
    public void A_domain_of_no_number_leaves_the_mean_undefined_and_every_variant_vacuous()
    {
        // n = 0: §4's mean has no value at all, so §5.6's six comparisons have nothing to be true
        // of. D1:D2 holds a text and an error, which is also the only way to state such a domain —
        // a range of absent cells would be one too, and this one is the harder case because both
        // cells exist.
        CfRunResult run = Run();
        CfRangeStatistics statistics = run.Evaluator.StatisticsFor(run.Rules[OverNoNumber - 1]);

        statistics.Count.ShouldBe(0);
        statistics.Mean.ShouldBeNull();
        statistics.StandardDeviation.ShouldBeNull();

        run.MatchedPriorities("D1").ShouldBeEmpty();
        run.MatchedPriorities("D2").ShouldBeEmpty();
    }

    [Fact]
    public void Evaluating_the_sheet_reports_every_rule_rendered_and_warns_about_nothing()
    {
        // FS-09 §3, at the cadence §3 step 6 and W2503 already use: the occurrence count is the
        // number of RULES. Every one of them is rendered — §5.6 is total over the
        // attributes §2 can carry, and a domain §4 leaves undefined is a rule that ran and matched
        // nothing rather than a rule that was declined. §5.6 owns no warning code.
        CfRunResult run = Run();

        run.Feature(Features.F_CF_AboveAvg, FeatureStatus.Rendered).Count.ShouldBe(17);
        run.HasFeature(Features.F_CF_AboveAvg, FeatureStatus.Unsupported).ShouldBeFalse();
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_file_declines_nothing_and_lands_at_FS_09_4s_success_verdict()
    {
        // The control for `CF/top10-variants`, which declines its one rank-less rule and reaches
        // exit 2: §5.6 is implemented whole, so a workbook that exercises it owes `rendered`
        // occurrences and nothing else. Without this row, "the top10 fixture reaches exit 2" would
        // not distinguish a module that declines one rule from one that declines a whole section.
        ConversionResult result = Run().Report.Result;

        result.Status.ShouldBe(ReportStatus.Success);
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_same_sheet_evaluates_the_same_way_twice()
    {
        // FS-00 §3 R4. §4's Welford pass runs on the first cell that asks, so the mean these
        // rules compare against is built inside the evaluation rather than before it.
        Describe().ShouldBe(Describe());
    }

    [Fact]
    public void The_mean_does_not_depend_on_which_cell_asked_first()
    {
        // One evaluator answering the whole scope must agree with one evaluator per cell — the
        // check that a statistic accumulated as cells were visited, rather than taken over the
        // domain, would fail.
        CfRunResult shared = Run();

        foreach (string reference in Scope())
        {
            CfRun.Of(CfFixtureNames.AboveAverage)
                .MatchedPriorities(reference)
                .ShouldBe(shared.MatchedPriorities(reference), customMessage: reference);
        }
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.AboveAverage);

    /// <summary>The cells of the scope one rule matches, in the order the sheet writes them.</summary>
    private static IReadOnlyList<string> Matching(int priority)
    {
        CfRunResult run = Run();
        return [.. Scope().Where(reference => run.MatchedPriorities(reference).Contains(priority))];
    }

    /// <summary>Every cell any rule of the sheet covers, plus the out-of-scope control.</summary>
    private static IEnumerable<string> Scope() =>
        Numbers.Select(static cell => cell.Reference)
            .Concat(NonNumeric)
            .Concat(["B1", "C1", "C2", "C3", "D1", "D2"])
            .Concat(Enumerable.Range(1, 7).Select(static row => FormattableString.Invariant($"E{row}")))
            .Concat(Enumerable.Range(1, 8).Select(static row => FormattableString.Invariant($"F{row}")));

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
