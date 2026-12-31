using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The ops a data bar and an icon draw in one cell: §5.9's and §5.10's geometry put into the rectangle
/// FS-03 gives the cell.
/// </summary>
/// <remarks>
/// <para><b>Two members, because FS-03 §12 has two places for them.</b> FS-04 §7's order inside the
/// cell is fill, bar, icon, text. The fill is the cell's own, base or claimed, and §12's layer 3 draws
/// it (<see cref="SheetFills"/>); the bar is layer 4's (<see cref="ConditionalFormatLayer"/>); the icon
/// is layer 6's, under the cell's text (<see cref="PageContent"/>). The borders come between the last
/// two.</para>
/// <para><b>Two spaces.</b> A bar is laid out on the page, because the print scale does not reach the
/// frame round it. An icon is laid out in sheet space beside the cell's text and moved to the page with
/// it, because its size is the font's.</para>
/// <para>Pure: no clock, no culture, no randomness (FS-00 §3 R3/R4).</para>
/// </remarks>
internal static class CfCellPaint
{
    /// <summary>§5.9's bar in one cell, in the section's own order: strips, outline, axis line.</summary>
    /// <param name="cell">The cell's rectangle on the page, in points; the union of a merged range (FS-03 §8.9).</param>
    /// <param name="plan">The bar the cell has.</param>
    /// <param name="scale">The print scale, which the axis line's width and dashes take part in.</param>
    /// <returns>The ops; empty for a bar that has neither length nor axis.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para><b>The order is normative.</b> The outline lies over the strips, and the axis over both.</para>
    /// <para><b>A strip runs under the next one.</b> Strips laid edge to edge leave a line of the paper's
    /// colour at every joint a viewer smooths, sixty-three of them across one bar. One strip further is
    /// enough, and no more is right: what lies over the bar's upper and lower edge is smoothed there as
    /// often as it is painted.</para>
    /// </remarks>
    internal static IReadOnlyList<IrOp> DataBar(IrRect cell, CfDataBarPlan plan, double scale = 1d)
    {
        CfDataBarGeometry geometry = CfDataBar.Build(plan, cell.W, cell.H);
        double top = cell.Y + geometry.Top;
        double height = geometry.Bottom - geometry.Top;
        var ops = new List<IrOp>(geometry.Bands.Count + 3);

        for (int at = 0; at < geometry.Bands.Count; at++)
        {
            CfBarBand band = geometry.Bands[at];
            CfBarBand under = geometry.Bands[Math.Min(at + 1, geometry.Bands.Count - 1)];
            double left = Math.Min(band.Left, under.Left);
            double right = Math.Max(band.Right, under.Right);
            ops.Add(new IrFillRectOp(new IrRect(cell.X + left, top, right - left, height), band.Fill.Value));
        }

        if (geometry.Outline is Rgba outline)
        {
            // Inside the bar, as Excel draws it: the stroke's outer edge is the bar's own. A bar narrower
            // or lower than two strokes is all outline.
            double inset = Math.Min(CfDataBar.BorderWidthPt, Math.Min(geometry.End - geometry.Start, height)) / 2d;
            ops.Add(new IrStrokePathOp(
                Rectangle(
                    cell.X + geometry.Start + inset,
                    top + inset,
                    cell.X + geometry.End - inset,
                    top + height - inset),
                outline.Value,
                2d * inset));
        }

        if (geometry.Axis is CfBarAxis axis)
        {
            Axis(ops, cell.X + axis.X, cell.Y, cell.Y + cell.H, axis.Color.Value, scale);
        }

        return ops;
    }

    /// <summary>
    /// The axis line over the whole height of the cell and not the bar's, on the page's dashes: the rest
    /// of a dash that began above the cell, then the pattern from the first one that begins in it.
    /// </summary>
    private static void Axis(List<IrOp> ops, double x, double top, double bottom, uint color, double scale)
    {
        double dash = scale * CfDataBar.AxisDashPt[0];
        double period = dash + (scale * CfDataBar.AxisDashPt[1]);
        double phase = scale * CfDataBar.AxisDashPhasePt;
        double width = scale * CfDataBar.AxisWidthPt;

        double first = phase + (Math.Ceiling((top - phase) / period) * period);
        double rest = Math.Min(first - period + dash, bottom);
        if (rest - top > LayoutConstants.Eps)
        {
            ops.Add(new IrLineOp(x, top, x, rest, color, width));
        }

        if (bottom - first > LayoutConstants.Eps)
        {
            ops.Add(new IrLineOp(
                x,
                first,
                x,
                bottom,
                color,
                width,
                scale == 1d ? CfDataBar.AxisDashPt : [dash, period - dash]));
        }
    }

    /// <summary>§5.10's glyph in one cell, cut off where the cell ends.</summary>
    /// <param name="cell">The cell's rectangle in points.</param>
    /// <param name="plan">The icon the cell has.</param>
    /// <param name="alignment">The cell's resolved alignment.</param>
    /// <param name="fontSizePt">The size of the cell's font, which §5.10 sizes the glyph by.</param>
    /// <returns>
    /// One fill per layer of the glyph, inside a clip when the box reaches past what the cell shows of
    /// it; empty when the cell shows none.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<IrOp> Icon(
        IrRect cell,
        CfIconPlan plan,
        CellAlignment alignment,
        double fontSizePt)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.IconId == CfIconSelection.NoIcon)
        {
            return [];
        }

        IrRect box = CfIconBox.Of(cell, alignment, !plan.Icons.ShowValue, fontSizePt);
        IrRect shown = CfIconBox.Shown(cell);
        double left = Math.Max(box.X, shown.X);
        double top = Math.Max(box.Y, shown.Y);
        double right = Math.Min(box.X + box.W, shown.X + shown.W);
        double bottom = Math.Min(box.Y + box.H, shown.Y + shown.H);
        if (right <= left || bottom <= top)
        {
            return [];
        }

        IReadOnlyList<IrFillPathOp> glyph = CfIconSelection.Glyph(plan.IconId).ToFillPathOps(box);
        bool whole = right - left >= box.W - LayoutConstants.Eps && bottom - top >= box.H - LayoutConstants.Eps;

        return whole
            ? glyph
            :
            [
                new IrSaveOp(),
                new IrClipRectOp(new IrRect(left, top, right - left, bottom - top)),
                .. glyph,
                new IrRestoreOp(),
            ];
    }

    /// <summary>A closed rectangle in the FS-08 §3.1 path subset, which has no rectangle of its own.</summary>
    private static IrPathSeg[] Rectangle(double left, double top, double right, double bottom) =>
    [
        new('M', [left, top]),
        new('L', [right, top]),
        new('L', [right, bottom]),
        new('L', [left, bottom]),
        new('Z', []),
    ];
}
