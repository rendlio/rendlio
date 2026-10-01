namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// Finds the repo root: the nearest ancestor of the current directory containing
/// <c>spec/features.yaml</c>. Paths in tool output are always repo-relative with
/// forward slashes, so output never leaks a machine or user name.
/// </summary>
internal static class RepoLocator
{
    internal const string RegistryRelativePath = "spec/features.yaml";

    /// <summary>Returns the repo root, or <see langword="null"/> when no ancestor qualifies.</summary>
    internal static string? Locate(string startDirectory)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "spec", "features.yaml")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Absolute path of a repo-relative, forward-slashed path.</summary>
    internal static string Absolute(string repoRoot, string relativePath) =>
        Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Repo-relative, forward-slashed form of an absolute path (§7: paths are portable).</summary>
    internal static string Relative(string repoRoot, string absolutePath) =>
        Path.GetRelativePath(repoRoot, absolutePath).Replace('\\', '/');
}
