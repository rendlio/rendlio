using System.ComponentModel;
using System.Text.Json;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Outputs;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The FS-16 §5 step 3 seam driven end to end: WHICH binary each mode runs, and whether the vectors
/// <see cref="CliContractTests"/> pins as arrays are vectors a real binary accepts.
/// </summary>
/// <remarks>
/// <para><see cref="CliContractTests"/> asserts the argument arrays and <see cref="WorkerSettingsTests"/>
/// asserts that <c>PLAY_CLI_CONVERT</c> and <c>PLAY_CLI_DIAGNOSE</c> land in two separate properties.
/// Neither reaches the line that chooses between them, and the rest of the suite cannot: every other
/// scenario points both settings at the same stub, so a worker that ran the diagnose binary for convert
/// jobs would be green everywhere. These rows are what make the progressive swap of CONFORMANCE.md §5 —
/// diagnose pointing at the real CLI for months while convert still points at the stub — a claim the
/// suite can falsify.</para>
/// <para>The negative half uses a path that does not exist, so "the other setting was read" is the only
/// thing the failure can mean. An absent executable surfaces as <see cref="Win32Exception"/> from
/// <c>Process.Start</c> on both platforms this suite runs on.</para>
/// </remarks>
public sealed class CliSeamTests
{
    /// <summary>A path no binary is at, so starting it can only fail.</summary>
    private static string MissingBinary =>
        Path.Combine(Path.GetTempPath(), "rendlio-tests-no-such-binary-8f2c");

    [Fact]
    public async Task Given_only_the_convert_binary_When_a_convert_job_runs_Then_it_uses_PLAY_CLI_CONVERT()
    {
        using var scenario = WorkerScenario.Create(
            nameof(Given_only_the_convert_binary_When_a_convert_job_runs_Then_it_uses_PLAY_CLI_CONVERT),
            convertCli: StubCli.Path,
            diagnoseCli: MissingBinary);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
    }

    [Fact]
    public async Task Given_only_the_convert_binary_When_a_diagnose_job_runs_Then_PLAY_CLI_DIAGNOSE_is_what_it_tries()
    {
        // The mapping is a one-line ternary and therefore one edit away from being inverted. With the
        // diagnose setting pointed at nothing, a diagnose job MUST fail to start: a green row here would
        // mean the worker had reached for the convert binary instead.
        using var scenario = WorkerScenario.Create(
            nameof(Given_only_the_convert_binary_When_a_diagnose_job_runs_Then_PLAY_CLI_DIAGNOSE_is_what_it_tries),
            convertCli: StubCli.Path,
            diagnoseCli: MissingBinary);
        scenario.PutInput(JobMessages.JobId);

        await Should.ThrowAsync<Win32Exception>(
            () => scenario.RunAsync(JobMessages.Body(mode: "diagnose")));

        // Failing to start is not a terminal outcome (FS-16 §5 step 4 maps exit codes, and there was no
        // exit code): the message stays for redelivery, and step 9's cleanup still runs.
        scenario.Queue.Deleted.ShouldBeEmpty();
        Directory.Exists(scenario.JobDirectory()).ShouldBeFalse();
    }

