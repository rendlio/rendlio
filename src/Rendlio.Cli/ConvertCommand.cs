using System.Security.Cryptography;
using Rendlio.Engine;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// What one <c>convert</c> invocation came to: the process exit code, and the report the run
/// produced when a run was started at all.
/// </summary>
/// <param name="ExitCode">The FS-09 §4 exit code.</param>
/// <param name="Report">
/// The sealed report, or <see langword="null"/> when the invocation was refused <b>before a
/// conversion began</b> — a usage error, an unusable destination, an input that could not be read,
/// or <c>--recalculate strict-v1</c>. A refusal is not a conversion, and FS-09 §1 gives a report to
/// conversions. Every run that reached <see cref="ConversionEngine"/> carries one, on the success
/// path, on every terminal condition, and on FS-10 <b>OPEN-23</b>'s branch — where the run finished
/// and only the copy <c>--report</c> asked for was lost, so the report itself is still this run's
/// (FS-12 §10.4 calls the emit callback exactly once whatever the outcome).
/// </param>
internal sealed record ConvertOutcome(int ExitCode, CompatibilityReport? Report);

/// <summary>
/// <c>rendlio sheets convert</c> (FS-10 §2): a workbook in, a document out.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it does.</b> It resolves FS-10 §2's two diagnostic destinations and its <c>-o</c>, then
/// the run's FS-12 §5 limits, stages a piped input, establishes the input's FS-09 §2 identity, and
/// hands <see cref="ConversionEngine"/> the pipeline <c>Rendlio.Engine</c>'s
/// <see cref="WorkbookConversion"/> composes — PARSE → MODEL → the FS-06 text stage → LAYOUT → the
/// FS-07 back-end <c>--format</c> selects → the FS-12 §10 write scope. FS-00 §4 is what splits the
/// two: the sequence is the orchestrator's because it is the only project that references every
/// stage, and this file passes it through. The code it returns is the report's own
/// <see cref="ConversionResult.ExitCode"/> rather than a literal typed here, so every row of the
/// FS-10 §4 table it can reach is FS-09 §4's ladder applied to a run that really happened.
/// </para>
/// <para>
/// <b>FS-10 §2's <c>-</c>, on both sides.</b> As the input, <see cref="StdinStaging"/> buffers the
/// pipe into the guarded temp file §2 calls for, under this run's <c>RENDLIO_MAX_FILE_SIZE</c>, and
/// the container walk reads the staged stream; the FS-09 §2 identity of such a run carries no
/// <c>fileName</c> — §2's one deliberate omission — and the staging file is deleted however the run
/// ends. As the output it is FS-12 §10.5's <c>WriteBuffered</c>: the document is buffered whole and
/// emitted from the commit, because a stream that has already received bytes cannot be rolled back,
/// and the stream itself comes from <see cref="CliHost.StandardOutput"/> rather than from
/// <c>Console</c> — which is what keeps FS-10 §1's rule ("stdout carries only document bytes")
/// checkable at the source level over every project under <c>src/</c>.
/// </para>
/// <para>
/// <b>What is still refused, and it is one row.</b> <c>--recalculate strict-v1</c> is milestone M4's
/// and FS-10 §2 gives it its own wording — "not available in this build", exit 3 — with FS-10 §4's
/// exit-2 row recording the consequence: it is the one stated exception to the scripting contract
/// that exit ≤ 2 means the document exists, because no document is written for a run that asked for
/// it. <b>No report is emitted on that branch</b> either, and for the same reason: a refusal is not
/// a conversion, and FS-09 §1 gives a report to conversions.
/// </para>
/// <para>
/// <b>Which options reach the run, and how.</b> Three groups, three ways. The two FS-10 §2 rows that
/// are also FS-12 §5 limits — <c>--timeout</c> and <c>--max-memory</c>, with the <c>RENDLIO_*</c>
/// variables behind them — are resolved here, because FS-12 §5's precedence has one implementation:
/// the registry the environment produced, then the flag over it. The format and selection rows, the
/// font, culture and recalculation rows and <c>--deterministic</c> are read by
/// <see cref="ConvertOptionsReader"/> before this method is reached, refused there when the value is
/// one §2 does not admit, and carried in on <see cref="ConversionRequest.Options"/> so the FS-10
/// §7.1 echo the run seals is this run's own. The three destinations — <c>-o</c>, <c>--report</c>
/// and <c>--emit-ir</c> — are checked here and only the first is an option at all: FS-10 §7.1 class
/// 1 keeps stream endpoints out of the echo and class 2 keeps the two diagnostics out, because they
/// are additional artifacts of a run rather than inputs to it.
/// </para>
/// <para>
/// <b>The three FS-10 §2 rows this file cannot answer, and does not try to.</b> A <c>--sheets</c>
/// name is unknown only relative to a workbook; a <c>--png-pattern</c> without <c>{page}</c> is only
/// wrong for a document with more than one page; a <c>--pages</c> selection can only overrun a
/// document that has been paginated. All three are answered inside the run, and arrive back as a
/// <c>ConversionRefusedException</c> on <see cref="ConversionOutcome.Failure"/> with a finished
/// sentence and a remedy — which <see cref="Describe"/> prints, on FS-10 §4's exit-3 row.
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
    /// <returns>The outcome.</returns>
    internal static ConvertOutcome Run(
        TextWriter diagnostics,
        ParsedCommandLine commandLine,
        ConvertOptions options,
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

        // The output the run exists to produce, checked on the same terms and for the same reason:
        // FS-12 §10 promotes the document at the very end, so a destination that was never going to
        // work would otherwise be discovered after a whole conversion had been spent on it. The
        // grammar has already required the flag (RendlioCli.Convert), so a null here is impossible
        // and the `??` arm is a stated guard rather than a `!`.
        string output = commandLine.ValueOf(CliGrammar.OutputOption) ?? string.Empty;
        if (OutputDestination.Refuse(output, options.Format, options.SplitSheets) is { } badOutput)
        {
            return Refused(Refuse(diagnostics, badOutput.Message, Remedy.Output));
        }

        // FS-10 §2, "A run never writes over its input". After the three checks above, so each path
        // is known to be a usable one, and before the input is opened. A directory destination
        // passes here: its files are named inside the run, which is what Reserve below is for.
        bool writesASet = OutputDestination.WritesASet(options.Format, options.SplitSheets);
        if (PathCollision.Find(
                piped ? null : input,
                (CliGrammar.ShortOutputOption,
                    writesASet || OutputDestination.IsStandardOutput(output) ? null : output),
                (CliGrammar.ReportOption, ReportDestination.Names(reportPath)),
                (CliGrammar.EmitIrOption, irPath)) is { } collision)
        {
            return Refused(CliDiagnostics.Refuse(diagnostics, collision));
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
                    : Refuse(
                        diagnostics,
                        $"cannot read '{input}': {exception.Message}",
                        Remedy.Path + ContainerHint.For(exception is UnauthorizedAccessException, host)));
            }

            // One pipeline, two ways in. A path is opened by name so FS-12 §3.1 step 1's size check
            // costs one stat call on an input far over the ceiling; a piped run is already staged,
            // and it is handed as the open stream rather than re-opened by path so that exactly one
            // handle exists on it — see StdinStaging, which is what lets the file delete itself.
            //
            // The second delegate is FS-07 §8.2's: a `--deterministic` run hashes the input's own
            // bytes a second time, after the container handle is closed. The piped arm lends a view
            // rather than the handle, for the reason StdinStaging.Rewound gives.
            Func<ResourceGovernor, GuardedPackage> open = staging is null
                ? governor => GuardedPackage.Open(input, governor)
                : governor => GuardedPackage.Open(staging.Bytes, governor);

            Func<Stream> openInput = staging is null
                ? () => File.OpenRead(input)
                : staging.Rewound;

            // FS-12 §10.5's stream for `-o -`, opened once and only for the run that names it: the
            // document is buffered whole and emitted from the commit, so nothing reaches it unless
            // the whole conversion succeeded. Not disposed here — it is the process's own, and
            // CliHost owns what it hands out.
            ConversionDestination destination = OutputDestination.IsStandardOutput(output)
                ? ConversionDestination.ToStream(host.StandardOutput(), irPath)

                // One predicate for the kind of destination, shared with the pre-flight above, so
                // the paths this command refuses and the paths it then writes to cannot come apart.
                : writesASet
                    ? ConversionDestination.ToDirectory(output, irPath)
                    : ConversionDestination.ToFile(output, irPath);

            // Kept from the emit callback and read from the catch below. FS-12 §10.4 emits the
            // report after the commit, so by the time a `--report` destination can fail the run has
            // finished and its report is sealed — and losing the destination does not lose the
            // report, which is the object every one of FS-10 §4's and §6's requirements is written
            // against. Two of them need it here: §4's remedy has to know whether the document was
            // written, which FS-10 §4's own scripting contract answers (exit <= 2), and §6's block
            // closes "every convert/diagnose" including this one.
            ConversionPipeline pipeline = WorkbookConversion.For(open, openInput, destination);

            CompatibilityReport? sealedReport = null;

            ConversionOutcome outcome;
            try
            {
                outcome = ConversionEngine.ConvertFromConsole(
                    new ConversionRequest
                    {
                        Input = identity,
                        Options = options,
                        Limits = limits,

                        // FS-07 §8.6's two host values. Both are asked for whatever the options say
                        // and it is the engine that decides which a run needs: a `--deterministic`
                        // run reads neither (§8 item 1 pins the dates and §8.2 derives the id), and
                        // one that is not deterministic and finds either missing is refused rather
                        // than given a stand-in. Reading `--deterministic` here to decide what to
                        // send would be a second reading of the flag the FS-07 §8 branch already
                        // turns on.
                        Now = host.Now,
                        Entropy = host.Entropy,
                    },
                    (context, outputs) =>
                    {
                        if (!piped)
                        {
                            outputs.Reserve(input, PathCollision.InputWorkbook);
                        }

                        if (ReportDestination.Names(reportPath) is { } reportFile)
                        {
                            outputs.Reserve(reportFile, PathCollision.ReportFile);
                        }

                        return pipeline(context, outputs);
                    },
                    report =>
                    {
                        sealedReport = report;
                        Publish(diagnostics, reportPath, report, piped ? null : input);
                    });
            }
            catch (Exception failure) when (ReportDestination.IsWriteFailure(failure))
            {
                // The run itself finished; what failed is the destination the user named for its
                // report. FS-10 §4 puts that on the invalid-usage row rather than the engine's, and
                // saying so is the honest outcome. Which remedy is FS-10 OPEN-23's: a run whose
                // document was promoted before its report failed has lost only the report, and the
                // remedy that says "no document was written" would be false for it. The answer is
                // the report's own verdict rather than a guess — FS-10 §4's scripting contract makes
                // `exit <= 2` the definition of "the document exists".
                bool documentWritten = sealedReport is { } written
                    && written.Result.ExitCode <= ReportStatus.UnsupportedContent.ToExitCode();

                diagnostics.WriteLine(
                    $"{CliGrammar.Binary}: the report could not be written to '{reportPath}': "
                    + failure.Message);
                diagnostics.WriteLine(
                    "  " + (documentWritten ? Remedy.ReportAfterDocument : Remedy.Destination)
                    + ContainerHint.For(failure is UnauthorizedAccessException, host));

                // And then §6's block, which closes "every convert/diagnose" — this run included.
                // It is the *only* place a user is told what their document carries, so a branch that printed the remedy above ("the document was written
                // and is complete") and then fell silent would assure them of a file and never say
                // what is on it. Summarised from the report the callback kept: the run produced one,
                // and what failed was a place to put a copy of it.
                //
                // With `reportPath` deliberately dropped. §6's last line carries a "full report:"
                // clause naming the file, and on this branch there is no file — §6 drops a clause it
                // cannot fill, and printing the path the write just failed at would be the second
                // false sentence this branch exists to avoid.
                //
                // The block's own `exit N` is the REPORT's verdict and the process returns 3, which
                // is the one place the two differ and is FS-10 OPEN-23's stated cost: §6 "derives
                // only from the report content", the run really did end in `warnings`, and the 3 is
                // FS-10 §4 answering for the artefact that was lost rather than for the conversion.
                Summarize(diagnostics, sealedReport, commandLine, output, reportPath: null, host);

                return new ConvertOutcome(ReportStatus.InvalidInput.ToExitCode(), sealedReport);
            }

            if (outcome.Failure is not null)
            {
                // FS-10 §4's message for a run that ended in a terminal condition. Only for a run
                // that did: a successful conversion has no cause to name, and §6's block below is
                // what it gets instead.
                Describe(diagnostics, outcome, host);
            }

            // FS-10 §6's block, for the second of this method's two branches that reach a run.
            // Everything above the `try` refuses before one begins, and a refusal has nothing to
            // summarise — FS-09 §1 gives a report to conversions — so §6's block belongs on the two
            // that do rather than beside each `return`.
            //
            // After Describe and not instead of it. The two say different things: §4 requires the
            // message that names the terminal condition and its remedy, and §6 requires the
            // one-screen summary of what the report holds. The overlap is one line for a run that
            // ended on a warning, and dropping either would drop a stated requirement.
            //
            // Inside the staging `try` and not after it: the `finally` below owns the one file the
            // output protocol does not, and a summary written outside it would be a summary printed
            // after the staged input had already been released.
            Summarize(diagnostics, outcome.Report, commandLine, output, reportPath, host);

            return new ConvertOutcome(outcome.ExitCode, outcome.Report);
        }
        finally
        {
            staging?.Dispose();
        }
    }

    /// <summary>
    /// FS-10 §6's one-screen stderr block, for a run that reached <see cref="ConversionEngine"/>.
    /// </summary>
    /// <param name="diagnostics">Where every human line goes (FS-10 §1: stderr).</param>
    /// <param name="report">
    /// The sealed report, or <see langword="null"/> for a run whose report never reached the emit
    /// callback — which is a host defect rather than an outcome, and prints nothing.
    /// </param>
    /// <param name="commandLine">The parse, read for FS-10 §2's three presentation flags.</param>
    /// <param name="output">The <c>-o</c> value: §6's operand after the arrow.</param>
    /// <param name="reportPath">The <c>--report</c> value, or <see langword="null"/>.</param>
    /// <param name="host">What the run reads from outside its arguments.</param>
    /// <remarks>
    /// <para>
    /// A method because §6's heading is normative and says <b>"end of every convert/diagnose"</b>,
    /// and this command reaches its end two ways: with the outcome, and through the catch that
    /// FS-10 <b>OPEN-23</b> is about. Both are runs that produced a report, so both owe the block —
    /// and the second one owes it most, because its remedy tells the user their document is complete
    /// and §6 is the only place this binary says what is <em>on</em> it (FS-06 §3's substitutions, FS-01 §4.9's unsupported sheets).
    /// </para>
    /// <para>
    /// The <see langword="null"/> arm cannot be reached by a run that finished: FS-12 §10.4 calls
    /// the emit callback exactly once whatever the outcome. It is written rather than asserted
    /// because the alternative to printing nothing is a <see cref="NullReferenceException"/> on a
    /// path whose whole subject is a failure already in flight.
    /// </para>
    /// </remarks>
    private static void Summarize(
        TextWriter diagnostics,
        CompatibilityReport? report,
        ParsedCommandLine commandLine,
        string output,
        string? reportPath,
        CliHost host)
    {
        if (report is null)
        {
            return;
        }

        CliDiagnostics.Summarize(
            diagnostics,
            report,
            new SummaryContext
            {
                OutputPath = output,
                ReportPath = ReportDestination.Names(reportPath),
                Verbosity = CliVerbosity.From(commandLine, host),
                Glyphs = host.Glyphs,
            });
    }

    /// <summary>Writes the sealed report where FS-10 §2's <c>--report</c> asked.</summary>
    /// <remarks>
    /// <para>
    /// <b>Inside the emit callback and not after the run returns</b>, which is the whole reason
    /// this is a method rather than one line below the call. FS-12 §8 item 4's backstop fires on
    /// the watchdog thread while the pipeline thread is stuck: it deletes the temp outputs, calls
    /// this, and <em>ends the process</em>. A host that wrote the report after
    /// <c>ConvertFromConsole</c> returned would never write one for the timeout — the row FS-10 §2
    /// gives <c>--timeout</c> and FS-12 §5 gives W8109 — because that call does not return.
    /// </para>
    /// <para>
    /// <b>Every verdict, unconditionally.</b> This method used to drop a report whose own
    /// <c>result.exitCode</c> was ≤ 2, because a build that wrote no document could not honestly
    /// publish one of FS-10 §4's three "the document exists" verdicts. A run now writes the document
    /// its report describes, so there is nothing left to suppress and suppressing anything would be
    /// FS-12 §10.4's "exactly once, whatever the outcome" broken by a host.
    /// </para>
    /// </remarks>
    private static void Publish(
        TextWriter diagnostics, string? destination, CompatibilityReport report, string? input) =>
        ReportDestination.Write(diagnostics, destination, report, input);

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
    /// <param name="host">The host, for the sentence a container gets (<see cref="ContainerHint"/>).</param>
    /// <remarks>
    /// <para>
    /// The <em>what</em> is the report's own entry for the cause, so the CLI and the report cannot
    /// describe one failure two ways. The cause is
    /// <see cref="ConversionOutcome.FailureCode"/> rather than anything re-derived from the
    /// exception: FS-12 §8's deadline and §9's cancellation are one exception type and two codes,
    /// and only the protocol that classified them knows which.
    /// </para>
    /// <para>
    /// <b>One class of failure carries its own sentence instead, and has to.</b> A
    /// <c>ConversionRefusedException</c> is a refusal of the <em>run</em> rather than of the file —
    /// a <c>--sheets</c> name the workbook has not got, a <c>--pages</c> selection past the end, a
    /// workbook that paginates to nothing, a <c>--png-pattern</c> this document cannot be named by —
    /// and none of them has a W-code, because FS-00 §15 rule 2 forbids inventing one. So there is no
    /// report entry to point at, the message and the remedy are on the exception, and printing them
    /// is what makes FS-10 §4's "exactly what and the remedy" true for those rows.
    /// </para>
    /// <para>
    /// The <em>remedy</em> is otherwise chosen from the run's FS-09 §4 status — one line per row of
    /// the FS-10 §4 table — with one exception, and it is the reason the cause is read here as well.
    /// §4's exit-4 row is written for a limit ("names the limit and the override env/flag"), and
    /// FS-12 §9 puts a second condition on that row that has no limit at all: a host cancellation is
    /// exit 4 with an informational W8111. One status, two remedies; every other row is one to one.
    /// </para>
    /// </remarks>
    internal static void Describe(TextWriter diagnostics, ConversionOutcome outcome, CliHost host)
    {
        if (outcome.Failure is ConversionRefusedException refusal)
        {
            diagnostics.WriteLine($"{CliGrammar.Binary}: {refusal.Message}");
            diagnostics.WriteLine(
                "  " + refusal.Remedy
                + ContainerHint.For(refusal is OutputNotWritableException { IsAccessDenied: true }, host));
            return;
        }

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
            // W-code of its own. FS-10 §4 gives every one of its rows a message, and its exit-5 row
            // says the diagnostic is "never silently swallowed", so the exception's own message goes
            // out beside the status: the one thing an FS-07 §9 Title the emitter cannot hold, or an
            // FS-08 §7 finding in the emitted IR, has to say is what it was.
            diagnostics.WriteLine(
                $"{CliGrammar.Binary}: the conversion ended as '{outcome.Status.ToToken()}' "
                + $"({outcome.Failure?.GetType().Name}: {outcome.Failure?.Message}).");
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
    /// FS-10 §2's own words for a surface a build does not carry.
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
    /// <b>One caller</b>, and it is FS-10 §2's own row rather than an interim anything:
    /// <c>--recalculate strict-v1</c> is milestone M4's. The branch that refused an accepted
    /// workbook because no stage could render it is gone (RE-992), and so is the one
    /// <see cref="Publish"/> used to suppress.
    /// </para>
    /// <para>
    /// The usage block is deliberately not printed: nothing the user typed was wrong, so there is
    /// no remedy in it.
    /// </para>
    /// <para>
    /// <b>A refusal that swallows a <c>--report</c> says so.</b> This branch refuses before a run
    /// begins, so there is no report to write and a user who named a destination and finds nothing
    /// there is owed the reason rather than left to infer it. FS-00 §3 R2 puts a deviation on the
    /// record at the moment of decision; there is no report to record this one in, precisely
    /// because it is the report that is missing, so stderr is the only place it can go. Added to
    /// the message and not to <see cref="Remedy"/>, because it is a statement about what happened
    /// rather than an instruction, and it is omitted entirely when no destination was asked for.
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
        /// Exit 3, FS-10 §2's <c>-o</c> names a destination this run cannot write to.
        /// </summary>
        /// <remarks>
        /// The diagnosis is the message above — which path, and what is wrong with it — so this
        /// line is only the instruction, and it is written to be true of all four refusals
        /// <see cref="OutputDestination"/> makes: a parent directory that is not there, a path that
        /// is itself a directory, a <c>--format png</c> run whose <c>-o</c> is not one, and a name
        /// already carrying FS-12 §10.1's temp suffix. Separate from <see cref="Destination"/>
        /// because dropping the flag is not an option here: FS-10 §2 makes <c>-o</c> required.
        /// ASCII, like every other line in this class, and composed from the grammar's own row and
        /// the enum's own token rather than from either spelled out — so a renamed flag cannot leave
        /// it quoting one the parser no longer knows. <c>static readonly</c> and not <c>const</c>
        /// for exactly that: <c>OutputFormat.Png.ToToken()</c> is a method call, and typing
        /// <c>"png"</c> to keep the <c>const</c> would be the second spelling this avoids.
        /// </remarks>
        internal static readonly string Output =
            "Write a path inside a directory that exists, or an existing directory for '"
            + CliGrammar.FormatOption + " " + OutputFormat.Png.ToToken() + "', or '"
            + CliGrammar.StreamToken + "' for standard output. No document was written.";

        /// <summary>
        /// Exit 3, a destination FS-10 §2 gives a diagnostic — <c>--report</c> or
        /// <c>--emit-ir</c> — cannot be written.
        /// </summary>
        /// <remarks>
        /// Both flags and both failures share it: the message above already names the option, the
        /// path and what is wrong with it, and "check it, or drop the flag" is the one instruction
        /// true of a directory that is not there, a path this host cannot express, and a file
        /// another process is holding. It says "no document was written" because none is: a
        /// destination refused before the run stops it starting, and a report that failed after one
        /// took the verdict with it, so FS-10 §4's exit-3 row is the honest answer for both.
        /// </remarks>
        internal const string Destination =
            "Name a path inside a directory that exists, or drop the option. No document was "
            + "written.";

        /// <summary>
        /// Exit 3, <c>--report</c>'s destination failed <em>after</em> the document was promoted —
        /// <b>FS-10 OPEN-23</b>'s documented fallback.
        /// </summary>
        /// <remarks>
        /// Separate from <see cref="Destination"/> in exactly one respect, and it is the respect
        /// that matters: the document <em>is</em> there. FS-12 §10.4 emits the report after the
        /// commit, so this is the one destination failure a completed conversion can reach, and
        /// telling its user "no document was written" would send them to re-run a conversion whose
        /// output is already on disk and complete.
        /// </remarks>
        internal const string ReportAfterDocument =
            "The document was written and is complete; the report is what this run lost. Name a "
            + "report path inside a directory that exists, or drop the option.";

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
            + "issue at " + Usage.IssuesLink + " with the command line and this message.";
    }
}
