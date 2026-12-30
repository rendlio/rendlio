namespace Rendlio.Layout;

/// <summary>
/// FS-03 §2.2's and §2.3's arithmetic on the display: how many whole pixels Excel makes a column, before
/// <see cref="PrintedGrid"/> carries it over to paper. The formulas alone, with no model and no report, so
/// that the worked examples the FS prints can be asserted against them directly.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written in the FS's own order, operand for operand.</b> Floating-point multiplication is
/// neither associative nor distributive, so folding <c>256 * w / 256</c> away, or hoisting the
/// <c>* mdw</c> out of the parentheses, can land either side of an integer boundary that
/// <see cref="Math.Truncate(double)"/> then turns into a whole pixel of column width. FS-06 §4's
/// <c>MeasureMaxDigitWidthPx</c> states the same discipline for the same reason one layer up, and
/// the ±1 px it is guarding is the same pixel.
/// </para>
/// <para>
/// <b>Truncation toward zero, not flooring.</b> §2.2 says "truncate toward zero" and
/// <see cref="Math.Truncate(double)"/> is that; <see cref="Math.Floor(double)"/> agrees for every
/// non-negative operand and disagrees for negatives, which §2.4 step 5's clamp to <c>[0, 255]</c>
/// keeps out of <see cref="PixelsFromCharacters"/> — so the two are indistinguishable on the values
/// that reach here and the FS's word is what is written.
/// </para>
/// </remarks>
internal static class GridMath
{
    /// <summary>
    /// The <c>256</c> of §2.2's <c>px(w)</c>: the file stores a column width in units of 1/256 of
    /// the MDW, so both halves of the formula's numerator are in those units.
    /// </summary>
    /// <remarks>
    /// Not in <see cref="LayoutConstants"/>, and not provisional: it is the file format's own
    /// fixed-point scale, part of the shape of §2.2's expression rather than a value the module
    /// chose. It lives beside the expression that spells it, the way <c>FontMeasurement</c> keeps
    /// FS-06 §4's <c>96</c> and <c>72</c>.
    /// </remarks>
    private const double WidthUnitsPerMdw = 256.0;

    /// <summary>The <c>128</c> of §2.2's <c>px(w)</c> — half of <see cref="WidthUnitsPerMdw"/>.</summary>
    /// <remarks>
    /// Spelled as the FS spells it rather than as <c>WidthUnitsPerMdw / 2</c>: the two are equal
    /// today and the FS states them as two literals, so the derivation would be this file's claim
    /// rather than the document's.
    /// </remarks>
    private const double HalfWidthUnitsPerMdw = 128.0;

    /// <summary>
    /// §2.2's <c>px(w)</c>: a stored character-unit width to whole display pixels.
    /// </summary>
    /// <remarks>
    /// <code>
    /// px(w) = Truncate(((Truncate(256 * w) + Truncate(128 / MDW)) / 256) * MDW)
    /// </code>
    /// </remarks>
    /// <param name="widthChars">The stored width in character units; §2.4 step 5 has clamped it.</param>
    /// <param name="mdwPx">The grid font's MDW in whole display pixels; at least 1.</param>
    /// <returns>The width in whole display pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="widthChars"/> is not finite, or <paramref name="mdwPx"/> is below 1, which would
    /// divide by zero here.
    /// </exception>
    internal static double PixelsFromCharacters(double widthChars, int mdwPx)
    {
        // IsFinite first, for the reason FontMeasurement states: NaN is neither negative nor zero,
        // so a range check alone waves it through — and Truncate(NaN) is NaN, which would reach the
        // IR as a column of no width with nothing reported anywhere.
        if (!double.IsFinite(widthChars))
        {
            throw new ArgumentOutOfRangeException(
                nameof(widthChars), widthChars, "A stored column width must be a finite number.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(mdwPx, 1);

        return Math.Truncate(
            (Math.Truncate(WidthUnitsPerMdw * widthChars) + Math.Truncate(HalfWidthUnitsPerMdw / mdwPx))
            / WidthUnitsPerMdw
            * mdwPx);
    }

    /// <summary>
    /// The pixels Excel adds to a column's digits: a quarter of a digit on each side, rounded up, and one
    /// for the gridline.
    /// </summary>
    /// <remarks>
    /// The familiar 5 is this expression for an MDW of 5 to 8. It is 9 for the 13 pixels Calibri 11 has on
    /// the reference display. Read off 126 workbooks Excel wrote, one per family, size and slope.
    /// </remarks>
    /// <param name="mdwPx">The grid font's MDW in whole pixels; at least 1.</param>
    /// <returns>The padding in the same pixels.</returns>
    internal static int ColumnPaddingPx(int mdwPx)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mdwPx, 1);
        return (2 * ((mdwPx + 3) / 4)) + 1;
    }

