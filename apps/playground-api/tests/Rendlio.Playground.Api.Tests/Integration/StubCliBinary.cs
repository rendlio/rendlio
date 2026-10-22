using System.IO.Compression;
using System.Text;
using Rendlio.Playground.Worker;
using Rendlio.Playground.Worker.Cli;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// The CLI this suite's worker runs, and the workbooks that make it take each FS-10 §4 exit path.
/// </summary>
/// <remarks>
/// <para><b>Resolved at run time, never through a <c>ProjectReference</c></b> — the same decision the
/// conformance suite and the worker's own suite made, and for the same reason: at swap day the worker
/// runs the real CLI, and a suite that had compiled one particular binary into itself could not be
/// pointed at the other. <c>PLAY_CLI_CONVERT</c> wins when it is set; the fallback is the stub's own
/// build output, which is what makes a bare <c>dotnet test apps/apps.sln</c> meaningful.</para>
/// <para><b>The bytes are composed here rather than committed.</b> A §13 row's input is a property —
/// "a ZIP that is not a workbook", "an .xlsm containing vbaProject.bin" — and a fixture that states
/// the property in code says out loud what a committed binary would only imply. The one place that
/// changes is swap day, where the two hostile rows take real files from <c>spec/fixtures/SEC/</c>;
/// see <c>PlaygroundFixtures.StubHookRows</c>.</para>
/// </remarks>
internal static class StubCliBinary
{
    /// <summary>Forces an exit path: <c>0</c>, <c>2</c>, <c>4</c> or <c>5</c> (CONFORMANCE.md §3).</summary>
    internal const string ExitHook = "PLAY_STUB_EXIT";

    /// <summary>Sleeps this many milliseconds before finishing, so <c>--timeout</c> genuinely fires.</summary>
    internal const string SleepHook = "PLAY_STUB_SLEEP_MS";

    /// <summary>
    /// The <c>LastWriteTime</c> every ZIP entry below is stamped with, so a workbook's bytes do not
    /// depend on when the test ran.
    /// </summary>
    /// <remarks>
    /// <see cref="ZipArchive"/> defaults an entry's timestamp to the current instant and writes it
    /// into both headers, so two calls either side of a second boundary return different bytes — and
    /// a row that stored one and compared it against a freshly built one would be a coin flip. FS-16
    /// §4's own example instant, so this suite and the worker's read the same.
    /// </remarks>
    internal static readonly DateTimeOffset FixtureInstant = new(2026, 8, 19, 9, 15, 0, TimeSpan.Zero);

    private static readonly Lazy<string> LazyPath = new(Resolve);

    /// <summary>The absolute path of the binary under test.</summary>
    internal static string Path => LazyPath.Value;

    /// <summary>
    /// The <c>play-happy-basic</c> workbook: a ZIP whose <c>xl/workbook.xml</c> declares three sheets.
    /// </summary>
    /// <remarks>
    /// Three because the row says "a 3-page workbook" and the stub's document is one page per sheet
    /// up to its own three-page ceiling — so this is the row's page count as the CLI produces it,
    /// rather than a number this suite asserts into existence.
    /// </remarks>
    /// <returns>The bytes. Identical on every call.</returns>
    internal static byte[] ThreeSheetWorkbook() => Zip(
        ("xl/workbook.xml", WorkbookXml("Summary", "Data", "Notes")));

    /// <summary>
    /// The <c>play-xlsm-with-vba</c> workbook: a macro-enabled workbook carrying
    /// <c>xl/vbaProject.bin</c>.
    /// </summary>
    /// <returns>The bytes.</returns>
    internal static byte[] MacroWorkbook() => Zip(
        ("xl/workbook.xml", WorkbookXml("Macros", "Data")),
        ("xl/vbaProject.bin", Encoding.ASCII.GetBytes("stub vba project")));

    /// <summary>
    /// The <c>play-renamed-zip</c> input: a real word-processing package under an <c>.xlsx</c> name.
    /// </summary>
    /// <remarks>
    /// It passes the API's FS-16 §3.1 step 7 magic check — the first four bytes are <c>PK\x03\x04</c>
    /// — and fails in the engine, which is the whole of what the row is about. No
    /// <c>xl/workbook.xml</c>, deliberately: that absence is the failure.
    /// </remarks>
    /// <returns>The bytes.</returns>
    internal static byte[] RenamedWordPackage() => Zip(
        ("word/document.xml", Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<document />")));

    /// <summary>The child environment for a run, with the stub hooks the worker's scrubbing blocks.</summary>
    /// <param name="hooks">Hook names and values.</param>
    /// <returns>The environment the deployed worker builds, plus the hooks.</returns>
    /// <remarks>
    /// <para><b>This is the seam, and it exists because the deployed worker has no such seam.</b>
    /// <see cref="CliRunner"/> builds its child's environment from nothing and admits neither the
    /// <c>PLAY_*</c> family nor any other <c>RENDLIO_*</c> variable, which is exactly right and is asserted by the
    /// worker's own privacy rows. So a hostile row cannot be driven by exporting a variable into this
    /// process: it has to hand <see cref="CliRunner"/> the block explicitly, through the constructor
    /// parameter that exists for it, and everything above the child — the invocation vector, the exit
    /// mapping, the status document, the queue disposition — stays the shipped code.</para>
    /// </remarks>
    internal static IReadOnlyDictionary<string, string> WithHooks(params (string Name, string Value)[] hooks)
    {
        ArgumentNullException.ThrowIfNull(hooks);

        Dictionary<string, string> environment = new(
            CliRunner.BuildEnvironment(),
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        foreach ((string name, string value) in hooks)
        {
            environment[name] = value;
        }

        return environment;
    }

    private static byte[] WorkbookXml(params string[] sheets)
    {
        var xml = new StringBuilder(
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
            + "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"\n"
            + "          xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">\n"
            + "  <sheets>");

        for (int index = 0; index < sheets.Length; index++)
        {
            xml.Append("<sheet name=\"")
                .Append(sheets[index])
                .Append("\" sheetId=\"")
                .Append(index + 1)
                .Append("\" r:id=\"rId")
                .Append(index + 1)
                .Append("\"/>");
        }

        xml.Append("</sheets>\n</workbook>");
        return Encoding.UTF8.GetBytes(xml.ToString());
    }

    private static byte[] Zip(params (string Name, byte[] Content)[] entries)
    {
        using var buffer = new MemoryStream();

        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name);
                entry.LastWriteTime = FixtureInstant;

                using Stream stream = entry.Open();
                stream.Write(content, 0, content.Length);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// <c>PLAY_CLI_CONVERT</c> when it names something else, otherwise the stub's build output.
    /// </summary>
    /// <remarks>
    /// Never falls back silently to "not found": a suite that cannot locate its binary must fail
    /// rather than skip, because a skipped contract reads as a kept one.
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

        // bin/<Configuration>/<TFM>/ is pinned repo-wide by Directory.Build.props (FS-00 §5) and both
        // projects are net10.0 members of apps/apps.sln, so the stub's output sits at the same
        // Configuration and TFM as this suite's. LaneFiles finds apps/playground-api; the stub is its
        // sibling.
        var lane = new DirectoryInfo(LaneFiles.LaneRoot);
        DirectoryInfo apps = lane.Parent
            ?? throw new InvalidOperationException($"'{lane.FullName}' has no parent, so apps/ cannot be resolved.");

        var tfm = new DirectoryInfo(AppContext.BaseDirectory);
        DirectoryInfo configuration = tfm.Parent
            ?? throw new InvalidOperationException($"'{tfm.FullName}' has no parent, so the Configuration directory cannot be resolved.");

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
}
