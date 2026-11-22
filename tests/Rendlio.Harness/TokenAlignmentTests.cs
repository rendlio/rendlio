using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 5b: the per-page longest common subsequence, and the bound above it.
/// </summary>
public sealed class TokenAlignmentTests
{
    [Fact]
    public void Two_identical_sequences_are_all_matches_and_nothing_else()
    {
        PageAlignment alignment = TokenAlignment.Align(1, ["Region", "Period", "Amount"], ["Region", "Period", "Amount"]);

        alignment.Page.ShouldBe(1);
        alignment.Measured.ShouldBeTrue();
        alignment.Matches.ShouldBe([new TokenMatch(0, 0), new TokenMatch(1, 1), new TokenMatch(2, 2)]);
        alignment.OracleOnly.ShouldBeEmpty();
        alignment.CandidateOnly.ShouldBeEmpty();
    }

    /// <summary>
    /// A deletion in the middle: the shape <c>spec/fixtures/HARNESS/harness-missing-word</c> is.
    /// </summary>
    [Fact]
    public void A_dropped_token_is_one_oracle_index_and_no_insertion()
    {
        PageAlignment alignment = TokenAlignment.Align(1, ["North", "South", "East"], ["North", "East"]);

        alignment.Matches.ShouldBe([new TokenMatch(0, 0), new TokenMatch(2, 1)]);
        alignment.OracleOnly.ShouldBe([1]);
        alignment.CandidateOnly.ShouldBeEmpty();
    }

    /// <summary>
    /// A substitution: the shape <c>spec/fixtures/HARNESS/harness-number-typo</c> is.
    /// </summary>
    [Fact]
    public void A_changed_token_is_one_of_each_at_the_same_place()
    {
        PageAlignment alignment = TokenAlignment.Align(1, ["1", "234,56", "South"], ["1", "234,65", "South"]);

        alignment.Matches.ShouldBe([new TokenMatch(0, 0), new TokenMatch(2, 2)]);
        alignment.OracleOnly.ShouldBe([1]);
        alignment.CandidateOnly.ShouldBe([1]);
    }

    [Fact]
    public void An_inserted_token_is_one_candidate_index_and_no_deletion()
    {
        PageAlignment alignment = TokenAlignment.Align(1, ["North", "East"], ["North", "South", "East"]);

        alignment.Matches.ShouldBe([new TokenMatch(0, 0), new TokenMatch(1, 2)]);
        alignment.OracleOnly.ShouldBeEmpty();
        alignment.CandidateOnly.ShouldBe([1]);
    }

    [Fact]
    public void An_empty_side_leaves_every_token_of_the_other_unmatched()
    {
        TokenAlignment.Align(1, ["a", "b"], []).OracleOnly.ShouldBe([0, 1]);
        TokenAlignment.Align(1, [], ["a", "b"]).CandidateOnly.ShouldBe([0, 1]);
        TokenAlignment.Align(1, [], []).Matches.ShouldBeEmpty();
    }

    /// <summary>
    /// Comparison is ordinal: two strings that a culture might fold together are two tokens.
    /// </summary>
    /// <remarks>
    /// The repo's CA1309 makes a non-ordinal comparison a build error, and the reason it matters
    /// here rather than only as policy is that this box and the Linux runner carry different ICU
    /// builds (<c>docs/DEVELOPMENT.md</c> §6 row 3). An alignment that folded case or width on
    /// one of them would score one corpus two ways.
    /// </remarks>
    [Fact]
    public void Tokens_are_compared_ordinally()
    {
        TokenAlignment.Align(1, ["Total"], ["TOTAL"]).Matches.ShouldBeEmpty();
        TokenAlignment.Align(1, ["strasse"], ["STRASSE"]).Matches.ShouldBeEmpty();

        // Composed against decomposed. Step 5a normalises both to NFC before they get here, which
        // is why this pair never reaches the aligner in a real run -- and why the aligner itself
        // must not be the thing that folds them, or the normalisation would be untestable.
        TokenAlignment.Align(1, ["\u00E9"], ["e\u0301"]).Matches.ShouldBeEmpty();
    }

