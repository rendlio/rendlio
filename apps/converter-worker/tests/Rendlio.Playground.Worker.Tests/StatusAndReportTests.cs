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
    public void Given_the_FS16_section_6_layout_When_result_paths_are_composed_Then_they_are_flat_under_the_job()
    {
        // "results/{jobId}/out.pdf | report.json | thumb-1.png..thumb-3.png | status.json" — one flat
        // prefix. The thumbnails are PRODUCED into {workRoot}/{jobId}/thumbs/ and uploaded beside the
        // rest, so a `thumbs/` segment reaching a blob path would be a layout the API cannot serve.
        JobStatus.ResultPath(JobMessages.JobId, CliInvocation.OutputFileName)
            .ShouldBe($"results/{JobMessages.JobId}/out.pdf");
        JobStatus.ResultPath(JobMessages.JobId, CliInvocation.ThumbnailName(2))
            .ShouldBe($"results/{JobMessages.JobId}/thumb-2.png");

        JobStatus.ResultPath(JobMessages.JobId, CliInvocation.ThumbnailName(2))
            .ShouldNotContain(CliInvocation.ThumbnailDirectoryName);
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
    public void Given_step_6_When_the_done_document_is_written_Then_it_is_the_shape_FS16_quotes_plus_the_mode()
    {
        // `{ "status": "done", "exitCode": 1, "pages": 12, "thumbnails": 3, "finishedUtc": ... }` —
        // §5 step 6's list — plus `mode`, which the FS does not quote and §3.4 cannot be kept
        // without. See JobStatus.ModeProperty for why the deviation is the required one.
        JsonElement document = Parse(
            JobStatus.DoneDocument(JobMode.Convert, exitCode: 1, pages: 12, thumbnails: 3, Instant));

        document.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "mode", "exitCode", "pages", "thumbnails", "finishedUtc"]);
        document.GetProperty("status").GetString().ShouldBe("done");
        document.GetProperty("mode").GetString().ShouldBe("convert");
        document.GetProperty("exitCode").GetInt32().ShouldBe(1);
        document.GetProperty("pages").GetInt32().ShouldBe(12);
        document.GetProperty("thumbnails").GetInt32().ShouldBe(3);
        document.GetProperty("finishedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
    }

    [Fact]
    public void Given_a_diagnose_job_When_the_done_document_is_written_Then_it_names_the_diagnose_pipeline()
    {
        // The row RE-246's review is about. Before it, `DoneDocument` took no mode and wrote §5 step
        // 6's list for BOTH pipelines — so a finished diagnosis reached the API as a record with no
        // discriminator, was read as a convert ([OPEN] 3's fallback), and was answered with
        // `resultUrl` plus `thumbnails` and a read SAS on an out.pdf nobody wrote.
        //
        // The literal is spelled out rather than read off JobStatus.DiagnoseMode, for the reason the
        // `errorCode` row below gives: an expectation built from the constant is satisfied by
        // whatever the constant says. And the case matters — the API matches VALUES exactly, so
        // `Diagnose` here would be a 500 rather than a near-miss.
        JsonElement document = Parse(
            JobStatus.DoneDocument(JobMode.Diagnose, exitCode: 0, pages: 0, thumbnails: 0, Instant));

        document.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "mode", "exitCode", "pages", "thumbnails", "finishedUtc"]);
        document.GetProperty("mode").GetString().ShouldBe("diagnose");
    }

    [Fact]
    public void Given_the_other_two_documents_When_they_are_written_Then_neither_carries_a_mode()
    {
        // The decision stated as an assertion. `mode` is on the `done` record and on no other: it is
        // the only one FS-16 §3.4 reaches (the API reads it on the `done` branch alone), `running` is
        // a shape §5 quotes as literal JSON with two members, and a `failed` record is written on a
        // path — JobRunner's unusable-message path — where the body never parsed and there may be no
        // mode to name. Widening either would make the field optional again, which is the disease.
        Parse(JobStatus.RunningDocument(Instant)).TryGetProperty(JobStatus.ModeProperty, out _)
            .ShouldBeFalse();
        Parse(JobStatus.FailedDocument(JobFailureReason.Timeout, Instant))
            .TryGetProperty(JobStatus.ModeProperty, out _).ShouldBeFalse();
    }

    [Fact]
    public void Given_a_mode_outside_the_two_When_a_done_document_is_asked_for_Then_it_throws()
    {
        // The failure direction is the point, and it is the same row the producing lane already has
        // for the queue message (ConvertJobMessageTests'
        // A_mode_outside_the_two_throws_rather_than_being_written_as_convert). A `_ => ConvertMode`
        // fallback here would publish a rendering's URLs for a job whose owner asked only for a
        // diagnosis — the one thing FS-16 §3.4 forbids — so a writer that cannot spell the pipeline
        // must not write the record. Unreachable through the contract today, which is exactly why it
        // needs a row: a third JobMode member has to arrive here as a decision, not an inheritance.
        Should.Throw<ArgumentOutOfRangeException>(
            () => JobStatus.DoneDocument((JobMode)42, exitCode: 0, pages: 0, thumbnails: 0, Instant));
    }

    [Fact]
    public void Given_a_failure_When_the_document_is_written_Then_it_names_the_reason()
    {
        JsonElement document = Parse(JobStatus.FailedDocument(JobFailureReason.Timeout, Instant));

        // The names are spelled out here, not read off JobStatus.FailureProperty as they were until
        // RE-407: an expectation built from the constant is satisfied by whatever the constant says,
        // so it passed just as green while the worker wrote `error` and the API read `errorCode`.
        document.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "errorCode", "finishedUtc"]);
        document.GetProperty("status").GetString().ShouldBe("failed");
        document.GetProperty("errorCode").GetString().ShouldBe("timeout");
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
                { "code": "W3022", "severity": "warn", "message": "Number clipped" },
                { "code": "W8109", "severity": "error", "message": "Conversion exceeded the 60-second timeout" }
              ]
            }
            """);

        report.SaysTimeout.ShouldBeTrue();
        report.Status.ShouldBe("resource-limit");
        report.ExitCode.ShouldBe(4);
        report.WarningCodes.ShouldBe(["W3022", "W8109"]);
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

        // And the type has nowhere to put one: its whole surface is the five field paths FS-16 §5, §7
        // and §9 need. A property added here that carried a message would fail this line before it
        // reached a log. `Features` is an entry's `id` and `status` and nothing else — see
        // FeatureAggregate, whose own surface the row below pins, and FeatureCounts for the narrower
        // reduction the §7 e-mail takes instead.
        typeof(CompatReport)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(property => property.Name)

            // The record's own synthesised member, not a field of the report.
            .Where(name => name != "EqualityContract")
            .Order(StringComparer.Ordinal)
            .ShouldBe(["ExitCode", "Features", "Pages", "SaysTimeout", "Status", "WarningCodes"]);
    }

    [Fact]
    public void Given_a_report_with_feature_aggregates_When_it_is_read_Then_only_the_id_and_the_status_are_kept()
    {
        // FS-16 §5 step 7's aggregates, and the same rule from the other array: an entry's `detail`
        // and its `locations` name sheets and cells, so the reader takes the id and the status and
        // walks past the rest. FeatureAggregate has nowhere to put either — which is what makes
        // "counts only, never content" a property of the type rather than of a call site.
        CompatReport report = ReadReport("""
            {
              "result": { "status": "warnings", "exitCode": 1 },
              "pages": { "count": 3 },
              "features": [
                {
                  "id": "F-CHT-bar",
                  "status": "approximated",
                  "count": 37,
                  "detail": "Q3 Revenue",
                  "locations": [ { "sheet": "Q3 Revenue", "ref": "B12" } ]
                },
                { "id": "F-PARSE-workbook", "status": "rendered", "count": 1 }
              ]
            }
            """);

        report.Features.Select(feature => (feature.Id, feature.Status))
            .ShouldBe([("F-CHT-bar", "approximated"), ("F-PARSE-workbook", "rendered")]);

        typeof(FeatureAggregate)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(property => property.Name)
            .Where(name => name != "EqualityContract")
            .Order(StringComparer.Ordinal)
            .ShouldBe(["Id", "Status"]);
    }

    [Theory]
    [InlineData("""{ "features": [ { "status": "rendered" } ] }""")]
    [InlineData("""{ "features": [ { "id": "F-CHT-bar" } ] }""")]
    [InlineData("""{ "features": [ { "id": 7, "status": "rendered" } ] }""")]
    [InlineData("""{ "features": [ { "id": "", "status": "rendered" } ] }""")]
    [InlineData("""{ "features": { "id": "F-CHT-bar", "status": "rendered" } }""")]
    [InlineData("""{ "features": [ 7, null ] }""")]
    public void Given_a_feature_entry_missing_half_the_label_pair_When_it_is_read_Then_it_is_skipped(string json)
    {
        // Both fields or neither: the metric is a label PAIR, and an entry missing one of them
        // cannot be counted under a status that was never stated. The schema requires both, so this
        // only fires on a document the schema would already reject — and the reader degrades rather
        // than throwing, for the same reason every other malformed field here does.
        ReadReport(json).Features.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_report_with_features_When_the_counts_are_derived_Then_only_the_per_status_totals_are_kept()
    {
        // FS-16 §7's featureSummary, and the ENG-12 line it sits behind. The report keeps each entry's
        // registry `id` because §9 makes it half a label pair; the e-mail takes this reduction of it
        // instead, so no `id`, `detail` or `locations[]` can reach a template. Entries per status and
        // not the sum of their `count` fields — 500 instances of one unsupported chart type is still
        // one thing to tell a submitter about.
        CompatReport report = ReadReport("""
            {
              "result": { "status": "unsupported-content", "exitCode": 2 },
              "pages": { "count": 3 },
              "features": [
                { "id": "F-PARSE-workbook", "status": "rendered", "count": 1 },
                { "id": "F-STY-fills", "status": "rendered", "count": 41 },
                { "id": "F-CHT-bar", "status": "approximated", "count": 2, "detail": "Q3 Revenue chart" },
                { "id": "F-PARSE-macros", "status": "unsupported", "count": 500 }
              ]
            }
            """);

        FeatureCounts.From(report.Features)
            .ShouldBe(new FeatureCounts(Rendered: 2, Approximated: 1, Unsupported: 1, Skipped: 0));

        typeof(FeatureCounts)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(property => property.Name)
            .Where(name => name != "EqualityContract")
            .Order(StringComparer.Ordinal)
            .ShouldBe(["Approximated", "Rendered", "Skipped", "Unsupported"]);
    }

    [Theory]
    [InlineData("""{ "features": [] }""")]
    [InlineData("""{ "features": {} }""")]
    [InlineData("""{ "features": [ 7, null, { "status": 42 } ] }""")]
    [InlineData("""{ "features": [ { "id": "F-CHT-bar", "status": "invented" } ] }""")]
    public void Given_features_with_no_countable_status_When_the_counts_are_derived_Then_nothing_is_counted(
        string json)
    {
        // The schema's `status` is a closed enum of four values, so a fifth means the document did not
        // validate — and folding it into one of the four would make a summary that reads plausibly and
        // is wrong. Counted nowhere instead, and the conformance suite's standing assertion 1 is where
        // a binary that emits one is caught.
        //
        // The last row is the one that reaches the reduction with an entry in hand, and it is where the
        // two surfaces part: a `status` outside the four is still half a §9 label pair, so the reader
        // keeps it — and the reduction is what declines to count it.
        FeatureCounts.From(ReadReport(json).Features).ShouldBe(FeatureCounts.None);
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

    [Fact]
    public void Given_a_report_file_that_is_not_JSON_When_it_is_read_Then_it_degrades_rather_than_throws()
    {
        // The shape-degradation rows above go through Read(JsonElement), which cannot exercise the catch
        // in ReadOrNull — a truncated file is what a child killed mid-write leaves behind, and the reader
        // has to survive it. A throw here would not stay local: JobRunner composes ReadOrNull straight
        // into JobOutcome.FromCli, so an unreadable report would turn a MAPPED failure into "failed
        // outside the CLI" — no status document, message left on the queue.
        string path = Path.Combine(
            Path.GetTempPath(),
            $"rendlio-worker-tests-{Environment.ProcessId}-truncated-report.json");

        try
        {
            File.WriteAllText(path, """{ "result": { "status": "resou""");

            CompatReport.ReadOrNull(path).ShouldBeNull();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Given_exit_4_with_an_unreadable_report_When_it_is_mapped_Then_it_is_still_resource_limit()
    {
        // The composition JobRunner performs, spelled out: ReadOrNull's null feeds FromCli, and "no
        // report" means "not the timeout" — the exit code's own meaning survives a report that did not.
        var outcome = JobOutcome.FromCli(
            new CliResult(ExitCodes.ResourceLimit, HardKilled: false, TimeSpan.Zero, string.Empty),
            CompatReport.ReadOrNull(Path.Combine(Path.GetTempPath(), "rendlio-worker-tests-absent.json")));

        outcome.Status.ShouldBe(JobStatus.Failed);
        outcome.Reason.ShouldBe(JobFailureReason.ResourceLimit);
    }

    [Fact]
    public void Given_the_same_job_twice_When_its_documents_are_written_Then_they_are_byte_identical()
    {
        // Determinism is a product feature (FS-00 §3 R4) and these bytes are served to a browser
        // unchanged. Every varying input is pinned — the clock is injected, nothing is culture-sensitive,
        // no dictionary ordering reaches the writer — so equal inputs must give equal bytes, and a
        // regression that reached for DateTimeOffset.UtcNow would land here first.
        JobStatus.RunningDocument(Instant).ShouldBe(JobStatus.RunningDocument(Instant));
        JobStatus.DoneDocument(JobMode.Convert, 1, 12, 3, Instant)
            .ShouldBe(JobStatus.DoneDocument(JobMode.Convert, 1, 12, 3, Instant));
        JobStatus.FailedDocument(JobFailureReason.Timeout, Instant)
            .ShouldBe(JobStatus.FailedDocument(JobFailureReason.Timeout, Instant));
    }

    [Fact]
    public void Given_a_clock_with_a_fraction_of_a_second_When_a_document_is_stamped_Then_the_second_is_truncated()
    {
        // Second precision is the only ISO-8601 shape FS-16 §4 shows, so the sub-second part goes — but
        // it must go DOWN. A rounded instant at .999 would publish a `finishedUtc` a second in the
        // future of the event it describes, and the API's status endpoint (B2-09) has no way to tell.
        Parse(JobStatus.RunningDocument(Instant.AddMilliseconds(999)))
            .GetProperty("startedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
    }

    [Fact]
    public void Given_a_report_whose_page_count_is_negative_When_it_is_read_Then_it_is_not_believed()
    {
        // pages.count reaches the `done` document the submitter reads. The reader only accepts a
        // non-negative number, so a report claiming -1 pages degrades to the same 0 an absent field
        // gives rather than publishing a count no document can have.
        ReadReport("""{ "result": { "status": "warnings", "exitCode": 1 }, "pages": { "count": -1 } }""")
            .Pages.ShouldBe(0);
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
