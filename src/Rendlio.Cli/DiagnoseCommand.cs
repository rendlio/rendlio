using Rendlio.Engine;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// <c>rendlio sheets diagnose &lt;input&gt; [--report &lt;path|-&gt;] [--culture …]
/// [--reference-date …]</c> — FS-10 §3 and FS-09 §5.
/// </summary>
/// <remarks>
/// <para>
/// <b>It never writes a document, anywhere.</b> The pipeline it runs
/// (<see cref="WorkbookInspection"/>) puts nothing into the output scope it is handed, so the FS-12
/// §10 commit promotes nothing; and the command refuses <c>-o</c> outright rather than accepting
/// and ignoring it. The only file it can create is the one <c>--report</c> names.
/// </para>
/// <para>
/// <b>Its exit code is the conversion ladder's.</b> FS-09 §4 gives diagnose the same six codes, in
/// which exit 2 means "this file contains content Rendlio Sheets would not fully render" — so it
/// is read off the report the run produced and never composed here.
/// </para>
/// </remarks>
public static class DiagnoseCommand
{
    /// <summary>The refusal FS-10 §3 implies for an output flag, in the stub CLI's own words.</summary>
    /// <remarks>
    /// <para>
    /// The same string <c>apps/stub-cli</c> refuses with, character for character, and
    /// <c>DiagnoseCommandTests.The_output_refusal_is_the_string_the_stub_CLI_refuses_with</c> pins
    /// the two together: the CLI-conformance suite runs one contract against both binaries, and
    /// swap day should not turn on a message somebody reworded.
    /// </para>
    /// <para>
    /// <b>The printed bytes still differ, deliberately.</b> This binary folds <c>§</c> to
    /// <c>section </c> on the way out (<see cref="AsciiWriter"/>) and the stub does not, so stderr
    /// reads <c>(FS-10 section 3)</c> here and <c>(FS-10 §3)</c> there. No conformance row turns on
    /// it — T13 asks for "usage/message on stderr; no output; no report required", and standing
    /// assertion 1 exempts it — and folding is what keeps the line legible on a Windows console.
    /// </para>
    /// </remarks>
    public const string OutputRefusal = "diagnose never writes documents (FS-10 §3)";

    /// <summary>
    /// Runs <c>diagnose</c>.
    /// </summary>
    /// <param name="diagnostics">Where human text goes — stderr, per FS-10 §1.</param>
    /// <param name="rest">The tokens after <c>diagnose</c>.</param>
    /// <param name="host">
    /// What this run reads from outside its arguments: the FS-12 §16 policy, the date FS-10 §2
    /// makes <c>--reference-date</c>'s default, and the environment FS-12 §5's registry resolves
    /// through. All three are the host's because engine code may not read ambient state
    /// (FS-00 §3 R4), and FS-10 §7.1 requires the options echo to carry effective values.
    /// </param>
    /// <returns>The FS-09 §4 exit code for the run, or the usage code when it never started.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    public static int Run(TextWriter diagnostics, IReadOnlyList<string> rest, CliHost host)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(rest);
        ArgumentNullException.ThrowIfNull(host);

        // Parsed against §3's rows plus §2's output row, which §3 does not give this command.
        // Including it is what lets `-o out.pdf` be refused for what it is rather than reported as
        // an unknown option: the flag exists and consumes its value, and what is wrong is asking a
        // diagnose to write a document.
        if (!CommandLineParser.TryParse(
                CliGrammar.Diagnose,
                CliGrammar.DiagnoseParseTable,
                rest,
                out ParsedCommandLine? commandLine,
                out UsageError? error))
        {
            return CliDiagnostics.Refuse(diagnostics, error);
        }