    /// <summary>
    /// §2.2's reverse formula — a character count to the width a writer would store for it:
    /// <c>width = Truncate((chars * MDW + padding) / MDW * 256) / 256</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// §2.2 scopes it: "needed only by the harness when building fixtures programmatically". It is
    /// here rather than in the test project because it is FS-03's formula and the FS states it in
    /// FS-03 — a fixture generator holding its own copy would be the second spelling of a formula
    /// this module owns, free to drift from the forward one it is supposed to invert.
    /// </para>
    /// <para>
    /// The padding is why a stored width "already includes" it (§2.2). At an MDW of 7, <c>chars = 10</c>
    /// is <c>Truncate(75/7 × 256)/256 = 2742/256 =</c> <b>10.7109375</b>, the width most files state.
    /// </para>
    /// </remarks>
    /// <param name="chars">The column's width in characters.</param>
    /// <param name="mdwPx">The sheet's MDW in whole pixels; at least 1.</param>
    /// <returns>The width as a file would store it, in character units.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="chars"/> is negative, or <paramref name="mdwPx"/> is below 1.
    /// </exception>
    internal static double StoredWidthFromCharacters(int chars, int mdwPx)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chars);
        ArgumentOutOfRangeException.ThrowIfLessThan(mdwPx, 1);

        return Math.Truncate(
            (((chars * (double)mdwPx) + ColumnPaddingPx(mdwPx)) / mdwPx) * WidthUnitsPerMdw)
            / WidthUnitsPerMdw;
    }

    /// <summary>
    /// Rounds <paramref name="value"/> <b>up</b> to a whole multiple of <paramref name="step"/>, as §2.3
    /// step 2 asks for the default column.
    /// </summary>
    /// <param name="value">The value to round.</param>
    /// <param name="step">The multiple; must be finite and above zero.</param>
    /// <returns>The smallest multiple of <paramref name="step"/> that is at least <paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is not finite, or <paramref name="step"/> is not a finite number
    /// above zero.
    /// </exception>
    internal static double RoundUpToMultipleOf(double value, double step)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value must be finite.");
        }

        if (!double.IsFinite(step) || step <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(step), step, "The rounding step must be a finite number above zero.");
        }

        return Math.Ceiling(value / step) * step;
    }

    /// <summary>
    /// §2.3's default column width in <b>pixels</b>, both branches.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 1. <c>@defaultColWidth</c> present → <c>px(w)</c> per §2.2, and <b>no</b> multiple-of-8 rounding.
    /// 2. Absent → <c>base = @baseColWidth</c> (default 8); <c>rawPx = base × MDW + padding</c>;
    ///    <c>defaultPx = RoundUpToMultipleOf(rawPx, 8)</c>. Calibri 11 on the reference display:
    ///    <c>8 × 13 + 9 = 113 → 120 px</c>.
    /// </para>
    /// <para>
    /// The asymmetry is the file format's: a stored <c>@defaultColWidth</c> already has the padding in it.
    /// </para>
    /// </remarks>
    /// <param name="defaultColumnWidthChars"><c>@defaultColWidth</c>, or <see langword="null"/>.</param>
    /// <param name="baseColumnWidth"><c>@baseColWidth</c>, or <see langword="null"/> for §2.3's 8.</param>
    /// <param name="mdwPx">The grid font's MDW in whole display pixels; at least 1.</param>
    /// <returns>The default column width in whole display pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mdwPx"/> is below 1.</exception>
    internal static double DefaultColumnWidthPx(
        double? defaultColumnWidthChars,
        int? baseColumnWidth,
        int mdwPx)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mdwPx, 1);

        if (defaultColumnWidthChars is double stated)
        {
            return PixelsFromCharacters(ClampStoredWidth(stated), mdwPx);
        }

        // The model admits any int the file states (FS-01 §4.1). Excel opens a file up to 255 and refuses
        // it from 256 on, so there is no page to match past that and the bound is only a bound.
        double basis = Math.Clamp(
            baseColumnWidth ?? LayoutConstants.DefaultBaseColumnWidthChars, 0, (int)LayoutConstants.MaxColumnWidthChars);
        double rawPx = (basis * mdwPx) + ColumnPaddingPx(mdwPx);

        return RoundUpToMultipleOf(rawPx, LayoutConstants.DefaultColumnWidthQuantumPx);
    }

    /// <summary>
    /// §2.4 step 5's clamp: a stored width is held to <c>[0, 255]</c> character units
    /// <b>before</b> conversion.
    /// </summary>
    /// <remarks>
    /// Before, not after, because the two differ: <c>px(300)</c> and <c>px(255)</c> are different
    /// pixel counts, and clamping the pixels instead would need a pixel bound the FS does not
    /// state. Silent by specification — §2/§3 define no W3xxx row for it, so nothing is reported
    /// here and nothing may be invented.
    /// </remarks>
    /// <param name="widthChars">The stored width.</param>
    /// <returns>The width clamped into the FS's range; NaN clamps to zero and an infinity to its bound.</returns>
    internal static double ClampStoredWidth(double widthChars) =>
        double.IsNaN(widthChars)
            ? 0.0
            : Math.Clamp(widthChars, 0.0, LayoutConstants.MaxColumnWidthChars);

    /// <summary>
    /// §3.1's clamp on a stored row height: <c>[0, 409.5]</c> points.
    /// </summary>
    /// <remarks>Silent by specification, on the same terms as <see cref="ClampStoredWidth"/>.</remarks>
    /// <param name="heightPt">The stored height in points.</param>
    /// <returns>The height clamped into the FS's range; NaN clamps to zero and an infinity to its bound.</returns>
    internal static double ClampStoredHeight(double heightPt) =>
        double.IsNaN(heightPt)
            ? 0.0
            : Math.Clamp(heightPt, 0.0, LayoutConstants.MaxRowHeightPt);
}
