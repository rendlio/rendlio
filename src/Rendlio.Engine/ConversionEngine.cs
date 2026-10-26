using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// The FS-00 §3 pipeline, as one call the orchestrator makes: PARSE through EMIT, writing every
/// output document into <paramref name="outputs"/> and returning the envelope for a successful run.
/// </summary>
/// <param name="context">Everything the stages share — the request, the accumulator, the governor.</param>
/// <param name="outputs">
/// The scope every document is written through. The pipeline must <b>not</b> commit it: promoting
/// the whole set is <see cref="OutputProtocol"/>'s job, and that is what makes multi-document
/// output all-or-nothing (FS-12 §10).
/// </param>
/// <returns>
/// <see cref="ConversionContext.Envelope"/> with the facts only the run knows filled in — page
/// count, timings, formula facts. The caller-known part (engine identity, input identity, the
/// canonical options, the mode) is already set and must be carried through with <c>with</c> rather
/// than rebuilt, so a stage cannot quietly report a different input than the one it was given.
/// </returns>
/// <remarks>
/// A delegate and not an interface: there is exactly one implementation of the pipeline and it
/// lives in this project, so a type would add a name without adding a seam. It is a parameter of
/// <see cref="ConversionEngine.Convert"/> rather than a private method because the protocol around
/// it — governor, scope, report, all-or-nothing commit — is testable in full only when a test can
/// substitute the stages, and because that keeps <c>Rendlio.Cli</c> the thin shell FS-00 §4 calls
/// it: the CLI passes the pipeline through, it does not sequence stages.
/// </remarks>
public delegate ReportEnvelope ConversionPipeline(ConversionContext context, PartialOutputScope outputs);

/// <summary>
/// One conversion, as the orchestrator is asked for it: what the input is, which options are in
/// force, which limits apply, and whether this is a convert or a diagnose run.
/// </summary>
/// <remarks>
/// An <c>init</c>-property record with one required member, so a row can be added without breaking
/// a caller (FS-14 §7 rule 3). It carries no paths: FS-10 §7.1 keeps stream endpoints out of the
/// options echo, and the host — which owns argv, stdin buffering and the output naming — is what
/// turns a destination into a <see cref="PartialOutputScope.Write(string, Action{Stream})"/> call
/// inside the pipeline.
/// </remarks>
public sealed record ConversionRequest
{
    /// <summary>
    /// The input's identity for FS-09 §2: SHA-256 of the bytes, their length, and the file name or
    /// <see langword="null"/> for stdin.
    /// </summary>
    /// <remarks>
    /// Supplied rather than computed here, because who reads the bytes differs by host — a path, a
    /// pipe buffered to a guarded temp file, a caller's <see cref="Stream"/> — and hashing them
    /// twice to satisfy this record would double the cost of the largest input a run touches.
    /// </remarks>
    public required InputInfo Input { get; init; }

    /// <summary>The effective FS-10 §2 options. Every row at its default when omitted.</summary>
    public ConvertOptions Options { get; init; } = new();

    /// <summary>
    /// The FS-12 §5 limits registry for the run, after the environment overrides and any
    /// <c>--timeout</c> / <c>--max-memory</c> flag.
    /// </summary>
    /// <remarks>
    /// The §5 defaults when omitted, and never read from the process here:
    /// <see cref="ResourceLimits.FromProcessEnvironment"/> is the one boundary read, and it is the
    /// host's to make, so a conversion stays a pure function of what it was handed (FS-00 §3 R4).
    /// </remarks>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Defaults;

    /// <summary>Convert or diagnose (FS-09 §3). Diagnose writes no document.</summary>
    public ReportMode Mode { get; init; } = ReportMode.Convert;
}

/// <summary>
/// What the pipeline stages share for the length of one run.
/// </summary>
/// <param name="Request">The request, so a stage reads the options rather than being handed a copy.</param>
/// <param name="Envelope">
/// The report envelope as far as it is known before the run: engine identity, input identity, the
/// FS-10 §7.1 canonical options, the mode; zero pages, zero timings, no formula facts. The
/// pipeline returns this with those three filled in.
/// </param>
/// <param name="Report">
/// The FS-09 §6 accumulator, threaded through every stage — a deviation is recorded at the moment
/// of decision (FS-00 §3 R2), never scanned for afterwards.
/// </param>
/// <param name="Governor">
/// The run's FS-12 governor: the deadline, the memory cap, the checkpoint every stage calls, and
/// the linked cancellation token.
/// </param>
public sealed record ConversionContext(
    ConversionRequest Request,
    ReportEnvelope Envelope,
    ReportBuilder Report,
    ResourceGovernor Governor);

