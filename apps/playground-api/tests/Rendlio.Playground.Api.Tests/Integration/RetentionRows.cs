using System.Net;
using System.Text.Json;
using Azure.Storage.Blobs;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Cleanup;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// FS-16 §13 <c>play-ttl-cleanup</c>: "Blobs aged &gt; 60 min | cleanup job deletes; subsequent GET →
/// 404".
/// </summary>
/// <remarks>
/// <para><b>Two services and one assertion.</b> The retention job deletes and the API answers; each
/// has its own suite, and neither can state the row on its own — a cleaner whose deletion left the
/// status route answering <c>done</c> over a missing document would pass both. So this row converts a
/// job for real, sweeps its blobs with the real <see cref="BlobTtlCleaner"/> on a clock an hour
/// later, and then asks the running API what it thinks.</para>
/// <para><b>The sweep is aimed at this row's own blobs and not at the containers.</b>
/// <see cref="BlobTtlCleaner.SweepAsync"/> lists a whole container, and the containers here are
/// shared with every other Azurite-backed class in this assembly — classes xUnit runs in PARALLEL
/// with this one — and, on a solution-wide run, with every other ASSEMBLY pointed at the same
/// emulator, which nothing serialises at all. A container-wide sweep on a clock an hour ahead would
/// delete their fixtures mid-test and turn this row into an intermittent failure somewhere else. So
/// this row uses the per-blob entry point, which also carries the whole of the concurrency argument:
/// the <c>If-Unmodified-Since</c> condition is on THAT method, not on the listing.</para>
/// <para><b>The cross-assembly half of that was measured rather than reasoned about, and it bit.</b>
/// <c>CleanupJobTests</c> drove the real <c>CleanupJob</c> over the real <c>uploads</c> and
/// <c>results</c> on a clock an hour ahead, which deletes every blob in both — this suite's included,
/// mid-row, three orders of magnitude into a window that spans a child-process conversion and a
/// sixty-second poll. The 404 the §3.2 route then answers is indistinguishable from an expired job.
/// That row now sweeps <c>ScratchStorage</c> stand-ins; the rule it broke is the one stated above,
/// and it holds across assemblies or it does not hold.</para>
/// <para><b>Unknown and expired are the same answer.</b> FS-16 §3.2: "also after TTL cleanup —
/// expiry looks identical to unknown". A job whose hour has passed must be indistinguishable from one
/// that never existed, so this row compares the two bodies rather than merely checking both are 404.
/// </para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.TtlCleanup)]
public sealed class PlayTtlCleanupTests(ServiceEmulator emulator)
{
    [ServiceFact]
    public async Task Play_ttl_cleanup_deletes_an_hour_old_job_and_the_next_get_is_404()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        using (JsonDocument done = await stack.AwaitTerminalAsync(jobId))
        {
            done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }

        // Before: the job is there and the route says so. Without this the 404 below would be
        // consistent with a job that never converted at all.
        (await ServiceEmulator.ExistsAsync(JobBlobs.ResultsContainer, JobBlobs.Status(jobId)))
            .ShouldBeTrue();

        int deleted = await SweepAsync(jobId);
        deleted.ShouldBeGreaterThanOrEqualTo(
            2,
            "at least the upload and the job record; a done job also has a document and a report");

        (await ServiceEmulator.ExistsAsync(JobBlobs.UploadsContainer, JobBlobs.Upload(jobId)))
            .ShouldBeFalse("§6: cleanup removes BOTH prefixes");
        (await ServiceEmulator.ExistsAsync(JobBlobs.ResultsContainer, JobBlobs.Status(jobId)))
            .ShouldBeFalse();

