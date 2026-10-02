using System.Globalization;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// What one run of the FS-12 §10 protocol produced: the report that was emitted, the outputs
/// that actually landed, and the exception behind a failure.
/// </summary>
/// <param name="Report">The sealed compat report — always present, on success and on failure alike (§10.4).</param>
/// <param name="Outputs">The destination paths promoted by the commit, in write order. Empty on any failure.</param>
/// <param name="Failure">
/// The exception that ended the run, or <see langword="null"/> when it succeeded. Kept so a
/// host can print the diagnostic FS-10 §4's exit-5 row promises; the run's verdict is already
/// in <see cref="Report"/>, so nothing about the failure is lost by not rethrowing.
/// </param>
public sealed record ConversionOutcome(
    CompatibilityReport Report,
    IReadOnlyList<string> Outputs,
    Exception? Failure)
{
    /// <summary>The run's verdict (FS-09 §4).</summary>
    public ReportStatus Status => Report.Result.Status;

    /// <summary>The process exit code for that verdict (FS-00 §8).</summary>
    public int ExitCode => Report.Result.ExitCode;
}

/// <summary>
/// The single top-level handler of FS-12 §10: it runs a conversion body inside a
/// <see cref="PartialOutputScope"/>, commits the whole output set or none of it, deletes every
/// temp file on any failure, and produces the compat report either way.
/// </summary>
/// <remarks>
/// This type owns the §10 discipline and nothing else. It knows nothing about parsing,
/// layout, emitters, flags or output naming — those belong to FS-10's convert path, which
/// supplies them as the body and keeps ownership of the report envelope and the report's
/// destination.
/// </remarks>
public static class OutputProtocol
{
    /// <summary>
    /// Runs <paramref name="convert"/> under the §10 protocol.
    /// </summary>
    /// <param name="builder">
    /// The run's accumulator. Its message table must know the FS-12 codes (compose
    /// <see cref="SecurityWarnings.Messages"/> in), because a failure is recorded as the W8xxx
    /// warning §10.4 requires.
    /// </param>
    /// <param name="envelope">
    /// What the caller knows before the run. Used verbatim — with
    /// <see cref="ReportEnvelope.Terminal"/> set and <see cref="ReportEnvelope.PageCount"/>
    /// forced to zero — when the body fails, so supply the timings a failed run should report.
    /// </param>
    /// <param name="convert">
    /// Writes every output document into the supplied scope and returns the envelope for a
    /// successful run (page count, timings, formula facts filled in). It must not commit the
    /// scope: promoting the set is this method's job, which is what makes multi-document output
    /// all-or-nothing.
    /// </param>
    /// <param name="emitReport">
    /// Emits the sealed report. Called exactly once, after the temp files have been cleaned up
    /// and whatever the outcome — that is §10.4. Use
    /// <see cref="WriteReportFile(string, CompatibilityReport)"/> for a <c>--report</c> path or
    /// <see cref="CompatibilityReportSerializer.Write(Stream, CompatibilityReport)"/> for a stream.
    /// </param>
    /// <param name="governor">
    /// The run's governor, or <see langword="null"/>. Threaded into the scope for the per-page
    /// checkpoint of FS-12 §6 item 4, and consulted to tell a timeout from a host cancellation.
    /// </param>
    /// <returns>The outcome, carrying the report, the promoted outputs and any failure.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than <paramref name="governor"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="builder"/>'s message table does not know the code a failure raised.
    /// </exception>
    /// <remarks>
    /// A failure inside <paramref name="convert"/> is classified, never rethrown: the run's
    /// verdict is the report's, and the exception travels out on
    /// <see cref="ConversionOutcome.Failure"/>. A failure inside
    /// <paramref name="emitReport"/> is the one thing this method does propagate — by then the
    /// documents are promoted and there is no second report to fall back on, so the caller has
    /// to hear about it.
    /// </remarks>
    public static ConversionOutcome Run(
        ReportBuilder builder,
        ReportEnvelope envelope,
        Func<PartialOutputScope, ReportEnvelope> convert,
        Action<CompatibilityReport> emitReport,
        ResourceGovernor? governor = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(convert);
        ArgumentNullException.ThrowIfNull(emitReport);

        ReportEnvelope sealedEnvelope = envelope;
        IReadOnlyList<string> outputs = [];
        GuardFault? fault = null;
        Exception? failure = null;

        // Disposal is §10.3's top-level finally: whatever leaves this block, no temp file
        // survives it unless the commit inside already renamed it away.
        using (PartialOutputScope scope = new(governor))
        {
            try
            {
                sealedEnvelope = convert(scope);
                scope.CommitAll();
                outputs = scope.FinalPaths;
            }
            catch (ContainerGuardException exception)
            {
                // The two defined refusals of FS-12 §5 — a quantitative breach (exit 4) and
                // structural hostility (exit 3). The fault already carries the code, its
                // arguments and the terminal condition, so neither is downgraded here.
                fault = exception.Fault;
                failure = exception;
            }
            catch (OperationCanceledException exception)
            {
                fault = CancellationFault(governor);
                failure = exception;
            }
            catch (Exception exception)
            {
                // FS-12 §10.3 puts "internal error" alongside limit and cancellation, and
                // FS-00 §10 requires a bug to surface as exit 5 rather than as an unhandled
                // crash with half a document on disk. This is that single handler: the
                // exception is not swallowed, it is carried out on the outcome for the
                // diagnostic FS-10 §4 promises.
                failure = exception;
            }
        }

        TerminalCondition terminal = failure is null
            ? TerminalCondition.None
            : fault?.Terminal ?? TerminalCondition.InternalError;

        fault?.Report(builder);

        // A failed run wrote no document, so it reports no pages — §10.3 leaves nothing behind
        // that a page count could describe.
        CompatibilityReport report = builder.Build(
            failure is null
                ? sealedEnvelope with { Terminal = terminal }
                : envelope with { Terminal = terminal, PageCount = 0 });

        emitReport(report);
        return new ConversionOutcome(report, outputs, failure);
    }

