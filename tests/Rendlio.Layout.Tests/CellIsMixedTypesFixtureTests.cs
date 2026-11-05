using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/cellis-mixed-types</c> — FS-04 §5.1's mixed-class row and its blank
/// coercions, asserted against the committed bytes as one matrix.
/// </summary>
/// <remarks>
/// One column holding every value class the section distinguishes, and fourteen rules over it —
/// four operators against a Number operand at priorities 1–4, the same four against a Text operand
/// at 11–14 and against a Boolean operand at 21–24, then <c>between</c>/<c>notBetween</c> over two
/// Numbers at 31–32. None carries <c>stopIfTrue</c>, so a cell's matched priorities are its whole
/// row of the matrix and a matched priority's tens digit says which class the comparison was made
/// in.
/// </remarks>
public sealed class CellIsMixedTypesFixtureTests
{
    /// <summary>The four operators of a class block, by their offset from its first priority.</summary>
    private const int Equal = 0;
    private const int NotEqual = 1;
    private const int LessThan = 2;
    private const int GreaterThan = 3;

    private const int Number = 1;
    private const int Text = 11;
    private const int Boolean = 21;
    private const int Between = 31;
    private const int NotBetween = 32;

    [Fact]
    public void The_sheet_states_the_same_four_operators_once_per_operand_class()
    {
        CfRunResult run = Run();

        run.Rules.ShouldAllBe(rule => rule.Type == CfRuleType.CellIs);
        run.Rules.Select(static rule => (rule.Priority, rule.Operator)).ShouldBe(
        [
            .. Classes().SelectMany(static first => new (int, CfOperator?)[]
            {
                (first + Equal, CfOperator.Equal),
                (first + NotEqual, CfOperator.NotEqual),
                (first + LessThan, CfOperator.LessThan),
                (first + GreaterThan, CfOperator.GreaterThan),
            }),
            (Between, CfOperator.Between),
            (NotBetween, CfOperator.NotBetween),
        ]);
    }

    [Fact]
    public void The_operands_are_one_of_each_class_and_the_pair_is_numeric()
    {
        // The matrix only means anything if the three single-operand blocks really do compare in
        // three different classes: a Number 1, a Text "1" and a Boolean TRUE, which a matcher
        // comparing by display text would call equal to one another.
        Run().Rules.Select(static rule => (rule.Priority, rule.Operands[0].Kind)).ShouldBe(
        [
            .. Enumerable.Range(Number, 4).Select(static priority => (priority, CfOperandKind.Number)),
            .. Enumerable.Range(Text, 4).Select(static priority => (priority, CfOperandKind.Text)),
            .. Enumerable.Range(Boolean, 4).Select(static priority => (priority, CfOperandKind.Boolean)),
            (Between, CfOperandKind.Number),
            (NotBetween, CfOperandKind.Number),
        ]);
    }

    [Fact]
    public void A_blank_cell_coerces_by_the_operands_class()
    {
        // Re-derived, and unchanged: §5.1's blank row is not what Open 1 amended. "Blank cell:
        // coerces to Number 0 when b is Number; to "" when b is Text; to FALSE when b is Boolean",
        // so A1 matches the lessThan of all three blocks — 0 < 1, "" < "1" and FALSE < TRUE — and
        // is inside the numeric `between` 0…2 because it coerces to 0 for that operand too.
        //
        // What the amendment cost this cell is its ISOLATION, not its answer. Under the fallback
        // A1 was the only cell matching three lessThans; under the ranking A3, the number 0, now
        // matches the same seven priorities, because ranking below Text and Boolean produces the
        // same two lessThans the coercion did. Nothing in this matrix separates a blank cell from a
        // Number 0 any more — it would take an `equal ""` or an `equal FALSE` rule, which are the
        // operands the coercion answers differently, and this fixture states neither. The rule
        // itself stays pinned in isolation by CfCellIsTests.A_blank_cell_coerces_by_the_operands_class,
        // which compares against exactly those. Re-cutting the fixture to carry one of them is
        // filed separately — it moves the committed bytes and so owes a fresh Excel verdict.
        Run().MatchedPriorities("A1").ShouldBe(
        [
            Number + NotEqual,
            Number + LessThan,
            Text + NotEqual,
            Text + LessThan,
            Boolean + NotEqual,
            Boolean + LessThan,
            Between,
        ]);
    }

