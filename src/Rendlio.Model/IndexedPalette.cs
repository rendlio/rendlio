using System.Collections.Immutable;

namespace Rendlio.Model;

/// <summary>
/// FS-01 §6.7.1's legacy indexed palette: the 64-entry default table, the
/// <c>colors/indexedColors</c> override that replaces it from index 0 upward, and the two system
/// indices 64 and 65 that sit outside the table.
/// </summary>
/// <remarks>
/// <para>Sixty-six indices are addressable. Indices 0–63 come from the table below; 64 is the
/// system foreground and 65 the system background, and neither is a palette entry — an override
/// list cannot reach them. Five more, 77 to 81, are the colours Excel gives to charts and to the
/// boxes of comments; 81 is the text of every comment it writes. Any other index addresses no colour
/// at all: <b>W2005</b> and the context default.</para>
/// <para>Immutable and shared. <see cref="Default"/> is one instance for the whole process, and
/// <see cref="WithOverride(System.Collections.Generic.IReadOnlyList{Rgba})"/> returns a new one —
/// a workbook's palette is fixed the moment <c>styles.xml</c> is read, and a mutable palette
/// threaded through style resolution would make the resolved colours depend on read order.</para>
/// </remarks>
public sealed class IndexedPalette
{
    /// <summary>How many entries the §6.7.1 palette table holds — indices 0–63.</summary>
    public const int TableSize = 64;

    /// <summary>Palette index 64: system foreground (§6.7.1).</summary>
    public const int SystemForegroundIndex = 64;

    /// <summary>Palette index 65: system background (§6.7.1).</summary>
    public const int SystemBackgroundIndex = 65;

    /// <summary>
    /// The highest index of §6.7.1's table and its two system colours. Above it only 77 to 81 are colours;
    /// anything else is <b>W2005</b>.
    /// </summary>
    public const int MaxIndex = SystemBackgroundIndex;

    /// <summary>
    /// How many entries FS-02 §1's <c>Compile(formatCode, culture, date1904, palette)</c> takes:
    /// one for each <c>[ColorN]</c> a number format can name (FS-02 §14).
    /// </summary>
    public const int LegacyHandoffSize = 56;

    /// <summary>The palette index <c>[Color1]</c> names. No <c>[ColorN]</c> names one below it (FS-02 §14).</summary>
    private const int LegacyHandoffStart = TableSize - LegacyHandoffSize;

    // FS-01 §6.7.1's default palette, verbatim, index 0 upward. The duplication of 0-7 at 8-15 is
    // in the format, not a transcription slip: the legacy palette's first sixteen entries are two
    // copies of the eight EGA colours.
    private static readonly ImmutableArray<uint> DefaultTable =
    [
        0x00_0000u, 0xFF_FFFFu, 0xFF_0000u, 0x00_FF00u, 0x00_00FFu, 0xFF_FF00u, 0xFF_00FFu, 0x00_FFFFu,
        0x00_0000u, 0xFF_FFFFu, 0xFF_0000u, 0x00_FF00u, 0x00_00FFu, 0xFF_FF00u, 0xFF_00FFu, 0x00_FFFFu,
        0x80_0000u, 0x00_8000u, 0x00_0080u, 0x80_8000u, 0x80_0080u, 0x00_8080u, 0xC0_C0C0u, 0x80_8080u,
        0x99_99FFu, 0x99_3366u, 0xFF_FFCCu, 0xCC_FFFFu, 0x66_0066u, 0xFF_8080u, 0x00_66CCu, 0xCC_CCFFu,
        0x00_0080u, 0xFF_00FFu, 0xFF_FF00u, 0x00_FFFFu, 0x80_0080u, 0x80_0000u, 0x00_8080u, 0x00_00FFu,
        0x00_CCFFu, 0xCC_FFFFu, 0xCC_FFCCu, 0xFF_FF99u, 0x99_CCFFu, 0xFF_99CCu, 0xCC_99FFu, 0xFF_CC99u,
        0x33_66FFu, 0x33_CCCCu, 0x99_CC00u, 0xFF_CC00u, 0xFF_9900u, 0xFF_6600u, 0x66_6699u, 0x96_9696u,
        0x00_3366u, 0x33_9966u, 0x00_3300u, 0x33_3300u, 0x99_3300u, 0x99_3366u, 0x33_3399u, 0x33_3333u,
    ];

    private readonly ImmutableArray<Rgba> _table;
    private readonly IReadOnlyList<Rgba> _tableView;
    private readonly IReadOnlyList<Rgba> _legacy;
    private readonly IReadOnlyList<uint> _legacyValues;

    private IndexedPalette(ImmutableArray<Rgba> table)
    {
        _table = table;

        // Cut once, in the constructor, and held as the interface type the properties publish: a
        // workbook's palette is fixed when styles.xml is read, and returning an ImmutableArray
        // through IReadOnlyList boxes it on every access.
        _tableView = table;
        _legacy = ImmutableArray.Create(table, LegacyHandoffStart, LegacyHandoffSize);
        _legacyValues = ImmutableArray.CreateRange(table, LegacyHandoffStart, LegacyHandoffSize, static color => color.Value);
    }

