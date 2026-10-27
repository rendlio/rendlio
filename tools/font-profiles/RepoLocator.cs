namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Finds the repo root: the nearest ancestor of the current directory holding <c>rendlio.sln</c> —
/// the marker <c>tests/Rendlio.Harness.Cli</c> already walks to, so the two tools that read
/// <c>spec/font-profiles/</c> agree on where it is.
/// </summary>
/// <remarks>
/// Paths in output are repo-relative and forward-slashed, so a diagnostic copied out of a CI log
/// says the same thing on a developer's box and never carries a machine or user name. A
/// materialised profile directory is legitimately outside the repo, and is named in full when it
/// is.
/// </remarks>
internal static class RepoLocator
{
    /// <summary>The file that identifies the repo root.</summary>
    internal const string Marker = "rendlio.sln";

    /// <summary>Returns the repo root, or <see langword="null"/> when no ancestor qualifies.</summary>
    /// <param name="startDirectory">Where the upward walk starts.</param>
    /// <returns>The absolute repo root, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="startDirectory"/> is null.</exception>
    internal static string? Locate(string startDirectory)
    {
        ArgumentNullException.ThrowIfNull(startDirectory);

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
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static string Absolute(string repoRoot, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(relativePath);

        return Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>
    /// Repo-relative forward-slashed form of an absolute path — or the path itself,
    /// forward-slashed, when it lies outside the repo.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="absolutePath">The absolute path.</param>
    /// <returns>A short, portable name for the file.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static string Display(string repoRoot, string absolutePath)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(absolutePath);

        string relative = Path.GetRelativePath(repoRoot, absolutePath)
            .Replace(Path.DirectorySeparatorChar, '/');

        return relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? absolutePath.Replace(Path.DirectorySeparatorChar, '/')
            : relative;
    }
}
