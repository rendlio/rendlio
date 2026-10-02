namespace Rendlio.Fuzz.Tests;

/// <summary>
/// Locates the committed trees this suite asserts against: the seed corpora, the minimised
/// crash corpus, the nightly workflow and FS-12 itself.
/// </summary>
internal static class RepoTree
{
    /// <summary>Where <c>afl-fuzz -i</c> reads its starting inputs from (FS-12 §14.2).</summary>
    internal const string SeedsDirectory = "spec/fuzz-seeds";

    /// <summary>Where minimised crashes are committed as regression inputs (FS-12 §14.2).</summary>
    internal const string CorpusDirectory = "spec/fuzz-corpus";

    /// <summary>The nightly job whose matrix has to mirror the registry.</summary>
    internal const string NightlyWorkflow = ".github/workflows/fuzz-nightly.yml";

    /// <summary>The normative target table.</summary>
    internal const string SecurityFs = "docs/FS/FS-12-security-hostile-files.md";

    /// <summary>
    /// The repo root, identified by <c>rendlio.sln</c>. Walked up from the test assembly rather
    /// than taken from a compile-time source path, which CI's deterministic-path rewriting
    /// erases — the same approach <c>Rendlio.Cli.Tests</c> uses.
    /// </summary>
    /// <returns>The absolute repo root.</returns>
    /// <exception cref="InvalidOperationException">No <c>rendlio.sln</c> above the test assembly.</exception>
    internal static string Root()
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

    /// <summary>Resolves a repo-relative path.</summary>
    /// <param name="relative">Path relative to the repo root, with forward slashes.</param>
    /// <returns>The absolute path.</returns>
    internal static string Absolute(string relative) =>
        Path.Combine(Root(), relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The seed files committed for one target, in a stable order.</summary>
    /// <param name="target">The target name.</param>
    /// <returns>Absolute paths, ordinal-sorted; empty when the directory does not exist.</returns>
    internal static IReadOnlyList<string> Seeds(string target)
    {
        string directory = Absolute(SeedsDirectory + "/" + target);
        return Directory.Exists(directory) ? Sorted(directory) : [];
    }

    /// <summary>The minimised crashes committed for one target, in a stable order.</summary>
    /// <param name="target">The target name.</param>
    /// <returns>Absolute paths, ordinal-sorted; empty until the first crash is filed.</returns>
    internal static IReadOnlyList<string> CrashRegressions(string target)
    {
        string directory = Absolute(CorpusDirectory + "/" + target);
        return Directory.Exists(directory) ? Sorted(directory) : [];
    }

    private static string[] Sorted(string directory) =>
        [.. Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal)];
}
