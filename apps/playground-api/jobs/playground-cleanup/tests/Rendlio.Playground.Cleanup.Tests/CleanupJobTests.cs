using System.Globalization;
using System.Net;
using System.Net.Sockets;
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
/// <para><b>The real container names, unlike the rest of the suite.</b>
/// <see cref="BlobTtlCleanerTests"/> takes its isolation from a scratch prefix, which is right for
/// the rows that establish the TTL semantics — but the container names are themselves a contract
/// (<see cref="PlaygroundContainers"/>), and a suite that only ever swept prefixed copies could
/// pass against names production never uses. So this row drives
/// <see cref="CleanupJob.RunAsync"/> over <c>uploads</c>, <c>results</c>, <c>samples</c> and
/// <c>corpus-inbox</c> as they are, and takes its isolation from the blob names instead: a GUID job
/// id, exactly as FS-16 §6 lays the containers out.</para>
/// <para><b>It creates containers and never deletes one.</b> An unprefixed container may be holding
/// a blob a developer's own local playground put there a minute ago; the never-swept blobs this row
/// writes are removed one by one at the end. The swept ones it does not clean up after, because the
/// job did — that is the assertion.</para>
/// </remarks>
[Collection(StorageSuite.Name)]
public sealed class CleanupJobTests
{
    [AzuriteFact]
    public async Task The_job_sweeps_the_two_FS16_containers_leaves_the_others_and_is_idempotent()
    {
        string jobId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        BlobServiceClient service = Azurite.Service();

        BlobContainerClient uploads = await EnsureAsync(service, PlaygroundContainers.Uploads);
        BlobContainerClient results = await EnsureAsync(service, PlaygroundContainers.Results);
        BlobContainerClient samples = await EnsureAsync(service, PlaygroundContainers.Samples);
        BlobContainerClient inbox = await EnsureAsync(service, PlaygroundContainers.CorpusInbox);

        string upload = jobId + "/input.xlsx";
        string result = jobId + "/result.pdf";
        string sample = jobId + "-thumbnail.png";
        string inboxed = jobId + ".xlsx";

        DateTimeOffset written = await ScratchStorage.WriteAsync(uploads, upload);
        await ScratchStorage.WriteAsync(results, result);
        await ScratchStorage.WriteAsync(samples, sample);
        await ScratchStorage.WriteAsync(inbox, inboxed);

        try
        {
            using StringWriter log = new();
            int exit = await RunAsync(log, written.AddMinutes(61));

            exit.ShouldBe(CleanupJob.Success);

            // FS-16 §13: "Blobs aged > 60 min | cleanup job deletes; subsequent GET -> 404."
            (await uploads.GetBlobClient(upload).ExistsAsync()).Value.ShouldBeFalse();
            (await results.GetBlobClient(result).ExistsAsync()).Value.ShouldBeFalse();

            // FAMILY-CONTRACTS: neither of these is the TTL's business, whatever their age.
            (await samples.GetBlobClient(sample).ExistsAsync()).Value.ShouldBeTrue();
            (await inbox.GetBlobClient(inboxed).ExistsAsync()).Value.ShouldBeTrue();

            string reported = log.ToString();
            reported.ShouldContain(PlaygroundContainers.Uploads, Case.Sensitive);
            reported.ShouldContain(PlaygroundContainers.Results, Case.Sensitive);
            reported.ShouldNotContain(PlaygroundContainers.Samples, Case.Sensitive);
            reported.ShouldContain(CleanupMetrics.DeletedBlobsTotal, Case.Sensitive);

            // The lane's hard rule, asserted rather than intended: a blob name begins with a job
            // id, which identifies a caller's upload, so nothing content-derived may reach the log.
            reported.ShouldNotContain(jobId, Case.Sensitive);

            // Idempotence, through the job rather than through the cleaner: the same run again,
            // same clock, deletes nothing and still exits 0.
            using StringWriter second = new();
            (await RunAsync(second, written.AddMinutes(61))).ShouldBe(CleanupJob.Success);
            second.ToString().ShouldContain("done deleted=0", Case.Sensitive);
        }
        finally
        {
            // Only this row's own blobs, and never a container: see the class remarks.
            await samples.DeleteBlobIfExistsAsync(sample);
            await inbox.DeleteBlobIfExistsAsync(inboxed);
        }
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
        // The connection string is the one setting the settings reader cannot check by looking at
        // it: parsing it is the SDK's constructor. All three shapes below were measured against
        // Azure.Storage.Blobs 12.29.1 — the first two throw FormatException ("No valid combination
        // of account information found"), the third ArgumentNullException — and the first of them
        // is the ordinary developer typo, `UseDevelopmentStorage=ture`, which is the whole of the
        // documented local loop. None of them is a storage failure: nothing was sent.
        //
        // The third carries a key-shaped value, because what the refusal must NOT do is repeat it.
        const string KeyShaped = "nOtaRealAccountKeyJustSomethingKeyShaped";

        foreach (string malformed in new[]
        {
            "UseDevelopmentStorage=ture",
            "DefaultEndpointsProtocol=https;AccountName=playstore",
            "AccountName=;AccountKey=" + KeyShaped,
        })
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
            reported.ShouldNotContain(KeyShaped, Case.Sensitive);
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
        // refused immediately and on either platform.
        //
        // NOT `UseDevelopmentStorage=true;DevelopmentStorageProxyUri=…:<port>`, which looks like it
        // would do this and does not: measured, the SDK takes the host out of that URI and puts
        // Azurite's own 10000 back, so on a developer's machine the row would quietly sweep the
        // real emulator and pass with exit 0. An explicit BlobEndpoint is the only form that
        // carries a port. The signature is deliberate nonsense — no request gets far enough to be
        // signed, and a real key has no business in a repository.
        //
        // What is pinned is the mapping: a storage failure is exit 1, and it is reported without
        // the SDK's message, which is free to carry request detail.
        using StringWriter log = new();

        int exit = await CleanupJob.RunAsync(
            Environment(connection: ClosedEndpointConnection()),
            new UnusableCredential(),
            TimeProvider.System,
            log);

        exit.ShouldBe(CleanupJob.StorageFailure);
        log.ToString().ShouldContain("playground-cleanup: storage", Case.Sensitive);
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

    private static Task<int> RunAsync(TextWriter log, DateTimeOffset now) =>
        CleanupJob.RunAsync(
            Environment(connection: Azurite.ConnectionString),
            new UnusableCredential(),
            new StubTimeProvider(now),
            log);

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

    /// <summary>
    /// A connection string pointing at a loopback port nothing is listening on.
    /// </summary>
    /// <remarks>
    /// The port comes from binding a socket to port 0 and closing it, so it is one the OS considered
    /// free a moment ago rather than one this file guessed.
    /// </remarks>
    private static string ClosedEndpointConnection()
    {
        int port;
        using (Socket probe = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
        {
            probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            port = ((IPEndPoint)probe.LocalEndPoint!).Port;
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"BlobEndpoint=http://127.0.0.1:{port}/devstoreaccount1;SharedAccessSignature=sv=2025-05-05&ss=b&srt=o&sp=d&sig=notasignature");
    }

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
