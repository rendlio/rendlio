using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Guards the one thing an ADR number is for: being an identifier. FS-00 §5 requires every new
/// package's licence check to be "recorded in <c>docs/adr/</c>", and `Directory.Packages.props`,
/// the FS modules, `spec/dependency-policy.json` and `.github/dependabot.yml` all cite those
/// records as "ADR-NNN" — so a duplicate prefix makes a normative citation ambiguous.
/// <para>
/// This exists because it happened — three times over, in one week. <c>docs/adr/005-*</c> did not
/// exist when RE-49 (no analyzer-testing package, FS-12 §13), RE-54 (SharpFuzz, §14) and RE-50 (the
/// licence-policy gate, §15.6) all branched, and all three claimed 005. The filenames differ, so git
/// merged them without a conflict and no gate went red: the repo silently accumulated duplicates and
/// every "ADR-005" in the FS text became ambiguous.
/// </para>
/// <para>
/// The third instance is why this suite is not merely documentation. It was written to stop the
/// *next* collision, and on its first run it failed against a pair already sitting on <c>main</c> —
/// RE-49's and RE-54's — that had merged green because nothing there could see it. 005 stayed with
/// SharpFuzz (every bare citation in the repo means that one) and the other two moved to 007 and 008.
/// </para>
/// <para>
/// These tests live in this project for the same reason as
/// <see cref="RepoBuildConfigurationTests"/>: it is where repo-wide layout invariants that no
/// single library owns are asserted.
/// </para>
/// </summary>
public class AdrNumberingTests
{
    /// <summary>`NNN-kebab-slug.md` — the shape every committed ADR filename has.</summary>
    private static readonly Regex AdrFileName = new(@"^(\d{3})-[a-z0-9]+(-[a-z0-9]+)*\.md$", RegexOptions.None);

    /// <summary>
    /// The number out of an ADR's H1. Deliberately punctuation-agnostic: the repo carries two
    /// title conventions (`# ADR-001: …` for 001-003, `# ADR-004 — …` from 004 on) and the
    /// identifier is the number, not the separator. Asserting the separator would fail three
    /// pre-existing ADRs for a reason this suite does not care about.
    /// </summary>
    private static readonly Regex AdrTitleNumber = new(@"^#\s+ADR-(\d{3})\b", RegexOptions.None);

    /// <summary>
    /// The path-shaped citation — `docs/adr/007-licence-policy-gate.md`. Used by
    /// `Directory.Packages.props`, `spec/dependency-policy.json`, the FS modules and the tool
    /// READMEs, and the shape that dangles rather than going ambiguous when a document is renamed.
    /// </summary>
    private static readonly Regex AdrPathCitation =
        new(@"docs/adr/(\d{3}-[a-z0-9]+(?:-[a-z0-9]+)*\.md)", RegexOptions.None);

    /// <summary>
    /// The bare-number citation — `ADR-007`. The digit count is deliberately unbounded rather than
    /// fixed at three, so a short-form citation is reported as unresolved instead of slipping the
    /// scan unmatched.
    /// </summary>
    private static readonly Regex AdrNumberCitation = new(@"\bADR-(\d+)\b", RegexOptions.None);

    /// <summary>Extensions of the repo's text files — where a citation can be written.</summary>
    private static readonly string[] ScannedExtensions =
        [".md", ".cs", ".csproj", ".props", ".targets", ".json", ".yml", ".yaml", ".sln", ".editorconfig"];

    /// <summary>Directory names the walk never enters: build output, VCS state, corpus checkout.</summary>
    private static readonly string[] PrunedDirectories =
        ["bin", "obj", ".git", ".vs", "artifacts", "corpus", "TestResults", "node_modules"];

