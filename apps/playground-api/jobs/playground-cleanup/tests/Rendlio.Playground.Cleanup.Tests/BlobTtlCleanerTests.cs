using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Storage.Blobs;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// The FS-16 §6 sweep, against a real emulator: what it deletes, what it leaves, and what it does
/// when somebody else touches a blob while it is working.
/// </summary>
/// <remarks>
/// <para>The blobs are real and their <c>LastModified</c> is the emulator's, so age is arranged by
/// moving the job's clock rather than by waiting: a blob written at <c>T</c> and swept with the
/// clock reading <c>T + 61 min</c> is the FS-16 §13 <c>play-ttl-cleanup</c> row's subject, and the
/// row costs milliseconds instead of an hour.</para>
/// <para>The clock is anchored on the <c>LastModified</c> the <em>service</em> stamped, not on this
/// machine's <c>UtcNow</c>: the comparison the job makes is against the service's value, so a
/// container host running a few seconds off would otherwise decide the outcome.</para>
/// </remarks>
[Collection(StorageSuite.Name)]
public sealed class BlobTtlCleanerTests : IDisposable
{
    private readonly ScratchStorage _storage;
    private readonly CleanupMetrics _metrics = new();

    /// <summary>Creates the fixture-bound test class.</summary>
    /// <param name="storage">The shared scratch containers.</param>
    public BlobTtlCleanerTests(ScratchStorage storage)
    {
        _storage = storage;
    }

    /// <inheritdoc />
    public void Dispose() => _metrics.Dispose();

    [AzuriteFact]
    public async Task A_blob_inside_the_ttl_window_survives_and_one_past_it_does_not()
    {
        // The two halves of the FS-16 §13 row, in one arrangement so the same sweep decides both:
        // 59 minutes survives, 61 minutes is deleted.
        BlobContainerClient container = await _storage.CreateAsync("ttl");
        DateTimeOffset written = await ScratchStorage.WriteAsync(container, "a/input.xlsx");
        await ScratchStorage.WriteAsync(container, "b/input.xlsx");

        CleanupOutcome inside = await SweepAsync(container.Name, written.AddMinutes(59));
        (await ScratchStorage.NamesAsync(container)).ShouldBe(["a/input.xlsx", "b/input.xlsx"]);
        inside.Deleted.ShouldBe(0);
        inside.Containers[0].RetainedYoung.ShouldBe(2);

        CleanupOutcome past = await SweepAsync(container.Name, written.AddMinutes(61));
        (await ScratchStorage.NamesAsync(container)).ShouldBeEmpty();
        past.Deleted.ShouldBe(2);
    }

    [AzuriteFact]
    public async Task A_deleted_blob_is_gone_from_the_service_and_not_merely_from_the_listing()
    {
        // FS-16 §13's "subsequent GET -> 404", asked of the blob itself: a listing that had gone
        // stale would satisfy the row above while leaving the workbook downloadable.
        BlobContainerClient container = await _storage.CreateAsync("gone");
        DateTimeOffset written = await ScratchStorage.WriteAsync(container, "job/input.xlsx");

        await SweepAsync(container.Name, written.AddMinutes(61));

        (await container.GetBlobClient("job/input.xlsx").ExistsAsync()).Value.ShouldBeFalse();
    }

    [AzuriteFact]
    public async Task A_blob_written_while_the_sweep_runs_is_left_alone()
    {
        // The ordinary concurrency case: a conversion writes into a container the job is sweeping.
        //
        // The threshold has to fall BETWEEN the two writes, and moving the clock an hour forward
        // cannot arrange that — from a clock at T+61min both blobs are an hour old, whichever order
        // they were written in. So the TTL is the real gap between them instead: with the clock at
        // the second write and the window exactly that gap, the threshold is the first write, which
        // is the same arrangement an hour apart would give if the suite were willing to wait one.
        BlobContainerClient container = await _storage.CreateAsync("concurrent");
        DateTimeOffset expired = await ScratchStorage.WriteAsync(container, "expired/input.xlsx");
        DateTimeOffset inFlight = await WriteUntilLaterSecondAsync(container, "in-flight/input.xlsx", expired);

        CleanupOutcome outcome = await SweepAsync(inFlight, inFlight - expired, container.Name);

        (await ScratchStorage.NamesAsync(container)).ShouldBe(["in-flight/input.xlsx"]);
        outcome.Deleted.ShouldBe(1);
        outcome.Containers[0].RetainedYoung.ShouldBe(1);
    }

