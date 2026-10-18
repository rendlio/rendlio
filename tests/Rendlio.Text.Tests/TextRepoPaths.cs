namespace Rendlio.Text.Tests;

/// <summary>
/// Locates the repo and its fixture tree. Same contract, and the same reason, as
/// <c>Rendlio.Ooxml.Tests.RepoPaths</c>: walked up from the test assembly rather than taken from a
/// compile-time source path, which CI's deterministic-path rewriting erases.
/// </summary>
internal static class TextRepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>Absolute path of a fixture directory named <c>AREA/name</c>.</summary>
    /// <param name="areaAndName">The fixture id, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string Fixture(string areaAndName) =>
        Path.Combine(Root, "spec", "fixtures", areaAndName.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Absolute path of one file inside a fixture directory.</summary>
    /// <param name="areaAndName">The fixture id, forward-slashed.</param>
    /// <param name="relative">The path within the fixture, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string FixtureFile(string areaAndName, string relative) =>
        Path.Combine(Fixture(areaAndName), relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The text of a repo-relative document.</summary>
    /// <param name="relative">The path, forward-slashed.</param>
    /// <returns>The document's text.</returns>
    internal static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)));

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
