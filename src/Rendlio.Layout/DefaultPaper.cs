namespace Rendlio.Layout;

/// <summary>
/// The papers FS-10 §2's <c>--default-paper</c> can name: what a sheet prints on that names no paper
/// itself (FS-03 §5.1).
/// </summary>
public enum DefaultPaper
{
    /// <summary>Letter, 8.5 × 11 in. The default, and the file format's own.</summary>
    Letter,

    /// <summary>Legal, 8.5 × 14 in.</summary>
    Legal,

    /// <summary>A3, 297 × 420 mm.</summary>
    A3,

    /// <summary>A4, 210 × 297 mm.</summary>
    A4,

    /// <summary>A5, 148 × 210 mm.</summary>
    A5,
}

/// <summary>
/// The <c>--default-paper</c> tokens, spelled once: the command line reads these and the FS-10 §7.1
/// form echoes them.
/// </summary>
public static class DefaultPaperNames
{
    /// <summary>The token FS-10 §2 accepts for a paper.</summary>
    /// <param name="paper">The paper.</param>
    /// <returns><c>letter</c>, <c>legal</c>, <c>a3</c>, <c>a4</c> or <c>a5</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="paper"/> is not a declared value.</exception>
    public static string ToToken(this DefaultPaper paper) => paper switch
    {
        DefaultPaper.Letter => "letter",
        DefaultPaper.Legal => "legal",
        DefaultPaper.A3 => "a3",
        DefaultPaper.A4 => "a4",
        DefaultPaper.A5 => "a5",
        _ => throw new ArgumentOutOfRangeException(nameof(paper), paper, null),
    };
}
