using System.Globalization;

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

    /// <summary>The one filename <c>.editorconfig</c> excepts from <c>insert_final_newline</c>.</summary>
    private const string LockFileName = "packages.lock.json";

    private const string MarkdownExtension = ".md";

    private const string CharsetKey = "charset";

    private const string FinalNewlineKey = "insert_final_newline";

    /// <summary>
    /// Directories under the repo root that hold committed sources. <c>legal</c> holds no source but
    /// is committed text all the same (FS-13 §1.5 step 1, §1.6), and a tree no sweep reaches is a
    /// tree where a BOM can sit indefinitely.
    /// <para>
    /// <c>native</c> joined the list with the commit that created it (RE-1182,
    /// <c>native/rendlio-recalc-shim</c> — FS-11 §5.1's Rust shim, ADR-019 decision 10). A new
    /// top-level directory is outside every name here by construction, so its committed text would
    /// have been gated by nothing and the failure mode would have been that nothing fails. The
    /// ordering is pinned in the other direction too:
    /// <see cref="The_scan_reaches_the_repo_sources"/> asserts every name here EXISTS, so adding
    /// one before its directory does reds the whole solution.
    /// </para>
    /// </summary>
    private static readonly string[] ScannedDirectories =
        [".github", "docs", "legal", "native", "schemas", "spec", "src", "tests", "tools"];

    /// <summary>
    /// Extensions treated as text. An allowlist, not a denylist: the binaries declared in
    /// <c>.gitattributes</c> (<c>.xlsx</c>, fonts, rendered PDF/PNG) must never be read here,
    /// and a leading-dot filename such as <c>.editorconfig</c> is its own extension to
    /// <c>Path.GetExtension</c>, so those are listed in full.
    /// </summary>
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bat", ".cmd", ".config", ".cs", ".csproj", ".current", ".editorconfig",
        ".gitattributes", ".gitignore", ".json", ".lock", ".md", ".props", ".ps1", ".rs", ".sh",
        ".sln", ".targets", ".toml", ".xml", ".yaml", ".yml",
    };

    /// <summary>
    /// Build output, editor state and the uncommitted trees from <c>.gitignore</c>.
    /// <para>
    /// <c>target</c> is cargo's build directory, pruned since RE-1182 brought a crate tree into the
    /// repo. <c>tools/recalc-shim/build.ps1</c> builds inside a container from a copy and writes
    /// nothing here, so the scripted path never creates one — but a developer running
    /// <c>cargo build</c> under <c>native/</c> directly does, and <c>.json</c> is a scanned
    /// extension, so an unpruned <c>target/</c> would put thousands of generated files under a
    /// sweep whose whole point is committed text. Pruning a NAME narrows the sweep wherever that
    /// name appears, so it was checked first: no committed path holds a <c>target</c> segment
    /// (<c>git ls-files | grep -c "/target/"</c> → 0).
    /// </para>
    /// </summary>
    private static readonly HashSet<string> PrunedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".scratch", ".git", ".idea", ".vs", ".vscode", "artifacts", "bin", "corpus",
        "node_modules", "obj", "oracle-output", "publish", "target", "TestResults",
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
        Declared("[*]", CharsetKey).ShouldBe("utf-8");
        Declared($"[*{SolutionExtension}]", CharsetKey).ShouldBe("utf-8-bom");
    }

    /// <summary>
    /// No Markdown line ends in whitespace that cannot be a hard break. <c>.editorconfig</c> sets
    /// <c>trim_trailing_whitespace = false</c> for <c>[*.md]</c> because two trailing spaces are a
    /// hard line break and stripping them would change what the prose renders as — so the automatic
    /// strip is off for exactly the case where trailing whitespace means something, and off for
    /// every case where it means nothing too.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nothing else can see it. <c>dotnet format</c> reads the documents a project contains, which
    /// no <c>.md</c> file is, so a stray space in a <em>normative</em> FS module — the one this test
    /// was written for sat at the end of FS-03 §8.1's horizontal-inset line — survives every gate
    /// in the tree and every review that reads rendered Markdown rather than bytes.
    /// </para>
    /// <para>
    /// A run of two or more spaces is left alone: that is the hard break <c>.editorconfig</c>
    /// documents, and forbidding it here would be this suite overruling that file. The rule is the
    /// residue — a single trailing space, or a run holding a tab — which renders as nothing and
    /// says nothing. Invisible characters <em>inside</em> a line are a different defect class and
    /// are not this sweep's subject; only what sits between the last glyph and the newline is.
    /// </para>
    /// </remarks>
    [Fact]
    public void No_markdown_line_ends_in_whitespace_that_is_not_a_hard_break()
    {
        List<string> offenders = [];
        int swept = 0;
        foreach (string file in TextFiles().Where(IsMarkdown))
        {
            swept++;
            string[] lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                if (EndsInWhitespaceNoReaderCanSee(lines[index]))
                {
                    offenders.Add($"{Relative(file)}:{index + 1}");
                }
            }
        }

        swept.ShouldBeGreaterThan(
            200,
            $"The sweep reached only {swept.ToString(CultureInfo.InvariantCulture)} *.md files — "
                + "update ScannedDirectories or TextExtensions.");

        offenders.Sort(StringComparer.Ordinal);
        string report = string.Join(", ", offenders);
        report.ShouldBeEmpty();
    }

    /// <summary>
    /// The <c>[packages.lock.json]</c> exception, in both directions: <c>.editorconfig</c> must
    /// declare it and the tree must actually hold files it applies to. NuGet regenerates a lock file
    /// on restore and writes no trailing newline, so inheriting <c>[*]</c>'s
    /// <c>insert_final_newline = true</c> would make the committed lock files read as violations and
    /// invite a hand-edit the next restore reverts.
    /// </summary>
    /// <remarks>
    /// Asserted the way the <c>[*.sln]</c> BOM exception above is, and for the same reason: a
    /// declaration nothing exercises is a comment, and a decorative exception is one a contributor
    /// deletes on the way to "fixing" seventy files. The positive half is deliberately <em>some</em>
    /// rather than <em>every</em> lock file — the sweep currently finds one that carries a final
    /// newline anyway, which is the churn this exception exists to stop rather than a reason to
    /// hand-edit bytes NuGet owns.
    /// </remarks>
    [Fact]
    public void The_editorconfig_still_excepts_the_lock_files_nuget_writes()
    {
        Declared("[*]", FinalNewlineKey).ShouldBe("true");
        Declared($"[{LockFileName}]", FinalNewlineKey).ShouldBe(
            "false",
            customMessage: $"[{LockFileName}] no longer excepts {FinalNewlineKey}; a lock file is "
                + "regenerated by NuGet, so the rule would be permanent churn.");

        List<string> reached = [];
        List<string> unterminated = [];
        foreach (string file in TextFiles().Where(IsLockFile))
        {
            reached.Add(Relative(file));
            if (!EndsWithNewline(file))
            {
                unterminated.Add(Relative(file));
            }
        }

        reached.ShouldNotBeEmpty(
            $"The sweep reached no {LockFileName} — update ScannedDirectories or TextExtensions.");
        unterminated.ShouldNotBeEmpty(
            $"Every {LockFileName} the sweep reached ends in a newline, so the "
                + $"{FinalNewlineKey} exception is describing nothing. Either NuGet's output "
                + "changed or the files were hand-edited.");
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
    /// Reads one setting declared for one <c>.editorconfig</c> section, or <see langword="null"/>
    /// when the section is absent or declares no such setting. Deliberately a plain line walk
    /// rather than a real parser: the assertion is about one literal line existing under one
    /// literal header, and a parser would be a second implementation to keep honest.
    /// </summary>
    private static string? Declared(string sectionHeader, string key)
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

            if (!inSection || !line.StartsWith(key, StringComparison.Ordinal))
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

    private static bool IsMarkdown(string path) =>
        string.Equals(Path.GetExtension(path), MarkdownExtension, StringComparison.OrdinalIgnoreCase);

    private static bool IsLockFile(string path) =>
        string.Equals(Path.GetFileName(path), LockFileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a line ends in trailing whitespace that renders as nothing: a run of one space, or a
    /// run holding anything but spaces. Two or more spaces are Markdown's hard line break and the
    /// documented reason <c>[*.md]</c> turns the automatic strip off, so they are left alone.
    /// </summary>
    private static bool EndsInWhitespaceNoReaderCanSee(string line)
    {
        int start = line.Length;
        while (start > 0 && line[start - 1] is ' ' or '\t')
        {
            start--;
        }

        int run = line.Length - start;
        return run == 1 || (run > 1 && line.AsSpan(start).ContainsAnyExcept(' '));
    }

    private static bool EndsWithNewline(string path)
    {
        using FileStream stream = File.OpenRead(path);
        if (stream.Length == 0)
        {
            return false;
        }

        stream.Seek(-1, SeekOrigin.End);
        return stream.ReadByte() == '\n';
    }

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
