using System.Diagnostics;
using System.Globalization;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// The composition root, run as a process — the only rows in this suite that enter where the
/// container enters.
/// </summary>
/// <remarks>
/// <para>Everything else here calls <see cref="CleanupJob.RunAsync"/>, which is the right seam and
/// leaves <c>Program.cs</c> uncovered: the environment reader, the
/// <c>DefaultAzureCredential</c> construction, the signal registrations and — the one that decides
/// whether an ACA Job schedule sees anything at all — the <c>return</c> that turns the job's exit
/// code into the process's. A <c>Program.cs</c> that awaited without returning would leave every
/// scheduled run reporting success, and no test that enters at <c>RunAsync</c> could tell.</para>
/// <para><b>Launched exactly as the Dockerfile launches it</b> — <c>dotnet
/// Rendlio.Playground.Cleanup.dll</c>, the image's <c>ENTRYPOINT</c> — against the assembly this
/// solution just built. Not the published image: building one needs a Docker daemon, which
/// <c>tools/linux-gate</c>'s SDK image does not have, and the same argument that keeps
/// Testcontainers out of this suite keeps it out of here.</para>
/// <para><b>The child's <c>PLAY_*</c> variables are cleared before each row sets its own.</b> A
/// developer with <c>PLAY_STORAGE_CONNECTION</c> exported — which is how this suite is pointed at
/// an emulator on non-default ports — would otherwise hand the unconfigured row a configuration and
/// turn it green against the very thing it is asserting the absence of.</para>
/// </remarks>
[Collection(StorageSuite.Name)]
public sealed class EntryPointTests
{
    /// <summary>How long the child gets before it is killed and the row fails.</summary>
    /// <remarks>
    /// Generous rather than tight: the row is not a performance assertion, and a first-run JIT on a
    /// loaded CI box is slower than anything this measures. It exists so a hung child cannot leave a
    /// process behind after the run.
    /// </remarks>
    private static readonly TimeSpan ChildTimeout = TimeSpan.FromSeconds(120);

    [Fact]
    public async Task An_unconfigured_process_exits_with_the_configuration_code()
    {
        // The process, not the method: this is the row that pins `return await …` in Program.cs.
        (int exit, string output) = await RunAsync();

        exit.ShouldBe(
            CleanupJob.ConfigurationFailure,
            $"the image's entry point must hand the job's exit code to the scheduler; it gave{output}");

        output.ShouldContain("playground-cleanup: configuration rejected", Case.Sensitive);
        output.ShouldContain(CleanupSettings.StorageAccountKey, Case.Sensitive);
    }

