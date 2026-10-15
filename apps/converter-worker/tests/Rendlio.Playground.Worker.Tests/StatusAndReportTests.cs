using System.Reflection;
using System.Text.Json;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Jobs;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The <c>status.json</c> documents FS-16 §5 writes, and the compat-report fields it reads.
/// </summary>
public sealed class StatusAndReportTests
{
    private static readonly DateTimeOffset Instant =
        new(2026, 8, 19, 9, 15, 0, TimeSpan.Zero);

    [Fact]
    public void Given_a_job_id_When_the_status_path_is_composed_Then_it_is_results_jobId_status_json()
    {
        JobStatus.BlobPath(JobMessages.JobId)
            .ShouldBe($"results/{JobMessages.JobId}/status.json");
    }

    [Fact]
    public void Given_step_1_When_the_running_document_is_written_Then_it_is_the_shape_FS16_quotes()
    {
        // `{ "status": "running", "startedUtc": ... }` — two fields, no more.
        JsonElement document = Parse(JobStatus.RunningDocument(Instant));

        document.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "startedUtc"]);
        document.GetProperty("status").GetString().ShouldBe("running");
        document.GetProperty("startedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
    }

    [Fact]
    public void Given_step_6_When_the_done_document_is_written_Then_it_is_the_shape_FS16_quotes()
    {
        // `{ "status": "done", "exitCode": 1, "pages": 12, "thumbnails": 3, "finishedUtc": ... }`
        JsonElement document = Parse(JobStatus.DoneDocument(exitCode: 1, pages: 12, thumbnails: 3, Instant));

        document.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "exitCode", "pages", "thumbnails", "finishedUtc"]);
        document.GetProperty("status").GetString().ShouldBe("done");
        document.GetProperty("exitCode").GetInt32().ShouldBe(1);
        document.GetProperty("pages").GetInt32().ShouldBe(12);
        document.GetProperty("thumbnails").GetInt32().ShouldBe(3);
        document.GetProperty("finishedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
    }

    [Fact]
    public void Given_a_failure_When_the_document_is_written_Then_it_names_the_reason()
    {
        JsonElement document = Parse(JobStatus.FailedDocument(JobFailureReason.Timeout, Instant));

        document.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", JobStatus.FailureProperty, "finishedUtc"]);
        document.GetProperty("status").GetString().ShouldBe("failed");
        document.GetProperty(JobStatus.FailureProperty).GetString().ShouldBe("timeout");
    }

    [Fact]
    public void Given_a_non_UTC_clock_When_a_document_is_stamped_Then_the_instant_is_written_in_UTC()
    {
        // The field is named *Utc. A worker whose host sat in another zone would otherwise publish a
        // local instant under a UTC name, and the API polling it (§3.2) has no way to tell.
        var elsewhere = new DateTimeOffset(2026, 8, 19, 11, 15, 0, TimeSpan.FromHours(2));

        Parse(JobStatus.RunningDocument(elsewhere)).GetProperty("startedUtc").GetString()
            .ShouldBe("2026-08-19T09:15:00Z");
    }

    [Fact]
    public void Given_a_status_document_When_it_is_serialised_Then_it_carries_no_byte_order_mark()
    {
        // The API serves these bytes through to a browser, and a BOM ahead of `{` is a parse error in
        // more than one JSON reader.
        JobStatus.RunningDocument(Instant)[0].ShouldBe((byte)'{');
    }

    [Fact]
    public void Given_a_report_with_W8109_When_it_is_read_Then_it_says_timeout()
    {
        CompatReport report = ReadReport("""
            {
              "result": { "status": "resource-limit", "exitCode": 4 },
              "pages": { "count": 0 },
              "warnings": [
                { "code": "W9001", "severity": "warn", "message": "No licence found" },
                { "code": "W8109", "severity": "error", "message": "Conversion exceeded the 60-second timeout" }
              ]
            }
            """);

        report.SaysTimeout.ShouldBeTrue();
        report.Status.ShouldBe("resource-limit");
        report.ExitCode.ShouldBe(4);
        report.WarningCodes.ShouldBe(["W9001", "W8109"]);
    }

    [Fact]
    public void Given_a_report_with_a_different_limit_When_it_is_read_Then_it_does_not_say_timeout()
    {
        // W8110 is the memory cap, which is the other exit-4 the FS-16 §5 step 4 parenthetical
        // distinguishes.
        ReadReport("""
            {
              "result": { "status": "resource-limit", "exitCode": 4 },
              "pages": { "count": 0 },
              "warnings": [{ "code": "W8110", "severity": "error", "message": "Memory use exceeded the cap" }]
            }
            """).SaysTimeout.ShouldBeFalse();
    }

    [Fact]
    public void Given_a_report_When_it_is_read_Then_no_warning_message_is_kept()
    {
        // Only `code` is read out of warnings[]. A message names sheets and cells (FS-09), which is
        // content, and content never leaves the worker's process — not into a log, a metric or a
        // status document.
        CompatReport report = ReadReport("""
            {
              "result": { "status": "warnings", "exitCode": 1 },
              "pages": { "count": 3 },
              "warnings": [{ "code": "W8109", "severity": "error", "message": "Q3 Revenue!B12 overflowed" }]
            }
            """);

        report.WarningCodes.ShouldBe(["W8109"]);

        // And the type has nowhere to put one: its whole surface is the four field paths FS-16 §5 and
        // §9 need. A property added here that carried a message would fail this line before it reached
        // a log.
        typeof(CompatReport)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(property => property.Name)

            // The record's own synthesised member, not a field of the report.
            .Where(name => name != "EqualityContract")
            .Order(StringComparer.Ordinal)
            .ShouldBe(["ExitCode", "Pages", "SaysTimeout", "Status", "WarningCodes"]);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "result": null, "pages": "three", "warnings": {} }""")]
    [InlineData("""{ "warnings": [ 7, null, { "code": 42 } ] }""")]
    public void Given_a_report_that_is_not_the_expected_shape_When_it_is_read_Then_it_degrades_rather_than_throws(
        string json)
    {
        // The report is a diagnostic the worker consults; the exit code is the contract. A reader that
        // threw on an unexpected shape would turn a mapped failure into a different one.
        CompatReport report = ReadReport(json);

        report.Pages.ShouldBe(0);
        report.WarningCodes.ShouldBeEmpty();
        report.SaysTimeout.ShouldBeFalse();
    }

    [Fact]
    public void Given_no_report_at_all_When_it_is_read_Then_the_result_is_null()
    {
        // CONFORMANCE.md §3: PLAY_STUB_EXIT=5 produces "exit 5, no report". The mapping has to reach
        // internal_error from the exit code alone.
        CompatReport.ReadOrNull(Path.Combine(Path.GetTempPath(), "rendlio-no-such-report.json"))
            .ShouldBeNull();
    }

    [Fact]
    public void Given_exit_4_with_no_report_When_it_is_mapped_Then_it_is_resource_limit_and_not_timeout()
    {
        // FS-16 §5 step 4's parenthetical is "when the report SAYS the limit was the timeout", so no
        // report means not the timeout — and resource_limit is the exit code's own meaning.
        var outcome = JobOutcome.FromCli(
            new CliResult(ExitCodes.ResourceLimit, HardKilled: false, TimeSpan.Zero, string.Empty),
            report: null);

        outcome.Reason.ShouldBe(JobFailureReason.ResourceLimit);
        outcome.NeedsOpsAlert.ShouldBeFalse();
    }

    [Fact]
    public void Given_an_exit_code_outside_the_FS10_table_When_it_is_mapped_Then_it_is_an_internal_error()
    {
        // FS-10 §4 defines 0..5 and §9 freezes the table, so this is unreachable through the contract —
        // but not through the OS: a child that dies on a signal reports 128+n, and a runtime that fails
        // to start reports its own code. The worker does not know what happened, which is what
        // internal_error means, and it alerts.
        var outcome = JobOutcome.FromCli(
            new CliResult(139, HardKilled: false, TimeSpan.Zero, string.Empty),
            report: null);

        outcome.Reason.ShouldBe(JobFailureReason.InternalError);
        outcome.NeedsOpsAlert.ShouldBeTrue();
    }

    private static JsonElement Parse(byte[] document) =>
        JsonDocument.Parse(document).RootElement.Clone();

    private static CompatReport ReadReport(string json)
    {
        using var document = JsonDocument.Parse(json);
        var report = CompatReport.Read(document.RootElement);
        report.ShouldNotBeNull();
        return report;
    }
}
