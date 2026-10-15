using System.Globalization;
using System.Text.Json;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Storage;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The FS-16 §5 step 3 hard kill and the step 9 working-directory lifecycle.
/// </summary>
public sealed class HardKillAndLifecycleTests
{
    [Fact]
    public async Task Given_a_child_that_outlives_the_hard_kill_When_it_is_killed_Then_the_job_fails_internal_error_and_alerts()
    {
        // FS-16 §5 step 3: "90 s hard kill as backstop". CONFORMANCE.md §3 names this row as the
        // consumer of PLAY_STUB_SLEEP_MS ("worker 90 s hard-kill backstop test (set sleep > 90 000)").
        // The kill is a setting rather than a constant precisely so the row can be a second long
        // instead of a minute and a half — see WorkerSettings.HardKillSecondsKey.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_child_that_outlives_the_hard_kill_When_it_is_killed_Then_the_job_fails_internal_error_and_alerts),
            StubCli.WithHooks((StubCli.SleepHook, "20000")),
            hardKill: TimeSpan.FromSeconds(1));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        status.GetProperty(JobStatus.FailureProperty).GetString().ShouldBe(JobFailureReason.InternalError.Wire);

        RecordedAlert alert = scenario.Alerts.Alerts.ShouldHaveSingleItem();
        alert.Summary.ShouldContain("hard kill");
        alert.Context["jobId"].ShouldBe(JobMessages.JobId);

        // The message is still deleted: the child was given its whole budget and did not finish, and
        // three redeliveries would each cost another full budget for the same answer.
        scenario.Queue.Deleted.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_killed_child_When_the_job_ends_Then_the_working_directory_is_gone()
    {
        // The hard-kill path is where a leaked directory is most likely: the child was terminated with
        // its files open. entireProcessTree is what makes the delete possible; the `finally` is what
        // makes it happen.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_killed_child_When_the_job_ends_Then_the_working_directory_is_gone),
            StubCli.WithHooks((StubCli.SleepHook, "20000")),
            hardKill: TimeSpan.FromSeconds(1));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        Directory.Exists(scenario.JobDirectory()).ShouldBeFalse(
            "FS-16 §5 step 9 deletes /tmp/{jobId} recursively, in a finally");
        Directory.Exists(scenario.WorkRoot).ShouldBeTrue("only the job's own directory is removed");
    }

    [Fact]
    public async Task Given_a_successful_job_When_it_ends_Then_the_working_directory_is_gone()
    {
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_successful_job_When_it_ends_Then_the_working_directory_is_gone));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        Directory.Exists(scenario.JobDirectory()).ShouldBeFalse();
    }

    [Fact]
    public async Task Given_a_download_that_fails_When_the_job_throws_Then_the_directory_is_still_deleted_and_the_message_kept()
    {
        // The `finally` earning its keep. A failure outside the CLI is NOT a terminal outcome: no status
        // document, no delete — the FS-16 §4 visibility timeout redelivers the message and the
        // dequeueCount ladder retires it if the cause persists. What must still happen is the cleanup,
        // because the container's tmpfs is 512 MiB and a leak per failure fills it.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_download_that_fails_When_the_job_throws_Then_the_directory_is_still_deleted_and_the_message_kept));
        scenario.Blobs.FailDownload = new IOException("storage is unreachable");

        await Should.ThrowAsync<IOException>(() => scenario.RunAsync(JobMessages.Body()));

        Directory.Exists(scenario.JobDirectory()).ShouldBeFalse();
        scenario.Queue.Deleted.ShouldBeEmpty();

        // `running` was published and nothing overwrote it, which is the honest state: the job is still
        // going to be attempted.
        scenario.Blobs.Writes.ShouldHaveSingleItem().Content.ShouldContain("\"status\":\"running\"");
    }

    [Fact]
    public async Task Given_a_blob_named_anything_When_it_is_downloaded_Then_the_local_file_is_in_xlsx()
    {
        // FS-16 §5 step 2 spells the destination /tmp/{jobId}/in.xlsx, and it is a privacy rule as much
        // as a path: a worker that named the local file after the blob would put the submitter's
        // filename into an argument vector, a child's working directory listing and any error that
        // quoted the path.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_blob_named_anything_When_it_is_downloaded_Then_the_local_file_is_in_xlsx));

        const string OddlyNamedBlob = "uploads/whatever/Q3 Revenue Forecast FINAL.xlsx";
        scenario.Blobs.Put(OddlyNamedBlob, StubCli.ValidWorkbook());

        await scenario.RunAsync(JobMessages.Body(inputBlob: OddlyNamedBlob));

        (string blobPath, string destinationPath) = scenario.Blobs.Downloads.ShouldHaveSingleItem();
        blobPath.ShouldBe(OddlyNamedBlob);
        Path.GetFileName(destinationPath).ShouldBe(JobMessage.InputFileName);
        Path.GetDirectoryName(destinationPath).ShouldBe(scenario.JobDirectory());
    }

    [Fact]
    public async Task Given_a_job_in_flight_When_shutdown_arrives_Then_the_message_is_kept_and_the_directory_deleted()
    {
        // A rolling deployment mid-job. Shutdown is NOT the hard kill even though both cancel the same
        // wait: the child is terminated either way, but a cancelled job did not fail — the replica is
        // leaving — so the message stays on the queue for another replica and no status is written. The
        // directory goes anyway, because the replica that owned it is going.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_job_in_flight_When_shutdown_arrives_Then_the_message_is_kept_and_the_directory_deleted),
            StubCli.WithHooks((StubCli.SleepHook, "20000")),
            hardKill: TimeSpan.FromSeconds(30));
        scenario.PutInput(JobMessages.JobId);

        using var shutdown = new CancellationTokenSource();
        QueueMessageLease lease = scenario.Queue.Enqueue(JobMessages.Body());
        Task job = scenario.Runner.RunAsync(lease, shutdown.Token);

        await WaitForJobDirectoryAsync(scenario);
        await shutdown.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => job);

        scenario.Queue.Deleted.ShouldBeEmpty();
        scenario.Alerts.Alerts.ShouldBeEmpty();
        Directory.Exists(scenario.JobDirectory()).ShouldBeFalse();

        // Only `running`: no terminal document, because nothing terminal happened.
        scenario.Blobs.Writes.ShouldHaveSingleItem().Content.ShouldContain("\"status\":\"running\"");
    }

    /// <summary>
    /// Waits until the job has created its working directory, so cancellation lands mid-run rather than
    /// before the run began. Polls rather than sleeping a fixed interval: a fixed sleep is either flaky
    /// on a loaded machine or slow on an idle one.
    /// </summary>
    private static async Task WaitForJobDirectoryAsync(WorkerScenario scenario)
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            if (Directory.Exists(scenario.JobDirectory()))
            {
                return;
            }

            await Task.Delay(25).ConfigureAwait(false);
        }

        throw new InvalidOperationException(string.Create(
            CultureInfo.InvariantCulture,
            $"the job never created {scenario.JobDirectory()}"));
    }
}
