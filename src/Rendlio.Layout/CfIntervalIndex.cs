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
/// <para><b>Determinism.</b> The comparators below are total orders — the row key, then the column
/// key, then the rule index, no two spans of one sheet comparing equal unless a rule states the same
/// rectangle twice — so the arrays a build produces are a function of the file and not of
/// <see cref="Array.Sort{T}(T[], Comparison{T})"/>'s pivot choices (FS-00 §3 R4). The query's own
/// answer is sorted and deduplicated before it is returned, which is what makes it §3 step 2's
/// priority order.</para>
/// </remarks>
internal sealed class CfIntervalIndex
{
    /// <summary>The empty index — the answer for a sheet stating no rule, and for one whose rules state no range.</summary>
    internal static CfIntervalIndex Empty { get; } = new(null);

    private readonly Node? _root;

    private CfIntervalIndex(Node? root)
    {
        _root = root;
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
    /// A rule contributes one span per range of its union (FS-04 §2), so the union is answered by the
    /// disjunction the query's deduplication performs and never by materialising it. A rule whose
    /// <c>@sqref</c> was refused token by token (FS-01 §4.2) states no range and contributes nothing
    /// — it also contains no cell, which is the same answer the scan gave.
    /// </remarks>
    internal static CfIntervalIndex Build(IReadOnlyList<CfCompiledRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var spans = new List<Span>();
        for (int at = 0; at < rules.Count; at++)
        {
            IReadOnlyList<CellRange> ranges = rules[at].Rule.Ranges;
            for (int range = 0; range < ranges.Count; range++)
            {
                spans.Add(Span.Of(ranges[range], at));
            }
        }

        return spans.Count == 0 ? Empty : new CfIntervalIndex(Build([.. spans]));
    }

    /// <summary>
    /// §3 step 3's candidates for one cell: the indices of the rules whose range union contains it,
    /// ascending — which is priority order — and each listed once.
    /// </summary>
    /// <param name="cell">The address.</param>
    /// <param name="into">
    /// The buffer to append to, created on the first hit and left null when the cell is inside no
    /// rule's range. A parameter rather than a field: <see cref="CfCaps"/> documents a caller
    /// evaluating one sheet's cells from several threads and keeps its own state safe for one, so a
    /// buffer shared across calls would be the one piece of per-sheet mutable state that is not — and
    /// the overwhelming majority of cells on a sheet with conditional formatting are inside no rule at
    /// all, which is the case this shape keeps free of allocation.
    /// </param>
    internal void Candidates(CellRef cell, ref List<int>? into)
    {
        int row = cell.Row1;
        int column = cell.Col1;

        // Iterative rather than recursive: the depth is bounded by the build, but this runs once per
        // rendered cell and a frame per level is a cost the loop does not pay.
        for (Node? node = _root; node is not null;)
        {
            if (row < node.Centre)
            {
                // Every span of this node contains Centre, so one that starts at or before `row`
                // spans it; the array is ascending by RowLo, so the first that does not ends the run.
                Span[] byLo = node.ByLo;
                for (int at = 0; at < byLo.Length && byLo[at].RowLo <= row; at++)
                {
                    Take(byLo[at], column, ref into);
                }

                node = node.Left;
            }
            else if (row > node.Centre)
            {
                Span[] byHi = node.ByHi;
                for (int at = 0; at < byHi.Length && byHi[at].RowHi >= row; at++)
                {
                    Take(byHi[at], column, ref into);
                }

                node = node.Right;
            }
            else
            {
                // The row IS this node's centre, and every span here contains it. Nothing below can:
                // the left child's spans end before the centre and the right child's begin after it.
                Span[] byLo = node.ByLo;
                for (int at = 0; at < byLo.Length; at++)
                {
                    Take(byLo[at], column, ref into);
                }

                break;
            }
        }

        if (into is null || into.Count < 2)
        {
            return;
        }

        // Ascending, so the walk that consumes this reads §3 step 2's priority order; distinct, so a
        // rule stating two overlapping ranges over one cell claims a facet once and takes §3 step 5's
        // one-bar slot once. Both are corrections the scan needed no code for — it visited each rule
        // once, in order, by construction.
        into.Sort();
        int kept = 1;
        for (int at = 1; at < into.Count; at++)
        {
            if (into[at] != into[kept - 1])
            {
                into[kept++] = into[at];
            }
        }

        into.RemoveRange(kept, into.Count - kept);
    }

    /// <summary>Records a span's rule when the span's columns hold the cell's.</summary>
    private static void Take(Span span, int column, ref List<int>? into)
    {
        if (span.ColLo > column || column > span.ColHi)
        {
            return;
        }

        into ??= [];
        into.Add(span.Rule);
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
        Array.Sort(byLo, static (a, b) => a.RowLo != b.RowLo ? a.RowLo.CompareTo(b.RowLo) : Tie(a, b));
        Array.Sort(byHi, static (a, b) => a.RowHi != b.RowHi ? b.RowHi.CompareTo(a.RowHi) : Tie(a, b));

        return new Node(centre, byLo, byHi, Build([.. left]), Build([.. right]));
    }

    /// <summary>
    /// The order two spans sharing a row key take — the remaining keys, so the comparators are total
    /// and the built arrays are a function of the file (FS-00 §3 R4).
    /// </summary>
    private static int Tie(Span a, Span b) =>
        a.Rule != b.Rule ? a.Rule.CompareTo(b.Rule)
        : a.ColLo != b.ColLo ? a.ColLo.CompareTo(b.ColLo)
        : a.ColHi.CompareTo(b.ColHi);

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
    /// One range of one rule, as the four bounds a containment test reads and the rule's own priority
    /// position.
    /// </summary>
    /// <param name="RowLo">The range's first row, and <paramref name="RowHi"/> its last.</param>
    /// <param name="RowHi">The range's last row.</param>
    /// <param name="ColLo">The range's first column, and <paramref name="ColHi"/> its last.</param>
    /// <param name="ColHi">The range's last column.</param>
    /// <param name="Rule">The rule's index in §3 step 2's sorted list.</param>
    private readonly record struct Span(int RowLo, int RowHi, int ColLo, int ColHi, int Rule)
    {
        /// <summary>
        /// A range as a span, corners ordered — the same either-way-round reading
        /// <see cref="CfRanges.Contains(CellRange, CellRef)"/> takes, and for its reason:
        /// <see cref="CellRange"/> is a public struct a consumer can construct inverted, and a span
        /// that trusted the order would silently answer "no" for every cell of an inverted range.
        /// </summary>
        internal static Span Of(CellRange range, int rule) => new(
            Math.Min(range.From.Row1, range.To.Row1),
            Math.Max(range.From.Row1, range.To.Row1),
            Math.Min(range.From.Col1, range.To.Col1),
            Math.Max(range.From.Col1, range.To.Col1),
            rule);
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
