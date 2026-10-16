using System.Net;
using System.Text.Json;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// <c>GET /v1/conversions/{jobId}</c> end to end: the real host, the real route, the real
/// <see cref="BlobJobStore"/>, and blobs that are actually in a blob service.
/// </summary>
/// <remarks>
/// <para><see cref="JobStatusEndpointTests"/> already pins FS-16 §3.2's three cases against an
/// in-memory store. What this adds is the seam between them — that the resolution's "no record" and
/// "no upload" are the same absences a real container answers with, over the API version the store
/// pins, at the blob paths <see cref="JobBlobs"/> composes. Every one of those could be wrong while
/// every dictionary-backed test in this suite stayed green.</para>
/// <para><b>The minter is still the recording stub, and that is the honest boundary.</b> A
/// user-delegation SAS is signed with a key the account issues to an identity, and reaching Azurite
/// as a token holder means its OAuth mode — HTTPS, a certificate, and a bearer token carrying
/// <c>oid</c> and <c>tid</c>, which the lane's CI job does not stand up. So the reads are real here,
/// the signing policy is asserted without a network in <see cref="UserDelegationSasTests"/>, and a
/// real signature is the staging leg's to prove (B2-18/B2-20) — which is where B2-09 already routed
/// it.</para>
/// </remarks>
public sealed class JobStatusAzuriteTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    [AzuriteFact]
    public async Task A_finished_job_answers_the_done_body_from_blobs_that_are_really_there()
    {
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithUploadAsync(0x50, 0x4B);
        await job.WithRecordAsync("""{"status":"done","mode":"convert","thumbnails":2}""");

        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(job, minter);

        using HttpResponseMessage response = await GetAsync(server, job.JobId);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl?.NoStore.ShouldBeTrue();

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "resultUrl", "reportUrl", "thumbnails"]);
        body.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        body.RootElement.GetProperty("thumbnails").GetArrayLength().ShouldBe(2);

        // The grants are the ones the record described, so the record really was read out of the
        // container rather than defaulted past a swallowed failure.
        minter.Grants.Select(grant => grant.BlobName).ShouldBe(
        [
            JobBlobs.Report(job.JobId),
            JobBlobs.Result(job.JobId),
            JobBlobs.Thumbnail(job.JobId, 1),
            JobBlobs.Thumbnail(job.JobId, 2),
        ]);
        minter.Grants.ShouldAllBe(grant => grant.ExpiresAt == Now.AddHours(1));
    }

    [AzuriteFact]
    public async Task An_accepted_job_with_no_record_yet_is_queued()
    {
        // The row that makes the upload read matter at all, and the one a store answering `false`
        // for an unreachable container would turn into a 404 for a job that is still running.
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithUploadAsync(0x50, 0x4B);

        await using PlaygroundServer server = await StartAsync(job, new RecordingSasMinter());

        using HttpResponseMessage response = await GetAsync(server, job.JobId);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["status"]);
        body.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Queued);
    }

    [AzuriteFact]
    public async Task A_job_with_neither_blob_is_the_one_404_unknown_and_expired_share()
    {
        // Both prefixes absent is what a job that never existed looks like and what a job past its
        // hour looks like, and FS-16 §3.2 requires them to be the same answer.
        await using AzuriteJob job = await AzuriteJob.StartAsync();

        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(job, minter);

        using HttpResponseMessage response = await GetAsync(server, job.JobId);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        minter.Grants.ShouldBeEmpty();

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe(Errors.ApiErrors.NotFound);
    }

    [AzuriteFact]
    public async Task A_failed_job_is_a_successful_request_with_no_urls()
    {
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithRecordAsync("""{"status":"failed","errorCode":"resource_limit"}""");

        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(job, minter);

        using HttpResponseMessage response = await GetAsync(server, job.JobId);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        minter.Grants.ShouldBeEmpty();

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        body.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe(JobErrorCodes.ResourceLimit);
    }

    [AzuriteFact]
    public async Task A_record_the_worker_should_never_have_written_is_a_500_and_not_a_404()
    {
        // Read out of a real container, so this is the whole path: the bytes came back, the parse
        // refused them, and the answer is the envelope rather than "your job does not exist".
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithUploadAsync(0x50, 0x4B);
        await job.WithRecordAsync("""{"status":"almost-done"}""");

        await using PlaygroundServer server = await StartAsync(job, new RecordingSasMinter());

        using HttpResponseMessage response = await GetAsync(server, job.JobId);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe(Errors.ApiErrors.Unexpected);

        // And it says nothing about the record it could not read.
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("almost-done", Case.Insensitive);
    }

    private static Task<PlaygroundServer> StartAsync(AzuriteJob job, RecordingSasMinter minter) =>
        PlaygroundServer.StartWithJobsAsync(
            new BlobJobStore(job.Service),
            minter,
            new StubTimeProvider(Now));

    private static Task<HttpResponseMessage> GetAsync(PlaygroundServer server, string jobId) =>
        server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + jobId, UriKind.Relative));
}
