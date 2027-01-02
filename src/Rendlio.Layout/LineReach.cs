using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>FS-03 §8.3: how far a line of a cell's text reaches above and below its baseline.</summary>
/// <remarks>
/// A line is as high as its highest run and as deep as its deepest, so one large word makes room for itself and for no
/// other line (measured). Both hold what the printed line of a font leaves free above and below its letters.
/// </remarks>
/// <param name="UpPt">Above the baseline, in points of the sheet.</param>
/// <param name="DownPt">Below it.</param>
internal readonly record struct LineReach(double UpPt, double DownPt)
{
    /// <summary>What a printed line leaves free above its letters, and below them, in printer pixels.</summary>
    internal const int PaddingPx = 4;

    /// <summary>The height of the line.</summary>
    internal double HeightPt => UpPt + DownPt;

    /// <summary>The reach of one run.</summary>
    /// <param name="font">The run's font as Excel measures it.</param>
    /// <param name="sizePt">The size the run states.</param>
    /// <param name="raised">Whether it stands above or below the line, two thirds as large.</param>
    /// <param name="scale">The page's scale; 1 for a cell that is laid out at full size.</param>
    /// <param name="underline">Its underline: an accounting one has room of its own below the line.</param>
    /// <returns>The reach.</returns>
    internal static LineReach Of(ExcelFont font, double sizePt, VertAlignKind raised, double scale, UnderlineKind underline = UnderlineKind.None)
    {
        ArgumentNullException.ThrowIfNull(font);

        double pixel = PrintedGrid.PrinterPixelPt / scale;
        var placement = RunPlacement.Of(raised, sizePt);
        double printed = placement.EffectiveSizePt * scale;
        int up = font.PrintedUpPx(printed);
        return new LineReach(
            (up * pixel) - placement.YBaselinePt,
            ((font.PrintedLinePx(printed) - up + font.PrintedUnderlinePx(sizePt * scale, underline)) * pixel) + placement.YBaselinePt);
    }

    /// <summary>The reach of a line that holds both.</summary>
    /// <param name="other">Another run's.</param>
    /// <returns>The larger of the two, above and below.</returns>
    internal LineReach With(LineReach other) => new(Math.Max(UpPt, other.UpPt), Math.Max(DownPt, other.DownPt));
}
