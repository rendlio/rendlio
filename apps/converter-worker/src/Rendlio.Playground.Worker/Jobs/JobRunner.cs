using System.Globalization;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Diagnostics;
using Rendlio.Playground.Worker.Outputs;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Jobs;

/// <summary>
/// The FS-16 §5 worker contract for one message: steps 1–4 and 9, plus the §4 poison path.
/// </summary>
/// <remarks>
/// <para><b>What is here and what is not.</b> Steps 1 (status <c>running</c>), 2 (download), 3 (the
/// child process), 4 (the exit-code mapping), the terminal half of 6 (the <c>status.json</c> write)
/// and 9 (delete the message, delete the working directory) are implemented. Step 5 (thumbnails), the
/// artefact half of 6, step 8 (the <c>emails</c> enqueue) and the §3.1 corpus copy go through
/// <see cref="IJobOutputs"/> and are B2-05's — two calls, either side of the status write, in the
/// order §5 numbers them. Step 7 — "emit metrics from report.json aggregates (§9) — counts only,
/// never content" — is here as of B2-14, through <see cref="IPlaygroundMetrics"/>.</para>
/// <para><b>What deletes the message, and what does not.</b> A job that reached a terminal outcome —
/// any exit code, the hard kill, an unusable message, poison — has its message deleted, because
/// re-running it would produce the same outcome three more times. A job that failed for a reason
/// outside the CLI (storage unreachable, the disk full) throws out of here with the message
/// <em>undeleted</em>, so the FS-16 §4 visibility timeout redelivers it and the <c>dequeueCount</c>
/// ladder retires it if the condition persists. Deleting on every path would make that ladder
/// unreachable and turn one bad minute into one lost job.</para>
/// <para><b>Logging.</b> Job id, mode, exit code, dequeue count, durations. Never a blob path, never a
/// filename, never an email, never the child's stderr — FS-10 §6 puts sheet and chart names on that
/// stream, and the FS-16 rule is that nothing content-derived reaches a log.</para>
/// </remarks>
internal sealed partial class JobRunner
{
    private readonly WorkerSettings _settings;
    private readonly IJobQueue _queue;
    private readonly IJobBlobStore _blobs;
    private readonly ICliRunner _cli;
    private readonly IJobOutputs _outputs;
    private readonly IPlaygroundMetrics _metrics;
    private readonly IOpsAlerter _alerter;
    private readonly TimeProvider _time;
    private readonly ILogger<JobRunner> _logger;

    /// <summary>Creates the runner.</summary>
    /// <param name="settings">The validated worker settings.</param>
    /// <param name="queue">The FS-16 §4 queue.</param>
    /// <param name="blobs">Input download and status publication.</param>
    /// <param name="cli">The child-process seam.</param>
    /// <param name="outputs">Steps 5, 6's artefacts, 8 and the §3.1 corpus copy.</param>
    /// <param name="metrics">The FS-16 §9 recorder.</param>
    /// <param name="alerter">Where FS-16 §5 step 4 ops alerts go.</param>
    /// <param name="time">
    /// The clock the <c>startedUtc</c> and <c>finishedUtc</c> fields come from. Injected rather than
    /// read from <see cref="DateTimeOffset.UtcNow"/> so a status document is an assertion and not a
    /// reading — the same discipline the engine enforces with RENDLIO002, applied by hand because the
    /// engine's analyzers do not reach this tree.
    /// </param>
    /// <param name="logger">Where the job log goes.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Public on an internal type: Microsoft.Extensions.DependencyInjection resolves only public
    /// constructors, so an internal one makes <see cref="WorkerHost"/> fail at the first resolve with
    /// "a suitable constructor could not be located". Nothing outside this assembly can see it.
    /// </remarks>
    public JobRunner(
        WorkerSettings settings,
        IJobQueue queue,
        IJobBlobStore blobs,
        ICliRunner cli,
        IJobOutputs outputs,
        IPlaygroundMetrics metrics,
        IOpsAlerter alerter,
        TimeProvider time,
        ILogger<JobRunner> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(cli);
        ArgumentNullException.ThrowIfNull(outputs);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(alerter);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);

