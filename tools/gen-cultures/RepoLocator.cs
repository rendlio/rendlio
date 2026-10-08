namespace Rendlio.Tools.GenCultures;

/// <summary>
/// Finds the repo root: the nearest ancestor of the current directory containing
/// <c>rendlio.sln</c>. Paths the tool prints are always repo-relative with forward slashes,
/// so its output never leaks a machine or user name.
/// </summary>
internal static class RepoLocator
{
    /// <summary>The marker file that identifies the repo root.</summary>
    internal const string MarkerFileName = "rendlio.sln";

    /// <summary>Returns the repo root, or <see langword="null"/> when no ancestor qualifies.</summary>
    /// <param name="startDirectory">Where to start walking up from.</param>
    /// <returns>The repo root, or null.</returns>
    internal static string? Locate(string startDirectory)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, MarkerFileName)))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Absolute path of a repo-relative, forward-slashed path.</summary>
    /// <param name="repoRoot">The repo root.</param>
    /// <param name="relativePath">The repo-relative path.</param>
    /// <returns>The absolute path.</returns>
    internal static string Absolute(string repoRoot, string relativePath) =>
        Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
