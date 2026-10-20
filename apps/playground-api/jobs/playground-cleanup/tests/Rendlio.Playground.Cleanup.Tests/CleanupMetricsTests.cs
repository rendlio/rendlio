using System.Diagnostics.Metrics;
using Azure.Storage.Blobs;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// FS-16 §9's one metric for this job: <c>rendlio_play_cleanup_deleted_blobs_total</c>, a counter
/// with no labels, whose value is the number of blobs the run actually deleted.
/// </summary>
/// <remarks>
/// Read through a <see cref="MeterListener"/> rather than through an exporter, because there is no
/// exporter yet and choosing one is a decision Lane B has deliberately left open
/// (<see cref="CleanupMetrics"/>). The listener sees every instrument in the process, which is why
/// this class is in the serialised storage collection: two classes counting deletions at once would
/// each read the other's.
/// </remarks>
[Collection(StorageSuite.Name)]
public sealed class CleanupMetricsTests
{
    private readonly ScratchStorage _storage;

    /// <summary>Creates the fixture-bound test class.</summary>
    /// <param name="storage">The shared scratch containers.</param>
    public CleanupMetricsTests(ScratchStorage storage)
    {
        _storage = storage;
    }

    [Fact]
    public async Task The_counter_is_the_name_FS16_section_9_gives_it()
    {
        // The wire name, spelled as the spec spells it — an ops dashboard is built against that
        // string, not against whatever an exporter would render an OTel-native name into.
        CleanupMetrics.DeletedBlobsTotal.ShouldBe("rendlio_play_cleanup_deleted_blobs_total");

        (long total, int measurements, int tagged, string? unit, string? description) =
            await ObserveAsync(metrics =>
            {
                metrics.BlobDeleted();
                return Task.CompletedTask;
            });

        total.ShouldBe(1);
        measurements.ShouldBe(1);
        tagged.ShouldBe(0);
        unit.ShouldBe("{blob}");
        description.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task A_run_that_deletes_nothing_records_nothing()
    {
        // A counter that ticked once per run rather than once per blob would make "how many
        // workbooks did the playground hold on to" unanswerable from the series.
        (long total, int measurements, _, _, _) = await ObserveAsync(_ => Task.CompletedTask);

        total.ShouldBe(0);
        measurements.ShouldBe(0);
    }

    [Fact]
    public async Task Disposing_twice_is_safe_and_a_disposed_meter_records_nothing()
    {
        // Two facts about the `using` in CleanupJob.RunAsync, and the second is the one that
        // matters. Disposing again is a no-op rather than a throw, so a future refactor that
        // disposes on a failure path as well cannot turn a storage error into a crash. And a
        // deletion recorded *after* disposal is silently lost — which is why the using scope has to
        // enclose the whole sweep, and what a reader has to know before narrowing it.
        (long total, int measurements, _, _, _) = await ObserveAsync(metrics =>
        {
            metrics.BlobDeleted();

            metrics.Dispose();
            Should.NotThrow(metrics.Dispose);

            metrics.BlobDeleted();
            return Task.CompletedTask;
        });

        total.ShouldBe(1);
        measurements.ShouldBe(1, "the deletion recorded after disposal is lost, not counted");
    }

    [AzuriteFact]
    public async Task The_counter_equals_the_number_of_blobs_the_sweep_deleted()
    {
        BlobContainerClient container = await _storage.CreateAsync("metered");
        DateTimeOffset written = await ScratchStorage.WriteAsync(container, "a/input.xlsx");
        await ScratchStorage.WriteAsync(container, "b/input.xlsx");
        await ScratchStorage.WriteAsync(container, "c/input.xlsx");

        CleanupOutcome? outcome = null;
        (long total, int measurements, int tagged, _, _) = await ObserveAsync(async metrics =>
        {
            BlobTtlCleaner cleaner = new(_storage.Service, new StubTimeProvider(written.AddMinutes(61)), metrics);
            outcome = await cleaner.SweepAsync([container.Name], TimeSpan.FromMinutes(60));
        });

        outcome.ShouldNotBeNull();
        outcome.Deleted.ShouldBe(3);
        total.ShouldBe(3);
        measurements.ShouldBe(3, "the counter advances once per blob, at the moment the delete is acknowledged");
        tagged.ShouldBe(0, "FS-16 §9 gives this counter no labels, and the obvious ones are caller-derived");
    }

    [AzuriteFact]
    public async Task A_blob_the_sweep_retained_is_not_counted()
    {
        // The counter has to mean "deleted", not "considered": a retained blob that still ticked it
        // would report a retention window the playground never honoured.
        BlobContainerClient container = await _storage.CreateAsync("unmetered");
        DateTimeOffset written = await ScratchStorage.WriteAsync(container, "young/input.xlsx");

        (long total, _, _, _, _) = await ObserveAsync(async metrics =>
        {
            BlobTtlCleaner cleaner = new(_storage.Service, new StubTimeProvider(written.AddMinutes(59)), metrics);
            CleanupOutcome outcome = await cleaner.SweepAsync([container.Name], TimeSpan.FromMinutes(60));
            outcome.Containers[0].RetainedYoung.ShouldBe(1);
        });

        total.ShouldBe(0);
    }

    /// <summary>
    /// Runs <paramref name="work"/> with a fresh <see cref="CleanupMetrics"/> under a listener, and
    /// reports what the FS-16 §9 instrument recorded.
    /// </summary>
    private static async Task<(long Total, int Measurements, int Tagged, string? Unit, string? Description)> ObserveAsync(
        Func<CleanupMetrics, Task> work)
    {
        long total = 0;
        int measurements = 0;
        int tagged = 0;
        string? unit = null;
        string? description = null;

        using MeterListener listener = new()
        {
            InstrumentPublished = (instrument, subscriber) =>
            {
                if (!string.Equals(instrument.Meter.Name, CleanupMetrics.MeterName, StringComparison.Ordinal)
                    || !string.Equals(instrument.Name, CleanupMetrics.DeletedBlobsTotal, StringComparison.Ordinal))
                {
                    return;
                }

                unit = instrument.Unit;
                description = instrument.Description;
                subscriber.EnableMeasurementEvents(instrument);
            },
        };

        listener.SetMeasurementEventCallback<long>((_, measurement, tags, _) =>
        {
            Interlocked.Add(ref total, measurement);
            Interlocked.Increment(ref measurements);
            if (tags.Length > 0)
            {
                Interlocked.Increment(ref tagged);
            }
        });

        listener.Start();

        using CleanupMetrics metrics = new();
        await work(metrics);

        return (Interlocked.Read(ref total), measurements, tagged, unit, description);
    }
}
