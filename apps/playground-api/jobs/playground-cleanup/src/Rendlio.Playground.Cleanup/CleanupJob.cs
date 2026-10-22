using System.Globalization;
using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;

namespace Rendlio.Playground.Cleanup;

/// <summary>
/// The job: read the settings, sweep the FS-16 §6 containers, report counts, exit.
/// </summary>
/// <remarks>
/// <para><b>The log carries counts and never a name.</b> Blob names under <c>uploads/</c> and
/// <c>results/</c> begin with a job id, which identifies a caller's upload, so every line below is
/// a container name, a number, or a clock reading. That includes the failure path: a
/// <see cref="RequestFailedException"/> is reported by status and error code, never by its
/// message, because the SDK is free to put request detail there.</para>
/// <para><b>Exit codes.</b> The work item asks for "non-zero only on storage errors", and the
/// contrast it is drawing is with the benign outcomes: a sweep that deleted nothing, raced a second
/// instance, found no container, or was cut short by SIGTERM has done its job and exits
/// <see cref="Success"/>. A configuration error is not one of those and is not a run outcome
/// either — the job never reached storage — so it has its own code rather than being folded into
/// either side.</para>
/// </remarks>
internal static class CleanupJob
{
    /// <summary>The sweep ran. It may have deleted nothing; that is the ordinary case.</summary>
    internal const int Success = 0;

    /// <summary>Storage failed. The next quarter-hour's run tries again.</summary>
    internal const int StorageFailure = 1;

    /// <summary>The job could not start: a missing, malformed or contradictory setting.</summary>
    internal const int ConfigurationFailure = 2;

    /// <summary>The prefix every line of this job's output carries.</summary>
    private const string Tag = "playground-cleanup";

