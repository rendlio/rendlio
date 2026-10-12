namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The repo locations this suite reads. Resolved by walking up from the test assembly rather than
/// from a compile-time source path, so the suite works from any working directory and from a
/// published test output.
/// </summary>
/// <remarks>
/// The same shape as the engine suites' <c>RepoPaths</c> helpers (for example
/// <c>tests/Rendlio.Report.Tests/RepoPaths.cs</c>); duplicated rather than shared because this
/// project deliberately references nothing in the engine tree.
/// </remarks>
internal static class RepoPaths
{
    /// <summary>The file that marks the repo root. The apps lane has its own solution, but it
    /// lives inside the engine monorepo, and the schema it validates against is at the root.</summary>
    private const string RootMarker = "rendlio.sln";

    private static readonly Lazy<string> LazyRoot = new(static () =>
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, RootMarker)))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"Could not find {RootMarker} above '{AppContext.BaseDirectory}'.");
    });

    /// <summary>The repo root.</summary>
    internal static string Root => LazyRoot.Value;

    /// <summary><c>apps/</c> — the Lane B tree.</summary>
    internal static string Apps => Path.Combine(Root, "apps");

    /// <summary>The conformance fixtures directory.</summary>
    internal static string Fixtures => Path.Combine(Apps, "cli-conformance", "fixtures");

    /// <summary>
    /// CONFORMANCE.md itself — the document this suite executes. Read by
    /// <see cref="ConformanceDocumentTests"/>, which holds the few claims §4 makes <em>about</em>
    /// the suite to the suite.
    /// </summary>
    internal static string ConformanceDocument =>
        Path.Combine(Apps, "cli-conformance", "CONFORMANCE.md");

    /// <summary>
    /// The FS-09 report schema, consumed verbatim from the engine lane and never mutated
    /// (CONFORMANCE.md §1 standing assertion 1).
    /// </summary>
    internal static string ReportSchema =>
        Path.Combine(Root, "schemas", "compat-report.v1.schema.json");

    /// <summary>
    /// The CI workflow that runs this suite — the stub leg on every PR and the real-CLI leg of
    /// CONFORMANCE.md §5. Read by <see cref="RealLegRosterTests"/>, which holds the real leg's row
    /// filter to the trait vocabulary the suite actually carries.
    /// </summary>
    /// <remarks>
    /// The apps lane's own workflow, not the engine's <c>build.yml</c>. Same practice as the engine
    /// suites, which read <c>.github/workflows/fuzz-nightly.yml</c> to hold its matrix to FS-12
    /// §14.1 (<c>tests/Rendlio.Fuzz.Tests/RepoTree.cs</c>): a hand-kept list in YAML that nothing
    /// compares against the code it selects is a list that drifts.
    /// </remarks>
    internal static string AppsWorkflow =>
        Path.Combine(Root, ".github", "workflows", "apps-ci.yml");

    /// <summary>One fixture's absolute path.</summary>
    /// <param name="name">File name as CONFORMANCE.md §2 spells it, e.g. <c>valid.xlsx</c>.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="FileNotFoundException">The fixture is not committed.</exception>
    internal static string Fixture(string name)
    {
        string path = Path.Combine(Fixtures, name);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Conformance fixture '{name}' is missing from {Fixtures}. Every CONFORMANCE.md §2 "
                + "row names its fixture; an absent one silently changes what the row proves.",
                path);
        }

        return path;
    }
}
