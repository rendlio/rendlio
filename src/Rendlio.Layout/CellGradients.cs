using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The gradients of cells as FS-01 §6.5 measured them: the stops as Excel reads them, how the colours run
/// over a cell, and the bands they are painted with.
/// </summary>
/// <remarks>
/// <para>
/// <b>The stops are read in their own way.</b> Where none stands at an end of the way, the colour there is
/// black: a gradient from 0.2 to 0.8 begins and ends in black. Two at one place are a hard edge, and there the
/// one written last ends the way before it and the one written first begins the way after it. Between two
/// stops the colour runs in a straight line, channel by channel, never as the bell of a shape's two stops.
/// </para>
/// <para>
/// <b>A linear one runs over the cell as if the cell were a square.</b> At 45° the line of one colour is the
/// cell's own diagonal, which is what <see cref="GradientBandLayout.Linear"/> calls scaled. A path begins at a
/// rectangle whose four edges are all measured from the cell's left and top, and an edge that is stated on
/// the wrong side of its opposite one lies on it.
/// </para>
/// </remarks>
internal static class CellGradients
{
    /// <summary>The most bands one page's gradients share.</summary>
    /// <remarks>
    /// Our number, not Excel's: a fill of its own for each band of each cell would make a page of ten thousand
    /// gradient cells a hundred megabytes. A page of a thousand cells still has twenty for each.
    /// </remarks>
    internal const int PageBands = 20_000;

    /// <summary>The most bands the cells of one document share, whatever its pages are.</summary>
    internal const int DocumentBands = 400_000;

    /// <summary>A gradient as the bands take it.</summary>
    /// <param name="fill">The fill.</param>
    /// <returns>Its stops, in order and from one end to the other, and how it runs over a cell.</returns>
    internal static BandedGradient Banded(Fill.Gradient fill)
    {
        ArgumentNullException.ThrowIfNull(fill);

        // Turned round first and then sorted by a sort that keeps the order of equals: the last one written at a
        // place is the first one met on the way to it.
        List<GradientBandStop> stops =
        [
            .. fill.Stops
                .Reverse()
                .OrderBy(static stop => stop.Position)
                .Select(static stop => new GradientBandStop(stop.Position, stop.Color.ToOpaque())),
        ];

        if (stops.Count == 0 || stops[0].Position > 0.0)
        {
            stops.Insert(0, new GradientBandStop(0.0, Rgba.Black));
        }

        if (stops[^1].Position < 1.0)
        {
            stops.Add(new GradientBandStop(1.0, Rgba.Black));
        }

        GradientBandLayout layout = fill.Type == GradientType.Linear
            ? new GradientBandLayout.Linear((fill.Degree % 360.0) * DegreeTrig.UnitsPerDegree, Scaled: true)
            : new GradientBandLayout.Concentric(new GradientInsets(
                fill.Left,
                fill.Top,
                1.0 - Math.Max(fill.Left, fill.Right),
                1.0 - Math.Max(fill.Top, fill.Bottom)));

        return new BandedGradient([.. stops], layout, Straight: true);
    }

    /// <summary>Whether every column of the cell looks the same, so that neighbours in a row are one area.</summary>
    /// <param name="fill">The fill.</param>
    /// <returns><see langword="true"/> for a linear one that runs straight down or straight up.</returns>
    internal static bool RunsDown(Fill.Gradient fill) =>
        fill.Type == GradientType.Linear && Math.Abs(fill.Degree % 180.0) == 90.0;

    /// <summary>Whether every row of the cell looks the same, so that neighbours in a column are one area.</summary>
    /// <param name="fill">The fill.</param>
    /// <returns><see langword="true"/> for a linear one that runs straight to the right or to the left.</returns>
    internal static bool RunsAcross(Fill.Gradient fill) =>
        fill.Type == GradientType.Linear && fill.Degree % 180.0 == 0.0;

    /// <summary>The corners of a rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <returns>All four, one after the other.</returns>
    internal static ImmutableArray<(double X, double Y)> Corners(IrRect rect) =>
    [
        (rect.X, rect.Y),
        (rect.X + rect.W, rect.Y),
        (rect.X + rect.W, rect.Y + rect.H),
        (rect.X, rect.Y + rect.H),
    ];

    /// <summary>Paints a gradient over a cell, level or leaning.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="box">The rectangle it is laid over, on the page.</param>
    /// <param name="outline">The corners of the part of it that is painted, on the page.</param>
    /// <param name="count">How many bands.</param>
    /// <param name="ops">Where the ops go.</param>
    internal static void Paint(BandedGradient gradient, IrRect box, ImmutableArray<(double X, double Y)> outline, int count, List<IrOp> ops)
    {
        int over = GradientBands.OverFor(gradient, box, count);
        foreach (GradientBand band in GradientBands.Band(gradient, box, [outline], count, over))
        {
            if (!band.IsEmpty)
            {
                ops.Add(BandFill.Op(band.Painted, band.Color));
            }
        }
    }
}
