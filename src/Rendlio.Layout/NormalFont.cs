using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// The font of the workbook's grid, <c>fonts[0]</c> (FS-03 §2.1, <see cref="StyleTable.DefaultFontId"/>), as a
/// request FS-06 §1 can resolve: what a host asks for before it hands <see cref="LayoutInputs.NormalFace"/> and
/// <see cref="LayoutInputs.NormalSizePt"/> to the layout stage.
/// </summary>
/// <remarks>
/// <para>
/// <b>Here rather than in the host, because <see cref="CellFonts"/> already asks this question.</b> FS-01 §6.4
/// stores a font record as a <em>request</em>, absent members absent, so the same two tests — is the <c>name</c> a
/// family FS-06 §1 would accept, is the <c>sz</c> a size FS-06 §6 would accept — decide both what the grid's face
/// is asked for and what every cell inherits when its own record states neither. Those tests are
/// <see cref="CellFonts.NonBlank"/> and <see cref="CellFonts.Size"/>, and this type calls them.
/// </para>
/// <para>
/// <b>The two fallbacks are for a table that no workbook was read into.</b> The reader gives the first font a
/// face and a size where the file leaves them out (FS-01 §6.4). In a table that states neither, the family falls to
/// <see cref="FallbackFamily"/>, FS-06 §1 step 6's own end of the resolution chain, and the size to
/// <see cref="FallbackSizePt"/>, the size of Excel's own default font.
/// </para>
/// <para>
/// Pure: a function of the style table alone. No clock, no culture, no randomness (FS-00 §3 R4).
/// </para>
/// </remarks>
public static class NormalFont
{
    /// <summary>
    /// The size a first font stating no <c>sz</c> is asked for, in points. See this type's remarks for why it is a
    /// fallback and not a default.
    /// </summary>
    public const double FallbackSizePt = 11.0;

    /// <summary>
    /// The family a first font stating no <c>name</c> is asked for: FS-06 §1 step 6's last
    /// resort, which §2 bundles.
    /// </summary>
    /// <remarks>
    /// A property rather than a <see langword="const"/> forwarding
    /// <see cref="FontResolver.LastResortFamily"/>: a cross-assembly constant is baked into this
    /// assembly at compile time, so a rename in <c>Rendlio.Text</c> would leave a stale literal here
    /// that still compiled and no longer named a bundled face.
    /// </remarks>
    public static string FallbackFamily => FontResolver.LastResortFamily;

    /// <summary>
    /// The FS-06 §1 request for the font of the workbook's grid: its family, and the two toggles the
    /// record states.
    /// </summary>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <returns>The key to resolve through <see cref="FontResolver.Resolve"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <c>bold</c> and <c>italic</c> are taken as the record writes them rather than forced off: FS-01
    /// §6.4 stores them as facts about the font, and a workbook whose first font is bold measures its
    /// columns with a bold face.
    /// </remarks>
    public static FontKey KeyOf(StyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(styles);

        FontRecord normal = styles.ResolveFont(StyleTable.DefaultFontId);
        return new FontKey(CellFonts.NonBlank(normal.Name) ?? FallbackFamily, normal.Bold, normal.Italic);
    }

    /// <summary>The first font record's size in points, or <see cref="FallbackSizePt"/>.</summary>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <returns>A finite number of points above zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is <see langword="null"/>.</exception>
    public static double SizePtOf(StyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(styles);

        return CellFonts.Size(styles.ResolveFont(StyleTable.DefaultFontId).SizePt) ?? FallbackSizePt;
    }
}
