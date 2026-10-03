using System.Text.Json;

namespace SecStatus.Tests;

/// <summary>
/// Runs the tool against THIS repository — the invocation `security-status.yml` gates on. Every
/// other test here works in a temp tree so the suite stays stable as SEC features and fixtures
/// land; the cost is that nothing would cover the real invocation, and a committed ledger that
/// this tool rejects would only surface on a Friday.
/// </summary>
public sealed class RealRepositoryTests
{
    /// <summary>
    /// A fixed instant, so this suite has no wall clock in it. Whether a committed crash is past
    /// its FS-12 §14.5 deadline is a live question and belongs to the weekly artifact, not to a
    /// PR gate that would go red for a crash somebody is already working on. What is asserted here
    /// is the time-independent half: the ledger is one this tool accepts, and the document it
    /// produces agrees with the tree it describes.
    /// </summary>
    private const string Now = "2026-08-21T00:00:00Z";

    [Fact]
    public void The_committed_ledger_and_registry_produce_a_document()
    {
        ToolRun run = Run();

        run.ExitCode.ShouldBe(
            0,
            $"sec-status failed against the real repo — the weekly workflow runs this.\n{run.Stderr}");

        JsonElement document = JsonDocument.Parse(run.Stdout).RootElement;
        document.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        document.GetProperty("secFixtures").GetProperty("features").GetInt32().ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Every_SEC_feature_the_registry_declares_a_fixture_for_has_one_on_disk()
    {
        // `missing` is the state that means the registry claims coverage nobody wrote. It is zero
        // today and there is no reason for it ever not to be — REG002 would object at G1 anyway,
        // and until the gate flips this is the only thing that says so.
        JsonElement fixtures = Document().GetProperty("secFixtures");

        string[] missing =
        [
            .. fixtures.GetProperty("rows").EnumerateArray()
                .Where(row => row.GetProperty("state").GetString() == "missing")
                .Select(row => row.GetProperty("id").GetString() ?? string.Empty),
        ];

        missing.ShouldBeEmpty();
        fixtures.GetProperty("missing").GetInt32().ShouldBe(0);
    }

    [Fact]
    public void Every_committed_regression_input_is_counted()
    {
        // Ties the number in the artifact to the tree it claims to describe, rather than to the
        // ledger's own opinion of how many crashes have been closed.
        string corpus = Path.Combine(RepoRoot.Path, "spec", "fuzz-corpus");
        int onDisk = Directory.EnumerateDirectories(corpus).Sum(target => Directory.EnumerateFiles(target).Count());

        Document().GetProperty("fuzzCrashes").GetProperty("regressionInputs").GetInt32().ShouldBe(onDisk);
    }

    [Fact]
    public void The_release_blocked_flag_agrees_with_the_open_crash_count()
    {
        // FS-12 §14.5 in one boolean. A release checklist reads this field and nothing else, so
        // it must never be able to disagree with the count beside it.
        JsonElement document = Document();
        int open = document.GetProperty("fuzzCrashes").GetProperty("open").GetInt32();

        document.GetProperty("releaseBlocked").GetBoolean().ShouldBe(open > 0);
    }

    private static JsonElement Document() => JsonDocument.Parse(Run().Stdout).RootElement.Clone();

    private static ToolRun Run() => TestRepo.RunRaw(["--now", Now, "--repo-root", RepoRoot.Path]);
}

/// <summary>
/// Locates the repo root by walking up from the test assembly to <c>rendlio.sln</c>. Not from a
/// compile-time source path: CI's deterministic-source-path rewriting would break that.
/// </summary>
internal static class RepoRoot
{
    /// <summary>The absolute repo root.</summary>
    internal static string Path { get; } = Locate();

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
