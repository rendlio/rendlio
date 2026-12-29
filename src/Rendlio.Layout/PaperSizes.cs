using System.Collections.Frozen;

namespace Rendlio.Layout;

/// <summary>
/// One paper size in points, portrait as FS-03 §5.1's table prints it — width first, height second,
/// and neither reordered to satisfy an assumption that width is the smaller of the two.
/// </summary>
/// <remarks>
/// Code 4 (Ledger, 17 × 11 in → 1224 × 792) is why that last clause is written down: §5.1 lists it
/// in the "portrait" column with its width exceeding its height, and §5.2's landscape swap is stated
/// against "the resolved paper size" without qualification. Normalising the pair here would silently
/// turn Ledger into Tabloid.
/// </remarks>
/// <param name="WidthPt">The width in points.</param>
/// <param name="HeightPt">The height in points.</param>
internal readonly record struct PaperSize(double WidthPt, double HeightPt)
{
    /// <summary>The same size with §5.2's landscape swap applied.</summary>
    /// <returns>Height and width exchanged.</returns>
    internal PaperSize Swapped() => new(HeightPt, WidthPt);
}

/// <summary>
/// FS-03 §5.1's paper-size table — the <c>pageSetup/@paperSize</c> codes the module resolves, and the
/// two unit conversions that produce them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Computed, never transcribed.</b> §5.1 prints a points column rounded to two decimals for
/// display and then says so outright: "table values are rounded to 2 dp for display, the
/// implementation computes from the exact constant". So every row below states the size in the unit
/// §5.1 states it in — inches or millimetres — and the conversion happens here. A row typed as
/// <c>595.28</c> would be 0.0044 pt narrower than A4 on every page the engine ever emits, which is
/// under EPS at one edge and not under it once a hundred columns have accumulated against the
/// budget.
/// </para>
/// <para>
/// <b>A lookup, not a list.</b> The codes are sparse (1, 3, 4, 5, … 66, 70) and §5.1's rule for one
/// that is absent is a report entry rather than a neighbouring row, so an array indexed by code
/// would need the same miss branch and a hundred empty slots to carry it.
/// </para>
/// </remarks>
internal static class PaperSizes
{
    /// <summary>
    /// The code that names no paper: <b>0</b>. Excel reads it as no code at all and prints on whatever
    /// the printer holds (§5.1), so here it takes the run's default paper.
    /// </summary>
    internal const int NoPaperCode = 0;

    /// <summary>Letter's code, <b>1</b>.</summary>
    internal const int LetterCode = 1;

    /// <summary>Points per inch — FS-00 §6's unit, and §5.1's inch rows multiply by it.</summary>
    internal const double PointsPerInch = 72.0;

    /// <summary>
    /// Millimetres per inch, so that §5.1's stated conversion constant is <c>PointsPerInch /
    /// MillimetresPerInch</c> — "72 / 25.4 exactly", written as the division the FS writes rather
    /// than as a pre-divided decimal that would round once before any page did.
    /// </summary>
    internal const double MillimetresPerInch = 25.4;

    private static readonly FrozenDictionary<int, PaperSize> Table = new Dictionary<int, PaperSize>
    {
        [LetterCode] = Inches(8.5, 11),
        [2] = Inches(8.5, 11),
        [3] = Inches(11, 17),
        [4] = Inches(17, 11),
        [5] = Inches(8.5, 14),
        [6] = Inches(5.5, 8.5),
        [7] = Inches(7.25, 10.5),
        [8] = Millimetres(297, 420),
        [9] = Millimetres(210, 297),
        [10] = Millimetres(210, 297),
        [11] = Millimetres(148, 210),
        [12] = Millimetres(257, 364),
        [13] = Millimetres(182, 257),
        [14] = Inches(8.5, 13),
        [15] = Millimetres(215, 275),
        [16] = Inches(10, 14),
        [17] = Inches(11, 17),
        [18] = Inches(8.5, 11),
        [19] = Inches(3.875, 8.875),
        [20] = Inches(4.125, 9.5),
        [24] = Inches(17, 22),
        [25] = Inches(22, 34),
        [26] = Inches(34, 44),
        [27] = Millimetres(110, 220),
        [28] = Millimetres(162, 229),
        [29] = Millimetres(324, 458),
        [30] = Millimetres(229, 324),
        [31] = Millimetres(114, 162),
        [33] = Millimetres(250, 353),
        [34] = Millimetres(176, 250),
        [37] = Inches(3.875, 7.5),
        [43] = Millimetres(100, 148),
        [66] = Millimetres(420, 594),
        [70] = Millimetres(105, 148),
    }.ToFrozenDictionary();

    /// <summary>
    /// The size §5.1's <see cref="LetterCode"/> row names, which §5.1 also substitutes for a code it
    /// does not know.
    /// </summary>
    internal static PaperSize Letter => Table[LetterCode];

    /// <summary>How many rows §5.1's table has, so a test can say the transcription is complete.</summary>
    internal static int Count => Table.Count;

    /// <summary>The codes §5.1's table names, ascending.</summary>
    /// <returns>The codes, in ascending order so the sequence is stable to compare against.</returns>
    internal static IEnumerable<int> Codes() => Table.Keys.Order();

    /// <summary>Looks a <c>@paperSize</c> code up in §5.1's table.</summary>
    /// <param name="code">The code as the file states it.</param>
    /// <param name="size">The size in points, portrait.</param>
    /// <returns>Whether §5.1's table has a row for the code.</returns>
    internal static bool TryGet(int code, out PaperSize size) => Table.TryGetValue(code, out size);

    /// <summary>The size of a paper <c>--default-paper</c> names, out of the same table.</summary>
    /// <param name="paper">The paper.</param>
    /// <returns>The size in points, portrait.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="paper"/> is not a declared value.</exception>
    internal static PaperSize Of(DefaultPaper paper) => Table[paper switch
    {
        DefaultPaper.Letter => LetterCode,
        DefaultPaper.Legal => 5,
        DefaultPaper.A3 => 8,
        DefaultPaper.A4 => 9,
        DefaultPaper.A5 => 11,
        _ => throw new ArgumentOutOfRangeException(nameof(paper), paper, null),
    }];

    /// <summary>A row §5.1 states in inches.</summary>
    /// <param name="width">The width in inches.</param>
    /// <param name="height">The height in inches.</param>
    /// <returns>The size in points.</returns>
    private static PaperSize Inches(double width, double height) =>
        new(width * PointsPerInch, height * PointsPerInch);

    /// <summary>A row §5.1 states in millimetres.</summary>
    /// <param name="width">The width in millimetres.</param>
    /// <param name="height">The height in millimetres.</param>
    /// <returns>The size in points, through §5.1's exact <c>72 / 25.4</c>.</returns>
    private static PaperSize Millimetres(double width, double height) =>
        new(
            width * (PointsPerInch / MillimetresPerInch),
            height * (PointsPerInch / MillimetresPerInch));
}