    [Fact]
    public async Task Given_only_the_diagnose_binary_When_a_diagnose_job_runs_Then_it_uses_PLAY_CLI_DIAGNOSE()
    {
        // The swap-day arrangement itself: convert still points at a binary this image does not carry,
        // diagnose points at the real one, and diagnose jobs run. No worker code changes to get here.
        using var scenario = WorkerScenario.Create(
            nameof(Given_only_the_diagnose_binary_When_a_diagnose_job_runs_Then_it_uses_PLAY_CLI_DIAGNOSE),
            convertCli: MissingBinary,
            diagnoseCli: StubCli.Path);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(mode: "diagnose"));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
    }

    [Fact]
    public async Task Given_only_the_diagnose_binary_When_a_convert_job_runs_Then_PLAY_CLI_CONVERT_is_what_it_tries()
    {
        using var scenario = WorkerScenario.Create(
            nameof(Given_only_the_diagnose_binary_When_a_convert_job_runs_Then_PLAY_CLI_CONVERT_is_what_it_tries),
            convertCli: MissingBinary,
            diagnoseCli: StubCli.Path);
        scenario.PutInput(JobMessages.JobId);

        await Should.ThrowAsync<Win32Exception>(() => scenario.RunAsync(JobMessages.Body()));

        scenario.Queue.Deleted.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_pdfa_job_When_it_runs_Then_the_C2_vector_is_one_the_binary_accepts()
    {
        // CliContractTests pins `--format pdfa` as an array. An array is not an invocation: if the CLI
        // grammar disagreed about the flag's name, its value or its position, that row would still be
        // green and every PDF/A job in production would come back failed/invalid_input. This row hands
        // the vector to a real binary and reads what came out.
        var outputs = new RecordingJobOutputs();
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_pdfa_job_When_it_runs_Then_the_C2_vector_is_one_the_binary_accepts),
            outputs: outputs,
            recordInvocations: true);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(pdfa: true));

        // `options.pdfa` reached the flag. CliContractTests calls CliInvocation.Convert directly with a
        // literal `pdfa: true`, so nothing there establishes that the MESSAGE's option is what the
        // runner passes — a runner that hard-coded false would be green across the whole suite.
        IReadOnlyList<string> vector = scenario.Invocations!.SingleVector();
        vector.ShouldBe(
        [
            "sheets", "convert",
            Path.Combine(scenario.JobDirectory(), JobMessage.InputFileName),
            "-o",
            Path.Combine(scenario.JobDirectory(), CliInvocation.OutputFileName),
            "--deterministic",
            "--timeout", "60",
            "--max-memory", "3072",
            "--report",
            Path.Combine(scenario.JobDirectory(), CliInvocation.ReportFileName),
            "--format", "pdfa",
        ]);

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);

        // Not exit 3. A rejected flag is a usage error (FS-10 §4), so this is what separates "the CLI
        // understood --format pdfa" from "the CLI refused it" — and it is the half of this row that
        // still means something on swap day, when the binary is the real one.
        status.GetProperty("exitCode").GetInt32().ShouldBe(1);

        PublishedArtefacts published = outputs.Published.ShouldHaveSingleItem();
        published.DocumentExisted.ShouldBeTrue("a PDF/A job still writes a document");

        // `--format pdfa` changes the container's conformance level, not its extension.
        Path.GetFileName(published.DocumentPath).ShouldBe(CliInvocation.OutputFileName);
        published.DocumentPrefix.ShouldBe("%PDF");
    }

    [Fact]
    public async Task Given_a_job_that_did_not_ask_for_pdfa_When_it_runs_Then_no_format_flag_is_passed()
    {
        // The other side of the same threading. FS-16 §5 step 3 adds `--format pdfa` only "when
        // options.pdfa"; a runner that always added it would silently give every submitter PDF/A, which
        // is a different document with different fonts embedded and a different failure mode.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_job_that_did_not_ask_for_pdfa_When_it_runs_Then_no_format_flag_is_passed),
            recordInvocations: true);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(pdfa: false));

        IReadOnlyList<string> vector = scenario.Invocations!.SingleVector();
        vector.ShouldNotContain("--format");
        vector.ShouldNotContain("pdfa");
        vector.ShouldNotContain("--pdfa");
    }

    [Fact]
    public async Task Given_a_diagnose_job_When_it_runs_Then_the_runner_builds_row_C4_and_asks_for_no_document()
    {
        // CliContractTests pins what CliInvocation.Diagnose returns; this pins that a diagnose MESSAGE
        // is what routes to it. The two are separate lines of code, and only one of them was covered.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_diagnose_job_When_it_runs_Then_the_runner_builds_row_C4_and_asks_for_no_document),
            recordInvocations: true);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(mode: "diagnose"));

        scenario.Invocations!.SingleVector().ShouldBe(
        [
            "sheets", "diagnose",
            Path.Combine(scenario.JobDirectory(), JobMessage.InputFileName),
            "--report",
            Path.Combine(scenario.JobDirectory(), CliInvocation.ReportFileName),
        ]);
    }

    [Fact]
    public async Task Given_a_diagnose_job_When_it_reaches_step_5_Then_there_is_no_document_to_publish()
    {
        // FS-16 §3.4: "no document output, and steps 5-6 upload only report.json + status.json". The
        // argument-vector row proves no -o was ASKED for; this one proves none was produced — the seam
        // B2-05 attaches to is handed a null document path and a report that is really on disk.
        var outputs = new RecordingJobOutputs();
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_diagnose_job_When_it_reaches_step_5_Then_there_is_no_document_to_publish),
            outputs: outputs);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(mode: "diagnose"));

        PublishedArtefacts published = outputs.Published.ShouldHaveSingleItem();
        published.DocumentPath.ShouldBeNull();
        published.ReportExisted.ShouldBeTrue();
        published.JobId.ShouldBe(JobMessages.JobId);
    }

    [Fact]
    public async Task Given_a_seam_that_produced_thumbnails_When_the_done_document_is_written_Then_it_carries_the_count()
    {
        // The step 6 `thumbnails` field comes from IJobOutputs' return value rather than from a literal,
        // which is what lets B2-05 fill it in by changing a registration. NoJobOutputs answers zero, so
        // every other row in this suite would be green against a worker that hard-coded a zero here.
        var outputs = new RecordingJobOutputs(thumbnails: 3);
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_seam_that_produced_thumbnails_When_the_done_document_is_written_Then_it_carries_the_count),
            outputs: outputs);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        scenario.Status().GetProperty("thumbnails").GetInt32().ShouldBe(3);
    }

    [Fact]
    public async Task Given_a_failed_job_When_it_ends_Then_nothing_is_published_but_the_completion_still_happens()
    {
        // FS-16 §5 step 5 is "On success run thumbnails", so PublishAsync must not be reached: a worker
        // that published on the failure path would upload artefacts that do not exist and hand step 8 a
        // conversion that did not happen.
        //
        // CompleteAsync IS reached, and that is not the same thing. It carries step 8 — whose own gate
        // then refuses a failed job — and the FS-16 §3.1 corpus copy, which B2-OPEN-1's
        // PLAY_CORPUS_COPY_FAILED has to be able to apply to exactly this outcome. The seam is where the
        // gate lives; the runner's job is to say what happened.
        var outputs = new RecordingJobOutputs(thumbnails: 3);
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_failed_job_When_it_ends_Then_nothing_is_published_but_the_completion_still_happens),
            StubCli.WithHooks((StubCli.ExitHook, "5")),
            outputs: outputs);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(email: "someone@example.invalid"));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        outputs.Published.ShouldBeEmpty();

        JobCompletion completion = outputs.Completed.ShouldHaveSingleItem();
        completion.Outcome.IsDone.ShouldBeFalse();
        completion.Outcome.Reason.ShouldBe(JobFailureReason.InternalError);
        completion.Thumbnails.ShouldBe(0);
    }

    [Fact]
    public async Task Given_a_done_job_When_it_ends_Then_the_completion_carries_the_report_and_the_thumbnail_count()
    {
        // What CompleteAsync is handed, which is what the FS-16 §7 e-mail context is built from. The
        // report is the one the exit-code mapping already read — read once and kept, so a job mapped
        // from one report cannot be described by another.
        var outputs = new RecordingJobOutputs(thumbnails: 2);
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_done_job_When_it_ends_Then_the_completion_carries_the_report_and_the_thumbnail_count),
            outputs: outputs);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        JobCompletion completion = outputs.Completed.ShouldHaveSingleItem();
        completion.Outcome.IsDone.ShouldBeTrue();
        completion.Thumbnails.ShouldBe(2);
        completion.Report.ShouldNotBeNull().Status.ShouldBe("warnings");

        // W9001 is FS-15 §9's watermark warning, which the playground gets on every convert run by
        // design (FS-16 §1: it runs licence-less). A literal rather than a constant: the worker has no
        // reason to name it anywhere else, and inventing one would be inventing vocabulary.
        completion.Report.WarningCodes.ShouldContain("W9001");
    }

    [Fact]
    public async Task Given_an_already_cancelled_token_When_the_CLI_is_run_Then_it_throws_rather_than_reporting_a_hard_kill()
    {
        // Shutdown and the hard kill cancel the same wait and mean opposite things: a hard kill is a
        // terminal failed/internal_error with an ops alert, a shutdown is a job that did not fail and a
        // message another replica must still get. CliRunner keeps them apart by re-checking the CALLER's
        // token before it declares a kill (Cli/CliRunner.cs), and only a mid-flight race exercises that
        // elsewhere. The degenerate case is the one a test can state exactly.
        using var scenario = WorkerScenario.Create(
            nameof(Given_an_already_cancelled_token_When_the_CLI_is_run_Then_it_throws_rather_than_reporting_a_hard_kill),
            StubCli.WithHooks((StubCli.SleepHook, "20000")),
            hardKill: TimeSpan.FromSeconds(30));

        string directory = Directory.CreateDirectory(scenario.JobDirectory()).FullName;
        string input = Path.Combine(directory, JobMessage.InputFileName);
        await File.WriteAllBytesAsync(input, StubCli.ValidWorkbook());

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var runner = new CliRunner(TimeSpan.FromSeconds(30), StubCli.WithHooks((StubCli.SleepHook, "20000")));

        await Should.ThrowAsync<OperationCanceledException>(() => runner.RunAsync(
            StubCli.Path,
            CliInvocation.Convert(
                input,
                Path.Combine(directory, CliInvocation.OutputFileName),
                Path.Combine(directory, CliInvocation.ReportFileName),
                pdfa: false,
                CliInvocation.DefaultTimeout),
            directory,
            cancelled.Token));
    }

    [Fact]
    public async Task Given_an_already_cancelled_token_When_a_job_runs_Then_nothing_terminal_is_recorded()
    {
        // The same distinction one level up. A cancelled job writes no terminal status document, deletes
        // no message and raises no alert — otherwise a rolling deployment would look like a wave of
        // failures to every submitter whose job was in flight.
        using var scenario = WorkerScenario.Create(
            nameof(Given_an_already_cancelled_token_When_a_job_runs_Then_nothing_terminal_is_recorded));
        scenario.PutInput(JobMessages.JobId);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Storage.QueueMessageLease lease = scenario.Queue.Enqueue(JobMessages.Body());

        await Should.ThrowAsync<OperationCanceledException>(
            () => scenario.Runner.RunAsync(lease, cancelled.Token));

        scenario.Queue.Deleted.ShouldBeEmpty();
        scenario.Alerts.Alerts.ShouldBeEmpty();
        scenario.Blobs.Writes.ShouldBeEmpty();
        Directory.Exists(scenario.JobDirectory()).ShouldBeFalse();
    }
}