        if (commandLine.Has(CliGrammar.OutputOption))
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(OutputRefusal));
        }

        if (commandLine.Arguments.Count == 0)
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"'{CliGrammar.Diagnose}' requires an input: a path to an .xlsx or .xlsm file",
                CliGrammar.Diagnose));
        }

        if (commandLine.Arguments.Count > 1)
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"unexpected argument '{commandLine.Arguments[1]}'; "
                + $"'{CliGrammar.Diagnose}' takes one input",
                CliGrammar.Diagnose));
        }

        string input = commandLine.Arguments[0];

        if (string.Equals(input, CliGrammar.StreamToken, StringComparison.Ordinal))
        {
            // FS-10 §2 gives `-` as stdin to `convert` alone; §3's list for this command has no piped
            // input. Refused with §2's own wording for a surface this build does not carry.
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"reading the workbook from stdin ('{CliGrammar.StreamToken}') is not available in "
                + $"this build; give '{CliGrammar.Diagnose}' a file path"));
        }

        // FS-12 §16, before any value is read and long before the input is opened — `convert`'s
        // ordering and `convert`'s reason. The command line cannot carry a denied option (none of the
        // options FS-10 §3 gives this command is a deny-list row), but the environment can:
        // RENDLIO_FONTS_DIR and RENDLIO_RECALCULATE are §16 rows that now reach the options below, so
        // a sandboxed diagnose has to answer for them exactly as a sandboxed conversion does. Without
        // this, the report of a sandboxed run would echo user font directories the sandbox exists to
        // make unreachable (§12.4).
        if (SandboxRefusal.For(host.Sandbox, commandLine, host) is { Count: > 0 } refusals)
        {
            return SandboxRefusal.Refuse(diagnostics, refusals);
        }

        // FS-10 §7's environment layer, ahead of the argv occurrences below and read whole rather
        // than for the rows §3 gives this command a flag for. That is `host.Limits()`'s rule two
        // paragraphs down applied to the other half of §7: the FS-12 §5 registry already refuses a
        // diagnose whose RENDLIO_MAX_SHEETS is unreadable, although a diagnose spends no such
        // ceiling, because a variable the host set wrong is wrong for every invocation.
        if (!ConvertOptionsReader.TryReadEnvironment(
                host,
                out EnvironmentOptions? environment,
                out UsageError? misconfigured))
        {
            return CliDiagnostics.Refuse(diagnostics, misconfigured);
        }

        // FS-10 §2's row, validated by the reader that owns it — §3 gives this command the same
        // row, and one row validated two ways would be two answers to whether a tag is accepted.
        if (ConvertOptionsReader.ForCulture(CliGrammar.Diagnose, commandLine) is { } inadmissible)
        {
            return CliDiagnostics.Refuse(diagnostics, inadmissible);
        }

        // The date a rule on TODAY() is read against (FS-04 §5.7). Without the flag it is the host's
        // today, and the same workbook can diagnose differently tomorrow.
        DateOnly referenceDate = host.Today;
        if (!ConvertOptionsReader.TryReadReferenceDate(
                CliGrammar.Diagnose, commandLine, ref referenceDate, out UsageError? undated))
        {
            return CliDiagnostics.Refuse(diagnostics, undated);
        }

        // FS-10 §4's exit-3 row wants "exactly what and the remedy", and a path that is not there is
        // the commonest of all. Reported before the engine is started so the message names the path
        // rather than a container guard's view of it.
        if (InputFile.Refuse(input) is { } absent)
        {
            return CliDiagnostics.Refuse(diagnostics, absent);
        }

        string? reportPath = commandLine.ValueOf(CliGrammar.ReportOption);
        if (reportPath is not null
            && ReportDestination.Refuse(reportPath) is { } refusal)
        {
            return CliDiagnostics.Refuse(
                diagnostics, new UsageError(refusal.Message, Remedy: ConvertCommand.Remedy.Destination));
        }

        // FS-10 §2, "A run never writes over its input": the report is the one file this command can
        // create, and it may not be the workbook it describes.
        if (PathCollision.Find(input, (CliGrammar.ReportOption, ReportDestination.Names(reportPath)))
            is { } collision)
        {
            return CliDiagnostics.Refuse(diagnostics, collision);
        }

        // FS-12 §5's registry after the environment, which is the one boundary read FS-12 gives the
        // host — so RENDLIO_TIMEOUT and the RENDLIO_MAX_* ceilings govern a diagnose exactly as they
        // govern a conversion. It is also the first thing here that can refuse the run before it
        // starts: §5 makes an unparseable override "a usage error, exit 3", and
        // LimitOverrideException's message already names the variable and its unit, which is FS-10
        // §4's "exactly what and the remedy" written for us.
        ResourceLimits limits;
        try
        {
            limits = host.Limits();
        }
        catch (LimitOverrideException failure)
        {
            return CliDiagnostics.Refuse(
                diagnostics, new UsageError(failure.Message, Remedy: ConvertCommand.Remedy.Override));
        }

        // The first time this command opens the file, and a different question from the one asked
        // above: a path can be there and still be unreadable — held exclusively by another process,
        // denied by an ACE or a mode, or gone in the moment between the two calls. FS-00 §10 forbids
        // all three surfacing as an unhandled crash, and none of them is a fault of the workbook, so
        // each is exit 3 naming the path.
        if (!InputFile.TryIdentify(
                input, limits.MaxFileSizeBytes, host, out InputInfo? identity, out UsageError? unreadable))
        {
            return CliDiagnostics.Refuse(diagnostics, unreadable);
        }

        return Inspect(
            diagnostics,
            input,
            reportPath,
            host,
            new ConversionRequest
            {
                Input = identity,
                Mode = ReportMode.Diagnose,
                Limits = limits,
                // All three §7 rows this build resolves, not only those §3 gives a flag. FS-10 §7.1
                // decides membership "per option row, once … Membership is a property of the row,
                // not of the value", and settles the inert case outright — `--dpi` under
                // `--format pdf` still enters. So "a diagnose resolves no font and recalculates
                // nothing" is not a reason to echo `[]` and `off` at a host that set the
                // variables; it is the same shape as the `dpi` this object already carries at its
                // default for a command with no `--dpi`. The FS-12 §5 rows settle it from inside
                // this very object: `limits` below carries RENDLIO_TIMEOUT and RENDLIO_MAX_MEMORY
                // into the echo although §3 gives this command neither flag, so two §7 variables
                // already reach it by the environment alone.
                //
                // No refusal comes with them, and that is deliberate rather than an omission.
                // FS-10 §2's "not available in this build" and FS-11 §3.8's milestone rejection
                // are both written about a *conversion* asking for the strict-v1 engine; a
                // diagnose is structure-only (FS-09 §5) and recalculates nothing, so it has not
                // asked. Refusing it would be a rule no FS states, in the one command FS-10 §3
                // exists to have people run when something is already wrong.
                Options = new ConvertOptions
                {
                    Culture = commandLine.ValueOf(CliGrammar.CultureOption)
                        ?? environment.Culture,
                    FontsDirs = environment.FontsDirs,
                    Recalculate = environment.Recalculate,
                    ReferenceDate = referenceDate,
                    Sandbox = host.Sandbox.IsEnabled,
                },
            });
    }

    private static int Inspect(
        TextWriter diagnostics,
        string input,
        string? reportPath,
        CliHost host,
        ConversionRequest request)
    {
        CompatibilityReport? emitted = null;
        ConversionOutcome outcome;

        try
        {
            outcome = ConversionEngine.ConvertFromConsole(
                request,
                WorkbookInspection.ForFile(input),
                report =>
                {
                    emitted = report;
                    ReportDestination.Write(diagnostics, reportPath, report, input);
                });
        }
        catch (Exception failure) when (ReportDestination.IsWriteFailure(failure))
        {
            // The run itself finished; what failed is the destination the user named for its
            // report, which makes this the invalid-usage half of FS-10 §4's exit 3 rather than an
            // engine fault. The verdict is lost with the report, and saying so is the honest
            // outcome — a diagnose whose report could not be written has not answered the question
            // it was asked.
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"the report could not be written to '{reportPath}': {failure.Message}",
                Remedy: ConvertCommand.Remedy.Destination
                    + ContainerHint.For(failure is UnauthorizedAccessException, host)));
        }

        if (emitted is not null)
        {
            // No output path: FS-10 §3 says a diagnose "never writes documents", so §6's arrow has
            // no operand and the headline takes its diagnose shape. FS-10 §3's option list gives
            // this command none of the three presentation flags, so they are convert's and the verbosity here is the default — FS-10 OPEN-14 carries the question
            // of whether §6's `--quiet` sentence was meant to reach a diagnose.
            CliDiagnostics.Summarize(
                diagnostics,
                emitted,
                new SummaryContext
                {
                    ReportPath = ReportDestination.Names(reportPath),
                    Glyphs = host.Glyphs,
                });
        }

        if (outcome.Failure is { } bug && outcome.Status == ReportStatus.Error)
        {
            // FS-10 §4's exit-5 row, for a failure the engine classified rather than one that
            // escaped — same message either way, so an operator cannot tell the two apart and does
            // not have to. The exit code is the outcome's, which is already 5.
            RendlioCli.Crash(diagnostics, bug);
        }

        return outcome.ExitCode;
    }
}
