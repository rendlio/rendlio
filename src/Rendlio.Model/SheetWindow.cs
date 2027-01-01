namespace Rendlio.Model;

/// <summary>
/// What a sheet's first <c>sheetView</c> shows of its rows when Excel opens the workbook (FS-01 §3). Nothing of it is on a
/// page; it decides which rows Excel fits before it calculates (FS-03 §3.2).
/// </summary>
/// <param name="TopRow1">The first row (<c>@topLeftCell</c>), which is that of the upper pane where there are two.</param>
/// <param name="ZoomPercent"><c>@zoomScale</c>, 10 to 400 where Excel wrote it.</param>
/// <param name="HasHeadings"><c>@showRowColHeaders</c>: whether the letters of the columns stand above the rows.</param>
/// <param name="Lower">The pane below another one, or <see langword="null"/> for a window that is not divided.</param>
public sealed record SheetWindow(int TopRow1, int ZoomPercent, bool HasHeadings, LowerPane? Lower)
{
    /// <summary>The window of a sheet that says nothing about it.</summary>
    public static SheetWindow Unspecified { get; } = new(1, 100, true, null);
}

/// <summary>The lower pane of a window (<c>sheetView/pane</c>).</summary>
/// <param name="TopRow1">Its first row (<c>@topLeftCell</c>).</param>
/// <param name="FrozenRows">How many rows are frozen above it (<c>@ySplit</c>), or 0 where nothing is frozen.</param>
/// <param name="SplitPt">How high the pane above it is where nothing is frozen, in points.</param>
public sealed record LowerPane(int TopRow1, int FrozenRows, double SplitPt);
