using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Rendlio.Cli.Tests;

/// <summary>
/// One invocation of the built binary: what it returned, and every byte it wrote to each stream.
/// </summary>
/// <param name="ExitCode">The process exit code.</param>
/// <param name="StandardOutput">Standard output, raw — the stream FS-10 §1 reserves.</param>
/// <param name="StandardError">Standard error, raw.</param>
internal sealed record BinaryRun(int ExitCode, byte[] StandardOutput, byte[] StandardError)
{
    /// <summary>Standard error as text, newlines normalised to LF as <c>CliRun</c> does.</summary>
    internal string Diagnostics =>
        Encoding.UTF8.GetString(StandardError).Replace("\r\n", "\n", StringComparison.Ordinal);
}

/// <summary>
/// Spawns this repo's own <c>rendlio</c> and reports what the operating system saw.
/// </summary>
/// <remarks>
/// <para>
/// Every other kind of test in this project drives <see cref="RendlioCli.Run(IReadOnlyList{string}, TextWriter)"/> in process with a
/// <see cref="StringWriter"/>, which is the right place to assert routing and is blind to exactly
/// two things: the exit code the <em>process</em> returns, and the <em>bytes</em> on each stream.
/// <c>CliProcessContractTests</c> sets out why both matter. This type is the spawning half, in one
/// place, because more than one file needs it — and a second copy of a redirect-drain loop is a
/// second chance to write the deadlock.
/// </para>
/// <para>
/// It also accepts an environment, which is what an FS-10 §7 row costs to assert: precedence is
/// flag &gt; env &gt; default, and an in-process test cannot set a variable for one run without
/// setting it for every test sharing the host.
/// </para>
/// <para>
/// <strong>Every inherited <c>RENDLIO_*</c> variable is removed before the caller's own are
/// applied</strong>, so these rows report on the CLI's contract and not on the shell that started
/// the test host: a variable exported in a developer's shell must not change what a spawned
/// conversion does. The conformance suite's <c>CliUnderTest</c> strips the same
/// family for the same reason, in its own remarks.
/// </para>
/// </remarks>
internal static class CliBinary
{
    /// <summary>
    /// How long one invocation may take before it is a hang rather than a slow box. Same name and
    /// same ceiling as <c>PlatformSensitivityGateTests</c> and <c>ReleaseDateStampPlumbingTests</c>,
    /// which spawn children from this same project.
    /// </summary>
    internal const int PatienceMilliseconds = 120_000;

    /// <summary>
    /// The environment namespace FS-00 §2 gives the engine, and the whole of what a spawned row
    /// inherits and must not: one name means one thing in every Rendlio binary, so any variable
    /// under this prefix is something the CLI under test may read.
    /// </summary>
    internal const string EngineVariablePrefix = "RENDLIO_";

