using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>The <see cref="PageFrame"/> of a page a test made by hand, as <see cref="PageFrame.Of"/> builds it.</summary>
internal static class PageFrames
{
    /// <summary>Builds the frame of one page of one sheet.</summary>
    /// <param name="sheet">The sheet, for its merged ranges.</param>
    /// <param name="grid">The area's grid.</param>
    /// <param name="page">The page.</param>
    /// <param name="titleRows">The rows the page repeats, if any.</param>
    /// <param name="titleColumns">The columns it repeats, if any.</param>
    /// <returns>The frame.</returns>
    internal static PageFrame Of(
        Sheet sheet,
        SheetGrid grid,
        PagePlacement page,
        PageBand? titleRows = null,
        PageBand? titleColumns = null)
    {
        int firstColumn = grid.Cols[0].Index;
        int firstRow = grid.Rows[0].Index;
        var columns = PageAxis.Of(
            titleColumns,
            new PageBand(page.Slice.C1, page.Slice.C2),
            column => grid.Cols[column - firstColumn].WidthPt,
            new PageBand(firstColumn, grid.Cols[^1].Index));
        var rows = PageAxis.Of(
            titleRows,
            new PageBand(page.Slice.R1, page.Slice.R2),
            row => grid.Rows[row - firstRow].HeightPt,
            new PageBand(firstRow, grid.Rows[^1].Index));
        return new PageFrame(columns, rows, new MergeLayout(sheet, []).Page(columns, rows), TrimmedColumns: null) { Grid = grid };
    }
}
