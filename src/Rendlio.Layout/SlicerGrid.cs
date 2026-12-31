using System.Collections.Frozen;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Where the header and the buttons of a slicer stand, in points from the upper left corner of its frame (FS-03 §14.2).
/// </summary>
/// <remarks>Every distance was read off Excel's own pages, at 100 %; at any other scale all of them shrink with it.</remarks>
internal sealed record SlicerGrid
{
    /// <summary>The room between the frame and what stands in it.</summary>
    internal const double Inset = 6.75;

    /// <summary>How far the text of a button begins inside the button, on either side.</summary>
    internal const double TextInset = 6.75;

    /// <summary>Where the caption begins.</summary>
    internal const double CaptionX = 6.72;

    /// <summary>The room at the right of the caption, where the screen has the button that takes the filter off.</summary>
    internal const double CaptionEnd = 46.5;

    /// <summary>How far a text may stand out of its room before Excel cuts it: two dots of the printer.</summary>
    internal const double TextTolerance = 0.24;

    /// <summary>The room between two buttons, across and down.</summary>
    internal const double Gap = 2.25;

    /// <summary>The room between the header and the first button.</summary>
    internal const double UnderHeader = 3.72;

    /// <summary>Where the first button of a slicer without a header begins.</summary>
    internal const double NoHeader = 6.72;

    /// <summary>What a scroll bar takes from the buttons.</summary>
    internal const double ScrollBarRoom = 16.5;

    /// <summary>How wide the track of the scroll bar is.</summary>
    internal const double ScrollBarWidth = 13.5;

    /// <summary>How far the buttons may stand out below before Excel shows a scroll bar.</summary>
    private const double Tolerance = 0.5;

    /// <summary>The printer dots a header is high at least.</summary>
    private const double LeastHeader = 144.0;

    /// <summary>The printer dots a header is lower whose font is not bold.</summary>
    private const double NotBold = 5.5;

