namespace Rendlio.Text.Tests;

/// <summary>
/// The numbers the middle link of FS-06 §6.4's M1 chain is held to, read out of the vendored
/// <c>Caladea-Regular.ttf</c>'s own binary tables.
/// </summary>
/// <remarks>
/// <para>
/// The chain is "bundled Carlito → Caladea → last resort", and the only thing that can tell its
/// second link from its third is a character Carlito does not carry and Caladea does. U+0301
/// COMBINING ACUTE ACCENT is that character: Carlito's <c>cmap</c> maps it to nothing and Caladea's
/// maps it to a real glyph, which is also the difference FS-06 §6.4's cluster-not-character rule is
/// argued from. Both halves were read with a throwaway table reader over the committed font files,
/// not captured from anything this repository shapes — the same posture, and the same reason, as
/// <see cref="CarlitoTables"/>.
/// </para>
/// <para>
/// Pinned to <c>Assets/manifest.json</c>'s Caladea 1.001, whose digest
/// <c>f1e899278b7b4491aba5b6a8253c4b04c050cc59b21865be5c37559a775153cd</c>
/// <c>BundledAssetsTests</c> holds to the committed bytes.
/// </para>
/// </remarks>
internal static class CaladeaTables
{
    /// <summary>The family, as the font's own <c>name</c> table and the manifest spell it.</summary>
    internal const string Family = "Caladea";

    /// <summary><c>head.unitsPerEm</c>. Half Carlito's, which is why the two cannot share a table.</summary>
    internal const int UnitsPerEm = 1000;

    /// <summary>
    /// <c>cmap</c> (platform 3, encoding 1, format 4): U+0301 COMBINING ACUTE ACCENT — the glyph
    /// Carlito has no entry for at all.
    /// </summary>
    internal const ushort CombiningAcute = 289;

    /// <summary>
    /// <c>hmtx</c> advance of <see cref="CombiningAcute"/>: zero, as a combining mark's is.
    /// </summary>
    internal const int AdvanceCombiningAcute = 0;

    /// <summary>
    /// FS-06 §6.6's conversion over Caladea's em square:
    /// <c>advPt = hb_advance / upem × sizePt</c>.
    /// </summary>
    /// <param name="designUnits">The advance or offset in the font's design units.</param>
    /// <param name="sizePt">The em size in points.</param>
    /// <returns>The value in points.</returns>
    internal static double Pt(int designUnits, double sizePt = ShapedRuns.SizePt) =>
        designUnits / (double)UnitsPerEm * sizePt;
}