    /// <summary>The §6.7.1 default palette — the value for a workbook declaring no <c>indexedColors</c>.</summary>
    public static IndexedPalette Default { get; } = new([.. DefaultTable.Select(Rgba.FromRgb)]);

    /// <summary>The 64 table entries, index 0 upward, including any override.</summary>
    public IReadOnlyList<Rgba> Table => _tableView;

    /// <summary>
    /// The 56-entry legacy palette FS-01 §6.7.1 hands to FS-02: indices 8–63, including any
    /// <c>indexedColors</c> override, so that <c>[ColorN]</c> is entry <c>N − 1</c> of this list.
    /// </summary>
    /// <remarks>
    /// FS-02 §1's <c>Compile</c> declares its parameter as <c>IReadOnlyList&lt;uint&gt;</c> in
    /// <c>Rendlio.NumberFormats</c>, which is a leaf library and must never reference
    /// <c>Rendlio.Model</c> — so the element type cannot be <see cref="Rgba"/> on that side of the
    /// seam. The two lists carry the same numbers: <see cref="LegacyValues"/> is this list
    /// projected onto FS-00 §6's bare <c>uint</c>, which is the shape a model-free consumer takes.
    /// </remarks>
    public IReadOnlyList<Rgba> Legacy => _legacy;

    /// <summary>
    /// <see cref="Legacy"/> as FS-00 §6's bare <c>0xRRGGBBAA</c> values — the FS-02 §1 hand-off
    /// shape, carrying no model type across the boundary.
    /// </summary>
    public IReadOnlyList<uint> LegacyValues => _legacyValues;

    /// <summary>
    /// Applies a workbook's <c>colors/indexedColors</c> override: the entries replace the palette
    /// from index 0 upward in file order, and a missing tail keeps the defaults (§6.7.1).
    /// </summary>
    /// <param name="rgbColors">
    /// The <c>rgbColor</c> entries in document order. Empty returns <see cref="Default"/>.
    /// </param>
    /// <returns>The overridden palette.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rgbColors"/> is null.</exception>
    /// <remarks>
    /// Entries past index 63 are dropped. §6.7.1 gives the override the <em>palette</em> to
    /// replace, and 64/65 are system colours rather than palette entries — a producer writing a
    /// 65th <c>rgbColor</c> is naming nothing the section defines (FS-01 OPEN-21). Real
    /// <c>indexedColors</c> lists carry exactly 64 entries.
    /// </remarks>
    public static IndexedPalette WithOverride(IReadOnlyList<Rgba> rgbColors)
    {
        ArgumentNullException.ThrowIfNull(rgbColors);
        if (rgbColors.Count == 0)
        {
            return Default;
        }

        ImmutableArray<Rgba>.Builder table = ImmutableArray.CreateBuilder<Rgba>(TableSize);
        table.AddRange(Default._table);
        for (int index = 0; index < rgbColors.Count && index < TableSize; index++)
        {
            table[index] = rgbColors[index].ToOpaque();
        }

        return new IndexedPalette(table.MoveToImmutable());
    }

    /// <summary>Resolves a SpreadsheetML <c>@indexed</c> attribute value (§6.7.1).</summary>
    /// <param name="index">The attribute value.</param>
    /// <param name="context">
    /// Where the colour element sits. It moves index 64 only: the system foreground is
    /// <c>FF000000</c> everywhere but as a fill <c>bgColor</c>, where §6.7.1 makes it
    /// <c>FFFFFFFF</c>.
    /// </param>
    /// <param name="color">The colour, or <see langword="default"/> when the index addresses nothing.</param>
    /// <returns>
    /// Whether the index is one of those §6.7.1 addresses. <see langword="false"/> is the
    /// <b>W2005</b> path.
    /// </returns>
    public bool TryGetColor(int index, ColorContext context, out Rgba color)
    {
        if (index >= 0 && index < TableSize)
        {
            color = _table[index];
            return true;
        }

        switch (index)
        {
            case SystemForegroundIndex:
                color = context == ColorContext.FillBackground ? Rgba.White : Rgba.Black;
                return true;

            case SystemBackgroundIndex:
                color = Rgba.White;
                return true;

            // Measured in Excel 16.0.20625 on 1 January 2027, as the colour of a text and of a fill:
            // 77, 78 and 79 are the line, the ground and the neutral colour of a chart, 80 and 81 the
            // ground and the text of a comment.
            case 77 or 79 or 81:
                color = Rgba.Black;
                return true;

            case 78:
                color = Rgba.White;
                return true;

            case 80:
                color = Rgba.FromRgb(0xFF_FFE1u);
                return true;

            default:
                color = default;
                return false;
        }
    }
}
