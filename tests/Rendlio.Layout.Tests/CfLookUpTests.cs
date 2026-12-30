using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.CfTestRules;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §8's budget for what an evaluation needs around it: the ranges read to find a cell's rules, the
/// texts and patterns compared, the cells of a rule's domain, the ranges of twins. Each test is one way to
/// write a small file that asks for endless work, and counts the work and not the time.
/// </summary>
public sealed class CfLookUpTests
{
    /// <summary>A hundred evaluations and so a thousand look-ups, the least a sheet has.</summary>
    private static readonly ResourceLimits Small = ResourceLimits.Defaults with { MaxCfEvaluations = 100 };

    private const long SmallBudget = 1_000;

    [Fact]
    public void The_patterns_of_all_the_rules_of_a_sheet_have_one_budget()
    {
        // A pattern of 400 characters beside a text of 4,000 that fits it nowhere: 50,000 look-ups to a rule.
        CfRule[] rules = [.. Enumerable.Range(1, 50).Select(static at => Rule(CfRuleType.DuplicateValues, "A1", "A2", at))];
        Sheet sheet = CfSheet.Of(
            ("A1", Text("*" + new string('a', 400) + "b")),
            ("A2", Text(new string('a', 4_000))));

        CfEvaluator all = Evaluator(With(sheet, rules), ResourceLimits.Defaults, out _);
        all.Evaluate(new CellRef(1, 1));
        long one = all.Caps.LookUps / 50;
        one.ShouldBeGreaterThan(400 * 3_600 / CfCaps.StepsPerLookUp);

        // Room for ten of the fifty.
        CfEvaluator capped = Evaluator(
            With(sheet, rules),
            ResourceLimits.Defaults with { MaxCfEvaluations = 10 * one / CfCaps.LookUpsPerEvaluation },
            out ReportBuilder report);
        capped.Evaluate(new CellRef(1, 1));

        capped.Caps.SkipFrom.ShouldBe(0);
        capped.Caps.Evaluations.ShouldBeInRange(10, 12);
        capped.Caps.LookUps.ShouldBeLessThan(12 * one);
        Breaches(report).ShouldHaveSingleItem().ShouldContain("look-ups");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(long.MaxValue)]
    public void The_budget_follows_the_cap_and_is_never_nothing(long cap)
    {
        Sheet sheet = With(CfSheet.OfNumbers(("A1", 1)), Positive("A1", "A1", dxfId: 0));
        CfCaps caps = Evaluator(sheet, ResourceLimits.Defaults with { MaxCfEvaluations = cap }, out _).Caps;

        caps.StepsLeft.ShouldBeGreaterThanOrEqualTo(SmallBudget * CfCaps.StepsPerLookUp);
        caps.MayLookUp(SmallBudget).ShouldBeTrue();
        caps.MayLookUp(1).ShouldBe(cap > 0);
    }

