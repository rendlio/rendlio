using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// FS-11 §3 on the managed side: all results or none, every reason at once, and each result in its cell. What
/// the results are is the shim's, and the native lane compares them with Excel.
/// </summary>
public sealed class RecalculationTests
{
    private static readonly SheetCell B1 = At(1, 2);

    [Fact]
    public void Every_result_takes_the_place_of_the_saved_one_and_keeps_the_cell()
    {
        WorkbookModel book = Book([new Cell(new CellRef(1, 1), new CellValue.Number(2), 7, null), Formula(1, 2, 99)]);

        RecalculationResult result = Run(book, [(B1, "A1*2")], static _ => EngineValue.OfNumber(4));

        result.Refusals.ShouldBeEmpty();
        result.Cells.ShouldBe(1);
        IReadOnlyList<Cell> cells = result.Workbook.ShouldNotBeNull().Sheets[0].Rows[0].Cells;
        cells[0].ShouldBe(book.Sheets[0].Rows[0].Cells[0]);
        cells[1].Value.ShouldBe(new CellValue.Number(4));
        cells[1].XfIndex.ShouldBe(3);
        cells[1].Formula!.HasCachedValue.ShouldBeTrue();
        cells[0].SavedValue.ShouldBeNull("nothing calculated it");
        cells[1].SavedValue.ShouldBe(new CellValue.Number(99), "what the file held still decides the height of the row");
        book.Sheets[0].Rows[0].Cells[1].Value.ShouldBe(new CellValue.Number(99), "the model that went in is not touched");
    }

    [Fact]
    public void An_array_formula_fills_cells_and_rows_the_file_does_not_hold()
    {
        WorkbookModel book = Book([Formula(3, 2)], [new Cell(new CellRef(9, 1), new CellValue.Number(1), null, null)]);
        Sheet text = Texts([(At(3, 2), "A1:A3", new CellRange(new CellRef(3, 2), new CellRef(5, 3)))]);

        using ResourceGovernor governor = RecalcFixtures.Governor();
        RecalculationResult result = Recalculation.Run(
            book, [text], Engine(static at => EngineValue.OfNumber((at.Cell.Row1 * 10) + at.Cell.Col1)), Profile(), NoText, governor);

        result.Cells.ShouldBe(6);
        result.Workbook!.Sheets[0].Rows.Select(static row => row.Index1).ShouldBe([3, 4, 5, 9]);
        result.Workbook.Sheets[0].Rows.SelectMany(static row => row.Cells)
            .Select(static cell => (cell.Ref.ToA1(), ((CellValue.Number)cell.Value).Value))
            .ShouldBe([("B3", 32), ("C3", 33), ("B4", 42), ("C4", 43), ("B5", 52), ("C5", 53), ("A9", 1)]);
        result.Workbook.Sheets[0].Rows.SelectMany(static row => row.Cells).Skip(1).Take(5)
            .ShouldAllBe(static cell => cell.SavedValue == CellValue.Blank.Instance);
    }

    /// <summary>What is drawn beside a cell hangs on the next one in its row, so the filled ones stand where their columns do.</summary>
    [Fact]
    public void Cells_that_an_array_formula_fills_stand_between_the_others_of_their_row()
    {
        WorkbookModel book = Book([Formula(1, 2), new Cell(new CellRef(1, 4), new CellValue.Number(7), null, null)]);
        Sheet text = Texts([(B1, "A3:B3", new CellRange(new CellRef(1, 2), new CellRef(1, 3)))]);

        using ResourceGovernor governor = RecalcFixtures.Governor();
        RecalculationResult result = Recalculation.Run(
            book, [text], Engine(static _ => EngineValue.OfNumber(1)), Profile(), NoText, governor);

        result.Workbook!.Sheets[0].Rows.ShouldHaveSingleItem().Cells.Select(static cell => cell.Ref.ToA1()).ShouldBe(["B1", "C1", "D1"]);
    }

    /// <summary>A file can state any range for an array formula. One that begins beside its cell is not guessed at.</summary>
    [Fact]
    public void An_array_formula_that_begins_beside_its_cell_is_refused()
    {
        Sheet text = Texts([(B1, "1", new CellRange(new CellRef(1, 1), new CellRef(1, 2)))]);

        using ResourceGovernor governor = RecalcFixtures.Governor();
        RecalculationResult result = Recalculation.Run(Book([Formula(1, 2)]), [text], Engine(Never), Profile(), NoText, governor);

        result.Workbook.ShouldBeNull();
        RecalculationRefusal refusal = result.Refusals.ShouldHaveSingleItem();
        refusal.Code.ShouldBe(RecalcWarnings.ArrayNotCalculated);
        refusal.Location!.Ref.ShouldBe("B1");
    }

