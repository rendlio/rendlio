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
/// <b>Cost, and its bound.</b> The answer for a row is computed on first request and kept: one
/// pass over every merge per distinct row asked about, then constant per cell. The rows asked about
/// are the rows with cells on the pages walked, and the merges are capped by FS-12 §5's
/// <c>RENDLIO_MAX_MERGED_RANGES</c>, so the worst case is that product. A sheet that puts both near
/// their caps pays for it here, and the merge sibling — which has to visit every merge anyway to
/// paint it — is where a per-merge structure belongs. FS-01 §4.7 has already rejected overlapping
/// merges (W1008), so a cell is in at most one range and the first hit is the answer.
/// </para>
/// <para>Pure over its input list; no clock, no culture, no randomness.</para>
/// </remarks>
internal sealed class MergeIndex
{
    private readonly IReadOnlyList<CellRange> _merges;
    private readonly Dictionary<int, List<CellRange>> _byRow = [];

    /// <summary>Builds the index over a sheet's <c>mergeCells</c>.</summary>
    /// <param name="merges">The merged ranges, as <see cref="Sheet.Merges"/> carries them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="merges"/> is <see langword="null"/>.</exception>
    internal MergeIndex(IReadOnlyList<CellRange> merges)
    {
        ArgumentNullException.ThrowIfNull(merges);
        _merges = merges;
    }

    /// <summary>The index of a sheet with no merged ranges.</summary>
    internal static MergeIndex Empty { get; } = new([]);

    /// <summary>The merged range covering a cell, or <see langword="null"/> when none does.</summary>
    /// <param name="row1">The cell's 1-based row.</param>
    /// <param name="col1">The cell's 1-based column.</param>
    /// <returns>The range, or <see langword="null"/>.</returns>
    internal CellRange? Covering(int row1, int col1)
    {
        if (_merges.Count == 0)
        {
            return null;
        }

        if (!_byRow.TryGetValue(row1, out List<CellRange>? inRow))
        {
            inRow = [];
            foreach (CellRange merge in _merges)
            {
                if (merge.From.Row1 <= row1 && row1 <= merge.To.Row1)
                {
                    inRow.Add(merge);
                }
            }

            _byRow.Add(row1, inRow);
        }

        foreach (CellRange merge in inRow)
        {
            if (merge.From.Col1 <= col1 && col1 <= merge.To.Col1)
            {
                return merge;
            }
        }

        return null;
    }

    /// <summary>Whether a cell is a merged range's top-left anchor — the one member §8.9 draws (FS-01 §4.7).</summary>
    /// <param name="merge">The range.</param>
    /// <param name="row1">The cell's 1-based row.</param>
    /// <param name="col1">The cell's 1-based column.</param>
    /// <returns>Whether the cell is the anchor.</returns>
    internal static bool IsAnchor(CellRange merge, int row1, int col1) =>
        merge.From.Row1 == row1 && merge.From.Col1 == col1;
}
