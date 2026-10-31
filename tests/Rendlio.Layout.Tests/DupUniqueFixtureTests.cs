using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/dup-unique</c> — FS-04 §5.4 asserted against the committed bytes: the key
/// per value class, the scope, and the two types as counts over it.
/// </summary>
/// <remarks>
/// Three rules over two scopes, none carrying <c>stopIfTrue</c>, so a cell's matched list is the
/// answer to all three questions at once — including the one that separates them, which is that the
/// two <c>duplicateValues</c> rules disagree about <c>A1</c> and <c>A8</c> because their unions
/// differ.
/// </remarks>
public sealed class DupUniqueFixtureTests
{
    /// <summary>The three rules, by the priority each states.</summary>
    private const int DuplicatesOverUnion = 1;
    private const int UniqueOverUnion = 2;
    private const int DuplicatesOverColumn = 3;

    [Fact]
    public void The_sheet_states_the_two_types_of_FS_04_5_4_over_two_scopes()
    {
        CfRunResult run = Run();

        run.Rules.Select(static rule => (rule.Priority, rule.Type)).ShouldBe(
        [
            (DuplicatesOverUnion, CfRuleType.DuplicateValues),
            (UniqueOverUnion, CfRuleType.UniqueValues),
            (DuplicatesOverColumn, CfRuleType.DuplicateValues),
        ]);

        // The scopes themselves, because every assertion below is about the difference between
        // them: the first two rules cover A1:A8 and C1:C4, the third covers A1:A8 alone.
        Ranges(run, DuplicatesOverUnion).ShouldBe(["A1:A8", "C1:C4"]);
        Ranges(run, UniqueOverUnion).ShouldBe(["A1:A8", "C1:C4"]);
        Ranges(run, DuplicatesOverColumn).ShouldBe(["A1:A8"]);
    }

    [Theory]
    [InlineData("A1", "alpha, whose partner ALPHA is in the other range")]
    [InlineData("C1", "ALPHA — the fold, and the union, in one pair")]
    [InlineData("A8", "TRUE, whose partner is in the other range")]
    [InlineData("C3", "TRUE")]
    public void A_value_repeated_across_the_union_is_a_duplicate_there_and_not_in_the_column(
        string reference,
        string what)
    {
        // §5.4: "scope: the rule's own range union". Both halves in one assertion — the union's
        // rule matches and the column-only rule does not, for the same cell and the same value.
        Run().MatchedPriorities(reference).ShouldBe([DuplicatesOverUnion], customMessage: what);
    }

    [Theory]
    [InlineData("A4", "0.1 + 0.2")]
    [InlineData("A5", "0.3")]
    public void Fifteen_significant_digits_make_0_1_plus_0_2_a_duplicate_of_0_3(string reference, string what)
    {
        // §5.4: Number → "N:" + v.ToString("G15", invariant). The two doubles are not equal and
        // their G15 renderings are, so they are a duplicate pair — and both cells are inside both
        // scopes, so both rules match them. That is also the control for the theory above: the
        // column-only rule can match, so its silence on A1 and A8 is the scope and not the rule.
        Run().MatchedPriorities(reference)
            .ShouldBe([DuplicatesOverUnion, DuplicatesOverColumn], customMessage: what);
    }

    [Fact]
    public void The_cell_the_G15_rule_turns_on_really_is_0_1_plus_0_2()
    {
        // Bit for bit, from the parse. The fixture writes the literal 0.30000000000000004 rather
        // than computing it, so this is what keeps the literal honest: an edit that rounded it
        // would make the pair above a duplicate for the trivial reason instead of for §5.4's.
        double parsed = ValueAt(Run(), "A4").ShouldBeOfType<CellValue.Number>().Value;

        parsed.ShouldBe(0.1 + 0.2);
        parsed.ShouldNotBe(0.3);
    }

    [Theory]
    [InlineData("A2", "the number 1")]
    [InlineData("A3", "the text \"1\"")]
    public void A_number_never_equals_a_text_that_looks_like_it(string reference, string what)
    {
        // FS-04 Open 4's documented fallback, which §5.4 states as "1" ≠ 1: the two cells key
        // N:1 and T:1, so each occurs once and each matches uniqueValues. A keying that let them
        // meet would make both duplicates — the opposite answer on two cells.
        Run().MatchedPriorities(reference).ShouldBe([UniqueOverUnion], customMessage: what);
    }

    [Fact]
    public void A_boolean_with_no_partner_is_unique()
    {
        // C4 is FALSE beside the TRUE pair, so "B:TRUE"/"B:FALSE" cannot both be read off one cell
        // — a boolean key that ignored the value would make all three booleans one group.
        Run().MatchedPriorities("C4").ShouldBe([UniqueOverUnion]);
    }

