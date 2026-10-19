namespace Rendlio.Text;

/// <summary>
/// FS-06 §5's metrics of one resolved font. <b>All values are ratios of the em</b> — design units
/// divided by <c>head.unitsPerEm</c> — so every one of them is multiplied by the size in points to
/// reach a length.
/// </summary>
/// <remarks>
/// <para>
/// Em ratios rather than points, because a font is measured once and drawn at every size a workbook
/// asks for: FS-03 §3.2 takes a line height per cell, FS-06 §8 places an underline per run, and a
/// record that had baked in one size would have to be re-read for each of them. The multiplication
/// is the caller's, and <see cref="LineHeightPt"/> is the one FS-06 states.
/// </para>
/// <para>
/// Two members carry a sign convention worth stating twice, because both are easy to get backwards
/// and neither is checked by the type: <see cref="Descent"/> is <b>positive</b> below the baseline,
/// and <see cref="UnderlinePos"/> is <b>negative</b> below it. They differ because the fields behind
/// them differ — FS-06 §5 negates <c>hhea.descender</c> on the way in and passes
/// <c>post.underlinePosition</c> through as the font states it — and FS-06 §8's geometry table then
/// reads <c>pos = |UnderlinePos| × sizePt</c>, taking the magnitude explicitly.
/// </para>
/// <para>
/// This record validates nothing and normalises nothing. It is the reading of a font's own tables,
/// and a font that states an absurd one states it; refusing here would put a rule FS-06 §5 does not
/// have between the tables and the layout that reads them. <see cref="FontMeasurement.ReadMetrics"/>
/// is where §5's precedence and fallbacks are applied, and it is the only thing in this assembly
/// that makes one.
/// </para>
/// </remarks>
/// <param name="Ascent">
/// Height above the baseline, from <c>hhea.ascender</c> or, on FS-06 §5's fallback,
/// <c>OS/2.usWinAscent</c>.
/// </param>
/// <param name="Descent">
/// Depth below the baseline, as a <b>positive</b> ratio — FS-06 §5 negates <c>hhea.descender</c>,
/// which fonts state as a negative number, and <c>OS/2.usWinDescent</c> is already a magnitude.
/// </param>
/// <param name="LineGap">
/// The leading the font asks for between consecutive lines, never negative. Zero on FS-06 §5's
/// <c>OS/2</c> fallback, which states no line gap.
/// </param>
/// <param name="CapHeight">
/// Height of a flat capital, from <c>OS/2.sCapHeight</c>; FS-06 §5's 0.7 em when the font states
/// zero.
/// </param>
/// <param name="XHeight">
/// Height of a lower-case <c>x</c>, from <c>OS/2.sxHeight</c>; FS-06 §5's 0.5 em when the font
/// states zero.
/// </param>
/// <param name="UnderlinePos">
/// Offset of the underline from the baseline, from <c>post.underlinePosition</c>. <b>Negative is
/// below the baseline</b>, which is where an underline goes; FS-06 §8 takes its magnitude.
/// </param>
/// <param name="UnderlineThickness">Stroke width of the underline, from <c>post.underlineThickness</c>.</param>
/// <param name="StrikePos">
/// Offset of the strikethrough above the baseline, from <c>OS/2.yStrikeoutPosition</c>. FS-06 §8
/// subtracts it from the baseline, in a coordinate system whose y grows downwards (FS-00 §6).
/// </param>
/// <param name="StrikeThickness">Stroke width of the strikethrough, from <c>OS/2.yStrikeoutSize</c>.</param>
public sealed record FontMetrics(
    double Ascent,
    double Descent,
    double LineGap,
    double CapHeight,
    double XHeight,
    double UnderlinePos,
    double UnderlineThickness,
    double StrikePos,
    double StrikeThickness)
{
    /// <summary>
    /// FS-06 §5's line height at one size:
    /// <c>lineHeightPt(sizePt) = (Ascent + Descent + LineGap) × sizePt</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pitch from one baseline to the next, in points. FS-03 §3.2 step 2 multiplies it by a
    /// cell's laid-out line count to grow a row, FS-06 §9 uses it as the vertical pitch between
    /// stacked clusters, and FS-06 §5's default-row-height derivation starts from it — so it is one
    /// expression with three consumers rather than three spellings of the same sum.
    /// </para>
    /// <para>
    /// Written in the FS's own order, and the line gap is inside the sum rather than added by the
    /// caller: a font that asks for leading asks for it once per line, and dropping it here would
    /// shorten every wrapped cell in a workbook by that much per line.
    /// </para>
    /// </remarks>
    /// <param name="sizePt">The font size in points; must be finite and greater than zero.</param>
    /// <returns>The line height in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sizePt"/> is not a finite number greater than zero. FS-01 §6.4 (OPEN-32 (b))
    /// already drops a <c>sz</c> that is not a positive finite number, so a size that reaches here
    /// is one the workbook stated or a resolved default — never a parse artefact.
    /// </exception>
    public double LineHeightPt(double sizePt)
    {
        // IsFinite first: NaN is neither negative nor zero, so ThrowIfNegativeOrZero waves it
        // through, and a NaN line height propagates silently into every row height derived from it.
        if (!double.IsFinite(sizePt))
        {
            throw new ArgumentOutOfRangeException(nameof(sizePt), sizePt, "The font size must be a finite number.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizePt);

        return (Ascent + Descent + LineGap) * sizePt;
    }
}