    /// <summary>A report goes to others than the workbook does, and a parser says what it stumbled over (FS-09 §5).</summary>
    [Theory]
    [InlineData(FormulaRefusalKind.ParserRejected, RecalcWarnings.FormulaNotRead)]
    [InlineData(FormulaRefusalKind.StructuralLimit, RecalcWarnings.FormulaTooLarge)]
    [InlineData(FormulaRefusalKind.ExternalReference, RecalcWarnings.AnotherWorkbookRead)]
    [InlineData(FormulaRefusalKind.CircularReference, RecalcWarnings.CircularFormulas)]
    public void A_refusal_quotes_nothing_of_the_formula(FormulaRefusalKind kind, string code)
    {
        FormulaFacts facts = new(1, [], [new FormulaRefusal(kind, "Salary of Ms Miller", "unexpected 'Salary of Ms Miller'", 1, B1)]);

        RecalculationRefusal refusal = Run(Book([Formula(1, 2)]), [(B1, "1")], Never, facts).Refusals.ShouldHaveSingleItem();

        refusal.Code.ShouldBe(code);
        string.Join('|', refusal.Arguments).ShouldNotContain("Miller");
    }

    [Fact]
    public void A_function_or_a_form_outside_the_profile_refuses_the_workbook_with_all_reasons()
    {
        FormulaFacts facts = new(
            3,
            [
                new FormulaCall(new FunctionCall("SUM", ["cells"]), 2, B1),
                new FormulaCall(new FunctionCall("FANCY", ["1"]), 3, At(4, 1)),
                new FormulaCall(new FunctionCall("ACOS", ["cells"]), 1, At(5, 1)),
                new FormulaCall(new FunctionCall("RAND", []), 1, At(6, 1)),
            ],
            [new FormulaRefusal(FormulaRefusalKind.ExternalReference, string.Empty, "x", 2, At(7, 1))]);

        RecalculationResult result = Run(Book([Formula(1, 2)]), [(B1, "SUM(A1:A2)")], Never, facts);

        result.Workbook.ShouldBeNull();
        result.Refusals.Select(static one => (one.Code, one.Location!.Ref, string.Join('|', one.Arguments))).ShouldBe(
        [
            (RecalcWarnings.AnotherWorkbookRead, "A7", "2"),
            (RecalcWarnings.NotCalculatedAsExcel, "A4", "the function FANCY|3"),
            (RecalcWarnings.NotCalculatedAsExcel, "A5", "the function ACOS with several cells as argument 1|1"),
            (RecalcWarnings.NotCalculatedAsExcel, "A6", "the function RAND, whose result is not in the workbook|1"),
        ]);
    }

    /// <summary>A value that comes up late takes the results that are there already with it.</summary>
    [Fact]
    public void A_refusal_while_calculating_leaves_no_result()
    {
        int asked = 0;
        RecalculationResult result = Run(
            Book([Formula(1, 2), Formula(1, 3)]),
            [(B1, "1"), (At(1, 3), "2")],
            _ => ++asked == 1
                ? EngineValue.OfNumber(1)
                : throw new RecalcEngineException(RecalcEngineException.Refused, "a value nobody knows (S!C1)"));

        result.Workbook.ShouldBeNull();
        RecalculationRefusal refusal = result.Refusals.ShouldHaveSingleItem();
        refusal.Code.ShouldBe(RecalcWarnings.NotCalculatedAsExcel);
        refusal.Arguments[0].ShouldBe("a value nobody knows (S!C1)");
    }

    [Fact]
    public void An_engine_that_fails_or_is_not_there_is_no_fault_of_the_workbook()
    {
        Run(Book([Formula(1, 2)]), [(B1, "1")], static _ => throw new RecalcEngineException(6, "it broke"))
            .Refusals.ShouldHaveSingleItem().Code.ShouldBe(RecalcWarnings.EngineUnavailable);

        using ResourceGovernor governor = RecalcFixtures.Governor();
        RecalculationResult without = Recalculation.Run(
            Book([Formula(1, 2)]),
            [Texts([(B1, "1", null)])],
            (out string? why) =>
            {
                why = "no library";
                return null;
            },
            Profile(),
            NoText,
            governor);
        without.Refusals.ShouldHaveSingleItem().Arguments.ShouldBe(["no library"]);
    }

