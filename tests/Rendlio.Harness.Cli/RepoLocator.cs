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
    /// Absolute path of a repo-relative path that is required to stay inside the repo, or
    /// <see langword="false"/> when the path is rooted or climbs out of it.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="relativePath">The candidate, as a document wrote it.</param>
    /// <param name="absolute">The resolved absolute path, or null when the path was rejected.</param>
    /// <returns><see langword="true"/> when the path resolves inside the repo.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para><strong>Why this is not <see cref="Absolute"/>.</strong> <c>Path.Combine</c> returns its
    /// second operand unchanged when that operand is rooted, on Windows and on Linux both. A caller
    /// that means "a file the repo carries" and combines gets "a file anywhere on this machine" —
    /// with no error, because the path it names does exist. Containment has to be asserted, not
    /// assumed from the shape of the input.</para>
    /// <para><strong>Rooted is decided by the string, not by the host.</strong>
    /// <c>Path.IsPathRooted</c> answers differently on the two operating systems this repo gates on:
    /// <c>C:/x</c> is rooted on Windows and an ordinary relative name on Linux. Deciding it here from
    /// the characters means one input gets one verdict everywhere, which is the same reason entry
    /// order is ordinal (<c>docs/DEVELOPMENT.md</c> §6 checklist row 2).</para>
    /// <para><strong>What it does not do.</strong> Symbolic links are not resolved, so a link
    /// committed inside the repo that points outside it still passes. Following them would make the
    /// verdict depend on the checkout rather than on the bytes under review.</para>
    /// </remarks>
    internal static bool TryResolveInside(string repoRoot, string relativePath, out string? absolute)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(relativePath);

        absolute = null;
        if (string.IsNullOrWhiteSpace(relativePath) || LooksRooted(relativePath))
        {
            return false;
        }

        string root;
        string candidate;
        try
        {
            root = Path.GetFullPath(repoRoot);
            candidate = Path.GetFullPath(Absolute(root, relativePath));
        }
        catch (ArgumentException)
        {
            // An embedded NUL or another character the platform refuses. Rejected as a path, not
            // raised: a sidecar is under review here, and its contents are a finding rather than a
            // crash.
            return false;
        }
        catch (IOException)
        {
            // PathTooLongException.
            return false;
        }

        string back = Path.GetRelativePath(root, candidate).Replace('\\', '/');
        if (Path.IsPathRooted(back) || back == ".." || back.StartsWith("../", StringComparison.Ordinal))
        {
            return false;
        }

        absolute = candidate;
        return true;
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

    /// <summary>
    /// Whether a path is rooted under <em>either</em> platform's reading — a leading separator of
    /// either kind, or a drive-letter prefix.
    /// </summary>
    /// <param name="path">A non-empty path.</param>
    /// <returns><see langword="true"/> when it is not a plain relative path anywhere.</returns>
    /// <remarks>
    /// Internal rather than private because <see cref="HarnessConfigReader"/> asks the same question
    /// of <c>confidentialRunner.store</c>, and for the same reason: that value is a Windows path in a
    /// committed file that Linux CI reads, where <see cref="Path.IsPathRooted(string)"/> answers
    /// <see langword="false"/> for <c>C:/rendlio-store</c> and the shape check would refuse the pin on
    /// one platform only (<c>docs/DEVELOPMENT.md</c> §6 checklist row 2).
    /// </remarks>
    internal static bool LooksRooted(string path) =>
        path.Length > 0
        && (path[0] is '/' or '\\'
            || (path.Length >= 2 && path[1] == ':' && char.IsAsciiLetter(path[0])));
}
