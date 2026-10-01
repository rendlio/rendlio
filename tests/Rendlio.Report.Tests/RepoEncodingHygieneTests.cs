namespace Rendlio.Report.Tests;

/// <summary>
/// Repo-encoding hygiene. <c>.editorconfig</c> declares <c>charset = utf-8</c> for <c>[*]</c> —
/// UTF-8 <em>without</em> a byte-order mark, the same canonical form
/// <c>CompatibilityReportSerializer</c> writes for the report itself (FS-09 §2).
/// <para>
/// <c>dotnet format --verify-no-changes</c> holds that contract for <c>.cs</c> files in the
/// solution and for nothing else — measured, not assumed: putting a BOM back into
/// <c>rendlio.sln</c> and <c>tests/Rendlio.Fuzz/Rendlio.Fuzz.csproj</c> leaves the format gate
/// green, which is how those two acquired one at bootstrap without any gate noticing. This test
/// covers the file types the formatter cannot see, and lives in <c>dotnet test</c> so the
/// contract has one gate that every contributor already runs.
/// </para>
/// <para>
/// It lives in this project because <c>RepoPaths</c> already resolves the repo root here and
/// this suite already treats committed repo files as oracles; there is no meta-test project yet.
/// </para>
/// </summary>
public sealed class RepoEncodingHygieneTests
{
    /// <summary>Directories under the repo root that hold committed sources.</summary>
    private static readonly string[] ScannedDirectories =
        [".github", "docs", "schemas", "spec", "src", "tests", "tools"];

    /// <summary>
    /// Extensions treated as text. An allowlist, not a denylist: the binaries declared in
    /// <c>.gitattributes</c> (<c>.xlsx</c>, fonts, rendered PDF/PNG) must never be read here,
    /// and a leading-dot filename such as <c>.editorconfig</c> is its own extension to
    /// <c>Path.GetExtension</c>, so those are listed in full.
    /// </summary>
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bat", ".cmd", ".config", ".cs", ".csproj", ".current", ".editorconfig",
        ".gitattributes", ".gitignore", ".json", ".md", ".props", ".ps1", ".sh",
        ".sln", ".targets", ".xml", ".yaml", ".yml",
    };

    /// <summary>Build output, editor state and the uncommitted trees from <c>.gitignore</c>.</summary>
    private static readonly HashSet<string> PrunedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".scratch", ".git", ".idea", ".vs", ".vscode", "artifacts", "bin", "corpus",
        "node_modules", "obj", "oracle-output", "publish", "TestResults",
    };

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    [Fact]
    public void No_text_file_in_the_repo_starts_with_a_utf8_bom()
    {
        List<string> offenders = [];
        foreach (string file in TextFiles())
        {
            if (StartsWithUtf8Bom(file))
            {
                offenders.Add(Path.GetRelativePath(RepoPaths.Root, file).Replace(Path.DirectorySeparatorChar, '/'));
            }
        }

        offenders.Sort(StringComparer.Ordinal);
        string report = string.Join(", ", offenders);
        report.ShouldBeEmpty();
    }

    /// <summary>
    /// Guards the test above against becoming vacuous. A renamed source directory or a typo in
    /// <see cref="ScannedDirectories"/> would silently scan nothing and still pass green, so the
    /// roots must exist and the sweep must reach the order of magnitude of files the repo has.
    /// </summary>
    [Fact]
    public void The_scan_reaches_the_repo_sources()
    {
        foreach (string name in ScannedDirectories)
        {
            Directory.Exists(Path.Combine(RepoPaths.Root, name))
                .ShouldBeTrue($"Scanned directory '{name}' is missing — update ScannedDirectories.");
        }

        TextFiles().Count().ShouldBeGreaterThan(150);
    }

    private static bool StartsWithUtf8Bom(string path)
    {
        using FileStream stream = File.OpenRead(path);
        Span<byte> head = stackalloc byte[3];
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        return read == head.Length && head.SequenceEqual(Utf8Bom);
    }

    private static IEnumerable<string> TextFiles()
    {
        foreach (string file in TextFilesIn(RepoPaths.Root))
        {
            yield return file;
        }

        foreach (string name in ScannedDirectories)
        {
            string root = Path.Combine(RepoPaths.Root, name);
            if (!Directory.Exists(root))
            {
                continue;
            }

            Stack<string> pending = new();
            pending.Push(root);
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                foreach (string child in Directory.EnumerateDirectories(current))
                {
                    if (!PrunedDirectories.Contains(Path.GetFileName(child)))
                    {
                        pending.Push(child);
                    }
                }

                foreach (string file in TextFilesIn(current))
                {
                    yield return file;
                }
            }
        }
    }

    private static IEnumerable<string> TextFilesIn(string directory) =>
        Directory.EnumerateFiles(directory).Where(file => TextExtensions.Contains(Path.GetExtension(file)));
}
