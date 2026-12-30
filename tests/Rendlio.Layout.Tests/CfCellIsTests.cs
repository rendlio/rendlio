using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.1 as a unit: the Δ shift and its wrap, the comparison table, the blank coercions, and
/// the two whole-rule refusals.
/// </summary>
/// <remarks>
/// The fixtures (<c>CF/cellis-operators</c>, <c>CF/cellis-cellref</c>,
/// <c>CF/cellis-mixed-types</c>) assert the same section through the real FS-01 parse front, which
/// is what makes them evidence about a workbook. These tests reach the cases a workbook cannot
/// cheaply carry — the wrap at row 1 048 576 and column XFD, IEEE-754's unordered NaN, and the
/// shapes FS-04 Open 16 leaves unmeasured, which are deliberately absent from the fixtures.
/// </remarks>
public sealed class CfCellIsTests
{
    // The rule's own range: A1:D4, so the anchor is A1 and Δ is the evaluated cell's own offset.
    private static readonly CellRange Anchor = new(new CellRef(1, 1), new CellRef(4, 4));

    [Fact]
    public void A_relative_operand_reference_shifts_by_the_cells_delta_from_the_anchor()
    {
        // §5.1: "Δr = C.row − anchor.row, Δc = C.col − anchor.col. Relative row/column parts shift
        // by Δ". Anchor A1, operand B7, evaluated at C3 → Δ(2, 2) → D9.
        CfCellIs.Shift(Reference(7, 2), new CellRef(1, 1), new CellRef(3, 3))
            .ShouldBe(new CellRef(9, 4));
    }

    [Theory]
    [InlineData(false, false, 9, 4)]
    [InlineData(true, false, 9, 2)]
    [InlineData(false, true, 7, 4)]
    [InlineData(true, true, 7, 2)]
    public void An_absolute_part_does_not_shift(bool colAbsolute, bool rowAbsolute, int row, int column)
    {
        // "absolute (`$`) parts do not [shift]" — the four spellings of B7 the operand grammar
        // admits, all four at the same Δ(2, 2), so the only thing that can move a part is its own
        // marker. This is the whole reason FS-04 §2 gained the two flags and FS-01 §4.2 was
        // amended: with the markers discarded, all four rows here would read `9, 4`.
        CfCellIs.Shift(Reference(7, 2, colAbsolute, rowAbsolute), new CellRef(1, 1), new CellRef(3, 3))
            .ShouldBe(new CellRef(row, column));
    }

    [Theory]

    // "row' = ((row−1+Δr) mod 1048576) + 1" — the last row plus one is the first.
    [InlineData(CellRef.MaxRow, 1, 1, 1)]
    [InlineData(CellRef.MaxRow, 1, 2, 2)]

    // "(mod result non-negative)": one above the first row is the last, which C#'s own % would
    // otherwise answer as row 0.
    [InlineData(1, 1, -1, CellRef.MaxRow)]
    [InlineData(2, 1, -2, CellRef.MaxRow)]
    [InlineData(1, 1, -CellRef.MaxRow, 1)]
    [InlineData(1, 1, CellRef.MaxRow, 1)]
    public void A_shifted_row_wraps_modulo_the_sheet_bound(int from, int anchorRow, int delta, int expected)
    {
        CfCellIs.Shift(Reference(from, 1), new CellRef(anchorRow, 1), new CellRef(anchorRow + delta, 1))
            .Row1.ShouldBe(expected);
    }

    [Theory]

    // "col' = ((col−1+Δc) mod 16384) + 1" — XFD plus one is A.
    [InlineData(CellRef.MaxColumn, 1, 1, 1)]
    [InlineData(1, 1, -1, CellRef.MaxColumn)]
    [InlineData(1, 1, -CellRef.MaxColumn, 1)]
    [InlineData(3, 1, CellRef.MaxColumn - 2, 1)]
    public void A_shifted_column_wraps_modulo_the_sheet_bound(int from, int anchorCol, int delta, int expected)
    {
        CfCellIs.Shift(Reference(1, from), new CellRef(1, anchorCol), new CellRef(1, anchorCol + delta))
            .Col1.ShouldBe(expected);
    }

    [Fact]
    public void A_shift_of_an_operand_carrying_no_address_is_refused()
    {
        // Shift is internal and its callers only reach it on a Reference operand, so this is the
        // contract rather than a reachable path — stated because the alternative is a
        // NullReferenceException from a struct unwrap.
        Should.Throw<ArgumentException>(
            static () => CfCellIs.Shift(Number(1), new CellRef(1, 1), new CellRef(1, 1)));
        Should.Throw<ArgumentNullException>(
            static () => CfCellIs.Shift(null!, new CellRef(1, 1), new CellRef(1, 1)));
    }