    /// <summary>
    /// The per-WI report tree, excluded from the citation scan. Those reports quote paths as they
    /// were when written: an internal design note cites `005-licence-policy-gate.md`
    /// precisely to describe the collision that renamed it to 007. Holding a historical record to today's filenames would make this suite fight the
    /// evidence it is documenting; a stale citation there misleads nobody, because the report is
    /// dated and closed.
    /// <para>
    /// The local working-notes tree is the same category of document and is excluded for the same
    /// reason, but it reaches the walk by a different route: `.scratch/` is git-ignored, so most
    /// of what is found there is un-committed scratch belonging to one machine. Scanning it makes
    /// a renumber go red on the authoring checkout only — against a file that is not part of the
    /// repository — while the branch being judged is green on a clean checkout and in CI. That is
    /// the worst shape a gate can have: red where the evidence is not, green where it is.
    /// </para>
    /// </summary>
    private static readonly string[] ReportTrees = ["docs/internal/", ".scratch/working-notes/"];

    [Fact]
    public void Every_adr_number_is_claimed_by_exactly_one_document()
    {
        var byNumber = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string name in AdrFileNames())
        {
            Match match = AdrFileName.Match(name);
            Assert.True(match.Success, $"docs/adr/{name} is not NNN-kebab-slug.md");

            string number = match.Groups[1].Value;
            if (!byNumber.TryGetValue(number, out List<string>? claimants))
            {
                claimants = [];
                byNumber[number] = claimants;
            }

            claimants.Add(name);
        }

