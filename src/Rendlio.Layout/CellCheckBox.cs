using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>FS-03 §8.11: the check box that a cell shows in place of TRUE and FALSE.</summary>
/// <remarks>
/// Excel prints it as one letter: as wide as its size, standing on the foot of the line that a text in the font of the
/// cell would have. That is why it goes by the size and the colour of the font and by the alignment, and by nothing
/// else: not by the typeface, bold, an indent, a turn, wrapping, shrinking or the number format (measured).
/// </remarks>
internal static class CellCheckBox
{
    /// <summary>The detail of a check box that Excel does not print either (FS-03 §5.5).</summary>
    internal const string NotPrintedDetail =
        "Check box in a cell not drawn: its sheet prints in black and white or in draft quality, and Excel "
        + "prints no check box of such a sheet, nor TRUE or FALSE in its place, so nothing is missing.";

    // Where Excel's letter stands beside the place of a text, in pixels of the printer. The first two are the same on every
    // page; the third grows and shrinks with it.
    private const double LeftOfTextPx = 8.0;
    private const double AboveFootPx = 12.0;
    private const double InwardPx = 4.0;

    // Its lines, in parts of its size.
    private const double OuterRadius = 1.0 / 6.0;
    private const double Line = 1.0 / 9.0;
    private const double InnerRadius = 1.0 / 18.0;
    private const double TickHalfWidth = 0.051;

    /// <summary>Draws one box.</summary>
    /// <param name="site">The cell.</param>
    /// <param name="ticked">Its value.</param>
    /// <param name="font">Its font, with what a rule changes about it.</param>
    /// <param name="excel">The font as Excel measures it.</param>
    /// <param name="rowBaselinePt">The baseline of an empty row in it.</param>
    /// <returns>The box, and the cell's rectangle as its clip where it is not all inside.</returns>
    internal static CellContent Draw(CellSite site, bool ticked, CellFont font, ExcelFont excel, double rowBaselinePt)
    {
        double size = font.SizePt;
        var margins = CellMargins.Of(excel, size, site.Scale, divided: false);
        ContentEdge edge = site.Format.Alignment.Horizontal switch
        {
            HorizontalAlignment.Left => ContentEdge.Left,
            HorizontalAlignment.Right => ContentEdge.Right,
            _ => ContentEdge.Center,
        };
        double pixel = PrintedGrid.PrinterPixelPt / site.Scale;
        double inward = InwardPx * PrintedGrid.PrinterPixelPt;
        double left = ContentGeometry.HorizontalStart(
            edge, margins.LeftPt, site.WidthPt - margins.LeftPt - margins.RightPt, size, indentPt: 0.0)
            + edge switch
            {
                ContentEdge.Left => inward - (LeftOfTextPx * pixel),
                ContentEdge.Right => -inward - pixel,
                _ => margins.CenterShiftPt - (LeftOfTextPx * pixel),
            };

        var line = LineReach.Of(excel, size, VertAlignKind.Baseline, site.Scale);
        double foot = CellContentLayout.BaselineOfLine(site, line, rowBaselinePt) + line.DownPt;
        double top = foot - ((AboveFootPx + excel.PrintedOverhangPx(size * site.Scale)) * pixel) + inward - size;

        List<IrPathSeg> path = FigurePaths.Rounded(new IrRect(left, top, size, size), OuterRadius * size);
        path.AddRange(ticked
            ? Tick(left, top, size)
            : FigurePaths.Rounded(
                new IrRect(left + (Line * size), top + (Line * size), size * (1.0 - (2.0 * Line)), size * (1.0 - (2.0 * Line))),
                InnerRadius * size));

        var box = new IrRect(left, top, size, size);
        IrRect cell = CellContentLayout.OnPage(site, new IrRect(0.0, 0.0, site.WidthPt, site.HeightPt));
        bool inside = box.X >= cell.X && box.Y >= cell.Y && box.X + box.W <= cell.X + cell.W && box.Y + box.H <= cell.Y + cell.H;
        return new CellContent(
            [new IrFillPathOp(path, (font.Color ?? Rgba.Black).Value, IrFillRule.Evenodd)],
            inside ? null : cell,
            LineCount: 1,
            RotatedHeightPt: null,
            StackedHeightPt: null);
    }

    /// <summary>The tick, which is a hole in the box: two strokes at a right angle, each at 45 degrees, with round ends.</summary>
    private static List<IrPathSeg> Tick(double left, double top, double size)
    {
        // Along the first stroke, down to the right, and along the second, up to the right.
        double r = TickHalfWidth * size / Math.Sqrt(2.0);
        double k = ArrowheadGeometry.Kappa;
        (double X, double Y) from = At(0.229, 0.5145);
        (double X, double Y) corner = At(0.396, 0.681);
        (double X, double Y) to = At(0.7845, 0.2915);
        var path = new List<IrPathSeg>
        {
            new('M', [from.X + r, from.Y - r]),
            new('L', [corner.X, corner.Y - (2.0 * r)]),
            new('L', [to.X - r, to.Y - r]),
        };
        Quarter(to, (-1, -1), (1, -1));
        Quarter(to, (1, -1), (1, 1));
        path.Add(new('L', [corner.X + r, corner.Y + r]));
        Quarter(corner, (1, 1), (-1, 1));
        path.Add(new('L', [from.X - r, from.Y + r]));
        Quarter(from, (-1, 1), (-1, -1));
        Quarter(from, (-1, -1), (1, -1));
        path.Add(new('Z', []));
        return path;

        (double X, double Y) At(double x, double y) => (left + (x * size), top + (y * size));

        // A quarter of a circle around a point, from one of its corners to the next.
        void Quarter((double X, double Y) centre, (int X, int Y) start, (int X, int Y) end) => path.Add(new('C',
        [
            centre.X + (r * (start.X + (k * end.X))),
            centre.Y + (r * (start.Y + (k * end.Y))),
            centre.X + (r * (end.X + (k * start.X))),
            centre.Y + (r * (end.Y + (k * start.Y))),
            centre.X + (r * end.X),
            centre.Y + (r * end.Y),
        ]));
    }
}
