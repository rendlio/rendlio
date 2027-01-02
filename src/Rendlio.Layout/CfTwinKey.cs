using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §1's twin key: the comparison of ids that finds the classic <c>cfRule</c> of an
/// <c>x14:cfRule</c>, and the comparison of cells that chooses between several that state one id.
/// </summary>
/// <remarks>
/// <para>Both comparisons are deliberately free of the host's globalization data. §1 asks for an
/// <b>ASCII</b> case-insensitive id comparison and a <b>set</b> comparison of cells, and FS-00 §3
/// R4 makes "the same input gives the same answer on any host" a product rule — the module has
/// already measured one comparison primitive whose answer moves with the runtime's ICU build
/// (FS-04 Open 12, <see cref="CfTextFold"/>), so neither of these reaches for one.</para>
/// </remarks>
internal static class CfTwinKey
{
    /// <summary>
    /// §1's id half: <c>x14:cfRule/@id</c> against <see cref="CfRule.TwinId"/>, "compared as an
    /// ASCII case-insensitive string (a GUID's hex digits are case-insensitive, RFC 4122 §3)".
    /// </summary>
    /// <param name="left">One id, or <see langword="null"/> when the element states none.</param>
    /// <param name="right">The other.</param>
    /// <returns>Whether the two ids are the same under §1's comparison. A null never matches.</returns>
    /// <remarks>
    /// <para><b>ASCII, and not <see cref="StringComparison.OrdinalIgnoreCase"/>.</b> §1 says ASCII
    /// and gives the reason in the same breath — hex digits. <c>OrdinalIgnoreCase</c> folds the
    /// whole Unicode range through invariant uppercasing, so it would call <c>{Á…}</c> and
    /// <c>{á…}</c> the same twin, which is a decision about a producer's non-GUID id that §1 does
    /// not make. Nothing is lost on the ids §1 is actually about: over <c>0-9 a-f A-F</c>, braces
    /// and hyphens the two comparisons agree exactly.</para>
    /// <para><b>Not <c>System.Text.Ascii.EqualsIgnoreCase</c> either</b>, which answers
    /// <see langword="false"/> when either side holds a non-ASCII character — so two byte-identical
    /// non-ASCII ids would fail to match each other. "ASCII case-insensitive" folds the ASCII
    /// letters; it does not refuse the rest.</para>
    /// </remarks>
    internal static bool SameId(string? left, string? right)
    {
        if (left is null || right is null || left.Length != right.Length)
        {
            return false;
        }

        for (int at = 0; at < left.Length; at++)
        {
            if (Fold(left[at]) != Fold(right[at]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// §1's range half: whether an <c>xm:sqref</c> "covers the same cells" as a rule's
    /// <see cref="CfRule.Ranges"/>, "compared as a cell set, not element-wise".
    /// </summary>
    /// <param name="left">One side's ranges, in document order.</param>
    /// <param name="right">The other side's.</param>
    /// <returns>Whether the two cover exactly the same cells.</returns>
    /// <remarks>
    /// <para>So <c>A1:A2 A3:A4</c> equals <c>A1:A4</c>, the order the ranges are written in never
    /// matters, and overlap inside one side is absorbed.</para>
    /// <para><b>No cell is materialised, and no grid either.</b> The comparison is made on the rows
    /// where a range starts or ends, by counting columns (<see cref="CfRangeSweep"/>). §1 states the
    /// same answer over the tiles the ranges' edges cut, which is <c>(2n)²</c> of them for <c>n</c>
    /// ranges: a file can write enough ranges for a grid of that size to be gigabytes.</para>
    /// <para>Corners are read either way round, the same reading
    /// <see cref="CfRanges.Contains(CellRange, CellRef)"/> takes: FS-01 §4.1 orders them, but
    /// <see cref="CellRange"/> is a public struct a consumer can
    /// construct inverted, and a set comparison that read an inverted range as empty would merge a
    /// twin onto the wrong rule rather than fail loudly.</para>
    /// <para>Two empty lists cover the same cells — none — and compare equal; an empty list against
    /// a non-empty one does not. A classic rule reaches this with no range when FS-01 §4.2 refused
    /// every token of its <c>@sqref</c>, and an <c>x14:cfRule</c> does when its block states no
    /// <c>xm:sqref</c>.</para>
    /// </remarks>
    internal static bool SameCells(IReadOnlyList<CellRange> left, IReadOnlyList<CellRange> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (left.Count == 0 || right.Count == 0)
        {
            return left.Count == right.Count;
        }

        if (left.Count == 1 && right.Count == 1)
        {
            return CfRanges.BoundingBox(left) == CfRanges.BoundingBox(right);
        }

        // The two sides are equal exactly when, on every row, each covers as many columns as the two
        // of them together do. All three counts change only where a range starts or ends, so the rows
        // looked at are the ranges' own edges and never the cells between them.
        CfRangeSweep[] sweeps = [new(left), new(right), new([.. left, .. right])];
        while (sweeps[2].NextChange is long row)
        {
            foreach (CfRangeSweep sweep in sweeps)
            {
                sweep.MoveTo(row);
            }

            if (sweeps[0].CoveredColumns != sweeps[2].CoveredColumns
                || sweeps[1].CoveredColumns != sweeps[2].CoveredColumns)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>What <see cref="SameCells"/> costs, in the look-ups of <see cref="CfCaps"/>.</summary>
    /// <param name="left">One side's ranges.</param>
    /// <param name="right">The other side's.</param>
    /// <returns>The cost. Every range is in two of three sweeps.</returns>
    internal static long CostOf(IReadOnlyList<CellRange> left, IReadOnlyList<CellRange> right) =>
        left.Count <= 1 && right.Count <= 1 ? 1L : 16L + (4L * (left.Count + right.Count));

    /// <summary><see cref="SameId"/> as the comparer a lookup by id takes.</summary>
    internal static IEqualityComparer<string> IdComparer { get; } = new Ids();

    /// <summary>
    /// ASCII case folding: the twenty-six uppercase letters and nothing else. <c>char</c>
    /// arithmetic rather than <see cref="char.ToLowerInvariant(char)"/>, which folds the whole
    /// Unicode range.
    /// </summary>
    private static char Fold(char character) =>
        character is >= 'A' and <= 'Z' ? (char)(character + ('a' - 'A')) : character;

    private sealed class Ids : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => SameId(x, y);

        public int GetHashCode(string obj)
        {
            // The hash of a text, which whoever writes the ids cannot aim at, and no sum of our own over the
            // letters: "a~" and "b_" had one, and so had 60,000 ids made of the two (FS-12 §2, T19).
            return string.Create(obj.Length, obj, static (folded, id) =>
            {
                for (int at = 0; at < folded.Length; at++)
                {
                    folded[at] = Fold(id[at]);
                }
            }).GetHashCode(StringComparison.Ordinal);
        }
    }
}
