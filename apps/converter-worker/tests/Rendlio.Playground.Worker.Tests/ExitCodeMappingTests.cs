using System.Text.Json;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker.Diagnostics;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// FS-16 §5 step 4, branch by branch, against a real child process.
/// </summary>
/// <remarks>
/// <para>Quoted: "0/1/2 → proceed as <c>done</c> (report carries the status detail); 3 →
/// <c>failed/invalid_input</c>; 4 → <c>failed/resource_limit</c> (or <c>failed/timeout</c> when the
/// report says the limit was the timeout); 5 or hard kill → <c>failed/internal_error</c> + ops
/// alert."</para>
/// <para>Every row runs the binary. A table-driven test over a faked <c>ICliRunner</c> would assert
/// that the mapping function maps, which is the easy half; what these rows assert is that the exit
/// codes the CLI contract promises are the exit codes this worker sees and writes down. The triggers
/// are CONFORMANCE.md §3's, which names this suite as their consumer.</para>
/// </remarks>
public sealed class ExitCodeMappingTests
{
    [Fact]
    public async Task Given_a_clean_run_When_the_CLI_exits_0_Then_the_job_is_done()
    {
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_clean_run_When_the_CLI_exits_0_Then_the_job_is_done),
            StubCli.WithHooks((StubCli.ExitHook, "0")));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        status.GetProperty("exitCode").GetInt32().ShouldBe(0);
        scenario.Alerts.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_no_licence_When_the_CLI_exits_1_Then_the_job_is_done_with_its_pages()
    {
        // "Rendered with warnings" is a success — the document exists.
        using var scenario = WorkerScenario.Create(
            nameof(Given_no_licence_When_the_CLI_exits_1_Then_the_job_is_done_with_its_pages));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        status.GetProperty("exitCode").GetInt32().ShouldBe(1);
        status.GetProperty("pages").GetInt32().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Given_unsupported_content_When_the_CLI_exits_2_Then_the_job_is_still_done()
    {
        // Exit 2 writes a document (FS-10 §4), so FS-16 §5 step 4 keeps it on the `done` side of the
        // line: the report carries the detail, and the submitter gets a PDF plus an honest report.
        using var scenario = WorkerScenario.Create(
            nameof(Given_unsupported_content_When_the_CLI_exits_2_Then_the_job_is_still_done),
            StubCli.WithHooks((StubCli.ExitHook, "2")));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        status.GetProperty("exitCode").GetInt32().ShouldBe(2);
        scenario.Alerts.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_file_that_is_not_a_workbook_When_the_CLI_exits_3_Then_the_job_fails_invalid_input()
    {
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_file_that_is_not_a_workbook_When_the_CLI_exits_3_Then_the_job_fails_invalid_input));
        scenario.PutInput(JobMessages.JobId, StubCli.NotAWorkbook());

        await scenario.RunAsync(JobMessages.Body());

        ShouldHaveFailed(scenario, JobFailureReason.InvalidInput);

        // Not an ops alert: a workbook the submitter chose is not an incident (FS-16 §5 step 4 pairs
        // the alert with exit 5 and the hard kill only).
        scenario.Alerts.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_memory_cap_When_the_CLI_exits_4_without_W8109_Then_the_job_fails_resource_limit()
    {
        // CONFORMANCE.md row T8. The stub's forced exit-4 emits W8110 — a limit that is not the clock —
        // which is precisely the case the FS-16 §5 step 4 parenthetical distinguishes from a timeout.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_memory_cap_When_the_CLI_exits_4_without_W8109_Then_the_job_fails_resource_limit),
            StubCli.WithHooks((StubCli.ExitHook, "4")));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        ShouldHaveFailed(scenario, JobFailureReason.ResourceLimit);
        scenario.Alerts.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_slow_conversion_When_the_report_carries_W8109_Then_the_job_fails_timeout()
    {
        // CONFORMANCE.md row T9, spelled exactly as that row spells it: C1 with a shorter --timeout, so
        // the CLI's OWN clock fires and writes W8109. This is the only discriminator FS-16 §5 step 4
        // gives between the two exit-4 outcomes, and the only row here that varies the invocation.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_slow_conversion_When_the_report_carries_W8109_Then_the_job_fails_timeout),
            StubCli.WithHooks((StubCli.SleepHook, "1500")),
            cliTimeout: TimeSpan.FromSeconds(1));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        ShouldHaveFailed(scenario, JobFailureReason.Timeout);
        scenario.Alerts.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_engine_bug_When_the_CLI_exits_5_Then_the_job_fails_internal_error_and_alerts()
    {
        // CONFORMANCE.md row T10, which also records that this path writes NO report — so the mapping
        // has to reach internal_error from the exit code alone.
        using var scenario = WorkerScenario.Create(
            nameof(Given_an_engine_bug_When_the_CLI_exits_5_Then_the_job_fails_internal_error_and_alerts),
            StubCli.WithHooks((StubCli.ExitHook, "5")));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        ShouldHaveFailed(scenario, JobFailureReason.InternalError);

        RecordedAlertShape(scenario).ShouldBe(("5", "convert"));
    }

    [Fact]
    public async Task Given_a_diagnose_job_When_it_runs_Then_no_document_is_asked_for_and_the_job_is_done()
    {
        // FS-16 §3.4/§5: diagnose runs `rendlio sheets diagnose {in} --report {report}` (FS-10 §1's
        // product segment; see CliContractTests' remarks) and writes no document
        // anywhere. The stub refuses -o on diagnose with exit 3 (CONFORMANCE.md row T13), so a worker
        // that added one would fail this row rather than quietly producing a file nobody asked for.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_diagnose_job_When_it_runs_Then_no_document_is_asked_for_and_the_job_is_done));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(mode: "diagnose"));

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        status.GetProperty("exitCode").GetInt32().ShouldBe(0);

        // FS-09 §5: a diagnose report counts no pages. Also the reason the `done` document's `pages`
        // field cannot be read as "the document has none".
        status.GetProperty("pages").GetInt32().ShouldBe(0);
    }

    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    public async Task Given_either_pipeline_When_the_job_finishes_Then_the_done_record_names_the_one_that_ran(
        string mode)
    {
        // The seam between the MESSAGE's mode and the RECORD's, one layer above JobStatus. That
        // `DoneDocument` writes the mode it is handed is a document-shape row (StatusAndReportTests);
        // it says nothing about JobRunner handing it the right one. A runner passing a literal
        // JobMode.Convert — or reading the CLI setting, or the report — writes a perfectly
        // well-formed record naming the wrong pipeline, every document-shape row stays green, and
        // every finished diagnosis is answered as a conversion again with a read SAS on an out.pdf
        // nobody wrote. That is RE-424's defect exactly, reintroduced where nothing was looking.
        //
        // Both values, because a runner that hardcoded either one would keep half these rows.
        using var scenario = WorkerScenario.Create(
            $"{nameof(Given_either_pipeline_When_the_job_finishes_Then_the_done_record_names_the_one_that_ran)}-{mode}");
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(mode: mode));

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);

        // The literal from the message, spelled the same in the record: the API matches this value
        // case-sensitively and refuses an unrecognised one, so a re-spelling here is a 500 rather
        // than a near-miss (StatusAndReportTests holds the two lanes to the pair).
        status.GetProperty(JobStatus.ModeProperty).GetString().ShouldBe(mode);
    }

    [Fact]
    public async Task Given_a_terminal_outcome_When_the_job_ends_Then_the_message_is_deleted()
    {
        // FS-16 §5 step 9, first half. Asserted on a FAILING job on purpose: the delete is what stops a
        // deterministic failure being retried three more times before the poison ladder retires it.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_terminal_outcome_When_the_job_ends_Then_the_message_is_deleted),
            StubCli.WithHooks((StubCli.ExitHook, "4")));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        scenario.Queue.Deleted.Count.ShouldBe(1);
        scenario.Queue.Deleted[0].Body.ShouldBe(JobMessages.Body());
    }

    [Fact]
    public async Task Given_any_job_When_it_starts_Then_running_is_published_before_the_terminal_status()
    {
        // FS-16 §5 step 1 comes before step 2, so a browser polling the job (§3.2) sees `running` from
        // the moment the worker owns it. A final-state assertion alone would pass on a worker that
        // published nothing until the end.
        using var scenario = WorkerScenario.Create(
            nameof(Given_any_job_When_it_starts_Then_running_is_published_before_the_terminal_status));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        scenario.Blobs.Writes.Count.ShouldBe(2);
        scenario.Blobs.Writes[0].Path.ShouldBe(JobStatus.BlobPath(JobMessages.JobId));
        scenario.Blobs.Writes[0].Content.ShouldContain("\"status\":\"running\"");
        scenario.Blobs.Writes[1].Path.ShouldBe(JobStatus.BlobPath(JobMessages.JobId));
        scenario.Blobs.Writes[1].Content.ShouldContain("\"status\":\"done\"");
    }

    [Fact]
    public async Task Given_a_completed_job_When_metrics_are_emitted_Then_the_conversion_counter_carries_its_outcome()
    {
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_completed_job_When_metrics_are_emitted_Then_the_conversion_counter_carries_its_outcome));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        RecordedMetric counted = scenario.Metrics.On(PlaygroundMetricNames.ConversionsTotal)
            .ShouldHaveSingleItem();
        counted.Value.ShouldBe(1);
        counted.Dimension(PlaygroundMetricLabels.Status).ShouldBe(ConversionStatuses.Done);

        // `status` and nothing else. FS-16 §9 fixes this counter's label set at one name, so the
        // `mode` dimension this worker used to carry is gone — it is in the job's log line instead.
        counted.Dimensions.Keys.ShouldBe([PlaygroundMetricLabels.Status]);

        RecordedMetric measured = scenario.Metrics.Measurements.ShouldHaveSingleItem();
        measured.Name.ShouldBe(PlaygroundMetricNames.ConversionDurationSeconds);
        measured.Dimensions.ShouldBeEmpty();

        // The FS-10 §4 exit code, counted apart from the outcome: the stub's default run is exit 0
        // exit 1 and a `done` job, and a dashboard needs both facts.
        scenario.Metrics.On(PlaygroundMetricNames.EngineExitCodeTotal).ShouldHaveSingleItem()
            .Dimension(PlaygroundMetricLabels.Code).ShouldBe("1");
    }

    /// <summary>Asserts the FS-16 §5 step 4 failure shape: status <c>failed</c> and the named reason.</summary>
    private static void ShouldHaveFailed(WorkerScenario scenario, JobFailureReason expected)
    {
        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        status.GetProperty(JobStatus.FailureProperty).GetString().ShouldBe(expected.Wire);

        // FS-16 §9 counts the REASON, not the bare `failed` the document carries: `done` plus the
        // four §5 step 4 reasons plus `poison` are its six status values, and the four reasons are
        // the document's own spellings, so the two cannot drift.
        scenario.Metrics.On(PlaygroundMetricNames.ConversionsTotal).ShouldHaveSingleItem()
            .Dimension(PlaygroundMetricLabels.Status).ShouldBe(expected.Wire);
    }

    /// <summary>The one alert's exit code and mode, so a row can assert both in one line.</summary>
    private static (string? ExitCode, string? Mode) RecordedAlertShape(WorkerScenario scenario)
    {
        RecordedAlert alert = scenario.Alerts.Alerts.ShouldHaveSingleItem();
        alert.Context[AlertContext.JobId].ShouldBe(JobMessages.JobId);
        return (alert.Context[AlertContext.ExitCode], alert.Context[AlertContext.Mode]);
    }
}
