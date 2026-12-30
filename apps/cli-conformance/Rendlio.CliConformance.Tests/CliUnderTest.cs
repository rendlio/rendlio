using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The binary under test, and how this suite runs it: <c>CLI_UNDER_TEST</c>, an absolute path, else the
/// engine's own build output of the configuration this suite was built in.
/// </summary>
/// <remarks>
/// The child gets none of the <c>RENDLIO_*</c> variables of the shell it is started from: they change
/// exit codes, and the suite would report on the shell.
/// </remarks>
internal static class CliUnderTest
{
    /// <summary>How long any single invocation may take.</summary>
    private const int PatienceMilliseconds = 60_000;

    /// <summary>The variable that switches the sandbox on (FS-12 §16).</summary>
    internal const string SandboxVariable = "RENDLIO_SANDBOX";

    /// <summary>The value <see cref="SandboxVariable"/> is set to.</summary>
    internal const string SandboxValue = "1";

    private static readonly Lazy<string> LazyPath = new(Resolve);

    /// <summary>The absolute path of the binary under test.</summary>
    internal static string Path => LazyPath.Value;

    /// <summary>The outcome of one invocation.</summary>
    /// <param name="ExitCode">The process exit code.</param>
    /// <param name="StdOut">Everything the process wrote to stdout.</param>
    /// <param name="StdErr">Everything the process wrote to stderr.</param>
    /// <param name="CommandLine">The invocation, for failure messages.</param>
    internal sealed record Result(int ExitCode, string StdOut, string StdErr, string CommandLine);

    /// <summary>
    /// Runs the binary under test. <c>RENDLIO_SANDBOX=1</c> is set on every row (CONFORMANCE.md
    /// §1), so it is the default here rather than repeated at each call site.
    /// </summary>
    /// <param name="arguments">The argument vector, exactly as CONFORMANCE.md §1 spells it.</param>
    /// <param name="sandbox">
    /// Whether to set <c>RENDLIO_SANDBOX=1</c>. Every §2 row does, so <see langword="true"/> is the
    /// default; <see langword="false"/> exists so a row can prove the variable is what <em>causes</em>
    /// the sandbox behaviour rather than a constant the binary would report anyway.
    /// </param>
    /// <returns>The exit code and both streams.</returns>
    internal static Result Run(
        IReadOnlyList<string> arguments,
        bool sandbox = true)
    {
        var startInfo = new ProcessStartInfo(Path)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            UseShellExecute = false,
            // UTF-8 because that is what a redirected .NET child writes on the Linux CI leg, and
            // what any binary that sets its own console encoding writes everywhere.
            //
            // It is NOT a guarantee that non-ASCII survives, and no assertion may assume it does:
            // measured on Windows, the PUBLISHED apphost writes stderr in the console OEM code page
            // (CP850/437), under both file and pipe redirection, so the `→` and ` · ` of the
            // FS-10 §6 summary line decode to U+FFFD here. `dotnet run` does not reproduce it —
            // the SDK host forces UTF-8 — which is why a manual smoke looks fine while the
            // published binary does not. EVERY stderr assertion in this suite is therefore an
            // ASCII substring on purpose. A binary's console encoding is a host property no FS
            // pins, so it is not part of the CLI contract this suite exists to police; asserting
            // on it would make the verdict depend on which machine ran it. RE-281.
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (string name in InheritedVariables())
        {
            startInfo.Environment.Remove(name);
        }

        // Already stripped by the loop above, so "not set" needs no further work here.
        if (sandbox)
        {
            startInfo.Environment[SandboxVariable] = SandboxValue;
        }

        string commandLine = $"{Path} {string.Join(' ', arguments)}";
        using var process = new Process { StartInfo = startInfo };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                stdout.AppendLine(e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                stderr.AppendLine(e.Data);
            }
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        if (!process.WaitForExit(PatienceMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail(
                $"'{commandLine}' did not exit within "
                + $"{PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)} ms — killed.");
        }

        // WaitForExit(int) does not guarantee the async readers have drained; the parameterless
        // overload does, and after the timed wait returned true it cannot block indefinitely.
        process.WaitForExit();

        return new Result(process.ExitCode, stdout.ToString(), stderr.ToString(), commandLine);
    }

    /// <summary>Every inherited variable that could change a run's verdict.</summary>
    /// <returns>The names to strip from the child's environment.</returns>
    private static IEnumerable<string> InheritedVariables() =>
        Environment.GetEnvironmentVariables()
            .Keys
            .Cast<string>()
            .Where(static name => name.StartsWith("RENDLIO_", StringComparison.Ordinal));

    /// <summary>
    /// <c>CLI_UNDER_TEST</c> when set, otherwise the engine's build output. A suite that cannot find its
    /// binary fails and does not skip, because a skipped contract reads as a kept one.
    /// </summary>
    /// <returns>The absolute path of an existing file.</returns>
    private static string Resolve()
    {
        string? configured = Environment.GetEnvironmentVariable("CLI_UNDER_TEST");
        if (configured is { Length: > 0 })
        {
            File.Exists(configured).ShouldBeTrue(
                $"CLI_UNDER_TEST points at '{configured}', which does not exist.");
            return System.IO.Path.GetFullPath(configured);
        }

        // bin/<Configuration>/<TFM>/ is pinned for the whole repository by Directory.Build.props.
        DirectoryInfo framework = new(AppContext.BaseDirectory);
        string built = System.IO.Path.Combine(
            RepoPaths.Root,
            "src",
            "Rendlio.Cli",
            "bin",
            framework.Parent!.Name,
            framework.Name,
            OperatingSystem.IsWindows() ? "Rendlio.Cli.exe" : "Rendlio.Cli");

        File.Exists(built).ShouldBeTrue(
            $"CLI_UNDER_TEST is unset and there is no command at '{built}'. Build rendlio.sln in the same "
            + "configuration first, or set CLI_UNDER_TEST to the binary under test.");

        return built;
    }
}
