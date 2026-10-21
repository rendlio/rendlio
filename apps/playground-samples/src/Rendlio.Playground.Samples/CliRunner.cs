using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Rendlio.Playground.Samples;

/// <summary>
/// Runs the binary under test — the CLI the worker image carries — the way the worker runs it.
/// </summary>
/// <remarks>
/// <para>The same discipline as
/// <c>apps/cli-conformance/Rendlio.CliConformance.Tests/CliUnderTest.cs</c>, and for the same
/// reason: the environment a child inherits can change its verdict. Every inherited
/// <c>RENDLIO_*</c> and <c>PLAY_*</c> variable is stripped before each run, so a developer with
/// <c>RENDLIO_FONTS_DIR</c> or <c>PLAY_STUB_EXIT</c> exported cannot produce a gallery that differs
/// from the one CI produces. <c>RENDLIO_SANDBOX=1</c> is then set, because that is the
/// environment every worker-shaped invocation runs in (CONFORMANCE.md §1).</para>
/// <para>A published binary path, never <c>dotnet run</c>: the point of this tool is that the
/// gallery comes out of the file the image ships, and swap day replaces exactly that file.</para>
/// <para><b>The file, not the container.</b> This runs the binary as a child process of whatever
/// host the tool itself is running on — in the release pipeline, the CLI directory lifted out of
/// the worker image onto the runner. So the bytes are the image's and the process environment is
/// not, which is inert while the base installs no fonts and the stub renders nothing, and stops
/// being inert at swap day. The trade and the swap-day question are written down in
/// <c>apps/playground-samples/README.md</c> §"Same CLI, not the same environment".</para>
/// </remarks>
internal static class CliRunner
{
    /// <summary>
    /// How long any single invocation may take. Generous against C1's own <c>--timeout 60</c>: a
    /// child that outlives its own budget is a hung process, and the tool has to say so rather
    /// than wait for a CI job timeout that names nothing.
    /// </summary>
    private const int PatienceMilliseconds = 120_000;

    /// <summary>The engine's playground-hardening switch (FS-10 §7, FS-12 §16).</summary>
    private const string SandboxVariable = "RENDLIO_SANDBOX";

    /// <summary>The value <see cref="SandboxVariable"/> is set to.</summary>
    private const string SandboxValue = "1";

    /// <summary>The outcome of one invocation.</summary>
    /// <param name="ExitCode">The process exit code.</param>
    /// <param name="StdErr">Everything the process wrote to stderr (FS-10 §1 puts human text there).</param>
    /// <param name="CommandLine">The invocation, for failure messages.</param>
    internal sealed record Result(int ExitCode, string StdErr, string CommandLine);

    /// <summary>Runs the binary under test.</summary>
    /// <param name="binary">Absolute path of the CLI.</param>
    /// <param name="arguments">The argument vector, exactly as CONFORMANCE.md §1 spells it.</param>
    /// <returns>The exit code and stderr.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="SampleGenerationException">The process did not exit in time.</exception>
    internal static Result Run(string binary, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(binary);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfo = new ProcessStartInfo(binary)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            UseShellExecute = false,
            // UTF-8 because that is what a redirected .NET child writes on Linux, which is where
            // the release pipeline runs. It is NOT a guarantee that non-ASCII survives — a
            // published apphost writes stderr in the console OEM code page on Windows (RE-281) —
            // so nothing here may assert on non-ASCII stderr text, and nothing does: stderr is
            // carried into failure messages and never matched against.
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (string name in InheritedEngineAndLaneVariables())
        {
            startInfo.Environment.Remove(name);
        }

        startInfo.Environment[SandboxVariable] = SandboxValue;

        string commandLine = binary + " " + string.Join(' ', arguments);
        using var process = new Process { StartInfo = startInfo };
        var stderr = new StringBuilder();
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
            throw new SampleGenerationException(
                $"'{commandLine}' did not exit within "
                + $"{PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)} ms — killed.");
        }

        // WaitForExit(int) does not guarantee the async readers have drained; the parameterless
        // overload does, and after the timed wait returned true it cannot block indefinitely.
        process.WaitForExit();

        return new Result(process.ExitCode, stderr.ToString(), commandLine);
    }

    /// <summary>
    /// Every inherited variable that could change a run's outcome: the engine's own family and
    /// this lane's hooks.
    /// </summary>
    /// <returns>The names to strip from the child's environment.</returns>
    private static IEnumerable<string> InheritedEngineAndLaneVariables() =>
        Environment.GetEnvironmentVariables()
            .Keys
            .Cast<string>()
            .Where(static name =>
                name.StartsWith("RENDLIO_", StringComparison.Ordinal)
                || name.StartsWith("PLAY_", StringComparison.Ordinal));
}