    [Fact]
    public void One_pattern_along_one_text_ends_where_the_budget_ends()
    {
        long steps = 0;
        CfWildcard.Matches(new string('a', 30_000), "*" + new string('a', 9_000) + "b", anywhere: false, ref steps, most: 5_000)
            .ShouldBeFalse();
        steps.ShouldBe(5_001);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Once_the_look_ups_are_spent_no_cells_rules_are_looked_for(bool everywhere)
    {
        // Two hundred ranges, each of which begins and ends in rows of its own, so every row is asked about
        // the whole list again; in column B, or in the last column, where no printed cell is.
        string column = everywhere ? "B" : "XFD";
        CfRule[] rules =
        [
            .. Enumerable.Range(1, 200).Select(at => Positive(
                column + at.ToString(CultureInfo.InvariantCulture),
                column + (400 + at).ToString(CultureInfo.InvariantCulture),
                dxfId: 0,
                at)),
        ];
        CfEvaluator evaluator = Evaluator(With(CfSheet.OfNumbers(("B1", -1)), rules), Small, out ReportBuilder report);

        for (int row = 1; row <= 100; row++)
        {
            evaluator.Evaluate(new CellRef(row, 2));
        }

        // Charged whether or not a rule was found, and not a range is read after the breach.
        long spent = evaluator.Caps.LookUps;
        spent.ShouldBeInRange(SmallBudget + 1, SmallBudget + 401);
        for (int row = 101; row <= 600; row++)
        {
            evaluator.Evaluate(new CellRef(row, 2)).IsEmpty.ShouldBeTrue();
        }

        evaluator.Caps.LookUps.ShouldBe(spent);
        Breaches(report).ShouldHaveSingleItem();
    }

    [Fact]
    public void The_pass_before_the_page_is_charged_for_cells_no_rule_covers_too()
    {
        CfRule[] rules = [.. Enumerable.Range(1, 200).Select(static at => Positive(
            "XFD" + at.ToString(CultureInfo.InvariantCulture),
            "XFD" + (400 + at).ToString(CultureInfo.InvariantCulture),
            dxfId: 0,
            at))];
        CfEvaluator evaluator = Evaluator(With(CfSheet.OfNumbers(("B1", -1)), rules), Small, out _);

        evaluator.RunFormattingPass(Enumerable.Range(1, 600).Select(static row => new CellRef(row, 2)));

        evaluator.Caps.LookUps.ShouldBeInRange(SmallBudget + 1, SmallBudget + 401);
    }

    [Fact]
    public void A_long_search_costs_what_it_compares()
    {
        // A wildcard makes the search go step by step: a thousand characters, each the start of two hundred.
        Sheet sheet = CfSheet.Of(("A1", Text(new string('a', 1_000))), ("A2", Text("b")));
        CfRule rule = Rule(CfRuleType.ContainsText, "A1", "A2") with
        {
            Operands = [Formula("NOT(ISERROR(SEARCH(\"" + new string('a', 200) + "?b\",A1)))")],
        };

        CfEvaluator evaluator = Evaluator(With(sheet, rule), ResourceLimits.Defaults, out _);
        evaluator.Evaluate(new CellRef(2, 1));
        long little = evaluator.Caps.LookUps;
        evaluator.Evaluate(new CellRef(1, 1)).IsEmpty.ShouldBeTrue();

        (evaluator.Caps.LookUps - little).ShouldBeGreaterThan(200 * 800 / CfCaps.StepsPerLookUp);
    }

    [Theory]
    [InlineData(CfRuleType.NotContainsText)]
    [InlineData(CfRuleType.ContainsText)]
    public void A_search_the_budget_cuts_matches_nothing(CfRuleType type)
    {
        Sheet sheet = CfSheet.Of(("A1", Text(new string('a', 4_000))));
        string search = "SEARCH(\"" + new string('a', 400) + "?b\",A1)";
        CfRule rule = Rule(type, "A1", "A1") with
        {
            Operands = [Formula(type == CfRuleType.ContainsText ? "NOT(ISERROR(" + search + "))" : "ISERROR(" + search + ")")],
        };

        CfEvaluator evaluator = Evaluator(With(sheet, rule), Small, out ReportBuilder report);
        evaluator.Evaluate(new CellRef(1, 1)).IsEmpty.ShouldBeTrue();

        evaluator.Caps.LookUps.ShouldBeInRange(SmallBudget, SmallBudget + 200);
        Breaches(report).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_text_of_the_length_of_a_part_is_charged_for_every_rule_that_reads_it()
    {
        CfRule[] rules = [.. Enumerable.Range(1, 10).Select(static at => Positive("A1", "A1", dxfId: 0, at))];
        CfEvaluator evaluator = Evaluator(With(CfSheet.Of(("A1", Text(new string('a', 25_600)))), rules), ResourceLimits.Defaults, out _);
        evaluator.Evaluate(new CellRef(1, 1));

        evaluator.Caps.LookUps.ShouldBeInRange(10 * 100, (10 * 100) + 100);
    }

    [Fact]
    public void Every_rule_that_reads_its_range_is_charged_for_the_cells_and_once()
    {
        // Ten rules over the same five hundred cells, each asked about three of them.
        CfRule[] rules = [.. Enumerable.Range(1, 10).Select(static at => Rule(CfRuleType.Top10, "A1", "A500", at) with { Rank = 1 })];
        Sheet sheet = With(CfSheet.OfNumbers(("A1", 1), ("A2", 2), ("A500", 3)), rules);

        CfEvaluator evaluator = Evaluator(sheet, ResourceLimits.Defaults, out _);
        foreach (int row in new[] { 1, 2, 500 })
        {
            evaluator.Evaluate(new CellRef(row, 1));
        }

        evaluator.Caps.LookUps.ShouldBeInRange(5_000, 5_100);

        CfEvaluator capped = Evaluator(sheet, Small, out ReportBuilder report);
        capped.Evaluate(new CellRef(1, 1));
        capped.Compiled.Count(static rule => rule.Statistics.IsValueCreated).ShouldBe(1);
        Breaches(report).ShouldHaveSingleItem();
    }

    [Fact]
    public void One_id_on_every_rule_and_every_twin_is_compared_as_far_as_the_budget_reaches()
    {
        // Each comparison reads the ten ranges of a rule and the ten of a twin.
        IReadOnlyList<CellRange> Column(int column) =>
            [.. Enumerable.Range(1, 10).Select(row => new CellRange(new CellRef(2 * row, column), new CellRef(2 * row, column)))];
        CfRule[] rules = [.. Enumerable.Range(1, 30).Select(at => DataBar(Bar) with { Priority = at, TwinId = "{X}", Ranges = Column(at) })];
        CfRuleExtension[] twins =
        [
            .. Enumerable.Range(1, 30).Select(_ => new CfRuleExtension("{X}", CfRuleType.DataBar, Column(40), DataBar: null, CfUnreadX14Content.None)),
        ];
        Sheet sheet = With(CfSheet.OfNumbers(("A2", 1)), rules) with { ConditionalFormattingExtensions = twins };

        CfEvaluator evaluator = Evaluator(sheet, Small, out ReportBuilder report);

        evaluator.Caps.LookUps.ShouldBeInRange(SmallBudget + 1, SmallBudget + 100);
        evaluator.Caps.SkipFrom.ShouldBe(0);
        Breaches(report).ShouldHaveSingleItem();
        CfRun.Seal(report).Features.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            static entry => entry.Status.ShouldBe(FeatureStatus.Skipped),
            static entry => entry.Count.ShouldBe(30));
    }

    [Fact]
    public void A_rule_that_was_refused_is_not_passed_over_for_nothing()
    {
        // Six hundred and forty colour scales that state no colour, over a cell that asks about them all.
        CfRule[] rules = [.. Enumerable.Range(1, 640).Select(static at => Rule(CfRuleType.ColorScale, "A1", "A1", at))];
        CfEvaluator evaluator = Evaluator(With(CfSheet.OfNumbers(("A1", 1)), rules), ResourceLimits.Defaults, out _);

        evaluator.Evaluate(new CellRef(1, 1));
        long first = evaluator.Caps.LookUps;
        evaluator.Evaluate(new CellRef(1, 1));

        evaluator.Caps.Evaluations.ShouldBe(0);
        (evaluator.Caps.LookUps - first).ShouldBe(10);
    }

    [Fact]
    public void The_anchor_of_a_merged_cell_is_looked_for_on_the_same_budget()
    {
        CellRange[] merges = [.. Enumerable.Range(1, 300).Select(static at => new CellRange(new CellRef(1, 2 * at), new CellRef(2, 2 * at)))];
        Sheet sheet = With(CfSheet.OfNumbers(("A1", 1)), Positive("A1", "XFD9", dxfId: 0)) with { Merges = merges };
        CfEvaluator evaluator = Evaluator(sheet, ResourceLimits.Defaults, out _);

        evaluator.Evaluate(new CellRef(1, 1));

        evaluator.Caps.LookUps.ShouldBeGreaterThan(300);
    }

    private static DataBarSpec Bar { get; } = new(
        new Cfvo(CfvoType.Min, null, Gte: true, Formula: null),
        new Cfvo(CfvoType.Max, null, Gte: true, Formula: null),
        Rgba.Black,
        MinLength: 10,
        MaxLength: 90,
        ShowValue: true,
        Gradient: false,
        Border: false,
        BorderColor: null,
        NegativeFill: null,
        NegativeBorderColor: null,
        AxisColor: null,
        DataBarDirection.Context,
        DataBarAxisPosition.None,
        NegativeSameAsPositive: true,
        NegativeBorderSameAsPositive: true);

    private static CellValue.Text Text(string text) => new(RichText.Plain(text));

    private static CfEvaluator Evaluator(Sheet sheet, ResourceLimits limits, out ReportBuilder report)
    {
        report = new ReportBuilder(CfRun.Messages);
        return CfEvaluator.Create(sheet, Styles(DxfRecord.None), report, CfRun.Context, limits);
    }

    private static IReadOnlyList<string> Breaches(ReportBuilder report) =>
    [
        .. CfRun.Seal(report).Warnings
            .Where(static warning => warning.Code == CfWarnings.LimitExceeded)
            .Select(static warning => warning.Message),
    ];
}
