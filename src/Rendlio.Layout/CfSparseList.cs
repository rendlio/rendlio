namespace Rendlio.Layout;

/// <summary>
/// A lookup into one of FS-01 §4.1's sparse ascending lists — a sheet's rows, or a row's cells.
/// </summary>
/// <remarks>
/// The module's whole indexing strategy, which is to build none: FS-12 §5 caps a used range at four
/// million cells, and a per-sheet address map of that size would be paid for by every sheet whether
/// or not it carries a single CF rule. This is the search behind §4's statistics walk — the row and
/// column bounds it starts each range at, in <see cref="CfRangeStatistics"/>.
/// <para>It is not the module's only search, and nothing here is shared with the other one. §3's
/// per-cell value lookup reads the same FS-01 §4.1 structure through <see cref="CfSheetValues"/>,
/// which carries its own and answers a different question — an exact address rather than a bound,
/// because §5.1's operand references must be able to tell a cell the sheet does not hold from one
/// it does. So a change to this type moves the statistics walk and nothing else.</para>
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
    /// A lower bound rather than an exact match, because that is what the walk needs: somewhere to
    /// start whether or not the sheet holds that exact row or column. An absent key answers with the
    /// next entry rather than the previous one, and a key past the end answers with
    /// <paramref name="count"/> — the two answers that keep the walk from starting a row early, or
    /// from starting at all.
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
