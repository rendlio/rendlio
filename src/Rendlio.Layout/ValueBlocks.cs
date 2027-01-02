using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The blocks of values a sheet is made of: cells with a value that touch one another, at a corner too (§8.2).
/// </summary>
/// <remarks>
/// <para>
/// A block that stands in one of the rows of a page counts there from the page's first column on, or from its own first
/// column where that is further right, although the cell that reaches so far to the left stands on a page above. Into the
/// rows below the page a block goes on only to the left of the page and in its first column (measured: with values at random
/// and in order, 1,341 of 1,348 pages as Excel has them).
/// </para>
/// <para>
/// Read once for the sheet. Gone through once for a column that pages begin with, which answers for all rows, or once for the
/// rows of a page, which answers for all columns, whichever of the two is asked more often: thousands of pages stand one below
/// the other or beside each other, but not both.
/// </para>
/// </remarks>
internal sealed class ValueBlocks
{
    private const int None = CellRef.MaxColumn + 1;

    // A file can state thousands of merged ranges that are a million rows high, and sheets with as many pages beside each other.
    private const int MaxMergedRows = 4_000_000;
    private const int MaxKept = 16_000_000;

    private readonly int[] _rows;
    private readonly int[] _begins;
    private readonly (int First, int Last)[] _stretches;
    private readonly bool[] _holds = new bool[None + 1];
    private readonly Dictionary<int, int[]> _byColumn = [];
    private readonly Dictionary<(int Top, int Last), int[]> _byRows = [];
    private readonly Dictionary<int, int> _asksOfColumn = [];
    private readonly Dictionary<(int Top, int Last), int> _asksOfRows = [];
    private readonly int[] _parent;
    private readonly int[] _least;
    private long _kept;

    internal ValueBlocks(Sheet sheet, MergeIndex merges)
    {
        Dictionary<int, List<(int First, int Last)>> merged = Merged(sheet);
        var rows = new List<int>(sheet.Rows.Count);
        var begins = new List<int>(sheet.Rows.Count + 1);
        var stretches = new List<(int First, int Last)>();
        List<(int First, int Last)> own = [];
        foreach (Row row in sheet.Rows)
        {
            own.Clear();
            foreach (Cell cell in row.Cells)
            {
                if (PrintRegions.HasContent(cell.Value) && merges.Covering(row.Index1, cell.Ref.Col1) is null)
                {
                    own.Add((cell.Ref.Col1, cell.Ref.Col1));
                }
            }

            if (merged.TryGetValue(row.Index1, out List<(int First, int Last)>? ranges))
            {
                own.AddRange(ranges);
                own.Sort();
            }

            if (own.Count == 0)
            {
                continue;
            }

            rows.Add(row.Index1);
            begins.Add(stretches.Count);
            foreach ((int first, int last) in own)
            {
                if (stretches.Count > begins[^1] && first <= stretches[^1].Last + 1)
                {
                    stretches[^1] = (stretches[^1].First, Math.Max(stretches[^1].Last, last));
                }
                else
                {
                    stretches.Add((first, last));
                }

                _holds.AsSpan(first, last - first + 1).Fill(true);
            }
        }

        begins.Add(stretches.Count);
        _rows = [.. rows];
        _begins = [.. begins];
        _stretches = [.. stretches];
        _parent = new int[_stretches.Length];
        _least = new int[_stretches.Length];
    }

