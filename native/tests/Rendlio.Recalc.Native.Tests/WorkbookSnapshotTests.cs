using Rendlio.Model;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// The shapes <see cref="NativeRecalcEngine.LoadWorkbook"/>'s snapshot writer has a branch for and
/// a one-sheet grid does not reach: a sheet with no cells, a second sheet, a cell the model leaves
/// blank, and the three scopes a defined name can carry.
/// </summary>
/// <remarks>
/// <para>Every workbook the rest of this lane sends is one sheet of numbers whose
/// <see cref="Sheet.Index"/> is its own position and whose defined names are absent. That is the
/// one shape in which the snapshot's sheet plane, its blank-cell elision and its
/// declared-index-to-position map are all indistinguishable from doing nothing — and all three are
/// new code carrying a measured reason (FS-01 OPEN-20, §4.6, FS-11 §2.7 (a)).</para>
/// <para><b>A blank sheet is the ordinary case, not the odd one.</b> A cover sheet, a chart sheet's
/// data stub, a template's spare tab: a workbook whose first sheet holds nothing is what most
/// real files open on, and a snapshot that could not describe one would refuse every conditional
/// format in the file through FS-11 §2.7 (g) case 2.</para>
/// </remarks>
public sealed class WorkbookSnapshotTests
{
    /// <summary>
    /// <see cref="Sheet.Index"/> for the sheet at position 0 — deliberately not 0.
    /// </summary>
    /// <remarks>
    /// FS-01 OPEN-20: the index is a position in <c>workbook.xml</c>'s own <c>sheets</c> element,
    /// which a dropped element makes a different number from the position in
    /// <see cref="WorkbookModel.Sheets"/>. Every other workbook in this lane has them equal, which
    /// is precisely the shape in which sending the wrong one of the two is invisible.
    /// </remarks>
    private const int CoverDeclaredIndex = 7;

    /// <summary><see cref="Sheet.Index"/> for the sheet at position 1.</summary>
    private const int DataDeclaredIndex = 3;

    /// <summary>A <c>localSheetId</c> past the end of the sheet list (FS-01 §4.6).</summary>
    private const int NoSuchSheet = 99;

    [Fact]
    public void A_workbook_whose_first_sheet_has_no_cells_at_all_loads()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(TwoSheets(), CancellationToken.None);