    /// <summary>Runs one sweep.</summary>
    /// <param name="readEnvironment">Reads one environment variable; <see langword="null"/> when unset.</param>
    /// <param name="credential">The identity the deployed shape authenticates with.</param>
    /// <param name="time">The clock the TTL threshold is measured from.</param>
    /// <param name="log">Where the run's counts go — stdout, in the container.</param>
    /// <param name="sweep">
    /// Which containers to sweep. <see langword="null"/> — the only value the deployed job ever
    /// passes — means <see cref="PlaygroundContainers.Swept"/>.
    /// </param>
    /// <param name="cancellationToken">Cancelled on SIGTERM.</param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para><b><paramref name="sweep"/> is a parameter and never a setting, which is the whole of
    /// why it is safe.</b> <see cref="PlaygroundContainers"/> argues that the container list must be
    /// "code that a reviewer reads" because the blast radius of this process is a delete, and the
    /// hazard it names is a third container arriving "by a typo in a Bicep parameter". Nothing here
    /// widens that: <see cref="CleanupSettings"/> gained no key, no environment variable reaches this
    /// argument, and <c>Program.cs</c> — the entry point the image runs — passes none, which
    /// <c>EntryPointTests</c> holds by launching the real process over the real names.</para>
    /// <para><b>What it is for.</b> A container-wide sweep on a clock past the TTL deletes every blob
    /// in the container, not merely the caller's — the names never enter into it. That is correct in
    /// production and indiscriminate in a test: driven over <c>uploads</c> and <c>results</c> it
    /// empties whatever a parallel test assembly, or a developer's own local playground, is holding
    /// there. So the suite that has to watch this job actually delete something hands it containers
    /// it owns, and the real names are pinned where pinning them costs nobody their data —
    /// <c>PlaygroundContainerTests</c> on the list itself and <c>EntryPointTests</c> on the deployed
    /// shape.</para>
    /// </remarks>
    internal static async Task<int> RunAsync(
        Func<string, string?> readEnvironment,
        TokenCredential credential,
        TimeProvider time,
        TextWriter log,
        IReadOnlyList<string>? sweep = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readEnvironment);
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);

        CleanupSettings settings;
        BlobServiceClient service;
        try
        {
            settings = CleanupSettings.Read(readEnvironment);

            // Built here, beside the read, rather than beside the sweep. On the developer branch
            // this call is where PLAY_STORAGE_CONNECTION is actually parsed — Read can check the
            // account name character by character but cannot parse a connection string without the
            // SDK — and a value the SDK refuses is the same kind of failure as a TTL of "an hour":
            // a setting the job cannot start on, decided before any request leaves the process.
            // In the try below it would be neither: none of the storage clauses covers what the
            // connection-string constructor throws, and the job would end on a stack trace.
            service = settings.CreateClient(credential);
        }
        catch (InvalidOperationException malformed)
        {
            log.WriteLine(Line("configuration rejected: " + malformed.Message));
            return ConfigurationFailure;
        }

        using CleanupMetrics metrics = new();

        try
        {
            BlobTtlCleaner cleaner = new(service, time, metrics);

            log.WriteLine(Line(string.Create(
                CultureInfo.InvariantCulture,
                $"start ttlMinutes={settings.Ttl.TotalMinutes:0} auth={(settings.UsesManagedIdentity ? "managed-identity" : "connection-string")} threshold={Format(BlobTtlCleaner.Threshold(time.GetUtcNow(), settings.Ttl))}")));

            CleanupOutcome outcome = await cleaner
                .SweepAsync(sweep ?? PlaygroundContainers.Swept, settings.Ttl, cancellationToken)
                .ConfigureAwait(false);

            Report(outcome, log);
            return Success;
        }
        catch (AuthenticationFailedException failure)
        {
            // The managed identity could not get a token. Reported by type only: the message can
            // carry endpoint and client detail, and none of it belongs in a job log.
            log.WriteLine(Line("storage authentication failed: " + failure.GetType().Name));
            return StorageFailure;
        }
        catch (RequestFailedException failure)
        {
            log.WriteLine(Line(string.Create(
                CultureInfo.InvariantCulture,
                $"storage failed: status={failure.Status} errorCode={failure.ErrorCode ?? "<none>"}")));
            return StorageFailure;
        }
        catch (AggregateException exhausted)
        {
            // Measured, not assumed, and easy to miss: a request that never reaches the service at
            // all — connection refused, DNS failure, the endpoint down — does NOT arrive as a
            // RequestFailedException. Azure.Core retries the transport exception and, once the
            // policy is exhausted, throws an AggregateException of the attempts ("Retry failed
            // after 6 tries"). Without this branch the one failure this job most has to survive
            // would leave as an unhandled exception, taking a stack trace — and whatever the SDK
            // put in it — to the job log with it.
            log.WriteLine(Line(string.Create(
                CultureInfo.InvariantCulture,
                $"storage unreachable: {exhausted.InnerExceptions.Count} transport attempt(s) failed")));
            return StorageFailure;
        }
        catch (OperationCanceledException)
        {
            // SIGTERM before the sweep produced an outcome — most likely while acquiring a token.
            // Nothing was deleted, nothing is inconsistent, and the schedule brings the next run.
            log.WriteLine(Line("cancelled before the sweep started"));
            return Success;
        }
    }

    private static void Report(CleanupOutcome outcome, TextWriter log)
    {
        foreach (ContainerSweep container in outcome.Containers)
        {
            log.WriteLine(container.Exists
                ? Line(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{container.Container} considered={container.Considered} deleted={container.Deleted} retainedYoung={container.RetainedYoung} retainedModified={container.RetainedModified} alreadyGone={container.AlreadyGone} undatable={container.Undatable}"))
                : Line(container.Container + " absent"));
        }

        log.WriteLine(Line(string.Create(
            CultureInfo.InvariantCulture,
            $"done deleted={outcome.Deleted} considered={outcome.Considered} cancelled={(outcome.Cancelled ? "yes" : "no")} {CleanupMetrics.DeletedBlobsTotal}+={outcome.Deleted}")));
    }

    private static string Format(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static string Line(string message) => Tag + ": " + message;
}