    /// <summary>The first column from <paramref name="column"/> on that a block in some row of the page counts in.</summary>
    /// <param name="column">The first column of the page.</param>
    /// <param name="top">The first row of the page.</param>
    /// <param name="last">Its last row.</param>
    /// <param name="before">The column that is known already: only one to the left of it is looked for.</param>
    /// <returns>The column, or <paramref name="before"/>.</returns>
    internal int From(int column, int top, int last, int before)
    {
        // A block counts in no column that no row of the sheet holds a value in.
        if (before <= column || Array.IndexOf(_holds, true, column, before - column) < 0)
        {
            return before;
        }

        int asksOfColumn = _asksOfColumn[column] = _asksOfColumn.GetValueOrDefault(column) + 1;
        int asksOfRows = _asksOfRows[(top, last)] = _asksOfRows.GetValueOrDefault((top, last)) + 1;
        if (_byColumn.TryGetValue(column, out int[]? firsts))
        {
            return Least(firsts);
        }

        if (!_byRows.TryGetValue((top, last), out int[]? columns))
        {
            if (asksOfRows <= asksOfColumn)
            {
                Keep(_rows.Length);
                firsts = FirstsOfRows(column);
                _byColumn.Add(column, firsts);
                return Least(firsts);
            }

            Keep(None + 1);
            columns = FirstsOfColumns(top, last);
            _byRows.Add((top, last), columns);
        }

        return Math.Min(before, columns[column]);

        int Least(int[] firsts)
        {
            int least = before;
            for (int at = At(top); at < _rows.Length && _rows[at] <= last; at++)
            {
                least = Math.Min(least, firsts[at]);
            }

            return least;
        }
    }

    private int At(int row)
    {
        int at = Array.BinarySearch(_rows, row);
        return at < 0 ? ~at : at;
    }

    private void Keep(int more)
    {
        if (_kept + more > MaxKept)
        {
            _byColumn.Clear();
            _byRows.Clear();
            _kept = 0;
        }

        _kept += more;
    }

    // For each row, the first column from this one on that one of its blocks counts in, by the rows down to it.
    private int[] FirstsOfRows(int column)
    {
        for (int at = 0; at < _parent.Length; at++)
        {
            _parent[at] = at;
            _least[at] = _stretches[at].Last < column ? None : Math.Max(_stretches[at].First, column);
        }

        for (int row = 1; row < _rows.Length; row++)
        {
            Join(row, column);
        }

        int[] firsts = new int[_rows.Length];
        for (int row = 0; row < _rows.Length; row++)
        {
            Join(row, None);
            int first = None;
            for (int at = _begins[row]; at < _begins[row + 1]; at++)
            {
                first = Math.Min(first, _least[Root(at)]);
            }

            firsts[row] = first;
        }

        return firsts;
    }

    // The same for one page and each column it could begin with.
    private int[] FirstsOfColumns(int top, int last)
    {
        int[] firsts = new int[None + 1];
        Array.Fill(firsts, None);
        int from = At(top);
        int to = At(last + 1) - 1;
        if (to < from)
        {
            return firsts;
        }

        // The blocks of its rows, by the rows down to the last of them, and the columns these hold.
        int below = _begins[to + 1];
        for (int at = 0; at < below; at++)
        {
            _parent[at] = at;
            _least[at] = at < _begins[from] ? None : 0;
        }

        for (int row = 1; row <= to; row++)
        {
            Join(row, None);
        }

        int[] changes = new int[None + 1];
        for (int at = 0; at < below; at++)
        {
            if (_least[Root(at)] == 0)
            {
                changes[_stretches[at].First]++;
                changes[_stretches[at].Last + 1]--;
            }
        }

        // What hangs on them below the page adds the column itself, where the way to it leads through no column behind it.
        bool[] reached = Below(to);
        for (int column = 1, open = 0; column < None; column++)
        {
            open += changes[column];
            firsts[column] = open > 0 || reached[column] ? column : None;
        }

        for (int column = None - 1; column > 0; column--)
        {
            firsts[column] = Math.Min(firsts[column], firsts[column + 1]);
        }

        return firsts;
    }

