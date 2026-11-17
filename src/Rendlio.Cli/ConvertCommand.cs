using System.Security.Cryptography;
using Rendlio.Engine;
using Rendlio.Licensing;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// What one <c>convert</c> invocation came to: the process exit code, and the report the run
/// produced when a run was started at all.
/// </summary>
/// <param name="ExitCode">The FS-09 §4 exit code.</param>
/// <param name="Report">
/// The sealed report, or <see langword="null"/> when the invocation was refused before a
/// conversion began — a usage error, or a build that cannot serve the command. A refusal is not a
/// conversion, and FS-09 §1 gives a report to conversions.
/// </param>
internal sealed record ConvertOutcome(int ExitCode, CompatibilityReport? Report);

/// <summary>
/// <c>rendlio sheets convert</c> (FS-10 §2), as far as this build can take it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this build does.</b> It resolves the run's FS-12 §5 limits, stages a piped input,
/// establishes the input's FS-09 §2 identity, and runs the FS-12 §10 output protocol over an
/// <b>input-acceptance</b> body: the guarded container walk (FS-12 §3.1) and the workbook part
/// (FS-01 §4.1). That is enough to answer two rows of the FS-10 §4 exit-code table for real —
/// <b>exit 3</b> when the input is not a workbook this engine accepts, and <b>exit 4</b> when a
/// resource limit trips — and the code it returns is the report's own
/// <see cref="ConversionResult.ExitCode"/> rather than a literal typed here.
/// </para>
/// <para>
/// <b>FS-10 §2's <c>-</c>, on both sides.</b> As the input it is served in full:
/// <see cref="StdinStaging"/> buffers the pipe into the guarded temp file §2 calls for, under this
/// run's <c>RENDLIO_MAX_FILE_SIZE</c>, and the container walk reads the staged stream. The FS-09
/// §2 identity of such a run carries no <c>fileName</c> — §2's one deliberate omission — and the
/// staging file is deleted however the run ends. As the output it is admitted and validated and
/// nothing is written to it, for the reason the paragraph below gives: FS-12 §10.5's
/// <c>PartialOutputScope.WriteBuffered</c> is the primitive that will carry the document, and this
/// build has no document. What FS-10 §1 asks of it meanwhile — that stdout stay byte-silent — is a
/// property of the whole process rather than of this file, and <c>StreamDisciplineTests</c> holds
/// it over every project under <c>src/</c>.
/// </para>
/// <para>
/// <b>What it does not do, and why it still refuses.</b> Both FS-00 §3 stages after the workbook
/// model now exist — <c>Rendlio.Layout.LayoutEngine</c> implements <c>ILayoutEngine</c> (RE-616)
/// and <c>Rendlio.Render.Pdf.PdfSharpEmitter</c> implements FS-07 §1's <c>IPdfEmitter</c>
/// (RE-689) — and they still cannot be composed here, because the carrier between them has no
/// producer. FS-06 §11.1 subsets "over the union of gids used in the whole document" and
/// <c>Rendlio.Text.GlyphUsage</c> is the accumulator of that union, fed at shaping time by
/// <c>Add(ShapedCell)</c> / <c>Add(ShapedLine)</c>. Layout is what shapes — <c>CellContentLayout</c>
/// through <c>TextShaper.ShapeCell</c>, <c>HeaderFooterComposer</c> through <c>TextShaper.Shape</c>
/// — and it keeps neither: FS-03 §13's <c>LayoutResult</c> is <c>(DocumentIr, PageMaps)</c> and
/// carries no usage, so nothing outside <c>Rendlio.Text</c> can reach <c>FontSubsetter</c> and no
/// <c>PdfFontPayload</c> can be built for a laid-out document. <c>IrPlayback.Play</c> refuses a
/// document whose declared font has no payload, and every workbook with text declares one. So an
/// input this engine accepts still produces no document, and the
/// invocation is refused with FS-10 §2's own wording for a surface a build does not carry — the
/// <c>--recalculate strict-v1</c> row's "not available in this build", exit 3. <b>No report is emitted on that branch</b>, deliberately: FS-10 §4's
/// scripting contract is that exit ≤ 2 means the document exists, and a report claiming
/// <c>success</c> for a run that wrote nothing would be the one lie the whole report exists to
/// prevent. A refusal is not a conversion, so there is nothing for it to disagree with.
/// </para>
/// <para>
/// <b>Which options this build honours.</b> Three groups, reaching the run three ways. The two
/// FS-10 §2 rows that are also FS-12 §5 limits — <c>--timeout</c> and <c>--max-memory</c>, with
/// the <c>RENDLIO_*</c> variables behind them — are resolved here, because they are the only rows
/// that can change the answer to "is this an input this engine accepts", and because FS-12 §5's
/// precedence has one implementation: the registry the environment produced, then the flag over
/// it. The format and selection rows, the font, culture and recalculation rows and
/// <c>--deterministic</c> are read by <see cref="ConvertOptionsReader"/> before this method is
/// reached, refused there when the value is one §2 does not admit, and carried in on
/// <see cref="ConversionRequest.Options"/> so the FS-10 §7.1 echo a terminal run seals is this
/// run's own. <c>--sheets</c> needs both halves: its value comes off argv, and whether a name is
/// <em>known</em> is a question about the workbook, so it is asked below. The two diagnostic
/// destinations — <c>--report</c> and <c>--emit-ir</c> — are checked here and are deliberately not
/// options at all: FS-10 §7.1 class 2 keeps them out of the echo, because they are additional
/// artifacts of a run rather than inputs to it.
/// </para>
/// <para>
/// <b>What a run of this build can still not produce.</b> <c>--emit-ir</c>'s destination is
/// validated and never written to, because the display list FS-08 §8 would serialize is LAYOUT's
/// and LAYOUT does not exist; <see cref="IrDestination"/> is the writer, waiting for the front
/// that will have a <c>DocumentIr</c> to give it. <c>--report</c> <em>is</em> written, for the
/// runs whose verdict claims no document — see <see cref="Publish"/>, which carries the rule and
/// FS-10 §4's reason for it. <c>--license</c> reaches the run a third way: FS-10
/// §7.1 excludes its path outright and FS-15 §12 admits only the derived
/// <see cref="ConvertOptions.LicenseMode"/>, so <c>RendlioCli</c> resolves the licence and hands
/// this method both the mode and the outcome — and <see cref="DiagnoseCommand"/> resolves its own,
/// so the two commands do not disagree about a form whose point (§7.1) is that two reports are
/// diffable.
/// </para>
/// <para>
/// <b>The licence's own warnings are recorded inside the run.</b> FS-15 §12 puts W9001 in the
/// report of a watermarked conversion — with severity <c>warn</c>, so such a run "exits 1 at best,
/// never 0" — and FS-15 §5 emits it once per conversion. So the outcome is played into the run's
/// accumulator at the head of the body below rather than at the call site: a report is a property
/// of a run, and there is no run until <see cref="ConversionEngine"/> has made one.
/// </para>
/// </remarks>
internal static class ConvertCommand
{
    /// <summary>Runs the command against an already-parsed command line.</summary>
    /// <param name="diagnostics">Where every human line goes (FS-10 §1: stderr).</param>
    /// <param name="commandLine">The parse, with the grammar's own requirements already checked.</param>
    /// <param name="options">
    /// The run's effective FS-10 §2 options as <see cref="ConvertOptionsReader"/> read them — every
    /// value already one §2 admits.
    /// </param>
    /// <param name="host">
    /// What the run reads from outside its arguments. The FS-12 §5 registry is resolved through its
    /// environment lookup rather than through <see cref="ResourceLimits.FromProcessEnvironment"/>,
    /// for the reason <see cref="CliHost"/> gives and <c>diagnose</c> already applies: a test that
    /// set <c>RENDLIO_MAX_MEMORY</c> in the process would be setting it for every other test in the
    /// assembly, so the one precedence rule this command has to demonstrate — flag beats variable
    /// beats default — could not be asserted without deciding another suite's exit codes.
    /// </param>
    /// <param name="license">
    /// What FS-15 §5 concluded for this run, as <see cref="LicenseGate"/> resolved it. Never
    /// <see cref="LicenseOutcomeKind.Invalid"/>: §12 attempts no conversion under one, so the
    /// invocation was refused before this method was reached.
    /// </param>
    /// <returns>The outcome.</returns>
    internal static ConvertOutcome Run(
        TextWriter diagnostics,
        ParsedCommandLine commandLine,
        ConvertOptions options,
        LicenseOutcome license,
        CliHost host)
    {
        // Read here rather than beside its validation below, because every refusal in this method
        // has to be able to say whether the report the user asked for was written. A pure argv
        // read; the destination is validated where it is used (see below), which is still ahead of
        // the input being opened.
        string? reportPath = commandLine.ValueOf(CliGrammar.ReportOption);

        if (options.Recalculate == RecalcMode.StrictV1)
        {
            // FS-10 §2's own row for this mode: "`strict-v1` before M4/gate → exit 3 'not available
            // in this build'", which FS-11 §3.8 restates with the milestone named. Refused here
            // rather than at the reader because the wording is this file's — nothing the user typed
            // is malformed, so it is not a usage error and the usage block is not the remedy — and
            // ahead of everything below because it is true of the option whatever the input is.
            //
            // FS-10 §4's exit-2 row is the reason the refusal produces no document and no report:
            // "a `--recalculate=strict-v1` refusal produces no document", the one stated exception
            // to the scripting contract that exit ≤ 2 means the document exists.
            return Refused(NotInThisBuild(
                diagnostics,
                $"'{CliGrammar.RecalculateOption}={RecalcMode.StrictV1.ToToken()}'",
                "The strict-v1 recalculation engine is milestone M4's, and no document is written "
                + "for a run that asked for it. Cached values render with "
                + $"'{CliGrammar.RecalculateOption}={RecalcMode.Off.ToToken()}', which is the default.",
                reportPath));
        }

        string input = commandLine.Arguments[0];
        bool piped = string.Equals(input, CliGrammar.StreamToken, StringComparison.Ordinal);

        // FS-10 §2's two diagnostic destinations, before anything ambient is read and long before
        // the input is opened. Both are checked here rather than discovered at the end of the run
        // for the reason ReportDestination.Refuse states: the report is emitted last (FS-12 §10.4)
        // and the IR does not exist until LAYOUT has run, so a destination that was never going to
        // work would otherwise throw away a verdict, or a display list, the run had already
        // produced. A path that does not resolve is wrong whatever the input turns out to be.
        if (reportPath is not null && ReportDestination.Refuse(reportPath) is { } badReport)
        {
            return Refused(Refuse(diagnostics, badReport.Message, Remedy.Destination));
        }

        string? irPath = commandLine.ValueOf(CliGrammar.EmitIrOption);
        if (irPath is not null && IrDestination.Refuse(irPath) is { } badIr)
        {
            return Refused(Refuse(diagnostics, badIr.Message, Remedy.Destination));
        }

        ResourceLimits limits;
        try
        {
            // FS-10 §7's precedence, left to right: the FS-12 §5 defaults, then the RENDLIO_*
            // variables, then the two flags §2 gives those rows. The variables arrive through the
            // host, which is the one place FS-00 §3 R4 lets ambient state be read.
            limits = host.Limits()
                .WithMaxMemoryFlag(commandLine.ValueOf(ResourceLimits.MaxMemoryFlag))
                .WithTimeoutFlag(commandLine.ValueOf(ResourceLimits.TimeoutFlag));
        }
        catch (LimitOverrideException exception)
        {
            // FS-12 §5 makes a limit that cannot be read a usage error, never a run that quietly
            // proceeds without the cap that was asked for.
            return Refused(Refuse(diagnostics, exception.Message, Remedy.Override));
        }

        // FS-12 §10.3's top-level `finally`, for the one file the output protocol does not own: the
        // guarded temp file FS-10 §2 stages a piped input into. It has to outlive the run — the
        // container walk seeks over it (FS-12 §3.1 step 6) — and it has to be gone however the run
        // ends, including the exit-4 breach that is the reason it is capped at all.
        StdinStaging? staging = null;
        try
        {
            InputInfo identity;
            try
            {
                // Ordered after the limits above, and it must be: FS-10 §2 stages the piped bytes
                // "under the FS-12 limits", so the ceiling the buffering respects is this run's
                // resolved RENDLIO_MAX_FILE_SIZE rather than the registry's default.
                if (piped)
                {
                    staging = StdinStaging.Capture(
                        host.StandardInput(),
                        host.StdinStagingPath,
                        limits.MaxFileSizeBytes);
                    identity = staging.Identity;
                }
                else
                {
                    identity = Identify(input);
                }
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException
                    or ArgumentException or NotSupportedException)
            {
                // Not the engine's refusal and not one of FS-09 §4's terminal conditions: the run
                // never began, because there was nothing to hand it. FS-10 §4 puts it on the same
                // row as a usage error, which is where the message and the exit code come from. The
                // two halves differ only in what a user can do about it, so they differ only in the
                // remedy — a piped run's failure is never about the path they typed.
                return Refused(piped
                    ? Refuse(
                        diagnostics,
                        $"the piped input could not be staged at '{host.StdinStagingPath}': "
                        + exception.Message,
                        Remedy.Staging)
                    : Refuse(diagnostics, $"cannot read '{input}': {exception.Message}", Remedy.Path));
            }

            // Filled by the body below, and read after it: FS-10 §2's `--sheets` filter matches the
            // workbook's sheet names, and this is the only way out of a pipeline delegate whose
            // shape the engine fixes.
            List<string> sheetNames = [];

            // One conversion body, two ways in. A path is opened by name so FS-12 §3.1 step 1's
            // size check costs one stat call on an input far over the ceiling; a piped run is
            // already staged, and it is handed as the open stream rather than re-opened by path so
            // that exactly one handle exists on it — see StdinStaging, which is what lets the file
            // delete itself.
            Func<ResourceGovernor, GuardedPackage> open = staging is null
                ? governor => GuardedPackage.Open(input, governor)
                : governor => GuardedPackage.Open(staging.Bytes, governor);

            ConversionOutcome outcome;
            try
            {
                outcome = ConversionEngine.ConvertFromConsole(
                    new ConversionRequest
                    {
                        Input = identity,
                        Options = options,
                        Limits = limits,
                    },
                    (context, _) => AcceptInput(open, context, sheetNames, license),
                    report => Publish(diagnostics, reportPath, report));
            }
            catch (Exception failure) when (ReportDestination.IsWriteFailure(failure))
            {
                // The run itself finished; what failed is the destination the user named for its
                // report. FS-10 §4 puts that on the invalid-usage row rather than the engine's —
                // and the verdict went with the report, so saying so is the honest outcome.
                diagnostics.WriteLine(
                    $"{CliGrammar.Binary}: the report could not be written to '{reportPath}': "
                    + failure.Message);
                diagnostics.WriteLine("  " + Remedy.Destination);
                return Refused(ReportStatus.InvalidInput.ToExitCode());
            }

            if (outcome.Failure is null)
            {
                // FS-10 §2's "unknown name → exit 3", now that there is a workbook for a name to be
                // unknown to. Ahead of the build's own refusal, because what is wrong is a value
                // the user typed, and "this build cannot convert" is not what is wrong with it.
                if (ConvertOptionsReader.ForWorkbook(options, sheetNames) is UsageError unknownSheet)
                {
                    return Refused(Refuse(diagnostics, unknownSheet.Message, Remedy.Sheet));
                }

                // The input is one this engine accepts, and there is still no renderer behind it.
                return Refused(NotInThisBuild(
                    diagnostics,
                    $"'{CliGrammar.ProductSegment} {CliGrammar.Convert}'",
                    "The workbook was read and accepted; this build carries no layout stage and no "
                    + "output stage, so no document was written.",
                    reportPath));
            }

            Describe(diagnostics, outcome);

            // FS-10 §6's block closes "every convert", and this is the one branch of this method
            // that reaches its end with a report to summarise: the three above refuse before a run,
            // or suppress the report of a run whose verdict would claim a document this build never
            // wrote (see Publish). A refusal has nothing to summarise — FS-09 §1 gives a report to
            // conversions — so §6's block belongs here rather than beside each `return`.
            //
            // After Describe and not instead of it. The two say different things: §4 requires the
            // message that names the terminal condition and its remedy, and §6 requires the
            // one-screen summary of what the report holds. The overlap is one line for a run that
            // ended on a warning, and dropping either would drop a stated requirement.
            //
            // Inside the staging `try` and not after it: the `finally` below owns the one file the
            // output protocol does not, and a summary written outside it would be a summary printed
            // after the staged input had already been released.
            CliDiagnostics.Summarize(
                diagnostics,
                outcome.Report,
                new SummaryContext
                {
                    OutputPath = commandLine.ValueOf(CliGrammar.OutputOption),
                    ReportPath = ReportDestination.Names(reportPath),
                    Verbosity = CliVerbosity.From(commandLine, host),
                    Glyphs = host.Glyphs,
                });

            return new ConvertOutcome(outcome.ExitCode, outcome.Report);
        }
        finally
        {
            staging?.Dispose();
        }
    }