    [AzuriteFact]
    public async Task A_write_between_the_listing_and_the_delete_makes_the_service_refuse_the_delete()
    {
        // The narrow case the conditional delete exists for, and the only one that cannot be
        // arranged through SweepAsync: the listing calls a blob expired, a conversion rewrites it,
        // and the delete has to lose. Driven through DeleteIfStillExpiredAsync because interleaving
        // a write inside the sweep would need a hook in production code.
        BlobContainerClient container = await _storage.CreateAsync("raced");
        BlobClient blob = container.GetBlobClient("raced/input.xlsx");

        DateTimeOffset listed = await ScratchStorage.WriteAsync(container, blob.Name);
        DateTimeOffset rewritten = await WriteUntilLaterSecondAsync(container, blob.Name, listed);

        BlobDisposition refused = await Cleaner().DeleteIfStillExpiredAsync(blob, listed);

        refused.ShouldBe(BlobDisposition.RetainedModified);
        (await blob.ExistsAsync()).Value.ShouldBeTrue();
        rewritten.ShouldBeGreaterThan(listed);

        // The control, so the refusal above is not vacuous: at a threshold the blob does still
        // satisfy, the very same call deletes it.
        BlobDisposition allowed = await Cleaner().DeleteIfStillExpiredAsync(blob, rewritten);
        allowed.ShouldBe(BlobDisposition.Deleted);
        (await blob.ExistsAsync()).Value.ShouldBeFalse();
    }

    [AzuriteFact]
    public async Task A_blob_a_second_instance_removed_first_is_counted_rather_than_failed()
    {
        // Two instances of the job can overlap — a slow run and the next quarter-hour's. Whichever
        // loses the race gets a 404 and reports it as already gone.
        BlobContainerClient container = await _storage.CreateAsync("racing");
        BlobClient blob = container.GetBlobClient("job/input.xlsx");
        DateTimeOffset written = await ScratchStorage.WriteAsync(container, blob.Name);

        await blob.DeleteAsync();

        (await Cleaner().DeleteIfStillExpiredAsync(blob, written)).ShouldBe(BlobDisposition.AlreadyGone);
    }

    [AzuriteFact]
    public async Task Running_the_sweep_twice_deletes_nothing_the_second_time()
    {
        BlobContainerClient container = await _storage.CreateAsync("idempotent");
        DateTimeOffset written = await ScratchStorage.WriteAsync(container, "job/input.xlsx");
        DateTimeOffset now = written.AddMinutes(61);

        (await SweepAsync(container.Name, now)).Deleted.ShouldBe(1);

        CleanupOutcome second = await SweepAsync(container.Name, now);
        second.Deleted.ShouldBe(0);
        second.Considered.ShouldBe(0);
        second.Containers[0].Exists.ShouldBeTrue();
    }

    [AzuriteFact]
    public async Task A_container_that_does_not_exist_is_a_successful_sweep_of_nothing()
    {
        // A playground that has taken no upload yet has no `uploads` container. Reporting that as a
        // storage failure would page somebody every fifteen minutes until the first upload.
        CleanupOutcome outcome = await SweepAsync(_storage.Name("never-created"), DateTimeOffset.UtcNow);

        outcome.Containers.Count.ShouldBe(1);
        outcome.Containers[0].Exists.ShouldBeFalse();
        outcome.Containers[0].Considered.ShouldBe(0);
        outcome.Deleted.ShouldBe(0);
    }

