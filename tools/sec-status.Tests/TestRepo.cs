using System.Text;
using Rendlio.Tools.SecStatus;

namespace SecStatus.Tests;

/// <summary>What one in-process tool invocation produced.</summary>
/// <param name="ExitCode">The tool's exit code.</param>
/// <param name="Stdout">Everything written to stdout, LF-normalised.</param>
/// <param name="Stderr">Everything written to stderr, LF-normalised.</param>
internal sealed record ToolRun(int ExitCode, string Stdout, string Stderr)
{
    /// <summary>Non-empty stderr lines, in the order the tool emitted them.</summary>
    internal string[] Findings =>
        Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The finding codes (<c>SEC004</c>, …) stderr carried.</summary>
    internal string[] Codes =>
        [.. Findings
            .Where(line => line.Length > 6 && line[..3] == "SEC" && line[6] == ':')
            .Select(line => line[..6])];
}

/// <summary>
/// A throwaway repo tree. The tool only ever reads files under a repo root, so a temp directory
/// holding the handful of paths a test cares about is a complete environment — and keeps the
/// suite from changing meaning every time a SEC feature or a fixture lands in the real one.
/// </summary>
internal sealed class TestRepo : IDisposable
{
    /// <summary>A registry with one covered SEC row, one uncovered, and a non-SEC row to ignore.</summary>
    internal const string DefaultRegistry = """
        version: 1

        features:
          - { id: F-SEC-zip-guard,  area: SEC,   title: "guarded ZIP/OPC container walk", milestone: M1, fs: FS-12, fixtures: [SEC/zip-slip] }
          - { id: F-SEC-timeout,    area: SEC,   title: "wall-clock timeout",             milestone: M1, fs: FS-12 }
          - { id: F-PARSE-workbook, area: PARSE, title: "workbook.xml",                   milestone: M1, fs: FS-01 }
        """;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private TestRepo(string root)
    {
        Root = root;
    }

    /// <summary>Absolute path of the temp repo root.</summary>
    internal string Root { get; }

    /// <summary>
    /// Creates a tree with the default registry, the fixture the covered row names, one seed
    /// directory so <c>OoxmlPackage</c> is a target a ledger row may name, and an empty ledger.
    /// </summary>
    /// <returns>The tree.</returns>
    internal static TestRepo Create()
    {
        string root = Path.Combine(Path.GetTempPath(), "rendlio-secstatus-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var repo = new TestRepo(root);

        repo.Write("spec/features.yaml", DefaultRegistry + "\n");
        repo.CreateDirectory("spec/fixtures/SEC/zip-slip");
        repo.CreateDirectory("spec/fuzz-seeds/OoxmlPackage");
        repo.CreateDirectory("spec/fuzz-seeds/SheetXml");
        repo.WriteLedger("[]");
        return repo;
    }

    /// <summary>Writes <c>spec/fuzz-crashes.json</c> around a verbatim <c>crashes</c> array.</summary>
    /// <param name="crashesJson">The JSON array text.</param>
    /// <param name="schemaVersion">The schema version to declare.</param>
    internal void WriteLedger(string crashesJson, int schemaVersion = 1)
    {
        Write(
            "spec/fuzz-crashes.json",
            "{\n  \"schemaVersion\": " + schemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ",\n  \"crashes\": " + crashesJson + "\n}\n");
    }

    /// <summary>Writes a repo-relative file, creating parent directories.</summary>
    /// <param name="relativePath">Forward-slashed, relative to the root.</param>
    /// <param name="content">The text, written as UTF-8 without a BOM.</param>
    internal void Write(string relativePath, string content)
    {
        string absolute = Absolute(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllBytes(absolute, Utf8NoBom.GetBytes(content));
    }

    /// <summary>Reads a repo-relative file exactly as stored.</summary>
    /// <param name="relativePath">Forward-slashed, relative to the root.</param>
    /// <returns>The bytes as text.</returns>
    internal string Read(string relativePath) => Utf8NoBom.GetString(File.ReadAllBytes(Absolute(relativePath)));

    /// <summary>Absolute path for a repo-relative, forward-slashed path.</summary>
    /// <param name="relativePath">The relative path.</param>
    /// <returns>The absolute path.</returns>
    internal string Absolute(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Creates a repo-relative directory.</summary>
    /// <param name="relativePath">The relative path.</param>
    internal void CreateDirectory(string relativePath) => Directory.CreateDirectory(Absolute(relativePath));

    /// <summary>Runs the tool against this repo with <c>--repo-root</c> already supplied.</summary>
    /// <param name="args">The rest of the command line.</param>
    /// <returns>The invocation result.</returns>
    internal ToolRun Run(params string[] args) => RunRaw([.. args, "--repo-root", Root]);

    /// <summary>Runs the tool with a verbatim argument list.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="currentDirectory">Where the repo-root walk starts; a temp directory by default.</param>
    /// <returns>The invocation result.</returns>
    internal static ToolRun RunRaw(string[] args, string? currentDirectory = null)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(args, stdout, stderr, currentDirectory ?? Path.GetTempPath());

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

    private static string Normalise(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
