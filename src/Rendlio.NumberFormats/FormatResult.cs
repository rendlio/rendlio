namespace Rendlio.NumberFormats;

/// <summary>
/// One cell's formatted display (FS-02 §1) — what layout draws, plus the metadata it aligns and
/// hashes by.
/// </summary>
/// <param name="Segments">
/// The display, in order. Fills and skips are unresolved here: layout expands them once it has
/// measured the fixed segments against the cell width (§17).
/// </param>
/// <param name="ColorOverride">
/// The selected section's colour as sRGB <c>0xRRGGBBAA</c>, or null to keep the font colour from
/// FS-01. Layout writes <c>TextRun.rgba = ColorOverride ?? fontColor</c> (FS-08), and the override
/// covers the whole cell text — fills and the <c>#</c> hash fill included (§14).
/// </param>
/// <param name="Class">
/// What the cell counts as for general alignment (§17). A number is
/// <see cref="ValueClass.Date"/> exactly when the applied section is a date or elapsed section.
/// </param>
/// <param name="NumericHashEligible">
/// Whether §17's too-narrow rule may replace the display with <c>#</c> repeats: true for a number, a
/// date, a boolean and an error, for the hash-fill cases of §6, §9 and §10, and for a text its format makes
/// longer than 255 characters; false for any other text and for a blank.
/// </param>
/// <param name="Diagnostics">
/// This occurrence's decisions FS-09 must publish. Never null, and empty when the module rendered
/// the occurrence faithfully — a diagnostic in a return value cannot be dropped, which is why
/// FS-02 §1 chose this shape over handing the module a report accumulator.
/// </param>
public sealed record FormatResult(
    IReadOnlyList<OutSegment> Segments,
    uint? ColorOverride,
    ValueClass Class,
    bool NumericHashEligible,
    IReadOnlyList<FormatDiagnostic> Diagnostics)
{
    /// <summary>
    /// The number that <see cref="Segments"/> shows as <c>General</c>, which a column too narrow for it shortens (§11);
    /// <see langword="null"/> for what is no number, and for a number in any other format.
    /// </summary>
    public GeneralNumber? General { get; init; }

    /// <summary>The characters Excel prints of one formatted value, a skip and the copies of a fill among them.</summary>
    internal const int LongestFormattedValue = 255;

    /// <summary>
    /// Whether a formatted value is longer than Excel prints: 255 characters, a skip counted as one. The cell is
    /// filled with <c>#</c> instead, however wide it is (measured).
    /// </summary>
    /// <param name="segments">The display.</param>
    /// <returns><see langword="true"/> from 256 characters on.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="segments"/> is <see langword="null"/>.</exception>
    public static bool IsTooLong(IReadOnlyList<OutSegment> segments) => Length(segments) > LongestFormattedValue;

    /// <summary>
    /// How often a fill may repeat its character: Excel ends a fill where the whole display, a skip counted as one,
    /// has 255 characters, and leaves the rest of the cell empty (measured in ranges up to 200 columns wide).
    /// </summary>
    /// <param name="segments">The display.</param>
    /// <returns>The characters that are left for the fill; 0 for a display that has 255 or more without it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="segments"/> is <see langword="null"/>.</exception>
    public static int LeftForFill(IReadOnlyList<OutSegment> segments) => Math.Max(0, LongestFormattedValue - Length(segments));

    internal static int Length(IReadOnlyList<OutSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);

        int length = 0;
        foreach (OutSegment segment in segments)
        {
            length += segment switch
            {
                OutText text => text.Text.Length,
                OutSkip => 1,
                _ => 0,
            };
        }

        return length;
    }
}