    /// <summary>
    /// The muxer that launched this test host. Same resolution as
    /// <c>ReleaseDateStampPlumbingTests</c>, so both spawn under the <c>global.json</c>-pinned SDK.
    /// </summary>
    private static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>Runs the binary once.</summary>
    /// <param name="args">The arguments, without the executable name.</param>
    /// <param name="environment">
    /// Variables to set for this run only, or <see langword="null"/> for none. A value of
    /// <see langword="null"/> removes the variable from the child.
    /// </param>
    /// <param name="workingDirectory">
    /// The child's working directory, or <see langword="null"/> for the repo root.
    /// </param>
    /// <param name="standardInput">
    /// Bytes to pipe into the child, or <see langword="null"/> to leave standard input inherited.
    /// This is the only way to exercise FS-10 §2's <c>&lt;input&gt; = -</c> as a user meets it —
    /// <c>cat in.xlsx | rendlio sheets convert - -o -</c> — because an in-process run can hand the
    /// host a <see cref="MemoryStream"/> but cannot show that the real
    /// <c>Console.OpenStandardInput</c> is wired to it.
    /// </param>
    /// <param name="inherited">
    /// Variables to place in the child's environment <em>before</em> the <c>RENDLIO_*</c> scrub, as
    /// if the shell that started this test host had exported them. Only
    /// <see cref="SpawnedEnvironmentTests"/> passes one, because the scrub cannot be observed any
    /// other way: the alternative is setting a variable in this process, which sets it for every
    /// test sharing it.
    /// </param>
    /// <returns>The run.</returns>
    internal static BinaryRun Spawn(
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string?>? environment = null,
        string? workingDirectory = null,
        byte[]? standardInput = null,
        IReadOnlyDictionary<string, string>? inherited = null)
    {
        string binary = Binary();
        var startInfo = new ProcessStartInfo(binary)
        {
            WorkingDirectory = workingDirectory ?? CliTestPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = standardInput is not null,
            UseShellExecute = false,
        };

        if (string.Equals(binary, DotnetHost, StringComparison.Ordinal))
        {
            // The app host runs its own assembly; the muxer has to be told which one. Handing the
            // path to the app host instead would make it the command line's first argument, which
            // is an unknown-argument usage error — one this project's own assertions caught.
            startInfo.ArgumentList.Add(AssemblyPath());
        }

        foreach (string arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        // Nothing the host itself might print may reach the streams under test.
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";

        foreach ((string name, string value) in inherited ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        // The scrub, before the caller's own variables and after everything that stands in for an
        // inherited one, so a row that sets a RENDLIO_* still wins and a row that does not gets the
        // FS-15 §4 order with nothing of the developer's shell in it.
        foreach (string name in InheritedEngineVariables(startInfo.Environment))
        {
            startInfo.Environment.Remove(name);
        }

        foreach ((string name, string? value) in environment ?? new Dictionary<string, string?>())
        {
            if (value is null)
            {
                startInfo.Environment.Remove(name);
            }
            else
            {
                startInfo.Environment[name] = value;
            }
        }

        return Drain(binary, args, Start(binary, startInfo), standardInput);
    }

    /// <summary>
    /// Every <see cref="EngineVariablePrefix"/> name in a child's environment, as a list because
    /// the caller removes them from the dictionary it was read from.
    /// </summary>
    /// <param name="environment">The child's environment, copied from this process's.</param>
    /// <returns>The names to remove.</returns>
    /// <remarks>
    /// Case-insensitively, unlike <c>CliUnderTest</c>'s otherwise identical filter: an environment
    /// block is case-insensitive on Windows, so a lower-case <c>rendlio_timeout</c> exported there
    /// is the same variable the child reads. On Unix it is a different variable that no Rendlio
    /// binary reads at all, and removing it from a child changes nothing.
    /// </remarks>
    private static List<string> InheritedEngineVariables(IDictionary<string, string?> environment) =>
        [.. environment.Keys.Where(static name =>
            name.StartsWith(EngineVariablePrefix, StringComparison.OrdinalIgnoreCase))];

    private static Process Start(string binary, ProcessStartInfo startInfo)
    {
        try
        {
            return Process.Start(startInfo)
                ?? throw new InvalidOperationException($"Could not start '{binary}'.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                $"'{binary}' could not be executed. It is this repo's own build output, so a "
                + "failure here is a build-layout change rather than a missing tool.",
                exception);
        }
    }

    private static BinaryRun Drain(
        string binary,
        IReadOnlyList<string> args,
        Process started,
        byte[]? toWrite)
    {
        using (started)
        {
            using var standardOutput = new MemoryStream();
            using var standardError = new MemoryStream();

            // The write goes on its own task for the same reason the two reads do: a child that
            // fills its stdout pipe while this thread is still pushing bytes into its stdin never
            // drains either, and both sides block forever. Closing the pipe afterwards is what a
            // real `cat in.xlsx |` does at end of file, and it is what tells the buffering loop in
            // StdinStaging to stop reading.
            Task writeDrain = toWrite is null ? Task.CompletedTask : Task.Run(async () =>
            {
                await using Stream pipe = started.StandardInput.BaseStream;
                try
                {
                    await pipe.WriteAsync(toWrite).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    // The child stopped reading and closed its end. That is a documented outcome
                    // and not a failure: FS-12 §5's file-size ceiling is what makes the CLI stop
                    // buffering one byte past the limit, so the oversize row of every piped fixture
                    // reaches this by design. Anything that is not a broken pipe still propagates.
                }
            });

            // Both pipes go to a reader BEFORE the wait, and the wait is bounded. Draining them in
            // turn — one to the end, then the other, then an unbounded WaitForExit() — is the
            // redirect-deadlock shape: a child that fills the second pipe while this thread sits in
            // the first never exits, so the first never closes and neither read returns. A child
            // that hangs hangs the TEST HOST, and a stopped host is TRN003/004/005 — a
            // whole-solution re-run that carries no verdict at all (CONTRIBUTING.md,
            // tools/test-gate/README.md §"Why a host stops"). Bounded, the same wedge is one red
            // row naming this test and the process it could not finish.
            Task outDrain = started.StandardOutput.BaseStream.CopyToAsync(standardOutput);
            Task errDrain = started.StandardError.BaseStream.CopyToAsync(standardError);

            if (!started.WaitForExit(PatienceMilliseconds))
            {
                started.Kill(entireProcessTree: true);
                Assert.Fail(
                    $"'{binary} {string.Join(' ', args)}' did not exit within "
                    + PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)
                    + " ms and was killed. Everything this build's CLI does is bounded by the "
                    + "FS-12 governor or costs milliseconds, so the ceiling is a diagnosis and "
                    + "not a measurement of anything.");
            }

            outDrain.GetAwaiter().GetResult();
            errDrain.GetAwaiter().GetResult();
            writeDrain.GetAwaiter().GetResult();

            return new BinaryRun(started.ExitCode, standardOutput.ToArray(), standardError.ToArray());
        }
    }

    /// <summary>
    /// The binary to run: this repo's app host when the build produced one, else the muxer with
    /// the assembly as its first argument.
    /// </summary>
    private static string Binary()
    {
        string appHost = Path.Combine(
            OutputDirectory(),
            OperatingSystem.IsWindows() ? "Rendlio.Cli.exe" : "Rendlio.Cli");

        return File.Exists(appHost) ? appHost : DotnetHost;
    }

    /// <summary>The built assembly, for the muxer path.</summary>
    private static string AssemblyPath()
    {
        string assembly = Path.Combine(OutputDirectory(), "Rendlio.Cli.dll");
        File.Exists(assembly).ShouldBeTrue(
            $"'{assembly}' is missing. This project references Rendlio.Cli, so any build that "
            + "produced these tests produced it too.");

        return assembly;
    }

    /// <summary>
    /// The CLI's output directory for the configuration this test assembly was built in.
    /// </summary>
    /// <remarks>
    /// Derived from this assembly's own location rather than hard-coded, so the Debug run on a dev
    /// box and the Release run in the Linux container each find their own build.
    /// <c>RepoBuildConfigurationTests</c> pins the <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/</c>
    /// layout this reads, and the TFM is resolved rather than assumed because the CLI and the test
    /// project are free to move apart.
    /// </remarks>
    private static string OutputDirectory()
    {
        string[] segments = Path.GetRelativePath(CliTestPaths.Root, AppContext.BaseDirectory).Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        int bin = Array.FindLastIndex(
            segments,
            static segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase));
        Assert.True(bin >= 0 && bin + 1 < segments.Length, $"'{AppContext.BaseDirectory}' is not a bin/ path.");

        string built = Path.Combine(CliTestPaths.Root, "src", "Rendlio.Cli", "bin", segments[bin + 1]);
        Directory.Exists(built).ShouldBeTrue(
            $"'{built}' does not exist, so this configuration's CLI was never built.");

        string[] frameworks = [.. Directory.EnumerateDirectories(built)];
        string wanted = bin + 2 < segments.Length ? segments[bin + 2] : string.Empty;

        string? sameFramework = frameworks.FirstOrDefault(candidate => string.Equals(
            Path.GetFileName(candidate),
            wanted,
            StringComparison.OrdinalIgnoreCase));

        return sameFramework
            ?? (frameworks.Length == 1
                ? frameworks[0]
                : throw new InvalidOperationException(
                    $"'{built}' holds {frameworks.Length} framework directories and none is "
                    + $"'{wanted}', so which build to run is ambiguous."));
    }
}
