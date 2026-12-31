using Rendlio.Harness;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-12 §5's cell cap (<c>RENDLIO_MAX_CELLS</c>, W8108) over the cells of the pages: <c>SEC/cells-cap</c> holds two
/// cells and asks for 60,014,592 on its pages, and is refused before one of them exists.
/// </summary>
/// <remarks>The cells a file states are the parse's to count: <c>WorksheetReaderTests</c>.</remarks>
public sealed class CellCapTests
{
    /// <summary>Rows of 15 pt and one column to a strip on Letter, as the page cap's tests have them.</summary>
    private static readonly SheetFormat FifteenPointRows = new(
        DefaultRowHeightPt: 15.0,
        CustomHeight: false,
        BaseColumnWidth: null,
        DefaultColumnWidthChars: null,
        ZeroHeight: false);

    [Fact]
    public void Two_cells_that_ask_for_sixty_million_are_refused_before_a_page_of_them_exists()
    {
        byte[] container = HostileFileFactory.Build(HostileFileFactory.CellsCap);
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, container, text);

        long before = GC.GetAllocatedBytesForCurrentThread();
        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => new LayoutEngine(inputs).Layout(parse.Workbook, LayoutEngineRun.Options, builder));
        long spent = GC.GetAllocatedBytesForCurrentThread() - before;

        refusal.Kind.ShouldBe(LimitKind.UsedRangeCells);
        refusal.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Fault.Location.ShouldBe(ReportLocation.ForCell("Sheet1", "A1:XFD3663"));
        refusal.Message.ShouldBe(
            "W8108: Cells on the pages total 60014592; limit is 50000000 (RENDLIO_MAX_CELLS)");

        // The grid of 20,047 rows and columns was measured and no page was built: the pages of a sheet a quarter
        // of this size take gigabytes.
        LayoutReport.Seal(builder).Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).ShouldBeNull();
        spent.ShouldBeLessThan(100_000_000L);
    }

    [Fact]
    public void As_many_cells_as_the_cap_are_drawn_and_one_more_is_not()
    {
        // The same workbook at ten columns by twenty rows. Its text in J20 runs on into column K, which prints as
        // well: one page of 220 cells.
        byte[] container = HostileFileFactory.BuildCellsCap(10, 20);
        WorkbookModel workbook = LayoutFixtureRun.Parse(container).Workbook;

        Pages(workbook, 220).ShouldBe(1);
        Should.Throw<ResourceLimitException>(() => Pages(workbook, 219)).Message
            .ShouldBe("W8108: Cells on the pages total 220; limit is 219 (RENDLIO_MAX_CELLS)");
    }

    [Fact]
    public void The_cap_is_a_total_over_the_areas_and_the_sheets_of_a_workbook()
    {
        // Twenty cells in each of two areas and twenty more on the next sheet.
        WorkbookModel workbook = Model(
            [Name(DefinedName.PrintArea, NameAreaKind.Rectangle, Range("A1", "B10"), Range("D1", "E10"))],
            Rows("First", 0, 1),
            Rows("Second", 1, 20));

        Pages(workbook, 60).ShouldBe(3);
        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(() => Pages(workbook, 59));
        refusal.Message.ShouldBe("W8108: Cells on the pages total 60; limit is 59 (RENDLIO_MAX_CELLS)");
        refusal.Fault.Location.ShouldBe(ReportLocation.ForCell("Second", "A1:A20"));
    }

    [Fact]
    public void A_repeated_title_row_is_counted_on_every_page_that_repeats_it()
    {
        // Three pages of a column of 135 rows, whose first row stands on all three.
        WorkbookModel titled = Model(
            [Name(DefinedName.PrintTitles, NameAreaKind.RowRange, Range("A1", "XFD1"))], Rows("First", 0, 135));

        Pages(titled, 137).ShouldBe(3);
        Should.Throw<ResourceLimitException>(() => Pages(titled, 136));
    }

    [Fact]
    public void A_cell_is_counted_while_its_row_or_its_column_is_shown_and_not_when_both_are_hidden()
    {
        // A1:J7 with columns D to I and rows 3 to 5 hidden: four rows of ten cells, and four columns in the three
        // hidden rows.
        Sheet sheet = Of(
            [
                PlainRow(1, TestSheets.Text("A1", "x")),
                HiddenRow(3),
                HiddenRow(4),
                HiddenRow(5),
                PlainRow(7, TestSheets.Text("J7", "x")),
            ],
            columns: [HiddenColumns(4, 9)],
            name: "First") with
        {
            Format = FifteenPointRows,
        };
        WorkbookModel workbook = Model(
            [Name(DefinedName.PrintArea, NameAreaKind.Rectangle, Range("A1", "J7"))], sheet);

        Pages(workbook, (4 * 10) + (4 * 3)).ShouldBe(1);
        Should.Throw<ResourceLimitException>(() => Pages(workbook, 51)).Message
            .ShouldBe("W8108: Cells on the pages total 52; limit is 51 (RENDLIO_MAX_CELLS)");
    }

    /// <summary>The pages of a workbook under a cap on their cells.</summary>
    private static int Pages(WorkbookModel workbook, long cap)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        var inputs = new LayoutInputs(
            Styles([Xf()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults with { MaxUsedRangeCells = cap },
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));

        return new LayoutEngine(inputs).Layout(workbook, LayoutEngineRun.Options, builder).Ir.Pages.Count;
    }

    /// <summary>A sheet whose range is column A from row 1 to <paramref name="last"/>.</summary>
    private static Sheet Rows(string name, int index, int last) =>
        Of(
            last == 1
                ? [PlainRow(1, TestSheets.Text("A1", "x"))]
                : [PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(last, TestSheets.Text($"A{last}", "x"))],
            name: name,
            index: index) with
        {
            Format = FifteenPointRows,
        };

    /// <summary>A name of the first sheet, as FS-01 §4.6 resolves it.</summary>
    private static DefinedName Name(string name, NameAreaKind kind, params CellRange[] areas) => new(
        name,
        LocalSheetId: 0,
        "First!$A$1",
        [.. areas.Select(area => new NameArea("First", kind, area))]);

    private static WorkbookModel Model(IReadOnlyList<DefinedName> names, params Sheet[] sheets) =>
        new(DateSystem.Date1900, sheets, names, DocProps: null, WorkbookDetections.None);
}
