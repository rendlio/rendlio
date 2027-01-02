using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §7's <c>index = IntervalIndex(rules)</c>: which of a sheet's rules contain a cell, in
/// priority order, without a scan of the sheet's rules per cell.
/// </summary>
/// <remarks>
/// <para><b>What it replaces.</b> §3 step 3's candidate list is a containment test, and the obvious
/// spelling of it walks every rule of the sheet at every cell. §8 admits 65 536 rules per sheet and
/// meters the (rule × cell) pairs a sheet <em>evaluates</em> — a pair is metered only once its rule's
/// ranges already contain the cell — so the containment scan itself is outside every cap: a sheet at
/// the rule cap over twenty thousand cells costs 1.3 × 10⁹ containment tests that no cap can refuse.
/// This is what §7 names an index for.</para>
/// <para><b>Rows only, columns per candidate.</b> The tree below is over the ranges' <em>row</em>
/// spans, and the column test stays a comparison on each span the row walk reaches. Two dimensions
/// would halve a scan this already reduces to its answer's own size, and a sqref's two axes are not
/// symmetric in practice: a whole-column rule is the shape FS-04 raises W2509 for, and it is
/// precisely the shape whose row span is the whole sheet — so a row index keeps its cells out of the
/// structure while an index keyed the other way round would put every one of them in a single
/// bucket.</para>
/// <para><b>No cell is materialised, at any range size.</b> A span is four <see cref="int"/>s and a
/// rule index whatever the rectangle holds, so a whole column (<c>A1:A1048576</c>, which is how
/// Excel's own writer spells one) and a single cell cost the same. That is the requirement §7 states
/// for the index — "whole-column/whole-row sqrefs must stay cheap" — and it is a property of the
/// representation rather than of a special case in it.</para>
/// <para><b>A centred interval tree, because the depth is bounded.</b> Each node's centre is the
/// median of the endpoints its spans state, so a span descends into a child only when
/// <em>both</em> its endpoints are on one side of that median — at most half the spans can, in either
/// direction, and the depth is therefore <c>log₂</c> of the span count (17 at §8's cap) for every
/// input rather than for a well-behaved one. The alternative shape — a band table over the distinct
/// row boundaries — is simpler and unbounded: <c>n</c> nested whole-column ranges give <c>n</c> bands
/// each listing <c>n</c> rules, which is a hostile file's own quadratic.</para>
/// <para><b>Over the lists of ranges and not over the rules.</b> The rules of a block share one list, so a
/// file states ten thousand ranges once and 65 536 rules over them; a span for each range of each rule
/// would be their product, outside every cap and before a cell is asked about.</para>
/// <para><b>Determinism.</b> Two spans that share a row key may land either way round in a node's
/// arrays. The answer is sorted and lists each rule once, so nothing of that reaches a caller
/// (FS-00 §3 R4).</para>
/// </remarks>
internal sealed class CfIntervalIndex
{
    /// <summary>The empty index — the answer for a sheet stating no rule, and for one whose rules state no range.</summary>
    internal static CfIntervalIndex Empty { get; } = new(null, [], null);

    private readonly Node? _root;
    private readonly int[] _boundaries;

    // The rules that state each list of ranges, ascending; none where a list is its own answer.
    private readonly int[][]? _rules;

    // The bands of the last cells. They are asked about in row order, and a border asks about the rows
    // above and below its own, so the next cell is nearly always in one of these. Each is replaced whole,
    // so a caller asking from several threads (CfCaps' remarks) reads one band or the other and never
    // half of one.
    private readonly Band?[] _bands = new Band?[4];
    private int _oldest;

    private CfIntervalIndex(Node? root, int[] boundaries, int[][]? rules)
    {
        _root = root;
        _boundaries = boundaries;
        _rules = rules;
    }

