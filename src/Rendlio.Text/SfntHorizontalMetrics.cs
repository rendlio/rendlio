namespace Rendlio.Text;

/// <summary>
/// The <c>head.unitsPerEm</c> and <c>hmtx.advance(gid)</c> of FS-06 §4's MDW formula, with the
/// <c>hhea</c> and <c>maxp</c> fields needed to read <c>hmtx</c> correctly.
/// </summary>
/// <remarks>
/// <para>
/// <c>hmtx</c> is not a flat array of advances. It holds <c>hhea.numberOfHMetrics</c> pairs of
/// (advance, left side bearing) followed by bearings alone for the remaining glyphs, and the
/// advance of any glyph past that count is the <b>last</b> pair's advance — the run monospaced tails
/// and CJK fonts use to avoid storing one identical advance per glyph. Reading <c>hmtx</c> without
/// <c>numberOfHMetrics</c> therefore returns a left side bearing, reinterpreted as an unsigned
/// advance, for every glyph in that run.
/// </para>
/// <para>
/// All four fields are checked against each other at construction rather than at the first lookup,
/// so a font whose tables disagree is refused once, with a message naming the disagreement, instead
/// of returning a plausible number for some glyphs and throwing for others.
/// </para>
/// </remarks>
internal readonly struct SfntHorizontalMetrics
{
    /// <summary>Offset of <c>unitsPerEm</c> within <c>head</c>.</summary>
    private const int HeadUnitsPerEmOffset = 18;

    /// <summary>Offset of <c>numGlyphs</c> within <c>maxp</c>.</summary>
    private const int MaxpNumGlyphsOffset = 4;

    /// <summary>Offset of <c>numberOfHMetrics</c> within <c>hhea</c> — its last field.</summary>
    private const int HheaNumberOfHMetricsOffset = 34;

    /// <summary>Bytes in one <c>hmtx</c> <c>longHorMetric</c>: advance width, then left side bearing.</summary>
    private const int LongHorMetricLength = 4;

    private readonly SfntTable _hmtx;

    private SfntHorizontalMetrics(
        ushort unitsPerEm,
        ushort glyphCount,
        ushort horizontalMetricCount,
        SfntTable hmtx)
    {
        UnitsPerEm = unitsPerEm;
        GlyphCount = glyphCount;
        HorizontalMetricCount = horizontalMetricCount;
        _hmtx = hmtx;
    }

    /// <summary>
    /// The em square in font design units — the denominator of FS-06 §4's formula, and of every
    /// ratio in FS-06 §5.
    /// </summary>
    internal ushort UnitsPerEm { get; }

    /// <summary><c>maxp.numGlyphs</c>: one past the highest glyph id this font defines.</summary>
    internal ushort GlyphCount { get; }

    /// <summary>
    /// <c>hhea.numberOfHMetrics</c>: how many glyphs carry their own advance. Every glyph from here
    /// to <see cref="GlyphCount"/> repeats the last one — the trailing-advance run. FS-06 §11.2
    /// rebuilds <c>hmtx</c> for a subset and needs the same number.
    /// </summary>
    internal ushort HorizontalMetricCount { get; }

    /// <summary>
    /// Reads the horizontal metrics of one font.
    /// </summary>
    /// <param name="font">The font to read.</param>
    /// <returns>The metrics.</returns>
    /// <exception cref="SfntFormatException">
    /// A required table is absent or too short, <c>unitsPerEm</c> is zero, or
    /// <c>numberOfHMetrics</c> is zero, exceeds <c>numGlyphs</c>, or claims more <c>hmtx</c> than
    /// the font contains.
    /// </exception>
    internal static SfntHorizontalMetrics Read(SfntFont font)
    {
        ArgumentNullException.ThrowIfNull(font);

        ushort unitsPerEm = font.GetTable(SfntFont.HeadTag).ReadUInt16(HeadUnitsPerEmOffset);
        if (unitsPerEm == 0)
        {
            // The one value the FS-06 §4 formula cannot divide by. Only zero is refused: the format
            // asks for 16 to 16384, but a value outside that range still yields an em ratio, and
            // rejecting a font over a number that changes no arithmetic would be this reader's rule
            // rather than the format's.
            throw new SfntFormatException("The font declares head.unitsPerEm = 0.");
        }

        ushort glyphCount = font.GetTable(SfntFont.MaxpTag).ReadUInt16(MaxpNumGlyphsOffset);
        ushort metricCount = font.GetTable(SfntFont.HheaTag).ReadUInt16(HheaNumberOfHMetricsOffset);

        if (metricCount == 0)
        {
            // Zero would leave the trailing run with no last entry to repeat, so no glyph in the
            // font would have a readable advance.
            throw new SfntFormatException("The font declares hhea.numberOfHMetrics = 0.");
        }

        if (metricCount > glyphCount)
        {
            throw new SfntFormatException(
                $"The font declares hhea.numberOfHMetrics = {metricCount} against maxp.numGlyphs = "
                + $"{glyphCount}; the metric count cannot exceed the glyph count.");
        }

        SfntTable hmtx = font.GetTable(SfntFont.HmtxTag);
        int required = metricCount * LongHorMetricLength;
        if (hmtx.Length < required)
        {
            // Only the longHorMetric run is required to be present. The left-side-bearing array
            // that follows it is never read here, so a font that truncates it still measures.
            throw new SfntFormatException(
                $"The font declares hhea.numberOfHMetrics = {metricCount}, needing {required} bytes "
                + $"of hmtx, but its hmtx table is {hmtx.Length} bytes.");
        }

        return new SfntHorizontalMetrics(unitsPerEm, glyphCount, metricCount, hmtx);
    }

    /// <summary>
    /// The advance width of one glyph, in font design units.
    /// </summary>
    /// <param name="glyphId">The glyph id, below <see cref="GlyphCount"/>.</param>
    /// <returns>The advance width in design units.</returns>
    /// <exception cref="SfntFormatException">The glyph id is not one this font defines.</exception>
    internal ushort AdvanceWidth(ushort glyphId)
    {
        if (glyphId >= GlyphCount)
        {
            // Reached from a cmap naming a glyph the font does not define, which is the font's
            // defect rather than the caller's — hence the format exception, not an argument one.
            throw new SfntFormatException(
                $"Glyph {glyphId} was requested from a font whose maxp.numGlyphs is {GlyphCount}.");
        }

        int entry = glyphId < HorizontalMetricCount ? glyphId : HorizontalMetricCount - 1;
        return _hmtx.ReadUInt16(entry * LongHorMetricLength);
    }
}
