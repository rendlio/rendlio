using System.Globalization;
using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>Reads which rows a <c>sheetView</c> shows (FS-01 §3).</summary>
/// <remarks>
/// A value that is none is the default's and nothing is said of it: no page shows it, and it decides for a calculated workbook
/// alone which of its rows Excel fits first. Excel takes a zoom beyond its own 10 to 400 as it stands (measured with 0 to 500).
/// </remarks>
internal static class SheetWindowReader
{
    /// <summary>The highest zoom that is told from a higher one: no window then shows a second row.</summary>
    private const int MostZoom = 10_000;

    /// <summary>The highest pane that a number is read for, in points: more than any display has.</summary>
    private const double MostSplitPt = 100_000.0;

    /// <summary>Reads the element and its <c>pane</c>.</summary>
    /// <param name="reader">A reader positioned on a <c>sheetView</c>; left on its end tag.</param>
    /// <returns>What it says.</returns>
    internal static SheetWindow Read(XmlReader reader)
    {
        var window = new SheetWindow(
            TopRow(reader),
            int.TryParse(reader.GetAttribute("zoomScale"), NumberStyles.None, CultureInfo.InvariantCulture, out int zoom)
                ? Math.Min(zoom, MostZoom)
                : SheetWindow.Unspecified.ZoomPercent,
            reader.GetAttribute("showRowColHeaders")?.Trim() is not ("0" or "false"),
            Lower: null);

        XmlChildren.Each(reader, name =>
        {
            if (name == "pane" && window.Lower is null)
            {
                window = window with { Lower = ReadPane(reader) };
            }
        });

        return window;
    }

    /// <summary>A pane that divides the rows, or <see langword="null"/> for one that divides nothing but columns.</summary>
    private static LowerPane? ReadPane(XmlReader reader)
    {
        if (!double.TryParse(reader.GetAttribute("ySplit"), NumberStyles.Float, CultureInfo.InvariantCulture, out double split) || !(split > 0.0))
        {
            return null;
        }

        // Frozen it is a number of rows, and else a length in twentieths of a point.
        return reader.GetAttribute("state") is "frozen" or "frozenSplit"
            ? split >= 1.0 ? new LowerPane(TopRow(reader), (int)Math.Min(split, CellRef.MaxRow), 0.0) : null
            : new LowerPane(TopRow(reader), 0, Math.Min(split / 20.0, MostSplitPt));
    }

    private static int TopRow(XmlReader reader) =>
        A1Reference.TryParse(reader.GetAttribute("topLeftCell"), out _, out int row) == A1TokenKind.Cell ? row : 1;
}
