using System.Runtime.ExceptionServices;
using Rendlio.Ir;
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
/// <param name="FailureCode">
/// The W-code this protocol classified <c>Failure</c> as — the entry of
/// <see cref="CompatibilityReport.Warnings"/> that ended the run — or <see langword="null"/>
/// when the run succeeded or ended in an internal error, which FS-12 §10.3 gives no code of its
/// own.
/// <para>
/// Published because the code is <em>not</em> recoverable from the exception. A §9 host
/// cancellation and a §8 deadline noticed between checkpoints both arrive as a plain
/// <see cref="OperationCanceledException"/>; which of W8111 and W8109 they are is decided here
/// and nowhere else. A host that re-derived the cause from the exception type would get it
/// right for <see cref="ContainerGuardException"/> and wrong for both of those.
/// </para>
/// </param>
public sealed record ConversionOutcome(
    CompatibilityReport Report,
    IReadOnlyList<string> Outputs,
    Exception? Failure,
    string? FailureCode)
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
    /// <see cref="WriteReportFile(string, CompatibilityReport, string?)"/> for a <c>--report</c> path or
    /// <see cref="CompatibilityReportSerializer.Write(Stream, CompatibilityReport)"/> for a stream.
    /// </param>
    /// <param name="governor">
    /// The run's governor, or <see langword="null"/>. Threaded into the scope for the per-page
    /// checkpoint of FS-12 §6 item 4, consulted to tell a timeout from a host cancellation, and —
    /// when supplied — the deadline the §8 item 4 watchdog backstop is armed against for the
    /// duration of the body.
    /// </param>
    /// <param name="mayEndProcess">
    /// Whether that backstop may end the process. A command owns its process; a caller of the library
    /// (FS-14 §5) does not, so its run has the deadline and no backstop.
    /// </param>
    /// <returns>The outcome, carrying the report, the promoted outputs and any failure.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than <paramref name="governor"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="builder"/>'s message table does not know the code a failure raised — raised
    /// <em>after</em> the report has been emitted, so §10.4 still holds (see remarks).
    /// </exception>
    /// <exception cref="FormatException">
    /// The table's template for that code disagrees with the fault's arguments. Same timing as
    /// above.
    /// </exception>
    /// <remarks>
    /// <para>A failure inside <paramref name="convert"/> is classified, never rethrown: the run's
    /// verdict is the report's, and the exception travels out on
    /// <see cref="ConversionOutcome.Failure"/>.</para>
    /// <para>Two things do propagate. A failure inside <paramref name="emitReport"/>, because by
    /// then the documents are promoted and there is no second report to fall back on. And a
    /// message table that cannot spell the failure's W-code — but only once the report has been
    /// written, so the destination carries the <c>resource-limit</c> verdict and the exit code
    /// §10.4 requires even though the warning entry is missing. Composing
    /// <see cref="SecurityWarnings.Messages"/> into <paramref name="builder"/> is what avoids
    /// that; nothing here can check it, because <see cref="ReportBuilder"/> does not publish its
    /// table.</para>
    /// <para>A body that never comes back at all — a native call stuck past the deadline — is
    /// neither of those cases and cannot be handled from here, because "here" is the thread that
    /// is stuck. That is FS-12 §8 item 4, and it is why a governor arms
    /// <see cref="ConversionWatchdog"/> around the body: the same temp-file deletion, the same
    /// <c>resource-limit</c> report, and then the process ends with exit 4 instead of hanging.</para>
    /// </remarks>
    public static ConversionOutcome Run(
        ReportBuilder builder,
        ReportEnvelope envelope,
        Func<PartialOutputScope, ReportEnvelope> convert,
        Action<CompatibilityReport> emitReport,
        ResourceGovernor? governor = null,
        bool mayEndProcess = true) =>
        Run(builder, envelope, convert, emitReport, governor, mayEndProcess ? EndProcess : null);

    // The §8 item 4 backstop ends the process, which no test can let it do for real. The
    // termination is therefore a parameter of exactly one internal overload rather than of the
    // public surface: a host has no business replacing it, and a test has to. The scope is one for
    // the same reason: a test has to stand between two of its renames.
    internal static ConversionOutcome Run(
        ReportBuilder builder,
        ReportEnvelope envelope,
        Func<PartialOutputScope, ReportEnvelope> convert,
        Action<CompatibilityReport> emitReport,
        ResourceGovernor? governor,
        Action<int>? terminate,
        Func<PartialOutputScope>? open = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(convert);
        ArgumentNullException.ThrowIfNull(emitReport);

        ReportEnvelope sealedEnvelope = envelope;
        IReadOnlyList<string> outputs = [];
        GuardFault? fault = null;
        Exception? failure = null;
        bool refused = false;

        // Disposal is §10.3's top-level finally: whatever leaves this block, no temp file
        // survives it unless the commit inside already renamed it away.
        open ??= () => new PartialOutputScope(governor);
        using (PartialOutputScope scope = open())
        {
            // Armed inside the scope and disarmed before it, or as soon as the commit is about to
            // rename the first file: from there on, ending the run would lose more than it saves (§8
            // item 5). Nothing is armed without a governor: no governor means no deadline, and a
            // backstop with nothing to back stops nothing. Nor for a host that lends its process.
            using ConversionWatchdog? watchdog =
                ArmBackstop(scope, builder, envelope, emitReport, governor, terminate);

            try
            {
                sealedEnvelope = convert(scope);
                scope.Promote(watchdog is null ? null : watchdog.Dispose);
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
            catch (ConversionRefusedException exception)
            {
                // FS-10 §4's exit-3 row: the run the caller asked for cannot be made — a --sheets
                // name the workbook has not got, a page selection past the end, a workbook that
                // paginates to nothing, a --png-pattern this document cannot be named by. None
                // carries a W-code and none may invent one (FS-00 §15 rule 2), so unlike the two
                // handlers around it this one records no GuardFault: the sentence and the remedy are
                // on the exception, and what the report needs is the terminal condition alone.
                //
                // Classified rather than left to the blanket handler below, because "internal
                // error" would give the report `result.exitCode` 5 for a run the host answers with
                // 3 — and FS-09 §2 makes those one value.
                refused = true;
                failure = exception;
            }
            catch (OperationCanceledException exception)
            {
                fault = CancellationFault(governor);
                failure = exception;
            }
            catch (Exception exception)
                when (scope.RefusedWrite is { } refusal && ReferenceEquals(refusal.Cause, exception))
            {
                // FS-12 §10's "an output that cannot be written": the place is the caller's to
                // change, so this is a refusal like the one above and not the bug below.
                refused = true;
                failure = new OutputNotWritableException(refusal.Path, exception, refusal.Replaced);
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

        TerminalCondition terminal = (failure, refused) switch
        {
            (null, _) => TerminalCondition.None,
            (_, true) => (failure as ConversionRefusedException)?.Terminal ?? TerminalCondition.InvalidInput,
            _ => fault?.Terminal ?? TerminalCondition.InternalError,
        };

        // §10.4 is unconditional, so recording the W-code must not be able to cost the report.
        // ReportBuilder.Warn formats through the caller's composed table and throws when that
        // table cannot spell the code (ArgumentException) or disagrees with its arguments
        // (FormatException) — a host defect either way, and one that would otherwise escape
        // here, before the report was built, leaving exactly the empty destination §10.4 exists
        // to prevent. Warn formats before it mutates, so the builder is untouched and the report
        // below is a clean one, minus this entry.
        Exception? unreportableFault = null;
        try
        {
            fault?.Report(builder);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            unreportableFault = exception;
        }

        // A failed run wrote no document, so it reports no pages — §10.3 leaves nothing behind
        // that a page count could describe.
        //
        // Its timings are the pre-run envelope's zeroes, EXCEPT where the refusal itself carries
        // what the run measured before taking it. FS-10 §2's zero-selection refusal is the one that
        // does: it is taken after LAYOUT, so `parseMs` and `layoutMs` are facts about the run and
        // zeroes there would be a report claiming a pagination took no time. Read off the refusal
        // rather than measured here, because this method has no governor of its own and the
        // pipeline is where the stage boundaries are.
        CompatibilityReport report = builder.Build(
            failure is null
                ? sealedEnvelope with { Terminal = terminal }
                : envelope with
                {
                    Terminal = terminal,
                    PageCount = 0,
                    Timings = (failure as ConversionRefusedException)?.Measured ?? envelope.Timings,
                    Formulas = (failure as ConversionRefusedException)?.Formulas ?? envelope.Formulas,
                });

        emitReport(report);

        // Emitted first, raised second: the report on disk still carries the verdict and the
        // exit code (they come from the envelope's terminal condition, not from the warning),
        // and the missing entry is a defect the host has to hear about rather than a silence it
        // gets to keep. Rethrown through ExceptionDispatchInfo so the original stack survives.
        if (unreportableFault is not null)
        {
            ExceptionDispatchInfo.Capture(unreportableFault).Throw();
        }

        return new ConversionOutcome(report, outputs, failure, fault?.Code);
    }

    /// <summary>
    /// Writes the compat report to a file under the same temp-then-rename discipline as the
    /// output documents (FS-12 §10.4), so a reader never sees a half-written report.
    /// </summary>
    /// <param name="reportPath">Where the report belongs. Its directory must exist.</param>
    /// <param name="report">The sealed report.</param>
    /// <param name="input">
    /// The workbook the run read, which the report may not replace (FS-10 §2, "A run never writes over
    /// its input"), or null when it was not a file.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="reportPath"/> is not a usable output path.</exception>
    /// <exception cref="ReservedOutputPathException"><paramref name="reportPath"/> is the workbook.</exception>
    /// <exception cref="IOException">The report could not be written or promoted.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// A leftover temp report could not be deleted, or the report path could not be written or
    /// replaced even after §10's retry — another process holds it open, it is read-only, or it is
    /// a directory.
    /// </exception>
    /// <remarks>
    /// Deliberately governor-free: the report is how a breached limit gets explained, so the
    /// limit that ended the run must not be able to refuse the explanation as well.
    /// </remarks>
    public static void WriteReportFile(string reportPath, CompatibilityReport report, string? input = null)
    {
        ArgumentNullException.ThrowIfNull(report);

        using PartialOutputScope scope = new();
        if (input is not null)
        {
            scope.Reserve(input, PartialOutputScope.InputWorkbook);
        }

        scope.Write(reportPath, stream => CompatibilityReportSerializer.Write(stream, report));
        scope.CommitAll();
    }

    /// <summary>
    /// Writes the canonical layout IR to a file under the same temp-then-rename discipline as the
    /// output documents (FS-12 §10.4), so a reader never sees a half-written one — FS-10 §2's
    /// <c>--emit-ir</c>, whose form FS-08 §8 fixes.
    /// </summary>
    /// <param name="irPath">Where the IR belongs. Its directory must exist.</param>
    /// <param name="document">The display list this run produced.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="irPath"/> is not a usable output path.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document fails an FS-08 §7 check. FS-08 §7 is explicit that a validation finding is not
    /// a warning code and not something a user can act on: an invalid IR document is an engine bug,
    /// exit 5. So it is raised rather than reported, and every finding is in the message — §7 asks
    /// the validator for all of them at once so one run tells a producer everything that is wrong.
    /// </exception>
    /// <exception cref="IrFormatException">
    /// A coordinate is not finite, or the document carries an op outside IR 1.0 — the two failures
    /// the canonical serializer refuses before <see cref="IrValidator"/> is reached.
    /// </exception>
    /// <exception cref="IOException">The IR could not be written or promoted.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// A leftover temp file could not be deleted, or the path could not be written or replaced even
    /// after §10's retry.
    /// </exception>
    /// <remarks>
    /// <para>
    /// Beside <see cref="WriteReportFile(string, CompatibilityReport, string?)"/> and for the same reasons:
    /// FS-10 §7.1 class 2 makes <c>--report</c> and <c>--emit-ir</c> one class — diagnostic
    /// destinations, additional artifacts of a run rather than inputs to it — and both want §10.4's
    /// write discipline without the governor. Governor-free like its sibling: an IR dump is a
    /// diagnostic, and a run already refused by a limit must still be able to explain itself.
    /// </para>
    /// <para>
    /// The serializer is <see cref="IrJson"/> and there is deliberately no second one — FS-08 §6
    /// makes it "the ONLY serializer used by tests, the CLI <c>--emit-ir</c> flag, and the
    /// harness", which is what makes a golden-file diff mean anything. Validation runs
    /// <em>before</em> the write, so a document that fails §7 leaves no file at all rather than one
    /// a reader would take for canonical.
    /// </para>
    /// </remarks>
    public static void WriteIrFile(string irPath, DocumentIr document)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Validated before it is serialized, and not the other way round: a document with a
        // non-finite coordinate fails both, and the validator's answer is the better one — FS-08 §7
        // returns every finding it can see, each with a JSON path, "so one run tells a producer
        // everything that is wrong", where the serializer stops at the first.
        IrValidationResult validation = IrValidator.Validate(document);
        if (!validation.IsValid)
        {
            // The code as well as the path and the message. IrValidationError.ToString() renders
            // `path: message` for a log line, and FS-08 §7's table is keyed by code — a producer
            // reads the code to find the row it broke.
            throw new InvalidOperationException(
                "the layout IR fails FS-08 §7: "
                + string.Join(
                    "; ",
                    validation.Errors.Select(static error => $"{error.Code} at {error}")));
        }

        byte[] canonical = IrJson.WriteUtf8(document);

        using PartialOutputScope scope = new();
        scope.Write(irPath, stream => stream.Write(canonical));
        scope.CommitAll();
    }

    private static ConversionWatchdog? ArmBackstop(
        PartialOutputScope scope,
        ReportBuilder builder,
        ReportEnvelope envelope,
        Action<CompatibilityReport> emitReport,
        ResourceGovernor? governor,
        Action<int>? terminate)
    {
        if (governor is not ResourceGovernor deadline || terminate is null)
        {
            return null;
        }

        return ConversionWatchdog.Arm(
            deadline,
            () => Backstop(scope, builder, envelope, emitReport, deadline, terminate));
    }

    /// <summary>
    /// FS-12 §8 item 4, in the order it lists it: delete the temp outputs, write the compat
    /// report if its destination is still writable, end the process with exit 4.
    /// </summary>
    /// <remarks>
    /// <para>Runs on the watchdog's thread while the pipeline thread is stuck, so every step is
    /// best-effort and none of them may throw. <see cref="PartialOutputScope"/> says outright that
    /// it is not thread-safe, and the stuck thread was in the middle of using it;
    /// <see cref="ReportBuilder"/> is safe (it locks), but the report's <em>destination</em> can be
    /// a stream that is already closed, which is the "if the report stream is still writable" §8
    /// item 4 allows for.</para>
    /// <para>The W8109 entry and the report are isolated <em>separately</em>, which is the same
    /// asymmetry §10.4's implementation note draws for the cooperative path: a host whose message
    /// table cannot spell the code loses the warning entry and nothing else, because the
    /// <c>resource-limit</c> verdict and the exit code come from the terminal condition rather than
    /// from the warning. Isolating the pair together would let a table defect — which is not the
    /// one excuse §8 item 4 grants — leave the destination with nothing to read at all, and
    /// §10.4 is unconditional.</para>
    /// <para>What must not be best-effort is the exit: a backstop that let a failure stop it from
    /// terminating would leave exactly the hung process it exists to end, so every step before it
    /// is isolated from it and from the others.</para>
    /// </remarks>
    private static void Backstop(
        PartialOutputScope scope,
        ReportBuilder builder,
        ReportEnvelope envelope,
        Action<CompatibilityReport> emitReport,
        ResourceGovernor governor,
        Action<int> terminate)
    {
        // Temp files first: the process is about to stop, and a truncated document left on disk is
        // the one outcome §10 forbids outright. A report nobody reads is a smaller loss.
        //
        // Not instant, and deliberately so: disposal retries a refused delete on
        // TransientLockRetry's schedule — at most TransientLockRetry.DefaultTotalDelay per file —
        // because §10.3 promises no leftover rather than usually no leftover. The grace period is
        // already spent by the time this runs, so that wait lands on top of it and delays the
        // report and the exit behind it. PartialOutputScope.Dispose carries the same note from the
        // other side and files the question of a run-wide budget under FS-12 OPEN-10; §8 item 4
        // bounds the wait *before* the backstop, not the cleanup inside it.
        Isolate(scope.Dispose);

        // The same W8109 the cooperative path reports, from the same single spelling: a run killed
        // by the backstop and a run that noticed its own deadline are the same failure, so §10.4's
        // entry has to read the same either way. Warn formats before it mutates, so a table that
        // cannot spell the code leaves the builder untouched and the report below is a clean one,
        // minus this entry. Where Run re-raises that defect once the report is written, the
        // backstop absorbs it: there is nobody above a timer thread to hear it, and the process is
        // about to end.
        Isolate(() => ResourceLimitException.Timeout(governor.Limits.Timeout).Fault.Report(builder));

        // Isolated on its own so the entry above cannot cost the report. A failed run wrote no
        // document, so it reports no pages (§10.3).
        Isolate(() => emitReport(builder.Build(envelope with
        {
            Terminal = TerminalCondition.ResourceLimit,
            PageCount = 0,
        })));

        terminate(ReportStatus.ResourceLimit.ToExitCode());
    }

    // Deliberately blanket. Every caller is a step of the backstop above, where the alternative to
    // absorbing a failure is an unhandled exception on a timer thread and a process that never
    // exits — and the run's verdict is already decided by the deadline, so there is nothing left
    // for a handler further up to do with the exception even if one could see it.
    private static void Isolate(Action step)
    {
        try
        {
            step();
        }
        catch (Exception)
        {
            // See above: the exit is what matters, and it happens either way.
        }
    }

    private static void EndProcess(int exitCode) => Environment.Exit(exitCode);

    private static GuardFault CancellationFault(ResourceGovernor? governor)
    {
        // FS-12 §8 item 3 cancels the governor's own token at the deadline so that code
        // between checkpoints still unwinds — which means an OperationCanceledException whose
        // real cause is the timeout, not the host. Naming that W8111 would contradict §8
        // item 2, so the deadline is consulted before the cause is named.
        //
        // The fault comes from ResourceLimitException.Timeout rather than being assembled here:
        // that factory is the single place W8109's code, severity, terminal condition and
        // seconds argument are decided, and it is what ResourceGovernor.Checkpoint throws. Two
        // assembly sites could drift; one cannot. Building the exception to read its Fault is
        // the cost, and it is paid once per failed run.
        if (governor is not null && governor.Elapsed >= governor.Limits.Timeout)
        {
            return ResourceLimitException.Timeout(governor.Limits.Timeout).Fault;
        }

        return new GuardFault(
            SecurityWarnings.Cancelled,
            WarningSeverity.Info,
            TerminalCondition.ResourceLimit,
            []);
    }
}
