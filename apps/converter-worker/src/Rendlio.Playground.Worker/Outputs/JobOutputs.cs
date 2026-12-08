using Microsoft.Extensions.Logging;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Outputs;

/// <summary>
/// FS-16 §5 steps 5, 6 (the artefacts) and 8, plus the §3.1 corpus copy.
/// </summary>
/// <remarks>
/// <para><b>What fails the job and what does not.</b> Step 6's uploads do: they run before the
/// <c>done</c> document is written, so an upload that throws leaves no terminal status, leaves the
/// message on the queue, and gets the FS-16 §4 redelivery — which is right, because a <c>done</c>
/// status pointing at artefacts that are not there is worse than a job that has not answered yet.
/// Everything else here does not. Step 5 is explicitly non-fatal ("a thumbnail failure does not fail the
/// job"), and step 8 and the corpus copy run <em>after</em> the terminal status, where the only thing an
/// exception could achieve is converting the same workbook again.</para>
/// <para><b>A missing artefact is logged, not thrown.</b> On <c>done</c> the CLI has written what FS-10
/// §4 says it writes, and if it has not, that is a CLI-contract violation and not a storage problem —
/// re-running it "would produce the same outcome three more times", which is the runner's own reason for
/// not redelivering a terminal job. So the upload is skipped with a log line naming the job and the
/// artefact, the rest of step 6 still happens, and the CLI conformance suite's standing assertions are
/// where a binary that does this is caught.</para>
/// <para><b>Logging.</b> Job ids, artefact names, counts, exception type names. Never the e-mail
/// address, never a blob path, never the child's stderr, never anything read out of the workbook.</para>
/// </remarks>
internal sealed partial class JobOutputs : IJobOutputs
{
    private readonly WorkerSettings _settings;
    private readonly ICliRunner _thumbnailCli;
    private readonly IJobBlobStore _blobs;
    private readonly IEmailQueue _emails;
    private readonly ICorpusInbox _corpus;
    private readonly ILogger<JobOutputs> _logger;

