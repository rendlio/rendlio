namespace ZooSweep.Tests;

/// <summary>
/// Locates the fixture tree. Walks up from the test assembly rather than using compile-time
/// source paths, which the deterministic-source-path rewriting on CI would break.
/// </summary>
internal static class RepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>Absolute path of a fixture directory named <c>AREA/name</c>.</summary>
    /// <param name="areaAndName">The fixture's <c>AREA/name</c>.</param>
    /// <returns>Its absolute path.</returns>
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

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