    /// <summary>Builds the index over one sheet's rules, as §3 step 2 sorted them.</summary>
    /// <param name="rules">
    /// The sheet's rules, ascending by priority — the list <see cref="CfEvaluator.Compiled"/> holds.
    /// A rule's position in it <em>is</em> its priority order, which is why the index carries indices
    /// and not rules: sorting the answer is then sorting integers.
    /// </param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
    /// <remarks>
    /// A list contributes one span per range of its union (FS-04 §2), so the union is answered by the
    /// disjunction the query's deduplication performs and never by materialising it. A rule whose
    /// <c>@sqref</c> was refused token by token (FS-01 §4.2) states no range and contributes nothing
    /// — it also contains no cell, which is the same answer the scan gave.
    /// </remarks>
    internal static CfIntervalIndex Build(IReadOnlyList<CfCompiledRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var lists = new Dictionary<IReadOnlyList<CellRange>, List<int>>(ReferenceEqualityComparer.Instance);
        for (int at = 0; at < rules.Count; at++)
        {
            if (!lists.TryGetValue(rules[at].Rule.Ranges, out List<int>? stating))
            {
                lists[rules[at].Rule.Ranges] = stating = [];
            }

            stating.Add(at);
        }

        return Build(
            lists.Keys.SelectMany(static (ranges, at) => ranges.Select(range => Span.Of(range, at))),
            [.. lists.Values.Select(static stating => stating.ToArray())]);
    }

    /// <summary>The same index over plain ranges, each answering with its own position in the list.</summary>
    /// <param name="ranges">The ranges — a sheet's merged ranges, for §3's anchor lookup.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is null.</exception>
    internal static CfIntervalIndex Build(IReadOnlyList<CellRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        return Build(ranges.Select(static (range, at) => Span.Of(range, at)), rules: null);
    }

    /// <summary>The build both entry points share.</summary>
    /// <remarks>
    /// Distinct spans only: a list that restates one area a thousand times names one area, and the
    /// answer lists a rule once whichever way it is asked.
    /// </remarks>
    private static CfIntervalIndex Build(IEnumerable<Span> spans, int[][]? rules)
    {
        Span[] distinct = [.. spans.Distinct()];
        return distinct.Length == 0
            ? Empty
            : new CfIntervalIndex(
                Build(distinct),
                [.. distinct.SelectMany(static span => new[] { span.RowLo, span.RowHi + 1 }).Distinct().Order()],
                rules);
    }

    /// <summary>
    /// §3 step 3's candidates for one cell: the indices of the rules whose range union contains it,
    /// ascending — which is priority order — and each listed once.
    /// </summary>
    /// <param name="cell">The address.</param>
    /// <param name="read">
    /// What was read to answer: the spans that reach the row, one for every eight of them the cell's column
    /// was held against, and the rules that were put into one list out of several. Zero for a cell between
    /// the same boundaries as an earlier one. FS-04 §8 bounds the sum of these
    /// (<see cref="CfCaps.MayLookUp"/>).
    /// </param>
    /// <returns>
    /// The indices, empty when the cell is inside no rule's range. One list serves every cell of a
    /// tile, so a caller reads it and never writes to it.
    /// </returns>
    /// <remarks>
    /// The rules' boundaries cut the grid into tiles over which the answer cannot change. A tile's
    /// list is made at the first cell asked about in it and handed out again for the others, so a
    /// sheet pays per tile it visits and not per cell — which is what keeps a rule list with many
    /// overlapping ranges from costing its own length at every cell.
    /// </remarks>
    internal IReadOnlyList<int> Candidates(CellRef cell, out long read)
    {
        read = 0;
        if (_root is null)
        {
            return [];
        }

        for (int at = 0; at < _bands.Length; at++)
        {
            if (Volatile.Read(ref _bands[at]) is Band known && cell.Row1 >= known.First && cell.Row1 < known.End)
            {
                return known.At(cell.Col1, _rules, ref read);
            }
        }

        Band band = BandAt(cell.Row1);
        read = 1 + band.Spans.Length;
        Volatile.Write(ref _bands[(uint)Interlocked.Increment(ref _oldest) % _bands.Length], band);
        return band.At(cell.Col1, _rules, ref read);
    }

