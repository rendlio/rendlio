namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §14's eight named colour modifiers, as sRGB <c>0xRRGGBBAA</c> (FS-00 §6). These are the
/// classic palette values the modifier names carry, not theme colours.
/// </summary>
/// <remarks>
/// Colour names are case-insensitive (§14), and locale colour names other than English are not
/// recognised — that matches the stored file format, which always spells them in English.
/// </remarks>
internal static class NamedColors
{
    /// <summary>
    /// Resolves a bracket modifier's content as one of §14's eight names.
    /// </summary>
    /// <param name="name">The bracket content, without the brackets.</param>
    /// <param name="color">The colour as <c>0xRRGGBBAA</c>.</param>
    /// <returns>Whether the content named one of the eight.</returns>
    internal static bool TryResolve(string name, out uint color)
    {
        uint? resolved = name.ToUpperInvariant() switch
        {
            "BLACK" => 0x000000FFu,
            "WHITE" => 0xFFFFFFFFu,
            "RED" => 0xFF0000FFu,
            "GREEN" => 0x00FF00FFu,
            "MAGENTA" => 0xFF00FFFFu,
            "YELLOW" => 0xFFFF00FFu,
            "CYAN" => 0x00FFFFFFu,
            "BLUE" => 0x0000FFFFu,
            _ => null,
        };

        color = resolved ?? 0u;
        return resolved.HasValue;
    }
}
