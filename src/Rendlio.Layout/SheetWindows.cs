using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// What the pages of a sheet show of it: each its own cells, and the rows and the columns that it repeats. What is drawn
/// over a page break stands in the document once for every one of them.
/// </summary>
/// <param name="windows">What each page shows, in sheet points.</param>
internal sealed class SheetWindows(IReadOnlyList<IrRect> windows)
{
    private readonly IReadOnlyList<IrRect> _windows = windows;

    /// <summary>The windows of a sheet's pages.</summary>
    /// <param name="sheet">The sheet, paginated.</param>
    /// <param name="metrics">Its offsets, as they are printed.</param>
    internal static SheetWindows Of(SheetPages sheet, SheetAxisMetrics metrics)
    {
        List<IrRect> windows = [];
        foreach (AreaPages area in sheet.Areas)
        {
            (int top, int bottom) = (area.Rows.FirstTitleIndex, area.Rows.LastTitleIndex);
            (int left, int right) = (area.Columns.FirstTitleIndex, area.Columns.LastTitleIndex);
            foreach (PageSlice slice in area.Pages.Select(static page => page.Slice))
            {
                windows.Add(DrawingLayer.Bounds(metrics, slice.C1, slice.C2, slice.R1, slice.R2));
                if (slice.TitleRows)
                {
                    windows.Add(DrawingLayer.Bounds(metrics, slice.C1, slice.C2, top, bottom));
                }

                if (slice.TitleCols)
                {
                    windows.Add(DrawingLayer.Bounds(metrics, left, right, slice.R1, slice.R2));
                }

                if (slice.TitleRows && slice.TitleCols)
                {
                    windows.Add(DrawingLayer.Bounds(metrics, left, right, top, bottom));
                }
            }
        }

        return new SheetWindows(windows);
    }

    /// <summary>How many windows show a letter that stands somewhere in a part of the sheet, on the average.</summary>
    /// <param name="part">The part, in sheet points.</param>
    /// <param name="width">How wide the letter is.</param>
    /// <param name="height">How high it is.</param>
    /// <returns>One where a single page shows all of the part; less where some of it is on no page.</returns>
    internal double Showing(IrRect part, double width, double height)
    {
        double shown = 0.0;
        foreach (IrRect window in _windows)
        {
            shown += Share(part.X, part.W, window.X, window.W, width) * Share(part.Y, part.H, window.Y, window.H, height);
        }

        return shown;
    }

    // Which share of the letters along one side a window shows, those that its edges cut among them.
    private static double Share(double from, double length, double start, double extent, double letter)
    {
        double common = Math.Min(from + length, start + extent) - Math.Max(from, start);
        return length > 0.0
            ? common > 0.0 ? Math.Min(1.0, (common + letter) / length) : 0.0
            : common >= 0.0 ? 1.0 : 0.0;
    }
}
