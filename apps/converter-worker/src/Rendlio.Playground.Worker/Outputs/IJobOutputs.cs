using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Jobs;

namespace Rendlio.Playground.Worker.Outputs;

/// <summary>
/// Everything a successful job produced, handed to <see cref="IJobOutputs"/> before the working
/// directory is deleted.
/// </summary>
/// <param name="Message">
/// The job. Carries <c>options.email</c>, <c>options.corpusOptIn</c> and <c>options.marketingOptIn</c>,
/// which are what steps 6 and 8 need and what nothing else in the worker may touch.
/// </param>
/// <param name="WorkDirectory">
/// <c>{workRoot}/{jobId}</c>. Valid only for the duration of the call — step 9 deletes it in a
/// <c>finally</c> immediately afterwards, so an implementation that wants the bytes must read or
/// upload them before returning.
/// </param>
/// <param name="DocumentPath">
/// The <c>out.pdf</c> a convert job wrote, or <see langword="null"/> for a diagnose job, which writes
/// no document anywhere (FS-16 §3.4).
/// </param>
/// <param name="ReportPath">The <c>report.json</c> both modes wrote.</param>
/// <param name="ExitCode">The CLI's exit code — 0, 1 or 2.</param>
/// <param name="Pages">The report's <c>pages.count</c>.</param>
internal sealed record JobArtefacts(
    JobMessage Message,
    string WorkDirectory,
    string? DocumentPath,
    string ReportPath,
    int ExitCode,
    int Pages);

/// <summary>
/// One job that has reached a terminal outcome and had its <c>status.json</c> published.
/// </summary>
/// <remarks>
/// Separate from <see cref="JobArtefacts"/> because the two calls happen either side of the step 6
/// status write and see different worlds: artefacts exist before it, and a terminal outcome exists
/// after it. This one is also handed over on the <em>failure</em> path, which is why it carries an
/// outcome rather than an exit code.
/// </remarks>
/// <param name="Message">The job, for <c>options.email</c> and <c>options.corpusOptIn</c>.</param>
/// <param name="WorkDirectory">
/// <c>{workRoot}/{jobId}</c>, still on disk: FS-16 §3.1 puts the corpus copy "before cleanup", and
/// step 9's <c>finally</c> is what comes next.
/// </param>
/// <param name="Outcome">
/// What FS-16 §5 step 4 decided. <c>done</c> gates step 8, and gates the corpus copy unless
/// <see cref="WorkerSettings.CorpusCopyFailed"/> says otherwise.
/// </param>
/// <param name="Report">
/// The report the CLI wrote, or <see langword="null"/> if it wrote none. Read for the FS-16 §7 e-mail
/// context and nothing else.
/// </param>
/// <param name="Thumbnails">What <see cref="IJobOutputs.PublishAsync"/> returned.</param>
internal sealed record JobCompletion(
    JobMessage Message,
    string WorkDirectory,
    JobOutcome Outcome,
    CompatReport? Report,
    int Thumbnails);

/// <summary>
/// The B2-05 seam: FS-16 §5 steps 5, 6 (beyond <c>status.json</c>) and 8, plus the §3.1 corpus copy.
/// </summary>
/// <remarks>
/// <para><b>Two calls, and the order matters.</b> <see cref="PublishAsync"/> runs steps 5 and 6's
/// artefact uploads <em>before</em> the terminal <c>status.json</c>, because its return value is that
/// document's <c>thumbnails</c> field and because a <c>done</c> document must not be published ahead of
/// the artefacts it describes. <see cref="CompleteAsync"/> runs step 8 and the §3.1 corpus copy
/// <em>after</em> it, which is the order FS-16 §5 numbers them in — and which is what makes "the e-mail
/// is enqueued exactly once" hold: an e-mail sent before a status write that then failed would be sent
/// again by the redelivery.</para>
/// <para><see cref="PublishAsync"/> is called only for a job that reached <c>done</c> — FS-16 §5 step 5
/// says "On success run thumbnails". <see cref="CompleteAsync"/> is called for every job that reached a
/// terminal outcome through the CLI, success or failure, because B2-OPEN-1's <c>PLAY_CORPUS_COPY_FAILED</c>
/// has to be able to reach the failure path; step 8's own gate ("if <c>options.email</c> present
/// <b>and status <c>done</c></b>") is applied inside.</para>
/// </remarks>
internal interface IJobOutputs
{
    /// <summary>Runs step 5 and uploads step 6's artefacts.</summary>
    /// <param name="artefacts">What the run produced.</param>
    /// <param name="cancellationToken">Cancels the publication.</param>
    /// <returns>
    /// How many thumbnails were produced, for the FS-16 §5 step 6 <c>done</c> document. Zero when step
    /// 5 did not run — every diagnose job (FS-16 §3.4) — and zero when it ran and produced nothing.
    /// </returns>
    public Task<int> PublishAsync(JobArtefacts artefacts, CancellationToken cancellationToken);

    /// <summary>Runs step 8 and the FS-16 §3.1 corpus copy, after the terminal status document.</summary>
    /// <remarks>
    /// <b>Must not fail the job.</b> Everything the submitter will ever see has already been published
    /// by the time this is called, and the only thing an exception here could achieve is a redelivery
    /// that converts the same workbook again and risks a second notification. An implementation
    /// therefore reports its own failures — a log line, a metric — and returns; only cancellation
    /// propagates, because that is shutdown and not a failure.
    /// </remarks>
    /// <param name="completion">The terminal outcome.</param>
    /// <param name="cancellationToken">Shutdown.</param>
    /// <returns>A task that completes when both have been attempted.</returns>
    public Task CompleteAsync(JobCompletion completion, CancellationToken cancellationToken);
}
