using System.Globalization;
using System.Net;
using System.Text.Json;
using Azure;
using Azure.Core.Pipeline;
using Azure.Data.Tables;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The <c>RateLimits</c> table adapter, read off the wire it writes to.
/// </summary>
/// <remarks>
/// <para><b>The gap these close.</b> Every other rate-limit test substitutes
/// <see cref="InMemoryRateLimitCounterStore"/> for the port, which is right — it keeps the FS-16
/// §8.2 rule under test rather than a fake's imitation of it — but it leaves
/// <see cref="TableRateLimitCounterStore"/> itself covered only by its argument guards. That is the
/// one file in this work item whose mistakes are SILENT. A conditional merge written as a replace
/// still returns 204 and still counts correctly, and only rewrites <c>purgeAfter</c> on every
/// request, turning §8.2's fixed window into a sliding one that nothing ever purges. A purge filter
/// that quoted its column name is still a valid OData query, still returns 200, and matches nothing
/// for ever. No status code, no exception and no log line distinguishes either from working.</para>
/// <para><b>How they are run.</b> The SDK's own <c>HttpClientTransport</c> over a stubbed
/// <see cref="System.Net.Http.HttpMessageHandler"/>, so <c>Azure.Data.Tables</c> builds the URI,
/// serialises the entity, places the ETag and maps the status exactly as it does in the deployed
/// service — only the socket is replaced. No Azurite and no container: the emulator leg is B2-18's,
/// and it could not make these assertions anyway, because a real service answers requests without
/// letting a test say which verb carried which header.</para>
/// <para><b>What is deliberately NOT asserted here.</b> Cancellation. The adapter hands the
/// caller's token to the SDK and the SDK hands it to the transport, so what an already-cancelled
/// token does is the transport's behaviour rather than this type's — a stub handler does not check
/// tokens, so a test here would be measuring the harness. The limiter's own
/// <c>A_cancelled_request_is_abandoned_rather_than_allowed</c> covers the contract that is ours.</para>
/// <para><b>Retries are off in the harness only.</b> The retry policy belongs to the SDK's client
/// options, not to this adapter — the deployed client takes the default policy, because
/// <c>RateLimitingServices</c> passes no options. Disabling it here keeps the failure tests to one
/// round trip each and their assertions to one request, rather than to whatever the default backoff
/// happened to be.</para>
/// </remarks>
public sealed class TableRateLimitCounterStoreTests
{
    private const string Partition = "9f2b1c4d5e6f708192a3b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6e7f809";
    private const string HourRow = "h-2026082413";
    private const string ETag = "W/\"datetime'2026-08-24T13%3A05%3A00.1234567Z'\"";

    /// <summary>The instant a row created in the 13:00 hour is swept after — its start plus 48 h.</summary>
    private static readonly DateTimeOffset PurgeAt = At("2026-08-26T13:00:00Z");

    [Fact]
    public async Task A_point_read_asks_for_one_row_and_returns_its_count_and_concurrency_token()
    {
        using var harness = Harness.Answering(_ => StubTableTransport.Json(Row(count: 4)));

        RateLimitCounter? counter = await harness.Store.ReadAsync(Partition, HourRow, default);

        counter.ShouldNotBeNull();
        counter.Value.Count.ShouldBe(4);

        // The token is passed back verbatim on the next write, so a store that reshaped it would
        // make every conditional write fail and every request cost a full retry budget.
        counter.Value.ConcurrencyToken.ShouldBe(ETag);

        RecordedTableRequest read = harness.Transport.EntityRequests.ShouldHaveSingleItem();
        read.Method.ShouldBe("GET");

        // A point read, not a query: the partition and row key are in the URI. A scan here would be
        // a table scan on every request the service serves.
        read.Uri.AbsolutePath.ShouldContain($"RateLimits(PartitionKey='{Partition}',RowKey='{HourRow}')");
        read.Query("$filter").ShouldBeNull();
    }

    [Fact]
    public async Task A_window_that_has_counted_nothing_reads_as_no_counter_rather_than_as_an_error()
    {
        // The ordinary answer for the first request of every hour. It arrives as a 404 and must not
        // surface as one: the limiter reads null as "create the row", and a throw here would fail
        // the limiter open on the busiest path it has.
        using var harness = Harness.Answering(
            _ => StubTableTransport.Failure(HttpStatusCode.NotFound, "ResourceNotFound"));

        (await harness.Store.ReadAsync(Partition, HourRow, default)).ShouldBeNull();
    }

