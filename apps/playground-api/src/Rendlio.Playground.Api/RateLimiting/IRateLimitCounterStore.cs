namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// One counter row as the store holds it: the count, and the token that says which version of the
/// row was read.
/// </summary>
/// <param name="Count">How many requests the window has allowed so far.</param>
/// <param name="ConcurrencyToken">
/// An opaque version of the row, supplied back on a write so the write only lands if nothing else
/// changed the row meanwhile. Azure Table Storage calls it an ETag; the port keeps it opaque
/// because nothing above this line has any business parsing it.
/// </param>
internal readonly record struct RateLimitCounter(int Count, string ConcurrencyToken);

/// <summary>
/// The <c>RateLimits</c> table as the limiter needs it: a point read, two conditional writes, and
/// the 48-hour sweep.
/// </summary>
/// <remarks>
/// <para><b>Why the port is this narrow.</b> Everything that decides an outcome — the windows, the
/// key, the limits, the retry loop, the <c>Retry-After</c> — lives in
/// <see cref="FixedWindowRateLimiter"/>, above this line. What is below it is only transport. So
/// the in-memory store the unit tests run against is not a second implementation of the rule; it is
/// the same rule with the wire taken out, which is the only way a test of "the 11th request is
/// refused" is a test of the deployed behaviour.</para>
/// <para><b>Why compare-and-swap and not an increment.</b> Azure Table Storage has no server-side
/// atomic increment, so "add one" is a read, a decision and a conditional write. The condition is
/// what makes it safe across replicas: two replicas that read the same row both try to write it,
/// exactly one succeeds, and the loser re-reads and re-decides. A store that quietly let both
/// writes land would make the limit advisory on a multi-replica deployment, which is the failure
/// FS-16 §8.2's "multi-replica safe" names.</para>
/// <para><b>No cancellation is smuggled past the caller.</b> Every method takes the caller's token
/// and applies it to its own round trip; nothing here is shared between requests.</para>
/// </remarks>
internal interface IRateLimitCounterStore
{
    /// <summary>The counter at <paramref name="rowKey"/>, or <see langword="null"/> if there is none.</summary>
    /// <param name="partitionKey">The FS-16 §8.2 key — see <see cref="RateLimitKey.Compute"/>.</param>
    /// <param name="rowKey">The window's row key — see <see cref="RateLimitWindow.RowKey"/>.</param>
    /// <param name="cancellationToken">Abandons the read.</param>
    /// <returns>The counter, or <see langword="null"/> when the window has counted nothing yet.</returns>
    /// <exception cref="ArgumentException">A key is null or blank.</exception>
    /// <exception cref="Azure.RequestFailedException">The table could not be reached.</exception>
    public Task<RateLimitCounter?> ReadAsync(string partitionKey, string rowKey, CancellationToken cancellationToken);

    /// <summary>Creates the counter at 1, unless another writer got there first.</summary>
    /// <param name="partitionKey">The FS-16 §8.2 key.</param>
    /// <param name="rowKey">The window's row key.</param>
    /// <param name="purgeAfter">
    /// When the row becomes eligible for <see cref="PurgeAsync"/>. Written once, at creation, and
    /// never read at request time.
    /// </param>
    /// <param name="cancellationToken">Abandons the write.</param>
    /// <returns>
    /// <see langword="true"/> when this call created the row; <see langword="false"/> when the key
    /// was already taken, which means somebody else counted the first request of this window and
    /// the caller must re-read.
    /// </returns>
    /// <exception cref="ArgumentException">A key is null or blank.</exception>
    /// <exception cref="Azure.RequestFailedException">The table could not be reached.</exception>
    public Task<bool> TryCreateAsync(
        string partitionKey,
        string rowKey,
        DateTimeOffset purgeAfter,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes <paramref name="count"/> to the row, but only if it still holds the version
    /// <paramref name="concurrencyToken"/> came from.
    /// </summary>
    /// <param name="partitionKey">The FS-16 §8.2 key.</param>
    /// <param name="rowKey">The window's row key.</param>
    /// <param name="count">The new count.</param>
    /// <param name="concurrencyToken">
    /// The token from the <see cref="RateLimitCounter"/> the decision was made on.
    /// </param>
    /// <param name="cancellationToken">Abandons the write.</param>
    /// <returns>
    /// <see langword="true"/> when the write landed; <see langword="false"/> when the row had moved
    /// on, which means another replica counted a request and the caller must re-read and re-decide.
    /// </returns>
    /// <exception cref="ArgumentException">A key or the token is null or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    /// <exception cref="Azure.RequestFailedException">The table could not be reached.</exception>
    public Task<bool> TryUpdateAsync(
        string partitionKey,
        string rowKey,
        int count,
        string concurrencyToken,
        CancellationToken cancellationToken);

    /// <summary>Deletes every row whose purge instant has passed — FS-16 §8.2's 48-hour retention.</summary>
    /// <param name="utcNow">The current instant, in UTC.</param>
    /// <param name="cancellationToken">Abandons the sweep. Rows already deleted stay deleted.</param>
    /// <returns>How many rows were deleted.</returns>
    /// <exception cref="Azure.RequestFailedException">The table could not be reached.</exception>
    public Task<int> PurgeAsync(DateTimeOffset utcNow, CancellationToken cancellationToken);
}