    /// <summary>
    /// The heights of a header in printer dots by its font, in bold, at the sizes it was read at. Between two of them and
    /// beyond the last it is a straight line.
    /// </summary>
    private static readonly FrozenDictionary<string, (double SizePt, double Dots)[]> Headers =
        new Dictionary<string, (double SizePt, double Dots)[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Aptos"] = [(11, 180), (20, 306)],
            ["Aptos Display"] = [(11, 180), (20, 306)],
            ["Aptos Narrow"] = [(9, 152), (10, 165), (11, 180), (12, 194), (14, 222), (16, 249), (20, 307)],
            ["Arial"] = [(10, 154), (11, 168.5), (12, 180), (13, 192), (14, 205), (16, 230), (18, 257), (20, 282), (24, 334), (28, 385), (36, 479), (48, 629), (60, 780)],
            ["Calibri"] = [(10, 157), (11, 171.5), (12, 184), (14, 210), (16, 237), (18, 264), (20, 290), (24, 342), (28, 395), (36, 502)],
            ["Cambria"] = [(11, 170), (12, 184), (20, 290)],
            ["Candara"] = [(11, 171.5), (20, 290)],
            ["Century Gothic"] = [(11, 173), (20, 301)],
            ["Consolas"] = [(11, 166), (20, 281)],
            ["Constantia"] = [(11, 171), (20, 290)],
            ["Corbel"] = [(11, 171), (20, 290)],
            ["Courier New"] = [(11, 153), (20, 260)],
            ["Franklin Gothic Medium"] = [(11, 171), (20, 290)],
            ["Garamond"] = [(11, 156), (20, 265)],
            ["Georgia"] = [(11, 166), (20, 280)],
            ["Gill Sans MT"] = [(11, 185), (20, 316)],
            ["Rockwell"] = [(11, 168), (20, 286)],
            ["Segoe UI"] = [(10, 174), (11, 190), (12, 204), (20, 323)],
            ["Tahoma"] = [(10, 164), (11, 178), (20, 303)],
            ["Times New Roman"] = [(10, 150), (11, 165), (12, 179), (14, 204), (18, 254), (20, 280), (24, 330), (28, 380), (36, 470), (48, 619)],
            ["Trebuchet MS"] = [(11, 177), (20, 298)],
            ["Tw Cen MT"] = [(11, 165), (20, 281)],
            ["Verdana"] = [(10, 164), (11, 180), (20, 303)],
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>How high the header is; 0 for a slicer without one.</summary>
    internal required double Header { get; init; }

    /// <summary>Where the first row of buttons begins.</summary>
    internal required double Top { get; init; }

    /// <summary>What the buttons are cut at below.</summary>
    internal required double Bottom { get; init; }

    /// <summary>How many buttons stand side by side.</summary>
    internal required int Columns { get; init; }

    /// <summary>How wide a button is; 0 or less when there is no room for one.</summary>
    internal required double ButtonWidth { get; init; }

    /// <summary>How high a button is.</summary>
    internal required double ButtonHeight { get; init; }

    /// <summary>Whether the buttons do not all fit, so that Excel prints the track of a scroll bar.</summary>
    internal required bool Scrolls { get; init; }

    /// <summary>The first button in view.</summary>
    internal required int First { get; init; }

    /// <summary>How many buttons are in view, the last row of them perhaps in part.</summary>
    internal required int Count { get; init; }

    /// <summary>Whether the header of this font was read off Excel's pages.</summary>
    /// <param name="family">The font.</param>
    /// <returns><see langword="false"/> for one whose height <see cref="HeaderPt"/> works out.</returns>
    internal static bool IsMeasured(string family) => Headers.ContainsKey(family);

    /// <summary>How high the header of a slicer is.</summary>
    /// <param name="font">The font of the caption.</param>
    /// <param name="ascent">How high it reaches, in points.</param>
    /// <param name="descent">How deep, in points.</param>
    /// <returns>The height in points.</returns>
    internal static double HeaderPt(CellFont font, double ascent, double descent)
    {
        double dots = Headers.TryGetValue(font.Key.Family, out (double SizePt, double Dots)[]? read)
            ? Between(read, font.SizePt)
            : 25.6 + (((1.49 * ascent) - (0.2535 * descent) + (0.235 * font.SizePt)) / BorderStroke.PrinterPixelPt);
        return Math.Max(LeastHeader, dots - (font.Key.Bold ? 0.0 : NotBold)) * BorderStroke.PrinterPixelPt;
    }

    /// <summary>The value at a size, on the line through the two readings beside it.</summary>
    private static double Between((double SizePt, double Dots)[] read, double sizePt)
    {
        int above = Array.FindIndex(read, one => one.SizePt >= sizePt);
        int at = Math.Clamp(above < 0 ? read.Length - 1 : above, 1, read.Length - 1);
        ((double low, double from), (double high, double to)) = (read[at - 1], read[at]);
        return from + ((sizePt - low) * (to - from) / (high - low));
    }

    /// <summary>Lays the buttons out.</summary>
    /// <param name="slicer">The slicer.</param>
    /// <param name="buttons">How many buttons it has.</param>
    /// <param name="width">The width of its frame.</param>
    /// <param name="height">The height of its frame.</param>
    /// <param name="header">The height of its header; 0 when it has none.</param>
    /// <returns>The places.</returns>
    internal static SlicerGrid Of(Slicer slicer, int buttons, double width, double height, double header)
    {
        double top = header > 0.0 ? header + UnderHeader : NoHeader;
        double room = height - Inset - top;
        double pitch = slicer.RowHeightPt + Gap;
        long rows = ((long)buttons + slicer.Columns - 1) / slicer.Columns;
        bool scrolls = (rows * pitch) - Gap > room + Tolerance;
        double across = width - (2.0 * Inset) - (scrolls ? ScrollBarRoom : 0.0);

        // Measured: the list is never scrolled further than to its last full row.
        long full = Math.Max(1L, (long)Math.Floor((room + Gap + Tolerance) / pitch));
        long first = scrolls ? Math.Min(slicer.FirstItem / slicer.Columns, Math.Max(0L, rows - full)) : 0L;
        double buttonWidth = (across - (Gap * (slicer.Columns - 1))) / slicer.Columns;
        long shown = buttonWidth > 0.0 && room > 0.0
            ? Math.Min(rows - first, (long)Math.Ceiling((room + Tolerance) / pitch))
            : 0L;
        return new SlicerGrid
        {
            Header = header,
            Top = top,
            Bottom = height - Inset,
            Columns = slicer.Columns,
            ButtonWidth = buttonWidth,
            ButtonHeight = slicer.RowHeightPt,
            Scrolls = scrolls,
            First = (int)(first * slicer.Columns),
            Count = (int)Math.Clamp(Math.Min(buttons, (first + shown) * slicer.Columns) - (first * slicer.Columns), 0L, buttons),
        };
    }

    /// <summary>The place of one of the buttons in view.</summary>
    /// <param name="at">Its number among them.</param>
    /// <returns>The box.</returns>
    internal IrRect Button(int at) => new(
        Inset + (at % Columns * (ButtonWidth + Gap)),
        Top + (at / Columns * (ButtonHeight + Gap)),
        ButtonWidth,
        ButtonHeight);
}
