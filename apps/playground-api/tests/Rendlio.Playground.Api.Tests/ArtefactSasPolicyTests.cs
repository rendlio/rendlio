using System.Net;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The SAS policy: read-only, one blob, one hour, minted per GET — asserted on what the endpoint
/// asks for rather than on what a signer produces.
/// </summary>
/// <remarks>
/// <para><b>Why the grants and not the signature.</b> This is the ENDPOINT's half of the policy —
/// the grants it hands the signer: which container, which single blob, and until when. The signer's
/// own half, the query string it then produces, is <see cref="UserDelegationSasTests"/>. Neither
/// reaches whether Azure accepts the signature, and the emulator cannot stand in for that: Azurite
/// implements <c>getUserDelegationKey</c> — measured against 3.36.0, whose handler decodes an
/// <c>oid</c> and a <c>tid</c> out of the bearer token — but only in OAuth mode, which it serves
/// over HTTPS against a real token. The staging leg (B2-18/B2-20) is what proves a signature.</para>
/// <para><b>Read-only is structural, not asserted.</b> <see cref="ArtefactGrant"/> has no permission
/// member and <see cref="IArtefactSasMinter"/> has one method, <c>MintReadOnlyAsync</c>. There is no
/// value this endpoint could pass that would ask for write or delete on a container that also holds
/// another visitor's workbook, so the test for it is the compiler.</para>
/// </remarks>
public sealed class ArtefactSasPolicyTests
{
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    private static readonly DateTimeOffset Now = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_lifetime_is_the_one_hour_fs16_fixes()
    {
        // FS-16 §3.2: "expiry now+1h". FAMILY-CONTRACTS states the same thing as a promise to the
        // visitor: "result links die at 1h TTL by design".
        JobStatusResolver.SasLifetime.ShouldBe(TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task Every_url_in_a_done_response_expires_exactly_one_hour_after_that_get()
    {
        // play-happy-basic, "SAS expiry ≈ 1h". Asserted as an equality rather than a tolerance —
        // the clock is the suite's, so a test that allowed a few seconds of slop would pass just as
        // happily on fifty-nine minutes.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            """{"status":"done","mode":"convert","thumbnails":2}""", minter);

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        minter.Grants.Count.ShouldBe(4);
        minter.Grants.Select(grant => grant.ExpiresAt).ShouldAllBe(expiry => expiry == Now.AddHours(1));
    }

    [Fact]
    public async Task One_get_mints_one_expiry_for_the_whole_response()
    {
        // A caller holding three links should not find that they die a few milliseconds apart.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            """{"status":"done","thumbnails":3}""", minter);

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        minter.Grants.Select(grant => grant.ExpiresAt).Distinct().Count().ShouldBe(1);
    }

    [Fact]
    public async Task A_second_poll_mints_again_from_the_clock_it_finds()
    {
        // "minted per GET call" — the hour belongs to the link the caller is holding, not to the
        // job. A cached URL would hand the second caller the first one's remaining minutes.
        var clock = new StubTimeProvider(Now);
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await PlaygroundServer.StartWithJobsAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"done","thumbnails":0}"""),
            minter,
            clock);

        using (HttpResponseMessage first = await GetAsync(server))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        clock.Set(Now.AddMinutes(30));

        using (HttpResponseMessage second = await GetAsync(server))
        {
            second.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        minter.Grants.Count.ShouldBe(4);
        minter.Grants.Take(2).ShouldAllBe(grant => grant.ExpiresAt == Now.AddHours(1));
        minter.Grants.Skip(2).ShouldAllBe(grant => grant.ExpiresAt == Now.AddMinutes(90));
    }

    [Fact]
    public async Task Every_grant_names_one_blob_in_the_results_container()
    {
        // Per blob, never a prefix and never the container: a container-scoped SAS would reach every
        // other visitor's output, and the results container is shared.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            """{"status":"done","thumbnails":2}""", minter);

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        minter.Grants.Select(grant => grant.BlobName).ShouldBe(
        [
            JobBlobs.Report(JobIdentifier),
            JobBlobs.Result(JobIdentifier),
            JobBlobs.Thumbnail(JobIdentifier, 1),
            JobBlobs.Thumbnail(JobIdentifier, 2),
        ]);

        foreach (ArtefactGrant grant in minter.Grants)
        {
            grant.Container.ShouldBe(JobBlobs.ResultsContainer);
            grant.BlobName.ShouldStartWith(JobIdentifier + "/");
            grant.BlobName.ShouldNotEndWith("/");
        }
    }

    [Fact]
    public async Task No_grant_ever_names_the_uploads_container()
    {
        // The uploads container holds a caller's own workbook and FS-16 §3.2 hands out no link to
        // it. Nothing this endpoint mints may reach it, whatever the job record says.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            """{"status":"done","mode":"convert","thumbnails":3}""", minter);

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        minter.Grants.ShouldAllBe(grant => grant.Container != JobBlobs.UploadsContainer);
        minter.Grants.ShouldAllBe(grant => !grant.BlobName.EndsWith(JobBlobs.UploadBlobName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Thumbnails_are_minted_one_per_page_from_one_upwards()
    {
        // FS-16 §3.2 spells the first one `thumb-1.png`, so the count in the job record is a page
        // count and the names are 1-based.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            """{"status":"done","thumbnails":3}""", minter);

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        minter.Grants
            .Select(grant => grant.BlobName)
            .Where(name => name.Contains("thumb-", StringComparison.Ordinal))
            .ShouldBe(
            [
                JobIdentifier + "/thumb-1.png",
                JobIdentifier + "/thumb-2.png",
                JobIdentifier + "/thumb-3.png",
            ]);
    }

    [Theory]
    [InlineData("""{"status":"queued"}""")]
    [InlineData("""{"status":"running"}""")]
    [InlineData("""{"status":"failed","errorCode":"timeout"}""")]
    public async Task Nothing_is_minted_for_a_job_that_is_not_done(string record)
    {
        // §3.2: the three URL members are "present only when done". Minting for a job that has not
        // finished would hand out a live grant on a blob that does not exist yet — and would still
        // be a live grant when it did.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(record, minter);

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        minter.Grants.ShouldBeEmpty();
    }

    [Fact]
    public async Task Nothing_is_minted_for_a_job_that_does_not_exist()
    {
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await PlaygroundServer.StartWithJobsAsync(
            new InMemoryJobStore(), minter, new StubTimeProvider(Now));

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        minter.Grants.ShouldBeEmpty();
    }

    private static Task<PlaygroundServer> StartAsync(string record, RecordingSasMinter minter) =>
        PlaygroundServer.StartWithJobsAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, record),
            minter,
            new StubTimeProvider(Now));

    private static Task<HttpResponseMessage> GetAsync(PlaygroundServer server) =>
        server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + JobIdentifier, UriKind.Relative));
}
