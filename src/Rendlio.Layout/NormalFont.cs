using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// The Normal cell style's font as a request FS-06 §1 can resolve — what a host has to ask for
/// before it can hand <see cref="LayoutInputs.NormalFace"/> and
/// <see cref="LayoutInputs.NormalSizePt"/> to the layout stage (FS-03 §2.1, "receives the Normal
/// style's resolved face").
/// </summary>
/// <remarks>
/// <para>
/// <b>Here rather than in the host, because <see cref="CellFonts"/> already asks this question.</b>
/// FS-01 §6.1 names the <c>builtinId="0"</c> named style as the workbook default font and
/// <see cref="StyleTable.DefaultFontId"/> is that resolution; §6.4 stores the record as a
/// <em>request</em>, absent members absent, so the same two tests — is the <c>name</c> a family FS-06
/// §1 would accept, is the <c>sz</c> a size FS-06 §6 would accept — decide both what the Normal face
/// is asked for and what every cell inherits when its own record states neither. Those tests are
/// <see cref="CellFonts.NonBlank"/> and <see cref="CellFonts.Size"/>, and this type calls them: a
/// host that spelled them again would be a second reading of §6.4 that could drift from the one the
/// cells use, and the run would then measure its columns with one face and draw them with another.
/// </para>
/// <para>
/// <b>The two fallbacks are FS-01 OPEN-32 (e)'s documented ones, not choices taken here.</b> That
/// row records the silence in as many words — §6.1's "default font" names neither a typeface nor a
/// size, <see cref="FontRecord.Default"/> invents neither, and "picking Calibri 11 would be guessing
/// at Excel's built-in workbook font" — and hands physical resolution to FS-06. So the family falls
/// to <see cref="FallbackFamily"/>, which is FS-06 §1 step 6's own end of the resolution chain and
/// the family §2 bundles; the FS states that one outright. The size has no such step, and
/// <see cref="FallbackSizePt"/> is the value FS-06 §5's acceptance anchor and FS-03 §3.2's sanity
/// anchor are both written at — "Calibri/Carlito 11pt must yield 20 px = 15 pt", and "Calibri 11 …
/// with lineHeight ≈ 13.4 pt → need ≈ 14.9 → 15 pt = Excel's default". Neither arm is reachable from
/// a workbook whose Normal record states a face and a size, which is every workbook a producer
/// writes; both exist because <see cref="LayoutInputs.NormalSizePt"/> is not nullable and
/// <see cref="FontResolver.Resolve"/> refuses a blank family, so <em>something</em> has to be asked
/// for and the honest thing is to say which rule supplied it.
/// </para>
/// <para>
/// Pure: a function of the style table alone. No clock, no culture, no randomness (FS-00 §3 R4).
/// </para>
/// </remarks>
public static class NormalFont
{
    /// <summary>
    /// The size a Normal record stating no <c>sz</c> is asked for, in points — FS-06 §5's and FS-03
    /// §3.2's shared anchor. See this type's remarks for why it is a fallback and not a default.
    /// </summary>
    public const double FallbackSizePt = 11.0;

    /// <summary>
    /// The family a Normal record stating no <c>name</c> is asked for: FS-06 §1 step 6's last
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
    /// The FS-06 §1 request for the workbook's Normal font: its family, and the two toggles the
    /// record states.
    /// </summary>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <returns>The key to resolve through <see cref="FontResolver.Resolve"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <c>bold</c> and <c>italic</c> are taken as the record writes them rather than forced off: FS-01
    /// §6.4 stores them as facts about the Normal style, and a workbook whose default font is bold
    /// measures its columns with a bold face.
    /// </remarks>
    public static FontKey KeyOf(StyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(styles);

        FontRecord normal = styles.ResolveFont(styles.DefaultFontId);
        return new FontKey(CellFonts.NonBlank(normal.Name) ?? FallbackFamily, normal.Bold, normal.Italic);
    }

    /// <summary>The Normal font record's size in points, or <see cref="FallbackSizePt"/>.</summary>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <returns>A finite number of points above zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is <see langword="null"/>.</exception>
    public static double SizePtOf(StyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(styles);

        return CellFonts.Size(styles.ResolveFont(styles.DefaultFontId).SizePt) ?? FallbackSizePt;
    }
}