    [Theory]
    [InlineData("A6", "an absent cell — Blank")]
    [InlineData("A7", "#N/A")]
    [InlineData("C2", "#N/A again, in the other range")]
    public void Blank_and_error_cells_are_counted_by_neither_rule(string reference, string what)
    {
        // §5.4: "Blank and Error cells are never counted and never match". Both halves are visible
        // here: A7 and C2 hold the SAME literal in the SAME scope, so a keying that counted errors
        // would make them a duplicate pair, and a Blank counted at all would pair with nothing and
        // come back unique.
        Run().MatchedPriorities(reference).ShouldBeEmpty(customMessage: what);
    }

    [Fact]
    public void A_matching_value_outside_the_union_does_not_change_a_count_inside_it()
    {
        // B1 holds 1, which A2 also holds, and no rule covers B1. A scope read as "the sheet" — or
        // as a used range never intersected with the rule's own ranges — turns A2 from unique into
        // a duplicate, so this is the control in the direction an optimisation would drift.
        CfRunResult run = Run();

        ValueAt(run, "B1").ShouldBe(new CellValue.Number(1));
        run.Evaluator.Candidates(A1.Parse("B1")).ShouldBeEmpty();
        run.MatchedPriorities("B1").ShouldBeEmpty();
        run.MatchedPriorities("A2").ShouldBe([UniqueOverUnion]);
    }

    [Fact]
    public void Every_countable_cell_matches_exactly_one_of_the_unions_two_rules()
    {
        // The property behind the rows above, over the whole scope at once: a key occurs either
        // once or more than once, so `duplicateValues` and `uniqueValues` partition the cells §5.4
        // counts — and a matcher that got either count boundary wrong (>= 2 versus > 2, == 1 versus
        // <= 1) breaks this for some cell whether or not that cell has a row.
        CfRunResult run = Run();

        foreach (string reference in Scope())
        {
            int matched = run.MatchedPriorities(reference)
                .Count(static priority => priority is DuplicatesOverUnion or UniqueOverUnion);

            Countable(run, reference).ShouldBe(matched == 1, customMessage: reference);
        }
    }

    [Fact]
    public void Evaluating_the_sheet_reports_the_three_rules_as_rendered_and_warns_about_nothing()
    {
        // FS-09 §3, at the cadence §3 step 6 and W2503 already use: the occurrence count is the
        // number of RULES, not of the cells they matched — three rules, three occurrences, over a
        // scope holding twelve cells.
        CfRunResult run = Run();

        run.Feature(Features.F_CF_DupUnique, FeatureStatus.Rendered).Count.ShouldBe(3);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_file_declines_nothing_and_lands_at_FS_09_4s_success_verdict()
    {
        // The control for the text fixture's `unsupported-content`: §5.4 is implemented whole, so a
        // workbook that exercises it owes `rendered` occurrences and nothing else — no warning, no
        // unsupported, exit 0. Without this row, "the text fixture reaches exit 2" would not
        // distinguish a module that declines an absent needle from one that declines a whole
        // section, because every CF run would land at 2.
        ConversionResult result = Run().Report.Result;

        result.Status.ShouldBe(ReportStatus.Success);
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void One_evaluator_answers_the_scope_the_same_from_every_thread()
    {
        // §5.4's counts are published through a Lazy precisely so that "however many threads share
        // an evaluator" (CfDuplicateKeys' own remark) is a claim and not a hope: the index is built
        // on the FIRST cell that asks, so that ask is a write every later reader depends on. A map
        // published unsafely — or a Lazy narrowed to LazyThreadSafetyMode.None, which is a one-word
        // edit — hands some thread a half-built dictionary, and the cell it was asking about comes
        // back unique. Every thread starts on an evaluator whose index has not been built yet,
        // which is the only window in which that can happen.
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

    [Fact]
    public void The_same_sheet_evaluates_the_same_way_twice()
    {
        // FS-00 §3 R4, and it is not a formality here: §5.4's counts are built lazily on the first
        // cell that asks, so "the index was already there" is a second path through this code.
        Describe().ShouldBe(Describe());
    }

    [Fact]
    public void The_counts_do_not_depend_on_which_cell_asked_first()
    {
        // The other half of the laziness: one evaluator answering the whole scope must agree with
        // twelve evaluators each answering one cell. A count accumulated as cells were visited,
        // rather than built over the scope, would differ here and nowhere else.
        foreach (string reference in Scope())
        {
            CfRun.Of(CfFixtureNames.DupUnique)
                .MatchedPriorities(reference)
                .ShouldBe(Run().MatchedPriorities(reference), customMessage: reference);
        }
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.DupUnique);

    /// <summary>The twelve cells the union covers, in address order.</summary>
    private static IEnumerable<string> Scope() =>
        Enumerable.Range(1, 8)
            .Select(static row => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"A{row}"))
            .Concat(Enumerable.Range(1, 4)
                .Select(static row => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"C{row}")));

    /// <summary>Whether §5.4 counts the cell's value at all — Text, Number and Boolean, and no more.</summary>
    private static bool Countable(CfRunResult run, string reference) =>
        ValueAt(run, reference) is CellValue.Text or CellValue.Number or CellValue.Boolean;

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
