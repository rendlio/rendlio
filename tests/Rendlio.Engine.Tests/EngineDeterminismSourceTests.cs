namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-00 §9 / FS-12 §1.5: no clock, no randomness in engine code. Analyzer RENDLIO002 will
/// enforce this across every <c>src/Rendlio.*</c> project; until it ships, the §10 protocol
/// carries its own guard, because the fixed temp suffix of §10.1 is exactly the rule's
/// load-bearing case — a temp name derived from the clock or a GUID would still pass every
/// behavioural test in this project while making a leftover unfindable.
/// </summary>
public sealed class EngineDeterminismSourceTests
{
    private static readonly string[] BannedFragments =
    [
        "DateTime.Now",
        "DateTime.UtcNow",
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
    ];

    [Fact]
    public void No_engine_source_derives_a_value_from_the_clock_or_a_random_source()
    {
        string engine = Path.Combine(RepoPaths.Root, "src", "Rendlio.Engine");

        // Authored sources only: bin/ and obj/ hold SDK-generated files whose content is not
        // this repo's to keep clean.
        IReadOnlyList<string> sources =
        [
            .. Directory.EnumerateFiles(engine, "*.cs", SearchOption.AllDirectories)
                .Where(static path => !path.Contains(
                    Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal))
                .Where(static path => !path.Contains(
                    Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal)),
        ];

        sources.ShouldNotBeEmpty();
        foreach (string source in sources)
        {
            string text = File.ReadAllText(source);
            foreach (string banned in BannedFragments)
            {
                text.ShouldNotContain(
                    banned,
                    Case.Sensitive,
                    $"'{banned}' in {Path.GetFileName(source)} would make engine output vary between runs.");
            }
        }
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
