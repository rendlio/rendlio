namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// Locates the repo files these tests treat as oracles — the FS modules, the feature registry
/// and the project files whose shape FS-02's rulings rest on. Walks up from the test assembly
/// rather than using compile-time source paths, which the deterministic-source-path rewriting
/// on CI would break.
/// </summary>
internal static class RepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>Absolute path of a repo-relative file.</summary>
    internal static string File(string relative) =>
        Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Text of a repo-relative file.</summary>
    internal static string Text(string relative) => System.IO.File.ReadAllText(File(relative));

    /// <summary>Lines of a repo-relative file.</summary>
    internal static string[] Lines(string relative) => System.IO.File.ReadAllLines(File(relative));

    /// <summary>A fixture directory under <c>spec/fixtures/</c>, e.g. <c>NUM/invalid-formats</c>.</summary>
    internal static string Fixture(string areaAndName) => File("spec/fixtures/" + areaAndName);

    /// <summary>A fixture's <c>input.xlsx</c>.</summary>
    internal static string FixtureInput(string areaAndName) =>
        Path.Combine(Fixture(areaAndName), NumFixtures.InputFileName);

    /// <summary>Every fixture directory under one area, repo-relative and ordinal-sorted.</summary>
    internal static IEnumerable<string> FixturesIn(string area)
    {
        string directory = File("spec/fixtures/" + area);
        return Directory.Exists(directory)
            ? Directory.EnumerateDirectories(directory)
                .Select(path => area + "/" + Path.GetFileName(path))
                .Order(StringComparer.Ordinal)
            : [];
    }

    /// <summary>An absolute path back as a repo-relative one, for failure messages.</summary>
    internal static string Relative(string absolute) =>
        Path.GetRelativePath(Root, absolute).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>
    /// Every <c>*.md</c> and <c>*.json</c> under a repo-relative directory, repo-relative and
    /// ordinal-sorted, or empty when the directory does not exist. The prose and data files an
    /// FS citation can be written into, as distinct from <see cref="Sources"/>' code.
    /// </summary>
    internal static IEnumerable<string> Documents(string relativeDirectory)
    {
        string directory = File(relativeDirectory);
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Where(static path => path.EndsWith(".md", StringComparison.Ordinal)
                    || path.EndsWith(".json", StringComparison.Ordinal))
                .Select(Relative)
                .Order(StringComparer.Ordinal)
            : [];
    }

    /// <summary>Every <c>*.cs</c> under a repo-relative directory, or empty when it has none.</summary>
    internal static IEnumerable<string> Sources(string relativeDirectory)
    {
        string directory = File(relativeDirectory);
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
                .Where(static path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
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
