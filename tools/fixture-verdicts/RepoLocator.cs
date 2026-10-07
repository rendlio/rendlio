namespace Rendlio.Tools.FixtureVerdicts;

/// <summary>
/// Finds the repo root: the nearest ancestor of the current directory containing
/// <c>spec/excel-verdicts.json</c>. Paths in tool output are always repo-relative with forward
/// slashes, so output never leaks a machine or user name.
/// </summary>
internal static class RepoLocator
{
    /// <summary>Returns the repo root, or <see langword="null"/> when no ancestor qualifies.</summary>
    /// <param name="startDirectory">Where the upward walk starts.</param>
    /// <returns>The absolute repo root, or null.</returns>
    internal static string? Locate(string startDirectory)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            if (File.Exists(Absolute(directory.FullName, Message.LedgerRelativePath)))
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

    /// <summary>Repo-relative, forward-slashed form of an absolute path (output is portable).</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="absolutePath">The absolute path.</param>
    /// <returns>The repo-relative path.</returns>
    internal static string Relative(string repoRoot, string absolutePath) =>
        Path.GetRelativePath(repoRoot, absolutePath).Replace(Path.DirectorySeparatorChar, '/');
}
