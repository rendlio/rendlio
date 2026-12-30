using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/cellis-cellref</c> — FS-04 §5.1's cell-reference operands: the Δ shift, the
/// four <c>$</c> spellings, the wrap at both sheet bounds, and the two rules about the referenced
/// cell's own value.
/// </summary>
/// <remarks>
/// <para>Each block states one rule over a small range whose top-left cell is its anchor (§5.1), so
/// that cell resolves at Δ 0 and the others are the shift itself. Every
/// block is laid out so the wrong reading is <em>visible</em>: the cells that must still match
/// under the correct rule resolve to a different value under the wrong one, rather than merely to
/// nothing.</para>
/// <para>This fixture is the one that would have been unwritable before the seam fix. With FS-01
/// §4.2's old blanket "<c>$</c> markers accepted and discarded", <c>E$2</c>, <c>$F2</c> and
/// <c>$J$2</c> all reached the model as the same bare <c>CellRef</c> as their unmarked spellings,
/// so §5.1 had nothing to hold fixed and the three absoluteness blocks below would all fail.</para>
/// </remarks>
public sealed class CellIsCellRefFixtureTests
{
    [Fact]
    public void The_sheet_states_one_cellIs_rule_per_reference_shape()
    {
        CfRunResult run = Run();

        run.Rules.Select(static rule => (rule.Priority, rule.Type, rule.Operator)).ShouldBe(
        [
            .. Enumerable.Range(1, 9).Select(static priority =>
                (priority, CfRuleType.CellIs, (CfOperator?)CfOperator.Equal)),
        ]);

        // Every one of the nine operands is a Reference — the shape §5.1 shifts. A `$` spelling
        // that failed the A1 grammar would arrive as an Expression instead and W2501 would fire.
        run.Rules.SelectMany(static rule => rule.Operands)
            .Select(static operand => operand.Kind)
            .Distinct()
            .ShouldBe([CfOperandKind.Reference]);
        run.Count(CfWarnings.OperandNotLiteralOrCellRef).ShouldBe(0);
    }

    [Fact]
    public void The_parse_keeps_each_operands_own_dollar_markers()
    {
        // FS-04 §2's two flags, read off the committed bytes: `C2`, `E$2`, `$F2`, `$J$2` and the
        // five unmarked wrap/blank/error operands. Asserted before any evaluation, because a
        // matcher can only hold a part fixed if the parse told it which part carries a marker.
        Run().Rules
            .SelectMany(static rule => rule.Operands)
            .Select(static operand => (operand.ColAbsolute, operand.RowAbsolute))
            .ShouldBe(
            [
                (false, false),   // C2
                (false, true),    // E$2
                (true, false),    // $F2
                (true, true),     // $J$2
                (false, false),   // XFD1
                (false, false),   // S2
                (false, false),   // U2
                (false, false),   // A1, backwards sqref
                (false, false),   // A1, backwards sqref control
            ]);
    }

    [Theory]
    [InlineData("B2", true, "C2 holds 10 and B2 holds 10")]
    [InlineData("B3", false, "the operand shifted to C3, which holds 99")]
    [InlineData("B4", true, "the operand shifted to C4, which holds 30")]
    public void A_relative_operand_resolves_per_evaluated_cell(string reference, bool matched, string why)
    {
        // §5.1: "Δr = C.row − anchor.row … Relative row/column parts shift by Δ". The anchor is
        // B2, so B3 compares against C3 and B4 against C4 — a matcher that resolved the operand
        // once for the whole rule would answer C2's 10 for all three and match only B2.
        Run().MatchedPriorities(reference).ShouldBe(matched ? [1] : [], customMessage: why);
    }

    [Theory]
    [InlineData("D2", true, "E$2 at Δ0 is E2, which holds 5")]
    [InlineData("D3", true, "the $ holds the row at 2, so the operand is still E2")]
    [InlineData("D4", false, "still E2's 5, and D4 holds 6")]
    public void An_absolute_row_does_not_shift(string reference, bool matched, string why)
    {
        // "absolute (`$`) parts do not [shift]". D3 is the discriminator: with the row shifted it
        // would resolve to an empty E3 — Number 0 by §5.1 — and stop matching.
        Run().MatchedPriorities(reference).ShouldBe(matched ? [2] : [], customMessage: why);
    }