        // The empty sheet's planes are all zero-length and its offset plane is the single trailing
        // offset — the one case in which the five runs of WriteSheet write no elements and the
        // reader on the far side has to accept that rather than run off the end of the blob.
        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 1), "global*2");

        prepared.Refusal.ShouldBeNull();

        engine.EvaluateExpressions(
            workbook, prepared, [new CellRef(1, 1)], NativeShim.Options(), CancellationToken.None)
            .ShouldHaveSingleItem()
            .Number.ShouldBe(10);
    }

    [Fact]
    public void An_expression_on_the_second_sheet_reads_that_sheets_own_cells()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(TwoSheets(), CancellationToken.None);

        // The request's sheet index is a position in the snapshot's own sheet plane, so a plane
        // written in any other order answers about another sheet's cells — with no error anywhere,
        // because both sheets exist and both addresses are in range.
        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 1, new CellRef(1, 1), "A1");

        prepared.Refusal.ShouldBeNull();

        engine.EvaluateExpressions(
            workbook, prepared, [new CellRef(1, 1)], NativeShim.Options(), CancellationToken.None)
            .ShouldHaveSingleItem()
            .Number.ShouldBe(41, "A1 on the second sheet is 41; on the first there is no A1 at all");
    }

    [Fact]
    public void A_sheet_scoped_name_is_mapped_to_the_sheets_POSITION_and_not_to_its_declared_index()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(TwoSheets(), CancellationToken.None);

        // `scoped` is declared against localSheetId 3, which is the DECLARED index of the sheet at
        // POSITION 1. The snapshot's scope field is a position in its own sheet plane, so the
        // adapter builds the map rather than passing the number through — and 3 passed through
        // would name a sheet this two-sheet snapshot does not have.
        PreparedExpression onItsOwnSheet =
            engine.PrepareExpression(workbook, 1, new CellRef(1, 1), "A1+scoped");

        onItsOwnSheet.Refusal.ShouldBeNull();

        engine.EvaluateExpressions(
            workbook,
            onItsOwnSheet,
            [new CellRef(1, 1)],
            NativeShim.Options(),
            CancellationToken.None)
            .ShouldHaveSingleItem()
            .Number.ShouldBe(83, "41 from A1 and 42 from the sheet-scoped name");

        // THE CONTROL, and without it the row above is satisfied by a name registered workbook-wide:
        // the same name on the other sheet is not defined there, which is what "scoped" means.
        engine.PrepareExpression(workbook, 0, new CellRef(1, 1), "scoped>0")
            .Refusal
            .ShouldNotBeNull()
            .Kind
            .ShouldBe(ExpressionRefusalKind.UnresolvableName);
    }

    [Fact]
    public void A_name_scoped_to_a_sheet_the_workbook_does_not_have_is_left_undefined_rather_than_failing_the_load()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();

        // FS-01 §4.6: "an index past the end of the sheet list scopes the name to no sheet". Sending
        // it would be a fatal load fault for the WHOLE workbook, which FS-11 §2.7 (g) case 2 turns
        // into every rule refused with `prepared: 0`; omitting it leaves the one name undefined and
        // costs only the rules that read it (§2.7 (c) row 6).
        using IWorkbookHandle workbook = engine.LoadWorkbook(TwoSheets(), CancellationToken.None);

        foreach (int sheet in new[] { 0, 1 })
        {
            engine.PrepareExpression(workbook, sheet, new CellRef(1, 1), "ghost>0")
                .Refusal
                .ShouldNotBeNull()
                .Kind
                .ShouldBe(ExpressionRefusalKind.UnresolvableName);
        }
    }

    [Fact]
    public void A_blank_cell_is_absent_from_the_snapshot_and_reads_back_as_an_absent_cell()
    {
        using NativeRecalcEngine engine = NativeShim.Engine();

        // FS-11 §2.7 (a): a cell with no cached result contributes Blank, and an absent cell is
        // what Blank means to the engine — so TryEncode leaves it out of every plane rather than
        // writing KIND_EMPTY. What that may not do is shift the cells that follow it: the address
        // plane is written from the same list as the value planes, so an elision counted in one and
        // not the other is every later cell reading its neighbour's value.
        WorkbookModel model = NativeShim.Workbook(
            DateSystem.Date1900,
            [
                NativeShim.Worksheet(
                    0,
                    1,
                    "Sparse",
                    [
                        (1, 1, new CellValue.Number(11)),
                        (2, 1, new CellValue.Blank()),
                        (3, 1, new CellValue.Number(33)),
                    ]),
            ],
            []);

        using IWorkbookHandle workbook = engine.LoadWorkbook(model, CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(1, 1), "A1");

        prepared.Refusal.ShouldBeNull();

        IReadOnlyList<EngineValue> answered = engine.EvaluateExpressions(
            workbook,
            prepared,
            [new CellRef(1, 1), new CellRef(2, 1), new CellRef(3, 1)],
            NativeShim.Options(),
            CancellationToken.None);

        answered[0].Number.ShouldBe(11);
        answered[2].Number.ShouldBe(33, "the cell after the blank one still holds its own value");

        // And the blank itself comes back as KIND_EMPTY, which is the engine's own reading of an
        // absent cell rather than a value either side invented. MEASURED, and it is the answer that
        // keeps FS-04 §5.11's decision where §5.11 makes it: a reference to an empty cell coerced
        // to 0 here would make `cellIs greaterThan -1` true of every blank cell on the sheet
        // before any rule had a say, and EngineValue.ToCellValue is where that reading belongs.
        answered[1].Kind.ShouldBe(EngineValueKind.Empty);
    }

    /// <summary>
    /// A cover sheet with no cells at position 0 and a data sheet at position 1, whose declared
    /// indices are neither their positions nor each other's.
    /// </summary>
    /// <returns>The model, with three defined names covering all three scopes.</returns>
    private static WorkbookModel TwoSheets() =>
        NativeShim.Workbook(
            DateSystem.Date1900,
            [
                NativeShim.Worksheet(CoverDeclaredIndex, 1, "Cover", []),
                NativeShim.Worksheet(DataDeclaredIndex, 2, "Data", [(1, 1, new CellValue.Number(41))]),
            ],
            [
                new DefinedName("global", null, "5", []),
                new DefinedName("scoped", DataDeclaredIndex, "42", []),
                new DefinedName("ghost", NoSuchSheet, "7", []),
            ]);
}
