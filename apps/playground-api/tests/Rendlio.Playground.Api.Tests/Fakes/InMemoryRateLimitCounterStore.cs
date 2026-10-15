using System.Collections.Concurrent;
using System.Globalization;
using Azure;
using Rendlio.Playground.Api.RateLimiting;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// The <c>RateLimits</c> table in memory, with the service's concurrency semantics kept exactly.
/// </summary>
/// <remarks>
/// <para><b>What this replaces is the wire, and nothing else.</b> The windows, the digest, the
/// limits, the retry loop and the <c>Retry-After</c> are all in
/// <see cref="FixedWindowRateLimiter"/>, above the port — so a test that drives this store is
/// testing the deployed rule. A fake that decided anything would be a second rate limiter, and the
/// first thing to drift.</para>
/// <para><b>The atomicity is real.</b> Every mutation is a single
/// <see cref="ConcurrentDictionary{TKey,TValue}"/> operation — <c>TryAdd</c> for a create,
/// <c>TryUpdate</c> against the previous value for a conditional write — so two threads racing an
/// increment lose exactly as they lose against the service's ETag, and the "concurrent increments
/// converge" test is not relying on a fake being kinder than Azure.</para>
/// <para><b>Rows are visible.</b> <see cref="Rows"/> is what the "no raw IP anywhere" test reads:
/// keys and columns, exactly as they would be written.</para>
/// </remarks>
internal sealed class InMemoryRateLimitCounterStore : IRateLimitCounterStore
{
    private readonly ConcurrentDictionary<(string PartitionKey, string RowKey), Row> _rows = new();
    private int _version;
    private int _operations;

    /// <summary>How many round trips the store has been asked for, of every kind.</summary>
    /// <remarks>
    /// The retry loop's cost is a design claim — two reads and two writes on the served path — and
    /// a claim about round trips is only checkable by counting them.
    /// </remarks>
    internal int Operations => Volatile.Read(ref _operations);

    /// <summary>
    /// Set to make every call throw as an unreachable table does, for the fail-open path.
    /// </summary>
    internal bool Unreachable { get; set; }

    /// <summary>
    /// How many of the next conditional writes to reject as though another replica had won.
    /// </summary>
    /// <remarks>
    /// The retry loop cannot be exercised by concurrency alone — a passing test would then depend
    /// on a thread interleaving. This makes the loser's path deterministic.
    /// </remarks>
    internal int ConflictsToInject { get; set; }

    /// <summary>Every row, keyed by partition and row key.</summary>
    internal IReadOnlyDictionary<(string PartitionKey, string RowKey), Row> Rows => _rows;

    /// <summary>The count at a key, or −1 when there is no row.</summary>
    /// <param name="partitionKey">The partition key.</param>
    /// <param name="rowKey">The row key.</param>
    /// <returns>The count, or −1.</returns>
    internal int CountAt(string partitionKey, string rowKey) =>
        _rows.TryGetValue((partitionKey, rowKey), out Row? row) ? row.Count : -1;

    /// <summary>Writes a row directly, for a test that needs one already present.</summary>
    /// <param name="partitionKey">The partition key.</param>
    /// <param name="rowKey">The row key.</param>
    /// <param name="count">The count to seed.</param>
    /// <param name="purgeAfter">The row's purge instant.</param>
    internal void Seed(string partitionKey, string rowKey, int count, DateTimeOffset purgeAfter) =>
        _rows[(partitionKey, rowKey)] = new Row(count, purgeAfter, NextToken());

    /// <inheritdoc />
    public Task<RateLimitCounter?> ReadAsync(
        string partitionKey,
        string rowKey,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(rowKey);
        cancellationToken.ThrowIfCancellationRequested();
        Trip();

        return Task.FromResult(_rows.TryGetValue((partitionKey, rowKey), out Row? row)
            ? new RateLimitCounter(row.Count, row.ConcurrencyToken)
            : (RateLimitCounter?)null);
    }

    /// <inheritdoc />
    public Task<bool> TryCreateAsync(
        string partitionKey,
        string rowKey,
        DateTimeOffset purgeAfter,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(rowKey);
        cancellationToken.ThrowIfCancellationRequested();
        Trip();

        if (TakeInjectedConflict())
        {
            return Task.FromResult(false);
        }

        return Task.FromResult(_rows.TryAdd(
            (partitionKey, rowKey),
            new Row(1, purgeAfter, NextToken())));
    }

    /// <inheritdoc />
    public Task<bool> TryUpdateAsync(
        string partitionKey,
        string rowKey,
        int count,
        string concurrencyToken,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(rowKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(concurrencyToken);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        cancellationToken.ThrowIfCancellationRequested();
        Trip();

        if (TakeInjectedConflict())
        {
            return Task.FromResult(false);
        }

        if (!_rows.TryGetValue((partitionKey, rowKey), out Row? current)
            || !string.Equals(current.ConcurrencyToken, concurrencyToken, StringComparison.Ordinal))
        {
            return Task.FromResult(false);
        }

        // TryUpdate against the exact instance we compared the token on: the comparison and the
        // write are then one atomic step, which is what an ETag-conditional merge is.
        return Task.FromResult(_rows.TryUpdate(
            (partitionKey, rowKey),
            new Row(count, current.PurgeAfter, NextToken()),
            current));
    }

    /// <inheritdoc />
    public Task<int> PurgeAsync(DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Trip();

        int deleted = 0;
        foreach (KeyValuePair<(string PartitionKey, string RowKey), Row> entry in _rows)
        {
            if (entry.Value.PurgeAfter <= utcNow && _rows.TryRemove(entry))
            {
                deleted++;
            }
        }

        return Task.FromResult(deleted);
    }

    private bool TakeInjectedConflict()
    {
        if (ConflictsToInject <= 0)
        {
            return false;
        }

        ConflictsToInject--;
        return true;
    }

    private void Trip()
    {
        // Interlocked because the "concurrent increments converge" test drives this store from many
        // threads at once, and a counter that lost increments would make its own assertion a lie.
        Interlocked.Increment(ref _operations);
        if (Unreachable)
        {
            throw new RequestFailedException(503, "the table is unreachable", "ServerBusy", innerException: null);
        }
    }

    private string NextToken() =>
        Interlocked.Increment(ref _version).ToString(CultureInfo.InvariantCulture);

    /// <summary>One stored row: the two columns, and the version behind the concurrency token.</summary>
    /// <param name="Count">The <c>count</c> column.</param>
    /// <param name="PurgeAfter">The <c>purgeAfter</c> column.</param>
    /// <param name="ConcurrencyToken">The row's version — an ETag by another name.</param>
    internal sealed record Row(int Count, DateTimeOffset PurgeAfter, string ConcurrencyToken);
}
