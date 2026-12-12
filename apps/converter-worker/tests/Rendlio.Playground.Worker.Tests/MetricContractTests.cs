using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Diagnostics;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The FS-16 §9 metric contract from this worker's side: the rosters it shares with §5's status
/// documents, step 7's report aggregates, and the producer of the queue-depth gauge.
/// </summary>
/// <remarks>
/// <para>The shared library's own suite pins the ten names, the label sets and the privacy rules
/// against §9. What it cannot pin is the half that lives here: that the words this worker writes into
/// <c>status.json</c> are the same words it counts, that step 7 emits one increment per
/// <c>features[]</c> entry of a report a real child process wrote, and that the gauge has something
/// keeping it current. Those three are what this file is for.</para>
/// </remarks>
public sealed class MetricContractTests
{
    [Fact]
    public void The_six_section_9_statuses_are_the_status_documents_own_words_plus_poison()
    {
        // The assertion that makes `rendlio_play_conversions_total{status}` and the document a
        // submitter polls (FS-16 §3.2) incapable of disagreeing: §9's six values ARE `done`, the four
        // FS-16 §5 step 4 failure reasons in the order that document lists them, and §4's poison
        // path. A fifth failure reason, or a respelt one, fails here — which is where a reviewer is
        // asked whether the ops dashboards were moved with it.
        ConversionStatuses.All.ShouldBe(
            [
                JobStatus.Done,
                .. JobFailureReason.All.Select(reason => reason.Wire),
                ConversionStatuses.Poison,
            ],
            "FS-16 §9's status values are §5's own spellings, plus §4's poison path");
    }

    [Fact]
    public void Every_FS_10_section_4_exit_code_has_a_section_9_label_value()
    {
        // §9 gives `code` six values and FS-10 §9 freezes the table at six rows, so the two are the
        // same six numbers. Spelled out per row rather than as a range, because a range would still
        // pass if the table grew and the label set did not.
        int[] table =
        [
            ExitCodes.Clean,
            ExitCodes.Warnings,
            ExitCodes.UnsupportedContent,
            ExitCodes.InvalidInput,
            ExitCodes.ResourceLimit,
            ExitCodes.InternalError,
        ];

        EngineExitCodes.All.Count.ShouldBe(table.Length);

        foreach (int exitCode in table)
        {
            EngineExitCodes.IsDefined(exitCode).ShouldBeTrue();
            EngineExitCodes.All.ShouldContain(exitCode.ToString(CultureInfo.InvariantCulture));
        }

        // And nothing else. A child killed by a signal reports 128+n and a runtime that failed to
        // start reports its own code; both are already counted as `internal_error` on the conversions
        // counter, and inventing a seventh label value for them would be inventing part of §9's
        // table.
        EngineExitCodes.IsDefined(ExitCodes.InternalError + 1).ShouldBeFalse();
        EngineExitCodes.IsDefined(137).ShouldBeFalse();
        EngineExitCodes.IsDefined(-1).ShouldBeFalse();
    }

    [Fact]
    public async Task Given_a_report_with_two_aggregates_When_the_job_finishes_Then_each_entry_counts_once()
    {
        // FS-16 §5 step 7 — "emit metrics from report.json aggregates (§9) — counts only, never
        // content" — driven end to end against a real child process, because the aggregates are the
        // CLI's own output and a faked report would assert that a loop loops.
        //
        // A diagnose run reports two features and no warnings, and one of them
        // (`F-PARSE-worksheet`) carries `count: 2` for the fixture's two sheets. That is the row's
        // point: TWO increments, not three. §9 counts a feature-occurrence AGGREGATE per conversion,
        // so the dashboard answers "in how many conversions was this feature approximated" and one
        // pathological workbook cannot dominate the board.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_report_with_two_aggregates_When_the_job_finishes_Then_each_entry_counts_once));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(mode: "diagnose"));

        IReadOnlyList<RecordedMetric> features =
            scenario.Metrics.On(PlaygroundMetricNames.ReportFeatureStatusTotal);

        features.Select(feature => (
                feature.Dimension(PlaygroundMetricLabels.FeatureId),
                feature.Dimension(PlaygroundMetricLabels.Status)))
            .ShouldBe([("F-PARSE-workbook", "rendered"), ("F-PARSE-worksheet", "rendered")]);

        foreach (RecordedMetric feature in features)
        {
            feature.Value.ShouldBe(1, "§9 takes one increment per entry, never the entry's own count");

            // The two labels §9 pairs, and nothing else: not the `count`, not the `detail`, not a
            // `location` — a location names a sheet and a cell, which is content.
            feature.Dimensions.Keys.Order(StringComparer.Ordinal).ShouldBe(
                [PlaygroundMetricLabels.FeatureId, PlaygroundMetricLabels.Status]);
        }

        scenario.Metrics.On(PlaygroundMetricNames.ReportWarningTotal).ShouldBeEmpty(
            "a clean diagnose run reports no warnings, so nothing may be counted under one");
    }

    [Fact]
    public async Task Given_a_report_with_a_warning_When_the_job_finishes_Then_only_the_code_is_a_label()
    {
        // The other array. A warning's message names, in the general case, sheets and cells —
        // FS-09 — so the code is the whole of what §9 takes.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_report_with_a_warning_When_the_job_finishes_Then_only_the_code_is_a_label),
            StubCli.WithHooks((StubCli.ExitHook, "1")));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        RecordedMetric warning = scenario.Metrics.On(PlaygroundMetricNames.ReportWarningTotal)
            .ShouldHaveSingleItem();

