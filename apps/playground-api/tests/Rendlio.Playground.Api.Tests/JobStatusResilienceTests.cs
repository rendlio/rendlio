using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// What the FS-16 §3.2 status route answers when the machinery underneath it fails: a container it
/// cannot reach, a signer it cannot use, a job record it cannot read, and half an adapter.
/// </summary>
/// <remarks>
/// <para>Every case here shares one property, and it is the one worth pinning: none of them is a
/// <c>404</c>. <see cref="IJobStore"/> says so in as many words — "an exception is reserved for a
/// container that could not be reached, which is a 500 and not a 404" — and the direction is what
/// matters. A 404 says the job is gone, and §3.2 makes that answer indistinguishable from expiry, so
/// an island that believed it would stop polling a conversion that is still running and tell a
/// visitor its results had expired. A 500 is the one answer that is true when this service has not
/// managed to look.</para>
/// <para>Separate from <see cref="JobStatusEndpointTests"/>, which is the three cases FS-16 states.
/// These are the ones it does not: the answer is a property of this service rather than of the job.
/// </para>
/// </remarks>
public sealed class JobStatusResilienceTests
{
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    private static readonly DateTimeOffset Now = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("status")]
    [InlineData("upload")]
    public async Task A_container_this_service_cannot_reach_is_a_500_and_never_a_404(string failingRead)
    {
        // Both reads, because they fail at different points in the resolution: the record read is
        // the first thing the resolver does, and the upload read happens only on the path that is
        // deciding between `queued` and "no such job" — which is precisely where a swallowed
        // failure would become a fabricated 404.
        //
        // The read is named by a string rather than by the port type: IJobStore is internal, and an
        // internal type cannot be a parameter of the public method xUnit needs to discover.
        await using PlaygroundServer server = await PlaygroundServer.StartWithJobsAsync(
            new UnreachableStore(failsStatusRead: failingRead == "status"),
            new RecordingSasMinter(),
            new StubTimeProvider(Now));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError, failingRead);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("error");

        // And it says nothing about what failed. The exception message is the adapter's, and an
        // adapter's message names an account, a container and a blob path.
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("unreachable", Case.Insensitive);
    }

    [Fact]
    public async Task A_signer_that_cannot_mint_is_a_500_carrying_no_half_built_body()
    {
        // A `done` response is composed of several mints. If one fails after another has succeeded,
        // the answer must be the envelope and not a partial body — a `status: done` with some of its
        // URLs missing would read to the island as a diagnose job (reportUrl only), or as a convert
        // job whose thumbnails the visitor simply does not get.
        await using PlaygroundServer server = await PlaygroundServer.StartWithJobsAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """{"status":"done","mode":"convert","thumbnails":2}"""),
            new UnsignableMinter(),
            new StubTimeProvider(Now));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);
        string json = await response.Content.ReadAsStringAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        Members(body).ShouldBe(["error"]);

        foreach (string member in new[] { "status", "resultUrl", "reportUrl", "thumbnails" })
        {
            json.ShouldNotContain(member, Case.Insensitive);
        }
    }

    [Theory]
    [InlineData("\uFEFF{\"status\":\"done\"}")]
    [InlineData("")]
    [InlineData("{\"status\":\"do")]
    public async Task A_job_record_this_service_cannot_read_is_a_500_whatever_made_it_unreadable(string record)
    {
        // Three ways a worker can leave behind a record this API cannot parse, and the first is the
        // one worth naming: a leading UTF-8 BOM. `JsonSerializer.Deserialize` over bytes does not
        // skip one — it reports 0xEF as an invalid start of a value — so a worker writing
        // `status.json` through an encoder configured to emit a preamble would turn every finished
        // job into a 500. The zero-length blob is the same class: a blob created and never written.
        //
        // The answer below is the right one — loud, and never a lie about the job's existence — and
        // this test is what keeps it that way while the worker (B2-04/05) is written against the
        // README's status.json table. What that table does not yet say is "no BOM"; that is a
        // documentation follow-up, not a change to the answer here.
        await using PlaygroundServer server = await PlaygroundServer.StartWithJobsAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, record),
            new RecordingSasMinter(),
            new StubTimeProvider(Now));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("error");
    }

    [Theory]
    [InlineData("store")]
    [InlineData("minter")]
    public async Task Half_a_storage_adapter_is_no_adapter(string registered)
    {
        // The route needs both ports and checks both. One of the two registered is what a
        // half-finished adapter work item looks like from inside this host, and any answer other
        // than 501 would be either a fabricated 404 or a `done` body with no URLs in it.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            configureRoutes: null,
            services =>
            {
                if (registered == "store")
                {
                    services.AddSingleton<IJobStore>(
                        new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"done"}"""));
                }
                else
                {
                    services.AddSingleton<IArtefactSasMinter>(new RecordingSasMinter());
                }
            });

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented, registered);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("not_implemented");
    }

    [Fact]
    public async Task The_501_is_not_something_a_shared_cache_may_keep()
    {
        // The header is set before the port check, and this is what that ordering buys. FS-16 §1
        // puts this service behind Cloudflare: a cached 501 would keep the status route dead for
        // every visitor holding that URL after the adapter is deployed, and the deploy that fixed it
        // would look as though it had not.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task A_cancelled_poll_abandons_the_reads_rather_than_answering_404()
    {
        // The token is the request's, so this is what a visitor closing the tab looks like from
        // inside the resolver. The failure mode being pinned is a future `catch` around the reads:
        // swallowing the cancellation would fall through to the "no record, no upload" branch and
        // return null, which the route serves as `404 not_found` — a job that exists, reported gone,
        // because the caller went away.
        InMemoryJobStore store = new InMemoryJobStore().WithUpload(JobIdentifier);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => JobStatusResolver.ResolveAsync(
                JobIdentifier,
                store,
                new RecordingSasMinter(),
                NullLogger.Instance,
                Now,
                cancelled.Token));

        // Abandoned at the first read rather than carried on from: the upload read is the one that
        // would have produced the wrong answer.
        store.UploadReads.ShouldBe(0);
    }

    [Fact]
    public async Task A_record_at_the_thumbnail_bound_is_served_rather_than_refused()
    {
        // The guard is `> MaxThumbnails`, so the bound itself is a real job and has to be answered
        // as one. JobStatusDocumentTests pins the refusal at 513; without this the pair would be
        // one-sided, and an off-by-one tightened to `>=` would fail nothing.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await PlaygroundServer.StartWithJobsAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                $$"""{"status":"done","thumbnails":{{JobStatusDocument.MaxThumbnails}}}"""),
            minter,
            new StubTimeProvider(Now));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("thumbnails").GetArrayLength()
            .ShouldBe(JobStatusDocument.MaxThumbnails);

        // The PDF, the report, and one per page — and the last name carries the count itself, not
        // the count minus one, because FS-16 §3.2 spells the first one `thumb-1.png`.
        minter.Grants.Count.ShouldBe(JobStatusDocument.MaxThumbnails + 2);
        minter.Grants[^1].BlobName.ShouldBe(
            JobBlobs.Thumbnail(JobIdentifier, JobStatusDocument.MaxThumbnails));
    }

    private static Task<HttpResponseMessage> GetAsync(PlaygroundServer server, string jobId) =>
        server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + jobId, UriKind.Relative));

    private static string[] Members(JsonDocument body) =>
        [.. body.RootElement.EnumerateObject().Select(property => property.Name)];

    /// <summary>
    /// A store whose container cannot be reached — the case <see cref="IJobStore"/> reserves an
    /// exception for, as opposed to the absent blob it answers with <see langword="null"/>.
    /// </summary>
    private sealed class UnreachableStore : IJobStore
    {
        private readonly bool _failsStatusRead;

        internal UnreachableStore(bool failsStatusRead)
        {
            _failsStatusRead = failsStatusRead;
        }

        public ValueTask<byte[]?> ReadStatusAsync(string jobId, CancellationToken cancellationToken) =>
            _failsStatusRead
                ? throw new IOException("the results container is unreachable")
                : ValueTask.FromResult<byte[]?>(null);

        public ValueTask<bool> UploadExistsAsync(string jobId, CancellationToken cancellationToken) =>
            throw new IOException("the uploads container is unreachable");
    }

    /// <summary>A minter the storage account will not issue a delegation key to.</summary>
    /// <remarks>
    /// It fails on the SECOND call rather than the first: what is under test is a response that was
    /// half built when the failure arrived, which a minter refusing everything would never produce.
    /// </remarks>
    private sealed class UnsignableMinter : IArtefactSasMinter
    {
        private int _minted;

        public ValueTask<Uri> MintReadOnlyAsync(ArtefactGrant grant, CancellationToken cancellationToken)
        {
            if (_minted++ > 0)
            {
                throw new IOException("no user delegation key");
            }

            return ValueTask.FromResult(
                new Uri("https://stub.invalid/" + grant.BlobName, UriKind.Absolute));
        }
    }
}
