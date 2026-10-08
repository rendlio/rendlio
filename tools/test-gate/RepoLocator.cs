namespace Rendlio.Tools.TestGate;

/// <summary>
/// Finds the repo root: the nearest ancestor of the current directory containing
/// <c>rendlio.sln</c>, the same marker the test suites' own <c>RepoPaths</c> walk to. Anchored on
/// the solution rather than on <c>spec/test-assemblies.json</c> so that <c>update</c> can write the
/// manifest for the first time. Paths in tool output are always repo-relative with forward slashes,
/// so output never leaks a machine or user name — and a finding copied out of a CI log says the
/// same thing on a developer's box.
/// </summary>
internal static class RepoLocator
{
    /// <summary>The file that identifies the repo root.</summary>
    internal const string Marker = "rendlio.sln";

    /// <summary>Returns the repo root, or <see langword="null"/> when no ancestor qualifies.</summary>
    /// <param name="startDirectory">Where the upward walk starts.</param>
    /// <returns>The absolute repo root, or null.</returns>
    internal static string? Locate(string startDirectory)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            if (File.Exists(Absolute(directory.FullName, Marker)))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Absolute path of a repo-relative, forward-slashed path.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="relativePath">Repo-relative, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string Absolute(string repoRoot, string relativePath) =>
        Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// Repo-relative, forward-slashed form of an absolute path. Falls back to the file name when
    /// the path lies outside the repo — a results directory handed in with <c>--results</c> may
    /// legitimately be anywhere, and "../../../../tmp/x.trx" identifies nothing.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="absolutePath">The absolute path.</param>
    /// <returns>A short, portable name for the file.</returns>
    internal static string Display(string repoRoot, string absolutePath)
    {
        string relative = Path.GetRelativePath(repoRoot, absolutePath).Replace(Path.DirectorySeparatorChar, '/');
        return relative.StartsWith("../", StringComparison.Ordinal)
            ? Path.GetFileName(absolutePath)
            : relative;
    }
}
