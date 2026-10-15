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
/// The B2-05 seam: FS-16 §5 steps 5, 6 (beyond <c>status.json</c>) and 8.
/// </summary>
/// <remarks>
/// <para>Thumbnails (step 5, invocation row C3), the artefact uploads (step 6), the corpus copy and
/// the <c>emails</c> enqueue (step 8) are B2-05's, and this interface is where they attach. It exists
/// in B2-04 rather than arriving with them because the <c>done</c> document's <c>thumbnails</c> field
/// is written here: with the seam in place B2-05 changes an implementation, and without it B2-05 would
/// have had to change <see cref="JobStatus.DoneDocument"/> and the runner's control flow as well.</para>
/// <para>Called only for a job that reached <c>done</c>, only before the working directory is deleted,
/// and never for a failure — FS-16 §5 step 5 says "On success run thumbnails", and step 8 says "if
/// <c>options.email</c> present <b>and status <c>done</c></b>".</para>
/// </remarks>
internal interface IJobOutputs
{
    /// <summary>Publishes a completed job's artefacts.</summary>
    /// <param name="artefacts">What the run produced.</param>
    /// <param name="cancellationToken">Cancels the publication.</param>
    /// <returns>
    /// How many thumbnails were produced, for the FS-16 §5 step 6 <c>done</c> document. Zero when
    /// step 5 did not run — which is every job until B2-05 lands, and every diagnose job forever.
    /// </returns>
    public Task<int> PublishAsync(JobArtefacts artefacts, CancellationToken cancellationToken);
}

/// <summary>
/// The <see cref="IJobOutputs"/> in force until B2-05: publishes nothing, reports no thumbnails.
/// </summary>
/// <remarks>
/// A registered no-op rather than a nullable dependency, so the runner has one control flow and B2-05
/// is a registration change. The <c>done</c> document it produces is honest — <c>"thumbnails": 0</c>
/// is what a worker that ran no thumbnails should say, not a field to omit until someone fills it in.
/// </remarks>
internal sealed class NoJobOutputs : IJobOutputs
{
    /// <inheritdoc />
    public Task<int> PublishAsync(JobArtefacts artefacts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(artefacts);

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(0);
    }
}
