using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.10's rendering paragraph: how large one CF icon is, where it sits in its cell, how much of
/// it the cell shows, and how far it moves the value beside it.
/// </summary>
/// <remarks>
/// <para><b>Measured</b>, on Excel's own export (build 16.0.20625, workbook
/// <c>tools/oracle-probe/fs04-cf-paint-author.py</c>): seven font sizes from 6 to 36 pt, four row
/// heights, four vertical alignments, nine column widths. Excel places the glyph on a grid of 0.12 pt,
/// which is the accuracy of every number here.</para>
/// <para><b>The glyph grows with the font.</b> 12 pt, which earlier readings took for a constant, is
/// what the default 11 pt font gives.</para>
/// <para>Internal: every consumer is a sibling in this assembly.</para>
/// </remarks>
internal static class CfIconBox
{
    /// <summary>What §5.10 adds to the font size to get the side of the glyph's square box: 1 pt.</summary>
    internal const double SideOverFontPt = 1.0;

    /// <summary>§5.10's <c>top</c> inset: the box's top edge below the cell's, in points.</summary>
    internal const double TopInsetPt = 2.04;

    /// <summary>How far below the exact middle §5.10's <c>center</c> puts the box, in points.</summary>
    internal const double CenterDropPt = 0.72;

    /// <summary>How far above the cell's top edge the glyph may still show, in points.</summary>
    internal const double ShownAbovePt = 0.36;

    /// <summary>How far left of the exact middle a centred box stands when the value is hidden, in points.</summary>
    internal const double CenterShiftPt = 0.48;

    /// <summary>
    /// What a box at the right keeps from the cell's edge beyond <see cref="LeadingInsetPt"/>, in points.
    /// </summary>
    internal const double TrailingExtraPt = 1.09;

    /// <summary>What §5.10 cuts off before the cell's right and bottom edges, in points.</summary>
    internal const double ShownInsetPt = 0.48;

    /// <summary>
    /// §5.10's <c>bottom</c> inset by font size: the box's bottom edge above the cell's. No line runs
    /// through the seven readings, so the table is the rule and a size between two of them is
    /// interpolated.
    /// </summary>
    private static readonly (double FontPt, double InsetPt)[] BottomInsets =
        [(6, 2.40), (8, 1.80), (11, 0.96), (14, 1.20), (18, 1.08), (24, 1.44), (36, 2.16)];

    /// <summary>The side of the glyph's box — and how far the glyph moves left-aligned text.</summary>
    /// <param name="fontSizePt">The size of the cell's font.</param>
    /// <returns>The side in points.</returns>
    /// <remarks>
    /// One number for both, because Excel leaves no gap of its own between the two: the value starts
    /// where it would have started, plus the box (Open 18, resolved).
    /// </remarks>
    internal static double SidePt(double fontSizePt) => fontSizePt + SideOverFontPt;

    /// <summary>§5.10's leading inset: the box's left edge from the cell's.</summary>
    /// <param name="fontSizePt">The size of the cell's font.</param>
    /// <returns>The inset in points — 0.96 at the default 11 pt.</returns>
    internal static double LeadingInsetPt(double fontSizePt) => Math.Max(0d, (0.12 * fontSizePt) - 0.36);

    /// <summary>§5.10's <c>bottom</c> inset for a font size.</summary>
    /// <param name="fontSizePt">The size of the cell's font.</param>
    /// <returns>The inset in points — 0.96 at the default 11 pt.</returns>
    internal static double BottomInsetPt(double fontSizePt)
    {
        (double font, double inset) = BottomInsets[0];
        foreach ((double nextFont, double nextInset) in BottomInsets)
        {
            if (fontSizePt <= nextFont)
            {
                return nextFont == font
                    ? nextInset
                    : inset + ((nextInset - inset) * (fontSizePt - font) / (nextFont - font));
            }

            (font, inset) = (nextFont, nextInset);
        }

        return inset;
    }

