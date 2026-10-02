namespace Rendlio.Analyzers.Tests;

/// <summary>
/// Locates the repo files these tests read as oracles — the MSBuild files that wire the analyzers
/// up, and the real <c>src/Rendlio.Report</c> source RENDLIO003 is anchored on. Walks up from the
/// test assembly rather than using a compile-time source path, which CI's deterministic-path
/// rewriting breaks.
/// </summary>
internal static class RepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>The tree <c>src/Directory.Build.props</c> governs.</summary>
    internal static string SourceRoot => Path.Combine(Root, "src");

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
