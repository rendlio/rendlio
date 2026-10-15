using Rendlio.Playground.Worker.Cli;

namespace Rendlio.Playground.Worker.Jobs;

/// <summary>
/// What one job came to: the FS-16 §5 step 4 exit-code mapping, as a value.
/// </summary>
/// <param name="Status">
/// <see cref="JobStatus.Done"/> or <see cref="JobStatus.Failed"/> — the <c>status</c> field of the
/// document step 6 writes.
/// </param>
/// <param name="Reason">
/// Which of the four failures this was, or <see langword="null"/> on <see cref="JobStatus.Done"/>.
/// </param>
/// <param name="ExitCode">
/// The CLI's exit code, as step 6's <c>done</c> document reports it
/// (<c>{ "status": "done", "exitCode": 1, ... }</c>).
/// </param>
/// <param name="Pages">The report's <c>pages.count</c>, or 0 when there was no usable report.</param>
internal sealed record JobOutcome(string Status, JobFailureReason? Reason, int ExitCode, int Pages)
{
    /// <summary>Whether the job succeeded — FS-16 §5 step 4's "proceed as <c>done</c>".</summary>
    internal bool IsDone => Reason is null;

    /// <summary>
    /// Whether this outcome is one FS-16 §5 step 4 pairs with an ops alert: exit 5, or the hard kill.
    /// </summary>
    /// <remarks>
    /// Read off the reason rather than the exit code so the hard kill — which has no exit code of its
    /// own — alerts by the same rule. <c>invalid_input</c>, <c>resource_limit</c> and <c>timeout</c>
    /// are things a submitted workbook can legitimately cause, so they are outcomes and not incidents;
    /// waking someone for a zip bomb would train them to ignore the pager.
    /// </remarks>
    internal bool NeedsOpsAlert => ReferenceEquals(Reason, JobFailureReason.InternalError);

    /// <summary>A job that produced a document and a report.</summary>
    /// <param name="exitCode">0, 1 or 2.</param>
    /// <param name="pages">The report's <c>pages.count</c>.</param>
    /// <returns>The outcome.</returns>
    internal static JobOutcome Done(int exitCode, int pages) =>
        new(JobStatus.Done, Reason: null, exitCode, pages);

    /// <summary>A job that failed.</summary>
    /// <param name="reason">Which failure.</param>
    /// <param name="exitCode">The exit code that produced it, for the log.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    internal static JobOutcome Failed(JobFailureReason reason, int exitCode)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return new JobOutcome(JobStatus.Failed, reason, exitCode, Pages: 0);
    }

    /// <summary>
    /// FS-16 §5 step 4, verbatim: "0/1/2 → proceed as <c>done</c> (report carries the status detail);
    /// 3 → <c>failed/invalid_input</c>; 4 → <c>failed/resource_limit</c> (or <c>failed/timeout</c>
    /// when the report says the limit was the timeout); 5 or hard kill → <c>failed/internal_error</c>
    /// + ops alert."
    /// </summary>
    /// <param name="result">What the child process did.</param>
    /// <param name="report">
    /// The report the child wrote, or <see langword="null"/> if it wrote none. Consulted for exactly
    /// two things: <c>pages.count</c> on the <c>done</c> path, and the <c>W8109</c> discriminator on
    /// the exit-4 path. FS-16 §5 step 4's parenthetical is "when the report says the limit was the
    /// timeout", so <b>no report means not the timeout</b> — the run falls to
    /// <c>failed/resource_limit</c>, which is the exit code's own meaning and the safer of the two to
    /// be wrong about (a job reported as a resource limit is retried by a human the same way; one
    /// reported as a timeout invites a "just raise the timeout" that would not have helped).
    /// </param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
    internal static JobOutcome FromCli(CliResult result, CompatReport? report)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.HardKilled)
        {
            return Failed(JobFailureReason.InternalError, result.ExitCode);
        }

        return result.ExitCode switch
        {
            ExitCodes.Clean or ExitCodes.Warnings or ExitCodes.UnsupportedContent =>
                Done(result.ExitCode, report?.Pages ?? 0),

            ExitCodes.InvalidInput => Failed(JobFailureReason.InvalidInput, result.ExitCode),

            ExitCodes.ResourceLimit when report?.SaysTimeout == true =>
                Failed(JobFailureReason.Timeout, result.ExitCode),

            ExitCodes.ResourceLimit => Failed(JobFailureReason.ResourceLimit, result.ExitCode),

            ExitCodes.InternalError => Failed(JobFailureReason.InternalError, result.ExitCode),

            // FS-10 §4 defines 0..5 and FS-10 §9 freezes the table, so this arm is unreachable
            // through the contract. It is not unreachable through the OS: a child that dies on a
            // signal reports 128+n on a shell, and a runtime that fails to start reports its own
            // code. Whatever it is, the worker does not know what happened — which is what
            // internal_error means, and it alerts.
            _ => Failed(JobFailureReason.InternalError, result.ExitCode),
        };
    }
}
