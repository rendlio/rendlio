namespace Rendlio.Engine.Tests;

/// <summary>
/// The code in <c>src/</c> asks for no clock, no random number, no environment variable and no culture
/// of the machine, so that the same input gives the same bytes (FS-00 §3 R4, §9). Analyzer
/// RENDLIO002 refuses <c>DateTime.Now</c>, <c>Random</c> and <c>Guid.NewGuid</c> at build time. This
/// file reads the sources of every project for the other ways to the same thing, which no analyzer
/// knows: <c>DateTime.UtcNow</c>, an environment variable, a random temp name. Most of them would
/// change no page today, so no test of a page would see them.
/// </summary>
public sealed class EngineDeterminismSourceTests
{
    private static readonly string[] BannedFragments =
    [
        "DateTime.Now",
        "DateTime.UtcNow",
        "DateTime.Today",
        "DateTimeOffset.Now",
        "DateTimeOffset.UtcNow",
        "Guid.NewGuid",
        "new Random",
        "Random.Shared",
        "RandomNumberGenerator",
        "Environment.TickCount",
        "Path.GetRandomFileName",
        "Path.GetTempFileName",
        "Directory.CreateTempSubdirectory",
        "GetEnvironmentVariable",
        "CultureInfo.CurrentCulture",
        "CultureInfo.CurrentUICulture",
    ];

    /// <summary>
    /// The places that may, each with the words it may use. The two hosts read the clock and the
    /// random bytes once and hand them to the engine as values.
    /// </summary>
    private static readonly string[] Allowed =
    [
        // The rule's own text names what it refuses.
        "Rendlio.Analyzers/RendlioRules.cs: DateTime.Now",
        "Rendlio.Analyzers/RendlioRules.cs: Guid.NewGuid",
        "Rendlio.Analyzers/RendlioRules.cs: Random.Shared",

        "Rendlio.Cli/CliHost.cs: DateTime.UtcNow",
        "Rendlio.Cli/CliHost.cs: GetEnvironmentVariable",
        "Rendlio.Cli/CliHost.cs: RandomNumberGenerator",
        "Rendlio.Sheets/Conversion.cs: DateTime.UtcNow",
        "Rendlio.Sheets/Conversion.cs: RandomNumberGenerator",

        // RENDLIO_MAX_*, RENDLIO_TIMEOUT and RENDLIO_SANDBOX: what a host sets for its process.
        "Rendlio.Ooxml/ResourceLimits.cs: GetEnvironmentVariable",
        "Rendlio.Ooxml/SandboxPolicy.cs: GetEnvironmentVariable",
    ];

    [Fact]
    public void Only_the_named_places_read_the_clock_a_random_source_the_environment_or_the_culture()
    {
        string src = Path.Combine(RepoPaths.Root, "src");
        List<string> found = [];

        foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            string id = Path.GetRelativePath(src, path).Replace('\\', '/');

            // Authored sources only: bin/ and obj/ hold files the SDK generated.
            if (id.Contains("/obj/", StringComparison.Ordinal) || id.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            // A remark may name what the code beside it must not do.
            string[] code =
            [
                .. File.ReadLines(path)
                    .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)),
            ];

            found.AddRange(BannedFragments
                .Where(banned => code.Any(line => line.Contains(banned, StringComparison.Ordinal)))
                .Select(banned => $"{id}: {banned}"));
        }

        found.Except(Allowed).ShouldBeEmpty(
            "This would make a page or a report differ between two runs or two computers. "
            + "Take the value from the caller.");
        Allowed.Except(found).ShouldBeEmpty("These no longer need their exception.");
    }

    [Fact]
    public void The_temp_suffix_is_declared_as_a_compile_time_constant()
    {
        // A const cannot be computed at run time, so the suffix cannot acquire a clock- or
        // random-derived component without the change being visible in this test's failure.
        string source = File.ReadAllText(
            Path.Combine(RepoPaths.Root, "src", "Rendlio.Engine", "PartialOutputScope.cs"));

        source.ShouldContain("public const string PartialSuffix = \".rendlio-partial\";");
    }
}

/// <summary>
/// Locates the repo. Walks up from the test assembly rather than using compile-time source
/// paths, which the deterministic-source-path rewriting on CI would break.
/// </summary>
internal static class RepoPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>Absolute path of a fixture directory named <c>AREA/name</c>.</summary>
    /// <param name="areaAndName">The fixture id, e.g. <c>SEC/cancel</c>.</param>
    /// <returns>The directory path. It is not created.</returns>
    internal static string Fixture(string areaAndName) =>
        Path.Combine(Root, "spec", "fixtures", areaAndName.Replace('/', Path.DirectorySeparatorChar));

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

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
