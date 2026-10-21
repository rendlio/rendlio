namespace Rendlio.Playground.Samples;

/// <summary>
/// The repository locations this tool reads, resolved by walking up from the assembly rather than
/// from a compile-time source path — so it runs from any working directory and from a published
/// output.
/// </summary>
/// <remarks>
/// The same shape as
/// <c>apps/cli-conformance/Rendlio.CliConformance.Tests/RepoPaths.cs</c>, and duplicated for the
/// same reason that file gives: this project deliberately references nothing in the engine tree.
/// Both defaults below can be overridden on the command line, because the release pipeline runs
/// the tool from a checkout and a future ops step may not.
/// </remarks>
internal static class LanePaths
{
    /// <summary>
    /// The file that marks the repo root. The apps lane has its own solution, but it lives inside
    /// the engine monorepo and the schema it validates against is at the root.
    /// </summary>
    private const string RootMarker = "rendlio.sln";

    private static readonly Lazy<string> LazyRoot = new(static () =>
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, RootMarker)))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new SampleGenerationException(
            $"could not find {RootMarker} above '{AppContext.BaseDirectory}'. Pass --fixtures and "
            + "--schema explicitly when running outside a checkout.");
    });

    /// <summary>The repository root.</summary>
    internal static string Root => LazyRoot.Value;

    /// <summary>This lane's directory.</summary>
    internal static string Lane => Path.Combine(Root, "apps", "playground-samples");

    /// <summary>The public sample workbooks.</summary>
    internal static string Fixtures => Path.Combine(Lane, "fixtures");

    /// <summary>
    /// The FS-09 report schema, consumed verbatim from the engine lane and never mutated.
    /// </summary>
    internal static string ReportSchema => Path.Combine(Root, "schemas", "compat-report.v1.schema.json");
}
