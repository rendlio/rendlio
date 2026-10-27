using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §1's twin key: the two halves an <c>x14:cfRule</c> and a classic <c>cfRule</c> both have
/// to agree on before <see cref="CfTwinMerge"/> will merge them.
/// </summary>
/// <remarks>
/// <para>"Neither half decides alone — every rule in a block carries the block's <c>@sqref</c>, so
/// <c>xm:sqref</c> cannot choose between them, and one GUID written into two blocks would
/// otherwise merge across ranges."</para>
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
    /// <para>§1's decomposition, verbatim: "let <c>L_row</c> be the sorted distinct values of every
    /// range's <c>From.Row1</c> and <c>To.Row1 + 1</c> taken over <b>both</b> sides and
    /// <c>L_col</c> the same for columns; each range covers a set of tiles of the grid those lines
    /// cut, and the two sides are equal exactly when their tile sets are." So
    /// <c>A1:A2 A3:A4</c> equals <c>A1:A4</c>, the order the ranges are written in never matters,
    /// and overlap inside one side is absorbed.</para>
    /// <para><b>No cell is materialised.</b> That is the whole reason §1 states the tiles: the
    /// lines come from the corners, so at most <c>(2n)²</c> tiles exist for <c>n</c> ranges across
    /// the two sides and a whole-column <c>xm:sqref</c> costs no more than a single-cell one. A
    /// comparison over cell addresses would cost a million entries for one such range.</para>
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

        Box[] leftBoxes = Boxes(left);
        Box[] rightBoxes = Boxes(right);

        long[] rowLines = Lines(leftBoxes, rightBoxes, rows: true);
        long[] colLines = Lines(leftBoxes, rightBoxes, rows: false);

        bool[,] leftTiles = Tiles(leftBoxes, rowLines, colLines);
        bool[,] rightTiles = Tiles(rightBoxes, rowLines, colLines);

        for (int row = 0; row < rowLines.Length - 1; row++)
        {
            for (int column = 0; column < colLines.Length - 1; column++)
            {
                if (leftTiles[row, column] != rightTiles[row, column])
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>One range with its corners ordered, and its two exclusive far edges.</summary>
    private readonly record struct Box(long RowLo, long RowEnd, long ColLo, long ColEnd);

    /// <summary>
    /// ASCII case folding: the twenty-six uppercase letters and nothing else. <c>char</c>
    /// arithmetic rather than <see cref="char.ToLowerInvariant(char)"/>, which folds the whole
    /// Unicode range.
    /// </summary>
    private static char Fold(char character) =>
        character is >= 'A' and <= 'Z' ? (char)(character + ('a' - 'A')) : character;

    private static Box[] Boxes(IReadOnlyList<CellRange> ranges)
    {
        var boxes = new Box[ranges.Count];
        for (int at = 0; at < ranges.Count; at++)
        {
            CellRange range = ranges[at];

            // long, so the exclusive far edge of a range ending at int.MaxValue is representable.
            // FS-01 §4.2 refuses a token outside the sheet bounds, but CellRange is public.
            long rowLo = Math.Min(range.From.Row1, range.To.Row1);
            long rowHi = Math.Max(range.From.Row1, range.To.Row1);
            long colLo = Math.Min(range.From.Col1, range.To.Col1);
            long colHi = Math.Max(range.From.Col1, range.To.Col1);
            boxes[at] = new Box(rowLo, rowHi + 1, colLo, colHi + 1);
        }

        return boxes;
    }

    /// <summary>§1's <c>L_row</c> or <c>L_col</c>: sorted distinct cut lines over both sides.</summary>
    private static long[] Lines(Box[] left, Box[] right, bool rows)
    {
        var lines = new SortedSet<long>();
        foreach (Box box in left)
        {
            lines.Add(rows ? box.RowLo : box.ColLo);
            lines.Add(rows ? box.RowEnd : box.ColEnd);
        }

        foreach (Box box in right)
        {
            lines.Add(rows ? box.RowLo : box.ColLo);
            lines.Add(rows ? box.RowEnd : box.ColEnd);
        }

        return [.. lines];
    }

    /// <summary>Which tiles of the shared grid one side covers.</summary>
    private static bool[,] Tiles(Box[] boxes, long[] rowLines, long[] colLines)
    {
        bool[,] tiles = new bool[rowLines.Length - 1, colLines.Length - 1];
        foreach (Box box in boxes)
        {
            // Every corner contributed a line, so each search finds one; the tiles between the two
            // indices are the ones this range covers.
            int rowFrom = Array.BinarySearch(rowLines, box.RowLo);
            int rowTo = Array.BinarySearch(rowLines, box.RowEnd);
            int colFrom = Array.BinarySearch(colLines, box.ColLo);
            int colTo = Array.BinarySearch(colLines, box.ColEnd);

            for (int row = rowFrom; row < rowTo; row++)
            {
                for (int column = colFrom; column < colTo; column++)
                {
                    tiles[row, column] = true;
                }
            }
        }

        return tiles;
    }
}
