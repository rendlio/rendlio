namespace Rendlio.Harness.Pipeline;

/// <summary>
/// The repo root, and paths named the way the repo names them.
/// </summary>
/// <remarks>
/// <para>Walks up from the running assembly rather than using compile-time source paths, which
/// CI's deterministic-source-path rewriting erases. Same shape as
/// <c>tests/Rendlio.Report.Tests/RepoPaths.cs</c> and
/// <c>tests/Rendlio.Harness.Cli.Tests/TestCorpus.LocateRepoRoot</c>.</para>
/// <para><strong>Why the pipeline needs a root at all.</strong> Two reasons, and both are about
/// naming rather than about reading: <see cref="RendlioSheetsCli"/> locates the built <c>rendlio</c>
/// binary relative to it and runs the engine from it, and <c>DiffPipeline</c> names a committed
/// fixture repo-relatively in a finding, because <c>candidate.pdf</c> in a diagnostic does not say
/// whose.</para>
/// <para><strong>It used to carry the fixture paths too, and no longer does.</strong> Those belong
/// to the suite, not to the pipeline: <c>tests/Rendlio.Harness/HarnessFixturePaths.cs</c> holds
/// them and reads <see cref="Root"/> from here, so the directory walk is written once in the
/// family rather than copied for the sake of the reference this project does not take.</para>
/// </remarks>
internal static class HarnessRepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>A path as the repo names it: relative to the root, forward-slashed.</summary>
    /// <param name="absolutePath">The absolute path.</param>
    /// <returns>The repo-relative path.</returns>
    internal static string Relative(string absolutePath) =>
        Path.GetRelativePath(Root, absolutePath).Replace(Path.DirectorySeparatorChar, '/');

    private static string Locate()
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

        throw new InvalidOperationException(
            $"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
