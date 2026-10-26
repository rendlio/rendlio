using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §1's stream discipline and FS-10 §4's exit codes, observed on the built binary — a real
/// process, its real exit status, and the bytes it actually put on each stream.
/// <para>
/// Every other test in this project drives <see cref="RendlioCli.Run"/> in process with a
/// <see cref="StringWriter"/>, which is the right place to assert routing and is blind to exactly
/// two things:
/// </para>
/// <list type="number">
/// <item>
/// <b>The exit code the process returns.</b> <c>Program.cs</c> is one statement —
/// <c>return RendlioCli.Run(args, Console.Error);</c> — and dropping the <c>return</c> from it
/// still compiles, because a call is a valid top-level statement. The binary would then exit 0 for
/// every usage error FS-10 §4 gives exit 3, and the whole in-process suite would stay green,
/// because none of it ever asks the process what it returned.
/// </item>
/// <item>
/// <b>The bytes on the wire.</b> A <see cref="StringWriter"/> records characters. FS-10 §1's
/// promise is that <b>stdout carries no bytes at all</b> unless a document is being written, and
/// <c>docs/DEVELOPMENT.md</c> §6 row 5 makes the encoding of redirected stderr differ between
/// the two platforms this repo gates on. Both are facts about a process and cannot be observed
/// from inside one.
/// </item>
/// </list>
/// <para>
/// So this file is deliberately thin: it spawns the built binary for a handful of invocations and
/// asserts the process-level half, leaving every claim about <em>what</em> is printed to the
/// in-process tests that can make it precisely.
/// </para>
/// </summary>
public sealed class CliProcessContractTests
{
    /// <summary>Exit 0 — FS-09 §4's success row, which <c>--version</c> takes.</summary>
    private const int Ok = 0;

    /// <summary>Exit 3 — FS-10 §4's invalid usage.</summary>
    private const int InvalidUsage = 3;

    /// <summary>
    /// How long one invocation may take before it is a hang rather than a slow box. Same name and
    /// same ceiling as <c>PlatformSensitivityGateTests</c> and <c>ReleaseDateStampPlumbingTests</c>,
    /// which spawn children from this same project; printing a usage block costs milliseconds.
    /// </summary>
    private const int PatienceMilliseconds = 120_000;

    /// <summary>The last character of ASCII (<c>docs/DEVELOPMENT.md</c> §6 row 5).</summary>
    private const byte LastAscii = 0x7F;