        (HttpStatusCode status, JsonDocument? body) = await stack.StatusAsync(jobId);
        using (body)
        {
            status.ShouldBe(HttpStatusCode.NotFound);
        }
    }

    [ServiceFact]
    public async Task Play_ttl_cleanup_an_expired_job_is_indistinguishable_from_one_that_never_existed()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        using (JsonDocument done = await stack.AwaitTerminalAsync(jobId))
        {
            done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }

        await SweepAsync(jobId);

        (HttpStatusCode expiredStatus, JsonDocument? expired) = await stack.StatusAsync(jobId);
        (HttpStatusCode unknownStatus, JsonDocument? unknown) = await stack.StatusAsync(
            ServiceEmulator.NewJobId());

        using (expired)
        using (unknown)
        {
            expiredStatus.ShouldBe(HttpStatusCode.NotFound);
            unknownStatus.ShouldBe(HttpStatusCode.NotFound);

            expired.ShouldNotBeNull();
            unknown.ShouldNotBeNull();
            expired.RootElement.ToString().ShouldBe(
                unknown.RootElement.ToString(),
                "§3.2: expiry looks identical to unknown, body included");
        }
    }

    [ServiceFact]
    public async Task Play_ttl_cleanup_leaves_a_job_that_is_not_yet_an_hour_old_alone()
    {
        // The retention window is a promise in both directions: a caller's link is supposed to work
        // for an hour. A cleaner that deleted on sight would satisfy every assertion above.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        using (JsonDocument done = await stack.AwaitTerminalAsync(jobId))
        {
            done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }

        // A clock that has NOT moved: everything this job wrote is younger than the TTL.
        int deleted = await SweepAsync(jobId, age: TimeSpan.Zero);
        deleted.ShouldBe(0);

        (HttpStatusCode status, JsonDocument? body) = await stack.StatusAsync(jobId);
        using (body)
        {
            status.ShouldBe(HttpStatusCode.OK);
            body.ShouldNotBeNull();
            body.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }
    }

    /// <summary>
    /// Runs the real per-blob deletion over one job's five FS-16 §6 blobs.
    /// </summary>
    /// <param name="jobId">The job to sweep.</param>
    /// <param name="age">How far past its write the clock has moved. An hour and a minute by default.</param>
    /// <returns>How many blobs the service actually deleted.</returns>
    private static async Task<int> SweepAsync(string jobId, TimeSpan? age = null)
    {
        using var metrics = new CleanupMetrics();

        // The suite's one client, not a fresh one. ROUND 1 [Low]: ServiceEmulator.Blobs()'s remarks
        // record why a per-call client is the practice to avoid here, and this file was the one
        // exception to it. The version the sweep speaks is unchanged, and that is now a CHECKED fact
        // rather than a coincidence of two constants that happen to agree — the cleanup job pins its
        // own and the API pins its own, and a bump to either alone would make this row assert about
        // a protocol the deployed job does not speak.
        BlobTtlCleaner.ServiceVersion.ShouldBe(
            (BlobClientOptions.ServiceVersion)BlobJobStore.ServiceVersion,
            "the retention job and the API pin the same Blob Storage API version; this row reads the "
            + "containers through the API's client and sweeps them with the job's code");

        BlobServiceClient service = ServiceEmulator.Blobs();
        var cleaner = new BlobTtlCleaner(service, TimeProvider.System, metrics);

        // The threshold the job would compute, from a clock that has moved past the TTL. Computed
        // through the job's own arithmetic rather than by hand: the one-second floor it applies is
        // the difference between deleting a blob and retaining it.
        DateTimeOffset threshold = BlobTtlCleaner.Threshold(
            DateTimeOffset.UtcNow + (age ?? TimeSpan.FromMinutes(CleanupSettings.DefaultTtlMinutes + 1)),
            TimeSpan.FromMinutes(CleanupSettings.DefaultTtlMinutes));

        (string Container, string Name)[] blobs =
        [
            (JobBlobs.UploadsContainer, JobBlobs.Upload(jobId)),
            (JobBlobs.ResultsContainer, JobBlobs.Status(jobId)),
            (JobBlobs.ResultsContainer, JobBlobs.Result(jobId)),
            (JobBlobs.ResultsContainer, JobBlobs.Report(jobId)),
            (JobBlobs.ResultsContainer, JobBlobs.Thumbnail(jobId, 1)),
        ];

        int deleted = 0;
        foreach ((string container, string name) in blobs)
        {
            BlobDisposition disposition = await cleaner.DeleteIfStillExpiredAsync(
                service.GetBlobContainerClient(container).GetBlobClient(name),
                threshold);

            if (disposition == BlobDisposition.Deleted)
            {
                deleted++;
            }
        }

        return deleted;
    }
}