    [AzuriteFact]
    public async Task Every_container_in_one_run_is_measured_against_one_threshold()
    {
        // The threshold is taken once for the run. Otherwise the second container would be swept
        // against a clock a few milliseconds later than the first, and a blob could fall on
        // different sides of the boundary depending on the order the containers happen to be in.
        BlobContainerClient first = await _storage.CreateAsync("pair-a");
        BlobContainerClient second = await _storage.CreateAsync("pair-b");
        DateTimeOffset written = await ScratchStorage.WriteAsync(first, "job/input.xlsx");
        await ScratchStorage.WriteAsync(second, "job/report.json");

        CleanupOutcome outcome = await SweepAsync(written.AddMinutes(61), first.Name, second.Name);

        outcome.Containers.Select(container => container.Container).ShouldBe([first.Name, second.Name]);
        outcome.Deleted.ShouldBe(2);
        (await ScratchStorage.NamesAsync(first)).ShouldBeEmpty();
        (await ScratchStorage.NamesAsync(second)).ShouldBeEmpty();
    }

    [AzuriteFact]
    public async Task A_cancelled_sweep_reports_what_it_deleted_rather_than_throwing()
    {
        // SIGTERM. What was deleted stays deleted and is reported; the containers after the
        // cancellation point are simply not visited, and the next run picks them up.
        BlobContainerClient container = await _storage.CreateAsync("cancelled");
        DateTimeOffset written = await ScratchStorage.WriteAsync(container, "job/input.xlsx");

        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        CleanupOutcome outcome = await Cleaner(written.AddMinutes(61)).SweepAsync(
            [container.Name],
            TimeSpan.FromMinutes(60),
            cancellation.Token);

        outcome.Cancelled.ShouldBeTrue();
        outcome.Deleted.ShouldBe(0);
        outcome.Containers.ShouldBeEmpty();
        (await ScratchStorage.NamesAsync(container)).ShouldBe(["job/input.xlsx"]);
    }

    [AzuriteFact]
    public async Task A_sweep_cancelled_part_way_through_a_container_keeps_what_it_had_deleted()
    {
        // The other half of SIGTERM, and the half nothing else reaches: cancellation arriving
        // *inside* a container rather than between two. The row above cancels first and so exercises
        // the loop guard; this one lets the sweep delete a blob and then pulls the token, which is
        // what Container Apps does to a run that is half way through. What was deleted has to stay
        // deleted and stay reported — that is the whole benefit of a predicate with no state behind
        // it, and it is the branch that carries the claim.
        //
        // Deterministic, not timed: a pipeline policy cancels the token when the first DELETE's
        // response comes back, so the sweep is always torn at the same point.
        BlobContainerClient container = await _storage.CreateAsync("torn");
        DateTimeOffset written = await ScratchStorage.WriteAsync(container, "a/input.xlsx");
        await ScratchStorage.WriteAsync(container, "b/input.xlsx");
        await ScratchStorage.WriteAsync(container, "c/input.xlsx");

        using CancellationTokenSource cancellation = new();
        BlobClientOptions options = new(BlobTtlCleaner.ServiceVersion);
        options.AddPolicy(new CancelOnFirstDeletePolicy(cancellation), HttpPipelinePosition.PerCall);

        BlobTtlCleaner cleaner = new(
            new BlobServiceClient(Azurite.ConnectionString, options),
            new StubTimeProvider(written.AddMinutes(61)),
            _metrics);

        CleanupOutcome outcome = await cleaner.SweepAsync(
            [container.Name],
            TimeSpan.FromMinutes(60),
            cancellation.Token);

        outcome.Cancelled.ShouldBeTrue();
        outcome.Containers.Count.ShouldBe(1, "the container the sweep was inside is still reported");
        outcome.Containers[0].Exists.ShouldBeTrue();
        outcome.Containers[0].Deleted.ShouldBe(1, "the one delete that landed before the token was pulled");

        // And the service agrees: two of the three are still there for the next quarter-hour's run.
        (await ScratchStorage.NamesAsync(container)).Count.ShouldBe(2);
    }