    /// <summary>
    /// One invocation per branch of the grammar that this build can answer without touching a
    /// file: the banner both ways, each class of usage error, and an interim refusal.
    /// </summary>
    /// <remarks>
    /// None of these reads or writes anything — <c>convert</c> refuses before it opens its input —
    /// so the set is safe to run inside <c>dotnet test</c>.
    /// </remarks>
    public static TheoryData<string[]> Invocations { get; } = new()
    {
        Array.Empty<string>(),
        new[] { "--version" },
        new[] { "sheets" },
        new[] { "sheets", "version" },
        new[] { "sheets", "renderise" },
        new[] { "convert", "in.xlsx" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf", "--nope" },
    };

    /// <summary>
    /// The muxer that launched this test host, for the fallback path below. Same resolution as
    /// <c>ReleaseDateStampPlumbingTests</c>, so both spawn under the <c>global.json</c>-pinned SDK.
    /// </summary>
    private static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>
    /// One run per distinct command line. Spawning is the expensive part of these assertions and
    /// three of them ask about the same invocation, so the process runs once and the answers are
    /// read three times.
    /// </summary>
    private static ConcurrentDictionary<string, BinaryRun> Runs { get; } = new(StringComparer.Ordinal);

    [Theory]
    [MemberData(nameof(Invocations))]
    public void The_exit_code_the_process_returns_is_the_one_the_entry_point_computed(string[] args)
    {
        BinaryRun spawned = Run(args);

        spawned.ExitCode.ShouldBe(
            CliRun.Of(args).ExitCode,
            $"'rendlio {string.Join(' ', args)}' exited {spawned.ExitCode} and RendlioCli.Run "
            + "answered something else, so Program.cs is not returning what it computed. That file "
            + "is one statement and dropping its 'return' still compiles, which would exit 0 for "
            + "every usage error FS-10 §4 gives exit 3 with nothing else in this suite noticing.");
    }

    [Theory]
    [MemberData(nameof(Invocations))]
    public void Standard_output_carries_no_bytes_at_all(string[] args)
    {
        BinaryRun spawned = Run(args);

        spawned.StandardOutput.ShouldBeEmpty(
            $"'rendlio {string.Join(' ', args)}' wrote {spawned.StandardOutput.Length} byte(s) to "
            + "standard output: "
            + Preview(spawned.StandardOutput)
            + ". FS-10 §1 reserves stdout for document bytes under '-o -', and none of these "
            + "invocations writes a document — a byte here corrupts the piped output of "
            + "'cat in.xlsx | rendlio sheets convert - -o - > out.pdf'.");
    }

    [Theory]
    [MemberData(nameof(Invocations))]
    public void Every_byte_on_standard_error_is_ascii(string[] args)
    {
        BinaryRun spawned = Run(args);

        byte[] outside = [.. spawned.StandardError.Where(static value => value > LastAscii).Distinct()];

        outside.ShouldBeEmpty(
            $"'rendlio {string.Join(' ', args)}' put {outside.Length} non-ASCII byte value(s) on "
            + "standard error. A binary writes redirected stderr in the console's OEM code page on "
            + "Windows and UTF-8 on Linux (docs/DEVELOPMENT.md §6 row 5), so those bytes read "
            + "correctly on one platform and as mojibake on the other. The in-process ASCII test "
            + "sees characters; this one sees what was encoded.");
    }

    [Theory]
    [MemberData(nameof(Invocations))]
    public void Standard_error_carries_exactly_what_the_entry_point_wrote(string[] args)
    {
        // The routing half, from outside: FS-10 §1 sends every human and diagnostic line to stderr,
        // so the stream has to carry the whole of what Run wrote to its writer and nothing besides.
        BinaryRun spawned = Run(args);

        spawned.Diagnostics.ShouldBe(
            CliRun.Of(args).Diagnostics,
            $"'rendlio {string.Join(' ', args)}' put something other than RendlioCli.Run's own "
            + "output on standard error. Either Program.cs is not handing Console.Error in, or "
            + "something else in the process is writing to the stream FS-10 §1 gives to the user.");
    }

    [Fact]
    public void A_usage_error_exits_3_with_the_usage_block_on_standard_error()
    {
        // The two codes asserted as literals rather than against the in-process run, which would be
        // satisfied by both halves being wrong together.
        BinaryRun spawned = Run([]);

        spawned.ExitCode.ShouldBe(InvalidUsage);
        spawned.Diagnostics.ShouldContain("usage: rendlio sheets <command>");
        spawned.StandardOutput.ShouldBeEmpty();
    }

    [Fact]
    public void The_version_flag_exits_0_with_the_banner_on_standard_error()
    {
        BinaryRun spawned = Run(["--version"]);

        spawned.ExitCode.ShouldBe(Ok);
        spawned.Diagnostics.Trim().ShouldBe(VersionBanner.Line);
        spawned.StandardOutput.ShouldBeEmpty(
            "the banner is human text, so FS-10 §1 puts it on stderr — a version banner on stdout "
            + "is the classic way a pipeline ends up with a document that starts with a greeting.");
    }

    /// <summary>The run for one command line, spawned once and remembered.</summary>
    private static BinaryRun Run(string[] args) =>
        Runs.GetOrAdd(string.Join(' ', args), _ => Spawn(args));

    private static BinaryRun Spawn(string[] args)
    {
        string binary = Binary();
        var startInfo = new ProcessStartInfo(binary)
        {
            WorkingDirectory = CliTestPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        if (string.Equals(binary, DotnetHost, StringComparison.Ordinal))
        {
            // The app host runs its own assembly; the muxer has to be told which one. Handing the
            // path to the app host instead would make it the command line's first argument, which
            // is an unknown-argument usage error — one this file's own assertions caught.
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

        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException($"Could not start '{binary}'.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                $"'{binary}' could not be executed. It is this repo's own build output, so a "
                + "failure here is a build-layout change rather than a missing tool.",
                exception);
        }

        using (process)
        {
            using var standardOutput = new MemoryStream();
            using var standardError = new MemoryStream();

            // Both pipes go to a reader BEFORE the wait, and the wait is bounded. Draining them in
            // turn — one to the end, then the other, then an unbounded WaitForExit() — is the
            // redirect-deadlock shape: a child that fills the second pipe while this thread sits in
            // the first never exits, so the first never closes and neither read returns. A child
            // that hangs hangs the TEST HOST, and a stopped host is TRN003/004/005 — a
            // whole-solution re-run that carries no verdict at all (CONTRIBUTING.md,
            // tools/test-gate/README.md §"Why a host stops"). Bounded, the same wedge is one red
            // row naming this test and the process it could not finish. Same shape as
            // PlatformSensitivityGateTests.Translate, which spawns from this same project.
            Task outDrain = process.StandardOutput.BaseStream.CopyToAsync(standardOutput);
            Task errDrain = process.StandardError.BaseStream.CopyToAsync(standardError);

            if (!process.WaitForExit(PatienceMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail(
                    $"'{binary} {string.Join(' ', args)}' did not exit within "
                    + PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)
                    + " ms and was killed. Printing a usage block costs milliseconds, so the "
                    + "ceiling is a diagnosis and not a measurement of anything.");
            }

            outDrain.GetAwaiter().GetResult();
            errDrain.GetAwaiter().GetResult();

            return new BinaryRun(process.ExitCode, standardOutput.ToArray(), standardError.ToArray());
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
    /// Derived from this assembly's own location rather than hard-coded, so the Debug run on this
    /// box and the Release run in the Linux container each find their own build.
    /// <c>RepoBuildConfigurationTests</c> pins the <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/</c>
    /// layout this reads, and the TFM is resolved rather than assumed because the CLI and this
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

    /// <summary>The first bytes of a stream, for a failure message.</summary>
    private static string Preview(byte[] bytes) =>
        bytes.Length == 0 ? "<empty>" : $"'{Encoding.UTF8.GetString(bytes[..Math.Min(bytes.Length, 200)])}'";

    /// <summary>
    /// One invocation of the built binary: what it returned, and every byte it wrote to each
    /// stream.
    /// </summary>
    /// <param name="ExitCode">The process exit code.</param>
    /// <param name="StandardOutput">Standard output, raw — the stream FS-10 §1 reserves.</param>
    /// <param name="StandardError">Standard error, raw.</param>
    private sealed record BinaryRun(int ExitCode, byte[] StandardOutput, byte[] StandardError)
    {
        /// <summary>Standard error as text, newlines normalised to LF as <c>CliRun</c> does.</summary>
        internal string Diagnostics =>
            Encoding.UTF8.GetString(StandardError).Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
