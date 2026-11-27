namespace Rendlio.Report;

/// <summary>
/// The status → exit-code ladder of FS-09 §4, and nothing else. Kept as one small pure
/// function because it is the single place that decides what a run "was": the CLI, the API
/// and the playground all read the same verdict rather than each inferring one.
/// </summary>
/// <remarks>
/// §4 carries one severity rule, and it is a floor rather than a filter: `warn` and `error`
/// warnings move the verdict, `info` warnings do not. The distinction is the whole of how a
/// faithful conversion of an ordinary workbook can exit 0 — every real file carries facts
/// worth printing (a font substitution, a built-in number format's canonical code) whose
/// rendering is faithful, and a ladder blind to severity charges each of them an exit 1 that
/// no deviation earned. The floor is not an exemption any module grants itself: it is one
/// sentence in §4, and a module wanting its `warn` ignored has to argue for `info` instead.
/// </remarks>
public static class ReportStatusLadder
{
    /// <summary>
    /// Resolves the run's status. Evaluated strictly in the FS-09 §4 order: internal bug,
    /// resource limit, invalid input, unsupported content, warnings-or-approximated, success.
    /// </summary>
    /// <param name="terminal">A terminal condition observed by the pipeline, if any.</param>
    /// <param name="hasUnsupported">True when any feature occurrence was recorded as unsupported.</param>
    /// <param name="hasApproximated">True when any feature occurrence was recorded as approximated.</param>
    /// <param name="hasBlockingWarnings">
    /// True when any warning of severity <see cref="WarningSeverity.Warn"/> or
    /// <see cref="WarningSeverity.Error"/> was recorded. §4's severity floor: an
    /// <see cref="WarningSeverity.Info"/> warning is a fact about the run and never moves the
    /// verdict, so a report carrying nothing but `info` entries still resolves to
    /// <see cref="ReportStatus.Success"/>.
    /// </param>
    /// <returns>The status for the run.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="terminal"/> is not a declared value.</exception>
    public static ReportStatus Resolve(
        TerminalCondition terminal,
        bool hasUnsupported,
        bool hasApproximated,
        bool hasBlockingWarnings)
    {
        switch (terminal)
        {
            case TerminalCondition.InternalError:
                return ReportStatus.Error;
            case TerminalCondition.ResourceLimit:
                return ReportStatus.ResourceLimit;
            case TerminalCondition.InvalidInput:
                return ReportStatus.InvalidInput;
            case TerminalCondition.None:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(terminal), terminal, null);
        }

        if (hasUnsupported)
        {
            return ReportStatus.UnsupportedContent;
        }

        return hasBlockingWarnings || hasApproximated ? ReportStatus.Warnings : ReportStatus.Success;
    }

    /// <summary>The process exit code for a status (FS-00 §8, FS-10 §4).</summary>
    /// <param name="status">The status to map.</param>
    /// <returns>0 clean, 1 warnings, 2 unsupported content, 3 invalid input, 4 resource limit, 5 internal error.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="status"/> is not a declared value.</exception>
    public static int ToExitCode(this ReportStatus status) => status switch
    {
        ReportStatus.Success => 0,
        ReportStatus.Warnings => 1,
        ReportStatus.UnsupportedContent => 2,
        ReportStatus.InvalidInput => 3,
        ReportStatus.ResourceLimit => 4,
        ReportStatus.Error => 5,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
