using System.Diagnostics;
using System.Text;

namespace Rendlio.Playground.Worker.Cli;

/// <summary>What one child-process run of the CLI produced.</summary>
/// <param name="ExitCode">
/// The process exit code, mapped to an outcome by <see cref="Jobs.JobOutcome"/>. Meaningless when
/// <paramref name="HardKilled"/> is set — a killed process has no exit code of its own.
/// </param>
/// <param name="HardKilled">
/// Whether the FS-16 §5 step 3 backstop fired. Maps to <c>failed/internal_error</c> plus an ops
/// alert, exactly as exit 5 does.
/// </param>
/// <param name="Duration">How long the child lived. A duration, which FS-16 explicitly allows in logs.</param>
/// <param name="StandardError">
/// Everything the child wrote to stderr.
/// <para><b>Never log, upload, or persist this.</b> FS-10 §6 puts the human summary on stderr, and
/// that summary names sheets, chart titles and output paths — content, and the FS-16 logging rule is
/// "never log filenames, bytes, hashes, IPs, emails". It is here only because the pipe has to be
/// drained (an undrained pipe fills and the child blocks forever), and it is returned rather than
/// discarded so the suite can prove <c>RENDLIO_SANDBOX=1</c> genuinely reaches the child. The
/// privacy suite asserts no log line ever contains it.</para>
/// </param>
internal sealed record CliResult(int ExitCode, bool HardKilled, TimeSpan Duration, string StandardError);

/// <summary>Runs the CLI as a child process.</summary>
/// <remarks>
/// A port rather than a concrete call so the job pipeline can be driven without a binary. The
/// implementation is <see cref="CliRunner"/> in every path, deployed and tested alike — the suite
/// runs the real stub, because the FS-16 §5 step 4 mapping is only meaningfully tested against
/// something that really exits 3.
/// </remarks>
internal interface ICliRunner
{
    /// <summary>Runs one invocation to completion or to the hard kill.</summary>
    /// <param name="executable">The binary, from <c>PLAY_CLI_CONVERT</c> / <c>PLAY_CLI_DIAGNOSE</c>.</param>
    /// <param name="arguments">A vector from <see cref="CliInvocation"/>.</param>
    /// <param name="workingDirectory">The job's own directory.</param>
    /// <param name="cancellationToken">Cancels the run; the child is killed if it is still alive.</param>
    /// <returns>The outcome.</returns>
    public Task<CliResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken);
}

/// <summary>
/// The FS-16 §5 step 3 child process: a scrubbed environment, a hard kill, and nothing else.
/// </summary>
/// <remarks>
/// <para><b>The seam is a process boundary.</b> This worker never links engine code (FS-00 §4), which
/// is what lets swap day replace one binary in the image and change nothing here. It is also the
/// isolation boundary: a hostile workbook crashes a child, not the consumer.</para>
/// <para><b>The environment is built, not inherited.</b> See <see cref="BuildEnvironment"/> — the
/// child gets <c>RENDLIO_SANDBOX=1</c> and the bare minimum an OS needs to start a process, and
/// nothing else. Not any other <c>RENDLIO_*</c> engine variable (one leaking in from the host would
/// change what the playground converts), not the <c>PLAY_*</c> family, not a storage credential, not
/// the managed-identity endpoint variables the Azure SDK reads.</para>
/// </remarks>
internal sealed class CliRunner : ICliRunner
{
    /// <summary>The FS-12 §16 / FS-10 §7 playground hardening switch, set on every invocation.</summary>
    internal const string SandboxVariable = "RENDLIO_SANDBOX";

    /// <summary>The value <see cref="SandboxVariable"/> is set to.</summary>
    internal const string SandboxValue = "1";

    /// <summary>
    /// The only inherited variable on a Unix container: how a bare <c>rendlio</c> is found.
    /// </summary>
    internal const string PathVariable = "PATH";

    /// <summary>
    /// The Windows-only tail of the allow-list — process-bootstrap variables, never engine or lane ones.
    /// </summary>
    /// <remarks>
    /// The deployed worker is a Linux container and needs none of these; the suite runs on developer
    /// Windows machines as well as the Linux CI leg, and <c>CreateProcess</c> there fails or misbehaves
    /// for a child handed an environment block without <c>SystemRoot</c>. Listed explicitly rather than
    /// waved through with an "everything not RENDLIO_/PLAY_" filter, because an allow-list stays
    /// correct when someone invents a new secret-bearing variable and a deny-list does not.
    /// </remarks>
    internal static readonly IReadOnlyList<string> WindowsBootstrapVariables =
    [
        "SystemRoot",
        "SystemDrive",
        "windir",
        "COMSPEC",
        "PATHEXT",
    ];

    private readonly TimeSpan _hardKill;
    private readonly IReadOnlyDictionary<string, string> _environment;

