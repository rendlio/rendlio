namespace Rendlio.Harness.Cli;

/// <summary>
/// Finds the repo root: the nearest ancestor of the current directory holding <c>rendlio.sln</c> —
/// the same marker every tool and test suite in this repo walks to.
/// </summary>
/// <remarks>
/// Repo files are named in output as repo-relative forward-slashed paths, so a diagnostic copied out
/// of a CI log says the same thing on a developer's box and never carries a machine or user name.
/// Corpus entries are named relative to the <em>corpus</em> root instead (see
/// <see cref="CorpusEntry.RelativePath"/>), because a corpus root is legitimately outside the repo.
/// </remarks>
internal static class RepoLocator
{
    /// <summary>The file that identifies the repo root.</summary>
    internal const string Marker = "rendlio.sln";

    /// <summary>The feature registry rule 3 checks tags against.</summary>
    internal const string RegistryRelativePath = "spec/features.yaml";

    /// <summary>The committed harness configuration (FS-13 §1.2).</summary>
    internal const string ConfigRelativePath = "spec/harness-config.yaml";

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
    /// Repo-relative, forward-slashed form of an absolute path — or the path itself, forward-slashed,
    /// when it lies outside the repo.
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

        // A corpus root outside the repo comes back as "../../.." plus a machine path. Naming it is
        // still better than naming nothing — the operator chose it on the command line — but it is
        // never the form a repo file is named in.
        return relative.StartsWith("../", StringComparison.Ordinal)
            ? absolutePath.Replace(Path.DirectorySeparatorChar, '/')
            : relative;
    }
}