    [Fact]
    public void A_workbook_that_excel_calculates_by_other_rules_is_refused()
    {
        WorkbookModel book = Book([Formula(1, 2)]);
        WorkbookModel rounded = book with { Detections = book.Detections with { PrecisionAsDisplayed = true } };
        WorkbookModel lotus = book with { Sheets = [book.Sheets[0] with { TransitionEvaluation = true }] };

        foreach (WorkbookModel other in new[] { rounded, lotus })
        {
            Run(other, [(B1, "1")], static _ => EngineValue.OfNumber(1))
                .Refusals.ShouldHaveSingleItem().Code.ShouldBe(RecalcWarnings.NotCalculatedAsExcel);
        }
    }

    [Fact]
    public void A_workbook_without_formulas_asks_no_engine()
    {
        WorkbookModel book = Book([new Cell(new CellRef(1, 1), new CellValue.Number(2), null, null)]);

        using ResourceGovernor governor = RecalcFixtures.Governor();
        RecalculationResult result = Recalculation.Run(
            book, [Texts([])], (out string? _) => throw new InvalidOperationException("asked"), Profile(), NoText, governor);

        result.Workbook.ShouldBeSameAs(book);
        result.Cells.ShouldBe(0);
    }

    [Fact]
    public void A_shared_formula_is_handed_over_once_and_one_without_its_text_is_refused()
    {
        Sheet texts = Texts([]) with
        {
            Rows =
            [
                RowOf(1, new Cell(new CellRef(1, 2), CellValue.Blank.Instance, null, Shared("0", "A1"))),
                RowOf(2, new Cell(new CellRef(2, 2), CellValue.Blank.Instance, null, Shared("0", null))),
                RowOf(3, new Cell(new CellRef(3, 2), CellValue.Blank.Instance, null, Shared("5", null))),
            ],
        };
        IReadOnlyList<FormulaCell>? handed = null;

        using ResourceGovernor governor = RecalcFixtures.Governor();
        RecalculationResult result = Recalculation.Run(
            Book([Formula(1, 2)], [Formula(2, 2)], [Formula(3, 2)]),
            [texts],
            Engine(static _ => EngineValue.OfNumber(1), seen: formulas => handed = formulas),
            Profile(),
            NoText,
            governor);

        result.Refusals.ShouldHaveSingleItem().Code.ShouldBe(RecalcWarnings.FormulaNotRead);
        handed.ShouldBe([new FormulaCell(B1, "A1"), new FormulaCell(At(2, 2), null, 0)]);
    }

    /// <summary>
    /// A few bytes say how many cells an array formula fills, and each of them takes memory. So they are added up
    /// over all sheets, and before anything is made of them.
    /// </summary>
    [Fact]
    public void The_cells_that_array_formulas_fill_are_added_up_over_the_sheets()
    {
        (IReadOnlyList<RecalculationRefusal> refused, int handed) = Filling(500_000, 500_000);
        refused.ShouldBeEmpty();
        handed.ShouldBe(2);

        (refused, handed) = Filling(500_000, 500_001, 1);
        RecalculationRefusal one = refused.ShouldHaveSingleItem();
        one.Code.ShouldBe(RecalcWarnings.ArrayNotCalculated);
        one.Arguments.ShouldBe(["array formulas that fill more than 1,000,000 cells together"]);
        one.Location!.Sheet.ShouldBe("T1");
        handed.ShouldBe(1);

        // One formula on each sheet, over so many cells.
        static (IReadOnlyList<RecalculationRefusal> Refused, int Handed) Filling(params int[] counts)
        {
            WorkbookModel book = Book();
            book = book with
            {
                Sheets = [.. counts.Select((_, i) => book.Sheets[0] with { Index = i, Name = $"T{i}" })],
            };
            Sheet[] texts =
            [
                .. counts.Select((count, i) => Texts([(At(1, 1), "1", new CellRange(new CellRef(1, 1), new CellRef(count, 1)))]) with { Index = i }),
            ];
            int handed = 0;
            using ResourceGovernor governor = RecalcFixtures.Governor();
            RecalculationResult result = Recalculation.Run(
                book,
                texts,
                Engine(static _ => EngineValue.OfNumber(1), new FormulaFacts(0, [], []), formulas => handed = formulas.Count),
                Profile(),
                NoText,
                governor);
            return (result.Refusals, handed);
        }
    }

