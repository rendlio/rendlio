using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §9.4's two frames — the plot box and the plot area inside it — and the five constants that
/// shape a sparkline's marks.
/// </summary>
/// <remarks>
/// <para><b>Measured, and the ones that are not say so.</b> Every ratio here came off the Open
/// probe's exported rasters (evidence <c>docs/internal/oracle-probes/FS-04-sparklines.md</c> §4.3):
/// <see cref="GapDivisor"/> at four independent point counts, <see cref="MinColumnPt"/> as a floor
/// the plot is compressed to make room for rather than clamped at. The two <b>insets</b> and
/// <see cref="MarkerSidePt"/> are measured in the raster's own frame, whose mapping to a cell is
/// FS-04 <b>Open 38</b> — which is exactly why §9.6 reports a sparkline <c>approximated</c> and why
/// these are named constants rather than literals at a call site.</para>
/// <para><b>Internal, like <see cref="CfIconBox"/>'s.</b> Same reason, and it applies harder here: a
/// number that Open 38 may move is a number that must not be on a published surface. Every consumer
/// is a sibling inside this assembly.</para>
/// <para><b>What it does not decide.</b> The cell rectangle and its interior are FS-03's (FS-00 §6,
/// FS-03 §8.1) and arrive as an argument; which marks are drawn, and in what colour, is
/// <see cref="SparklinePlot"/>'s.</para>
/// </remarks>
internal static class SparklineBox
{
    /// <summary>FS-04 §9.4's horizontal plot-area inset, <b>0.72 pt</b> at each edge.</summary>
    internal const double InsetXPt = 0.72;

    /// <summary>FS-04 §9.4's vertical plot-area inset, <b>1.44 pt</b> at each edge.</summary>
    internal const double InsetYPt = 1.44;

    /// <summary>
    /// FS-04 §9.4's column and win/loss mark width as a divisor of the slot: the mark is
    /// <c>slot / 1.4</c> wide, centred in its slot — a gap width of 40 %.
    /// </summary>
    /// <remarks>
    /// A ratio rather than four measured widths because that is what the measurement supports: the
    /// probe fitted it at n = 3, 4, 6 and 10 to within the one pixel of anti-aliased edge, and a
    /// constant that reproduces four point counts is a rule where four widths are four samples.
    /// </remarks>
    internal const double GapDivisor = 1.4;

    /// <summary>
    /// FS-04 §9.4's minimum column height, <b>1.08 pt</b> — the floor a one-sign column chart gives
    /// the value at its baseline.
    /// </summary>
    /// <remarks>
    /// <b>Not a clamp.</b> §9.4 compresses the span to make room for it —
    /// <c>MinColumnPt + m × (H − MinColumnPt)</c> — which is what the measurement distinguishes: a
    /// <c>max(floor, m × H)</c> reading predicts 18.4 px where 21 px was measured. The two are the
    /// same for the extreme values and differ everywhere between them.
    /// </remarks>
    internal const double MinColumnPt = 1.08;

    /// <summary>FS-04 §9.5's marker side, <b>2.4 pt</b>, centred on the vertex.</summary>
    /// <remarks>
    /// The size is measured and the <b>shape is not</b>: the probe bounded the mark at 9 × 8 px with
    /// about 44 px of ink at 200 dpi, which is neither a filled square of that box nor a disc
    /// inscribed in it. A square is §9.5's choice, recorded as FS-04 <b>Open 41</b> — the same
    /// admission §5.10 makes for its glyph artwork under Open 15.
    /// </remarks>
    internal const double MarkerSidePt = 2.4;

    /// <summary>FS-04 §9.4's x-axis stroke width, <b>0.75 pt</b>.</summary>
    internal const double AxisWidthPt = 0.75;

    /// <summary>
    /// FS-04 §9.4's plot area: the plot box inset by <see cref="InsetXPt"/> horizontally and
    /// <see cref="InsetYPt"/> vertically.
    /// </summary>
    /// <param name="plotBox">
    /// The host cell's <b>interior</b> rectangle in points, top-left origin — FS-03 §8.1's inner
    /// box, which is the same <c>usable</c> box §5.9 measures a data bar in.
    /// </param>
    /// <returns>Where the marks are laid out, in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="plotBox"/> has a non-finite corner or a negative or non-finite side.
    /// </exception>
    /// <remarks>
    /// Both sides are floored at zero. That is geometry and not a reading of Excel: a rectangle has
    /// no negative extent, and a cell interior narrower than twice an inset is the only input that
    /// would ask for one. A caller who reaches it gets an empty plot area — and therefore no marks —
    /// rather than an <see cref="IrRect"/> <see cref="IrValidator"/> refuses.
    /// </remarks>
    internal static IrRect PlotArea(IrRect plotBox)
    {
        Finite(plotBox);

        return new IrRect(
            plotBox.X + InsetXPt,
            plotBox.Y + InsetYPt,
            Math.Max(0d, plotBox.W - (2d * InsetXPt)),
            Math.Max(0d, plotBox.H - (2d * InsetYPt)));
    }

    /// <summary>FS-04 §9.4's slot width: the plot area divided by the point count.</summary>
    /// <param name="plotWidth">The plot area's width, pt.</param>
    /// <param name="points">
    /// The number of points, <b>empty ones included</b> — §9.4: "a gap occupies its slot". Counting
    /// only the numeric values would re-space every remaining point when one cell is blanked.
    /// </param>
    /// <returns>One slot's width, pt.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is not positive.</exception>
    internal static double Slot(double plotWidth, int points)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(points);
        return plotWidth / points;
    }

    /// <summary>The finiteness <see cref="IrValidator"/> requires of every rectangle it sees.</summary>
    private static void Finite(IrRect rect)
    {
        if (!double.IsFinite(rect.X)
            || !double.IsFinite(rect.Y)
            || !double.IsFinite(rect.W)
            || !double.IsFinite(rect.H)
            || rect.W < 0
            || rect.H < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rect),
                rect,
                "A cell rectangle has finite corners and non-negative sides (FS-00 §6, FS-08 §3).");
        }
    }
}