    // From the last row of a page down: the stretches one after the other, by the column they begin in. Each then touches those
    // that began before it in the row above and in the one below, and of each row only the last of these.
    private bool[] Below(int last)
    {
        bool[] reached = new bool[None + 1];
        int begin = _begins[last];
        int[] next = new int[None + 1];
        foreach ((int first, _) in _stretches.AsSpan(begin))
        {
            next[first + 1]++;
        }

        for (int column = 1; column <= None; column++)
        {
            next[column] += next[column - 1];
        }

        var order = new (int At, int Row)[_stretches.Length - begin];
        for (int row = last; row < _rows.Length; row++)
        {
            for (int at = _begins[row]; at < _begins[row + 1]; at++)
            {
                order[next[_stretches[at].First]++] = (at, row);

                // How far to the right its block goes, and below zero as long as it does not hang on the page.
                _parent[at] = at;
                _least[at] = row == last ? _stretches[at].Last : -_stretches[at].Last;
            }
        }

        int[] begun = new int[_rows.Length + 1];
        Array.Fill(begun, -1);
        int far = 0;
        int one = 0;
        for (int column = 1; column < None; column++)
        {
            for (; one < order.Length && _stretches[order[one].At].First == column; one++)
            {
                (int at, int row) = order[one];
                begun[row] = at;
                if (row > last && _rows[row - 1] == _rows[row] - 1)
                {
                    Hang(at, begun[row - 1]);
                }

                if (row + 1 < _rows.Length && _rows[row + 1] == _rows[row] + 1)
                {
                    Hang(at, begun[row + 1]);
                }

                far = Math.Max(far, _least[Root(at)]);
            }

            reached[column] = far >= column;
        }

        return reached;

        void Hang(int at, int other)
        {
            if (other >= 0 && _stretches[other].Last + 1 >= _stretches[at].First)
            {
                int root = Root(at);
                int joined = Root(other);
                int reach = Math.Max(Math.Abs(_least[root]), Math.Abs(_least[joined]));
                _least[root] = _least[root] > 0 || _least[joined] > 0 ? reach : -reach;
                _parent[joined] = root;
            }
        }
    }

    // The stretches of a row with those they touch in the row above, as far as they stand in the columns up to this one.
    private void Join(int row, int end)
    {
        if (row == 0 || _rows[row] != _rows[row - 1] + 1)
        {
            return;
        }

        int above = _begins[row - 1];
        int here = _begins[row];
        while (above < _begins[row]
            && here < _begins[row + 1]
            && _stretches[above].First <= end
            && _stretches[here].First <= end)
        {
            int aboveLast = Math.Min(_stretches[above].Last, end);
            int hereLast = Math.Min(_stretches[here].Last, end);
            if (_stretches[above].First <= hereLast + 1 && _stretches[here].First <= aboveLast + 1)
            {
                int one = Root(above);
                int other = Root(here);
                int root = Math.Min(one, other);
                _least[root] = Math.Min(_least[one], _least[other]);
                _parent[Math.Max(one, other)] = root;
            }

            if (aboveLast < hereLast)
            {
                above++;
            }
            else
            {
                here++;
            }
        }
    }

    private int Root(int at)
    {
        while (_parent[at] != at)
        {
            _parent[at] = _parent[_parent[at]];
            at = _parent[at];
        }

        return at;
    }

    // The columns of the merged ranges that hold a value, for each row of them that the sheet states.
    private static Dictionary<int, List<(int First, int Last)>> Merged(Sheet sheet)
    {
        Dictionary<int, List<(int First, int Last)>> merged = [];
        int read = 0;
        foreach (CellRange merge in sheet.Merges)
        {
            int at = FirstRowFrom(sheet.Rows, merge.From.Row1);
            if (at == sheet.Rows.Count
                || sheet.Rows[at].Index1 != merge.From.Row1
                || CenterContinuousRuns.CellAt(sheet.Rows[at], merge.From.Col1) is not { } anchor
                || !PrintRegions.HasContent(anchor.Value))
            {
                continue;
            }

            for (; at < sheet.Rows.Count && sheet.Rows[at].Index1 <= merge.To.Row1 && read < MaxMergedRows; at++, read++)
            {
                if (!merged.TryGetValue(sheet.Rows[at].Index1, out List<(int First, int Last)>? ranges))
                {
                    ranges = [];
                    merged.Add(sheet.Rows[at].Index1, ranges);
                }

                ranges.Add((merge.From.Col1, merge.To.Col1));
            }
        }

        return merged;
    }

    /// <summary>The place of the first row from <paramref name="index"/> on.</summary>
    /// <param name="rows">The rows of a sheet, from the top.</param>
    /// <param name="index">The number of a row.</param>
    internal static int FirstRowFrom(IReadOnlyList<Row> rows, int index)
    {
        int low = 0;
        int high = rows.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (rows[middle].Index1 < index)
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
