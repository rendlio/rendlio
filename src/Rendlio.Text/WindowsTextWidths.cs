namespace Rendlio.Text;

/// <summary>
/// The advances of one font a character at a time, in whole pixels of a device: how Windows programs count
/// text on the display, without shaping and without kerning.
/// </summary>
public sealed class WindowsTextWidths
{
    /// <summary>The first character of the scripts whose characters are an em wide.</summary>
    private const int FirstFullWidth = 0x2E80;

    private readonly SfntCharacterMap _characters;
    private readonly SfntHorizontalMetrics _advances;

    private WindowsTextWidths(SfntCharacterMap characters, SfntHorizontalMetrics advances)
    {
        _characters = characters;
        _advances = advances;
    }

    /// <summary>Reads the tables of one resolved font.</summary>
    /// <param name="font">The font, as FS-06 §1 produced it.</param>
    /// <returns>Its advances.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no font bytes.</exception>
    /// <exception cref="FormatException">The font bytes cannot be read as an sfnt.</exception>
    public static WindowsTextWidths Read(ResolvedFont font)
    {
        SfntFont face = FontMeasurement.ReadFace(font);
        return new WindowsTextWidths(SfntCharacterMap.Read(face), SfntHorizontalMetrics.Read(face));
    }

    /// <summary>The advance of one character, rounded to a whole pixel.</summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="emPx">The em in pixels.</param>
    /// <returns>
    /// The advance; an em for a character of an East Asian script this font does not have, because the font
    /// that is taken instead has it that wide.
    /// </returns>
    public int AdvancePx(int codePoint, double emPx)
    {
        ushort glyph = _characters.GlyphId(codePoint);
        return glyph == 0 && codePoint >= FirstFullWidth
            ? (int)Math.Floor(emPx + 0.5)
            : (int)Math.Floor((_advances.AdvanceWidth(glyph) * emPx / _advances.UnitsPerEm) + 0.5);
    }

    /// <summary>The advance of the glyph a font has for characters it does not know, in whole pixels.</summary>
    /// <param name="emPx">The font's size in pixels.</param>
    /// <returns>The advance.</returns>
    public int MissingAdvancePx(double emPx) => (int)Math.Floor((_advances.AdvanceWidth(0) * emPx / _advances.UnitsPerEm) + 0.5);
}
