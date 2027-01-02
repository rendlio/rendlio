using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// What the pages of a sheet show of it: each its own cells, and the rows and the columns that it repeats. What is drawn
/// over a page break stands in the document once for every one of them.
/// </summary>
internal sealed class SheetWindows
{
    // By the columns that they show: where the windows over them begin, and where they end, each from the top down.
    private readonly (double Left, double Right, double[] Tops, double[] Bottoms)[] _columns;

    /// <summary>The longest way straight across a page, as far as its two sides together, in points.</summary>
    internal double LongestPt { get; }

    /// <summary>Some windows.</summary>
    /// <param name="windows">What each page shows, in sheet points.</param>
    internal SheetWindows(IReadOnlyList<IrRect> windows)
    {
        _columns =
        [
            .. windows.GroupBy(static window => ((NumberKey)window.X, (NumberKey)window.W)).Select(static column => (
                column.Key.Item1.Number,
                column.Key.Item1.Number + column.Key.Item2.Number,
                column.Select(static window => window.Y).Order().ToArray(),
                column.Select(static window => window.Y + window.H).Order().ToArray())),
        ];
        LongestPt = windows.Select(static window => window.W + window.H).DefaultIfEmpty().Max();
    }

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

    /// <summary>How many windows show something of a box. What only touches one is not in it.</summary>
    /// <param name="box">The box, in sheet points.</param>
    internal int Count(IrRect box)
    {
        int shown = 0;
        foreach ((double left, double right, double[] tops, double[] bottoms) in _columns)
        {
            if (box.X < right && left < box.X + box.W)
            {
                // Those that begin above its foot, without those that end above its head.
                shown += Before(tops, box.Y + box.H, orAt: false) - Before(bottoms, box.Y, orAt: true);
            }
        }

        return shown;
    }

    // How many of some rising numbers are less than one, or as much.
    private static int Before(double[] rising, double number, bool orAt)
    {
        (int from, int to) = (0, rising.Length);
        while (from < to)
        {
            int middle = (from + to) / 2;
            (from, to) = rising[middle] < number || (orAt && rising[middle] == number) ? (middle + 1, to) : (from, middle);
        }

        return from;
    }
}
