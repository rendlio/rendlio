using Azure;
using Azure.Data.Tables;

namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// The FS-16 §8.2 <c>RateLimits</c> table: two columns, conditional writes, and a sweep.
/// </summary>
/// <remarks>
/// <para><b>The row, in full.</b> <c>PartitionKey</c> is the digest
/// (<see cref="RateLimitKey.Compute"/>), <c>RowKey</c> is the window
/// (<see cref="RateLimitWindow.RowKey"/>), and there are exactly two columns:
/// <see cref="CountColumn"/> and <see cref="PurgeAfterColumn"/>. Nothing on the row is derived from
/// the caller's address, from the request, or from which of the two POST routes was called — §8.2
/// counts "conversions + diagnoses combined", so the endpoint is not part of the key, and "only
/// counts stored, never raw IPs" is a property of this shape rather than of anyone remembering.</para>
/// <para><b>Nothing reads <see cref="PurgeAfterColumn"/> at request time.</b> It is not an expiry
/// the limiter checks — a window that has closed is a different <c>RowKey</c>, so a stale counter
/// is unreachable rather than stale. The column exists only so <see cref="PurgeAsync"/> can find
/// the row with a server-side filter.</para>
/// <para><b>No key, in the deployed shape.</b> The account-name branch authenticates with the app's
/// managed identity; the emulator branch is a well-known development credential and never a secret.
/// <see cref="PlaygroundSettings"/> refuses a boot where both or neither is configured, and refuses
/// an emulator connection string whose parsed <c>AccountName</c> is not the emulator's — so a
/// production storage key cannot arrive through a service flag.</para>
/// <para><b>Create-on-first-use, once.</b> The ops Bicep provisions the table, so the create is
/// normally a no-op; it is here anyway because a lane whose local loop needs a manual step before
/// the first request is a lane whose local loop is skipped. A failed create is not remembered, so
/// one transient 503 while the table is being created does not take the limiter out for the life of
/// the process — and the create carries no caller's cancellation, because it is shared by every
/// caller waiting on it (the pattern <c>Rendlio.Commerce.Storage.TableClientFactory</c> uses, for
/// the same reasons).</para>
/// </remarks>
internal sealed class TableRateLimitCounterStore : IRateLimitCounterStore
{
    /// <summary>The column holding how many requests the window has allowed.</summary>
    internal const string CountColumn = "count";

    /// <summary>The column holding the instant the row may be swept.</summary>
    internal const string PurgeAfterColumn = "purgeAfter";

    private readonly TableServiceClient _service;
    private readonly string _tableName;
    private readonly Lock _gate = new();

    private Task<TableClient>? _ensured;

