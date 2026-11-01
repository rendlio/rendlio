namespace Rendlio.Layout;

/// <summary>
/// A lookup into one of FS-01 §4.1's sparse ascending lists — a sheet's rows, or a row's cells.
/// </summary>
/// <remarks>
/// The module's whole indexing strategy, which is to build none: FS-12 §5 caps a used range at four
/// million cells, and a per-sheet address map of that size would be paid for by every sheet whether
/// or not it carries a single CF rule. Both of the module's cell-reading paths ask this the same
/// question — §3's per-cell value lookup in <see cref="CfEvaluator"/>, and the row and column bounds
/// of §4's statistics walk in <see cref="CfRangeStatistics"/>.
/// </remarks>
internal static class CfSparseList
{
    /// <summary>
    /// The first position <paramref name="compare"/> does not report as sorting before the key.
    /// </summary>
    /// <param name="count">How many entries the list holds.</param>
    /// <param name="compare">
    /// Compares the entry at a position against the sought key the way
    /// <see cref="IComparable{T}.CompareTo"/> does — negative when the entry sorts first.
    /// </param>
    /// <returns>
    /// The position, which is <paramref name="count"/> when every entry sorts before the key.
    /// </returns>
    /// <remarks>
    /// A lower bound rather than an exact match, because the two callers want different things from
    /// the same search: the walk wants somewhere to start whether or not the sheet holds that exact
    /// row, and the value lookup wants an exact hit — which it gets by testing the entry this lands
    /// on. One search, so a change to it cannot move one path and leave the other behind.
    /// </remarks>
    internal static int LowerBound(int count, Func<int, int> compare)
    {
        int low = 0;
        int high = count;

        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (compare(middle) < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
