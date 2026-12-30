using System.Globalization;
using System.Text;
using Rendlio.Tools.TestGate;

namespace TestGate.Tests;

/// <summary>What one in-process tool invocation produced.</summary>
/// <param name="ExitCode">The tool's exit code.</param>
/// <param name="Stdout">Everything written to stdout, LF-normalised.</param>
/// <param name="Stderr">Everything written to stderr, LF-normalised.</param>
internal sealed record ToolRun(int ExitCode, string Stdout, string Stderr)
{
    /// <summary>Non-empty stderr lines, in the order the tool emitted them.</summary>
    internal string[] Findings =>
        Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The finding codes (<c>TRN003</c>, …) stderr carried, in order.</summary>
    internal string[] Codes =>
        [.. Findings
            .Where(line => line.Length > 6 && line[..3] == "TRN" && line[6] == ':')
            .Select(line => line[..6])];
}

/// <summary>
/// A throwaway repo tree: the <c>rendlio.sln</c> marker the root walk looks for, a manifest, and a
/// results directory the test fills with synthetic TRX files.
/// </summary>
/// <remarks>
/// The tool only ever reads files, so a temp directory holding the handful of paths a test cares
/// about is a complete environment — and it keeps the suite from changing meaning every time a test
/// lands anywhere else in the repo.
/// </remarks>
internal sealed class TestRepo : IDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private TestRepo(string root)
    {
        Root = root;
    }

    /// <summary>Absolute path of the temp repo root.</summary>
    internal string Root { get; }

    /// <summary>Where <see cref="WriteTrx"/> puts files, and what the tool reads by default.</summary>
    internal string ResultsDirectory => Absolute(Program.DefaultResultsDirectory);

    /// <summary>Creates an empty tree carrying only the root marker.</summary>
    /// <returns>The tree.</returns>
    internal static TestRepo Create()
    {
        string root = Path.Combine(Path.GetTempPath(), "rendlio-testgate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var repo = new TestRepo(root);

        repo.Write(RepoLocator.Marker, string.Empty);
        Directory.CreateDirectory(repo.ResultsDirectory);
        return repo;
    }

    /// <summary>Writes a manifest declaring the given rows.</summary>
    /// <param name="rows">The rows, in any order — they are written sorted.</param>
    internal void WriteManifest(params (string Assembly, string Framework, int Minimum)[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        Write(
            TestAssemblyManifest.RelativePath,
            TestAssemblyManifest.Render(
                rows.Select(row => new TestAssemblyRow(row.Assembly, row.Framework, row.Minimum))));
    }

    /// <summary>Writes a manifest verbatim, for the shapes <see cref="WriteManifest"/> cannot express.</summary>
    /// <param name="json">The file's exact text.</param>
    internal void WriteManifestText(string json) => Write(TestAssemblyManifest.RelativePath, json);

    /// <summary>
    /// Writes a TRX for one assembly, in the shape this repo's runner produces.
    /// </summary>
    /// <param name="assembly">The assembly the results came from.</param>
    /// <param name="framework">The TFM directory it ran out of.</param>
    /// <param name="executed">How many tests reported.</param>
    /// <param name="outcome">
    /// <c>ResultSummary/@outcome</c>. Defaults to what VSTest itself writes — <c>Failed</c> when a
    /// test failed, <c>Completed</c> otherwise. Pass <c>Failed</c> with no failures to get the
    /// crash signature: an outcome saying the run did not finish over counters saying nothing went
    /// wrong.
    /// </param>
    /// <param name="failed">How many of the executed tests failed.</param>
    /// <param name="fileName">The results file's name; defaults to one per assembly and TFM.</param>
    /// <param name="outputDirectory">
    /// What sits between <c>bin/Debug/</c> and the dll, when it is not just the TFM. Pass
    /// <c>net10.0/win-x64</c> for the shape a RID-scoped <c>dotnet test -r &lt;rid&gt;</c> leaves,
    /// where the directory beside the assembly is the RID and no manifest row can match it.
    /// </param>
    /// <param name="skipped">
    /// How many of the assembly's tests did not run. They land in <c>total</c> and in
    /// <c>notExecuted</c> but never in <c>executed</c>, which is the distinction the floor turns on.
    /// </param>
    /// <returns>The file name written, relative to the results directory.</returns>
    internal string WriteTrx(
        string assembly,
        string framework,
        int executed,
        string? outcome = null,
        int failed = 0,
        string? fileName = null,
        string? outputDirectory = null,
        int skipped = 0)
    {
        string name = fileName ?? assembly + "_" + framework + ".trx";
        Write(
            Program.DefaultResultsDirectory + "/" + name,
            Trx(
                outcome ?? (failed > 0 ? "Failed" : TrxReport.CompletedOutcome),
                executed,
                failed,
                Root.Replace('\\', '/') + "/tests/" + assembly + "/bin/Debug/"
                    + (outputDirectory ?? framework) + "/" + assembly + ".dll",
                skipped));
        return name;
    }

    /// <summary>
    /// Writes the TRX a host that died before its first batch leaves: a summary saying the run
    /// failed, no counters worth anything, and no <c>TestDefinitions</c> — so nothing in the file
    /// says which assembly it was.
    /// </summary>
    /// <param name="fileName">The results file's name.</param>
    internal void WriteUnattributedTrx(string fileName = "aborted.trx") =>
        Write(Program.DefaultResultsDirectory + "/" + fileName, Trx("Failed", executed: 0, failed: 0, codeBase: null));

    /// <summary>Writes a file into the results directory verbatim.</summary>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">Its exact text.</param>
    internal void WriteResultsFile(string fileName, string content) =>
        Write(Program.DefaultResultsDirectory + "/" + fileName, content);

    /// <summary>Reads a repo-relative file exactly as stored.</summary>
    /// <param name="relativePath">Forward-slashed, relative to the root.</param>
    /// <returns>The bytes as text.</returns>
    internal string Read(string relativePath) => Utf8NoBom.GetString(File.ReadAllBytes(Absolute(relativePath)));

    /// <summary>Writes a repo-relative file, creating parent directories.</summary>
    /// <param name="relativePath">Forward-slashed, relative to the root.</param>
    /// <param name="content">The text, written as UTF-8 without a BOM.</param>
    internal void Write(string relativePath, string content)
    {
        string absolute = Absolute(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllBytes(absolute, Utf8NoBom.GetBytes(content));
    }

    /// <summary>Absolute path for a repo-relative, forward-slashed path.</summary>
    /// <param name="relativePath">The relative path.</param>
    /// <returns>The absolute path.</returns>
    internal string Absolute(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// The free-space probe every test here gets unless it asks for another one: a volume with
    /// room, fixed.
    /// </summary>
    /// <remarks>
    /// Injected rather than defaulted to the real one on purpose. <c>FreeSpace.OnVolumeHolding</c>
    /// reads the machine, and a suite whose verdict reached it would answer differently on a box
    /// that is short of space — the exact property <see cref="DeterminismTests"/> exists to deny.
    /// The real probe is reached deliberately in three places and nowhere else: its own two tests,
    /// and <see cref="RunOnTheRealVolume"/>, which covers the wiring. All three assert only what is
    /// true of any readable volume, so none of them can move with the free space of this box.
    /// </remarks>
    /// <param name="path">Ignored.</param>
    /// <returns>64 GiB.</returns>
    internal static long? RoomToSpare(string path) => 64L * 1024L * 1024L * 1024L;

    /// <summary>A volume with nothing left, for the <c>TRN012</c> shape.</summary>
    /// <param name="path">Ignored.</param>
    /// <returns>Zero bytes — what RE-1150 measured on the development box.</returns>
    internal static long? Full(string path) => 0L;

    /// <summary>Runs the tool against this repo with <c>--repo-root</c> already supplied.</summary>
    /// <param name="args">The rest of the command line.</param>
    /// <returns>The invocation result.</returns>
    internal ToolRun Run(params string[] args) => RunRaw([.. args, "--repo-root", Root]);

    /// <summary>
    /// Runs the tool against this repo on a volume of the test's choosing.
    /// </summary>
    /// <param name="available">The free-space probe.</param>
    /// <param name="args">The rest of the command line.</param>
    /// <returns>The invocation result.</returns>
    internal ToolRun RunOnVolume(Func<string, long?> available, params string[] args) =>
        RunRaw([.. args, "--repo-root", Root], available: available);

    /// <summary>
    /// Runs the tool against this repo with no probe argument at all — the wiring a real
    /// invocation uses.
    /// </summary>
    /// <remarks>
    /// The one path here that omits <c>Program.Run</c>'s probe, and so the only one that reaches
    /// its default, <c>FreeSpace.OnVolumeHolding</c>. Every other run injects a fixed volume (see
    /// <see cref="RoomToSpare"/>), which would leave that default — the single expression deciding
    /// whether <c>TRN012</c> can fire on any real box — covered by nothing at all. A caller owes
    /// the bargain that buys it: assert only what is true of any readable volume, and put the floor
    /// out of the way with <c>--min-free-mb 0</c>, so that a box genuinely short of space still
    /// cannot move this suite's verdict.
    /// </remarks>
    /// <param name="args">The rest of the command line.</param>
    /// <returns>The invocation result.</returns>
    internal ToolRun RunOnTheRealVolume(params string[] args) =>
        Invoke([.. args, "--repo-root", Root], currentDirectory: null, available: null);

    /// <summary>Runs the tool with a verbatim argument list.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="currentDirectory">Where the repo-root walk starts; a temp directory by default.</param>
    /// <param name="available">The free-space probe; a volume with room by default.</param>
    /// <returns>The invocation result.</returns>
    internal static ToolRun RunRaw(
        string[] args,
        string? currentDirectory = null,
        Func<string, long?>? available = null) =>
        Invoke(args, currentDirectory, available ?? RoomToSpare);

    /// <summary>Drives the tool in-process and captures both streams.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="currentDirectory">Where the repo-root walk starts; a temp directory by default.</param>
    /// <param name="available">The probe, or null to let the tool supply its own.</param>
    /// <returns>The invocation result.</returns>
    private static ToolRun Invoke(string[] args, string? currentDirectory, Func<string, long?>? available)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        string directory = currentDirectory ?? Path.GetTempPath();

        // The two calls differ in one thing: whether the probe argument is present. Omitting it is
        // what the entry point does, and writing it out that way rather than passing a null is what
        // makes the default visible here as the thing under test.
        int exit = available is null
            ? Program.Run(args, stdout, stderr, directory)
            : Program.Run(args, stdout, stderr, directory, available);

        return new ToolRun(exit, Normalise(stdout.ToString()), Normalise(stderr.ToString()));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A locked temp directory must not fail a test that has already made its point.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// A TRX reduced to the elements the reader looks at, in the order VSTest writes them.
    /// </summary>
    /// <param name="outcome">The run's outcome.</param>
    /// <param name="executed">The executed counter, and the number of results emitted.</param>
    /// <param name="failed">The failed counter.</param>
    /// <param name="codeBase">The assembly path, or null to omit <c>TestDefinitions</c> entirely.</param>
    /// <param name="skipped">
    /// Results that did not run. VSTest counts them in <c>total</c> and in <c>notExecuted</c>, and
    /// leaves them out of <c>executed</c> — the shape a new <c>[Fact(Skip = …)]</c> produces.
    /// </param>
    /// <returns>The file's text.</returns>
    private static string Trx(string outcome, int executed, int failed, string? codeBase, int skipped = 0)
    {
        var builder = new StringBuilder();
        builder.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n")
            .Append("<TestRun id=\"00000000-0000-0000-0000-000000000000\" name=\"probe\" ")
            .Append("xmlns=\"http://microsoft.com/schemas/VisualStudio/TeamTest/2010\">\n")
            .Append("  <Results>\n");

        for (int index = 0; index < executed; index++)
        {
            builder.Append("    <UnitTestResult testName=\"T")
                .Append(index.ToString(CultureInfo.InvariantCulture))
                .Append(index < failed
                    ? "\" outcome=\"Failed\"><Output><ErrorInfo><Message>&#xD;\nTRN003: line one of "
                        + index.ToString(CultureInfo.InvariantCulture)
                        + "&#xD;\nline two</Message></ErrorInfo></Output></UnitTestResult>\n"
                    : "\" outcome=\"Passed\" />\n");
        }

        for (int index = 0; index < skipped; index++)
        {
            builder.Append("    <UnitTestResult testName=\"S")
                .Append(index.ToString(CultureInfo.InvariantCulture))
                .Append("\" outcome=\"NotExecuted\" />\n");
        }

        builder.Append("  </Results>\n");

        if (codeBase is not null)
        {
            builder.Append("  <TestDefinitions>\n    <UnitTest name=\"T0\">\n      <TestMethod codeBase=\"")
                .Append(codeBase)
                .Append("\" className=\"C\" name=\"T0\" />\n    </UnitTest>\n  </TestDefinitions>\n");
        }

        return builder.Append("  <ResultSummary outcome=\"")
            .Append(outcome)
            .Append("\">\n    <Counters total=\"")
            .Append((executed + skipped).ToString(CultureInfo.InvariantCulture))
            .Append("\" executed=\"")
            .Append(executed.ToString(CultureInfo.InvariantCulture))
            .Append("\" passed=\"")
            .Append((executed - failed).ToString(CultureInfo.InvariantCulture))
            .Append("\" failed=\"")
            .Append(failed.ToString(CultureInfo.InvariantCulture))
            .Append("\" error=\"0\" timeout=\"0\" aborted=\"0\" inconclusive=\"0\" passedButRunAborted=\"0\"")
            .Append(" notRunnable=\"0\" notExecuted=\"")
            .Append(skipped.ToString(CultureInfo.InvariantCulture))
            .Append("\" disconnected=\"0\" warning=\"0\" completed=\"0\"")
            .Append(" inProgress=\"0\" pending=\"0\" />\n  </ResultSummary>\n</TestRun>\n")
            .ToString();
    }

    private static string Normalise(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
