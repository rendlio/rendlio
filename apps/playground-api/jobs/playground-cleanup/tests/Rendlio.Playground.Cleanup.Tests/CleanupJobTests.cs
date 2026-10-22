using System.Globalization;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// The job as the container runs it: the FS-16 §13 <c>play-ttl-cleanup</c> row end to end, plus the
/// exit codes an ACA Job schedule is read through.
/// </summary>
/// <remarks>
/// <para><b>The deleting drive runs over containers this suite owns; the real names are pinned
/// where pinning them deletes nothing.</b> The container names are themselves a contract
/// (<see cref="PlaygroundContainers"/>) and a suite that only ever swept prefixed copies could pass
/// against names production never uses — but a container-wide sweep on a clock past the TTL deletes
/// every blob in the container, and the blob NAMES never enter into that decision. Driven over the
/// real <c>uploads</c> and <c>results</c> it therefore empties whatever else is holding them: a
/// parallel test assembly in the same solution run, or a developer's own local playground. A GUID
/// job id isolates this row from a sequential reader and is no isolation at all from a sweep that
/// lists a container and deletes by age.</para>
/// <para>So the two questions are asked separately, and neither is weakened by the split.
/// <see cref="The_job_deletes_what_is_past_the_TTL_in_the_containers_it_is_given_and_is_idempotent"/>
/// watches the job actually delete, over <see cref="ScratchStorage"/> stand-ins it created and
/// disposes; <see cref="The_job_sweeps_the_two_FS16_containers_by_default_and_names_no_other"/>
/// drives the job with no container argument over the real names on a clock at the epoch, so the
/// default list is read from the job's own code and the threshold is older than any blob that could
/// exist. <c>PlaygroundContainerTests</c> holds the list itself and <c>EntryPointTests</c> holds
/// the deployed shape, both without deleting anything either.</para>
/// <para><b>It creates containers and never deletes one.</b> An unprefixed container may be holding
/// a blob a developer's own local playground put there a minute ago.</para>
/// </remarks>
[Collection(StorageSuite.Name)]
public sealed class CleanupJobTests
{
    private readonly ScratchStorage _storage;

    /// <summary>Creates the fixture-bound test class.</summary>
    /// <param name="storage">The shared scratch containers.</param>
    public CleanupJobTests(ScratchStorage storage)
    {
        _storage = storage;
    }

    [AzuriteFact]
    public async Task The_job_deletes_what_is_past_the_TTL_in_the_containers_it_is_given_and_is_idempotent()
    {
        string jobId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);

        // Stand-ins, named after the containers they stand in for so a leftover reads as one. The
        // two the job is GIVEN, and two it is not — which is what makes the survival assertions
        // below a statement about the list the job swept rather than about the TTL.
        BlobContainerClient uploads = await _storage.CreateAsync(PlaygroundContainers.Uploads);
        BlobContainerClient results = await _storage.CreateAsync(PlaygroundContainers.Results);
        BlobContainerClient samples = await _storage.CreateAsync(PlaygroundContainers.Samples);
        BlobContainerClient inbox = await _storage.CreateAsync(PlaygroundContainers.CorpusInbox);

        string upload = jobId + "/input.xlsx";
        string result = jobId + "/result.pdf";
        string sample = jobId + "-thumbnail.png";
        string inboxed = jobId + ".xlsx";

        DateTimeOffset written = await ScratchStorage.WriteAsync(uploads, upload);
        await ScratchStorage.WriteAsync(results, result);
        await ScratchStorage.WriteAsync(samples, sample);
        await ScratchStorage.WriteAsync(inbox, inboxed);

        using StringWriter log = new();
        int exit = await RunAsync(log, written.AddMinutes(61), [uploads.Name, results.Name]);

        exit.ShouldBe(CleanupJob.Success);

        // FS-16 §13: "Blobs aged > 60 min | cleanup job deletes; subsequent GET -> 404."
        (await uploads.GetBlobClient(upload).ExistsAsync()).Value.ShouldBeFalse();
        (await results.GetBlobClient(result).ExistsAsync()).Value.ShouldBeFalse();

        // FAMILY-CONTRACTS: neither of these is the TTL's business, whatever their age. Both are an
        // hour past it here, so what keeps them is that the job was not given their container.
        (await samples.GetBlobClient(sample).ExistsAsync()).Value.ShouldBeTrue();
        (await inbox.GetBlobClient(inboxed).ExistsAsync()).Value.ShouldBeTrue();

        string reported = log.ToString();
        reported.ShouldContain(uploads.Name + " considered=", Case.Sensitive);
        reported.ShouldContain(results.Name + " considered=", Case.Sensitive);
        reported.ShouldNotContain(samples.Name, Case.Sensitive);
        reported.ShouldContain(CleanupMetrics.DeletedBlobsTotal, Case.Sensitive);

        // The counts, not merely the containers: a sweep that reported on both and deleted neither
        // would satisfy every ShouldContain above.
        reported.ShouldContain("done deleted=2", Case.Sensitive);

