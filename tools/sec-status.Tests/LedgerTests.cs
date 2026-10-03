namespace SecStatus.Tests;

/// <summary>
/// <c>spec/fuzz-crashes.json</c> is the only record of an open fuzz crash — FS-12 §14.5 makes one
/// a release blocker, and the corpus tree cannot hold it because the PR replay net would go red.
/// So the ledger is load-bearing, and a row that says something impossible has to stop the
/// artifact being written rather than be averaged into it.
/// </summary>
/// <remarks>
/// Each case below is a way of quietly losing a crash: a row against a target nobody can replay,
/// a duplicate id, a "fixed" with no fix, a repro path pointing at nothing. All of them would
/// otherwise produce a document that looks fine and undercounts.
/// </remarks>
public class LedgerTests
{
    private const string Now = "2026-08-21T12:00:00Z";

    [Fact]
    public void An_empty_ledger_is_valid_and_reports_nothing_open()
    {
        using var repo = TestRepo.Create();

        ToolRun run = repo.Run("--now", Now);

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("\"open\": 0");
        run.Stdout.ShouldContain("\"releaseBlocked\": false");
        run.Stdout.ShouldContain("\"oldestOpenAgeHours\": null");
    }

    [Fact]
    public void A_missing_ledger_is_unreadable_rather_than_an_empty_one()
    {
        // The difference matters: "no file" is a broken checkout, "no rows" is a clean quarter.
        // Treating the first as the second is how a status document starts lying.
        using var repo = TestRepo.Create();
        File.Delete(repo.Absolute("spec/fuzz-crashes.json"));

        ToolRun run = repo.Run("--now", Now);

        run.ExitCode.ShouldBe(2);
        run.Codes.ShouldContain("SEC001");
    }

    [Fact]
    public void A_ledger_that_is_not_json_is_unreadable()
    {
        using var repo = TestRepo.Create();
        repo.Write("spec/fuzz-crashes.json", "{ this is not json\n");

        ToolRun run = repo.Run("--now", Now);

        run.ExitCode.ShouldBe(2);
        run.Codes.ShouldContain("SEC002");
    }

    [Fact]
    public void An_unknown_schema_version_stops_the_run()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger("[]", schemaVersion: 2);

        ToolRun run = repo.Run("--now", Now);

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldContain("SEC003");
    }

    [Theory]
    [InlineData("SEC004", """[{ "target": "OoxmlPackage", "state": "open", "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "x" }]""")]
    [InlineData(
        "SEC005",
        """
        [{ "id": "a", "target": "OoxmlPackage", "state": "open", "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "x" },
         { "id": "a", "target": "OoxmlPackage", "state": "open", "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "y" }]
        """)]
    [InlineData("SEC006", """[{ "id": "a", "target": "NoSuchTarget", "state": "open", "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "x" }]""")]
    [InlineData("SEC007", """[{ "id": "a", "target": "OoxmlPackage", "state": "triaged", "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "x" }]""")]
    [InlineData("SEC008", """[{ "id": "a", "target": "OoxmlPackage", "state": "fixed", "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "x" }]""")]
    [InlineData(
        "SEC009",
        """[{ "id": "a", "target": "OoxmlPackage", "state": "open", "discoveredUtc": "2026-08-20T00:00:00Z", "repro": "spec/fuzz-corpus/OoxmlPackage/gone", "summary": "x" }]""")]
    [InlineData("SEC010", """[{ "id": "a", "target": "OoxmlPackage", "state": "open", "discoveredUtc": "2026-08-20T00:00:00Z" }]""")]
    [InlineData("SEC011", """[{ "id": "a", "target": "OoxmlPackage", "state": "open", "summary": "x" }]""")]
    [InlineData("SEC012", """[{ "id": "a", "target": "OoxmlPackage", "state": "open", "discoveredUtc": "last tuesday", "summary": "x" }]""")]
    [InlineData(
        "SEC013",
        """[{ "id": "a", "target": "OoxmlPackage", "state": "open", "discoveredUtc": "2026-08-20T00:00:00Z", "filedUtc": "2025-08-20T00:00:00Z", "summary": "x" }]""")]
    public void An_impossible_row_is_a_finding_and_no_document_is_written(string code, string crashes)
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(crashes);
        string outPath = Path.Combine(repo.Root, "artifacts", "security-status.json");

        ToolRun run = repo.Run("--now", Now, "--out", outPath);

        run.ExitCode.ShouldBe(1, run.Stderr);
        run.Codes.ShouldContain(code, $"stderr was:\n{run.Stderr}");
        File.Exists(outPath).ShouldBeFalse(
            "A rejected ledger must leave no artifact behind — a stale one on disk would be copied "
                + "into the scoreboard as if it were this week's.");
    }

    [Fact]
    public void A_closed_crash_needs_its_fix_date_and_its_committed_repro()
    {
        // The pair that keeps a closed crash closed: the date says when, the bytes are what
        // tests/Rendlio.Fuzz.Tests replays on every PR (FS-12 §14.2).
        using var repo = TestRepo.Create();
        repo.Write("spec/fuzz-corpus/OoxmlPackage/eocd-offset-overflow", "PK");
        repo.WriteLedger(
            """
            [{ "id": "a", "target": "OoxmlPackage", "state": "fixed",
               "discoveredUtc": "2026-08-01T00:00:00Z", "filedUtc": "2026-08-01T06:00:00Z",
               "assessedUtc": "2026-08-01T12:00:00Z", "fixedUtc": "2026-08-03T00:00:00Z",
               "repro": "spec/fuzz-corpus/OoxmlPackage/eocd-offset-overflow",
               "summary": "central directory offset past EOF" }]
            """);

        ToolRun run = repo.Run("--now", Now);

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("\"open\": 0");
        run.Stdout.ShouldContain("\"fixed\": 1");
        run.Stdout.ShouldContain("\"regressionInputs\": 1");
        run.Stdout.ShouldContain("\"releaseBlocked\": false");
    }
}