    /// <summary>The box FS-04 §5.10 draws one glyph into.</summary>
    /// <param name="cell">The cell's rectangle in points, top-left origin (FS-00 §6, FS-03 §9).</param>
    /// <param name="alignment">The cell's alignment: §5.10 places the glyph by it.</param>
    /// <param name="alone">
    /// Whether the rule hides the value. The glyph then stands where the value would; beside a value it
    /// is always at the left.
    /// </param>
    /// <param name="fontSizePt">The size of the cell's font.</param>
    /// <returns>The box, a square, which may reach past the cell — see <see cref="Shown"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="cell"/> has a non-finite corner or a negative or non-finite side,
    /// <paramref name="fontSizePt"/> is not finite and above zero, or the vertical alignment is not one
    /// of <see cref="VerticalAlignment"/>'s five values.
    /// </exception>
    /// <remarks>
    /// The box shrinks with neither the row nor the column: one too small for it shows a part of it.
    /// <c>center</c> and <c>right</c> are the only horizontal alignments that move it, and an indent does
    /// not (measured at 8, 11 and 18 pt under eleven alignments). Of the vertical ones <c>justify</c>
    /// is drawn where <c>bottom</c> is, measured, although the cell's text stands at the top;
    /// <c>distributed</c> was not measured and is read the same way, as FS-03 §8.2 reads the two alike.
    /// </remarks>
    internal static IrRect Of(IrRect cell, CellAlignment alignment, bool alone, double fontSizePt)
    {
        ArgumentNullException.ThrowIfNull(alignment);

        if (!double.IsFinite(cell.X) || !double.IsFinite(cell.Y) || !double.IsFinite(cell.W)
            || !double.IsFinite(cell.H) || cell.W < 0 || cell.H < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cell),
                cell,
                "A cell rectangle has finite corners and non-negative sides (FS-00 §6, FS-08 §3).");
        }

        if (!double.IsFinite(fontSizePt) || fontSizePt <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fontSizePt),
                fontSizePt,
                "A font size is finite and above zero (FS-01 §6.4).");
        }

        double side = SidePt(fontSizePt);
        double top = alignment.Vertical switch
        {
            VerticalAlignment.Top => cell.Y + TopInsetPt,
            VerticalAlignment.Center => cell.Y + ((cell.H - side) / 2d) + CenterDropPt,
            VerticalAlignment.Bottom
                or VerticalAlignment.Justify
                or VerticalAlignment.Distributed => cell.Y + cell.H - BottomInsetPt(fontSizePt) - side,
            _ => throw new ArgumentOutOfRangeException(
                nameof(alignment),
                alignment.Vertical,
                "Not one of FS-01 §6.8's five ST_VerticalAlignment values."),
        };

        // The leading edge is the left one at M1, the restriction FS-04 §5.9 states for a data bar.
        double inset = LeadingInsetPt(fontSizePt);
        double left = alone ? alignment.Horizontal switch
        {
            HorizontalAlignment.Center => ((cell.W - side) / 2d) - CenterShiftPt,
            HorizontalAlignment.Right => cell.W - side - inset - TrailingExtraPt,
            _ => inset,
        } : inset;

        return new IrRect(cell.X + left, top, side, side);
    }

    /// <summary>The part of a cell an icon shows in; what of the box lies outside it is cut off.</summary>
    /// <param name="cell">The cell's rectangle in points.</param>
    /// <returns>The part, which starts a little above the cell and ends a little inside it.</returns>
    /// <remarks>
    /// Cut and not squeezed: the glyph in a 9 pt row is a circle with its top missing (Open 19,
    /// resolved).
    /// </remarks>
    internal static IrRect Shown(IrRect cell) => new(
        cell.X,
        cell.Y - ShownAbovePt,
        Math.Max(0d, cell.W - ShownInsetPt),
        Math.Max(0d, cell.H - ShownInsetPt + ShownAbovePt));
}