    /// <summary>
    /// The input-acceptance body: the guarded container walk and the workbook part, between the
    /// stage checkpoints FS-12 §6 item 1 requires.
    /// </summary>
    /// <param name="open">
    /// Opens the container under the run's governor — by path for a file input, over the staged
    /// stream for FS-10 §2's <c>-</c>. A delegate rather than two overloads of this body, because
    /// what differs between a file and a pipe is one line and the FS-12 §5 size check has to stay
    /// <c>GuardedPackage</c>'s either way.
    /// </param>
    /// <param name="context">Everything the stages share.</param>
    /// <param name="sheetNames">Receives the workbook's sheet names, for FS-10 §2's <c>--sheets</c>.</param>
    /// <param name="license">What FS-15 §5 concluded for this run, recorded into the report first.</param>
    /// <remarks>
    /// <para>
    /// Deliberately <b>not</b> called a pipeline and deliberately not the whole of FS-00 §3's PARSE
    /// stage, which also reads the styles, the shared strings, the theme and every worksheet. It is
    /// the part of PARSE that decides whether the input is a workbook at all, and it is here so
    /// that the two FS-10 §4 rows turning on that decision are answered by the engine's own
    /// refusals — W1001, W1002, W1006, the FS-12 §5 breaches — rather than by a blanket one. The
    /// stage replaces it whole.
    /// </para>
    /// <para>
    /// Nothing is written into the scope, so the commit that follows promotes an empty set and the
    /// disposal that follows a failure has nothing to delete. That is what makes this build's
    /// exit-4 row observably leave no <see cref="PartialOutputScope.PartialSuffix"/> file behind.
    /// </para>
    /// </remarks>
    private static ReportEnvelope AcceptInput(
        Func<ResourceGovernor, GuardedPackage> open,
        ConversionContext context,
        List<string> sheetNames,
        LicenseOutcome license)
    {
        // FS-15 §12, first and once: whatever the licence outcome owes this run's report — W9001 for
        // an unlicensed one, W9003 for a stray broken file, W9005/W9006 for a window that closed,
        // W9007 for a community licence — is recorded before any stage runs. Ahead of the stages
        // rather than after them because FS-00 §3 R2 records a deviation at the moment of decision
        // and the decision was taken before the run began, and because a run that ends in a
        // terminal condition (FS-12 §10.4 still produces its report) would otherwise lose it.
        license.RecordInto(context.Report);

        context.Governor.RunStage(PipelineStage.Parse, () =>
        {
            using GuardedPackage package = open(context.Governor);
            var graph = OpcPartGraph.Build(package, context.Governor, context.Report);
            WorkbookModel workbook = WorkbookReader.Read(package, graph, context.Governor, context.Report);

            // The one thing this body publishes, and it leaves through a parameter rather than a
            // return because the stage's shape is the pipeline delegate's. FS-10 §2's `--sheets`
            // filter matches these names, and its "unknown name" refusal cannot happen in here: a
            // refusal raised inside the body is the engine refusing the file, and the file is fine.
            sheetNames.AddRange(workbook.Sheets.Select(static sheet => sheet.Name));
        });

        // Unchanged: a run that wrote no document has no page count to publish and measured no
        // stage it could honestly time. Both are the envelope's own zeros.
        return context.Envelope;
    }

