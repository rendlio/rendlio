using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The union of one rule's ranges, swept from its first row to its last: which columns of the row the
/// sweep stands on the union covers, and how many.
/// </summary>
/// <remarks>
/// <para><b>Why a sweep.</b> A <c>@sqref</c> is a list no part of FS-04 §8 caps the length of, so
/// anything that asks "is this cell in the union" by reading the list is the length of that list per
/// cell, and anything that measures the union band by band is its square. Both are reachable from a
/// file. Here a range costs two updates of a tree over the distinct columns the list names, whatever
/// it covers and however many others it overlaps, so a union of <c>n</c> ranges costs
/// <c>n log n</c> to sweep and one cell costs <c>log n</c>.</para>
/// <para><b>Rows only ascend.</b> FS-01 §4.1 makes a sheet's rows ascending, which is the order every
/// caller walks in.</para>
/// <para>Corners are read either way round, for the reason
/// <see cref="CfRanges.Contains(CellRange, CellRef)"/> gives.</para>
/// </remarks>
internal sealed class CfRangeSweep
{
    // The distinct column boundaries — each range's first column, and the column after its last — so
    // slot i of the tree is the run of columns [_edges[i], _edges[i + 1]).
    private readonly long[] _edges;
    private readonly Span[] _byFirstRow;
    private readonly Span[] _byLastRow;
    private readonly int[] _count;
    private readonly long[] _covered;
    private int _opened;
    private int _closed;

    /// <summary>Builds the sweep over a union, standing before its first row.</summary>
    /// <param name="ranges">The ranges, in any order.</param>
    /// <param name="clip">The rectangle the union is cut to, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is <see langword="null"/>.</exception>
    internal CfRangeSweep(IReadOnlyList<CellRange> ranges, CellRange? clip = null)
    {
        ArgumentNullException.ThrowIfNull(ranges);

        var spans = new List<Span>(ranges.Count);
        for (int at = 0; at < ranges.Count; at++)
        {
            if (Span.Of(ranges[at], clip) is Span span)
            {
                spans.Add(span);
            }
        }

        long[] edges = new long[spans.Count * 2];
        for (int at = 0; at < spans.Count; at++)
        {
            edges[at * 2] = spans[at].Left;
            edges[(at * 2) + 1] = spans[at].Right;
        }

        Array.Sort(edges);
        int distinct = 0;
        for (int at = 0; at < edges.Length; at++)
        {
            if (distinct == 0 || edges[at] != edges[distinct - 1])
            {
                edges[distinct++] = edges[at];
            }
        }

        _edges = edges[..distinct];
        _byFirstRow = [.. spans];
        _byLastRow = [.. spans];
        Array.Sort(_byFirstRow, static (one, other) => one.Top.CompareTo(other.Top));
        Array.Sort(_byLastRow, static (one, other) => one.Bottom.CompareTo(other.Bottom));

        int slots = Math.Max(1, distinct - 1);
        _count = new int[slots * 4];
        _covered = new long[slots * 4];
    }

    /// <summary>How many cells a union covers.</summary>
    /// <param name="ranges">The ranges, in any order.</param>
    /// <param name="clip">The rectangle the union is cut to, or <see langword="null"/> for none.</param>
    /// <returns>The count.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The rows between two changes of the sweep all hold the same number of cells, so a cell two
    /// ranges both name is counted once and the cost is the ranges' and not the cells'. A
    /// <see cref="long"/>: a whole sheet is 17 179 869 184 cells.
    /// </remarks>
    internal static long Cells(IReadOnlyList<CellRange> ranges, CellRange? clip = null)
    {
        var sweep = new CfRangeSweep(ranges, clip);
        long total = 0;
        while (sweep.NextChange is long row)
        {
            sweep.MoveTo(row);
            if (sweep.NextChange is long next)
            {
                total += (next - row) * sweep.CoveredColumns;
            }
        }

        return total;
    }

    /// <summary>How many columns of the row the sweep stands on the union covers.</summary>
    internal long CoveredColumns => _covered[1];

