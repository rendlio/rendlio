using System.Collections.Immutable;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §10's table: the families that are asked first for a letter the font in use does not have, once
/// the bundled ones have been asked.
/// </summary>
/// <remarks>
/// <para>
/// Measured, not chosen: Excel printed 1,721 characters in each of Calibri, Times New Roman, Courier New and
/// Georgia, and its PDF names the font each one was drawn with. For every Chinese, Japanese or Korean
/// character but four of 1,385, that is the first family of the row that has it.
/// </para>
/// <para>
/// A published list and not a rule to widen in code, like FS-06 §3's table. A family that is on no list is
/// found all the same, after these, in the order of the scan: that is how a computer without Microsoft's
/// fonts gets to its Noto.
/// </para>
/// </remarks>
internal static class FallbackOrder
{
    private static readonly ImmutableArray<string> Sans =
    [
        "Cambria Math", "MS Gothic", "Yu Gothic", "Malgun Gothic", "Microsoft JhengHei", "Microsoft YaHei",
        "MingLiU-ExtB", "Segoe UI Emoji", "Segoe UI Symbol",
    ];

    private static readonly ImmutableArray<string> Serif =
    [
        "Cambria Math", "MS Mincho", "Yu Gothic", "PMingLiU", "SimSun", "Microsoft YaHei", "Batang",
        "Malgun Gothic", "PMingLiU-ExtB", "Segoe UI Emoji", "Segoe UI Symbol",
    ];

    private static readonly ImmutableArray<string> Monospace =
    [
        "Cambria Math", "Yu Gothic", "Malgun Gothic", "Microsoft JhengHei", "Microsoft YaHei",
        "MingLiU-ExtB", "Segoe UI Emoji", "Segoe UI Symbol",
    ];

    /// <summary>The families to ask, first to last.</summary>
    /// <param name="inUse">The kind of font the rest of the text is drawn with.</param>
    /// <returns>The families.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="inUse"/> is not one of the three kinds.</exception>
    internal static ImmutableArray<string> For(FontFamilyClass inUse) => inUse switch
    {
        FontFamilyClass.Sans => Sans,
        FontFamilyClass.Serif => Serif,
        FontFamilyClass.Monospace => Monospace,
        _ => throw new ArgumentOutOfRangeException(nameof(inUse), inUse, null),
    };
}
