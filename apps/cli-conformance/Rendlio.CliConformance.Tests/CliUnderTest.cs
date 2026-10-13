using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The binary under test, and how this suite runs it. Selected by <c>CLI_UNDER_TEST</c> (absolute
/// path) with <c>CLI_UNDER_TEST_KIND</c> saying which triggers apply — both deliberately outside
/// the <c>RENDLIO_*</c> family, which belongs to the engine (CONFORMANCE.md header, FS-00 §2).
/// </summary>
/// <remarks>
/// <para>A <em>published</em> binary path from day one, never <c>dotnet run</c>: swap day replaces
/// one file in the worker image, so the suite has to be able to point at any file. When
/// <c>CLI_UNDER_TEST</c> is unset the fallback is the stub's own build output beside this suite's,
/// which is what makes a bare <c>dotnet test apps/apps.sln</c> meaningful on a developer machine.
/// </para>
/// <para>The child's environment is scrubbed of every inherited <c>RENDLIO_*</c> and <c>PLAY_*</c>
/// variable before each run. Without that, a developer with <c>RENDLIO_SANDBOX</c> or
/// <c>PLAY_STUB_EXIT</c> exported would get different exit codes from the same fixture, and the
/// suite would be reporting on their shell rather than on the contract.</para>
/// </remarks>
internal static class CliUnderTest
{
    /// <summary>How long any single invocation may take. T9 sleeps 1.5 s on purpose.</summary>
    private const int PatienceMilliseconds = 60_000;

    /// <summary>The kind of binary this suite's stub triggers are written for.</summary>
    internal const string StubKind = "stub";

    /// <summary>
    /// The other kind: the real CLI. Rows whose CONFORMANCE.md §2 "Real trigger" cell is open skip
    /// against it rather than assert a stub-only trigger — see <see cref="RealLegGaps"/>.
    /// </summary>
    internal const string RealKind = "real";

    /// <summary>The two values <c>CLI_UNDER_TEST_KIND</c> may take (the WI's <c>stub|real</c>).</summary>
    internal static readonly string[] KnownKinds = [StubKind, RealKind];

    /// <summary>
    /// The sandbox acknowledgement variable, and the value CONFORMANCE.md §1's Env column sets it
    /// to on every one of the four shapes.
    /// </summary>
    /// <remarks>
    /// One spelling, because two places need it to agree: <see cref="Run"/> sets it on every
    /// invocation, and
    /// <see cref="InvocationShapeTests.Every_shape_in_section_1_runs_in_the_environment_this_suite_sets"/>
    /// holds that default to the Env cell. A hard-coded literal in each would let the document ask
    /// for one environment while the suite ran another.
    /// </remarks>
    internal const string SandboxVariable = "RENDLIO_SANDBOX";

    /// <summary>The value <see cref="SandboxVariable"/> is set to.</summary>
    internal const string SandboxValue = "1";

    private static readonly Lazy<string> LazyPath = new(Resolve);

    /// <summary>The absolute path of the binary under test.</summary>
    internal static string Path => LazyPath.Value;

    /// <summary>
    /// The value of <c>CLI_UNDER_TEST_KIND</c>, defaulting to <see cref="StubKind"/>. Rows select
    /// their trigger per binary from this (CONFORMANCE.md §3).
    /// </summary>
    internal static string Kind =>
        Environment.GetEnvironmentVariable("CLI_UNDER_TEST_KIND") is { Length: > 0 } kind
            ? kind
            : StubKind;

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
    /// <param name="environment">Extra variables — the <c>PLAY_*</c> stub hooks of §3.</param>
    /// <param name="sandbox">
    /// Whether to set <c>RENDLIO_SANDBOX=1</c>. Every §2 row does, so <see langword="true"/> is the
    /// default; <see langword="false"/> exists so a row can prove the variable is what <em>causes</em>
    /// the sandbox behaviour rather than a constant the binary would report anyway.
    /// </param>
    /// <returns>The exit code and both streams.</returns>
    internal static Result Run(
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string>? environment = null,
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
            // on it would make the swap-day verdict depend on which machine ran it. RE-281.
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

        // Already stripped by the loop above, so "not set" needs no further work here.
        if (sandbox)
        {
            startInfo.Environment[SandboxVariable] = SandboxValue;
        }

        if (environment is not null)
        {
            foreach ((string name, string value) in environment)
            {
                startInfo.Environment[name] = value;
            }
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

    /// <summary>
    /// An environment overlay for a hook that exists only on the stub (CONFORMANCE.md §3). Asserts
    /// the binary under test is the stub before handing the variable over, so pointing
    /// <c>CLI_UNDER_TEST</c> at the real CLI fails those rows loudly instead of sending a
    /// <c>PLAY_*</c> variable to a binary that ignores it and asserting an outcome it never
    /// produces.
    /// </summary>
    /// <remarks>
    /// A test that reaches this on the real leg has forgotten its
    /// <see cref="StubOnlyFactAttribute"/>, which is exactly the case this guard is here for: the
    /// attribute skips the row with the reason CONFORMANCE.md gives, and this catches the row that
    /// does not carry one. Both, not either — <see cref="RealLegRosterTests"/> is the third.
    /// </remarks>
    /// <param name="name">The <c>PLAY_*</c> variable.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The environment overlay for the run.</returns>
    internal static Dictionary<string, string> StubOnlyHook(string name, string value)
    {
        Kind.ShouldBe(
            StubKind,
            $"'{name}' is a stub-only hook, and CLI_UNDER_TEST_KIND says the binary under test is "
            + $"'{Kind}'. A row that uses one needs [StubOnlyFact]/[StubOnlyTheory] so it skips with "
            + "the reason CONFORMANCE.md gives (RealLegGaps) instead of sending a PLAY_* variable to "
            + "a binary that ignores it and asserting an outcome it never produces.");

        return new Dictionary<string, string>(StringComparer.Ordinal) { [name] = value };
    }

    /// <summary>
    /// Asserts the binary under test is the stub, for a test that pins stub-only <em>behaviour</em>
    /// rather than a stub-only hook. Same defence-in-depth role as <see cref="StubOnlyHook"/>: the
    /// attribute is what skips the test on the real leg, and this is what catches one that does not
    /// carry it.
    /// </summary>
    /// <param name="what">What the caller is pinning, named in the failure message.</param>
    internal static void RequireStubBinary(string what) =>
        Kind.ShouldBe(
            StubKind,
            $"{what} is stub-only behaviour recorded in CONFORMANCE.md §2, and "
            + $"CLI_UNDER_TEST_KIND says the binary under test is '{Kind}'. Give the test "
            + "[StubOnlyFact(RealLegGaps.StubFidelityNotes)]: the real CLI's authority for the same "
            + "ground is the engine's own SEC-sandbox-options fixture (FS-12 §16).");

    /// <summary>
    /// Every inherited variable that could change a run's verdict: the engine's own family and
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

    /// <summary>
    /// <c>CLI_UNDER_TEST</c> when set, otherwise the stub's build output beside this suite's own.
    /// Never falls back silently to "not found": a suite that cannot locate its binary must fail,
    /// not skip, because a skipped contract reads as a kept one.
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

        // bin/<Configuration>/<TFM>/ is pinned repo-wide by Directory.Build.props (FS-00 §5), and
        // both projects are net10.0 members of apps/apps.sln, so the stub's output sits at the
        // same Configuration and TFM as this suite's.
        DirectoryInfo tfm = new(AppContext.BaseDirectory);
        DirectoryInfo configuration = Parent(tfm, "the Configuration directory");
        DirectoryInfo bin = Parent(configuration, "bin");
        DirectoryInfo project = Parent(bin, "the test project directory");
        DirectoryInfo laneDirectory = Parent(project, "apps/cli-conformance");
        DirectoryInfo apps = Parent(laneDirectory, "apps");

        bin.Name.ShouldBe("bin", $"Unexpected output layout under '{AppContext.BaseDirectory}'.");
        apps.Name.ShouldBe("apps", $"Unexpected output layout under '{AppContext.BaseDirectory}'.");

        string fallback = System.IO.Path.Combine(
            apps.FullName,
            "stub-cli",
            "bin",
            configuration.Name,
            tfm.Name,
            OperatingSystem.IsWindows() ? "rendlio.exe" : "rendlio");

        File.Exists(fallback).ShouldBeTrue(
            $"CLI_UNDER_TEST is unset and the stub's own binary is not at '{fallback}'. Build "
            + "apps/apps.sln first, or export CLI_UNDER_TEST with an absolute path to the binary "
            + "under test (which is what apps-ci.yml does).");

        return fallback;
    }

    private static DirectoryInfo Parent(DirectoryInfo directory, string expected) =>
        directory.Parent
        ?? throw new InvalidOperationException(
            $"'{directory.FullName}' has no parent, so {expected} cannot be resolved.");
}
