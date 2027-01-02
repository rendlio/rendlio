using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>On how many pages something of a sheet stands.</summary>
public sealed class SheetWindowsTests
{
    /// <summary>
    /// Two pages of 100 by 100 points, one below the other. What stands on one counts once, and what the break cuts twice; what
    /// only touches a page is not on it.
    /// </summary>
    /// <param name="top">Where the box begins.</param>
    /// <param name="high">How high it is.</param>
    /// <param name="shown">How many pages show some of it.</param>
    [Theory]
    [InlineData(10.0, 10.0, 1)]
    [InlineData(90.0, 20.0, 2)]
    [InlineData(-50.0, 300.0, 2)]
    [InlineData(90.0, 10.0, 1)]
    [InlineData(100.0, 50.0, 1)]
    [InlineData(150.0, 100.0, 1)]
    [InlineData(200.0, 50.0, 0)]
    [InlineData(-50.0, 50.0, 0)]
    [InlineData(50.0, 0.0, 1)]
    [InlineData(250.0, 0.0, 0)]
    public void A_box_counts_on_every_page_that_shows_it(double top, double high, int shown)
    {
        var windows = new SheetWindows([new IrRect(0.0, 0.0, 100.0, 100.0), new IrRect(0.0, 100.0, 100.0, 100.0)]);

        windows.Count(new IrRect(10.0, top, 50.0, high)).ShouldBe(shown);

        // And so it is from left to right.
        var beside = new SheetWindows([new IrRect(0.0, 0.0, 100.0, 100.0), new IrRect(100.0, 0.0, 100.0, 100.0)]);
        beside.Count(new IrRect(top, 10.0, high, 50.0)).ShouldBe(shown);
    }

    /// <summary>Pages that lie over one another in any way, as several print areas do, count as many as each of them alone.</summary>
    [Fact]
    public void Pages_that_overlap_count_one_by_one()
    {
        // Places on a grid of ten points, so that many edges meet.
        IrRect[] windows = [.. Enumerable.Range(0, 120).Select(static at => new IrRect(at * 7 % 5 * 10.0, at * 11 % 13 * 10.0, ((at % 3) + 1) * 10.0, ((at % 4) + 1) * 10.0))];
        var all = new SheetWindows(windows);
        IrRect[] boxes =
        [
            .. from x in Enumerable.Range(-1, 10)
               from y in Enumerable.Range(-1, 20)
               from size in Enumerable.Range(1, 4)
               select new IrRect(x * 10.0, y * 10.0, size * 10.0, (5 - size) * 10.0),
        ];

        foreach (IrRect box in boxes)
        {
            all.Count(box).ShouldBe(windows.Count(window => new SheetWindows([window]).Count(box) == 1), box.ToString());
        }

        boxes.Select(all.Count).Distinct().Count().ShouldBeGreaterThan(20);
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

        On(1, 1).ShouldBe(across * down);
        On(1, 26).ShouldBe(down);
        On(200, 1).ShouldBe(across);
        On(200, 26).ShouldBe(1);

        // A point in the middle of a cell.
        int On(int row, int column)
        {
            IrRect cell = DrawingLayer.Bounds(metrics, column, column, row, row);
            return windows.Count(new IrRect(cell.X + (cell.W / 2.0), cell.Y + (cell.H / 2.0), 0.0, 0.0));
        }
    }
}
