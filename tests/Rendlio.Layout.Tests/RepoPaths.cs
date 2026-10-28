namespace Rendlio.Layout.Tests;

/// <summary>
/// Locates the repo files these tests treat as oracles — FS-03 itself, FS-04 §5.10's committed
/// glyph asset, and the project files whose shape FS-00 §4's dependency rule is a claim about.
/// Walks up from the test assembly rather than using compile-time source paths, which the
/// deterministic-source-path rewriting on CI would break.
/// </summary>
internal static class RepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>The normative CF icon asset FS-04 §5.10 names.</summary>
    internal static string CfIconAsset => File("spec/icons/cf-icons.json");

    /// <summary>Where generated inspection artefacts go. Gitignored.</summary>
    internal static string Artifacts => File("artifacts");

    /// <summary>Absolute path of a repo-relative file.</summary>
    internal static string File(string relative) =>
        Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Text of a repo-relative file.</summary>
    internal static string Text(string relative) => System.IO.File.ReadAllText(File(relative));

    /// <summary>Lines of a repo-relative file.</summary>
    internal static string[] Lines(string relative) => System.IO.File.ReadAllLines(File(relative));

    /// <summary>An absolute path back as a repo-relative one, for failure messages.</summary>
    internal static string Relative(string absolute) =>
        Path.GetRelativePath(Root, absolute).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>Absolute path of a fixture directory named <c>AREA/name</c>.</summary>
    /// <param name="areaAndName">The fixture id, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string Fixture(string areaAndName) =>
        File("spec/fixtures/" + areaAndName);

    /// <summary>Absolute path of one file inside a fixture directory.</summary>
    /// <param name="areaAndName">The fixture id, forward-slashed.</param>
    /// <param name="relative">The path within the fixture, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string FixtureFile(string areaAndName, string relative) =>
        File("spec/fixtures/" + areaAndName + "/" + relative);

    /// <summary>Every <c>*.cs</c> under a repo-relative directory, build output excluded.</summary>
    internal static IEnumerable<string> Sources(string relativeDirectory)
    {
        string directory = File(relativeDirectory);
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
                .Where(static path =>
                    !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
            : [];
    }

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (System.IO.File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