    /// <summary>
    /// The alignment is a function of its inputs and of nothing else.
    /// </summary>
    /// <remarks>
    /// Determinism is a product feature (FS-00 §3 R4) and an LCS has choices to make: where
    /// advancing either sequence gives the same subsequence length, something has to break the tie.
    /// This row is what says the tie is broken the same way every time, and the next one is what
    /// says which way.
    /// </remarks>
    [Fact]
    public void One_pair_of_sequences_aligns_one_way()
    {
        string[] oracle = ["a", "b", "c", "b", "a"];
        string[] candidate = ["b", "a", "c", "a", "b"];

        PageAlignment first = TokenAlignment.Align(1, oracle, candidate);
        PageAlignment second = TokenAlignment.Align(1, oracle, candidate);

        second.Matches.ShouldBe(first.Matches);
        second.OracleOnly.ShouldBe(first.OracleOnly);
        second.CandidateOnly.ShouldBe(first.CandidateOnly);
    }

    /// <summary>Where the two moves are worth the same, the oracle token is dropped first.</summary>
    [Fact]
    public void A_tie_drops_the_oracle_token_before_it_adds_the_candidates()
    {
        PageAlignment alignment = TokenAlignment.Align(1, ["was"], ["now"]);

        alignment.OracleOnly.ShouldBe([0]);
        alignment.CandidateOnly.ShouldBe([0]);
    }

    /// <summary>
    /// The bound is on the product of the two counts, and it is computed in 64 bits.
    /// </summary>
    /// <param name="oracleTokens">Oracle token count.</param>
    /// <param name="candidateTokens">Candidate token count.</param>
    /// <param name="exceeded">Whether step 5b refuses the page.</param>
    /// <remarks>
    /// The <c>int.MaxValue</c> row is the overflow guard: <c>int.MaxValue * 3</c> in 32 bits is
    /// negative, which compares below the bound — so the guard would admit exactly the largest page
    /// there is. The 20 000 x 3 row is the other half of why the bound is a product: a very long
    /// page against a nearly empty one is cheap and must not be refused.
    /// </remarks>
    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(2000, 2000, false)]
    [InlineData(2000, 2001, true)]
    [InlineData(20_000, 3, false)]
    [InlineData(int.MaxValue, 3, true)]
    [InlineData(int.MaxValue, int.MaxValue, true)]
    public void The_bound_is_the_product_of_the_two_token_counts(
        int oracleTokens,
        int candidateTokens,
        bool exceeded)
    {
        TokenAlignment.Exceeds(oracleTokens, candidateTokens).ShouldBe(
            exceeded,
            string.Create(CultureInfo.InvariantCulture, $"{oracleTokens} x {candidateTokens}"));
    }

    [Fact]
    public void The_bound_is_exactly_four_million_cells()
    {
        TokenAlignment.MaxCells.ShouldBe(4_000_000);
    }

    /// <summary>
    /// A page past the bound is not aligned at all — and is not reported as a page of differences.
    /// </summary>
    /// <remarks>
    /// The distinction is the whole point of the guard. Returning "everything is unmatched" would
    /// be arithmetically true and would put thousands of CRITICAL findings on a file the harness
    /// declined to measure, attributing the bound to the engine. <c>HRN013</c> beside an empty
    /// result says what happened.
    /// </remarks>
    [Fact]
    public void A_page_past_the_bound_yields_no_matches_and_no_non_matches()
    {
        string[] oracle = [.. Enumerable.Range(0, 2001).Select(static index => "o" + index.ToString(CultureInfo.InvariantCulture))];
        string[] candidate = [.. Enumerable.Range(0, 2001).Select(static index => "c" + index.ToString(CultureInfo.InvariantCulture))];

        PageAlignment alignment = TokenAlignment.Align(7, oracle, candidate);

        alignment.Page.ShouldBe(7);
        alignment.Measured.ShouldBeFalse();
        alignment.Matches.ShouldBeEmpty();
        alignment.OracleOnly.ShouldBeEmpty();
        alignment.CandidateOnly.ShouldBeEmpty();
    }

    /// <summary>And a page just inside the bound is aligned normally.</summary>
    [Fact]
    public void A_page_at_the_bound_is_still_aligned()
    {
        string[] tokens = [.. Enumerable.Range(0, 2000).Select(static index => "t" + index.ToString(CultureInfo.InvariantCulture))];

        PageAlignment alignment = TokenAlignment.Align(1, tokens, tokens);

        alignment.Measured.ShouldBeTrue();
        alignment.Matches.Count.ShouldBe(2000);
    }

    [Fact]
    public void The_alignment_refuses_nulls_and_observes_a_cancelled_token()
    {
        Should.Throw<ArgumentNullException>(() => TokenAlignment.Align(1, null!, []));
        Should.Throw<ArgumentNullException>(() => TokenAlignment.Align(1, [], null!));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(() => TokenAlignment.Align(1, ["a"], ["b"], cancelled.Token));
    }
}