    [AzuriteFact]
    public async Task A_configured_process_sweeps_both_containers_and_exits_zero()
    {
        // The happy path through everything the container runs: the real environment reader, the
        // real clock, the real signal registrations, a DefaultAzureCredential that is constructed
        // and — on the connection-string branch — never asked for a token.
        //
        // The blob is written a moment before the sweep and the TTL is the FS-16 §6 default, so it
        // is inside the window by an hour: what this row asserts about the TTL is that the process
        // reads the default rather than sweeping with none.
        string jobId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        string name = jobId + "/input.xlsx";
        BlobContainerClient uploads = Azurite.Service().GetBlobContainerClient(PlaygroundContainers.Uploads);
        await uploads.CreateIfNotExistsAsync(PublicAccessType.None);
        await ScratchStorage.WriteAsync(uploads, name);

        try
        {
            (int exit, string output) = await RunAsync(
                new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    [CleanupSettings.StorageConnectionKey] = Azurite.ConnectionString,
                });

            exit.ShouldBe(CleanupJob.Success, $"the sweep reported{output}");

            output.ShouldContain(PlaygroundContainers.Uploads + " considered=", Case.Sensitive);
            output.ShouldContain(PlaygroundContainers.Results + " considered=", Case.Sensitive);
            output.ShouldContain("done deleted=", Case.Sensitive);
            output.ShouldContain(
                CleanupSettings.DefaultTtlMinutes.ToString(CultureInfo.InvariantCulture),
                Case.Sensitive,
                "the start line reports the TTL the process resolved, and an unset PLAY_TTL_MINUTES"
                + " is FS-16 §6's hour");

            // The lane's hard rule, asserted against the process's own stdout rather than against a
            // StringWriter the suite handed it: nothing content-derived reaches a job log.
            output.ShouldNotContain(jobId, Case.Sensitive);

            // A blob inside the window is untouched by the process, not merely by the cleaner.
            (await uploads.GetBlobClient(name).ExistsAsync()).Value.ShouldBeTrue();
        }
        finally
        {
            // This row's own blob, and never the container: an unprefixed one may be holding a blob
            // a developer's local playground put there (see ScratchStorage).
            await uploads.DeleteBlobIfExistsAsync(name);
        }
    }

    /// <summary>
    /// Runs the job's assembly the way the image's <c>ENTRYPOINT</c> does and collects what it said.
    /// </summary>
    /// <param name="environment">
    /// The <c>PLAY_*</c> values this row wants set; every other one is cleared. Omitted means an
    /// unconfigured process.
    /// </param>
    /// <returns>The exit code, and stdout and stderr together.</returns>
    private static async Task<(int Exit, string Output)> RunAsync(
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        ProcessStartInfo start = new("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = JobFiles.JobRoot,
        };

        start.ArgumentList.Add(JobAssembly());

        foreach (string key in new[]
        {
            CleanupSettings.StorageAccountKey,
            CleanupSettings.StorageConnectionKey,
            CleanupSettings.TtlMinutesKey,
        })
        {
            start.Environment.Remove(key);
        }

        foreach ((string key, string? value) in
            environment ?? (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>(StringComparer.Ordinal))
        {
            if (value is not null)
            {
                start.Environment[key] = value;
            }
        }

        using Process child = Process.Start(start)
            ?? throw new InvalidOperationException("`dotnet` did not start; it has to be on PATH for this row");

        Task<string> stdout = child.StandardOutput.ReadToEndAsync();
        Task<string> stderr = child.StandardError.ReadToEndAsync();

        using CancellationTokenSource timeout = new(ChildTimeout);
        try
        {
            await child.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            // Never leave one behind: a job process still holding a handle would outlive the run.
            child.Kill(entireProcessTree: true);

            // And say what it had managed to write. A bare TaskCanceledException from
            // WaitForExitAsync names the test and nothing else, which on the one machine where this
            // ever fires — a loaded CI runner — is the difference between "the sweep hung talking to
            // storage" and "the process never started". The child costs ~200 ms unloaded, so this
            // ceiling is a diagnosis, not a measurement.
            string said = await stdout + await stderr;
            throw new TimeoutException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"the entry point did not exit within {ChildTimeout.TotalSeconds:0} s and was killed."
                    + $" It had said:{said}"));
        }

        return (child.ExitCode, "\n--- entry point said ---\n" + await stdout + await stderr);
    }

    /// <summary>The job assembly this solution built, beside the test assembly's own configuration.</summary>
    /// <remarks>
    /// Derived from <see cref="AppContext.BaseDirectory"/> rather than hard-coded, because the
    /// suite runs under both configurations. It is a plain <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;</c>
    /// and stays one: <c>Platform</c> is pinned to <c>AnyCPU</c> repo-wide
    /// (<c>Directory.Build.props</c>, FS-00 §5), so no RID or platform segment can appear between
    /// them.
    /// </remarks>
    private static string JobAssembly()
    {
        DirectoryInfo output = new(AppContext.BaseDirectory);
        string targetFramework = output.Name;
        string configuration = output.Parent?.Name
            ?? throw new InvalidOperationException($"{AppContext.BaseDirectory} has no configuration directory above it");

        string assembly = Path.Combine(
            JobFiles.JobRoot,
            "src",
            "Rendlio.Playground.Cleanup",
            "bin",
            configuration,
            targetFramework,
            "Rendlio.Playground.Cleanup.dll");

        File.Exists(assembly).ShouldBeTrue(
            $"'{assembly}' is the assembly the image's ENTRYPOINT runs and this suite project"
            + " references, so a run that cannot find it has been built somewhere this row does not"
            + " know about rather than not built at all");

        return assembly;
    }
}