        string[] collisions =
        [
            .. byNumber
                .Where(entry => entry.Value.Count > 1)
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => $"ADR-{entry.Key}: {string.Join(", ", entry.Value)}"),
        ];

        Assert.True(
            collisions.Length == 0,
            "Two documents claim the same ADR number, so every citation of it is ambiguous. "
            + "Renumber the later one above the highest number on main and update its citations "
            + $"({string.Join(" | ", collisions)}).");
    }

    [Fact]
    public void Adr_numbers_run_from_001_without_a_gap()
    {
        // A gap is not itself harmful, but it is nearly always the trace of a renumber that lost a
        // document or a citation — cheap to assert while the numbers are being handed out.
        int[] numbers =
        [
            .. AdrFileNames()
                .Select(name => AdrFileName.Match(name))
                .Where(match => match.Success)
                .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
                .Order(),
        ];

        Assert.NotEmpty(numbers);
        Assert.Equal(Enumerable.Range(1, numbers.Length), numbers);
    }

    [Fact]
    public void Every_adr_titles_itself_with_the_number_in_its_filename()
    {
        // The filename and the H1 are two copies of the same identifier; a renumber that updates
        // one and not the other is exactly the mistake this suite is here to catch.
        foreach (string name in AdrFileNames())
        {
            Match match = AdrFileName.Match(name);
            Assert.True(match.Success, $"docs/adr/{name} is not NNN-kebab-slug.md");

            string first = File.ReadLines(Path.Combine(AdrDirectory(), name)).First();
            Match title = AdrTitleNumber.Match(first);

            Assert.True(title.Success, $"docs/adr/{name} does not open with an '# ADR-NNN' heading: {first}");
            Assert.Equal(match.Groups[1].Value, title.Groups[1].Value);
        }
    }

    [Fact]
    public void Every_adr_path_citation_resolves_to_a_committed_document()
    {
        // Renumbering is two jobs: move the document, then move every reference to it. Git checks
        // neither. The review round that renamed 005-licence-policy-gate.md to 007 had to chase
        // its citations across twelve files by hand, and a missed one would have been a normative
        // FS reference to a path that no longer exists — silent, because nothing reads it but a
        // human.
        (string Source, string Value)[] citations = Citations(AdrPathCitation);

        string[] dangling =
        [
            .. citations
                .Where(citation => !File.Exists(Path.Combine(AdrDirectory(), citation.Value)))
                .Select(citation => $"{citation.Source} -> docs/adr/{citation.Value}")
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            dangling.Length == 0,
            "These files cite an ADR document that does not exist. A renumber has to update every "
            + $"citation, not only the filename ({string.Join(" | ", dangling)}).");
    }

    [Fact]
    public void Every_adr_number_citation_matches_a_committed_document()
    {
        // The bare-number form is the one FS-00 §5, dependabot.yml and Directory.Packages.props
        // use, and it is the form that goes ambiguous rather than dangling: after the collision
        // there were two ADR-005s and every citation of the number pointed at both.
        string[] claimed =
        [
            .. AdrFileNames()
                .Select(name => AdrFileName.Match(name))
                .Where(match => match.Success)
                .Select(match => match.Groups[1].Value),
        ];

        string[] unresolved =
        [
            .. Citations(AdrNumberCitation)
                .Where(citation => !claimed.Contains(citation.Value, StringComparer.Ordinal))
                .Select(citation => $"{citation.Source} -> ADR-{citation.Value}")
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            unresolved.Length == 0,
            "These files cite an ADR number that no document in docs/adr/ claims — the citation is "
            + "either stale, or its digits are not the three-digit form every ADR filename uses "
            + $"({string.Join(" | ", unresolved)}).");
    }

    [Fact]
    public void The_citation_scan_reaches_the_surfaces_that_cite_adrs()
    {
        // Both tests above are directory walks, and a walk that finds nothing passes. These are
        // the surfaces that carry normative citations today, so if the scan stops reaching them —
        // a pruned directory, a dropped extension — the two assertions have quietly stopped
        // asserting anything.
        string[] sources =
        [
            .. Citations(AdrPathCitation)
                .Concat(Citations(AdrNumberCitation))
                .Select(citation => citation.Source)
                .Distinct(StringComparer.Ordinal),
        ];

        Assert.Contains(sources, source => source == "Directory.Packages.props");
        Assert.Contains(sources, source => source == "spec/dependency-policy.json");
        Assert.Contains(sources, source => source.StartsWith("docs/FS/", StringComparison.Ordinal));
        Assert.Contains(sources, source => source.StartsWith("docs/adr/", StringComparison.Ordinal));
        Assert.Contains(sources, source => source.StartsWith(".github/", StringComparison.Ordinal));

        // The four code roots cite ADRs as well, and none of them was pinned here until RE-614
        // put an ADR path citation in tools/font-profiles/README.md and a bare ADR number in
        // tests/Rendlio.Harness.Cli.Tests/FontProfileSelectionTests.cs. That gap was measured
        // before these rows were written: adding "tools" and "tests" to PrunedDirectories left
        // this test green while a dangling ADR path citation planted in
        // tools/font-profiles/README.md passed all six rows of this suite. A guard that cannot
        // see the walk stop reaching a citing surface is the one failure it exists to prevent.
        Assert.Contains(sources, source => source.StartsWith("src/", StringComparison.Ordinal));
        Assert.Contains(sources, source => source.StartsWith("tools/", StringComparison.Ordinal));
        Assert.Contains(sources, source => source.StartsWith("tests/", StringComparison.Ordinal));
        Assert.Contains(sources, source => source.StartsWith("apps/", StringComparison.Ordinal));
    }

    /// <summary>
    /// Every capture of <paramref name="pattern"/> across the scanned files, tagged with the
    /// repo-relative path it came from so a failure names the file to fix.
    /// </summary>
    private static (string Source, string Value)[] Citations(Regex pattern) =>
        [.. ScannedFiles().SelectMany(file =>
            pattern
                .Matches(File.ReadAllText(Path.Combine(RepoRoot(), file)))
                .Select(match => (Source: file, Value: match.Groups[1].Value)))];

    /// <summary>
    /// Repo-relative paths of the text files a citation can live in, pruning build output, VCS
    /// metadata and the optional corpus checkout.
    /// </summary>
    private static IEnumerable<string> ScannedFiles()
    {
        string root = RepoRoot();
        var pending = new Stack<string>([root]);

        while (pending.Count > 0)
        {
            string directory = pending.Pop();

            foreach (string child in Directory.EnumerateDirectories(directory))
            {
                if (!PrunedDirectories.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
                {
                    pending.Push(child);
                }
            }

            foreach (string file in Directory.EnumerateFiles(directory))
            {
                string relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
                if (ScannedExtensions.Contains(Path.GetExtension(relative), StringComparer.OrdinalIgnoreCase)
                    && !ReportTrees.Any(tree => relative.StartsWith(tree, StringComparison.Ordinal)))
                {
                    yield return relative;
                }
            }
        }
    }

    private static string[] AdrFileNames() =>
        [.. Directory.EnumerateFiles(AdrDirectory(), "*.md")
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal)];

    private static string AdrDirectory() => Path.Combine(RepoRoot(), "docs", "adr");

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
