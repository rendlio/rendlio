namespace Rendlio.Report.Tests;

/// <summary>
/// Locates repo files the tests treat as oracles — the published schema and the fixture tree.
/// Walks up from the test assembly rather than using compile-time source paths, which the
/// deterministic-source-path rewriting on CI would break.
/// </summary>
internal static class RepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>The published compat-report schema — the contract the report types must satisfy.</summary>
    internal static string CompatReportSchema => Path.Combine(Root, "schemas", "compat-report.v1.schema.json");

    /// <summary>Absolute path of a fixture directory named <c>AREA/name</c>.</summary>
    internal static string Fixture(string areaAndName) =>
        Path.Combine(Root, "spec", "fixtures", areaAndName.Replace('/', Path.DirectorySeparatorChar));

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
