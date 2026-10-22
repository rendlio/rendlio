using System.Runtime.InteropServices;
using Azure.Identity;
using Rendlio.Playground.Cleanup;

// The FS-16 §6 retention enforcer, as an ACA Job on cron `*/15 * * * *`. One sweep, one exit code.
//
// The composition is here and the work is in CleanupJob, so the suite drives the same entry point
// the container does — with its own clock, its own environment and its own writer — rather than a
// rebuilt approximation of it.
//
// SIGTERM is what Container Apps sends when it stops a job, and `Cancel = true` is what stops the
// runtime terminating the process out from under the sweep: the token reaches the delete loop, the
// blobs already deleted are reported, and the next quarter-hour's run picks up the rest. SIGINT is
// registered for the same reason on a developer's terminal. Both signals are supported on Windows
// as well as Linux, so the developer loop and the container behave the same way.
using CancellationTokenSource cancellation = new();

using var terminate = PosixSignalRegistration.Create(
    PosixSignal.SIGTERM,
    context =>
    {
        context.Cancel = true;
        cancellation.Cancel();
    });

using var interrupt = PosixSignalRegistration.Create(
    PosixSignal.SIGINT,
    context =>
    {
        context.Cancel = true;
        cancellation.Cancel();
    });

// DefaultAzureCredential, from Azure.Core — NOT from Azure.Identity as a package reference; see the
// project file. Constructing it opens no connection, so the developer loop's connection-string
// branch never touches it (CleanupSettings, "Two connection shapes").
return await CleanupJob.RunAsync(
    Environment.GetEnvironmentVariable,
    new DefaultAzureCredential(),
    TimeProvider.System,
    Console.Out,
    cancellationToken: cancellation.Token).ConfigureAwait(false);
