using Azure;
using Azure.Storage.Blobs;
using Rendlio.Testing;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// The emulator this suite's storage tests run against, and whether it is there.
/// </summary>
/// <remarks>
/// <para><b>Taken as given, not started.</b> This suite has to run in three places
/// with three different ideas of what a container is — a developer's <c>docker run</c>, the
/// <c>apps-ci</c> service container, and <c>tools/linux-gate</c>'s SDK image, which has no Docker
/// daemon at all. A Testcontainers rung would work in two of the three and redden the third for a
/// reason that has nothing to do with the platform difference that gate exists to find.</para>
/// <para><b>A missing emulator skips, and CI makes a skip impossible.</b> Skipping is the wrong
/// default on its own — a storage test that quietly does not run reports on nothing — so the skip
/// is paired with <see cref="RequireStorageKey"/>: <c>apps-ci</c> sets it, and
/// <see cref="StorageCoverageTests"/> then fails the run rather than letting the suite go green
/// over an absent emulator. Locally and in the Linux gate the variable is unset and the storage
/// rows skip with the command that fixes it in the reason.</para>
/// </remarks>
internal static class Azurite
{
    /// <summary>
    /// Set by CI to assert that the storage rows actually ran. Deliberately outside the
    /// <c>PLAY_*</c> namespace: that family is the service's operational switches, and this is the
    /// suite's own configuration — the same category as the conformance suite's
    /// <c>CLI_UNDER_TEST</c> (apps/README.md, "The <c>PLAY_*</c> environment namespace").
    /// </summary>
    internal const string RequireStorageKey = "CLEANUP_REQUIRE_STORAGE";

    /// <summary>Azurite's own well-known development connection string. Not a secret.</summary>
    internal const string DevelopmentConnection = "UseDevelopmentStorage=true";

    private static readonly Lazy<string?> Reachability = new(Probe, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// The connection the suite uses: the job's own <c>PLAY_STORAGE_CONNECTION</c> if a developer
    /// set one — an emulator on non-default ports, say — and Azurite's default otherwise.
    /// </summary>
    internal static string ConnectionString { get; } =
        Environment.GetEnvironmentVariable(CleanupSettings.StorageConnectionKey) is { Length: > 0 } configured
            ? configured
            : DevelopmentConnection;

    /// <summary>Whether CI has asked for the storage rows to be a requirement rather than a hope.</summary>
    internal static bool Required =>
        Environment.GetEnvironmentVariable(RequireStorageKey) is { Length: > 0 } value
        && !string.Equals(value, "0", StringComparison.Ordinal);

    /// <summary>Why the storage rows cannot run, or <see langword="null"/> when they can.</summary>
    /// <remarks>Probed once per process: discovery reads it for every row.</remarks>
    internal static string? SkipReason => Reachability.Value;

    /// <summary>A blob service client on the same pinned API version the job speaks.</summary>
    /// <returns>The client.</returns>
    /// <remarks>
    /// <see cref="BlobTtlCleaner.ServiceVersion"/>, not a version of the suite's own: the SDK
    /// default is ahead of every released Azurite, so a client built without it 400s — and a suite
    /// that pinned its own would be reading containers over a protocol the job does not speak.
    /// </remarks>
    internal static BlobServiceClient Service()
    {
        var options = new BlobClientOptions(BlobTtlCleaner.ServiceVersion);

        // The failure shape SkipReason cannot reach. It is computed once, at discovery, and it is
        // right at the time: an emulator answered, so these rows run rather than skip. Measured on a
        // box whose container engine then died mid-run, that is exactly how this lane loses rows —
        // the emulator's published port goes away underneath tests that already started, the fourteen
        // skips are gone because nothing skipped, and nine rows fail their assertions with nothing on
        // the stack that knows why. The policy puts the engine's own state on that red.
        ContainerEnginePolicy.AddTo(options);

        return new BlobServiceClient(ConnectionString, options);
    }

    private static string? Probe()
    {
        // Latches whether the container engine was answering when this suite reached storage, so
        // that an engine which goes away mid-run can be told from one that was never there.
        ContainerEngine.Observe();

        // One attempt and a short ceiling: this runs at xUnit discovery, and the answer on a machine
        // with no emulator is "connection refused" immediately. Retrying it would only make an
        // absent Azurite cost twenty seconds before every skipped row.
        BlobClientOptions options = new(BlobTtlCleaner.ServiceVersion);
        options.Retry.MaxRetries = 0;
        options.Retry.NetworkTimeout = TimeSpan.FromSeconds(5);

        try
        {
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
            new BlobServiceClient(ConnectionString, options).GetProperties(timeout.Token);
            return null;
        }
        catch (Exception failure) when (failure
            is RequestFailedException or OperationCanceledException or AggregateException or FormatException)
        {
            return "no Azurite answered on the configured connection, so this row would report on"
                + " nothing. Start one and re-run:\n"
                + "    docker run --rm -p 10000-10002:10000-10002"
                + " mcr.microsoft.com/azure-storage/azurite:3.34.0\n"
                + $"  or point {CleanupSettings.StorageConnectionKey} at an emulator already"
                + $" running. CI needs none of this, and sets {RequireStorageKey} so that a run"
                + " without one is red rather than green."
                + (ContainerEngine.Note() is { } engine ? "\n" + engine : string.Empty);
        }
    }
}