/// <summary>
/// The orchestrator's entry point (FS-00 §4): options in, a compat report and a promoted output set
/// out. It owns the protocol around the pipeline and nothing inside it — the FS-12 governor, the
/// FS-12 §9 host cancellation, the FS-12 §10 all-or-nothing write, and the FS-09 §2 report
/// envelope. The stages themselves are the <see cref="ConversionPipeline"/> it is given.
/// </summary>
/// <remarks>
/// Everything this type does could be written at a call site; the reason it is not is that each
/// piece has a way of being written wrongly that no test of the pipeline would catch. A governor
/// not disposed leaves a timer armed. A scope committed by the pipeline turns a multi-document run
/// back into a partial one. An envelope assembled per stage lets two of them disagree about the
/// input. A console handler that forgets
/// <see cref="ConsoleCancelEventArgs.Cancel"/> tears the process down mid-write. One entry point
/// makes each of those a single line that is asserted once.
/// </remarks>
public static class ConversionEngine
{
    /// <summary>
    /// Runs one conversion under the FS-12 §10 protocol.
    /// </summary>
    /// <param name="request">What to convert and with which options.</param>
    /// <param name="pipeline">The FS-00 §3 stages.</param>
    /// <param name="emitReport">
    /// Emits the sealed report. Called exactly once whatever the outcome (FS-12 §10.4) — use
    /// <see cref="OutputProtocol.WriteReportFile(string, CompatibilityReport)"/> for a
    /// <c>--report</c> path, or ignore the report when the host only wants the stderr summary.
    /// </param>
    /// <param name="hostToken">
    /// The host's cancellation, FS-12 §9. <see cref="ConvertFromConsole"/> supplies the console's;
    /// a library or sidecar caller supplies its own.
    /// </param>
    /// <returns>The outcome: the report, the promoted outputs, and any failure.</returns>
    /// <exception cref="ArgumentNullException">Any of the first three arguments is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The options carry a format or recalculation mode that is not a declared value.
    /// </exception>
    /// <remarks>
    /// <para>
    /// A failure inside <paramref name="pipeline"/> is not rethrown: the run's verdict is the
    /// report's, and the exception travels out on <see cref="ConversionOutcome.Failure"/>.
    /// <see cref="OutputProtocol"/>'s <c>Run</c> owns that classification.
    /// </para>
    /// <para>
    /// A failed run reports <see cref="Timings.Zero"/>. The envelope §10.4 falls back to is the one
    /// fixed before the body ran, so the only timings available to it are the ones nothing has
    /// measured yet; FS-09 §2 makes timings the one part of a report that varies between runs, and
    /// zero is the honest value for a run that got no further. A successful run reports what the
    /// pipeline measured.
    /// </para>
    /// </remarks>
    public static ConversionOutcome Convert(
        ConversionRequest request,
        ConversionPipeline pipeline,
        Action<CompatibilityReport> emitReport,
        CancellationToken hostToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(emitReport);

        // The host token and not the governor's own: FS-12 §6 step (a) reads them separately so a
        // run stopped by the host is W8111 and one stopped by the deadline is W8109.
        using ResourceGovernor governor = new(request.Limits, hostToken);

        var report = new ReportBuilder(EngineWarnings.Messages);

        ReportEnvelope envelope = new(
            RendlioBuild.Engine,
            request.Input,
            CanonicalOptions.From(request.Options, request.Limits),
            request.Mode,
            PageCount: 0,
            FormulaReport.None,
            Timings.Zero);

        var context = new ConversionContext(request, envelope, report, governor);

        return OutputProtocol.Run(
            report,
            envelope,
            outputs => pipeline(context, outputs),
            emitReport,
            governor);
    }

    /// <summary>
    /// Runs one conversion with the console's interrupt keys as the host cancellation — the CLI's
    /// shape of FS-12 §9.
    /// </summary>
    /// <param name="request">What to convert and with which options.</param>
    /// <param name="pipeline">The FS-00 §3 stages.</param>
    /// <param name="emitReport">Emits the sealed report; called exactly once (FS-12 §10.4).</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// One line, and it exists so that line has one home. Ctrl-C becomes a request to stop rather
    /// than a process exit: the run unwinds through the §10 protocol, its temp outputs are deleted,
    /// the report is written with <c>result.status = "resource-limit"</c> and the informational
    /// W8111, and the process ends with exit 4. Installing the handler anywhere else risks the one
    /// mistake <see cref="HostCancellation.ForConsoleInterrupt"/> exists to prevent — a handler
    /// that does not suppress the runtime's own teardown, which leaves a
    /// <see cref="PartialOutputScope.PartialSuffix"/> file on disk and no report at all.
    /// </remarks>
    public static ConversionOutcome ConvertFromConsole(
        ConversionRequest request,
        ConversionPipeline pipeline,
        Action<CompatibilityReport> emitReport)
    {
        using var cancellation = HostCancellation.ForConsoleInterrupt();
        return Convert(request, pipeline, emitReport, cancellation.Token);
    }
}