    [Theory]
    [InlineData(CfOperator.LessThan, false)]
    [InlineData(CfOperator.LessThanOrEqual, true)]
    [InlineData(CfOperator.Equal, true)]
    [InlineData(CfOperator.NotEqual, false)]
    [InlineData(CfOperator.GreaterThanOrEqual, true)]
    [InlineData(CfOperator.GreaterThan, false)]
    public void The_six_single_operand_operators_compare_numbers_by_IEEE_754(CfOperator op, bool expected)
    {
        // 5 against 5 answers every one of the six at once, which is what makes an operator wired
        // to its neighbour visible rather than half-visible.
        Match(Rule(op, Number(5)), new CellValue.Number(5)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(4, CfOperator.LessThan, true)]
    [InlineData(6, CfOperator.LessThan, false)]
    [InlineData(4, CfOperator.GreaterThan, false)]
    [InlineData(6, CfOperator.GreaterThan, true)]
    [InlineData(4, CfOperator.NotEqual, true)]
    [InlineData(6, CfOperator.Equal, false)]
    public void The_ordering_operators_answer_on_either_side_of_the_operand(
        double cell,
        CfOperator op,
        bool expected)
    {
        Match(Rule(op, Number(5)), new CellValue.Number(cell)).ShouldBe(expected);
    }

    /// <summary>
    /// What Excel 16.0.20625 paints for a cell whose last bits differ from the operand: it reads
    /// fifteen digits of both.
    /// </summary>
    [Theory]
    [InlineData(CfOperator.Equal, 0.3, 0.30000000000000004, true)]
    [InlineData(CfOperator.NotEqual, 0.3, 0.30000000000000004, false)]
    [InlineData(CfOperator.GreaterThan, 0.3, 0.30000000000000004, false)]
    [InlineData(CfOperator.LessThanOrEqual, 0.3, 0.30000000000000004, true)]
    [InlineData(CfOperator.Equal, 0.30000000000000004, 0.3, true)]
    [InlineData(CfOperator.GreaterThanOrEqual, 2.35, 2.3499999999999996, true)]
    [InlineData(CfOperator.LessThan, 2.35, 2.3499999999999996, false)]
    [InlineData(CfOperator.GreaterThan, 1, 1.0000000000000002, false)]
    [InlineData(CfOperator.Equal, 46385, 46385.00000000001, true)]
    [InlineData(CfOperator.Equal, 0.3, 0.30000000000001, false)]
    [InlineData(CfOperator.GreaterThan, 0.3, 0.30000000000001, true)]
    [InlineData(CfOperator.Equal, 0, 1e-300, false)]
    [InlineData(CfOperator.Equal, -0.3, -0.30000000000000004, true)]
    public void Two_numbers_are_compared_over_fifteen_digits(
        CfOperator op, double operand, double cell, bool expected) =>
        Match(Rule(op, Number(operand)), new CellValue.Number(cell)).ShouldBe(expected);

    [Theory]
    [InlineData(CfOperator.LessThan, false)]
    [InlineData(CfOperator.LessThanOrEqual, false)]
    [InlineData(CfOperator.Equal, false)]
    [InlineData(CfOperator.NotEqual, true)]
    [InlineData(CfOperator.GreaterThanOrEqual, false)]
    [InlineData(CfOperator.GreaterThan, false)]
    public void A_NaN_cell_is_unordered_against_every_number(CfOperator op, bool expected)
    {
        // IEEE-754 leaves NaN unordered against everything including itself, so only notEqual is
        // true — which double.CompareTo does not reproduce (it orders NaN below −∞ and calls it
        // equal to itself), and FS-01 §4.3's invariant round-trip parse admits the spelling.
        Match(Rule(op, Number(double.NaN)), new CellValue.Number(double.NaN)).ShouldBe(expected);
        Match(Rule(op, Number(1)), new CellValue.Number(double.NaN)).ShouldBe(expected);
    }

    [Theory]
    [InlineData("abc", CfOperator.Equal, true)]
    [InlineData("ABC", CfOperator.Equal, true)]
    [InlineData("AbC", CfOperator.NotEqual, false)]
    [InlineData("abd", CfOperator.GreaterThan, true)]
    [InlineData("abb", CfOperator.LessThan, true)]
    public void Text_compares_ordinally_through_the_modules_one_fold(
        string cell,
        CfOperator op,
        bool expected)
    {
        // §5.1: "ordinal comparison of the two strings after Unicode simple case folding
        // (culture-invariant)" — CfTextFold, the same primitive §5.2 and §5.4 use. A second fold
        // here is what OPEN-12's measurement exists to make impossible.
        Match(Rule(op, Text("abc")), Value(cell)).ShouldBe(expected);
    }

    [Fact]
    public void A_cells_runs_are_one_string_to_the_comparison()
    {
        // FS-01 §5 lets formatting split a cell's text into runs; §5.1 compares "the two strings"
        // and knows nothing about them, so where a producer broke a run cannot change a match.
        var split = new CellValue.Text(new RichText([new RichRun("ab", null), new RichRun("c", null)]));

        Match(Rule(CfOperator.Equal, Text("abc")), split).ShouldBeTrue();
    }

    [Theory]
    [InlineData(false, false, CfOperator.Equal, true)]
    [InlineData(true, true, CfOperator.Equal, true)]
    [InlineData(false, true, CfOperator.LessThan, true)]
    [InlineData(true, false, CfOperator.GreaterThan, true)]
    [InlineData(false, true, CfOperator.GreaterThanOrEqual, false)]
    public void Booleans_order_FALSE_below_TRUE(bool cell, bool operand, CfOperator op, bool expected)
    {
        // §5.1: "Boolean vs Boolean: FALSE(0) < TRUE(1)".
        Match(Rule(op, Boolean(operand)), new CellValue.Boolean(cell)).ShouldBe(expected);
    }

    [Fact]
    public void A_blank_cell_coerces_by_the_operands_class()
    {
        // §5.1: "Blank cell: coerces to Number 0 when b is Number; to "" when b is Text; to FALSE
        // when b is Boolean". Three operands, one cell, three different answers to `equal`.
        CellValue blank = CellValue.Blank.Instance;

        Match(Rule(CfOperator.Equal, Number(0)), blank).ShouldBeTrue();
        Match(Rule(CfOperator.Equal, Number(1)), blank).ShouldBeFalse();
        Match(Rule(CfOperator.Equal, Text(string.Empty)), blank).ShouldBeTrue();
        Match(Rule(CfOperator.Equal, Text("x")), blank).ShouldBeFalse();
        Match(Rule(CfOperator.Equal, Boolean(false)), blank).ShouldBeTrue();
        Match(Rule(CfOperator.Equal, Boolean(true)), blank).ShouldBeFalse();

        // And it is a coercion, not a special case: the ordering operators see the coerced value.
        Match(Rule(CfOperator.LessThan, Number(1)), blank).ShouldBeTrue();
        Match(Rule(CfOperator.LessThan, Boolean(true)), blank).ShouldBeTrue();
    }

    [Theory]
    [InlineData(CfOperator.LessThan)]
    [InlineData(CfOperator.LessThanOrEqual)]
    [InlineData(CfOperator.Equal)]
    [InlineData(CfOperator.NotEqual)]
    [InlineData(CfOperator.GreaterThanOrEqual)]
    [InlineData(CfOperator.GreaterThan)]
    public void An_error_cell_matches_no_operator(CfOperator op)
    {
        // §5.1: "Error in cell: never matches (all operators false)" — notEqual included, which is
        // the one a reader of the mixed-class row would expect to be true.
        foreach (CellError kind in new[] { CellError.Div0, CellError.NA, CellError.Ref })
        {
            Match(Rule(op, Number(1)), new CellValue.Error(kind)).ShouldBeFalse(kind.ToString());
        }
    }

    [Fact]
    public void An_error_cell_matches_neither_between_nor_notBetween()
    {
        // The same rule, and the case the sentence above is really about: notBetween is a negation
        // of between everywhere except here, where "all operators false" wins over it.
        var error = new CellValue.Error(CellError.Div0);

        Match(Rule(CfOperator.Between, Number(0), Number(9)), error).ShouldBeFalse();
        Match(Rule(CfOperator.NotBetween, Number(0), Number(9)), error).ShouldBeFalse();
    }

    [Theory]
    [InlineData(CfOperator.Equal, false, false)]
    [InlineData(CfOperator.NotEqual, true, true)]
    [InlineData(CfOperator.LessThan, true, false)]
    [InlineData(CfOperator.LessThanOrEqual, true, false)]
    [InlineData(CfOperator.GreaterThanOrEqual, false, true)]
    [InlineData(CfOperator.GreaterThan, false, true)]
    public void Mixed_classes_rank_Number_below_Text_below_Boolean(
        CfOperator op,
        bool whenTheCellRanksLower,
        bool whenTheCellRanksHigher)
    {
        // §5.1: "equal→false, notEqual→true — equality is class-strict. The ordering operators are
        // not: they rank the classes, Number < Text < Boolean … and a mixed comparison returns that
        // ranking rather than false" (measured, Open 1 resolved; the fallback this replaces —
        // "all ordering operators→false" — is wrong on eight of the probe's 35 readings).
        //
        // Flipped, and the theory's SHAPE moved with the data: the four ordering rows here all read
        // `false` before, in both directions, so one expectation column was enough. It no longer is,
        // because the answer turns on the DIRECTION of the pair. The two columns are each other's
        // mirror for the four ordering operators and identical for the two equality ones, which is
        // exactly the split the amended bullet draws.
        //
        // All three pairs of classes, both ways round, so the total order is asserted rather than
        // sampled: N<T, N<B and T<B. The three values are also chosen so that a matcher comparing
        // by display text would call each pair equal.
        (CellValue Cell, CfOperand Operand)[] cellRanksLower =
        [
            (new CellValue.Number(1), Text("1")),
            (new CellValue.Number(1), Boolean(true)),
            (Value("TRUE"), Boolean(true)),
        ];

        (CellValue Cell, CfOperand Operand)[] cellRanksHigher =
        [
            (Value("1"), Number(1)),
            (new CellValue.Boolean(true), Number(1)),
            (new CellValue.Boolean(true), Text("TRUE")),
        ];

        foreach ((CellValue cell, CfOperand operand) in cellRanksLower)
        {
            Match(Rule(op, operand), cell).ShouldBe(whenTheCellRanksLower, $"{cell} vs {operand.Kind}");
        }

        foreach ((CellValue cell, CfOperand operand) in cellRanksHigher)
        {
            Match(Rule(op, operand), cell).ShouldBe(whenTheCellRanksHigher, $"{cell} vs {operand.Kind}");
        }
    }

    [Fact]
    public void Between_over_a_mixed_pair_answers_from_the_ranking_and_not_from_a_refusal()
    {
        // Re-derived, not flipped — and the trap of this whole amendment. `between "a" … "z"` over
        // the number 1 is still false, because Number ranks BELOW Text and so the `≥ "a"` leg
        // fails; notBetween is still true. The two assertions below are the same as they were
        // under "all ordering operators→false", and for an entirely different reason.
        Match(Rule(CfOperator.Between, Text("a"), Text("z")), new CellValue.Number(1)).ShouldBeFalse();
        Match(Rule(CfOperator.NotBetween, Text("a"), Text("z")), new CellValue.Number(1)).ShouldBeTrue();

        // Which is why the pair below is here: it is the probe's own discriminator (column G of
        // the unpublished oracle-probe record FS-04-open-1-8 §3 — `between 0, "z"`, the one rule whose
        // operands straddle the class boundary). The number 1 clears a Number lower bound and,
        // ranking below Text, clears the Text upper bound too — so a mixed pair matches here. The
        // old rule answered false for both pairs and could not tell them apart; §5.1's does.
        Match(Rule(CfOperator.Between, Number(0), Text("z")), new CellValue.Number(1)).ShouldBeTrue();
        Match(Rule(CfOperator.NotBetween, Number(0), Text("z")), new CellValue.Number(1)).ShouldBeFalse();

        // And the Boolean end of the same column: TRUE outranks the Text upper bound, so it fails
        // the `≤ "z"` leg where the number cleared it.
        Match(Rule(CfOperator.Between, Number(0), Text("z")), new CellValue.Boolean(true)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Between_is_inclusive_at_both_bounds(double cell, bool expected)
    {
        // §5.1: "matches when a ≥ op1 AND a ≤ op2".
        Match(Rule(CfOperator.Between, Number(1), Number(5)), new CellValue.Number(cell)).ShouldBe(expected);
        Match(Rule(CfOperator.NotBetween, Number(1), Number(5)), new CellValue.Number(cell))
            .ShouldBe(!expected);
    }

    /// <summary>
    /// The bounds are read to fifteen digits too, in either order. Read off Excel 16.0.20625 on
    /// 2026-12-30, <c>between</c> and <c>notBetween</c> each.
    /// </summary>
    [Theory]
    [InlineData(0.1, 0.3, 0.30000000000000004, true)]
    [InlineData(0.1, 0.3, 0.30000000000001, false)]
    [InlineData(0.1, 0.3, 0.09999999999999999, true)]
    [InlineData(0.3, 0.1, 0.30000000000000004, true)]
    [InlineData(0.3, 0.1, 0.30000000000001, false)]
    [InlineData(0.3, 0.5, 0.29999999999999993, true)]
    [InlineData(2.35, 3, 2.3499999999999996, true)]
    [InlineData(0, 1, 1.0000000000000002, true)]
    [InlineData(-0.3, 0.05, -0.30000000000000004, true)]
    [InlineData(0.30000000000000004, 0.30000000000000004, 0.3, true)]
    public void The_bounds_of_between_are_compared_over_fifteen_digits(
        double from, double to, double cell, bool expected)
    {
        Match(Rule(CfOperator.Between, Number(from), Number(to)), new CellValue.Number(cell)).ShouldBe(expected);
        Match(Rule(CfOperator.NotBetween, Number(from), Number(to)), new CellValue.Number(cell))
            .ShouldBe(!expected);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Reversed_between_bounds_are_normalised(double cell, bool expected)
    {
        // Flipped. §5.1: "matches when a ≥ min(op1, op2) AND a ≤ max(op1, op2) — Excel normalises
        // a reversed pair, so `between 5, 1` is `between 1, 5`" (measured, Open 2 resolved;
        // evidence the unpublished oracle-probe record FS-04-open-1-8 §4). The predecessor of this
        // test pinned the opposite — "no operand swap", the documented fallback of the open row —
        // and said in its own comment that Open 2's probe would have to delete its assertion to
        // replace it. This is that deletion.
        //
        // All seven values 0…6, which is the probe's own grid: the reversed rule highlighted 1…5
        // and left 0 and 6 alone, cell-for-cell identical to its correctly-ordered control.
        Match(Rule(CfOperator.Between, Number(5), Number(1)), new CellValue.Number(cell)).ShouldBe(expected);
        Match(Rule(CfOperator.NotBetween, Number(5), Number(1)), new CellValue.Number(cell))
            .ShouldBe(!expected);

        // The control is what made the reading a measurement rather than two readings agreeing by
        // accident: "nothing highlighted" was both the old rule's answer for the reversed pair and
        // what a rule Excel declined to evaluate produces, so only a column whose highlights are
        // not in doubt separates them. Here it is the assertion that the two spellings agree.
        Match(Rule(CfOperator.Between, Number(1), Number(5)), new CellValue.Number(cell)).ShouldBe(expected);
        Match(Rule(CfOperator.NotBetween, Number(1), Number(5)), new CellValue.Number(cell))
            .ShouldBe(!expected);
    }

    [Fact]
    public void A_reversed_mixed_class_between_pair_normalises_under_the_class_ranking()
    {
        // §5.1: "where the two operands are of different classes, min/max are taken under the same
        // ranking as the bullet above". So `between "z", 0` is `between 0, "z"` — Number ranks
        // below Text — and answers exactly as the straight spelling does, blank coercion included:
        // the lower leg takes the Number bound's class and the upper leg the Text bound's.
        //
        // NOT measured, and the FS says so: Open 2's residual records that the probe used numeric
        // data and numeric operands only, and that "whether normalisation runs before or after
        // Open 1's class ranking is not measured". This pins §5.1's stated composition of two
        // measured rules, so a later probe that finds Excel doing it the other way round has one
        // place to come and one assertion to delete.
        CellValue[] values = [new CellValue.Number(1), Value("1"), CellValue.Blank.Instance];

        foreach (CellValue value in values)
        {
            Match(Rule(CfOperator.Between, Text("z"), Number(0)), value)
                .ShouldBe(Match(Rule(CfOperator.Between, Number(0), Text("z")), value), value.ToString());
        }

        // …and it is the ranking doing it, not a swap that happens to be harmless: read in the
        // order written, `"z" … 0` excludes the number 1 at its lower leg. Normalised, it admits it.
        Match(Rule(CfOperator.Between, Text("z"), Number(0)), new CellValue.Number(1)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_non_finite_bound_is_left_where_it_was_written(bool nanFirst)
    {
        // IEEE-754 leaves NaN unordered, so the normalisation's own `>` is false and the pair
        // stands as written — which costs nothing, because both legs are false against a NaN bound
        // at either end. `between` is false and `notBetween` true whichever end carries it, and 3
        // is inside 1…5 so neither answer can be coming from the finite bound.
        CfOperand nan = Number(double.NaN);
        CfOperand finite = Number(nanFirst ? 5 : 1);
        CfOperand[] operands = nanFirst ? [nan, finite] : [finite, nan];

        Match(Rule(CfOperator.Between, operands), new CellValue.Number(3)).ShouldBeFalse();
        Match(Rule(CfOperator.NotBetween, operands), new CellValue.Number(3)).ShouldBeTrue();
    }

    [Fact]
    public void A_cell_reference_operand_takes_the_referenced_cells_cached_value()
    {
        // §5.1: "The operand value is the referenced cell's cached value". Anchor A1, operand C1,
        // evaluated at A1 (Δ 0) → C1 holds 7.
        CfSheetValues values = Values(("C1", new CellValue.Number(7)));
        CfRule rule = Rule(CfOperator.Equal, Reference(1, 3));

        CfCellIs.Matches(rule, new CellValue.Number(7), new CellRef(1, 1), values).ShouldBeTrue();
        CfCellIs.Matches(rule, new CellValue.Number(8), new CellRef(1, 1), values).ShouldBeFalse();
    }

    [Fact]
    public void A_cell_reference_operand_resolves_per_evaluated_cell()
    {
        // The Δ shift end to end: one rule over A1:D4 whose operand is the relative C1, so the
        // cell in row 2 compares against C2 and the cell in row 3 against C3.
        CfSheetValues values = Values(
            ("C1", new CellValue.Number(10)),
            ("C2", new CellValue.Number(20)),
            ("C3", new CellValue.Number(30)));
        CfRule rule = Rule(CfOperator.Equal, Reference(1, 3));

        CfCellIs.Matches(rule, new CellValue.Number(20), new CellRef(2, 1), values).ShouldBeTrue();
        CfCellIs.Matches(rule, new CellValue.Number(10), new CellRef(2, 1), values).ShouldBeFalse();
        CfCellIs.Matches(rule, new CellValue.Number(30), new CellRef(3, 1), values).ShouldBeTrue();
    }

    [Fact]
    public void An_absolute_operand_reference_reads_the_same_cell_for_every_evaluated_cell()
    {
        CfSheetValues values = Values(
            ("C1", new CellValue.Number(10)),
            ("C2", new CellValue.Number(20)));
        CfRule rule = Rule(CfOperator.Equal, Reference(1, 3, colAbsolute: true, rowAbsolute: true));

        foreach (int row in new[] { 1, 2, 3, 4 })
        {
            CfCellIs.Matches(rule, new CellValue.Number(10), new CellRef(row, 1), values)
                .ShouldBeTrue(row.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void A_blank_referenced_cell_is_the_number_zero()
    {
        // §5.1: "Blank → Number 0". Flat, unlike a blank *cell*, which coerces by the operand's
        // class — the section states the two separately.
        CfSheetValues values = Values(("C1", new CellValue.Number(1)));
        CfRule rule = Rule(CfOperator.Equal, Reference(9, 3));

        CfCellIs.Matches(rule, new CellValue.Number(0), new CellRef(1, 1), values).ShouldBeTrue();
        CfCellIs.Matches(rule, Value(string.Empty), new CellRef(1, 1), values).ShouldBeFalse();
    }

    [Theory]
    [InlineData(CfOperator.Equal)]
    [InlineData(CfOperator.NotEqual)]
    [InlineData(CfOperator.LessThan)]
    [InlineData(CfOperator.GreaterThan)]
    public void An_error_referenced_cell_stops_the_rule_matching(CfOperator op)
    {
        // §5.1: "Error → rule does not match C" — the operand side of the same sentence the cell
        // side gets, and notEqual is false here too.
        CfSheetValues values = Values(("C1", new CellValue.Error(CellError.Ref)));
        CfRule rule = Rule(op, Reference(1, 3));

        CfCellIs.Matches(rule, new CellValue.Number(1), new CellRef(1, 1), values).ShouldBeFalse();
    }

    [Theory]
    [InlineData(CfOperator.Between, 0)]
    [InlineData(CfOperator.NotBetween, 0)]
    [InlineData(CfOperator.Between, 1)]
    [InlineData(CfOperator.NotBetween, 1)]
    public void An_error_referenced_bound_stops_the_rule_matching_including_notBetween(
        CfOperator op,
        int errorAt)
    {
        // §5.1 says "Error → rule does not match C" — about the RULE, not about the leg the
        // operand sits in. So an error-valued bound refuses `notBetween` too, and it refuses it
        // whichever of the two bounds carries the error. Resolving the bounds lazily and letting a
        // failed leg fall into the comparison would make this come back true by negation, which is
        // the opposite of what the section says; both are resolved before either is compared.
        // C1 holds the error and is the bound in both arrangements; the other bound is a literal
        // chosen so that 5 is *inside* the pair on the sound reading — 0…5 and 5…9 both contain it
        // — which is what stops `between` passing for the wrong reason and makes `notBetween`'s
        // answer turn on the error alone.
        CfSheetValues values = Values(("C1", new CellValue.Error(CellError.Ref)));
        CfOperand bound = Reference(1, 3);
        CfRule rule = errorAt == 0 ? Rule(op, bound, Number(9)) : Rule(op, Number(0), bound);

        CfCellIs.Matches(rule, new CellValue.Number(5), new CellRef(1, 1), values).ShouldBeFalse();
    }

    [Fact]
    public void A_sound_pair_of_referenced_bounds_still_answers_both_ways()
    {
        // The control for the theory above: with neither bound in error the pair behaves normally,
        // so the refusal there is the error's doing and not "a referenced bound never matches".
        CfSheetValues values = Values(("C1", new CellValue.Number(1)), ("C2", new CellValue.Number(9)));
        CfOperand low = Reference(1, 3);
        CfOperand high = Reference(2, 3);

        CfCellIs.Matches(Rule(CfOperator.Between, low, high), new CellValue.Number(5), new CellRef(1, 1), values)
            .ShouldBeTrue();
        CfCellIs.Matches(Rule(CfOperator.NotBetween, low, high), new CellValue.Number(5), new CellRef(1, 1), values)
            .ShouldBeFalse();
        CfCellIs.Matches(Rule(CfOperator.NotBetween, low, high), new CellValue.Number(99), new CellRef(1, 1), values)
            .ShouldBeTrue();
    }

    [Fact]
    public void A_text_or_boolean_referenced_cell_keeps_its_own_class()
    {
        CfSheetValues values = Values(
            ("C1", Value("abc")),
            ("C2", new CellValue.Boolean(true)));

        CfCellIs.Matches(Rule(CfOperator.Equal, Reference(1, 3)), Value("ABC"), new CellRef(1, 1), values)
            .ShouldBeTrue();
        CfCellIs.Matches(
                Rule(CfOperator.Equal, Reference(2, 3)),
                new CellValue.Boolean(true),
                new CellRef(1, 1),
                values)
            .ShouldBeTrue();

        // …and a number cell against a text-valued reference is the mixed-class row again.
        CfCellIs.Matches(
                Rule(CfOperator.Equal, Reference(1, 3)),
                new CellValue.Number(1),
                new CellRef(1, 1),
                values)
            .ShouldBeFalse();
    }

    [Fact]
    public void An_operand_reference_reads_the_grid_raw_and_not_through_a_merge_anchor()
    {
        // §5.1 says "the referenced cell's cached value"; §3's merge substitution is scoped to the
        // cell the rule is evaluated *against*. So a reference landing past a merge's anchor reads
        // the nothing that is there, which becomes Number 0.
        CfSheetValues values = Values(("C1", new CellValue.Number(42)));

        CfCellIs.Matches(
                Rule(CfOperator.Equal, Reference(1, 4)),
                new CellValue.Number(0),
                new CellRef(1, 1),
                values)
            .ShouldBeTrue();
    }

    [Fact]
    public void A_rule_stating_no_range_cannot_resolve_a_reference_operand()
    {
        // The anchor is the top-left cell of all the ranges in sqref, so a rule whose every sqref
        // token was refused has none and Δ is undefined rather than zero. It covers no cell
        // either, so this is a contract rather than a reachable path.
        CfRule rule = Rule(CfOperator.Equal, Reference(1, 3)) with { Ranges = [] };

        CfCellIs.Matches(rule, new CellValue.Number(1), new CellRef(1, 1), Values(("C1", new CellValue.Number(1))))
            .ShouldBeFalse();
    }

    [Fact]
    public void An_expression_operand_no_longer_refuses_the_rule()
    {
        // §5.1, amended: "An operand outside that grammar is not refused: it is a formula, and the
        // engine evaluates it." So the rule IS applicable — the arity is the only whole-rule refusal
        // left — and what decides the cell is the engine's answer. With no prepared slot there is no
        // answer, and §5.1's disposition for an operand with no usable value is that the rule does
        // not match C; a hand-built rule is the only way to reach that, because CfEvaluator skips a
        // rule the collector refused before the matcher sees it.
        CfRule rule = Rule(CfOperator.Equal, Expression("SUM(A1:A2)"));

        CfCellIs.IsApplicable(rule).ShouldBeTrue();
        Match(rule, new CellValue.Number(1)).ShouldBeFalse();
        CfCellIs.ComputedOperand(rule).ShouldNotBeNull().Str.ShouldBe("SUM(A1:A2)");
    }

    [Fact]
    public void The_computed_operand_named_by_a_refusal_is_the_first_in_document_order()
    {
        // §5.1 fixes W2502's cadence at once per rule — "a rule stating two unevaluable operands is
        // one refusal with one cause to quote, not two" — so there is exactly one operand to name
        // and it is the first, not the last and not a joined list.
        CfRule rule = Rule(CfOperator.Between, Expression("SUM(A1:A2)"), Expression("'CF'!$A$1"));

        CfCellIs.ComputedOperand(rule).ShouldNotBeNull().Str.ShouldBe("SUM(A1:A2)");
    }

    [Fact]
    public void A_rule_stating_only_grammar_operands_reaches_no_engine() =>
        CfCellIs.ComputedOperand(Rule(CfOperator.Between, Number(1), Reference(1, 3))).ShouldBeNull();

    [Theory]
    [InlineData(CfOperator.LessThan, 1)]
    [InlineData(CfOperator.GreaterThan, 1)]
    [InlineData(CfOperator.Equal, 1)]
    [InlineData(CfOperator.NotEqual, 1)]
    [InlineData(CfOperator.LessThanOrEqual, 1)]
    [InlineData(CfOperator.GreaterThanOrEqual, 1)]
    [InlineData(CfOperator.Between, 2)]
    [InlineData(CfOperator.NotBetween, 2)]
    public void FS_04_5_1s_arity_is_two_for_the_pair_and_one_for_the_rest(CfOperator op, int operands) =>
        CfCellIs.OperandCount(op).ShouldBe(operands);

    [Fact]
    public void A_rule_whose_operator_and_operand_count_do_not_pair_is_not_applied()
    {
        // FS-04 Open 16's documented fallback. Three shapes a file can state and §5.1 does not
        // evaluate: no operator, an operator with no operand, and `between` with one.
        CfRule noOperator = Rule(null, Number(1));
        CfRule noOperand = Rule(CfOperator.Equal);
        CfRule oneOfTwo = Rule(CfOperator.Between, Number(1));

        foreach (CfRule rule in new[] { noOperator, noOperand, oneOfTwo })
        {
            CfCellIs.IsApplicable(rule).ShouldBeFalse();
            Match(rule, new CellValue.Number(1)).ShouldBeFalse();
            Match(rule, CellValue.Blank.Instance).ShouldBeFalse();
        }
    }

    [Fact]
    public void A_surplus_operand_refuses_the_rule_on_the_same_terms_as_a_missing_one()
    {
        // §5.1 reads "do not pair" symmetrically. "The operator takes the first N and the rest are
        // ignored" is the cheap reading, and it is an inference: the section states an arity and
        // nothing else about the count, and §5's "any <formula> children … are IGNORED" is scoped
        // "For types other than cellIs and expression", so it is no authority here. Open 16's probe
        // lists the three-formula shape as one of the four still to be measured — painting on the
        // cheap reading would answer the question that row exists to ask.
        CfRule surplus = Rule(CfOperator.Between, Number(1), Number(5), Number(99));

        CfCellIs.IsApplicable(surplus).ShouldBeFalse();
        Match(surplus, new CellValue.Number(3)).ShouldBeFalse();
        Match(surplus, new CellValue.Number(50)).ShouldBeFalse();

        CfRule single = Rule(CfOperator.Equal, Number(1), Number(2));

        CfCellIs.IsApplicable(single).ShouldBeFalse();
        Match(single, new CellValue.Number(1)).ShouldBeFalse();
    }

    [Fact]
    public void A_surplus_operand_answers_the_same_whether_it_is_a_literal_or_a_function()
    {
        // The shape that made the two dispositions visibly disagree while a surplus literal was
        // ignored: the operand walk reaches every operand, so a surplus *Expression* refused the rule
        // while a surplus *literal* was applied — eighteen lines from a comment saying a surplus
        // operand is not a refusal. Under the symmetric rule neither is applied, so a <formula> is
        // never ignored in one shape and fatal in another.
        CfRule literal = Rule(CfOperator.Equal, Number(5), Number(7));
        CfRule function = Rule(CfOperator.Equal, Number(5), Expression("SUM(A1:A2)"));

        CfCellIs.IsApplicable(literal).ShouldBeFalse();
        CfCellIs.IsApplicable(function).ShouldBeFalse();
        Match(literal, new CellValue.Number(5)).ShouldBeFalse();
        Match(function, new CellValue.Number(5)).ShouldBeFalse();

        // And §5.1's reversal has landed: the arity is now the ONLY refusal, settled from @operator
        // and the child count before any operand is read, so a doubly-broken rule is F-CF-cellis's
        // with the arity detail and the engine is never asked for it. The operand walk still finds
        // the function — it is what names an operand W2502 refuses on a well-counted rule — and
        // finding it decides nothing here. CfEvaluatorRuleShapeTests holds the report side.
        CfCellIs.ComputedOperand(literal).ShouldBeNull();
        CfCellIs.ComputedOperand(function).ShouldNotBeNull().Str.ShouldBe("SUM(A1:A2)");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () => CfCellIs.IsApplicable(null!));
        Should.Throw<ArgumentNullException>(static () => CfCellIs.ComputedOperand(null!));
        Should.Throw<ArgumentNullException>(
            static () => CfCellIs.Matches(null!, CellValue.Blank.Instance, new CellRef(1, 1), CfSheetValues.Empty));
        Should.Throw<ArgumentNullException>(static () => CfCellIs.Matches(
            Rule(CfOperator.Equal, Number(1)),
            null!,
            new CellRef(1, 1),
            CfSheetValues.Empty));
        Should.Throw<ArgumentNullException>(static () => CfCellIs.Matches(
            Rule(CfOperator.Equal, Number(1)),
            CellValue.Blank.Instance,
            new CellRef(1, 1),
            null!));
    }

    private static bool Match(CfRule rule, CellValue value) =>
        CfCellIs.Matches(rule, value, new CellRef(1, 1), CfSheetValues.Empty);

    private static CellValue.Text Value(string text) => new(RichText.Plain(text));

    private static CfOperand Number(double value) => new(CfOperandKind.Number, value, null, null, null, false, false);

    private static CfOperand Text(string value) => new(CfOperandKind.Text, null, value, null, null, false, false);

    private static CfOperand Boolean(bool value) => new(CfOperandKind.Boolean, null, null, value, null, false, false);

    private static CfOperand Expression(string text) =>
        new(CfOperandKind.Expression, null, text, null, null, false, false);

    private static CfOperand Reference(int row, int column, bool colAbsolute = false, bool rowAbsolute = false) =>
        new(CfOperandKind.Reference, null, null, null, new CellRef(row, column), colAbsolute, rowAbsolute);

    /// <summary>A rule over <see cref="Anchor"/>, so its anchor cell is A1.</summary>
    private static CfRule Rule(CfOperator? op, params CfOperand[] operands) => new(
        Priority: 1,
        Type: CfRuleType.CellIs,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [Anchor],
        Operator: op,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: true,
        EqualAverage: false,
        StdDev: null,
        Operands: operands,
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);

    /// <summary>A grid holding exactly the named cells, rows and cells ascending (FS-01 §4.1).</summary>
    private static CfSheetValues Values(params (string Reference, CellValue Value)[] cells) => new(
    [
        .. cells
            .Select(static entry => (Ref: A1.Parse(entry.Reference), entry.Value))
            .GroupBy(static entry => entry.Ref.Row1)
            .OrderBy(static group => group.Key)
            .Select(static group => new Row(
                group.Key,
                HeightPt: null,
                Hidden: false,
                CustomHeight: false,
                StyleXf: 0,
                CustomFormat: false,
                OutlineLevel: 0,
                Cells:
                [
                    .. group
                        .OrderBy(static entry => entry.Ref.Col1)
                        .Select(static entry => new Cell(entry.Ref, entry.Value, null, null)),
                ])),
    ]);
}
