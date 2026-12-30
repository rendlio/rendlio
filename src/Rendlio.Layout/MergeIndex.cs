using System.Numerics;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Which merged range, if any, a cell belongs to — the membership question every FS-03 §8 rule that
/// reads <c>mergeCells</c> asks: whether a cell is a non-anchor member whose stored value is ignored
/// (§8.9), whether a <c>centerContinuous</c> run has reached a merge and must stop (§8.2), whether a
/// neighbour admits spill (§8.8 step 2), and whether an edge is interior to a range and draws no
/// gridline (§8.9, through <see cref="GridlinePage"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>A lookup, not the merge layout.</b> §8.9's union rect, the anchor's content over it, the
/// per-page slice clip and W3013 are <see cref="MergeLayout"/>'s, and the perimeter borders are
/// <see cref="BorderLayer"/>'s; this type answers membership and nothing else, and one instance per
/// sheet (<see cref="MergeLayout.Index"/>) serves all of them so that no two rules can disagree
/// about which cells are in a range.
/// </para>
/// <para>
/// <b>Cost, and its bound.</b> The columns are halved until one is left, and a range stands in each part
/// that lies wholly inside its columns and not already in a larger one: 26 parts at most. Two ranges in
/// one part share its columns, so they share no row (FS-01 §4.7 drops a merge that overlaps another), and
/// one search finds the only one that can hold a row. A cell therefore costs at most fifteen short searches,
/// and the whole index grows with the number of ranges alone, never with the rows they span or the rows that
/// are asked about: sixteen thousand ranges, each as tall as the sheet, over a sheet of a million rows are a
/// file of half a megabyte.
/// </para>
/// <para>Pure over its input list; no clock, no culture, no randomness.</para>
/// </remarks>
internal sealed class MergeIndex
{
    /// <summary>
    /// The parts of the columns, the whole of them at 1 and the halves of part <c>n</c> at <c>2n</c> and
    /// <c>2n + 1</c>; the single columns are the last <see cref="_columns"/>. Each holds its ranges from the
    /// top down.
    /// </summary>
    private readonly List<CellRange>?[] _parts;

    /// <summary>How many columns the index divides: a power of two that reaches the last merged one.</summary>
    private readonly int _columns;

    /// <summary>Builds the index over a sheet's <c>mergeCells</c>.</summary>
    /// <param name="merges">The merged ranges, as <see cref="Sheet.Merges"/> carries them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="merges"/> is <see langword="null"/>.</exception>
    internal MergeIndex(IReadOnlyList<CellRange> merges)
    {
        ArgumentNullException.ThrowIfNull(merges);
        if (merges.Count == 0)
        {
            _parts = [];
            return;
        }

        _columns = (int)BitOperations.RoundUpToPowerOf2((uint)merges.Max(static merge => merge.To.Col1));
        _parts = new List<CellRange>?[2 * _columns];

        foreach (CellRange merge in merges)
        {
            int first = _columns + merge.From.Col1 - 1;
            int last = _columns + merge.To.Col1 - 1;
            while (first <= last)
            {
                if ((first & 1) == 1)
                {
                    (_parts[first++] ??= []).Add(merge);
                }

                if ((last & 1) == 0)
                {
                    (_parts[last--] ??= []).Add(merge);
                }

                first >>= 1;
                last >>= 1;
            }
        }

        foreach (List<CellRange>? part in _parts)
        {
            part?.Sort(static (left, right) => left.From.Row1.CompareTo(right.From.Row1));
        }
    }

    /// <summary>The index of a sheet with no merged ranges.</summary>
    internal static MergeIndex Empty { get; } = new([]);

    /// <summary>The merged range covering a cell, or <see langword="null"/> when none does.</summary>
    /// <param name="row1">The cell's 1-based row.</param>
    /// <param name="col1">The cell's 1-based column.</param>
    /// <returns>The range, or <see langword="null"/>.</returns>
    internal CellRange? Covering(int row1, int col1)
    {
        if (col1 > _columns)
        {
            return null;
        }

        for (int at = _columns + col1 - 1; at > 0; at >>= 1)
        {
            if (_parts[at] is List<CellRange> part && LastFrom(part, row1) is CellRange merge && row1 <= merge.To.Row1)
            {
                return merge;
            }
        }

        return null;
    }

    /// <summary>The last of a part's ranges that begins at a row or above it.</summary>
    private static CellRange? LastFrom(List<CellRange> part, int row1)
    {
        int low = 0;
        int high = part.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (part[middle].From.Row1 <= row1)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low == 0 ? null : part[low - 1];
    }

    /// <summary>Whether a cell is a merged range's top-left anchor — the one member §8.9 draws (FS-01 §4.7).</summary>
    /// <param name="merge">The range.</param>
    /// <param name="row1">The cell's 1-based row.</param>
    /// <param name="col1">The cell's 1-based column.</param>
    /// <returns>Whether the cell is the anchor.</returns>
    internal static bool IsAnchor(CellRange merge, int row1, int col1) =>
        merge.From.Row1 == row1 && merge.From.Col1 == col1;
}
