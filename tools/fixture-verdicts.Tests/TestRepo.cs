using System.Security.Cryptography;
using System.Text;
using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>What one in-process tool invocation produced.</summary>
/// <param name="ExitCode">The tool's exit code.</param>
/// <param name="Stdout">Everything written to stdout, LF-normalised.</param>
/// <param name="Stderr">Everything written to stderr, LF-normalised.</param>
internal sealed record ToolRun(int ExitCode, string Stdout, string Stderr)
{
    /// <summary>Non-empty stderr lines, in the order the tool emitted them.</summary>
    internal string[] Findings =>
        Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The finding codes (<c>XLV032</c>, …) stderr carried.</summary>
    internal string[] Codes =>
        [.. Findings
            .Where(line => line.Length > 6 && line.StartsWith("XLV", StringComparison.Ordinal) && line[6] == ':')
            .Select(line => line[..6])];
}

/// <summary>
/// A throwaway repo tree. The tool only ever reads files under a repo root, so a temp directory
/// holding a ledger and a handful of workbook-shaped files is a complete environment — and keeps
/// the suite from changing meaning every time a fixture lands in the real one.
/// </summary>
internal sealed class TestRepo : IDisposable
{
    /// <summary>The one workbook every default tree carries.</summary>
    internal const string DefaultWorkbook = "spec/fixtures/PARSE/thing/input.xlsx";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private TestRepo(string root)
    {
        Root = root;
    }

    /// <summary>Absolute path of the temp repo root.</summary>
    internal string Root { get; }

    /// <summary>Creates a tree with one workbook and an empty ledger.</summary>
    /// <returns>The tree.</returns>
    internal static TestRepo Create()
    {
        string root = Path.Combine(Path.GetTempPath(), "rendlio-fixtureverdicts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var repo = new TestRepo(root);
        repo.WriteLedger("[]");
        return repo;
    }

    /// <summary>
    /// Creates a tree with one workbook and one clean row describing it, which is the state every
    /// failure test then breaks in exactly one way.
    /// </summary>
    /// <param name="verdict">The verdict the row should carry.</param>
    /// <returns>The tree.</returns>
    internal static TestRepo Clean(string verdict = Verdict.Opens)
    {
        TestRepo repo = Create();
        string sha = repo.WriteWorkbook(DefaultWorkbook, "workbook-a");
        repo.WriteLedger(Row(DefaultWorkbook, sha, verdict));
        return repo;
    }

    /// <summary>Renders one ledger row. Fields the caller leaves null are omitted, as the tool omits them.</summary>
    /// <param name="path">Repo-relative workbook path.</param>
    /// <param name="sha256">The recorded hash.</param>
    /// <param name="verdict">The recorded verdict.</param>
    /// <param name="evidence">The evidence pointer.</param>
    /// <param name="excelBuild">The Excel build, or null to omit.</param>
    /// <param name="remediation">The remediation pointer, or null to omit.</param>
    /// <param name="unsafeToProbe">The probe-safety flag.</param>
    /// <returns>A one-element JSON array.</returns>
    internal static string Row(
        string path,
        string sha256,
        string verdict = Verdict.Opens,
        string evidence = "spec/fixtures/PARSE/thing/README.md §Intent — a synthetic row",
        string? excelBuild = "16.0.20326",
        string? remediation = null,
        bool unsafeToProbe = false)
    {
        var fields = new List<string>
        {
            $"\"path\": {Json(path)}",
            $"\"sha256\": {Json(sha256)}",
            $"\"verdict\": {Json(verdict)}",
            $"\"unsafeToProbe\": {(unsafeToProbe ? "true" : "false")}",
            $"\"evidence\": {Json(evidence)}",
        };

        if (excelBuild is not null)
        {
            fields.Add($"\"excelBuild\": {Json(excelBuild)}");
        }

        if (remediation is not null)
        {
            fields.Add($"\"remediation\": {Json(remediation)}");
        }

        return "[{" + string.Join(", ", fields) + "}]";
    }

    /// <summary>Writes <c>spec/excel-verdicts.json</c> around a verbatim <c>workbooks</c> array.</summary>
    /// <param name="workbooksJson">The JSON array text.</param>
    /// <param name="schemaVersion">The schema version to declare.</param>
    internal void WriteLedger(string workbooksJson, int schemaVersion = 1)
    {
        Write(
            Message.LedgerRelativePath,
            "{\n  \"schemaVersion\": "
                + schemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ",\n  \"workbooks\": " + workbooksJson + "\n}\n");
    }

    /// <summary>
    /// Writes a workbook-shaped file and returns its SHA-256, computed here rather than through the
    /// tool so the assertion is not comparing the tool against itself.
    /// </summary>
    /// <param name="relativePath">Repo-relative, forward-slashed.</param>
    /// <param name="content">Text to store as the file's bytes.</param>
    /// <returns>The hash, lower-case hex.</returns>
    internal string WriteWorkbook(string relativePath, string content)
    {
        byte[] bytes = Utf8NoBom.GetBytes(content);
        string absolute = Absolute(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllBytes(absolute, bytes);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>Writes a repo-relative text file, creating parent directories.</summary>
    /// <param name="relativePath">Forward-slashed, relative to the root.</param>
    /// <param name="content">The text, written as UTF-8 without a BOM.</param>
    internal void Write(string relativePath, string content)
    {
        string absolute = Absolute(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllBytes(absolute, Utf8NoBom.GetBytes(content));
    }

    /// <summary>Deletes a repo-relative file.</summary>
    /// <param name="relativePath">Forward-slashed, relative to the root.</param>
    internal void Delete(string relativePath) => File.Delete(Absolute(relativePath));

    /// <summary>Absolute path for a repo-relative, forward-slashed path.</summary>
    /// <param name="relativePath">The relative path.</param>
    /// <returns>The absolute path.</returns>
    internal string Absolute(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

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

    private static string Json(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string Normalise(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}

/// <summary>
/// Locates the repo root by walking up from the test assembly to <c>rendlio.sln</c>. Not from a
/// compile-time source path: CI's deterministic-source-path rewriting would break that.
/// </summary>
internal static class RepoRoot
{
    /// <summary>The absolute repo root.</summary>
    internal static string Path { get; } = Locate();

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
