namespace Rendlio.Layout;

/// <summary>
/// The sheet-space geometry one page's body layers are drawn against, built once per page and shared
/// by every FS-03 §12 layer that needs it.
/// </summary>
/// <remarks>
/// <para>
/// <b>One frame, because two layers drawing one cell against two rectangles is the failure it
/// prevents.</b> §12's layer 3 paints a cell's fill and layer 6 paints its content, and §8.9 makes
/// both of them draw a merged range over "the union of the member cell rects" — so a fill placed
/// from one projection and a text run placed from another would come apart on exactly the pages
/// where the projection is hard (<see cref="PageAxis.TryProject"/>'s OPEN-43 seam). Both axes and
/// the page's <see cref="MergePlacement"/> list are therefore computed here, once, and handed to
/// each layer rather than recomputed by it.
/// </para>
/// <para>
/// <b>The axes carry §6.1's repeated title band, and every layer draws it.</b>
/// <see cref="PageAxis.Of"/> lays the title band out before the body slice, so a body cell's offset
/// already includes the band's extent. Excel repeats the band whole (measured, FS-03 §7, §9.3, §12).
/// </para>
/// <para>
/// Pure over (sheet, page): no clock, no culture, no randomness (FS-00 §3 R3/R4).
/// </para>
/// </remarks>
/// <param name="Columns">The page's column axis — §6.1's repeated title columns, then the body strip.</param>
/// <param name="Rows">Its row axis, on the same terms.</param>
/// <param name="Merges">
/// Every §8.9 range the page draws part of, in §12's row-major order
/// (<see cref="MergeLayout.Page"/>).
/// </param>
/// <param name="TrimmedColumns">
/// What §8.8 has to know of the range: the area's own column edges where §4.2 derived the rectangle
/// (its first is always column <c>A</c>),
/// and <see langword="null"/> where §4.1's explicit area came from the file.
/// </param>
internal sealed record PageFrame(
    PageAxis Columns,
    PageAxis Rows,
    IReadOnlyList<MergePlacement> Merges,
    PageBand? TrimmedColumns)
{
    /// <summary>The widths of all columns, for what runs into the page from a column beside it; none for a page built without.</summary>
    internal SheetGrid? Grid { get; init; }

    /// <summary>Builds the frame for one page of one paginated sheet.</summary>
    /// <param name="sheet">The paginated sheet the page belongs to.</param>
    /// <param name="page">The page, as §6.5 placed it.</param>
    /// <param name="merges">The sheet's §8.9 layer, which answers which merged ranges this page draws.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static PageFrame Of(SheetPages sheet, PagePlacement page, MergeLayout merges)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(merges);

        AreaPages area = sheet.Areas[page.Slice.AreaIndex];
        SheetGrid grid = area.Grid;
        PageSlice slice = page.Slice;

        var columns = PageAxis.Of(
            slice.TitleCols ? sheet.Titles.Columns : null,
            new PageBand(slice.C1, slice.C2),
            column => CellContentLayout.ColumnWidth(grid, column),
            new PageBand(grid.Cols[0].Index, grid.Cols[^1].Index),
            grid.ColumnsBeside);
        var rows = PageAxis.Of(
            slice.TitleRows ? sheet.Titles.Rows : null,
            new PageBand(slice.R1, slice.R2),
            row => RowHeight(grid, row),
            new PageBand(grid.Rows[0].Index, grid.Rows[^1].Index),
            grid.RowsBeside);

        // What §8.8 has to know of the range: the area's own column edges, but only where §4.2 derived the
        // rectangle. §4.1's explicit area came from the file and its edge is step 3's page body.
        PageBand? trimmed = sheet.Regions.Source == PrintRegionSource.UsedRange
            ? new PageBand(area.Area.From.Col1, area.Area.To.Col1)
            : null;

        return new PageFrame(columns, rows, merges.Page(columns, rows), trimmed) { Grid = grid };
    }

    /// <summary>A row's §3 height from the grid, or zero for one the grid does not carry.</summary>
    /// <remarks>
    /// <c>private</c>, as it was on <see cref="PageContent"/> before the move: <see cref="Of"/> is
    /// its only caller and hands it the grid it just read off the area, so it needs no null guard
    /// either.
    /// </remarks>
    private static double RowHeight(SheetGrid grid, int row)
    {
        int at = row - grid.Rows[0].Index;
        return at >= 0 && at < grid.Rows.Count ? grid.Rows[at].HeightPt : 0.0;
    }
}