        warning.Value.ShouldBe(1);
        warning.Dimensions.Keys.ShouldBe([PlaygroundMetricLabels.WarningCode]);
        warning.Dimension(PlaygroundMetricLabels.WarningCode).ShouldBe("W3022");
    }

    [Fact]
    public async Task Given_a_readable_queue_When_the_depth_monitor_polls_Then_the_gauge_is_handed_the_count()
    {
        var queue = new InMemoryJobQueue();
        queue.Enqueue(JobMessages.Body());
        queue.Enqueue(JobMessages.Body(jobId: "0b1c2d3e-4f50-4a61-8b72-9c83d4e5f607"));
        var metrics = new RecordingMetrics();

        // An interval far longer than the row, so the monitor takes exactly ONE reading however long
        // the row lives — which is what makes the assertion an equality rather than a "contains".
        using var monitor = new QueueDepthMonitor(
            queue,
            metrics,
            NullLogger<QueueDepthMonitor>.Instance,
            TimeSpan.FromMinutes(5));

        await monitor.StartAsync(CancellationToken.None);
        await WaitForFirstReadingAsync(metrics);
        await monitor.StopAsync(CancellationToken.None);

        metrics.QueueDepths.ShouldBe([2]);
    }

    [Fact]
    public async Task Given_a_depth_that_cannot_be_read_When_the_monitor_polls_Then_the_gauge_is_withdrawn()
    {
        // Withdrawn, not zero, and the difference is the whole reason the port returns a nullable:
        // zero is what an autoscaling decision is made on, so a storage fault answering zero would
        // scale the service down at the moment its backlog is growing.
        var queue = new InMemoryJobQueue();
        queue.Enqueue(JobMessages.Body());
        queue.FailNextDepth = new InvalidOperationException("the queue could not be reached");
        var metrics = new RecordingMetrics();

        using var monitor = new QueueDepthMonitor(
            queue,
            metrics,
            NullLogger<QueueDepthMonitor>.Instance,
            TimeSpan.FromMinutes(5));

        await monitor.StartAsync(CancellationToken.None);
        await WaitForFirstReadingAsync(metrics);
        await monitor.StopAsync(CancellationToken.None);

        // And the hosted service survived it: a telemetry poll that faulted would stop the whole
        // host, taking the FS-16 §4 consumer down with the gauge.
        metrics.QueueDepths.ShouldBe([null]);
        monitor.ExecuteTask.ShouldNotBeNull().IsFaulted.ShouldBeFalse();
    }

    [Fact]
    public async Task Given_a_reading_still_in_flight_When_the_host_shuts_down_Then_the_gauge_is_left_alone_and_nothing_is_reported()
    {
        // The OTHER way a poll can end without an answer, and the one the row above does not reach: a
        // scale-in cancels the request rather than failing it. The monitor separates the two — the
        // fault path withdraws the gauge and writes a warning, this one does neither — and the
        // difference is worth a row, because getting it wrong is not visible in a test that only ever
        // faults. A withdrawal here would take the gauge to "unknown" on every graceful shutdown, and
        // a warning here would put a line in the operator's log on every scale-in event, saying the
        // queue could not be read when nothing was wrong with it.
        var queue = new InMemoryJobQueue { HangDepthUntilCancelled = true };
        queue.Enqueue(JobMessages.Body());
        var metrics = new RecordingMetrics();
        using var logs = new RecordingLoggerProvider();

        using ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddProvider(logs);
        });

        using var monitor = new QueueDepthMonitor(
            queue,
            metrics,
            loggerFactory.CreateLogger<QueueDepthMonitor>(),
            TimeSpan.FromMinutes(5));

        await monitor.StartAsync(CancellationToken.None);

        // The poll has to have STARTED before the stop, or this row would be green because no reading
        // was ever attempted — the same trap WaitForFirstReadingAsync exists for, from the other end.
        // The bound turns a monitor that never polls into a failure instead of a hung run.
        await queue.DepthEntered.WaitAsync(TimeSpan.FromSeconds(30));

        await monitor.StopAsync(CancellationToken.None);

        metrics.QueueDepths.ShouldBeEmpty("a cancelled reading is not a reading of `unknown`");
        logs.Lines.ShouldBeEmpty("the process is going away; there is nothing for an operator to do");
        monitor.ExecuteTask.ShouldNotBeNull().IsFaulted.ShouldBeFalse();
    }

    /// <summary>
    /// Waits until the monitor has handed the gauge its first reading.
    /// </summary>
    /// <remarks>
    /// <para>A poll rather than a synchronous expectation, because <c>StartAsync</c> returning does
    /// not mean <c>ExecuteAsync</c> has reached its first read — measured on this runtime: assert
    /// straight after <c>StartAsync</c> and the stopping token is cancelled before the loop's
    /// condition is first evaluated, so no reading is taken at all and the row fails for a reason
    /// that has nothing to do with the monitor.</para>
    /// <para>The ceiling is generous rather than tuned. The reading is an in-memory queue answering
    /// synchronously, so this returns on the first or second attempt on any machine; the bound only
    /// exists so a monitor that never polls fails as a test instead of hanging the run.</para>
    /// </remarks>
    /// <param name="metrics">The recorder the monitor was given.</param>
    private static async Task WaitForFirstReadingAsync(RecordingMetrics metrics)
    {
        for (int attempt = 0; attempt < 500 && metrics.QueueDepths.Count == 0; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }

        metrics.QueueDepths.ShouldNotBeEmpty("the queue-depth monitor never took a reading");
    }
}
