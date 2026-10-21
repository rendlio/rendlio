namespace Rendlio.Text.Tests;

/// <summary>
/// The numbers FS-06 §6's assertions are held to, read out of the vendored
/// <c>Carlito-Regular.ttf</c>'s own binary tables.
/// </summary>
/// <remarks>
/// <para>
/// <b>Ground truth, not a capture.</b> Every value below was read from the font file with a
/// throwaway table reader — <c>cmap</c> for the glyph ids, <c>hmtx</c> for the advances,
/// <c>GSUB</c>'s <c>liga</c> lookup for the ligature and <c>GPOS</c>'s <c>kern</c> lookup for the
/// pair adjustment — and not from anything this repository shapes. That is the whole point: an
/// oracle taken from the code under test proves only that the code agrees with itself.
/// <c>spec/fixtures/TXT/shape-kern-liga/README.md</c> records where each number came from, down to
/// the lookup index.
/// </para>
/// <para>
/// They are pinned to <c>Assets/manifest.json</c>'s Carlito 1.104, whose digest
/// <c>BundledAssetsTests</c> holds to the committed bytes. A re-vendoring that changed the font
/// would move these, and that is a change a human has to make deliberately.
/// </para>
/// </remarks>
internal static class CarlitoTables
{
    /// <summary><c>head.unitsPerEm</c>.</summary>
    internal const int UnitsPerEm = 2048;

    /// <summary><c>cmap</c>: U+0041 LATIN CAPITAL LETTER A.</summary>
    internal const ushort CapitalA = 3;

    /// <summary><c>cmap</c>: U+0056 LATIN CAPITAL LETTER V.</summary>
    internal const ushort CapitalV = 40;

    /// <summary><c>cmap</c>: U+0020 SPACE.</summary>
    internal const ushort Space = 2;

    /// <summary><c>cmap</c>: U+0066 LATIN SMALL LETTER F.</summary>
    internal const ushort SmallF = 61;

    /// <summary><c>cmap</c>: U+0069 LATIN SMALL LETTER I.</summary>
    internal const ushort SmallI = 98;

    /// <summary>
    /// <c>GSUB</c> lookup 37 (type 4, LigatureSubst) under <c>latn/dflt</c>: <c>f</c> + <c>i</c>
    /// substituted by one glyph. The <c>liga</c> feature FS-06 §6.5 switches on is what reaches it.
    /// </summary>
    internal const ushort FiLigature = 67;

    /// <summary><c>.notdef</c> — the placeholder FS-06 §6.7 counts.</summary>
    internal const ushort Notdef = 0;

    /// <summary><c>hmtx</c> advance of <see cref="CapitalA"/>, before kerning.</summary>
    internal const int AdvanceA = 1185;

    /// <summary><c>hmtx</c> advance of <see cref="CapitalV"/>.</summary>
    internal const int AdvanceV = 1162;

    /// <summary><c>hmtx</c> advance of <see cref="Space"/>.</summary>
    internal const int AdvanceSpace = 463;

    /// <summary><c>hmtx</c> advance of <see cref="SmallF"/>.</summary>
    internal const int AdvanceF = 625;

    /// <summary><c>hmtx</c> advance of <see cref="SmallI"/>.</summary>
    internal const int AdvanceI = 470;

    /// <summary><c>hmtx</c> advance of <see cref="FiLigature"/>.</summary>
    internal const int AdvanceFiLigature = 1084;

    /// <summary><c>hmtx</c> advance of <see cref="Notdef"/>.</summary>
    internal const int AdvanceNotdef = 1038;

    /// <summary>
    /// <c>GPOS</c> lookup 1 (type 9 Extension → type 2 PairPos, format 2, <c>valueFormat1</c>
    /// <c>0x0004</c> = XAdvance) under <c>latn/dflt</c>: <see cref="CapitalA"/> in class 101
    /// followed by <see cref="CapitalV"/> in class 24. The <c>kern</c> feature FS-06 §6.5 switches
    /// on is what reaches it.
    /// </summary>
    internal const int KernAV = -89;

    /// <summary>
    /// FS-06 §6.6's conversion, written in the FS's own order:
    /// <c>advPt = hb_advance / upem × sizePt</c>.
    /// </summary>
    /// <param name="designUnits">The advance or offset in the font's design units.</param>
    /// <param name="sizePt">The em size in points.</param>
    /// <returns>The value in points.</returns>
    internal static double Pt(int designUnits, double sizePt = ShapedRuns.SizePt) =>
        designUnits / (double)UnitsPerEm * sizePt;
}