    /// <summary>
    /// Writes the sealed report where FS-10 §2's <c>--report</c> asked — unless this build is about
    /// to refuse the run it describes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Inside the emit callback and not after the run returns</b>, which is the whole reason
    /// this is a method rather than two lines below the call. FS-12 §8 item 4's backstop fires on
    /// the watchdog thread while the pipeline thread is stuck: it deletes the temp outputs, calls
    /// this, and <em>ends the process</em>. A host that wrote the report after
    /// <c>ConvertFromConsole</c> returned would never write one for the timeout — the row FS-10 §2
    /// gives <c>--timeout</c> and FS-12 §5 gives W8109 — because that call does not return.
    /// </para>
    /// <para>
    /// <b>What the exit code decides, and why it is the right question.</b> FS-10 §4's scripting
    /// contract is that <c>exit &lt;= 2</c> means "the document exists and is complete per the
    /// report". This build writes no document — both stages exist and neither can be composed
    /// here, for the reason this type's own remarks measure — so a report claiming one of those three
    /// verdicts would be exactly the lie the report exists to prevent, and the run is refused
    /// below with FS-10 §2's "not available in this build" instead. A report whose own
    /// <c>result.exitCode</c> is above 2 claims no document, describes a terminal condition the
    /// engine really reached, and is written. The test is the report's rather than a flag set by
    /// the body because it is the report's own claim that decides whether publishing it would be
    /// true: a commit that failed after the input was accepted is a terminal condition too, and it
    /// wants its report.
    /// </para>
    /// <para>
    /// The whole branch disappears with the emit stage: when a document is written, every verdict
    /// is honest and the condition goes with the refusal it guards.
    /// </para>
    /// </remarks>
    private static void Publish(TextWriter diagnostics, string? destination, CompatibilityReport report)
    {
        if (report.Result.ExitCode <= ReportStatus.UnsupportedContent.ToExitCode())
        {
            return;
        }

        ReportDestination.Write(diagnostics, destination, report);
    }

