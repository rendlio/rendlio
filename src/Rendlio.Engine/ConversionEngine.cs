using Rendlio.Ooxml;
using Rendlio.Render.Pdf;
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
    /// How many bytes <see cref="Entropy"/> must carry — FS-07 §8 item 2's document-id length.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Published because the host is who has to produce them and <c>Rendlio.Render.Pdf</c> is not on
    /// its reference list: <c>PdfDocMeta.DocumentIdLength</c> is the one definition, and this is
    /// where a caller of this record can read it. A host that sends a different count is refused
    /// rather than truncated, which would make a run's id a function of how much entropy it
    /// happened to send.
    /// </para>
    /// <para>
    /// <c>static readonly</c> and deliberately not <c>const</c>. A <c>const</c> is inlined into
    /// every consumer at compile time, so a host built against one version of this assembly and run
    /// against another would keep sending the old count — into the one branch this member exists to
    /// feed, which refuses rather than truncates. The value it forwards is not this project's to
    /// begin with, which is the case where an inlined copy is least defensible.
    /// </para>
    /// </remarks>
    public static readonly int EntropyLength = PdfDocMeta.DocumentIdLength;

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

    /// <summary>
    /// Whether a run that is stuck past its deadline may end the process (FS-12 §8 item 4). True for a
    /// command, which owns its process; false for the library (FS-14 §5), which runs inside another
    /// program.
    /// </summary>
    public bool MayEndProcess { get; init; } = true;

    /// <summary>
    /// The host's reading of the wall clock for this run, or <see langword="null"/> when it has not
    /// taken one. FS-07 §8.6's "real UTC timestamps" in a non-deterministic conversion.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Supplied, never sampled.</b> FS-00 §9 bans the clock outright under <c>src/Rendlio.*</c>
    /// and RENDLIO002 enforces it, so the one instant a non-deterministic PDF needs — the DocInfo
    /// and XMP <c>CreationDate</c>/<c>ModDate</c> — has to arrive as a value. The precedent is
    /// <see cref="ConvertOptions.ReferenceDate"/>, which FS-10 §7.1 resolves in the host for the same
    /// reason and by the same route: <c>CliHost.Process()</c> is the one place this binary reads a
    /// clock.
    /// </para>
    /// <para>
    /// <b><see langword="null"/> is "the host has not resolved one", not a default.</b> A
    /// <c>--deterministic</c> run never reads it — FS-07 §8 item 1 pins both dates to
    /// <c>PdfDates.DeterministicInstant</c> — so null is the ordinary shape there. A conversion that
    /// is <em>not</em> deterministic and finds it null is refused as a host defect rather than
    /// silently given the pinned instant, which would put a run that asked for real timestamps into
    /// a file claiming the year 2000.
    /// </para>
    /// </remarks>
    public DateTimeOffset? Now { get; init; }

    /// <summary>
    /// The 16 bytes FS-07 §8.6's "crypto-random DocumentId" is made of in a non-deterministic run,
    /// or <see langword="null"/> when the host has supplied none.
    /// </summary>
    /// <remarks>
    /// Here for exactly the reason <see cref="Now"/> is: FS-00 §9 bans a random source under
    /// <c>src/Rendlio.*</c> as flatly as it bans the clock, and
    /// <c>EngineDeterminismSourceTests</c> sweeps this project's sources for the platform's
    /// crypto-random type by name — a sweep this sentence therefore declines to spell it in, the
    /// scan being over plain text and unable to tell prose from a call.
    /// A <c>--deterministic</c> run derives its id from
    /// <c>SHA-256(inputBytes ‖ canonicalizedOptionsJson)</c> (FS-07 §8.2) and reads nothing here; a
    /// run that is not deterministic and finds it null is refused, because the alternative — a
    /// content-derived id in a file that did not ask for one — would make two runs of one input
    /// share a document id while claiming they were produced independently.
    /// </remarks>
    public ReadOnlyMemory<byte>? Entropy { get; init; }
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
    /// <see cref="OutputProtocol.WriteReportFile(string, CompatibilityReport, string?)"/> for a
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
            governor,
            request.MayEndProcess);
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