    [Theory]
    [InlineData("H2", true, "$F2 at Δ0 is F2, which holds 1")]
    [InlineData("I2", true, "the $ holds the column at F, so the operand is still F2")]
    public void An_absolute_column_does_not_shift(string reference, bool matched, string why)
    {
        // I2 is the discriminator: with the column shifted it would resolve to G2, which holds 2
        // against I2's 1.
        Run().MatchedPriorities(reference).ShouldBe(matched ? [3] : [], customMessage: why);
    }

    [Theory]
    [InlineData("K2")]
    [InlineData("K3")]
    [InlineData("L2")]
    [InlineData("L3")]
    public void A_fully_absolute_operand_is_the_same_cell_for_every_evaluated_cell(string reference)
    {
        // $J$2 holds 4 and all four cells hold 4. K3 is the discriminator: with the row shifted it
        // would resolve to an empty J3.
        Run().MatchedPriorities(reference).ShouldBe([4], customMessage: reference);
    }

    [Theory]
    [InlineData("P1", "XFD1, which holds 333")]
    [InlineData("Q1", "one column past the last, which wraps to A1 and holds 444")]
    public void A_shifted_column_wraps_at_the_last_column_of_the_sheet(string reference, string why)
    {
        // §5.1: "col' = ((col−1+Δc) mod 16384) + 1". Without the wrap Q1's operand addresses column
        // 16 385, which no sheet holds, so it would read as blank → Number 0 and stop matching.
        Run().MatchedPriorities(reference).ShouldBe([5], customMessage: why);
    }

    [Theory]
    [InlineData("V1", "the anchor, although it is stated second: A1 holds 444 and V1 holds 333")]
    [InlineData("W1", "one column right of the anchor: B1 is empty and W1 holds 444")]
    [InlineData("X1", "the anchor: A1 holds 444 and X1 holds 0")]
    [InlineData("Y1", "one column right of the anchor: B1 is empty and Y1 holds 444")]
    public void Ranges_written_backwards_are_anchored_at_their_common_corner(string reference, string why)
    {
        // Excel 16.0.20625 paints none of the four. Counted from the first range, W1, V1 and Y1
        // would match: A1's 444 for the two that hold it, and XFD1's 333 one column to the left.
        Run().MatchedPriorities(reference).ShouldBeEmpty(customMessage: why);
    }

    [Fact]
    public void The_backwards_sqrefs_really_are_backwards_in_the_parsed_model()
    {
        // Otherwise the theory above would say nothing about the order. Read off the parsed rules
        // rather than the generator: a reader that sorted the list would quietly delete the case.
        foreach (int priority in new[] { 8, 9 })
        {
            IReadOnlyList<CellRange> ranges = Run().Rules.Single(rule => rule.Priority == priority).Ranges;

            ranges.Count.ShouldBe(2, "the block states two ranges");
            ranges[0].From.Col1.ShouldBeGreaterThan(ranges[1].From.Col1, "the FIRST range is to the right");
        }
    }

    [Fact]
    public void The_column_wrap_target_really_is_at_the_sheets_last_column()
    {
        // Otherwise the theory above would pass over an ordinary shift. The address is read off
        // the parsed sheet rather than off the generator, which this project cannot see.
        Run().Sheet.Rows.SelectMany(static row => row.Cells)
            .Select(static cell => cell.Ref.Col1)
            .ShouldContain(CellRef.MaxColumn);
    }

    [Theory]
    [InlineData("B1", 1, "A1048576, which holds 111")]
    [InlineData("B2", 1, "one row past the last, which wraps to A1 and holds 222")]
    [InlineData("C1", 2, "the control's own Δ 0, also A1048576")]
    public void A_shifted_row_wraps_at_the_last_row_of_the_sheet(string reference, int priority, string why)
    {
        // §5.1: "row' = ((row−1+Δr) mod 1048576) + 1", in the fixture's second workbook — FS-12
        // §5's used-range cap forbids a sheet holding both a cell at XFD and a cell at row
        // 1 048 576, so the two wraps cannot share one.
        RowWrap().MatchedPriorities(reference).ShouldBe([priority], customMessage: why);
    }