    [Fact]
    public async Task A_row_with_no_count_column_reads_as_zero_rather_than_throwing()
    {
        // A row nothing in this service wrote. Documented on ReadAsync as reading zero, because the
        // alternatives on a request path are inventing a refusal or throwing.
        using var harness = Harness.Answering(_ => StubTableTransport.Json(
            $$"""{"PartitionKey":"{{Partition}}","RowKey":"{{HourRow}}","odata.etag":{{Quoted(ETag)}}}"""));

        RateLimitCounter? counter = await harness.Store.ReadAsync(Partition, HourRow, default);

        counter.ShouldNotBeNull();
        counter.Value.Count.ShouldBe(0);
    }

    [Fact]
    public async Task A_create_writes_the_count_at_one_and_the_purge_instant_and_nothing_else()
    {
        using var harness = Harness.Answering(_ => StubTableTransport.NoContent());

        (await harness.Store.TryCreateAsync(Partition, HourRow, PurgeAt, default)).ShouldBeTrue();

        RecordedTableRequest create = harness.Transport.EntityRequests.ShouldHaveSingleItem();
        create.Method.ShouldBe("POST");

        JsonElement body = Body(create);
        body.GetProperty(TableRateLimitCounterStore.CountColumn).GetInt32().ShouldBe(1);
        body.GetProperty(TableRateLimitCounterStore.PurgeAfterColumn).GetString()
            .ShouldBe("2026-08-26T13:00:00.0000000Z");

        // FS-16 §8.2: "only counts stored, never raw IPs". The row is the two keys and the two
        // columns, and this is the assertion that keeps a third column from arriving unnoticed —
        // the SDK adds one type annotation of its own, which is metadata rather than a column.
        string[] expected =
        [
            "PartitionKey",
            "RowKey",
            TableRateLimitCounterStore.CountColumn,
            TableRateLimitCounterStore.PurgeAfterColumn,
        ];

        body.EnumerateObject()
            .Select(property => property.Name)
            .Where(name => !name.Contains("@odata.", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBe(expected.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_create_that_lost_its_race_is_a_false_rather_than_a_throw()
    {
        // Two replicas racing the first request of a window. Exactly one creates the row; the other
        // has to come back round and increment it, which it can only do if it is told rather than
        // thrown at.
        using var harness = Harness.Answering(
            _ => StubTableTransport.Failure(HttpStatusCode.Conflict, "EntityAlreadyExists"));

        (await harness.Store.TryCreateAsync(Partition, HourRow, PurgeAt, default)).ShouldBeFalse();
    }

    [Fact]
    public async Task An_increment_is_a_merge_conditional_on_the_token_and_leaves_the_purge_instant_alone()
    {
        // The headline assertion of this file. TableUpdateMode.Merge is a PATCH and sends only the
        // columns it names; TableUpdateMode.Replace is a PUT and sends the whole entity, which would
        // rewrite purgeAfter on every request from whatever the writer happened to hold. Either way
        // the request still succeeds and the count still lands, so nothing but the verb and the body
        // says which one shipped — and a sliding retention is not a thing any other test can see.
        using var harness = Harness.Answering(_ => StubTableTransport.NoContent());

        (await harness.Store.TryUpdateAsync(Partition, HourRow, 5, ETag, default)).ShouldBeTrue();

        RecordedTableRequest update = harness.Transport.EntityRequests.ShouldHaveSingleItem();
        update.Method.ShouldBe("PATCH");

        // The condition is the whole of "multi-replica safe": without If-Match the write is
        // unconditional and two replicas both land their increment, making the limit advisory.
        update.Header("If-Match").ShouldBe(ETag);

        JsonElement body = Body(update);
        body.GetProperty(TableRateLimitCounterStore.CountColumn).GetInt32().ShouldBe(5);
        body.TryGetProperty(TableRateLimitCounterStore.PurgeAfterColumn, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.PreconditionFailed, "UpdateConditionNotSatisfied")]
    [InlineData(HttpStatusCode.NotFound, "ResourceNotFound")]
    public async Task A_write_the_row_moved_on_from_is_a_false_rather_than_a_throw(
        HttpStatusCode status,
        string code)
    {
        // 412: another replica wrote first. 404: the sweep took the row between the read and the
        // write. Both mean "read it again" to the retry loop, and a throw from either would fail the
        // limiter open on an ordinary race.
        using var harness = Harness.Answering(_ => StubTableTransport.Failure(status, code));

        (await harness.Store.TryUpdateAsync(Partition, HourRow, 5, ETag, default)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_storage_failure_that_is_not_a_lost_race_still_reaches_the_caller()
    {
        // The exception filter on TryUpdateAsync is two statuses wide and must stay that way: the
        // limiter's own catch turns RequestFailedException into "allow the request and warn", which
        // is the FS-16 §8.1 fail-open path. A store that swallowed a 503 as "lost the race" would
        // burn the retry budget instead and then allow the request through the exhaustion path,
        // which logs a different warning and means a different thing to an operator.
        using var harness = Harness.Answering(
            _ => StubTableTransport.Failure(HttpStatusCode.ServiceUnavailable, "ServerBusy"));

        RequestFailedException failure = await Should.ThrowAsync<RequestFailedException>(
            () => harness.Store.TryUpdateAsync(Partition, HourRow, 5, ETag, default));

        failure.Status.ShouldBe(503);
    }

    [Fact]
    public async Task The_sweep_filters_on_the_server_and_reads_back_only_the_two_key_columns()
    {
        using var harness = Harness.Answering(request => request.Method == "GET"
            ? StubTableTransport.Json(Page((Partition, "h-2026082013")))
            : StubTableTransport.NoContent());

        await harness.Store.PurgeAsync(At("2026-08-24T13:00:00Z"), default);

        RecordedTableRequest query = harness.Transport.EntityRequests[0];
        query.Method.ShouldBe("GET");

        // The column name is bare and the instant is an Edm.DateTime literal. Passing the name
        // through the SDK's escaper as well would emit "'purgeAfter' le datetime'…'", which
        // compares one string constant to another, is true for no row ever, and sweeps nothing for
        // the life of the deployment without failing once.
        query.Query("$filter").ShouldBe(
            $"{TableRateLimitCounterStore.PurgeAfterColumn} le datetime'2026-08-24T13:00:00Z'");

        // A row the sweep does not read is a row it cannot leak, and the counts are none of its
        // business (FS-16 §8.2).
        query.Query("$select").ShouldBe("PartitionKey,RowKey");
    }

    [Fact]
    public async Task The_sweep_deletes_unconditionally_and_takes_every_row_the_query_returned()
    {
        using var harness = Harness.Answering(request => request.Method == "GET"
            ? StubTableTransport.Json(Page(
                (Partition, "h-2026082013"),
                (Partition, "d-20260820"),
                ("other", "h-2026082014")))
            : StubTableTransport.NoContent());

        (await harness.Store.PurgeAsync(At("2026-08-24T13:00:00Z"), default)).ShouldBe(3);

        IReadOnlyList<RecordedTableRequest> deletes =
            [.. harness.Transport.EntityRequests.Where(request => request.Method == "DELETE")];

        deletes.Count.ShouldBe(3);

        // ETag.All. The row is two days past the window it counts, so nothing is incrementing it,
        // and a conditional delete would add a retry path for a race that cannot happen.
        deletes.ShouldAllBe(request => request.Header("If-Match") == "*");
        deletes[0].Uri.AbsolutePath.ShouldContain("RowKey='h-2026082013'");
    }

    [Fact]
    public async Task A_row_another_replica_swept_first_does_not_stop_the_sweep()
    {
        // Every replica sweeps the whole table, deliberately, so losing a delete is the normal case
        // rather than an error — and the rows after it must still be taken.
        //
        // The RETURN VALUE is deliberately not asserted. Azure.Data.Tables answers a 404 delete by
        // returning the 404 response rather than by throwing, so PurgeAsync's `catch … when (Status
        // == 404)` never runs and the row is counted as deleted anyway. That is a log-accuracy
        // nuance rather than a retention one — the row is gone either way — and it is filed rather
        // than pinned here, because pinning the count would make the over-count the contract.
        using var harness = Harness.Answering(request => request.Method switch
        {
            "GET" => StubTableTransport.Json(Page(
                (Partition, "h-2026082013"),
                (Partition, "d-20260820"))),
            "DELETE" when request.Uri.AbsolutePath.Contains("h-2026082013", StringComparison.Ordinal) =>
                StubTableTransport.Failure(HttpStatusCode.NotFound, "ResourceNotFound"),
            _ => StubTableTransport.NoContent(),
        });

        await Should.NotThrowAsync(() => harness.Store.PurgeAsync(At("2026-08-24T13:00:00Z"), default));

        harness.Transport.EntityRequests.Count(request => request.Method == "DELETE").ShouldBe(2);
    }

    [Fact]
    public async Task The_table_is_created_once_however_many_calls_the_store_serves()
    {
        using var harness = Harness.Answering(request => request.Method == "GET"
            ? StubTableTransport.Failure(HttpStatusCode.NotFound, "ResourceNotFound")
            : StubTableTransport.NoContent());

        await harness.Store.ReadAsync(Partition, HourRow, default);
        await harness.Store.ReadAsync(Partition, HourRow, default);
        await harness.Store.TryCreateAsync(Partition, HourRow, PurgeAt, default);

        // Create-on-first-use, once — not once per request. The ops Bicep provisions the table, so
        // this is normally a no-op, and paying for it on every read would double the round trips of
        // the path FS-16 §8.2 puts in front of every conversion.
        harness.Transport.TableCreateRequests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_failed_create_is_not_remembered()
    {
        // One transient 503 while the table is being created must not take the limiter out for the
        // life of the process — the cached task is dropped when it faults, so the next caller tries
        // again. Without that reset every later request would be answered from a faulted task and
        // the limiter would fail open until the replica was restarted.
        int creates = 0;
        using var harness = Harness.Answering(
            _ => StubTableTransport.Json(Row(count: 2)),
            _ => ++creates == 1
                ? StubTableTransport.Failure(HttpStatusCode.ServiceUnavailable, "ServerBusy")
                : StubTableTransport.NoContent());

        await Should.ThrowAsync<RequestFailedException>(
            () => harness.Store.ReadAsync(Partition, HourRow, default));

        RateLimitCounter? counter = await harness.Store.ReadAsync(Partition, HourRow, default);

        counter.ShouldNotBeNull();
        counter.Value.Count.ShouldBe(2);
        harness.Transport.TableCreateRequests.Count.ShouldBe(2);
    }

    private static DateTimeOffset At(string instant) =>
        DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    /// <summary>A JSON string literal, quotes and all, escaped as JSON requires.</summary>
    /// <remarks>
    /// The ETag this suite uses is a weak validator and carries double quotes of its own, which are
    /// the SDK's own rendering rather than a curiosity — interpolating it raw produces a body that
    /// is not JSON at all.
    /// </remarks>
    private static string Quoted(string value) => JsonSerializer.Serialize(value);

    private static string Row(int count) =>
        $$"""{"PartitionKey":"{{Partition}}","RowKey":"{{HourRow}}","{{TableRateLimitCounterStore.CountColumn}}":{{count}},"odata.etag":{{Quoted(ETag)}}}""";

    private static string Page(params (string Partition, string Row)[] rows) =>
        $$"""{"value":[{{string.Join(",", rows.Select(row =>
            $$"""{"PartitionKey":"{{row.Partition}}","RowKey":"{{row.Row}}"}"""))}}]}""";

    private static JsonElement Body(RecordedTableRequest request) =>
        JsonDocument.Parse(request.Body).RootElement.Clone();

    /// <summary>The adapter, its stubbed wire, and the client that owns the handler.</summary>
    private sealed class Harness : IDisposable
    {
        private readonly HttpClient _client;
        private readonly StubTableTransport _transport;

        private Harness(TableRateLimitCounterStore store, StubTableTransport transport, HttpClient client)
        {
            Store = store;
            _transport = transport;
            _client = client;
        }

        internal TableRateLimitCounterStore Store { get; }

        internal StubTableTransport Transport => _transport;

        /// <summary>Binds the adapter to a wire that answers entity requests with
        /// <paramref name="respond"/>.</summary>
        /// <param name="respond">Answers the entity requests — the ones a test is about.</param>
        /// <param name="respondToTableCreate">
        /// Answers the adapter's one-off <c>CreateIfNotExists</c>. Succeeds by default, so a test
        /// describes only the requests it made: the create is the adapter's own housekeeping, and a
        /// suite in which every responder had to remember it would be a suite where forgetting
        /// produced a failure about the wrong thing.
        /// </param>
        /// <returns>The harness.</returns>
        internal static Harness Answering(
            Func<RecordedTableRequest, HttpResponseMessage> respond,
            Func<RecordedTableRequest, HttpResponseMessage>? respondToTableCreate = null)
        {
            var transport = new StubTableTransport(request =>
                request.Uri.AbsolutePath.EndsWith("/Tables", StringComparison.Ordinal)
                    ? (respondToTableCreate ?? (_ => StubTableTransport.NoContent()))(request)
                    : respond(request));

            var client = new HttpClient(transport);
            var options = new TableClientOptions { Transport = new HttpClientTransport(client) };

            // See the type's remarks: the harness's policy, not the adapter's.
            options.Retry.MaxRetries = 0;

            var service = new TableServiceClient(
                new Uri("https://rendlio.table.core.windows.net", UriKind.Absolute),
                new TableSharedKeyCredential("rendlio", Convert.ToBase64String("not-a-key"u8.ToArray())),
                options);

            return new Harness(
                new TableRateLimitCounterStore(service, PlaygroundSettings.DefaultRateLimitsTable),
                transport,
                client);
        }

        public void Dispose()
        {
            _client.Dispose();
            _transport.Dispose();
        }
    }
}