    /// <summary>Creates the publisher.</summary>
    /// <param name="settings">The validated worker settings.</param>
    /// <param name="thumbnailCli">
    /// The child-process seam for step 5 — <b>its own runner, held to
    /// <see cref="WorkerSettings.ThumbnailHardKill"/></b> and not the one the conversion runs under. Two
    /// children on one queue lease have to fit inside one visibility timeout; see that property for the
    /// arithmetic and for the FS-16 gap it closes.
    /// </param>
    /// <param name="blobs">Where step 6's artefacts go.</param>
    /// <param name="emails">The FS-16 §7 queue step 8 enqueues on.</param>
    /// <param name="corpus">Where an opted-in workbook goes (FS-16 §3.1).</param>
    /// <param name="logger">Where this publisher's own log goes.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Internal, unlike <see cref="JobRunner"/>'s: that one is <c>AddSingleton&lt;JobRunner&gt;()</c> and
    /// so is activated by the container, which resolves only public constructors.
    /// <see cref="WorkerHost"/> builds this one from an explicit factory — it has to, because the step 5
    /// runner is not the <see cref="ICliRunner"/> the container holds — so nothing reflects over it.
    /// </remarks>
    internal JobOutputs(
        WorkerSettings settings,
        ICliRunner thumbnailCli,
        IJobBlobStore blobs,
        IEmailQueue emails,
        ICorpusInbox corpus,
        ILogger<JobOutputs> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(thumbnailCli);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(emails);
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(logger);

        _settings = settings;
        _thumbnailCli = thumbnailCli;
        _blobs = blobs;
        _emails = emails;
        _corpus = corpus;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<int> PublishAsync(JobArtefacts artefacts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(artefacts);

        string jobId = artefacts.Message.JobId;

        // Step 5, and only for a convert job: FS-16 §3.4 gives a diagnose job no document and no
        // thumbnails, ever — "no PDF, no thumbnails, no cell content is ever rendered or stored". A null
        // document path is what carries that, the same way it does for the invocation shape.
        IReadOnlyList<int> pages = artefacts.DocumentPath is null
            ? []
            : await ThumbnailsAsync(artefacts, cancellationToken).ConfigureAwait(false);

        // Step 6, in the order FS-16 writes it: "Upload results/{jobId}/out.pdf, report.json,
        // thumb-N.png". Flat under results/{jobId}/ per the §6 layout, whatever local directory the
        // file came from.
        if (artefacts.DocumentPath is { } document)
        {
            await UploadAsync(jobId, CliInvocation.OutputFileName, document, cancellationToken)
                .ConfigureAwait(false);
        }

        await UploadAsync(jobId, CliInvocation.ReportFileName, artefacts.ReportPath, cancellationToken)
            .ConfigureAwait(false);

        string thumbnails = ThumbnailDirectory(artefacts.WorkDirectory);
        foreach (int page in pages)
        {
            string name = CliInvocation.ThumbnailName(page);
            await UploadAsync(jobId, name, Path.Combine(thumbnails, name), cancellationToken)
                .ConfigureAwait(false);
        }

        return pages.Count;
    }

    /// <inheritdoc />
    public async Task CompleteAsync(JobCompletion completion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(completion);

        // Step 8 first: it is the numbered step, and it is the one with someone waiting for it. The
        // corpus copy has no consumer at all until C1 answers B2-OPEN-1.
        await EnqueueEmailAsync(completion, cancellationToken).ConfigureAwait(false);
        await CopyToCorpusAsync(completion, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// FS-16 §5 step 5 — the CONFORMANCE.md row C3 child process, then a count of what it wrote.
    /// </summary>
    /// <remarks>
    /// <para><b>The selection is clamped to the document before the child is launched.</b> FS-16 §5 step
    /// 5's own "(N ≤ 3)" reads <c>--pages 1-3</c> as an intersection — the CLI producing fewer than were
    /// asked for because a two-page document has no third page — and FS-10 OPEN-10 shipped the other
    /// reading: that selection is refused outright, exit 3, nothing written. Sent verbatim it would
    /// therefore publish <c>"thumbnails": 0</c> for every one- and two-page workbook, so
    /// <see cref="CliInvocation.ThumbnailSelection"/> narrows it to the <c>pages.count</c> the convert run
    /// already reported (<see cref="JobArtefacts.Pages"/>), and that method carries the reasoning.</para>
    /// <para>The count still comes from the files on disk and not from the selection: the selection is
    /// what the worker asked for, and <c>thumbnails</c> in the <c>done</c> document has to be what the
    /// site can actually fetch.</para>
    /// <para>Every failure is swallowed and logged. FS-16 makes step 5 non-fatal, so a missing binary, a
    /// full tmpfs, an exit 3 or a run that outlived its budget all end the same way — <c>done</c> with
    /// <c>"thumbnails": 0</c> — and the job's real outcome is untouched. Cancellation is the exception:
    /// that is the replica shutting down, and the runner needs it to propagate so the message goes back
    /// for redelivery rather than being retired as a job that finished.</para>
    /// <para><b>A run that did not succeed publishes nothing, whatever it left behind.</b> The directory
    /// is not even read on that path, and the reason is the consumer: B2-09 mints one SAS URL per page
    /// from <c>1</c> to the <c>thumbnails</c> count, so the count is a promise that <c>thumb-1</c> …
    /// <c>thumb-N</c> all exist and are complete. A child that was hard-killed mid-write leaves a file
    /// that satisfies neither — a torn PNG the site would present as a page of the document — and one
    /// that exited 3 or 4 was told by FS-10 §4 to leave no partial output but had no chance to act on
    /// it. Publishing a salvaged subset would trade "no preview" for "a wrong preview", which is the
    /// worse of the two and the one a submitter cannot tell is wrong.</para>
    /// </remarks>
    private async Task<IReadOnlyList<int>> ThumbnailsAsync(
        JobArtefacts artefacts,
        CancellationToken cancellationToken)
    {
        string jobId = artefacts.Message.JobId;
        string directory = ThumbnailDirectory(artefacts.WorkDirectory);

        try
        {
            // Created by the worker, which owns this tmpfs directory. A CLI that creates its own output
            // directory and one that expects it to exist both work; FS-10 §2 does not say which it is.
            Directory.CreateDirectory(directory);

            CliResult result = await _thumbnailCli.RunAsync(
                    _settings.ConvertCli,
                    CliInvocation.Thumbnails(
                        Path.Combine(artefacts.WorkDirectory, JobMessage.InputFileName),
                        directory,
                        _settings.ThumbnailDpi,
                        CliInvocation.ThumbnailSelection(_settings.ThumbnailPages, artefacts.Pages)),
                    artefacts.WorkDirectory,
                    cancellationToken)
                .ConfigureAwait(false);

            // Only a successful run's output is read at all: see the remark above for why a salvaged
            // subset of a killed run's files is worse than none.
            bool succeeded = !result.HardKilled && ExitCodes.IsSuccess(result.ExitCode);
            IReadOnlyList<int> pages = succeeded ? Produced(directory) : [];

            if (!succeeded || pages.Count == 0)
            {
                // `Produced` is the number PUBLISHED, so the log line and the done document agree.
                ThumbnailsIncomplete(_logger, jobId, result.ExitCode, result.HardKilled, pages.Count);
            }

            return pages;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Broad, and for the same reason ConversionWorker's receive loop is: what a child-process
            // launch can throw is platform-dependent and open-ended (a Win32Exception for a missing
            // binary, an IOException for a full tmpfs, whatever a future runtime adds), while what the
            // FS says to do about any of it is one thing — carry on with no thumbnails. Enumerating the
            // list would only mean that the type nobody named fails a job the FS says it must not.
            ThumbnailsFailed(_logger, jobId, e.GetType().Name);
            return [];
        }
    }

    /// <summary>The thumbnails the CLI actually wrote, in page order.</summary>
    /// <remarks>
    /// Read off the directory rather than probed by index, so no upper bound on
    /// <see cref="WorkerSettings.ThumbnailPages"/> is assumed here. Ordered by page number and not by
    /// name, because <c>thumb-10.png</c> sorts before <c>thumb-2.png</c> as text and the uploads should
    /// happen in the order a reader expects them.
    /// </remarks>
    private static IReadOnlyList<int> Produced(string directory) =>
        !Directory.Exists(directory)
            ? []
            : [.. Directory.EnumerateFiles(directory)
                .Select(path => CliInvocation.ThumbnailPage(Path.GetFileName(path)))
                .Where(page => page is not null)
                .Select(page => page!.Value)
                .Order()];

    private static string ThumbnailDirectory(string workDirectory) =>
        Path.Combine(workDirectory, CliInvocation.ThumbnailDirectoryName);

    private async Task UploadAsync(
        string jobId,
        string name,
        string sourcePath,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(sourcePath))
        {
            ArtefactMissing(_logger, jobId, name);
            return;
        }

        await _blobs.UploadAsync(JobStatus.ResultPath(jobId, name), sourcePath, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// FS-16 §5 step 8: "If <c>options.email</c> present and status <c>done</c> → enqueue <c>emails</c>
    /// message (§7)."
    /// </summary>
    /// <remarks>
    /// <para>Both halves of the gate, and neither is redundant. A failed conversion must not e-mail
    /// anyone about a result that does not exist, and a job that asked for no e-mail must not be told
    /// about itself.</para>
    /// <para>A failure to enqueue is logged at error level and swallowed. Letting the exception out
    /// would retire nothing, so the message would be redelivered, the workbook converted again, and the
    /// recipient put at risk of two e-mails — a worse outcome than the notification this one drops. No
    /// ops alert: FS-16 §5 step 4 pairs alerts with exit 5 and the hard kill, and adding a third
    /// occasion would be adding to the contract.</para>
    /// <para><b>At-least-once, not exactly-once, and the difference is one window.</b> Enqueuing after
    /// the terminal <c>status.json</c> is what removes the large window — every failed status write
    /// would otherwise re-send — but this call still precedes FS-16 §5 step 9's
    /// <c>DeleteAsync</c>, so a crash or a shutdown between the two redelivers the job and enqueues a
    /// second notification. Nothing here can close that: the queue and the mail queue are two systems
    /// with no shared transaction. The message carries <c>jobId</c>, which is the de-duplication key
    /// B2-13 needs, and <see cref="Outputs.EmailMessage"/>'s own remarks say so.</para>
    /// </remarks>
    private async Task EnqueueEmailAsync(JobCompletion completion, CancellationToken cancellationToken)
    {
        if (!completion.Outcome.IsDone || completion.Message.Options.Email is not { Length: > 0 } email)
        {
            return;
        }

        string jobId = completion.Message.JobId;
        try
        {
            await _emails.SendAsync(EmailMessage.Compose(completion, email), cancellationToken)
                .ConfigureAwait(false);

            // The job id and the template, never the address.
            EmailEnqueued(_logger, jobId, EmailMessage.Template);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            EmailNotEnqueued(_logger, jobId, e.GetType().Name);
        }
    }

    /// <summary>
    /// FS-16 §3.1's corpus opt-in: "only when true is the upload copied to the access-controlled
    /// <c>corpus-inbox</c> container at path <c>xlsx/{jobId}</c> before cleanup".
    /// </summary>
    /// <remarks>
    /// <para>Three gates, and B2-OPEN-1 is why two of them are settings.
    /// <see cref="WorkerSettings.CorpusInboxEnabled"/> is off until the container exists, so a
    /// playground deployed before it cannot fail jobs reaching for a store that is not there.
    /// <c>options.corpusOptIn</c> is the URS COR-03/PLAY-22 checkbox and is the gate that is <b>not</b> a
    /// setting — no configuration may turn a submitter's "no" into a copy.
    /// <see cref="WorkerSettings.CorpusCopyFailed"/> is the open half: the proposed default is successes
    /// only, and the decision C1 returns is a flip rather than an edit.</para>
    /// <para>Not reached from the poison or unusable-message paths, and that is deliberate rather than an
    /// omission: those retire a message the worker never ran a conversion for, so there is nothing to
    /// have opted in about, and B2-OPEN-1's "whether failed conversions are copied" is about conversions
    /// that ran and failed.</para>
    /// </remarks>
    private async Task CopyToCorpusAsync(JobCompletion completion, CancellationToken cancellationToken)
    {
        if (!_settings.CorpusInboxEnabled
            || !completion.Message.Options.CorpusOptIn
            || (!completion.Outcome.IsDone && !_settings.CorpusCopyFailed))
        {
            return;
        }

        string jobId = completion.Message.JobId;
        string source = Path.Combine(completion.WorkDirectory, JobMessage.InputFileName);

        if (!File.Exists(source))
        {
            CorpusSourceMissing(_logger, jobId);
            return;
        }

        try
        {
            await _corpus.CopyAsync(CorpusInbox.BlobPath(jobId), source, cancellationToken)
                .ConfigureAwait(false);

            CorpusCopied(_logger, jobId);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Same reasoning as the e-mail: the job is already published, and a redelivery would convert
            // the workbook again to retry a copy that has no consumer waiting for it. The opt-in is not
            // lost silently — it is a log line naming the job.
            CorpusNotCopied(_logger, jobId, e.GetType().Name);
        }
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "job {JobId} produced no {Artefact} to upload")]
    private static partial void ArtefactMissing(ILogger logger, string jobId, string artefact);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Warning,
        Message = "job {JobId} thumbnails incomplete: exit {ExitCode}, hard killed {HardKilled}, "
            + "{Produced} produced")]
    private static partial void ThumbnailsIncomplete(
        ILogger logger,
        string jobId,
        int exitCode,
        bool hardKilled,
        int produced);

    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Warning,
        Message = "job {JobId} thumbnails could not be produced ({Failure}); the job is unaffected")]
    private static partial void ThumbnailsFailed(ILogger logger, string jobId, string failure);

    [LoggerMessage(
        EventId = 4,
        Level = LogLevel.Information,
        Message = "job {JobId} enqueued a {Template} notification")]
    private static partial void EmailEnqueued(ILogger logger, string jobId, string template);

    [LoggerMessage(
        EventId = 5,
        Level = LogLevel.Error,
        Message = "job {JobId} notification could not be enqueued ({Failure}); it will not be retried")]
    private static partial void EmailNotEnqueued(ILogger logger, string jobId, string failure);

    [LoggerMessage(
        EventId = 6,
        Level = LogLevel.Information,
        Message = "job {JobId} workbook copied to the corpus inbox")]
    private static partial void CorpusCopied(ILogger logger, string jobId);

    [LoggerMessage(
        EventId = 7,
        Level = LogLevel.Error,
        Message = "job {JobId} workbook could not be copied to the corpus inbox ({Failure})")]
    private static partial void CorpusNotCopied(ILogger logger, string jobId, string failure);

    [LoggerMessage(
        EventId = 8,
        Level = LogLevel.Warning,
        Message = "job {JobId} opted in to the corpus but its workbook was no longer on disk")]
    private static partial void CorpusSourceMissing(ILogger logger, string jobId);
}
