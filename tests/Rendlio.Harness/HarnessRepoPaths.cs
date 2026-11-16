namespace Rendlio.Harness;

/// <summary>
/// Locates the repo files this project treats as oracles: the FS-13 module and the
/// <c>spec/fixtures/HARNESS/</c> tree.
/// </summary>
/// <remarks>
/// Walks up from the test assembly rather than using compile-time source paths, which CI's
/// deterministic-source-path rewriting erases. Same shape as
/// <c>tests/Rendlio.Report.Tests/RepoPaths.cs</c> and
/// <c>tests/Rendlio.Harness.Cli.Tests/TestCorpus.LocateRepoRoot</c>; it is copied rather than
/// shared because this project deliberately references no other, and eight lines of directory walk
/// are a smaller price than the reference.
/// </remarks>
internal static class HarnessRepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>FS-13 — the module whose Fixtures table is the set these fixtures must be.</summary>
    internal static string Fs13 =>
        Path.Combine(Root, "docs", "FS", "FS-13-corpus-oracle-harness.md");

    /// <summary>
    /// The rubric — normative for every threshold and band an expected fragment states (FS-13
    /// §Purpose defers all of them to it).
    /// </summary>
    internal static string Rubric => Path.Combine(Root, "docs", "RUBRIC.md");

    /// <summary>The harness fixture tree.</summary>
    internal static string HarnessFixtures =>
        Path.Combine(Root, "spec", "fixtures", HarnessPairs.Area);

    /// <summary>The tree README, whose §3 table is the fragment schema.</summary>
    internal static string HarnessFixturesReadme => Path.Combine(HarnessFixtures, "README.md");

    /// <summary>One fixture's directory.</summary>
    /// <param name="fixtureId">The fixture id, which is the directory name.</param>
    /// <returns>The absolute path.</returns>
    internal static string Fixture(string fixtureId) => Path.Combine(HarnessFixtures, fixtureId);

    /// <summary>A file inside one fixture's directory.</summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The absolute path.</returns>
    internal static string FixtureFile(string fixtureId, string fileName) =>
        Path.Combine(Fixture(fixtureId), fileName);

    /// <summary>
    /// A file inside a fixture directory of any area — <c>spec/fixtures/&lt;AREA&gt;/&lt;name&gt;/</c>.
    /// </summary>
    /// <remarks>
    /// The one fixture outside <c>HARNESS/</c> this project reads today is
    /// <c>spec/fixtures/PDF/min-text</c>, whose committed <c>expected.pdf</c> FS-07 §4 asks to be
    /// verified "by extracting fixture pages with PdfPig (harness-only dependency)". The document
    /// was produced by the engine's emitter and is pinned there by <c>tests/Rendlio.Render.Pdf.Tests</c>;
    /// this project reads the committed bytes only, so the rule that nothing here references
    /// <c>src/</c> is unchanged.
    /// </remarks>
    /// <param name="fixtureId">The fixture id, <c>&lt;AREA&gt;/&lt;name&gt;</c>.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The absolute path.</returns>
    internal static string SpecFixtureFile(string fixtureId, string fileName) =>
        Path.Combine(Root, "spec", "fixtures", fixtureId.Replace('/', Path.DirectorySeparatorChar), fileName);

    /// <summary>A path as the repo names it: relative to the root, forward-slashed.</summary>
    /// <param name="absolutePath">The absolute path.</param>
    /// <returns>The repo-relative path.</returns>
    internal static string Relative(string absolutePath) =>
        Path.GetRelativePath(Root, absolutePath).Replace(Path.DirectorySeparatorChar, '/');

    private static string Locate()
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

        throw new InvalidOperationException(
            $"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
