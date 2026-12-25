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
/// <param name="PipedBytes">
/// How many of the bytes handed to <see cref="CliBinary.Spawn"/> reached the child's standard input.
/// Counted after each chunk is flushed onto the pipe, so short of what was handed in means the write
/// really did not get there — which is the one thing that otherwise looks exactly like a pipe that
/// carried the whole input: both leave the child at end of file, and for a workbook both end in the
/// same FS-01 §1.1 refusal.
/// </param>
internal sealed record BinaryRun(int ExitCode, byte[] StandardOutput, byte[] StandardError, int PipedBytes)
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
    /// How much of a piped input is pushed into the child at a time — the framework's own
    /// <c>Stream.CopyTo</c> default, which is also <c>StdinStaging</c>'s read size on the other end.
    /// </summary>
    private const int ChunkBytes = 81_920;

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
    /// Bytes to pipe into the child, or <see langword="null"/> for none. Either way the child's
    /// standard input is a pipe of this method's own that is closed when the bytes — if any — have
    /// been written, never the inherited handle; see the <c>RedirectStandardInput</c> row below for
    /// why that is not an option. Piping is the only way to exercise FS-10 §2's
    /// <c>&lt;input&gt; = -</c> as a user meets it — <c>cat in.xlsx | rendlio sheets convert - -o -</c>
    /// — because an in-process run can hand the host a <see cref="MemoryStream"/> but cannot show
    /// that the real <c>Console.OpenStandardInput</c> is wired to it.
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
        ProcessStartInfo startInfo = StartInfo(args, environment, workingDirectory, inherited);
        string binary = startInfo.FileName;

        return Drain(binary, args, Start(binary, startInfo), standardInput);
    }

    /// <summary>
    /// Everything a run is started with, built without starting one: the resolved binary, the
    /// redirects, the argument list and the composed environment.
    /// </summary>
    /// <param name="args">The arguments, without the executable name.</param>
    /// <param name="environment">The caller's own variables, as <see cref="Spawn"/> takes them.</param>
    /// <param name="workingDirectory">The child's working directory, or <see langword="null"/>.</param>
    /// <param name="inherited">What stands in for the shell's exports, as <see cref="Spawn"/> takes it.</param>
    /// <returns>The start info <see cref="Spawn"/> would run.</returns>
    /// <remarks>
    /// Split out of <see cref="Spawn"/> so that the two decisions taken here which no run can
    /// reveal are assertable: the standard-input redirect below, whose absence is a hang on one
    /// class of host and nothing at all on the hosts this repo gates on, and the order the
    /// environment is composed in. <c>CliProcessContractTests</c> and
    /// <see cref="SpawnedEnvironmentTests"/> hold one each.
    /// </remarks>
    internal static ProcessStartInfo StartInfo(
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string?>? environment = null,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string>? inherited = null)
    {
        string binary = Binary();
        var startInfo = new ProcessStartInfo(binary)
        {
            WorkingDirectory = workingDirectory ?? CliTestPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,

            // Always, including for the invocations that pipe nothing. Inheriting standard input
            // hands the child whatever the test host's happens to be, and one of this project's
            // invocations reads it: `sheets convert -` buffers standard input to end of file
            // (FS-10 §2). Under `dotnet test` from a terminal, vstest does not redirect the host's
            // stdin, so that is an open console handle nobody writes and nobody closes — measured on
            // this build, `sheets convert - -o out.pdf` given one never exits and is killed at
            // PatienceMilliseconds, while the same handle closed exits in under a second. The
            // outcome of a test row would then be a property of the ambient shell.
            //
            // It is a failure no gate here could show: CI (ubuntu-latest), linux-gate's `docker run`
            // and the developer shells all attach the null device, which reads end of file immediately —
            // green everywhere we look and eight red minutes on a developer's terminal, the class
            // CONTRIBUTING.md §"Platform-sensitivity gate" is about. An unwritten pipe, closed, is exactly
            // the end of file every row already assumes.
            RedirectStandardInput = true,
            UseShellExecute = false,

            // Without it a test host that has no console of its own opens one window per run.
            CreateNoWindow = true,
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
        // inherited one, so a row that sets a RENDLIO_* still wins and a row that does not gets nothing
        // of the developer's shell.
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

        return startInfo;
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
            Task<int> writeDrain = Task.Run(() => Pipe(started, toWrite ?? []));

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

            return new BinaryRun(
                started.ExitCode,
                standardOutput.ToArray(),
                standardError.ToArray(),
                writeDrain.GetAwaiter().GetResult());
        }
    }

    /// <summary>
    /// Pushes the piped bytes into the child, closes its standard input, and reports how many bytes
    /// got there.
    /// </summary>
    /// <returns>The count of bytes flushed onto the pipe.</returns>
    private static async Task<int> Pipe(Process started, byte[] toWrite)
    {
        Stream pipe = started.StandardInput.BaseStream;
        int written = 0;

        try
        {
            try
            {
                // Chunk, flush, then count — in that order, so the number describes bytes that
                // reached the pipe rather than bytes handed to a buffer. `BaseStream` is a
                // FileStream with a 4 KiB buffer of its own, so a payload smaller than that reaches
                // the child only when the stream is flushed or closed; counting on the way in would
                // report a full write for bytes that never left this process.
                while (written < toWrite.Length)
                {
                    int wanted = Math.Min(ChunkBytes, toWrite.Length - written);
                    await pipe.WriteAsync(toWrite.AsMemory(written, wanted)).ConfigureAwait(false);
                    await pipe.FlushAsync().ConfigureAwait(false);
                    written += wanted;
                }
            }
            finally
            {
                // End of file, however the write ended — the child is reading to one and a pipe left
                // open is a hang rather than a failed assertion. Inside the outer try because this
                // is the other place a broken pipe surfaces: for a payload that fit in the buffer
                // above, the close is the flush.
                await pipe.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (IOException)
        {
            // Every IOException on this pipe, and the catch is deliberately that wide because it
            // cannot be narrower honestly: a child that has stopped reading breaks the pipe as
            // ERROR_BROKEN_PIPE or ERROR_NO_DATA on Windows and as EPIPE on Linux, and .NET surfaces
            // all three as a plain IOException with a platform-dependent HResult, so a narrowing
            // written here could only be verified on the platform it was written on. What makes that
            // safe is that there is exactly one stream in this method and it goes to a child this
            // class started, so a write failure on it is that child having closed its end — the
            // documented outcome of FS-12 §5's ceiling, which stops the CLI buffering one byte past
            // the limit and is therefore reached by design on the oversize row of every piped
            // fixture. What the caller loses to the swallow it gets back as a count: `written` is
            // how far the write actually got, and a row that means to assert the wiring asserts that
            // rather than reading a refusal that an unwritten pipe would have produced too.
        }

        return written;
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
    /// project are free to move apart. Internal because <c>CliSpecSnapshotTests</c> reads the
    /// FS-10 §8 artifact the build writes beside the binary, and "beside the binary" has to mean
    /// the same directory this type would run the binary from.
    /// </remarks>
    internal static string OutputDirectory()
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