        _settings = settings;
        _queue = queue;
        _blobs = blobs;
        _cli = cli;
        _outputs = outputs;
        _metrics = metrics;
        _alerter = alerter;
        _time = time;
        _logger = logger;
    }

    /// <summary>Runs one leased message through the FS-16 §5 contract.</summary>
    /// <param name="lease">The message, from <see cref="IJobQueue.ReceiveAsync"/>.</param>
    /// <param name="cancellationToken">Shutdown. A cancelled job is redelivered, not failed.</param>
    /// <returns>A task that completes when the message has been retired or left for redelivery.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="lease"/> is <see langword="null"/>.</exception>
    internal async Task RunAsync(QueueMessageLease lease, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lease);

        JobMessage message;
        try
        {
            message = JobMessageParser.Parse(lease.Body);
        }
        catch (JobMessageException e)
        {
            await RetireUnusableAsync(lease, e, cancellationToken).ConfigureAwait(false);
            return;
        }

        // FS-16 §4: "dequeueCount > 3 -> poison". Checked after parsing rather than before, because
        // the poison path has to WRITE results/{jobId}/status.json and there is no job id until the
        // body has been read. Parsing is cheap and has no side effects, so the order costs nothing.
        if (lease.DequeueCount > _settings.PoisonDequeues)
        {
            await RetirePoisonAsync(lease, message, cancellationToken).ConfigureAwait(false);
            return;
        }

        await ConvertAsync(lease, message, cancellationToken).ConfigureAwait(false);
    }

    private async Task ConvertAsync(
        QueueMessageLease lease,
        JobMessage message,
        CancellationToken cancellationToken)
    {
        DateTimeOffset startedUtc = _time.GetUtcNow();
        string workDirectory = Path.Combine(_settings.WorkRoot, message.JobId);

        // Hoisted rather than called at each log site: CA1873 reads the arguments at the call site
        // and cannot see through a LoggerMessage-generated method to the level guard inside it.
        string mode = Mode(message.Mode);
        JobStarted(_logger, message.JobId, mode, lease.DequeueCount);

        try
        {
            // Step 1. Before the download, so a browser polling the job sees `running` from the moment
            // the worker owns it rather than from the moment the input finished transferring.
            await WriteStatusAsync(message.JobId, JobStatus.RunningDocument(startedUtc), cancellationToken)
                .ConfigureAwait(false);

            // Step 2. The name is always in.xlsx, whatever the blob is called: FS-16 §5 step 2 spells
            // it, and it is why the submitter's filename cannot leak from here into a log, a report or
            // an error message. It never enters the process.
            Directory.CreateDirectory(workDirectory);
            string inputPath = Path.Combine(workDirectory, JobMessage.InputFileName);
            await _blobs.DownloadAsync(message.InputBlob, inputPath, cancellationToken).ConfigureAwait(false);

            // Steps 3 and 4. A document path is exactly what distinguishes the two invocation
            // shapes — FS-10 §3 gives diagnose no -o at all — so the null carries that meaning
            // rather than a mode flag being read twice.
            string reportPath = Path.Combine(workDirectory, CliInvocation.ReportFileName);
            string? documentPath = message.Mode == JobMode.Convert
                ? Path.Combine(workDirectory, CliInvocation.OutputFileName)
                : null;

            string[] arguments = documentPath is { } output
                ? CliInvocation.Convert(inputPath, output, reportPath, message.Options.Pdfa, _settings.CliTimeout)
                : CliInvocation.Diagnose(inputPath, reportPath);

            CliResult result = await _cli.RunAsync(
                    Executable(message.Mode),
                    arguments,
                    workDirectory,
                    cancellationToken)
                .ConfigureAwait(false);

            // Read once and kept: the exit-4 discriminator needs it now, and the step 7 metrics and
            // the FS-16 §7 e-mail context both need it after the status write. Reading the file twice
            // would let a job that was mapped from one report be described by another.
            var report = CompatReport.ReadOrNull(reportPath);
            var outcome = JobOutcome.FromCli(result, report);

            // Step 5 and step 6's artefacts, before the terminal document: its `thumbnails` field is
            // this call's return value, and a `done` status must not be published ahead of the
            // artefacts it describes.
            int thumbnails = outcome.IsDone
                ? await _outputs.PublishAsync(
                        new JobArtefacts(
                            message,
                            workDirectory,
                            documentPath,
                            reportPath,
                            outcome.ExitCode,
                            outcome.Pages),
                        cancellationToken)
                    .ConfigureAwait(false)
                : 0;

            DateTimeOffset finishedUtc = _time.GetUtcNow();
            byte[] status = outcome.Reason is { } reason
                ? JobStatus.FailedDocument(reason, finishedUtc)
                : JobStatus.DoneDocument(message.Mode, outcome.ExitCode, outcome.Pages, thumbnails, finishedUtc);

            await WriteStatusAsync(message.JobId, status, cancellationToken).ConfigureAwait(false);

            // Step 7, whole: the outcome counter, the duration histogram, the engine's exit code and
            // the report's feature and warning aggregates.
            Record(outcome, result, report, finishedUtc - startedUtc);
            JobFinished(
                _logger,
                message.JobId,
                mode,
                outcome.Status,
                outcome.Reason?.Wire ?? "-",
                outcome.ExitCode,
                (long)result.Duration.TotalMilliseconds);

            if (outcome.NeedsOpsAlert)
            {
                await AlertAsync(message, outcome, result.HardKilled, cancellationToken).ConfigureAwait(false);
            }

            // Step 8 and the FS-16 §3.1 corpus copy, after the terminal document — the order §5 numbers
            // them in, and what makes step 8's "exactly once" hold: an e-mail sent ahead of a status
            // write that then failed would be sent again by the redelivery. Both are documented not to
            // fail the job, so this is the last thing that can go wrong before the message is retired.
            await _outputs.CompleteAsync(
                    new JobCompletion(message, workDirectory, outcome, report, thumbnails),
                    cancellationToken)
                .ConfigureAwait(false);

            // Step 9, first half. Last, and only now: everything the submitter will ever see about this
            // job has been published, so a crash before this line costs a redelivery rather than a
            // silently dropped job.
            await _queue.DeleteAsync(lease, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Step 9, second half — "delete /tmp/{jobId} recursively", in a finally because the
            // container's tmpfs is 512 MiB and a leaked working directory per failed job fills it.
            // Runs on the cancellation and exception paths too, where nothing else would.
            DeleteWorkDirectory(workDirectory, message.JobId);
        }
    }

    /// <summary>
    /// A body that is not an FS-16 §4 message: bad JSON, a <c>schemaVersion</c> this worker does not
    /// implement, or a <c>mode</c> outside <c>convert</c>/<c>diagnose</c>.
    /// </summary>
    /// <remarks>
    /// Terminal, not redelivered: the fifth read of a malformed body says exactly what the first said.
    /// The status document is written whenever the body named a valid job id, which is what makes the
    /// failure visible to the submitter rather than only to the log; when it did not, there is no
    /// <c>results/{jobId}/</c> prefix to write under and the message is simply retired.
    /// </remarks>
    private async Task RetireUnusableAsync(
        QueueMessageLease lease,
        JobMessageException failure,
        CancellationToken cancellationToken)
    {
        MessageUnusable(_logger, failure.JobId ?? "-", lease.DequeueCount, failure.Message);

        if (failure.JobId is { Length: > 0 } jobId)
        {
            await WriteStatusAsync(
                    jobId,
                    JobStatus.FailedDocument(JobFailureReason.InternalError, _time.GetUtcNow()),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        // Counted as `internal_error` and not as `poison`: FS-16 §4 defines poison as the
        // dequeueCount threshold, and folding a producer bug into that counter would make the poison
        // rate mean two things at once. `internal_error` is also what the status document above says,
        // so the metric and the document a submitter polls agree.
        _metrics.ConversionCompleted(ConversionStatuses.InternalError);

        await _queue.DeleteAsync(lease, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>FS-16 §4's poison path, in the order the FS writes it.</summary>
    private async Task RetirePoisonAsync(
        QueueMessageLease lease,
        JobMessage message,
        CancellationToken cancellationToken)
    {
        string mode = Mode(message.Mode);
        MessagePoisoned(_logger, message.JobId, mode, lease.DequeueCount, _settings.PoisonDequeues);

        await WriteStatusAsync(
                message.JobId,
                JobStatus.FailedDocument(JobFailureReason.InternalError, _time.GetUtcNow()),
                cancellationToken)
            .ConfigureAwait(false);

        // The FS-16 §4 counter, spelled as the FS spells it. No ops alert alongside it: §5 step 4
        // pairs an alert with exit 5 and the hard kill, and this counter is what §4 gives the poison
        // path instead. Raising one here would be adding to the contract rather than implementing it.
        //
        // No `mode` dimension, and that is FS-16 §9 rather than an omission: §9 fixes this counter's
        // label set at `status` alone, and the mode this job would have run in is in the log line
        // above. See the lane README, W-OPEN-3.
        _metrics.ConversionCompleted(ConversionStatuses.Poison);

        await _queue.DeleteAsync(lease, cancellationToken).ConfigureAwait(false);
    }

    private Task WriteStatusAsync(string jobId, byte[] document, CancellationToken cancellationToken) =>
        _blobs.WriteAsync(JobStatus.BlobPath(jobId), document, cancellationToken);

    /// <summary>
    /// The binary for a mode. Two settings and not one, so CONFORMANCE.md §5's progressive swap —
    /// diagnose points at the real CLI months before convert does — is a configuration change.
    /// </summary>
    private string Executable(JobMode mode) =>
        mode == JobMode.Convert ? _settings.ConvertCli : _settings.DiagnoseCli;

    /// <summary>
    /// The FS-16 §9 metrics for one finished job, including step 7's report aggregates.
    /// </summary>
    /// <remarks>
    /// <para><b>The status is the outcome's own reason, not a second mapping.</b> The four
    /// <see cref="JobFailureReason"/> wire spellings ARE four of §9's six <c>status</c> values, so
    /// this counter and the <c>status.json</c> a submitter polls cannot disagree —
    /// <c>MetricContractTests</c> holds the two rosters against each other so that stays true.</para>
    /// <para><b>Counts only, and never content.</b> A feature's id and status and a warning's code;
    /// never a <c>location</c>, a <c>detail</c>, a <c>message</c> or an entry's <c>count</c>. The
    /// recorder refuses anything that is not registry-shaped or is not a W-code, so a malformed
    /// report costs a log line rather than a label.</para>
    /// </remarks>
    private void Record(JobOutcome outcome, CliResult result, CompatReport? report, TimeSpan elapsed)
    {
        _metrics.ConversionCompleted(outcome.Reason?.Wire ?? ConversionStatuses.Done);
        _metrics.ConversionDuration(elapsed);

        // Not on the hard-kill path: FS-16 §5 step 3 terminates the child, so what CliResult carries
        // is the OS's number and not the CLI's — the record says so — and §9 fixes this label at the
        // six FS-10 §4 defines. The job itself is already counted as internal_error above.
        if (!result.HardKilled)
        {
            _metrics.EngineExited(result.ExitCode);
        }

        if (report is null)
        {
            return;
        }

        // Step 7. One increment per aggregate, whatever the aggregate's own count says: the
        // dashboard question is "in how many conversions was this feature approximated".
        foreach (FeatureAggregate feature in report.Features)
        {
            _metrics.ReportFeature(feature.Id, feature.Status);
        }

        foreach (string code in report.WarningCodes)
        {
            _metrics.ReportWarning(code);
        }
    }

    private Task AlertAsync(
        JobMessage message,
        JobOutcome outcome,
        bool hardKilled,
        CancellationToken cancellationToken) =>
        _alerter.AlertAsync(
            hardKilled
                ? "the CLI outlived the FS-16 §5 hard kill and was terminated"
                : "the CLI reported an internal error",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AlertContext.JobId] = message.JobId,
                [AlertContext.Mode] = Mode(message.Mode),
                [AlertContext.ExitCode] = outcome.ExitCode.ToString(CultureInfo.InvariantCulture),
            },
            cancellationToken);

    private void DeleteWorkDirectory(string workDirectory, string jobId)
    {
        try
        {
            if (Directory.Exists(workDirectory))
            {
                Directory.Delete(workDirectory, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Logged, never rethrown. A directory that would not delete is a tmpfs the next job has
            // less of; a cleanup failure that replaced the job's real outcome would be worse, and on
            // the exception path it would also swallow the exception that got us here.
            WorkDirectoryNotDeleted(_logger, jobId, e.GetType().Name);
        }
    }

    /// <summary>The mode as it appears on the wire, for a log field or a metric dimension.</summary>
    private static string Mode(JobMode mode) =>
        mode == JobMode.Convert ? CliInvocation.ConvertVerb : CliInvocation.DiagnoseVerb;

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Information,
        Message = "job {JobId} {Mode} started (dequeue {DequeueCount})")]
    private static partial void JobStarted(ILogger logger, string jobId, string mode, long dequeueCount);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Information,
        Message = "job {JobId} {Mode} {Status}/{Reason} exit {ExitCode} in {DurationMs} ms")]
    private static partial void JobFinished(
        ILogger logger,
        string jobId,
        string mode,
        string status,
        string reason,
        int exitCode,
        long durationMs);

    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Warning,
        Message = "message for job {JobId} is not a usable FS-16 §4 job (dequeue {DequeueCount}): {Reason}")]
    private static partial void MessageUnusable(ILogger logger, string jobId, long dequeueCount, string reason);

    [LoggerMessage(
        EventId = 4,
        Level = LogLevel.Warning,
        Message = "job {JobId} {Mode} poisoned at dequeue {DequeueCount} (threshold {Threshold})")]
    private static partial void MessagePoisoned(
        ILogger logger,
        string jobId,
        string mode,
        long dequeueCount,
        int threshold);

    [LoggerMessage(
        EventId = 5,
        Level = LogLevel.Warning,
        Message = "job {JobId} working directory could not be deleted ({Failure})")]
    private static partial void WorkDirectoryNotDeleted(ILogger logger, string jobId, string failure);
}