    /// <summary>Creates the runner.</summary>
    /// <param name="hardKill">
    /// How long a child may live (FS-16 §5 step 3: 90 s, from <see cref="WorkerSettings.HardKill"/>).
    /// </param>
    /// <param name="environment">
    /// The child's environment block, or <see langword="null"/> for <see cref="BuildEnvironment"/>.
    /// <para><b>Every deployed path passes <see langword="null"/></b> — <see cref="WorkerHost"/> does,
    /// and there is nothing else that constructs this type. The parameter exists because the CLI
    /// conformance contract's stub hooks (CONFORMANCE.md §3: <c>PLAY_STUB_EXIT</c>,
    /// <c>PLAY_STUB_SLEEP_MS</c>) are environment variables, and the scrubbing above blocks them by
    /// design — so the suite that has to exercise "worker <c>failed/resource_limit</c> path" and
    /// "worker 90 s hard-kill backstop test" needs a way past it that the deployed worker does not
    /// have. That the deployed worker does not have it is itself asserted: one test exports
    /// <c>PLAY_STUB_EXIT=5</c> and <c>RENDLIO_FONTS_DIR</c> into the parent process and shows neither
    /// reaches a child run with the default.</para>
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="hardKill"/> is not positive.</exception>
    internal CliRunner(TimeSpan hardKill, IReadOnlyDictionary<string, string>? environment = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(hardKill, TimeSpan.Zero);
        _hardKill = hardKill;
        _environment = environment ?? BuildEnvironment();
    }

    /// <summary>
    /// The exact environment a child receives: <c>RENDLIO_SANDBOX=1</c> plus the allow-listed
    /// bootstrap variables that are actually set on this host.
    /// </summary>
    /// <remarks>
    /// Built from nothing rather than filtered from the parent's block. .NET copies the parent
    /// environment into <see cref="ProcessStartInfo.Environment"/> on first access, so a filter would
    /// have to enumerate and remove — and would then pass through whatever nobody thought to name.
    /// Clearing and adding back cannot have that failure mode.
    /// </remarks>
    /// <returns>The child's environment block, keyed as the platform keys it.</returns>
    internal static IReadOnlyDictionary<string, string> BuildEnvironment()
    {
        // Ordinal-ignore-case on Windows because environment variable names are, and a child handed
        // both `Path` and `PATH` is a case the OS resolves unpredictably.
        Dictionary<string, string> environment = new(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
        {
            [SandboxVariable] = SandboxValue,
        };

        foreach (string name in Allowed())
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
            {
                environment[name] = value;
            }
        }

        return environment;

        static IEnumerable<string> Allowed() =>
            OperatingSystem.IsWindows()
                ? [PathVariable, .. WindowsBootstrapVariables]
                : [PathVariable];
    }

    /// <inheritdoc />
    public async Task<CliResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(workingDirectory);

        var startInfo = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,

            // Redirected so the child's streams never reach the container log: FS-10 §6's human
            // summary is on stderr and names sheets and paths, and FS-16's logging rule forbids
            // content in logs. Redirecting and NOT reading would deadlock on a full pipe, so both
            // are drained below and the result is returned to a caller that does not log it.
            RedirectStandardOutput = true,
            RedirectStandardError = true,

            // The engine reads nothing from stdin in these shapes (the `-` input form is not one of
            // the FS-16 §5 invocations), and an inherited console handle is one more thing a hostile
            // child could block on.
            RedirectStandardInput = false,

            // UTF-8 on the Linux runner the worker actually ships on. Nothing asserts on non-ASCII:
            // a published apphost on Windows writes stderr in the console OEM code page, which is a
            // host property no FS pins (measured by the conformance suite, RE-281).
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };

        foreach (string argument in arguments)
        {
            // ArgumentList, never a joined Arguments string: the OS receives the vector as given, so
            // a path with a space or a quote is passed through rather than re-parsed.
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment.Clear();
        foreach ((string name, string value) in _environment)
        {
            startInfo.Environment[name] = value;
        }

        long startedTicks = Stopwatch.GetTimestamp();
        using var process = new Process { StartInfo = startInfo };
        process.Start();

        // Started before the wait, so neither pipe can fill while the child is still running.
        // CancellationToken.None deliberately: a cancelled read leaves the pipe undrained and the
        // child blocked, and the kill path below is what actually ends the process.
        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        Task<string> standardError = process.StandardError.ReadToEndAsync(CancellationToken.None);

        bool hardKilled = false;
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            deadline.CancelAfter(_hardKill);
            try
            {
                await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Either way the child goes: leaving it running would hold the tmpfs directory step 9
                // is about to delete, and on shutdown it would outlive the replica that started it.
                // entireProcessTree because the engine may itself have spawned something.
                Kill(process);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                await Task.WhenAll(standardOutput, standardError).ConfigureAwait(false);

                // WHICH cancellation it was decides the job's outcome, and the two are opposites.
                // The caller's token means shutdown: the job did not fail, the replica is leaving, and
                // the message must stay on the queue for another replica to pick up — so this
                // propagates rather than becoming a result. Only the deadline is FS-16 §5 step 3's
                // "90 s hard kill as backstop", which is a real, terminal internal_error.
                cancellationToken.ThrowIfCancellationRequested();
                hardKilled = true;
            }
        }

        await Task.WhenAll(standardOutput, standardError).ConfigureAwait(false);
        TimeSpan duration = Stopwatch.GetElapsedTime(startedTicks);

        // A killed process reports a platform-defined exit code (SIGKILL on Unix, the terminate code
        // on Windows) that is not the engine's. The FS-16 §5 step 4 mapping never looks at it —
        // HardKilled is what decides — but a value that could be mistaken for an FS-10 code should not
        // be handed out, so it is normalised to the internal-error code the outcome maps to anyway.
        int exitCode = hardKilled ? ExitCodes.InternalError : process.ExitCode;

        return new CliResult(exitCode, hardKilled, duration, standardError.Result);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Exited between the deadline firing and the kill. The wait below returns immediately.
        }
        catch (NotSupportedException)
        {
            // Documented for a process on a remote computer; unreachable for a local child, and a
            // failure to kill must not become a failure to report the job.
        }
    }
}