    [Theory]
    [InlineData("D2", "the anchor, although it is stated second: E1 holds 555 and D2 holds 777")]
    [InlineData("D3", "one row below the anchor: E2 is empty and D3 holds 555")]
    [InlineData("F2", "the anchor: E1 holds 555 and F2 holds 0")]
    [InlineData("F3", "one row below the anchor: E2 is empty and F3 holds 555")]
    public void Rows_written_backwards_are_anchored_at_their_common_corner(string reference, string why)
    {
        // The row half of the same measurement: Excel paints none of the four, and counting from the
        // first range would match D3, D2 and F3.
        RowWrap().MatchedPriorities(reference).ShouldBeEmpty(customMessage: why);
    }

    [Fact]
    public void C2_is_the_control_that_would_match_only_without_the_wrap()
    {
        // C2 holds 0, which is what an unwrapped operand — addressing row 1 048 577, which no
        // sheet holds — would resolve to under §5.1's "Blank → Number 0". So this cell matching is
        // the signature of the wrap being absent, and it must not match.
        CfRunResult run = RowWrap();

        run.MatchedPriorities("C2").ShouldBeEmpty();
        run.Sheet.Rows.Select(static row => row.Index1).ShouldContain(CellRef.MaxRow);
    }

    [Theory]
    [InlineData("R2", true, "S2 is empty, so the operand is Number 0 and R2 holds 0")]
    [InlineData("R3", false, "S3 is empty too, and R3 holds 1")]
    public void A_blank_referenced_cell_is_the_number_zero(string reference, bool matched, string why)
    {
        // §5.1: "Blank → Number 0" — flat, unlike a blank *cell*, which coerces by the operand's
        // class. R3 is what stops "everything matches" passing for the rule.
        Run().MatchedPriorities(reference).ShouldBe(matched ? [6] : [], customMessage: why);
    }

    [Theory]
    [InlineData("T2", false, "U2 holds #DIV/0!, so the rule does not match T2")]
    [InlineData("T3", true, "one row down the operand is U3, an ordinary 1")]
    public void An_error_referenced_cell_stops_the_rule_matching_that_cell(
        string reference,
        bool matched,
        string why)
    {
        // §5.1: "Error → rule does not match C". Both cells hold 1 and both run the same rule, so
        // the only difference between them is what their operand resolved to — which is what makes
        // this a statement about the error rather than about the cell.
        Run().MatchedPriorities(reference).ShouldBe(matched ? [7] : [], customMessage: why);
    }

    [Fact]
    public void The_error_reference_is_an_error_in_the_model_and_not_a_parse_casualty()
    {
        CfRunResult run = Run();

        run.Sheet.Rows.Single(static row => row.Index1 == 2).Cells
            .Single(static cell => cell.Ref.Col1 == 21).Value
            .ShouldBeOfType<CellValue.Error>().Value.ShouldBe(CellError.Div0);
    }

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData(CfFixtureNames.CellIsRowWrapFile)]
    public void Nothing_in_either_workbook_is_reported_unsupported(string file)
    {
        // Every rule here is inside §5.1's grammar, so the whole fixture is the section working
        // and the report has nothing to say about it. An operand that failed the A1 grammar would
        // land on F-CF-cellis-expr instead of being shifted.
        CfRunResult run = CfRun.Of(CfFixtureNames.CellIsCellRef, file: file);

        run.HasFeature(Features.F_CF_Cellis, FeatureStatus.Unsupported).ShouldBeFalse();
        run.HasFeature(Features.F_CF_CellisExpr, FeatureStatus.Unsupported).ShouldBeFalse();
        run.Warnings.ShouldBeEmpty();
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.CellIsCellRef);

    private static CfRunResult RowWrap() =>
        CfRun.Of(CfFixtureNames.CellIsCellRef, file: CfFixtureNames.CellIsRowWrapFile);
}