    [Theory]
    [InlineData(
        "A2",
        "the number 1",
        new[] { Number + Equal, Text + NotEqual, Text + LessThan, Boolean + NotEqual, Boolean + LessThan, Between })]
    [InlineData(
        "A3",
        "the number 0",
        new[]
        {
            Number + NotEqual, Number + LessThan, Text + NotEqual, Text + LessThan,
            Boolean + NotEqual, Boolean + LessThan, Between,
        })]
    [InlineData(
        "A4",
        "the text \"1\"",
        new[]
        {
            Number + NotEqual, Number + GreaterThan, Text + Equal,
            Boolean + NotEqual, Boolean + LessThan, NotBetween,
        })]
    [InlineData(
        "A5",
        "the empty string",
        new[]
        {
            Number + NotEqual, Number + GreaterThan, Text + NotEqual, Text + LessThan,
            Boolean + NotEqual, Boolean + LessThan, NotBetween,
        })]
    [InlineData(
        "A6",
        "TRUE",
        new[]
        {
            Number + NotEqual, Number + GreaterThan, Text + NotEqual,
            Text + GreaterThan, Boolean + Equal, NotBetween,
        })]
    [InlineData(
        "A7",
        "FALSE",
        new[]
        {
            Number + NotEqual, Number + GreaterThan, Text + NotEqual, Text + GreaterThan,
            Boolean + NotEqual, Boolean + LessThan, NotBetween,
        })]
    public void Each_value_class_answers_its_own_class_and_ranks_against_the_others(
        string reference,
        string held,
        int[] matched)
    {
        // Re-derived against §5.1 as amended: "equal→false, notEqual→true — equality is
        // class-strict. The ordering operators are not: they rank the classes,
        // Number < Text < Boolean … and a mixed comparison returns that ranking rather than false"
        // (measured, Open 1 resolved). Every cell but A1 keeps its own class, so exactly one of the
        // three blocks answers it in its own class — and the other two now contribute an ORDERING
        // operator as well as their notEqual, whichever of lessThan / greaterThan the ranking makes
        // true. Which one it is says where the cell's class sits: A2 and A3 rank below both the
        // Text and the Boolean operand and take both lessThans, A4 and A5 sit between them and take
        // the Number greaterThan with the Boolean lessThan, and A6 and A7 outrank both and take
        // both greaterThans.
        //
        // `between`/`notBetween` are unchanged here and the reason moved: 31's operands are the
        // Numbers 0 and 2, so a Text or Boolean cell clears the lower leg by outranking it and
        // fails the upper leg for the same reason — one leg each way rather than both false. The
        // conjunction is still false, so A4…A7 still take 32 and not 31.
        Run().MatchedPriorities(reference).ShouldBe(matched, customMessage: $"{reference} holds {held}");
    }

    [Fact]
    public void An_error_cell_matches_nothing_at_all_including_the_negations()
    {
        // §5.1: "Error in cell: never matches (all operators false)". The three notEqual rules and
        // notBetween are what this is really about — every other cell in the fixture matches at
        // least two of them, and a matcher that reached the mixed-class row before the error rule
        // would light all four here.
        Run().MatchedPriorities("A8").ShouldBeEmpty();
    }

    [Fact]
    public void The_column_really_holds_every_class_the_section_distinguishes()
    {
        // The matrix is only a matrix if the eight cells are eight different things. Read off the
        // parsed model, so a fixture edit that turned the boolean into a number — or a parse that
        // folded the empty inline string into Blank — reddens here rather than silently making two
        // rows of the theory identical.
        CfRunResult run = Run();

        ValueAt(run, "A1").ShouldBeOfType<CellValue.Blank>();
        ValueAt(run, "A2").ShouldBeOfType<CellValue.Number>().Value.ShouldBe(1);
        ValueAt(run, "A3").ShouldBeOfType<CellValue.Number>().Value.ShouldBe(0);
        CfMatcher.PlainText(ValueAt(run, "A4").ShouldBeOfType<CellValue.Text>().Value).ShouldBe("1");
        CfMatcher.PlainText(ValueAt(run, "A5").ShouldBeOfType<CellValue.Text>().Value).ShouldBe(string.Empty);
        ValueAt(run, "A6").ShouldBeOfType<CellValue.Boolean>().Value.ShouldBeTrue();
        ValueAt(run, "A7").ShouldBeOfType<CellValue.Boolean>().Value.ShouldBeFalse();
        ValueAt(run, "A8").ShouldBeOfType<CellValue.Error>().Value.ShouldBe(CellError.Div0);
    }

    [Fact]
    public void Nothing_in_this_fixture_is_reported_unsupported()
    {
        CfRunResult run = Run();

        run.HasFeature(Features.F_CF_Cellis, FeatureStatus.Unsupported).ShouldBeFalse();
        run.HasFeature(Features.F_CF_CellisExpr, FeatureStatus.Unsupported).ShouldBeFalse();
        run.Warnings.ShouldBeEmpty();
    }

    private static IEnumerable<int> Classes() => [Number, Text, Boolean];

    private static CellValue ValueAt(CfRunResult run, string reference)
    {
        CellRef address = A1.Parse(reference);

        return run.Sheet.Rows
            .SingleOrDefault(row => row.Index1 == address.Row1)?.Cells
            .SingleOrDefault(cell => cell.Ref.Col1 == address.Col1)?.Value
            ?? CellValue.Blank.Instance;
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.CellIsMixedTypes);
}
