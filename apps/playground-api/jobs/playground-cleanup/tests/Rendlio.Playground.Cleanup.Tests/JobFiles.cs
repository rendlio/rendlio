namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// The job's committed files, read from disk so the tests assert against the artefacts a deployer
/// and a developer actually use rather than against copies of them.
/// </summary>
internal static class JobFiles
{
    /// <summary>The job README — the operator-facing half of FS-16 §6.</summary>
    internal const string ReadmeRelativePath = "README.md";

    /// <summary>The image definition the ACA Job runs.</summary>
    internal const string DockerfileRelativePath = "Dockerfile";

    /// <summary>The marker that identifies the job root while walking up from the test assembly.</summary>
    private const string MarkerRelativePath =
        "src/Rendlio.Playground.Cleanup/Rendlio.Playground.Cleanup.csproj";

    /// <summary>
    /// <c>apps/playground-api/jobs/playground-cleanup/</c>, found by walking up from the test
    /// assembly.
    /// </summary>
    internal static string JobRoot { get; } = FindJobRoot();

    /// <summary>The repository root, found by walking up from <see cref="JobRoot"/>.</summary>
    internal static string RepoRoot { get; } = FindRepoRoot();

    /// <summary>Reads a repo-relative file, newlines normalised to <c>\n</c>.</summary>
    /// <param name="relativePath">Path under the repository root.</param>
    /// <returns>The file's text.</returns>
    internal static string ReadRepoText(string relativePath) =>
        File.ReadAllText(Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Absolute path of a repository-relative file.</summary>
    /// <param name="relativePath">Path under the repository root.</param>
    /// <returns>The absolute path.</returns>
    /// <remarks>
    /// The image is built from the repository root, so the paths its Dockerfile names resolve
    /// against <see cref="RepoRoot"/> and not <see cref="JobRoot"/>. Nothing here writes.
    /// </remarks>
    internal static string RepoAbsolute(string relativePath) =>
        Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Absolute path of a job-relative file.</summary>
    /// <param name="relativePath">Path under the job root.</param>
    /// <returns>The absolute path.</returns>
    internal static string Absolute(string relativePath) =>
        Path.Combine(JobRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Reads a job-relative file, newlines normalised to <c>\n</c>.</summary>
    /// <param name="relativePath">Path under the job root.</param>
    /// <returns>The file's text.</returns>
    internal static string ReadText(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string FindJobRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(
                directory.FullName,
                MarkerRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"no {MarkerRelativePath} above {AppContext.BaseDirectory} — the job root could not be located");
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? directory = new(JobRoot);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"no rendlio.sln above {JobRoot} — the repository root could not be located");
    }
}
