using System.IO.Compression;
using System.Text;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The binary these tests point <c>PLAY_CLI_CONVERT</c> / <c>PLAY_CLI_DIAGNOSE</c> at, and the inputs
/// that make it take each FS-10 §4 exit path.
/// </summary>
/// <remarks>
/// <para>Resolved at run time and never through a <c>ProjectReference</c>, the same decision the CLI
/// conformance suite made: at swap day the worker runs the real CLI, and a suite that had compiled one
/// particular binary into itself could not be pointed at the other. <c>PLAY_CLI_CONVERT</c> wins when
/// it is set, which is also how these tests would run against the real binary; the fallback is the
/// stub's own build output beside this suite's, which is what makes a bare
/// <c>dotnet test apps/apps.sln</c> meaningful.</para>
/// <para>The hooks below are stub-only by construction and documented as such in CONFORMANCE.md §3,
/// which names this suite as their consumer ("worker tests of the exit-1 <c>done</c> path", "worker
/// <c>failed/resource_limit</c> path", "worker 90 s hard-kill backstop test"). The real CLI reads no
/// <c>PLAY_*</c> variable, so a row that uses one is a row that only means something against the stub.
/// </para>
/// </remarks>
internal static class StubCli
{
    /// <summary>Forces an exit path: <c>1</c>, <c>2</c>, <c>4</c> or <c>5</c> (CONFORMANCE.md §3).</summary>
    internal const string ExitHook = "PLAY_STUB_EXIT";

    /// <summary>Sleeps this many milliseconds before finishing, so a timeout can genuinely fire.</summary>
    internal const string SleepHook = "PLAY_STUB_SLEEP_MS";

    private static readonly Lazy<string> LazyPath = new(Resolve);

    /// <summary>The absolute path of the binary under test.</summary>
    internal static string Path => LazyPath.Value;

    /// <summary>
    /// The <c>LastWriteTime</c> every entry of <see cref="ValidWorkbook"/> is stamped with.
    /// </summary>
    /// <remarks>
    /// <para><b>Fixed, and it has to be.</b> <see cref="ZipArchive"/> defaults an entry's
    /// <c>LastWriteTime</c> to the current instant and writes it into the local and central headers, so
    /// two calls to <see cref="ValidWorkbook"/> either side of a second boundary return <em>different
    /// bytes</em>. Every row that put the workbook somewhere and then compared it against a freshly
    /// built one was therefore a coin flip on a two-second-long test — measured, not supposed: the
    /// FS-16 §3.1 corpus row failed roughly one run in three before this was pinned.</para>
    /// <para>FS-16 §4's own example instant, so the fixture and the message fixtures read the same. Any
    /// value in the DOS range (1980–2107) would do; a varying one would not.</para>
    /// </remarks>
    internal static readonly DateTimeOffset FixtureInstant = new(2026, 8, 19, 9, 15, 0, TimeSpan.Zero);

    /// <summary>
    /// A minimal workbook the stub accepts: a ZIP whose <c>xl/workbook.xml</c> declares two sheets.
    /// </summary>
    /// <remarks>
    /// Built here rather than read from <c>apps/cli-conformance/fixtures/</c>. Two reasons: this suite
    /// stays hermetic — no file beside it can go missing or drift — and the bytes are the stub's actual
    /// acceptance criteria (magic <c>PK</c>, an <c>xl/workbook.xml</c>, at least one <c>sheet</c>
    /// element), so the fixture states them rather than hiding them in a binary.
    /// </remarks>
    /// <returns>The workbook bytes. Identical on every call — see <see cref="FixtureInstant"/>.</returns>
    internal static byte[] ValidWorkbook()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.CreateEntry("xl/workbook.xml");
            entry.LastWriteTime = FixtureInstant;

            using Stream content = entry.Open();
            content.Write(Encoding.UTF8.GetBytes(
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                          xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Summary" sheetId="1" r:id="rId1"/><sheet name="Data" sheetId="2" r:id="rId2"/></sheets>
                </workbook>
                """));
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Bytes that are not a ZIP container, so the CLI answers FS-10 §4 exit 3 on its own terms.
    /// </summary>
    /// <remarks>
    /// The one exit path with no hook, and it does not need one: CONFORMANCE.md row T4 uses the same
    /// class of input against both binaries ("same file (magic check)" / "same file (FS-01 W1001)"), so
    /// the worker's <c>failed/invalid_input</c> row is one that will still mean something at swap day.
    /// </remarks>
    /// <returns>Bytes no reader will accept.</returns>
    internal static byte[] NotAWorkbook() => Encoding.ASCII.GetBytes("this is not a spreadsheet");

    /// <summary>The environment for a run, with the stub hooks the worker's scrubbing would block.</summary>
    /// <param name="hooks">Hook names and values.</param>
    /// <returns>The child environment: what the worker builds, plus the hooks.</returns>
    internal static IReadOnlyDictionary<string, string> WithHooks(params (string Name, string Value)[] hooks)
    {
        ArgumentNullException.ThrowIfNull(hooks);

        Dictionary<string, string> environment = new(
            Rendlio.Playground.Worker.Cli.CliRunner.BuildEnvironment(),
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        foreach ((string name, string value) in hooks)
        {
            environment[name] = value;
        }

        return environment;
    }

    /// <summary>
    /// <c>PLAY_CLI_CONVERT</c> when set, otherwise the stub's build output beside this suite's own.
    /// </summary>
    /// <remarks>
    /// Never falls back silently to "not found": a suite that cannot locate its binary must fail rather
    /// than skip, because a skipped contract reads as a kept one.
    /// </remarks>
    private static string Resolve()
    {
        string? configured = Environment.GetEnvironmentVariable(WorkerSettings.ConvertCliKey);
        if (configured is { Length: > 0 } && configured != WorkerSettings.DefaultCli)
        {
            File.Exists(configured).ShouldBeTrue(
                $"{WorkerSettings.ConvertCliKey} points at '{configured}', which does not exist.");
            return System.IO.Path.GetFullPath(configured);
        }

        // bin/<Configuration>/<TFM>/ is pinned repo-wide by Directory.Build.props (FS-00 §5), and both
        // projects are net10.0 members of apps/apps.sln, so the stub's output sits at the same
        // Configuration and TFM as this suite's.
        DirectoryInfo tfm = new(AppContext.BaseDirectory);
        DirectoryInfo configuration = Parent(tfm, "the Configuration directory");
        DirectoryInfo bin = Parent(configuration, "bin");
        DirectoryInfo project = Parent(bin, "the test project directory");
        DirectoryInfo tests = Parent(project, "apps/converter-worker/tests");
        DirectoryInfo lane = Parent(tests, "apps/converter-worker");
        DirectoryInfo apps = Parent(lane, "apps");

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
            $"{WorkerSettings.ConvertCliKey} is unset and the stub's own binary is not at '{fallback}'. "
            + "Build apps/apps.sln first, or export PLAY_CLI_CONVERT with an absolute path to the "
            + "binary under test.");

        return fallback;
    }

    private static DirectoryInfo Parent(DirectoryInfo directory, string expected) =>
        directory.Parent
        ?? throw new InvalidOperationException(
            $"'{directory.FullName}' has no parent, so {expected} cannot be resolved.");
}
