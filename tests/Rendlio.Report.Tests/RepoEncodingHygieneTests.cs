namespace Rendlio.Report.Tests;

/// <summary>
/// Repo-encoding hygiene. <c>.editorconfig</c> declares <c>charset = utf-8</c> for <c>[*]</c> —
/// UTF-8 <em>without</em> a byte-order mark, the same canonical form
/// <c>CompatibilityReportSerializer</c> writes for the report itself (FS-09 §2) — with exactly one
/// documented exception: <c>[*.sln] charset = utf-8-bom</c>, because Visual Studio and
/// <c>dotnet sln</c> rewrite a solution file BOM-first unconditionally, so declaring anything else
/// there would guarantee permanent churn.
/// <para>
/// <c>dotnet format --verify-no-changes</c> holds that contract for the <c>.cs</c> files in the
/// solution and for nothing else — measured, not assumed: putting a BOM back into
/// <c>tests/Rendlio.Fuzz/Rendlio.Fuzz.csproj</c> leaves the format gate at exit 0, which is how
/// that file carried one from bootstrap without any gate noticing. These tests cover the file
/// types the formatter cannot see, and live in <c>dotnet test</c> so the contract has one gate
/// that every contributor already runs.
/// </para>
/// <para>
/// The exception is asserted in <em>both</em> directions on purpose: everything must be BOM-free
/// and <c>*.sln</c> must have one. A one-directional test is what put an earlier revision of this
/// file in conflict with the declared contract — it would pass just as happily if someone stripped
/// the solution's BOM, reintroducing the churn the exception exists to prevent.
/// </para>
/// <para>
/// It lives in this project because <c>RepoPaths</c> already resolves the repo root here and
/// this suite already treats committed repo files as oracles; there is no meta-test project yet.
/// </para>
/// </summary>
public sealed class RepoEncodingHygieneTests
{
    /// <summary>The one extension <c>.editorconfig</c> excepts from <c>charset = utf-8</c>.</summary>
    private const string SolutionExtension = ".sln";

    /// <summary>
    /// Directories under the repo root that hold committed sources. <c>legal</c> holds no source but
    /// is committed text all the same (FS-13 §1.5 step 1, §1.6), and a tree no sweep reaches is a
    /// tree where a BOM can sit indefinitely.
    /// </summary>
    private static readonly string[] ScannedDirectories =
        [".github", "docs", "legal", "schemas", "spec", "src", "tests", "tools"];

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
            if (!IsSolution(file) && StartsWithUtf8Bom(file))
            {
                offenders.Add(Relative(file));
            }
        }

        offenders.Sort(StringComparer.Ordinal);
        string report = string.Join(", ", offenders);
        report.ShouldBeEmpty();
    }

    /// <summary>
    /// The other half of the contract, asserted positively so that stripping a solution's BOM to
    /// satisfy the rule above is a test failure rather than a silent regression.
    /// </summary>
    [Fact]
    public void Every_solution_file_keeps_the_bom_the_editorconfig_excepts()
    {
        List<string> solutions = [];
        List<string> stripped = [];
        foreach (string file in TextFiles().Where(IsSolution))
        {
            solutions.Add(Relative(file));
            if (!StartsWithUtf8Bom(file))
            {
                stripped.Add(Relative(file));
            }
        }

        solutions.ShouldNotBeEmpty(
            "The sweep reached no *.sln — update ScannedDirectories or TextExtensions.");

        stripped.Sort(StringComparer.Ordinal);
        string report = string.Join(", ", stripped);
        report.ShouldBeEmpty();
    }

    /// <summary>
    /// Pins the two tests above to the file they claim to enforce. Without this, the assertions
    /// become the de facto source of truth: dropping the <c>[*.sln]</c> exception from
    /// <c>.editorconfig</c> — a live possibility if the repo ever moves to <c>.slnx</c>, which has
    /// no BOM convention — would leave a test still demanding a BOM that nothing declares.
    /// </summary>
    [Fact]
    public void The_editorconfig_still_declares_the_charset_contract_these_tests_enforce()
    {
        DeclaredCharset("[*]").ShouldBe("utf-8");
        DeclaredCharset($"[*{SolutionExtension}]").ShouldBe("utf-8-bom");
    }

    /// <summary>
    /// Guards the tests above against becoming vacuous. A renamed source directory or a typo in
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

    /// <summary>
    /// Reads the <c>charset</c> declared for one <c>.editorconfig</c> section, or
    /// <see langword="null"/> when the section is absent or declares no charset. Deliberately a
    /// plain line walk rather than a real parser: the assertion is about one literal line existing
    /// under one literal header, and a parser would be a second implementation to keep honest.
    /// </summary>
    private static string? DeclaredCharset(string sectionHeader)
    {
        bool inSection = false;
        foreach (string raw in File.ReadAllLines(Path.Combine(RepoPaths.Root, ".editorconfig")))
        {
            string line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inSection = string.Equals(line, sectionHeader, StringComparison.Ordinal);
                continue;
            }

            if (!inSection || !line.StartsWith("charset", StringComparison.Ordinal))
            {
                continue;
            }

            int separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator >= 0)
            {
                return line[(separator + 1)..].Trim();
            }
        }

        return null;
    }

    private static bool IsSolution(string path) =>
        string.Equals(Path.GetExtension(path), SolutionExtension, StringComparison.OrdinalIgnoreCase);

    private static string Relative(string path) =>
        Path.GetRelativePath(RepoPaths.Root, path).Replace(Path.DirectorySeparatorChar, '/');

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