    /// <summary>Binds the store to one table on one account.</summary>
    /// <param name="service">The service client, built from whichever connection shape is configured.</param>
    /// <param name="tableName">The table — <c>PLAY_RATELIMITS_TABLE</c>, <c>RateLimits</c> by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="tableName"/> is null or blank.</exception>
    internal TableRateLimitCounterStore(TableServiceClient service, string tableName)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        _service = service;
        _tableName = tableName;
    }

    /// <inheritdoc />
    public async Task<RateLimitCounter?> ReadAsync(
        string partitionKey,
        string rowKey,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(rowKey);

        TableClient client = await ClientAsync(cancellationToken).ConfigureAwait(false);

        // GetEntityIfExistsAsync rather than GetEntityAsync in a try: "this window has counted
        // nothing yet" is the ordinary answer for the first request of every hour, and an exception
        // is the wrong shape for an ordinary answer.
        NullableResponse<TableEntity> response = await client
            .GetEntityIfExistsAsync<TableEntity>(partitionKey, rowKey, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        // A row with no count column is a row nothing in this service wrote; reading it as zero is
        // the only answer that neither invents a refusal nor throws on a request path.
        TableEntity? entity = response.HasValue ? response.Value : null;
        return entity is null
            ? null
            : new RateLimitCounter(entity.GetInt32(CountColumn) ?? 0, entity.ETag.ToString());
    }

    /// <inheritdoc />
    public async Task<bool> TryCreateAsync(
        string partitionKey,
        string rowKey,
        DateTimeOffset purgeAfter,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(rowKey);

        TableClient client = await ClientAsync(cancellationToken).ConfigureAwait(false);
        var entity = new TableEntity(partitionKey, rowKey)
        {
            [CountColumn] = 1,
            [PurgeAfterColumn] = purgeAfter.ToUniversalTime(),
        };

        try
        {
            await client.AddEntityAsync(entity, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (RequestFailedException failure) when (failure.Status == 409)
        {
            // 409 on an entity insert means exactly one thing — the row exists — so the status
            // alone is matched. Requiring the EntityAlreadyExists error code as well would make the
            // guard depend on a string the emulator and the service are free to word differently.
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> TryUpdateAsync(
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

        TableClient client = await ClientAsync(cancellationToken).ConfigureAwait(false);
        var entity = new TableEntity(partitionKey, rowKey) { [CountColumn] = count };

        try
        {
            // Merge, not replace: the update touches the count and must leave purgeAfter exactly as
            // the row's creator wrote it. A replace would rewrite the retention of a row on every
            // request, which is how a fixed window quietly becomes a sliding one.
            await client
                .UpdateEntityAsync(
                    entity,
                    new ETag(concurrencyToken),
                    TableUpdateMode.Merge,
                    cancellationToken)
                .ConfigureAwait(false);

            return true;
        }
        catch (RequestFailedException failure) when (failure.Status is 412 or 404)
        {
            // 412: another replica wrote the row first. 404: the row was deleted between the read
            // and the write — only the sweep deletes, and only rows two days old, so this is the
            // clock having moved rather than a race worth distinguishing. Both mean the same thing
            // to the caller: read it again.
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<int> PurgeAsync(DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        TableClient client = await ClientAsync(cancellationToken).ConfigureAwait(false);

        // Server-side filter, and only the two key columns come back: the sweep does not need the
        // counts and a row it does not read is a row it cannot leak. The query has no partition
        // key, so it is a scan — which is what a retention sweep over a table keyed by an
        // unguessable digest has to be, and why it runs on a timer rather than on a request.
        // The column name is a constant and only the instant goes through the SDK's own escaper —
        // interpolating the name as well would quote it and compare the column to a string literal.
        DateTimeOffset cutoff = utcNow.ToUniversalTime();
        string filter = PurgeAfterColumn + " le " + TableClient.CreateQueryFilter($"{cutoff}");

        int deleted = 0;
        await foreach (TableEntity entity in client
            .QueryAsync<TableEntity>(filter, select: ["PartitionKey", "RowKey"], cancellationToken: cancellationToken)
            .ConfigureAwait(false))
        {
            // ETag.All: the row is two days past the window it counts, so nothing is incrementing
            // it and a conditional delete would only add a retry path for a race that cannot
            // happen. A 404 means another replica's sweep got there first — every replica sweeps
            // the whole table, deliberately, because a sweep that depended on one nominated replica
            // would stop the day that replica did.
            try
            {
                await client
                    .DeleteEntityAsync(entity.PartitionKey, entity.RowKey, ETag.All, cancellationToken)
                    .ConfigureAwait(false);

                deleted++;
            }
            catch (RequestFailedException failure) when (failure.Status == 404)
            {
                continue;
            }
        }

        return deleted;
    }

    /// <summary>The table's client, created on first use and shared from then on.</summary>
    private async ValueTask<TableClient> ClientAsync(CancellationToken cancellationToken)
    {
        Task<TableClient> ensure;
        lock (_gate)
        {
            ensure = _ensured ??= EnsureAsync();
        }

        try
        {
            // The caller's token is applied to the wait, not to the shared work: one caller giving
            // up must not fail the create every other caller is waiting on.
            return await ensure.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch when (ensure.IsFaulted || ensure.IsCanceled)
        {
            lock (_gate)
            {
                if (ReferenceEquals(_ensured, ensure))
                {
                    _ensured = null;
                }
            }

            throw;
        }
    }

    private async Task<TableClient> EnsureAsync()
    {
        TableClient client = _service.GetTableClient(_tableName);

        // CancellationToken.None, deliberately: this task is shared, so a token from whichever
        // caller happened to be first would cancel the others' work too.
        await client.CreateIfNotExistsAsync(CancellationToken.None).ConfigureAwait(false);
        return client;
    }
}
