namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The lane's committed files, read from disk so the tests assert against the artefacts a deployer
/// and a developer actually use rather than against copies of them.
/// </summary>
internal static class LaneFiles
{
    /// <summary>The lane README — the developer-facing half of FS-16 §3.</summary>
    internal const string ReadmeRelativePath = "README.md";

    /// <summary>The committed sample-gallery document, before URL resolution.</summary>
    internal const string SamplesDocumentRelativePath =
        "src/Rendlio.Playground.Api/Samples/samples.v1.json";

    /// <summary>The image definition the Container Apps revision runs (RE-1140).</summary>
    internal const string DockerfileRelativePath = "Dockerfile";

    /// <summary>The build-context exclusions that Dockerfile is built with.</summary>
    internal const string DockerignoreRelativePath = "Dockerfile.dockerignore";

    /// <summary><c>apps/playground-api/</c>, found by walking up from the test assembly.</summary>
    internal static string LaneRoot { get; } = FindLaneRoot();

    /// <summary>The repository root, found by walking up from <see cref="LaneRoot"/>.</summary>
    internal static string RepoRoot { get; } = FindRepoRoot();

    /// <summary>Absolute path of a lane-relative file.</summary>
    /// <param name="relativePath">Path under <c>apps/playground-api/</c>.</param>
    /// <returns>The absolute path.</returns>
    internal static string Absolute(string relativePath) =>
        Path.Combine(LaneRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Absolute path of a repository-relative file.</summary>
    /// <param name="relativePath">Path under the repository root.</param>
    /// <returns>The absolute path.</returns>
    internal static string RepoAbsolute(string relativePath) =>
        Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Reads a lane-relative file, newlines normalised to <c>\n</c>.</summary>
    /// <param name="relativePath">Path under <c>apps/playground-api/</c>.</param>
    /// <returns>The file's text.</returns>
    internal static string ReadText(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Reads a repository-relative file, newlines normalised to <c>\n</c>.</summary>
    /// <param name="relativePath">Path under the repository root.</param>
    /// <returns>The file's text.</returns>
    /// <remarks>
    /// The lane's image is built and published from files outside the lane — the workflow that
    /// gates it, and the root MSBuild files its build stage copies — so the assertions about it
    /// have to read above <see cref="LaneRoot"/>. Nothing here writes.
    /// </remarks>
    internal static string ReadRepoText(string relativePath) =>
        File.ReadAllText(RepoAbsolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string FindLaneRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(
                directory.FullName,
                SamplesDocumentRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"no {SamplesDocumentRelativePath} above {AppContext.BaseDirectory} — the lane root could not be located");
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? directory = new(LaneRoot);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"no rendlio.sln above {LaneRoot} — the repository root could not be located");
    }
}