    [Fact]
    public void A_run_that_is_cancelled_while_the_formulas_are_read_ends_there()
    {
        using var stop = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, stop.Token);

        Should.Throw<OperationCanceledException>(() => Recalculation.Run(
            Book([Formula(1, 2)]), [Texts([(B1, "1", null)])], Engine(Never, seen: _ => stop.Cancel()), Profile(), NoText, governor));
    }

    private static RecalculationResult Run(
        WorkbookModel book,
        (SheetCell At, string Text)[] formulas,
        Func<SheetCell, EngineValue> value,
        FormulaFacts? facts = null)
    {
        using ResourceGovernor governor = RecalcFixtures.Governor();
        return Recalculation.Run(
            book,
            [Texts([.. formulas.Select(static one => (one.At, one.Text, (CellRange?)null))])],
            Engine(value, facts),
            Profile(),
            NoText,
            governor);
    }

    private static EngineValue Never(SheetCell at) => throw new InvalidOperationException($"{at} was calculated");

    private static EngineValue? NoText(EngineValue value, string format) => null;

    private static EngineSource Engine(
        Func<SheetCell, EngineValue> value,
        FormulaFacts? facts = null,
        Action<IReadOnlyList<FormulaCell>>? seen = null) =>
        (out string? why) =>
        {
            why = null;
            return new FakeRecalcEngine
            {
                Formulas = (_, formulas) =>
                {
                    seen?.Invoke(formulas);
                    return new Calculation(formulas, value, facts);
                },
            };
        };

    private static RecalcProfile Profile() => RecalcProfile.Published;

    private static SheetCell At(int row, int column) => new(0, new CellRef(row, column));

    private static CellFormula Shared(string group, string? text) =>
        new(FormulaKind.Shared, HasCachedValue: false, text) { SharedIndex = group };

    private static Cell Formula(int row, int column, double? saved = null) => new(
        new CellRef(row, column),
        saved is { } number ? new CellValue.Number(number) : CellValue.Blank.Instance,
        3,
        new CellFormula(FormulaKind.Normal, saved is not null, Text: null));

    private static Row RowOf(int index, params Cell[] cells) => new(index, null, false, false, 0, false, 0, cells);

    private static WorkbookModel Book(params Cell[][] rows)
    {
        WorkbookModel empty = RecalcFixtures.Workbook();
        return empty with
        {
            Sheets = [empty.Sheets[0] with { Rows = [.. rows.Select(static row => RowOf(row[0].Ref.Row1, row))] }],
        };
    }

    private static Sheet Texts((SheetCell At, string Text, CellRange? Fills)[] formulas) =>
        Book().Sheets[0] with
        {
            Rows =
            [
                .. formulas.GroupBy(static one => one.At.Cell.Row1).Select(static row => RowOf(
                    row.Key,
                    [.. row.Select(static one => new Cell(
                        one.At.Cell,
                        CellValue.Blank.Instance,
                        null,
                        new CellFormula(one.Fills is null ? FormulaKind.Normal : FormulaKind.Array, false, one.Text)
                        {
                            Fills = one.Fills,
                        }))])),
            ],
        };

    /// <summary>Gives what it is told for every cell, one formula at a time.</summary>
    private sealed class Calculation(
        IReadOnlyList<FormulaCell> formulas,
        Func<SheetCell, EngineValue> value,
        FormulaFacts? facts) : IFormulaCalculation
    {
        private int _done;

        public FormulaFacts Facts { get; } = facts ?? new FormulaFacts(formulas.Sum(static one => Cells(one).Count()), [], []);

        public IReadOnlyList<CalculatedCell> Calculate(int count, TextFunction text) =>
            _done == formulas.Count
                ? []
                : [.. Cells(formulas[_done++]).Select(at => new CalculatedCell(at, value(at)))];

        public void Dispose()
        {
        }

        private static IEnumerable<SheetCell> Cells(FormulaCell formula)
        {
            CellRange range = formula.Fills ?? new CellRange(formula.At.Cell, formula.At.Cell);
            return
                from row in Enumerable.Range(range.From.Row1, range.To.Row1 - range.From.Row1 + 1)
                from column in Enumerable.Range(range.From.Col1, range.To.Col1 - range.From.Col1 + 1)
                select new SheetCell(formula.At.SheetIndex, new CellRef(row, column));
        }
    }
}
