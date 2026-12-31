using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>FS-03 §12's layer 4: which cells of a page it asks the rules about, and what the hidden ones cost it.</summary>
public sealed class ConditionalFormatLayerTests
{
    [Fact]
    public async Task A_page_that_shows_nine_cells_of_a_whole_sheet_asks_about_those_and_goes_over_no_others()
    {
        // The first, one and the last of all rows and columns are shown. Y999:Z1000 is one range, and shown of it
        // is only its last cell: its first one is asked about, where it stands among the others.
        int[] shownRows = [1, 1_000, CellRef.MaxRow];
        int[] shownColumns = [1, 26, CellRef.MaxColumn];
        Sheet sheet = Of(merges: [Range("Y999", "Z1000")]);
        PageAxis columns = Axis(CellRef.MaxColumn, shownColumns);
        PageAxis rows = Axis(CellRef.MaxRow, shownRows);
        var frame = new PageFrame(
            columns, rows, new MergeLayout(sheet, []).Page(columns, rows), TrimmedColumns: null);
        var page = new PagePlacement(
            new PageSlice(
                AreaIndex: 0,
                RowBand: 0,
                ColStrip: 0,
                R1: 1,
                CellRef.MaxRow,
                C1: 1,
                CellRef.MaxColumn,
                TitleRows: false,
                TitleCols: false),
            ScaleFactor: 1.0,
            BlockWidthPt: 0.0,
            BlockHeightPt: 0.0,
            OriginXPt: 0.0,
            OriginYPt: 0.0);
        var facets = new Asked();
        var layer = new ConditionalFormatLayer(sheet, facets, [], new MergeIndex(sheet.Merges));

        // One by one the 17,179,869,184 cells of the page take minutes, the nine a few hundredths of a second. No
        // count shows it: a hidden cell is passed over before anybody is asked about it.
        await Task.Run(() => layer.Page(page, frame)).WaitAsync(TimeSpan.FromSeconds(30));

        facets.Cells.Select(static cell => cell.ToA1()).ShouldBe(
            ["A1", "Z1", "XFD1", "Y999", "A1000", "XFD1000", "A1048576", "Z1048576", "XFD1048576"]);
    }

    /// <summary>An axis of a page over all rows or columns of a sheet, 10 pt for each shown one.</summary>
    private static PageAxis Axis(int count, int[] shown) =>
        PageAxis.Of(titles: null, new PageBand(1, count), index => shown.Contains(index) ? 10.0 : 0.0, new PageBand(1, count));

    /// <summary>Rules that say nothing about any cell and remember which they were asked about.</summary>
    private sealed class Asked : ICellFacets
    {
        internal List<CellRef> Cells { get; } = [];

        public CfResolvedFacets For(Sheet sheet, CellRef cell)
        {
            Cells.Add(cell);
            return CfResolvedFacets.None;
        }
    }
}