    /// <summary>The rows round <paramref name="row"/> that the same spans reach, and those spans.</summary>
    private Band BandAt(int row)
    {
        int found = Array.BinarySearch(_boundaries, row);
        int after = found >= 0 ? found + 1 : ~found;

        var spans = new List<Span>();

        // Iterative rather than recursive: the depth is bounded by the build.
        for (Node? node = _root; node is not null;)
        {
            if (row < node.Centre)
            {
                // Every span of this node contains Centre, so one that starts at or before `row`
                // spans it; the array is ascending by RowLo, so the first that does not ends the run.
                Span[] byLo = node.ByLo;
                for (int at = 0; at < byLo.Length && byLo[at].RowLo <= row; at++)
                {
                    spans.Add(byLo[at]);
                }

                node = node.Left;
            }
            else if (row > node.Centre)
            {
                Span[] byHi = node.ByHi;
                for (int at = 0; at < byHi.Length && byHi[at].RowHi >= row; at++)
                {
                    spans.Add(byHi[at]);
                }

                node = node.Right;
            }
            else
            {
                // The row IS this node's centre, and every span here contains it. Nothing below can:
                // the left child's spans end before the centre and the right child's begin after it.
                spans.AddRange(node.ByLo);
                break;
            }
        }

        return new Band(
            after == 0 ? int.MinValue : _boundaries[after - 1],
            after == _boundaries.Length ? int.MaxValue : _boundaries[after],
            [.. spans]);
    }

    /// <summary>
    /// One level of the tree: the spans containing the centre, and the two subsets entirely on either
    /// side of it.
    /// </summary>
    /// <remarks>
    /// The centre is an endpoint some span states, which is what makes the middle set non-empty and
    /// the recursion terminate; it is the <em>median</em> endpoint, which is what bounds the depth
    /// (see the remarks on <see cref="CfIntervalIndex"/>).
    /// </remarks>
    private static Node? Build(Span[] spans)
    {
        if (spans.Length == 0)
        {
            return null;
        }

        int centre = MedianEndpoint(spans);

        var middle = new List<Span>();
        var left = new List<Span>();
        var right = new List<Span>();

        for (int at = 0; at < spans.Length; at++)
        {
            Span span = spans[at];
            if (span.RowHi < centre)
            {
                left.Add(span);
            }
            else if (span.RowLo > centre)
            {
                right.Add(span);
            }
            else
            {
                middle.Add(span);
            }
        }

        Span[] byLo = [.. middle];
        Span[] byHi = [.. middle];
        Array.Sort(byLo, static (one, other) => one.RowLo.CompareTo(other.RowLo));
        Array.Sort(byHi, static (one, other) => other.RowHi.CompareTo(one.RowHi));

        return new Node(centre, byLo, byHi, Build([.. left]), Build([.. right]));
    }

    /// <summary>
    /// The median of the row endpoints the spans state — <c>2n</c> numbers, of which at most <c>n</c>
    /// are strictly below it and at most <c>n</c> strictly above.
    /// </summary>
    /// <remarks>
    /// A span descends into a child only when both its endpoints are strictly on one side, so each
    /// child takes at most <c>n/2</c> spans and the tree is <c>log₂ n</c> deep for every input. The
    /// value is also an endpoint of some span, so the middle set is never empty and the recursion
    /// always shrinks.
    /// </remarks>
    private static int MedianEndpoint(Span[] spans)
    {
        int[] endpoints = new int[spans.Length * 2];
        for (int at = 0; at < spans.Length; at++)
        {
            endpoints[at * 2] = spans[at].RowLo;
            endpoints[(at * 2) + 1] = spans[at].RowHi;
        }

        Array.Sort(endpoints);
        return endpoints[endpoints.Length / 2];
    }

    /// <summary>
    /// One range of one list, as the four bounds a containment test reads and the list's position.
    /// </summary>
    /// <param name="RowLo">The range's first row, and <paramref name="RowHi"/> its last.</param>
    /// <param name="RowHi">The range's last row.</param>
    /// <param name="ColLo">The range's first column, and <paramref name="ColHi"/> its last.</param>
    /// <param name="ColHi">The range's last column.</param>
    /// <param name="List">Which list of ranges it is from: a rule's block, or a merged range by itself.</param>
    internal readonly record struct Span(int RowLo, int RowHi, int ColLo, int ColHi, int List)
    {
        /// <inheritdoc/>
        public override int GetHashCode() => KeyHash.Of(RowLo, RowHi, ColLo, ColHi, List);

        /// <summary>
        /// A range as a span, corners ordered — the same either-way-round reading
        /// <see cref="CfRanges.Contains(CellRange, CellRef)"/> takes, and for its reason:
        /// <see cref="CellRange"/> is a public struct a consumer can construct inverted, and a span
        /// that trusted the order would silently answer "no" for every cell of an inverted range.
        /// </summary>
        internal static Span Of(CellRange range, int list) => new(
            Math.Min(range.From.Row1, range.To.Row1),
            Math.Max(range.From.Row1, range.To.Row1),
            Math.Min(range.From.Col1, range.To.Col1),
            Math.Max(range.From.Col1, range.To.Col1),
            list);
    }

