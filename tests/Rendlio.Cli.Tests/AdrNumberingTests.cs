using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Guards the one thing an ADR number is for: being an identifier. FS-00 §5 requires every new
/// package's licence check to be "recorded in <c>docs/adr/</c>", and `Directory.Packages.props`,
/// the FS modules, `spec/dependency-policy.json` and `.github/dependabot.yml` all cite those
/// records as "ADR-NNN" — so a duplicate prefix makes a normative citation ambiguous.
/// <para>
/// This exists because it happened. Two work items branched when <c>docs/adr/005-*</c> did not
/// exist and both claimed 005 (SharpFuzz for FS-12 §14, and the licence-policy gate for §15.6).
/// The filenames differ, so git merged both without a conflict and no gate went red: the repo
/// silently acquired two ADR-005s and every "ADR-005" in the FS text became ambiguous. Renumbering
/// fixed that instance; this fails the next one at author time, before it merges.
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
