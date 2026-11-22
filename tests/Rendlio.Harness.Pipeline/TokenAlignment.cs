namespace Rendlio.Harness.Pipeline;

/// <summary>One aligned token pair — FS-13 §3 step 5b's "matched pair" (RUBRIC §2).</summary>
/// <param name="Oracle">The token's index in the oracle page's sequence.</param>
/// <param name="Candidate">Its index in the candidate page's sequence.</param>
internal readonly record struct TokenMatch(int Oracle, int Candidate);

/// <summary>
/// What FS-13 §3 step 5b's alignment established for one page.
/// </summary>
/// <param name="Page">The 1-based page.</param>
/// <param name="Measured">
/// Whether the page was aligned at all. False only when
/// <see cref="TokenAlignment.MaxCells"/> was exceeded, which is <c>HRN016</c> and leaves every
/// other list empty: a page nobody aligned has no matches and no non-matches, and reporting its
/// tokens as missing would turn a bound the harness hit into a fidelity result about the engine.
/// </param>
/// <param name="Matches">The matched pairs, ascending in both indices.</param>
/// <param name="OracleOnly">Oracle indices with no match, ascending.</param>
/// <param name="CandidateOnly">Candidate indices with no match, ascending.</param>
internal sealed record PageAlignment(
    int Page,
    bool Measured,
    IReadOnlyList<TokenMatch> Matches,
    IReadOnlyList<int> OracleOnly,
    IReadOnlyList<int> CandidateOnly);

/// <summary>
/// FS-13 §3 step 5b: "Align oracle vs candidate token sequences per page by longest common
/// subsequence over normalised tokens."
/// </summary>
/// <remarks>
/// <para><strong>Bounded, because nothing above it is.</strong> The FS asks for an LCS and an LCS
/// is quadratic; the harness has no watchdog over this loop, so a pathological page — a
/// thousand-column sheet against a candidate that agrees with none of it — would hang the run
/// rather than fail it. The bound is on the DP's own work, <see cref="MaxCells"/> cells, and a page
/// past it is <c>HRN016</c>: an error-severity diagnostic that fails the run (FS-13 §4.2 exit 1)
/// and produces no finding. That combination is deliberate. A page the harness could not measure is
/// a fact about the harness, and there is no finding code in FS-13 §3.1's closed set for one — the
/// nearest, <c>C-RENDER-FAIL</c>, would name the engine for something the engine did not do.</para>
/// <para><strong>Why a cell count and not a token count.</strong> The cost is the product, not
/// either side: 20 000 oracle tokens against 3 candidate tokens is 60 000 cells and finishes
/// instantly, while 3 000 against 3 000 is nine million and is the shape that hurts. A per-side cap
/// would refuse the first and admit the second.</para>
/// <para><strong>The direction matrix is bytes.</strong> Backtracking needs the whole matrix, and
/// at the bound an <c>int</c> matrix would be four times the memory for three values. The two DP
/// rows stay <c>int</c> because they hold lengths.</para>
/// <para><strong>Ties prefer the oracle side.</strong> Where advancing either sequence gives the
/// same subsequence length the walk drops the oracle token first, so a substitution comes back as
/// a deletion followed by an insertion rather than the reverse. Nothing downstream depends on the
/// order — step 5c pairs a gap's two sides positionally — but a tie broken differently on two runs
/// would be a different <c>score.json</c> for one pair of documents, and determinism is a product
/// feature (FS-00 §3 R4).</para>
/// </remarks>
internal static class TokenAlignment
{
    /// <summary>
    /// The largest dynamic-programming matrix step 5b will fill for one page: oracle tokens times
    /// candidate tokens.
    /// </summary>
    /// <remarks>
    /// Four million cells is four megabytes of direction matrix and a few tens of milliseconds. It
    /// is a headroom figure rather than a rule: FS-13 asks for "a bounded implementation" and fixes
    /// no number, so the number is here — where it is one edit, is named in the <c>HRN016</c> a run
    /// prints, and is nowhere near a real page. The widest page in the corpus tiers this measures
    /// carries a few thousand tokens; two thousand a side is four million.
    /// </remarks>
    internal const int MaxCells = 4_000_000;