    /// <summary>
    /// Writes the compat report to a file under the same temp-then-rename discipline as the
    /// output documents (FS-12 §10.4), so a reader never sees a half-written report.
    /// </summary>
    /// <param name="reportPath">Where the report belongs. Its directory must exist.</param>
    /// <param name="report">The sealed report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="reportPath"/> is not a usable output path.</exception>
    /// <exception cref="IOException">The report could not be written or promoted.</exception>
    /// <remarks>
    /// Deliberately governor-free: the report is how a breached limit gets explained, so the
    /// limit that ended the run must not be able to refuse the explanation as well.
    /// </remarks>
    public static void WriteReportFile(string reportPath, CompatibilityReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        using PartialOutputScope scope = new();
        scope.Write(reportPath, stream => CompatibilityReportSerializer.Write(stream, report));
        scope.CommitAll();
    }

    private static GuardFault CancellationFault(ResourceGovernor? governor)
    {
        // FS-12 §8 item 3 cancels the governor's own token at the deadline so that code
        // between checkpoints still unwinds — which means an OperationCanceledException whose
        // real cause is the timeout, not the host. Naming that W8111 would contradict §8
        // item 2, so the deadline is consulted before the cause is named.
        if (governor is not null && governor.Elapsed >= governor.Limits.Timeout)
        {
            return new GuardFault(
                SecurityWarnings.TimeoutExceeded,
                WarningSeverity.Error,
                TerminalCondition.ResourceLimit,
                [FormatTimeoutSeconds(governor.Limits.Timeout)]);
        }

        return new GuardFault(
            SecurityWarnings.Cancelled,
            WarningSeverity.Info,
            TerminalCondition.ResourceLimit,
            []);
    }

    // Must read exactly as ResourceGovernor's own W8109 argument does: one code raised from two
    // places must not produce two messages. Pinned by OutputProtocolTests.
    private static string FormatTimeoutSeconds(TimeSpan timeout) =>
        timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
}