    [Fact]
    public void The_threshold_is_floored_to_a_whole_second()
    {
        // If-Unmodified-Since travels as an RFC 1123 date, so the service compares whole seconds.
        // A threshold carrying sub-second ticks would let a blob pass the listing comparison and
        // then fail the service's, which reads as a rewrite that never happened.
        DateTimeOffset now = new(2026, 8, 25, 12, 34, 56, 789, TimeSpan.Zero);

        DateTimeOffset threshold = BlobTtlCleaner.Threshold(now, TimeSpan.FromMinutes(60));

        threshold.ShouldBe(new DateTimeOffset(2026, 8, 25, 11, 34, 56, 0, TimeSpan.Zero));
        (threshold.Ticks % TimeSpan.TicksPerSecond).ShouldBe(0);
    }

    [Fact]
    public async Task A_negative_ttl_is_refused()
    {
        // Argument-checked before any request, so this row needs no emulator.
        BlobTtlCleaner cleaner = new(Azurite.Service(), TimeProvider.System, _metrics);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            async () => await cleaner.SweepAsync(PlaygroundContainers.Swept, TimeSpan.FromMinutes(-1)));
    }

    /// <summary>
    /// Writes a blob until the service stamps it into a later whole second than
    /// <paramref name="earlier"/>.
    /// </summary>
    /// <remarks>
    /// Both the listing comparison and the condition the delete sends have one-second resolution,
    /// so two writes inside the same second are indistinguishable — the loop is what makes a row
    /// that depends on the order of two writes a fact about the job rather than about how fast the
    /// emulator answered.
    /// </remarks>
    private static async Task<DateTimeOffset> WriteUntilLaterSecondAsync(
        BlobContainerClient container,
        string name,
        DateTimeOffset earlier)
    {
        DateTimeOffset written = earlier;
        for (int attempt = 0; attempt < 25 && written <= earlier; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200));
            written = await ScratchStorage.WriteAsync(container, name, "later");
        }

        written.ShouldBeGreaterThan(
            earlier,
            "the emulator never stamped a later second, so this row has no gap to place a threshold in");
        return written;
    }

    private Task<CleanupOutcome> SweepAsync(string container, DateTimeOffset now) =>
        SweepAsync(now, TimeSpan.FromMinutes(60), container);

    private Task<CleanupOutcome> SweepAsync(DateTimeOffset now, params string[] containers) =>
        SweepAsync(now, TimeSpan.FromMinutes(60), containers);

    private Task<CleanupOutcome> SweepAsync(DateTimeOffset now, TimeSpan ttl, params string[] containers) =>
        Cleaner(now).SweepAsync(containers, ttl);

    private BlobTtlCleaner Cleaner(DateTimeOffset? now = null) =>
        new(_storage.Service, new StubTimeProvider(now ?? DateTimeOffset.UtcNow), _metrics);

    /// <summary>
    /// Cancels a token once the first <c>DELETE</c> of a sweep has been answered.
    /// </summary>
    /// <remarks>
    /// A timer would make the row a fact about how fast the emulator answered. This makes it a fact
    /// about the job: the tear always falls after exactly one delete, whatever the machine is doing.
    /// <c>OnReceivedResponse</c> rather than <c>OnSendingRequest</c> so the delete that has already
    /// been counted is one the service completed.
    /// </remarks>
    private sealed class CancelOnFirstDeletePolicy : HttpPipelineSynchronousPolicy
    {
        private readonly CancellationTokenSource _cancellation;

        internal CancelOnFirstDeletePolicy(CancellationTokenSource cancellation)
        {
            _cancellation = cancellation;
        }

        public override void OnReceivedResponse(HttpMessage message)
        {
            ArgumentNullException.ThrowIfNull(message);

            if (message.Request.Method == RequestMethod.Delete)
            {
                _cancellation.Cancel();
            }
        }
    }
}
