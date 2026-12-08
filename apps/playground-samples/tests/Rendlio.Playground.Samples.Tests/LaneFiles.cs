namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The committed files these rows read, and the binary they run — located by walking up from the
/// test assembly, so the suite works from any working directory and from a published output.
/// </summary>
internal static class LaneFiles
{
    /// <summary>The file that marks the repository root.</summary>
    private const string RootMarker = "rendlio.sln";

    /// <summary>The repository root.</summary>
    internal static string Root { get; } = FindRoot();

    /// <summary><c>apps/playground-samples/</c>.</summary>
    internal static string Lane => Path.Combine(Root, "apps", "playground-samples");

    /// <summary>The lane README.</summary>
    internal static string Readme => Path.Combine(Lane, "README.md");

    /// <summary>
    /// This suite's own asset-server fixture, read as text — its class remarks are the second copy of
    /// the co-tenancy measurement the README states.
    /// </summary>
    /// <remarks>
    /// Read as a source file rather than through reflection because what drifts is the prose, and
    /// XML doc comments are not in the assembly. This file's remarks have gone stale twice already
    /// (a collection cardinal and an assembly row count, both caught by a human reading the diff),
    /// which is why the numbers RE-695 added to them are held by a row.
    /// </remarks>
    internal static string LocalAssetServerSource => Path.Combine(
        Lane, "tests", "Rendlio.Playground.Samples.Tests", "LocalAssetServer.cs");

    /// <summary>The public sample workbooks.</summary>
    internal static string Fixtures => Path.Combine(Lane, "fixtures");

    /// <summary>The fixtures README — the prose half of the recipe.</summary>
    internal static string FixturesReadme => Path.Combine(Fixtures, "README.md");

    /// <summary>The FS-09 report schema, consumed verbatim from the engine lane.</summary>
    internal static string ReportSchema => Path.Combine(Root, "schemas", "compat-report.v1.schema.json");

    /// <summary>The workflow that runs the generator at release time.</summary>
    internal static string PublishWorkflow =>
        Path.Combine(Root, ".github", "workflows", "apps-publish.yml");

    /// <summary>The conformance suite's invocation vectors — the original this lane copies.</summary>
    internal static string ConformanceInvocations => Path.Combine(
        Root, "apps", "cli-conformance", "Rendlio.CliConformance.Tests", "Invocations.cs");

    /// <summary>The conformance suite's schema validator — the original this lane copies.</summary>
    internal static string ConformanceValidator => Path.Combine(
        Root, "apps", "cli-conformance", "Rendlio.CliConformance.Tests", "JsonSchemaValidator.cs");

    /// <summary>The tool's own copy of the schema validator.</summary>
    internal static string ToolValidator => Path.Combine(
        Lane, "src", "Rendlio.Playground.Samples", "JsonSchemaValidator.cs");

    /// <summary>The tool's own copy of the invocation vectors.</summary>
    internal static string ToolInvocations => Path.Combine(
        Lane, "src", "Rendlio.Playground.Samples", "Invocations.cs");

    /// <summary>
    /// The generator itself — the only place the vectors above are actually invoked, read as text
    /// because one of its arguments cannot be observed from a run.
    /// </summary>
    internal static string ToolGeneration => Path.Combine(
        Lane, "src", "Rendlio.Playground.Samples", "SampleGeneration.cs");

    /// <summary>The committed gallery document the playground API embeds and serves.</summary>
    internal static string ServedDocument => Path.Combine(
        Root, "apps", "playground-api", "src", "Rendlio.Playground.Api", "Samples", "samples.v1.json");

    /// <summary>Reads a file, newlines normalised to <c>\n</c>.</summary>
    /// <param name="path">The absolute path.</param>
    /// <returns>The text.</returns>
    internal static string ReadText(string path) =>
        File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// The binary under test: <c>CLI_UNDER_TEST</c> when set, otherwise the stub's build output
    /// beside this suite's own.
    /// </summary>
    /// <remarks>
    /// <para>The same seam and the same fallback as
    /// <c>apps/cli-conformance/Rendlio.CliConformance.Tests/CliUnderTest.cs</c>, and never a silent
    /// skip: a suite that cannot locate its binary must FAIL, because a skipped contract reads as a
    /// kept one. <c>apps-ci.yml</c> exports the variable pointing at the published stub; a bare
    /// <c>dotnet test apps/apps.sln</c> on a developer machine lands on the fallback.</para>
    /// <para><c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/</c> is pinned repo-wide by
    /// <c>Directory.Build.props</c> (FS-00 §5) and both projects are net10.0 members of
    /// <c>apps/apps.sln</c>, so the stub's output sits at the same Configuration and TFM as this
    /// suite's.</para>
    /// </remarks>
    internal static string CliUnderTest { get; } = ResolveCli();

    /// <summary>The value of <c>CLI_UNDER_TEST_KIND</c>, defaulting to <c>stub</c>.</summary>
    internal static string CliKind =>
        Environment.GetEnvironmentVariable("CLI_UNDER_TEST_KIND") is { Length: > 0 } kind ? kind : "stub";

    private static string ResolveCli()
    {
        string? configured = Environment.GetEnvironmentVariable("CLI_UNDER_TEST");
        if (configured is { Length: > 0 })
        {
            File.Exists(configured).ShouldBeTrue(
                $"CLI_UNDER_TEST points at '{configured}', which does not exist.");
            return Path.GetFullPath(configured);
        }

        DirectoryInfo tfm = new(AppContext.BaseDirectory);
        DirectoryInfo configuration = Parent(tfm, "the Configuration directory");
        DirectoryInfo bin = Parent(configuration, "bin");
        DirectoryInfo project = Parent(bin, "the test project directory");
        DirectoryInfo tests = Parent(project, "apps/playground-samples/tests");
        DirectoryInfo lane = Parent(tests, "apps/playground-samples");
        DirectoryInfo apps = Parent(lane, "apps");

        bin.Name.ShouldBe("bin", $"Unexpected output layout under '{AppContext.BaseDirectory}'.");
        apps.Name.ShouldBe("apps", $"Unexpected output layout under '{AppContext.BaseDirectory}'.");

        string fallback = Path.Combine(
            apps.FullName,
            "stub-cli",
            "bin",
            configuration.Name,
            tfm.Name,
            OperatingSystem.IsWindows() ? "rendlio.exe" : "rendlio");

        File.Exists(fallback).ShouldBeTrue(
            $"CLI_UNDER_TEST is unset and the stub's own binary is not at '{fallback}'. Build "
            + "apps/apps.sln first, or export CLI_UNDER_TEST with an absolute path to the binary "
            + "under test (which is what apps-ci.yml does).");

        return fallback;
    }

    private static DirectoryInfo Parent(DirectoryInfo directory, string expected) =>
        directory.Parent
        ?? throw new InvalidOperationException(
            $"'{directory.FullName}' has no parent, so {expected} cannot be resolved.");

    private static string FindRoot()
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

        throw new InvalidOperationException(
            $"Could not find {RootMarker} above '{AppContext.BaseDirectory}'.");
    }
}