    /// <summary>
    /// The next row whose coverage may differ from the row the sweep stands on, or
    /// <see langword="null"/> once every range has ended.
    /// </summary>
    internal long? NextChange
    {
        get
        {
            long? first = _opened < _byFirstRow.Length ? _byFirstRow[_opened].Top : null;
            long? last = _closed < _byLastRow.Length ? _byLastRow[_closed].Bottom : null;
            return first is long opens && last is long closes ? Math.Min(opens, closes) : first ?? last;
        }
    }

    /// <summary>Moves the sweep down to a row.</summary>
    /// <param name="row">The 1-based row; never above the row the sweep stands on.</param>
    internal void MoveTo(long row)
    {
        for (; _opened < _byFirstRow.Length && _byFirstRow[_opened].Top <= row; _opened++)
        {
            Update(_byFirstRow[_opened], 1);
        }

        // A range has always opened before it closes: its first row is above the row after its last,
        // so both loops have reached it by the row that closes it.
        for (; _closed < _byLastRow.Length && _byLastRow[_closed].Bottom <= row; _closed++)
        {
            Update(_byLastRow[_closed], -1);
        }
    }

    /// <summary>Whether the union covers a column of the row the sweep stands on.</summary>
    /// <param name="column">The 1-based column.</param>
    /// <returns>Whether some range holds the cell.</returns>
    internal bool Covers(long column)
    {
        if (_edges.Length < 2 || column < _edges[0] || column >= _edges[^1])
        {
            return false;
        }

        int found = Array.BinarySearch(_edges, column);
        int slot = found >= 0 ? found : ~found - 1;

        int node = 1;
        int low = 0;
        int high = _edges.Length - 2;
        while (true)
        {
            if (_count[node] > 0)
            {
                return true;
            }

            if (low == high)
            {
                return false;
            }

            int middle = low + ((high - low) / 2);
            node *= 2;
            if (slot <= middle)
            {
                high = middle;
            }
            else
            {
                node++;
                low = middle + 1;
            }
        }
    }

    private void Update(Span span, int by) => Update(
        1,
        0,
        _edges.Length - 2,
        Array.BinarySearch(_edges, span.Left),
        Array.BinarySearch(_edges, span.Right) - 1,
        by);

    /// <summary>Adds to the count of the slots <paramref name="from"/> to <paramref name="to"/>.</summary>
    /// <remarks>The depth is the logarithm of the slot count, so the recursion is bounded by it.</remarks>
    private void Update(int node, int low, int high, int from, int to, int by)
    {
        if (from > high || to < low)
        {
            return;
        }

        if (from <= low && high <= to)
        {
            _count[node] += by;
        }
        else
        {
            int middle = low + ((high - low) / 2);
            Update(node * 2, low, middle, from, to, by);
            Update((node * 2) + 1, middle + 1, high, from, to, by);
        }

        _covered[node] = _count[node] > 0 ? _edges[high + 1] - _edges[low]
            : low == high ? 0
            : _covered[node * 2] + _covered[(node * 2) + 1];
    }

    /// <summary>One range, half open on both axes: <c>[Top, Bottom) × [Left, Right)</c>.</summary>
    /// <remarks>
    /// <see cref="long"/>, so that the edge after a range ending at <see cref="int.MaxValue"/> can be
    /// written: FS-01 §4.2 refuses such an address and <see cref="CellRange"/> is public.
    /// </remarks>
    private readonly record struct Span(long Top, long Bottom, long Left, long Right)
    {
        internal static Span? Of(CellRange range, CellRange? clip)
        {
            long top = Math.Min(range.From.Row1, range.To.Row1);
            long bottom = Math.Max(range.From.Row1, range.To.Row1);
            long left = Math.Min(range.From.Col1, range.To.Col1);
            long right = Math.Max(range.From.Col1, range.To.Col1);
            if (clip is CellRange inside)
            {
                top = Math.Max(top, inside.From.Row1);
                bottom = Math.Min(bottom, inside.To.Row1);
                left = Math.Max(left, inside.From.Col1);
                right = Math.Min(right, inside.To.Col1);
            }

            return top <= bottom && left <= right ? new Span(top, bottom + 1, left, right + 1) : null;
        }
    }
}