        // The lane's hard rule, asserted rather than intended: a blob name begins with a job
        // id, which identifies a caller's upload, so nothing content-derived may reach the log.
        reported.ShouldNotContain(jobId, Case.Sensitive);

        // Idempotence, through the job rather than through the cleaner: the same run again,
        // same clock, deletes nothing and still exits 0. Sound here in a way it was not over the
        // real containers, where a blob any parallel writer added between the two runs made it
        // `deleted=1` and reddened this row for a reason that is not the cleanup job's.
        using StringWriter second = new();
        (await RunAsync(second, written.AddMinutes(61), [uploads.Name, results.Name]))
            .ShouldBe(CleanupJob.Success);
        second.ToString().ShouldContain("done deleted=0", Case.Sensitive);
    }

    [AzuriteFact]
    public async Task The_job_sweeps_the_two_FS16_containers_by_default_and_names_no_other()
    {
        // The container list read from the job's own code — no `sweep` argument — over the real
        // FS-16 §6 names. This is the half of the old row that needed them, and it is the half that
        // never needed to delete anything to make its point.
        //
        // The clock is the epoch, so the threshold is an hour before it: no blob in either container
        // can be older, whatever a developer's long-lived Azurite is holding, and the sweep is a
        // listing followed by nothing. A clock merely in the past would not do — it would still
        // delete anything that happened to be older than it.
        BlobServiceClient service = Azurite.Service();
        await EnsureAsync(service, PlaygroundContainers.Uploads);
        await EnsureAsync(service, PlaygroundContainers.Results);

        using StringWriter log = new();
        int exit = await RunAsync(log, DateTimeOffset.UnixEpoch);

        exit.ShouldBe(CleanupJob.Success);

        string reported = log.ToString();

        // `considered=` and not the bare name: a container that does not exist is reported
        // `uploads absent`, which would satisfy a ShouldContain the sweep had said nothing to earn.
        reported.ShouldContain(PlaygroundContainers.Uploads + " considered=", Case.Sensitive);
        reported.ShouldContain(PlaygroundContainers.Results + " considered=", Case.Sensitive);

        foreach (string spared in PlaygroundContainers.NeverSwept)
        {
            reported.ShouldNotContain(spared, Case.Sensitive);
        }

        reported.ShouldContain("done deleted=0", Case.Sensitive);
    }

    [Fact]
    public async Task A_malformed_ttl_stops_the_job_before_it_reaches_storage()
    {
        using StringWriter log = new();

        int exit = await CleanupJob.RunAsync(
            Environment(connection: Azurite.DevelopmentConnection, ttl: "an hour"),
            new UnusableCredential(),
            TimeProvider.System,
            log);

        exit.ShouldBe(CleanupJob.ConfigurationFailure);
        log.ToString().ShouldContain(CleanupSettings.TtlMinutesKey, Case.Sensitive);
    }

    [Fact]
    public async Task A_malformed_storage_connection_stops_the_job_before_it_reaches_storage()
    {
        // The three shapes, and the measurement behind each, are in NotCredentials — which is where
        // they have to live: they are the shapes this lane's credential scan hunts for, and that
        // file is the one exemption cut for them. What is pinned here is the mapping: a setting the
        // SDK's constructor cannot parse is exit 2 rather than an unhandled exception, and the
        // refusal names the key without repeating the value.
        foreach (string malformed in NotCredentials.Unparsable)
        {
            using StringWriter log = new();

            int exit = await CleanupJob.RunAsync(
                Environment(connection: malformed),
                new UnusableCredential(),
                TimeProvider.System,
                log);

            exit.ShouldBe(
                CleanupJob.ConfigurationFailure,
                $"'{malformed}' is a setting the job cannot start on, not a storage failure and not"
                + " an unhandled exception");

            string reported = log.ToString();
            reported.ShouldContain(CleanupSettings.StorageConnectionKey, Case.Sensitive);
            reported.ShouldNotContain(NotCredentials.KeyShapedValue, Case.Sensitive);
        }
    }

    [Fact]
    public async Task No_configured_storage_stops_the_job()
    {
        using StringWriter log = new();

        int exit = await CleanupJob.RunAsync(
            Environment(),
            new UnusableCredential(),
            TimeProvider.System,
            log);

        exit.ShouldBe(CleanupJob.ConfigurationFailure);
        log.ToString().ShouldContain(CleanupSettings.StorageAccountKey, Case.Sensitive);
    }

    [Fact]
    public async Task An_identity_that_cannot_get_a_token_exits_with_the_storage_code()
    {
        // The keyless shape, with a credential that refuses. No request leaves the process — the
        // bearer-token policy runs before the transport — so this row reaches no endpoint, real or
        // otherwise.
        using StringWriter log = new();

        int exit = await CleanupJob.RunAsync(
            Environment(account: "playgroundstore"),
            new UnusableCredential(),
            TimeProvider.System,
            log);

        exit.ShouldBe(CleanupJob.StorageFailure);
        log.ToString().ShouldContain("authentication failed", Case.Sensitive);
    }

    [Fact]
    public async Task A_storage_endpoint_that_does_not_answer_exits_with_the_storage_code()
    {
        // A loopback port the OS just handed out and nothing is listening on, so the connection is
        // refused immediately and on either platform. Why that shape and not a proxy URI is argued
        // where the string is built, in NotCredentials.
        //
        // What is pinned here is the mapping: a storage failure is exit 1, and it is reported
        // without the SDK's message, which is free to carry request detail.
        using StringWriter log = new();

        int exit = await CleanupJob.RunAsync(
            Environment(connection: NotCredentials.ClosedEndpointConnection()),
            new UnusableCredential(),
            TimeProvider.System,
            log);

        exit.ShouldBe(CleanupJob.StorageFailure);
        log.ToString().ShouldContain("playground-cleanup: storage", Case.Sensitive);
    }

    [Fact]
    public async Task A_cancelled_run_exits_zero_and_says_it_was_cancelled()
    {
        // SIGTERM is how Container Apps stops a job, and the exit code is the only thing the
        // schedule sees. The work item's rule is "non-zero only on storage errors", so a run cut
        // short has to be a 0 that reports itself rather than a failure — otherwise every ordinary
        // stop would page somebody. Needs no emulator: the sweep never reaches a request.
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();
        using StringWriter log = new();

        int exit = await CleanupJob.RunAsync(
            Environment(connection: Azurite.DevelopmentConnection),
            new UnusableCredential(),
            new StubTimeProvider(DateTimeOffset.UnixEpoch.AddYears(56)),
            log,
            cancellationToken: cancellation.Token);

        exit.ShouldBe(CleanupJob.Success);

        string reported = log.ToString();
        reported.ShouldContain("cancelled=yes", Case.Sensitive);
        reported.ShouldContain("done deleted=0", Case.Sensitive);
    }

    [Fact]
    public async Task Every_argument_is_required()
    {
        await Should.ThrowAsync<ArgumentNullException>(
            async () => await CleanupJob.RunAsync(null!, new UnusableCredential(), TimeProvider.System, TextWriter.Null));
        await Should.ThrowAsync<ArgumentNullException>(
            async () => await CleanupJob.RunAsync(Environment(), null!, TimeProvider.System, TextWriter.Null));
        await Should.ThrowAsync<ArgumentNullException>(
            async () => await CleanupJob.RunAsync(Environment(), new UnusableCredential(), null!, TextWriter.Null));
        await Should.ThrowAsync<ArgumentNullException>(
            async () => await CleanupJob.RunAsync(Environment(), new UnusableCredential(), TimeProvider.System, null!));
    }

    /// <summary>Runs one sweep against the configured emulator.</summary>
    /// <param name="log">Where the job's own report goes.</param>
    /// <param name="now">The clock the TTL threshold is measured from.</param>
    /// <param name="sweep">
    /// Which containers, or <see langword="null"/> for the job's own list — which is the deployed
    /// shape and is what the default row asserts about.
    /// </param>
    /// <returns>The exit code.</returns>
    private static Task<int> RunAsync(
        TextWriter log,
        DateTimeOffset now,
        IReadOnlyList<string>? sweep = null) =>
        CleanupJob.RunAsync(
            Environment(connection: Azurite.ConnectionString),
            new UnusableCredential(),
            new StubTimeProvider(now),
            log,
            sweep);

    private static Func<string, string?> Environment(
        string? account = null,
        string? connection = null,
        string? ttl = null) =>
        key => key switch
        {
            CleanupSettings.StorageAccountKey => account,
            CleanupSettings.StorageConnectionKey => connection,
            CleanupSettings.TtlMinutesKey => ttl,
            _ => null,
        };

    private static async Task<BlobContainerClient> EnsureAsync(BlobServiceClient service, string name)
    {
        BlobContainerClient container = service.GetBlobContainerClient(name);
        await container.CreateIfNotExistsAsync(PublicAccessType.None);
        return container;
    }

    /// <summary>
    /// A credential that refuses to hand out a token.
    /// </summary>
    /// <remarks>
    /// It does two jobs. On the connection-string rows it proves a negative — the developer branch
    /// never authenticates, so a suite run can never reach a cloud endpoint with whatever identity
    /// the machine happens to carry. On the keyless row it is the failure itself, which is how the
    /// exit-1 mapping is pinned without a network.
    /// </remarks>
    private sealed class UnusableCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            throw new AuthenticationFailedException(
                "the cleanup suite runs against Azurite and must never authenticate to a cloud endpoint");

        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext,
            CancellationToken cancellationToken) =>
            throw new AuthenticationFailedException(
                "the cleanup suite runs against Azurite and must never authenticate to a cloud endpoint");
    }
}