    /// <summary>A run of rows every one of which the same spans reach, and the lists asked for in it.</summary>
    private sealed class Band
    {
        /// <summary>Holding a column against a span costs about an eighth of putting the span into a band.</summary>
        private const int SpansPerRead = 8;

        private readonly int[] _columns;
        private readonly int[]?[] _lists;

        internal Band(int first, int end, Span[] spans)
        {
            First = first;
            End = end;
            Spans = spans;
            _columns = Columns(spans);
            _lists = new int[]?[_columns.Length + 1];
        }

        /// <summary>The band's first row.</summary>
        internal int First { get; }

        /// <summary>The row after the band's last.</summary>
        internal int End { get; }

        /// <summary>The spans that reach these rows.</summary>
        internal Span[] Spans { get; }

        /// <summary>The rules covering one column of the band.</summary>
        /// <param name="column">The 1-based column.</param>
        /// <param name="rules">The rules that state each list, or <see langword="null"/> where a list is the answer.</param>
        /// <param name="read">Raised by what was read, when the tile's list was not there yet.</param>
        /// <returns>The indices, ascending, each once.</returns>
        internal int[] At(int column, int[][]? rules, ref long read)
        {
            int found = Array.BinarySearch(_columns, column);
            int tile = found >= 0 ? found + 1 : ~found;
            if (_lists[tile] is int[] made)
            {
                return made;
            }

            read += 1 + (Spans.Length / SpansPerRead);
            var lists = new List<int>();
            foreach (Span span in Spans)
            {
                if (span.ColLo <= column && column <= span.ColHi)
                {
                    lists.Add(span.List);
                }
            }

            int[] answer = Ascending([.. lists]);
            if (rules is not null && answer.Length == 1)
            {
                // Handed out as it is, however many tiles one block makes: its rules are listed once.
                answer = rules[answer[0]];
            }
            else if (rules is not null)
            {
                answer = Ascending([.. answer.SelectMany(at => rules[at])]);
                read += answer.Length;
            }

            _lists[tile] = answer;
            return answer;
        }

        /// <summary>Where the answer may change along the row: each span's first column and the one after its last.</summary>
        private static int[] Columns(Span[] spans)
        {
            int[] edges = new int[spans.Length * 2];
            for (int at = 0; at < spans.Length; at++)
            {
                edges[at * 2] = spans[at].ColLo;
                edges[(at * 2) + 1] = spans[at].ColHi + 1;
            }

            return Ascending(edges);
        }

        /// <summary>The numbers ascending, each once. An array and not a set: §8 counts ten million of these.</summary>
        private static int[] Ascending(int[] numbers)
        {
            Array.Sort(numbers);
            int kept = 0;
            for (int at = 0; at < numbers.Length; at++)
            {
                if (at == 0 || numbers[at] != numbers[at - 1])
                {
                    numbers[kept++] = numbers[at];
                }
            }

            return kept == numbers.Length ? numbers : numbers[..kept];
        }
    }

    private sealed class Node(int centre, Span[] byLo, Span[] byHi, Node? left, Node? right)
    {
        internal int Centre { get; } = centre;

        /// <summary>The spans containing <see cref="Centre"/>, ascending by <see cref="Span.RowLo"/>.</summary>
        internal Span[] ByLo { get; } = byLo;

        /// <summary>The same spans, descending by <see cref="Span.RowHi"/>.</summary>
        internal Span[] ByHi { get; } = byHi;

        /// <summary>The spans ending strictly before <see cref="Centre"/>.</summary>
        internal Node? Left { get; } = left;

        /// <summary>The spans beginning strictly after <see cref="Centre"/>.</summary>
        internal Node? Right { get; } = right;
    }
}