    /// <summary>Advance the oracle index only: the oracle token is unmatched.</summary>
    private const byte SkipOracle = 0;

    /// <summary>Advance the candidate index only: the candidate token is unmatched.</summary>
    private const byte SkipCandidate = 1;

    /// <summary>Advance both: the two tokens are a matched pair.</summary>
    private const byte Match = 2;

    /// <summary>
    /// Aligns one page's two token sequences.
    /// </summary>
    /// <param name="page">The 1-based page, carried through onto the result.</param>
    /// <param name="oracle">The oracle page's normalised tokens, in step 5a's order.</param>
    /// <param name="candidate">The candidate page's normalised tokens, in step 5a's order.</param>
    /// <param name="ct">Cancellation, observed once per DP row.</param>
    /// <returns>The alignment, or an unmeasured result when the bound was exceeded.</returns>
    /// <exception cref="ArgumentNullException">Either sequence is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static PageAlignment Align(
        int page,
        IReadOnlyList<string> oracle,
        IReadOnlyList<string> candidate,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(oracle);
        ArgumentNullException.ThrowIfNull(candidate);
        ct.ThrowIfCancellationRequested();

        int rows = oracle.Count;
        int columns = candidate.Count;

        if (Exceeds(rows, columns))
        {
            return new PageAlignment(page, Measured: false, [], [], []);
        }

        byte[] direction = new byte[(rows + 1) * (columns + 1)];
        int[] previous = new int[columns + 1];
        int[] current = new int[columns + 1];

        for (int row = 1; row <= rows; row++)
        {
            ct.ThrowIfCancellationRequested();

            int offset = row * (columns + 1);
            for (int column = 1; column <= columns; column++)
            {
                if (string.Equals(oracle[row - 1], candidate[column - 1], StringComparison.Ordinal))
                {
                    current[column] = previous[column - 1] + 1;
                    direction[offset + column] = Match;
                }
                else if (previous[column] >= current[column - 1])
                {
                    current[column] = previous[column];
                    direction[offset + column] = SkipOracle;
                }
                else
                {
                    current[column] = current[column - 1];
                    direction[offset + column] = SkipCandidate;
                }
            }

            (previous, current) = (current, previous);
        }

        return Backtrack(page, direction, rows, columns);
    }

    /// <summary>Whether a page's two sequences are past <see cref="MaxCells"/>.</summary>
    /// <param name="oracleTokens">How many tokens the oracle page has.</param>
    /// <param name="candidateTokens">How many the candidate page has.</param>
    /// <returns>Whether the alignment is refused.</returns>
    /// <remarks>
    /// The product in <see cref="long"/>: two counts that each fit an <c>int</c> can multiply past
    /// one, and an overflowed product is negative — which would compare below the bound and let
    /// exactly the largest page through the guard that exists for it.
    /// </remarks>
    internal static bool Exceeds(int oracleTokens, int candidateTokens) =>
        (long)oracleTokens * candidateTokens > MaxCells;

    /// <summary>Walks the direction matrix back from the corner into an alignment.</summary>
    /// <param name="page">The 1-based page.</param>
    /// <param name="direction">The filled matrix.</param>
    /// <param name="rows">Oracle token count.</param>
    /// <param name="columns">Candidate token count.</param>
    /// <returns>The alignment, with every list ascending.</returns>
    private static PageAlignment Backtrack(int page, byte[] direction, int rows, int columns)
    {
        List<TokenMatch> matches = [];
        List<int> oracleOnly = [];
        List<int> candidateOnly = [];

        int row = rows;
        int column = columns;
        while (row > 0 || column > 0)
        {
            if (row == 0)
            {
                candidateOnly.Add(--column);
                continue;
            }

            if (column == 0)
            {
                oracleOnly.Add(--row);
                continue;
            }

            switch (direction[(row * (columns + 1)) + column])
            {
                case Match:
                    matches.Add(new TokenMatch(--row, --column));
                    break;
                case SkipOracle:
                    oracleOnly.Add(--row);
                    break;
                default:
                    candidateOnly.Add(--column);
                    break;
            }
        }

        matches.Reverse();
        oracleOnly.Reverse();
        candidateOnly.Reverse();

        return new PageAlignment(page, Measured: true, matches, oracleOnly, candidateOnly);
    }
}
