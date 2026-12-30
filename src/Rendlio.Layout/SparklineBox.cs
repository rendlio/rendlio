using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §9.4's plot area and the constants that shape a sparkline's marks.
/// </summary>
/// <remarks>
/// <para><b>Measured</b> on Excel's own export (build 16.0.20625, workbook
/// <c>tools/oracle-probe/fs04-cf-paint-author.py</c>): host cells of 56 × 15, 113 × 30, 225 × 90 and
/// 338 × 159 pt, line, column and win/loss. Excel puts a sparkline on the page as a picture at 200
/// dots per inch, whose place and pixels were both read; a pixel is 0.36 pt.</para>
/// <para>Internal: every consumer is a sibling inside this assembly. The cell's rectangle is FS-03's
/// and arrives as an argument; which marks are drawn, and in what colour, is
/// <see cref="SparklinePlot"/>'s.</para>
/// </remarks>
internal static class SparklineBox
{
    /// <summary>§9.4's plot area inside the host cell: what stays free on the left, in points.</summary>
    internal const double LeftInsetPt = 0.46;

    /// <summary>What stays free on the right, in points.</summary>
    internal const double RightInsetPt = 1.34;

    /// <summary>What stays free at the top, in points.</summary>
    internal const double TopInsetPt = 1.32;

    /// <summary>What stays free at the bottom, in points.</summary>
    internal const double BottomInsetPt = 2.08;

    /// <summary>
    /// FS-04 §9.4's column and win/loss mark width as a divisor of the slot: the mark is
    /// <c>slot / 1.4</c> wide, centred in its slot — a gap width of 40 %.
    /// </summary>
    internal const double GapDivisor = 1.4;

    /// <summary>
    /// The part of the plot area's height §9.4 keeps between the baseline and the value nearest to it
    /// when all values have one sign: 1 %, for a column and for a line alike.
    /// </summary>
    /// <remarks>
    /// The axis is extended, not the mark: every value keeps its proportion on the longer axis. Read at
    /// five heights from 32 to 433 pixels; an earlier reading at one height took it for a constant.
    /// </remarks>
    internal const double FloorFraction = 0.01;

    /// <summary>FS-04 §9.4's x-axis stroke width, in points.</summary>
    internal const double AxisWidthPt = 0.96;

    private static readonly (double WeightPt, double DiagonalPt)[] MarkerDiagonals =
        [(1d, 2.88), (1.75, 5.2), (2.25, 5.9), (4.5, 7.9)];

    /// <summary>§9.5's marker, a square on its corner: the length of its diagonal, in points.</summary>
    /// <param name="lineWeightPt">The group's line weight.</param>
    /// <returns>The diagonal.</returns>
    /// <remarks>
    /// 2.88 pt up to a line of one point, and wider with the line above that: 5.2 at 1.75, 5.9 at 2.25 and
    /// 7.9 at 4.5. Between two of those it is read off the straight line through them, and beyond the last
    /// it goes on along the last one.
    /// </remarks>
    internal static double MarkerDiagonalPt(double lineWeightPt)
    {
        if (lineWeightPt <= MarkerDiagonals[0].WeightPt)
        {
            return MarkerDiagonals[0].DiagonalPt;
        }

        int upper = 1;
        while (upper < MarkerDiagonals.Length - 1 && lineWeightPt > MarkerDiagonals[upper].WeightPt)
        {
            upper++;
        }

        (double fromWeight, double fromDiagonal) = MarkerDiagonals[upper - 1];
        (double toWeight, double toDiagonal) = MarkerDiagonals[upper];
        return fromDiagonal
            + ((lineWeightPt - fromWeight) / (toWeight - fromWeight) * (toDiagonal - fromDiagonal));
    }

    /// <summary>FS-04 §9.4's plot area.</summary>
    /// <param name="cell">The host cell's rectangle in points; the union of a merged range.</param>
    /// <returns>Where the marks are laid out, in points; without extent in a cell too small for one.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="cell"/> has a non-finite corner or a negative or non-finite side.
    /// </exception>
    internal static IrRect PlotArea(IrRect cell)
    {
        if (!double.IsFinite(cell.X) || !double.IsFinite(cell.Y) || !double.IsFinite(cell.W)
            || !double.IsFinite(cell.H) || cell.W < 0 || cell.H < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cell),
                cell,
                "A cell rectangle has finite corners and non-negative sides (FS-00 §6, FS-08 §3).");
        }

        return new IrRect(
            cell.X + LeftInsetPt,
            cell.Y + TopInsetPt,
            Math.Max(0d, cell.W - LeftInsetPt - RightInsetPt),
            Math.Max(0d, cell.H - TopInsetPt - BottomInsetPt));
    }

    /// <summary>FS-04 §9.4's slot width: the plot area divided by the point count.</summary>
    /// <param name="plotWidth">The plot area's width, pt.</param>
    /// <param name="points">
    /// The number of points, <b>empty ones included</b> — §9.4: "a gap occupies its slot".
    /// </param>
    /// <returns>One slot's width, pt.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is not positive.</exception>
    internal static double Slot(double plotWidth, int points)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(points);
        return plotWidth / points;
    }
}
