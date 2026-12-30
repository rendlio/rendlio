using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.4's question for one range union: whether another cell of it holds the same value.
/// </summary>
/// <remarks>
/// <para><b>A cell is a duplicate when a <c>COUNTIF</c> over the range with its value counts more than
/// one</b>, measured on twenty-six pairs (build 16.0.20625,
/// <c>tools/oracle-probe/fs04-cf-paint-author.py</c>): a text that writes a number is that number, a text
/// with <c>*</c> or <c>?</c> is a pattern, an empty text finds a blank cell, an error finds the same error,
/// and a boolean nothing but its like. So the relation is not the same both ways round: beside <c>ab</c>
/// the cell <c>a*</c> is a duplicate and <c>ab</c> is not. And a cell counts itself only when it finds
/// itself: <c>a~*</c> looks for <c>a*</c>, so beside one of those it has counted one.</para>
/// <para><b>What is kept is small</b>: the keys that more than one cell has, four bytes each. The texts are
/// the sheet's (<see cref="CfValueKeys"/>), and are looked at again only when a cell holds a pattern.</para>
/// <para><b>Built on first use</b>, like the statistics of FS-04 §7: a rule whose range covers no rendered
/// cell never pays for the walk.</para>
/// <para><b>Determinism.</b> A pure function of the sheet's cached values and the ranges; nothing here reads
/// a clock, the network or the ambient culture (FS-00 §3 R4).</para>
/// </remarks>
internal sealed class CfDuplicateKeys
{
    /// <summary>What one pattern costs beside one text before the first character, in steps of a comparison.</summary>
    private const int StepsPerText = 4;

    private readonly Sheet _sheet;
    private readonly IReadOnlyList<CellRange> _ranges;
    private readonly CfValueKeys _keys;
    private readonly CfCaps? _caps;
    private readonly Dictionary<int, bool> _patterns = [];

    private int[]? _repeated;
    private bool _hasBlank;
    private (string Text, int Count)[]? _texts;

    /// <summary>Creates the index of one union. Nothing is read until something asks.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="ranges">The union, in document order.</param>
    /// <param name="keys">The sheet's keys, or <see langword="null"/> for keys of its own.</param>
    /// <param name="caps">FS-04 §8's caps of the sheet, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> or <paramref name="ranges"/> is null.</exception>
    internal CfDuplicateKeys(
        Sheet sheet,
        IReadOnlyList<CellRange> ranges,
        CfValueKeys? keys = null,
        CfCaps? caps = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(ranges);
        _sheet = sheet;
        _ranges = ranges;
        _keys = keys ?? new CfValueKeys(CfReading.Unmetered);
        _caps = caps;
    }

    /// <summary>Whether another cell of the union holds the value of this one (§5.4).</summary>
    /// <param name="value">The cell's cached value — the anchor cell's, for a merged region (§3).</param>
    /// <returns>
    /// Whether one does, or <see langword="null"/> for a blank cell: it is neither a duplicate nor unique.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    internal bool? HasAnother(CellValue value)
    {
        // The sheet's keys grow with every union that is read, so all of them take turns.
        lock (_keys)
        {
            int key = _keys.Of(value);
            if (key == CfValueKeys.None)
            {
                return null;
            }

            bool another = Array.BinarySearch(_repeated ??= Repeated(), key) >= 0;
            if (_keys.TextOf(key) is not string text)
            {
                return another;
            }

            if (text.Length == 0)
            {
                return another || _hasBlank;
            }

            if (!CfWildcard.IsPattern(text))
            {
                return another;
            }

            if (!_patterns.TryGetValue(key, out bool found))
            {
                _patterns[key] = found = FindsTwo(text);
            }

            return found;
        }
    }

    /// <summary>The keys more than one cell of the union has, ascending; and whether one of its cells is blank.</summary>
    /// <remarks>
    /// Walks the sheet's cells and not the union's addresses: a <c>@sqref</c> may name a whole column.
    /// Whether a cell of the union is blank follows from the two counts. Hidden rows and columns are here,
    /// which is what §3 asks for.
    /// </remarks>
    private int[] Repeated()
    {
        int[] keys = Walked();
        _hasBlank = CfRangeSweep.Cells(_ranges) > keys.Length;

        return [.. Runs(keys).Where(static run => run.Count > 1).Select(static run => run.Key)];
    }

    /// <summary>The keys of the union's cells that hold something, ascending.</summary>
    private int[] Walked()
    {
        var keys = new List<int>();
        foreach (Cell cell in CfRangeCells.In(_sheet, _ranges, _caps))
        {
            if (_keys.Of(cell.Value) is int key and not CfValueKeys.None)
            {
                keys.Add(key);
            }
        }

        keys.Sort();
        return [.. keys];
    }

    private static IEnumerable<(int Key, int Count)> Runs(int[] ascending)
    {
        for (int at = 0; at < ascending.Length;)
        {
            int from = at;
            while (at < ascending.Length && ascending[at] == ascending[from])
            {
                at++;
            }

            yield return (ascending[from], at - from);
        }
    }

    /// <summary>Whether a pattern describes two cells, its own counted like any other.</summary>
    /// <returns>Whether it does; not, when the sheet's budget ends before it is known.</returns>
    private bool FindsTwo(string pattern)
    {
        _texts ??= [.. Runs(Walked()).Select(run => (_keys.TextOf(run.Key), run.Count)).Where(static run => run.Item1 is not null)!];

        long left = _caps?.StepsLeft ?? long.MaxValue;
        long steps = 0;
        long found = 0;
        for (int at = 0; at < _texts.Length && found < 2 && steps <= left; at++)
        {
            (string text, int count) = _texts[at];
            steps += StepsPerText;
            if (CfWildcard.Matches(text, pattern, anywhere: false, ref steps, left))
            {
                found += count;
            }
        }

        return _caps?.MayStep(steps) != false && found >= 2;
    }
}
