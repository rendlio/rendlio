namespace Rendlio.Text;

/// <summary>
/// FS-06's measurements of a resolved font, taken from the font's own tables.
/// </summary>
/// <remarks>
/// Today that is FS-06 §4's maximum digit width. FS-06 §5's <c>FontMetrics</c> — ascent, descent,
/// line gap, and the underline and strikeout geometry FS-03 places text with — is the other
/// measurement this front owes, and lands beside it.
/// </remarks>
public static class FontMeasurement
{
    /// <summary>Physical pixels per inch. FS-06 §4 measures MDW at 96 dpi; FS-03 converts to points.</summary>
    private const double PixelsPerInch = 96.0;

    /// <summary>Points per inch — the definition of the point this project uses everywhere (FS-00 §6).</summary>
    private const double PointsPerInch = 72.0;

    /// <summary>The first of the ten code points FS-06 §4 takes the maximum over: U+0030.</summary>
    private const int FirstDigit = '0';

    /// <summary>The last of them: U+0039.</summary>
    private const int LastDigit = '9';

    /// <summary>
    /// The maximum advance of U+0030..U+0039 in physical pixels at 96 dpi, ceiled to an integer —
    /// the MDW of FS-06 §4.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Per FS-06 §4, for each digit <c>d</c>:
    /// <c>pxAdvance(d) = hmtx.advance(gid(d)) / head.unitsPerEm * sizePt * 96.0 / 72.0</c>, and the
    /// result is <c>ceil(max over d)</c>. Read out of the font's <c>head</c>, <c>cmap</c>,
    /// <c>hhea</c>, <c>maxp</c> and <c>hmtx</c> tables directly, in design units, with no hinting and
    /// no intermediate rounding: the ceiling is the only rounding in the formula. A glyph-raster
    /// measurement would answer a nearby question at device resolution, and a ±1 px error here
    /// shifts every column width FS-03 §2 derives from MDW and can move a page break.
    /// </para>
    /// <para>
    /// A digit with no <c>cmap</c> entry resolves to glyph 0 and the formula applies to it as
    /// written — <c>hmtx.advance(0)</c> is a defined advance — so every font that can be read has an
    /// MDW. Whether a font covers the text at all is FS-06 §6.4's question, answered where the
    /// fallback chain and W5003/W5004 are.
    /// </para>
    /// <para>
    /// The caller passes the font FS-06 §1 <b>resolved</b>, not the one the workbook requested: FS-03
    /// computes MDW from the Normal cell style's <c>ResolvedFont</c>, so a substituted face is
    /// measured as the face that will actually be drawn. Everything downstream of this integer —
    /// the MDW pixel math and the ×0.75 px→pt conversion — is FS-03's.
    /// </para>
    /// </remarks>
    /// <param name="font">The resolved font to measure, as FS-06 §1 produced it.</param>
    /// <param name="sizePt">The font size in points; must be finite and greater than zero.</param>
    /// <returns>The MDW in whole physical pixels at 96 dpi.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sizePt"/> is not a finite number greater than zero.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="font"/> carries no font bytes.
    /// </exception>
    /// <exception cref="FormatException">
    /// The font bytes cannot be read as an sfnt — a table is absent, truncated, or declares a field
    /// the format requires to be non-zero as zero. FS-06 §1 step 1 is the boundary that turns this
    /// into W5007 and skips the file.
    /// </exception>
    public static int MeasureMaxDigitWidthPx(ResolvedFont font, double sizePt)
    {
        ArgumentNullException.ThrowIfNull(font);

        // IsFinite first: NaN is neither negative nor zero, so ThrowIfNegativeOrZero waves it
        // through and the formula would then return ceil(NaN) — 0 on this runtime, a column width
        // of nothing, and no failure anywhere.
        if (!double.IsFinite(sizePt))
        {
            throw new ArgumentOutOfRangeException(nameof(sizePt), sizePt, "The font size must be a finite number.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizePt);

        if (font.FontBytes is not { Length: > 0 })
        {
            // ResolvedFont documents that it validates none of its members, so its FontBytes can be
            // null or empty however non-nullable the declaration is. Distinguished from a malformed
            // font on purpose: no bytes at all is the caller's defect, and naming the parameter says
            // so.
            throw new ArgumentException(
                "The resolved font carries no font bytes to measure.", nameof(font));
        }

        var face = SfntFont.Read(font.FontBytes);
        var metrics = SfntHorizontalMetrics.Read(face);
        var characterMap = SfntCharacterMap.Read(face);
        double unitsPerEm = metrics.UnitsPerEm;

        double widestPx = 0.0;
        for (int digit = FirstDigit; digit <= LastDigit; digit++)
        {
            ushort advance = metrics.AdvanceWidth(characterMap.GlyphId(digit));

            // Written in the FS's own order. Floating-point multiplication is not associative, so
            // folding 96.0 / 72.0 into a single factor, or taking the maximum in design units and
            // converting once, can land either side of an integer boundary that the ceiling then
            // turns into a whole pixel of column width.
            double px = advance / unitsPerEm * sizePt * PixelsPerInch / PointsPerInch;
            if (px > widestPx)
            {
                widestPx = px;
            }
        }

        return (int)Math.Ceiling(widestPx);
    }
}
