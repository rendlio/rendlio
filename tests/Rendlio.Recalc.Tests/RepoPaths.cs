namespace Rendlio.Recalc.Tests;

/// <summary>
/// Locates the repo files these tests treat as oracles — the FS module that owns the W6xxx
/// range. Walks up from the test assembly rather than using compile-time source paths, which the
/// deterministic-source-path rewriting on CI would break.
/// </summary>
internal static class RepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>The FS module that owns the W6xxx codes — the only normative copy of the table.</summary>
    internal static string Fs11 => Path.Combine(Root, "docs", "FS", "FS-11-recalculation.md");

    /// <summary>
    /// FS-11 §6's Supported Profile document, as committed — the artefact published on
    /// rendlio.com and the one <c>Rendlio.Recalc</c> embeds.
    /// </summary>
    internal static string RecalcProfile =>
        Path.Combine(Root, "spec", "recalc-profile-v1.yaml");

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