    /// <summary>
    /// FS-09 §2's <c>input</c> block for a file: the SHA-256 of the bytes, their length, and the
    /// file name — which §2 omits only for stdin.
    /// </summary>
    /// <remarks>
    /// The hash is taken before the run because the envelope carries it into a report that FS-12
    /// §10.4 produces however the run ends, including for an input the FS-12 §3.1 step 1 size
    /// ceiling refuses. Streamed rather than buffered: the ceiling is enforced inside the run, so
    /// this read must stay bounded in memory for an input above it. The piped half of the same
    /// block is <see cref="StdinStaging.Identity"/>, which hashes while it buffers and reaches the
    /// same value for the same bytes — the FS-10 Fixtures table's <c>CLI/stdin-stdout</c> row
    /// compares the two.
    /// </remarks>
    private static InputInfo Identify(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            throw new FileNotFoundException("no such file", path);
        }

        using FileStream bytes = file.OpenRead();
        return new InputInfo(
            System.Convert.ToHexStringLower(SHA256.HashData(bytes)),
            file.Length,
            file.Name);
    }

    /// <summary>
    /// FS-10 §4's message for a run that ended in a terminal condition: what happened, and the
    /// remedy.
    /// </summary>
    /// <param name="diagnostics">Where every human line goes (FS-10 §1: stderr).</param>
    /// <param name="outcome">The run, as <see cref="OutputProtocol"/> classified it.</param>
    /// <remarks>
    /// <para>
    /// The <em>what</em> is the report's own entry for the cause, so the CLI and the report cannot
    /// describe one failure two ways. The cause is
    /// <see cref="ConversionOutcome.FailureCode"/> rather than anything re-derived from the
    /// exception: FS-12 §8's deadline and §9's cancellation are one exception type and two codes,
    /// and only the protocol that classified them knows which.
    /// </para>
    /// <para>
    /// The <em>remedy</em> is chosen from the run's FS-09 §4 status — one line per row of the
    /// FS-10 §4 table this build can reach — with one exception, and it is the reason the cause is
    /// read here as well. §4's exit-4 row is written for a limit ("names the limit and the
    /// override env/flag"), and FS-12 §9 puts a second condition on that row that has no limit at
    /// all: a host cancellation is exit 4 with an informational W8111. One status, two remedies;
    /// every other row is one to one.
    /// </para>
    /// </remarks>
    internal static void Describe(TextWriter diagnostics, ConversionOutcome outcome)
    {
        // The protocol names its own cause, which is the exact entry to print: a run refused by a
        // limit can also carry unrelated warnings recorded before the breach, and the one the user
        // needs is the one that ended the run. Severity is not the filter — W8111 is Info — so a
        // cause that is known is matched by code and only an unclassified failure falls back.
        string? cause = outcome.FailureCode;

        IReadOnlyList<ReportWarning> named =
        [
            .. outcome.Report.Warnings.Where(warning => cause is null
                ? warning.Severity == WarningSeverity.Error
                : string.Equals(warning.Code, cause, StringComparison.Ordinal)),
        ];

        foreach (ReportWarning warning in named)
        {
            diagnostics.WriteLine($"{CliGrammar.Binary}: {warning.Message} [{warning.Code}]");
        }

        if (named.Count == 0)
        {
            // A failure that recorded no entry this can point at — an internal error carries no
            // W-code of its own. FS-10 §4 gives every one of its rows a message, so the status is
            // named rather than leaving the user a bare remedy.
            diagnostics.WriteLine(
                $"{CliGrammar.Binary}: the conversion ended as '{outcome.Status.ToToken()}' "
                + $"({outcome.Failure?.GetType().Name}).");
        }

        diagnostics.WriteLine("  " + (outcome.Status, cause) switch
        {
            (ReportStatus.InvalidInput, _) => Remedy.Input,
            (ReportStatus.ResourceLimit, SecurityWarnings.Cancelled) => Remedy.Cancelled,
            (ReportStatus.ResourceLimit, _) => Remedy.Limit,
            _ => Remedy.Bug,
        });
    }

    /// <summary>A refusal before any run: FS-10 §4's exit-3 row, message and remedy.</summary>
    private static int Refuse(TextWriter diagnostics, string what, string remedy)
    {
        diagnostics.WriteLine($"{CliGrammar.Binary}: {what}");
        diagnostics.WriteLine("  " + remedy);
        return ReportStatus.InvalidInput.ToExitCode();
    }

    /// <summary>
    /// The interim refusal, in FS-10 §2's own words for a surface a build does not carry.
    /// </summary>
    /// <param name="diagnostics">Where every human line goes (FS-10 §1: stderr).</param>
    /// <param name="what">The surface this build cannot serve.</param>
    /// <param name="detail">Why, and what to do instead.</param>
    /// <param name="reportPath">
    /// The <c>--report</c> destination the run asked for, or <see langword="null"/> when it asked
    /// for none.
    /// </param>
    /// <remarks>
    /// <para>
    /// The usage block is deliberately not printed: nothing the user typed was wrong, so there is
    /// no remedy in it.
    /// </para>
    /// <para>
    /// <b>A refusal that swallows a <c>--report</c> says so.</b> None of these three branches writes
    /// one — two refuse before a run begins, and the third is <see cref="Publish"/>'s suppressed
    /// case — and a user who named a destination and finds nothing there is owed the reason rather
    /// than left to infer it. FS-00 §3 R2 puts a deviation on the record at the moment of decision;
    /// there is no report to record this one in, precisely because it is the report that is
    /// missing, so stderr is the only place it can go. Added to the message and not to
    /// <see cref="Remedy"/>, because it is a statement about what happened rather than an
    /// instruction, and it is omitted entirely when no destination was asked for.
    /// </para>
    /// </remarks>
    private static int NotInThisBuild(
        TextWriter diagnostics,
        string what,
        string detail,
        string? reportPath) =>
        Refuse(
            diagnostics,
            $"{what} is not available in this build.",
            detail + (reportPath is null
                ? string.Empty
                : $" No report was written to '{reportPath}' either: a report for a run that "
                    + "produced no document would say one exists."));

    private static ConvertOutcome Refused(int exitCode) => new(exitCode, null);

    /// <summary>
    /// One remedy line per row of the FS-10 §4 table this build can reach. ASCII only, for the
    /// reason <see cref="CliOption.Help"/> gives.
    /// </summary>
    internal static class Remedy
    {
        /// <summary>
        /// Exit 3, the engine refused the input — "Message says exactly what and the remedy".
        /// </summary>
        /// <remarks>
        /// A fallback rather than the whole remedy: several FS-01 §1.1 codes carry their own
        /// (W1002 names the password, W1006 names the .xlsx re-save), and the code's own words are
        /// always the better ones. This line is what guarantees §4's requirement is met for the
        /// codes that do not, and it is written so that it never contradicts one that does.
        /// </remarks>
        internal const string Input =
            "Rendlio Sheets reads .xlsx and .xlsm workbooks. No document was written.";

        /// <summary>Exit 3, the input could not be read at all.</summary>
        internal const string Path =
            "Check the path, and that the file exists and is readable, then run the command again.";

        /// <summary>
        /// Exit 3, FS-10 §2's piped input could not be written to its guarded temp file.
        /// </summary>
        /// <remarks>
        /// Separate from <see cref="Path"/> although both are "the input never arrived": there is
        /// no path for the user to check — they typed <c>-</c> — so that instruction would send
        /// them looking at the wrong thing. What they can change is where the staging file goes,
        /// and on every platform this build targets that is <c>TMPDIR</c> or <c>TEMP</c>.
        /// </remarks>
        internal const string Staging =
            "Standard input is buffered to a temporary file before it is read. Check that the "
            + "temporary directory exists and is writable (TMPDIR, or TEMP on Windows), or convert "
            + "from a path instead of a pipe. No document was written.";

        /// <summary>
        /// Exit 3, <c>--sheets</c> named a sheet the workbook has not got (FS-10 §2).
        /// </summary>
        /// <remarks>
        /// The diagnosis is the message above — which sheet, and the one that differs from it only
        /// in case when there is exactly one — so this line is only the instruction. It does not
        /// list the workbook's sheets: FS-12 §5 caps a workbook at thousands of them, and a wall of
        /// names is not a remedy.
        /// </remarks>
        internal const string Sheet =
            "Check the name against the workbook, then run the command again. No document was "
            + "written.";

        /// <summary>
        /// Exit 3, a destination FS-10 §2 gives a diagnostic — <c>--report</c> or
        /// <c>--emit-ir</c> — cannot be written.
        /// </summary>
        /// <remarks>
        /// Both flags and both failures share it: the message above already names the option, the
        /// path and what is wrong with it, and "check it, or drop the flag" is the one instruction
        /// true of a directory that is not there, a path this host cannot express, and a file
        /// another process is holding. It says "no document was written" because none was — for a
        /// destination refused before the run, and for a report that failed after it, the document
        /// stage this build does not have never ran either way.
        /// </remarks>
        internal const string Destination =
            "Name a path inside a directory that exists, or drop the option. No document was "
            + "written.";

        /// <summary>Exit 3, an FS-12 §5 limit override could not be read.</summary>
        /// <remarks>
        /// Four settings reach this line — <c>--timeout</c>, <c>--max-memory</c>, and the
        /// <c>RENDLIO_*</c> variables behind them — and it deliberately names no default, because
        /// theirs differ in kind: dropping <c>--max-memory</c> leaves the run with no cap at all,
        /// dropping <c>--timeout</c> leaves it with FS-12 §5's 300 seconds. The message above
        /// already names the setting, its value and its unit, and "remove the override" is the one
        /// instruction true of a flag and of a variable alike.
        /// </remarks>
        internal const string Override =
            "Pass a positive whole number, or remove the override to use this limit's default.";

        /// <summary>Exit 4 — "message names the limit and the override env/flag".</summary>
        internal const string Limit =
            "The limit is named above. Raise it with that limit's RENDLIO_MAX_* variable, or with "
            + ResourceLimits.MaxMemoryFlag + " / " + ResourceLimits.TimeoutFlag
            + ", or convert a smaller workbook.";

        /// <summary>
        /// Exit 4 reached through FS-12 §9 rather than §5 — the host asked the run to stop, so
        /// nothing was breached, no limit is named above and there is nothing to raise. W8111's own
        /// entry is the whole diagnosis; this is the remedy FS-10 §4 wants beside it.
        /// </summary>
        internal const string Cancelled =
            "The run was stopped on request, so no document was written. Run the command again to "
            + "convert the workbook.";

        /// <summary>Exit 5 — "Message asks to file an issue".</summary>
        internal const string Bug =
            "This is a bug in Rendlio Sheets rather than a problem with the input. Please file an "
            + "issue at rendlio.com with the command line and this message.";
    }
}
