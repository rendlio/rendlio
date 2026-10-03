using System.Text.Json;

namespace SecStatus.Tests;

/// <summary>
/// The numbers the Friday scoreboard copies. Each one is a claim someone will act on — an SLA
/// breach, a blocked release — so each is measured here against a ledger whose answer is known by
/// construction.
/// </summary>
public class StatusDocumentTests
{
    /// <summary>A crash found at 2026-08-20T00:00:00Z, with whatever clocks the test wants stopped.</summary>
    /// <param name="filed">The <c>filedUtc</c> value, or null.</param>
    /// <param name="assessed">The <c>assessedUtc</c> value, or null.</param>
    /// <returns>The one-row <c>crashes</c> array.</returns>
    private static string OpenCrash(string? filed = null, string? assessed = null) =>
        $$"""
        [{ "id": "zip-eocd-overflow", "target": "OoxmlPackage", "state": "open",
           "discoveredUtc": "2026-08-20T00:00:00Z",
           "filedUtc": {{Quote(filed)}}, "assessedUtc": {{Quote(assessed)}},
           "summary": "central directory offset past EOF" }]
        """;

    private static string Quote(string? value) => value is null ? "null" : "\"" + value + "\"";

    [Fact]
    public void An_open_crash_blocks_the_release_and_is_aged_from_its_discovery()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(OpenCrash(filed: "2026-08-20T04:00:00Z", assessed: "2026-08-20T20:00:00Z"));

        JsonElement document = Emit(repo, "2026-08-21T09:30:00Z");
        JsonElement crashes = document.GetProperty("fuzzCrashes");

        crashes.GetProperty("open").GetInt32().ShouldBe(1);
        crashes.GetProperty("oldestOpenId").GetString().ShouldBe("zip-eocd-overflow");
        document.GetProperty("releaseBlocked").GetBoolean().ShouldBeTrue();

        // 33.5 hours, floored — an SLA is not met early by a rounding rule.
        crashes.GetProperty("oldestOpenAgeHours").GetInt64().ShouldBe(33);
    }

    [Theory]
    [InlineData("2026-08-20T23:00:00Z", false)]  // 23 h — inside the 24 h filing deadline
    [InlineData("2026-08-21T00:00:00Z", false)]  // exactly 24 h — the deadline is not yet past
    [InlineData("2026-08-21T01:00:00Z", true)]   // 25 h — overdue
    public void The_filing_clock_runs_out_at_24_hours(string now, bool overdue)
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(OpenCrash());

        string[] ids = Ids(Emit(repo, now).GetProperty("fuzzCrashes").GetProperty("filingOverdue"));

        ids.ShouldBe(overdue ? ["zip-eocd-overflow"] : []);
    }

    [Theory]
    [InlineData("2026-08-22T00:00:00Z", false)]  // exactly 48 h
    [InlineData("2026-08-22T01:00:00Z", true)]   // 49 h — overdue
    public void The_assessment_clock_runs_out_at_48_hours(string now, bool overdue)
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(OpenCrash(filed: "2026-08-20T04:00:00Z"));

        JsonElement crashes = Emit(repo, now).GetProperty("fuzzCrashes");

        Ids(crashes.GetProperty("assessmentOverdue")).ShouldBe(overdue ? ["zip-eocd-overflow"] : []);

        // The filing clock was stopped four hours in, so it must stay stopped however late it gets.
        Ids(crashes.GetProperty("filingOverdue")).ShouldBeEmpty();
    }

    [Fact]
    public void The_oldest_open_crash_is_the_one_reported_even_when_a_newer_one_is_filed_later()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(
            """
            [{ "id": "newer", "target": "SheetXml", "state": "open",
               "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "b" },
             { "id": "older", "target": "OoxmlPackage", "state": "open",
               "discoveredUtc": "2026-08-10T00:00:00Z", "summary": "a" }]
            """);

        JsonElement crashes = Emit(repo, "2026-08-21T00:00:00Z").GetProperty("fuzzCrashes");

        // Ledger order is filing order, not age order. Reporting the first row would understate
        // the age by ten days on exactly the data that matters most.
        crashes.GetProperty("oldestOpenId").GetString().ShouldBe("older");
        crashes.GetProperty("oldestOpenAgeHours").GetInt64().ShouldBe(264);
        crashes.GetProperty("open").GetInt32().ShouldBe(2);
    }

    [Fact]
    public void SEC_features_are_counted_as_covered_uncovered_or_missing()
    {
        using var repo = TestRepo.Create();

        JsonElement fixtures = Emit(repo, "2026-08-21T00:00:00Z").GetProperty("secFixtures");

        // The default tree: one SEC row with a fixture that exists, one with none, one PARSE row
        // that must not be counted at all.
        fixtures.GetProperty("features").GetInt32().ShouldBe(2);
        fixtures.GetProperty("covered").GetInt32().ShouldBe(1);
        fixtures.GetProperty("uncovered").GetInt32().ShouldBe(1);
        fixtures.GetProperty("missing").GetInt32().ShouldBe(0);
    }

    [Fact]
    public void A_declared_fixture_that_is_not_on_disk_is_missing_not_covered()
    {
        // The sharper of the two gaps: "no fixture" is a known debt, "a fixture the registry names
        // and nobody wrote" reads as coverage in every other view.
        using var repo = TestRepo.Create();
        Directory.Delete(repo.Absolute("spec/fixtures/SEC/zip-slip"));

        JsonElement fixtures = Emit(repo, "2026-08-21T00:00:00Z").GetProperty("secFixtures");

        fixtures.GetProperty("covered").GetInt32().ShouldBe(0);
        fixtures.GetProperty("missing").GetInt32().ShouldBe(1);
        fixtures.GetProperty("rows")[0].GetProperty("state").GetString().ShouldBe("missing");
        fixtures.GetProperty("rows")[0].GetProperty("id").GetString().ShouldBe("F-SEC-zip-guard");
    }

    [Fact]
    public void The_document_is_byte_identical_for_the_same_tree_and_the_same_instant()
    {
        // The property that makes the artifact quotable: two runs of the same commit at the same
        // --now cannot disagree, so a scoreboard row can be re-derived from a commit hash.
        using var repo = TestRepo.Create();

        ToolRun first = repo.Run("--now", "2026-08-21T09:30:00Z");
        ToolRun second = repo.Run("--now", "2026-08-21T09:30:00Z");

        first.Stdout.ShouldBe(second.Stdout);
        first.Stdout.ShouldContain("\"generatedUtc\": \"2026-08-21T09:30:00Z\"");
    }

    [Fact]
    public void An_offset_instant_is_normalised_to_UTC()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(OpenCrash());

        JsonElement document = Emit(repo, "2026-08-21T11:30:00+02:00");

        document.GetProperty("generatedUtc").GetString().ShouldBe("2026-08-21T09:30:00Z");
        document.GetProperty("fuzzCrashes").GetProperty("oldestOpenAgeHours").GetInt64().ShouldBe(33);
    }

    private static JsonElement Emit(TestRepo repo, string now)
    {
        ToolRun run = repo.Run("--now", now);

        run.ExitCode.ShouldBe(0, run.Stderr);
        return JsonDocument.Parse(run.Stdout).RootElement.Clone();
    }

    private static string[] Ids(JsonElement array) =>
        [.. array.EnumerateArray().Select(element => element.GetString() ?? string.Empty)];
}
