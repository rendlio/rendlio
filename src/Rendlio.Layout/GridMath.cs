namespace Rendlio.Layout;

/// <summary>
/// FS-03 §2.2's and §2.3's arithmetic, and the one line of §3.2 that §3.1 needs — the formulas
/// alone, with no model and no report, so that the worked examples the FS prints can be asserted
/// against them directly.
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

    /// <summary>Points in one 96-dpi pixel — the <c>0.75</c> of §2.2's <c>pt(px)</c> (FS-00 §6).</summary>
    private const double PointsPerPixel = 0.75;

    /// <summary>
    /// §2.2's <c>px(w)</c>: a stored character-unit width to whole 96-dpi pixels.
    /// </summary>
    /// <remarks>
    /// <code>
    /// px(w) = Truncate(((256 * w + Truncate(128 / MDW)) / 256) * MDW)
    /// </code>
    /// The FS's worked example, which
    /// <c>GridMathTests.The_section_2_2_worked_example_reproduces_exactly</c> reproduces: Calibri 11
    /// (MDW 7), <c>width="10.7109375"</c> → <c>256×w = 2742</c>, <c>Truncate(128/7) = 18</c>,
    /// <c>(2742+18)/256 = 10.78125</c>, <c>×7 = 75.46…</c> → <b>75 px</b>.
    /// </remarks>
    /// <param name="widthChars">The stored width in character units; §2.4 step 5 has clamped it.</param>
    /// <param name="mdwPx">The sheet's MDW in whole pixels; at least 1, per §2.1 step 3.</param>
    /// <returns>The width in whole 96-dpi pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="widthChars"/> is not finite, or <paramref name="mdwPx"/> is below 1 — which
    /// §2.1 step 3's <c>max(1, …)</c> forecloses and which would divide by zero here.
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
            ((WidthUnitsPerMdw * widthChars) + Math.Truncate(HalfWidthUnitsPerMdw / mdwPx))
            / WidthUnitsPerMdw
            * mdwPx);
    }

    /// <summary>
    /// §2.2's <c>pt(px)</c>: <c>px × 0.75</c>, exact, with no further rounding.
    /// </summary>
    /// <param name="px">A width or height in 96-dpi pixels.</param>
    /// <returns>The same length in points.</returns>
    internal static double PointsFromPixels(double px) => px * PointsPerPixel;

    /// <summary>
    /// §2.2's reverse formula — a character count to the width a writer would store for it:
    /// <c>width = Truncate((chars * MDW + 5) / MDW * 256) / 256</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// §2.2 scopes it: "needed only by the harness when building fixtures programmatically". It is
    /// here rather than in the test project because it is FS-03's formula and the FS states it in
    /// FS-03 — a fixture generator holding its own copy would be the second spelling of a formula
    /// this module owns, free to drift from the forward one it is supposed to invert.
    /// </para>
    /// <para>
    /// The <c>+ 5</c> is the same padding §2.3 step 2 adds, and it is why a stored width "already
    /// includes the 5 px padding folded in by the writer" (§2.2). Round-trip, at the FS's own
    /// example: <c>chars = 10</c>, <c>MDW = 7</c> → <c>Truncate(75/7 × 256)/256 = 2742/256 =</c>
    /// <b>10.7109375</b>, which <see cref="PixelsFromCharacters"/> turns back into 75 px.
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
            (((chars * (double)mdwPx) + LayoutConstants.ColumnPaddingPx) / mdwPx) * WidthUnitsPerMdw)
            / WidthUnitsPerMdw;
    }

    /// <summary>
    /// Rounds <paramref name="value"/> <b>up</b> to a whole multiple of <paramref name="step"/> —
    /// the <c>RoundUpToMultipleOf</c> §2.3 step 2 and §3.2 step 4 both name.
    /// </summary>
    /// <remarks>
    /// One spelling for both call sites on purpose: they are the same operation at two step sizes
    /// (8 px of column width, 0.75 pt of row height), and §3.2 step 4's is provisional under OPEN-3
    /// while §2.3's is not — so the <em>step</em> is what differs between them and the rounding is
    /// not something either gets to define for itself.
    /// </remarks>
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
    /// 1. <c>@defaultColWidth</c> present → <c>px(w)</c> per §2.2, and <b>no</b> multiple-of-8
    ///    rounding on this path.
    /// 2. Absent → <c>base = @baseColWidth</c> (default 8); <c>rawPx = base × MDW + 5</c> (2 px
    ///    padding each side + 1 px gridline); <c>defaultPx = RoundUpToMultipleOf(rawPx, 8)</c>.
    /// </para>
    /// <para>
    /// <b>The asymmetry between the branches is the file format's, not ours</b>, and §2.3 says so:
    /// a stored <c>@defaultColWidth</c> deliberately contains no <c>+5</c> padding, while the
    /// <c>@baseColWidth</c> branch has to add it — so neither the padding nor the quantization may
    /// be "tidied" onto the other path. Worked example (Calibri 11, MDW 7): <c>8×7+5 = 61 → 64 px →
    /// 48 pt</c>, and Excel's displayed default of 8.43 is exactly <c>(64−5)/7</c> to 2 dp, so the
    /// pixel result must be 64.
    /// </para>
    /// </remarks>
    /// <param name="defaultColumnWidthChars"><c>@defaultColWidth</c>, or <see langword="null"/>.</param>
    /// <param name="baseColumnWidth"><c>@baseColWidth</c>, or <see langword="null"/> for §2.3's 8.</param>
    /// <param name="mdwPx">The sheet's MDW in whole pixels; at least 1.</param>
    /// <returns>The default column width in whole 96-dpi pixels.</returns>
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

        // §2.4 step 5's clamp is stated for `col/@width`; `@baseColWidth` is a character COUNT
        // rather than a stored width, so it is not what that step is about — but a negative one
        // would make a negative default width, and the model admits any int the file states
        // (FS-01 §4.1). Clamped at zero only, which is the floor §2.4 step 5 also states.
        double basis = Math.Max(0, baseColumnWidth ?? LayoutConstants.DefaultBaseColumnWidthChars);
        double rawPx = (basis * mdwPx) + LayoutConstants.ColumnPaddingPx;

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
    /// <returns>The width clamped into the FS's range; a non-finite input clamps to zero.</returns>
    internal static double ClampStoredWidth(double widthChars) =>
        double.IsNaN(widthChars)
            ? 0.0
            : Math.Clamp(widthChars, 0.0, LayoutConstants.MaxColumnWidthChars);

    /// <summary>
    /// §3.1's clamp on a stored row height: <c>[0, 409.5]</c> points.
    /// </summary>
    /// <remarks>Silent by specification, on the same terms as <see cref="ClampStoredWidth"/>.</remarks>
    /// <param name="heightPt">The stored height in points.</param>
    /// <returns>The height clamped into the FS's range; a non-finite input clamps to zero.</returns>
    internal static double ClampStoredHeight(double heightPt) =>
        double.IsNaN(heightPt)
            ? 0.0
            : Math.Clamp(heightPt, 0.0, LayoutConstants.MaxRowHeightPt);

    /// <summary>
    /// §3.2 step 4, as a formula: <c>need = RoundUpToMultipleOf((contentH + 1.5), 0.75)</c> — 1 px
    /// of padding top and bottom, rounded up to a whole 96-dpi pixel.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Provisional under FS-03 OPEN-3</b>, through both of the constants it reads; see
    /// <see cref="LayoutConstants.AutoRowHeightPaddingPt"/>. The rest of the §3.2 pass — which
    /// cells are candidates, the line count from §8.5, the rotated bounding box from §8.6 — is
    /// <see cref="RowAutoHeight"/> and <see cref="AutoHeightCells"/>, which call this for step 4
    /// and for <c>CannotRaise</c>'s proof. §3.1 is the third caller by way of the identity below:
    /// the default row height of a sheet stating no <c>sheetFormatPr</c> is "AutoHeight of an empty
    /// single line", which is this expression at <c>contentH = lineHeightPt</c>.
    /// </para>
    /// <para>
    /// <b>Nothing in §3.1's own path calls it, deliberately.</b> That default is taken from FS-06
    /// §5's <c>FontMeasurement.DefaultRowHeightPt</c> instead, which owns the derivation and the
    /// provisional padding behind it — its own remarks say FS-03 "consumes this method and never
    /// re-derives, so that when OPEN-2's rig moves the padding there is one place it moves". The two
    /// are the same number by construction, since <c>0.75 × ceil(h/0.75 + 2) = 0.75 × (ceil(h × 96/72)
    /// + 2)</c>, and <c>GridMathTests.The_auto_height_of_one_line_is_FS06s_default_row_height</c>
    /// holds them to each other across a spread of metrics and sizes so the identity cannot rot
    /// while the two padding constants sit in two modules.
    /// </para>
    /// </remarks>
    /// <param name="contentHeightPt">§3.2 step 3's content height, in points.</param>
    /// <returns>The height the row needs, in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="contentHeightPt"/> is not finite.</exception>
    internal static double AutoHeightNeedPt(double contentHeightPt) => RoundUpToMultipleOf(
        contentHeightPt + LayoutConstants.AutoRowHeightPaddingPt,
        LayoutConstants.AutoRowHeightQuantumPt);
}
