namespace Rendlio.Charts.Tests;

/// <summary>
/// Locates the repo files these tests treat as oracles — FS-05 itself and the committed CHT
/// fixture. Walks up from the test assembly rather than using compile-time source paths, which the
/// deterministic-source-path rewriting on CI would break.
/// </summary>
internal static class RepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>FS-05, the normative document behind every assertion in this project.</summary>
    internal const string Fs05 = "docs/FS/FS-05-charts.md";

    /// <summary>Absolute path of a repo-relative file.</summary>
    /// <param name="relative">The repo-relative path, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string File(string relative) =>
        Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Text of a repo-relative file.</summary>
    /// <param name="relative">The repo-relative path, forward-slashed.</param>
    /// <returns>The file's whole text.</returns>
    internal static string Text(string relative) => System.IO.File.ReadAllText(File(relative));

    /// <summary>Absolute path of one file inside a fixture directory.</summary>
    /// <param name="areaAndName">The fixture id, forward-slashed.</param>
    /// <param name="fileName">The workbook's file name.</param>
    /// <returns>The absolute path.</returns>
    internal static string FixtureFile(string areaAndName, string fileName) =>
        File("spec/fixtures/" + areaAndName + "/" + fileName);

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

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
