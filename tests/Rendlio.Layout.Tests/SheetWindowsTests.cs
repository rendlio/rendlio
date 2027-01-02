using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>On how many pages something of a sheet stands.</summary>
public sealed class SheetWindowsTests
{
    /// <summary>
    /// Two pages of 100 by 100 points, one below the other. What stands on one counts once, and what the break cuts twice; of
    /// many letters in a part that is longer than a page, each counts for the page it is on, and those at its edges for two.
    /// </summary>
    /// <param name="top">Where the part begins.</param>
    /// <param name="high">How high it is.</param>
    /// <param name="letter">How high a letter of it is.</param>
    /// <param name="shown">How many pages show one on the average.</param>
    [Theory]
    [InlineData(10.0, 10.0, 10.0, 1.0)]
    [InlineData(90.0, 20.0, 20.0, 2.0)]
    [InlineData(0.0, 200.0, 10.0, 1.1)]
    [InlineData(0.0, 200.0, 200.0, 2.0)]
    [InlineData(100.0, 50.0, 50.0, 1.0)]
    [InlineData(150.0, 100.0, 10.0, 0.6)]
    [InlineData(300.0, 50.0, 50.0, 0.0)]
    [InlineData(50.0, 0.0, 0.0, 1.0)]
    [InlineData(250.0, 0.0, 0.0, 0.0)]
    public void A_letter_counts_on_every_page_that_shows_it(double top, double high, double letter, double shown)
    {
        var windows = new SheetWindows([new IrRect(0.0, 0.0, 100.0, 100.0), new IrRect(0.0, 100.0, 100.0, 100.0)]);

        windows.Showing(new IrRect(10.0, top, 50.0, high), 5.0, letter).ShouldBe(shown, 1e-9);

        // And so it is from left to right.
        var beside = new SheetWindows([new IrRect(0.0, 0.0, 100.0, 100.0), new IrRect(100.0, 0.0, 100.0, 100.0)]);
        beside.Showing(new IrRect(top, 10.0, high, 50.0), letter, 5.0).ShouldBe(shown, 1e-9);
    }

    /// <summary>
    /// A page shows its own cells and the rows and the columns that it repeats, and where both cross it shows those cells as well:
    /// a picture in A1 is then on every page of the sheet.
    /// </summary>
    [Fact]
    public void Repeated_rows_and_columns_are_shown_by_every_page()
    {
        var titles = new DefinedName(
            DefinedName.PrintTitles,
            LocalSheetId: 0,
            "Sheet1!$A:$A,Sheet1!$1:$1",
            [
                new NameArea("Sheet1", NameAreaKind.ColumnRange, TestSheets.Range("A1", "A1048576")),
                new NameArea("Sheet1", NameAreaKind.RowRange, TestSheets.Range("A1", "XFD1")),
            ]);
        SheetPages pages = SheetPaginator.Paginate(
            TestSheets.Of([TestSheets.PlainRow(1, TestSheets.Number("A1", 1.0)), TestSheets.PlainRow(200, TestSheets.Number("Z200", 2.0))]),
            [titles],
            LayoutFixtures.Styles(),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            new ReportBuilder(LayoutEngineRun.Messages),
            LayoutReport.Budget(),
            LayoutReport.Grids(),
            NoAutoHeightCells.Instance);
        SheetAxisMetrics metrics = DrawingLayer.Metrics(pages, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);
        int across = pages.Areas[0].ColStrips.Count;
        int down = pages.Areas[0].RowBands.Count;
        across.ShouldBeGreaterThan(1);
        down.ShouldBeGreaterThan(across);

        var windows = SheetWindows.Of(pages, metrics);

        On(1, 1).ShouldBe(across * down, 1e-9);
        On(1, 26).ShouldBe(down, 1e-9);
        On(200, 1).ShouldBe(across, 1e-9);
        On(200, 26).ShouldBe(1.0, 1e-9);

        // A point in the middle of a cell.
        double On(int row, int column)
        {
            IrRect cell = DrawingLayer.Bounds(metrics, column, column, row, row);
            return windows.Showing(new IrRect(cell.X + (cell.W / 2.0), cell.Y + (cell.H / 2.0), 0.0, 0.0), 0.0, 0.0);
        }
    }
}
