using System.Security.Cryptography;
using Rendlio.Engine;
using Rendlio.Licensing;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// <c>rendlio sheets diagnose &lt;input&gt; [--report &lt;path|-&gt;] [--culture …]</c> — FS-10 §3
/// and FS-09 §5.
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

        // Parsed against §3's two rows plus §2's output row, which §3 does not give this command.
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
            // FS-10 §2 defines `-` as stdin for a conversion and requires the bytes to be buffered
            // to a guarded temp file; that buffering is the convert path's and does not exist yet.
            // Refused with §2's own wording for a surface this build does not carry rather than
            // read into memory without the guard §2 asks for.
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"reading the workbook from stdin ('{CliGrammar.StreamToken}') is not available in "
                + $"this build; give '{CliGrammar.Diagnose}' a file path"));
        }

        // FS-12 §16, before any value is read and long before the input is opened — `convert`'s
        // ordering and `convert`'s reason. The command line cannot carry a denied option (FS-10 §3
        // gives this command --report and --culture, and neither is a deny-list row), but the
        // environment can: RENDLIO_FONTS_DIR and RENDLIO_RECALCULATE are §16 rows that now reach
        // the options below, so a sandboxed diagnose has to answer for them exactly as a sandboxed
        // conversion does. Without this, the report of a sandboxed run would echo user font
        // directories the sandbox exists to make unreachable (§12.4).
        if (SandboxRefusal.For(host.Sandbox, commandLine, host) is { Count: > 0 } refusals)
        {
            return SandboxRefusal.Refuse(diagnostics, refusals);
        }

        // FS-10 §7's environment layer, ahead of the argv occurrences below and read whole rather
        // than for the one row §3 gives this command a flag for. That is `host.Limits()`'s rule two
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

        if (!File.Exists(input))
        {
            // FS-10 §4's exit-3 row wants "exactly what and the remedy", and a path that is not
            // there is the commonest of all. Reported before the engine is started so the message
            // names the path rather than a container guard's view of it.
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"no file at '{input}'; '{CliGrammar.Diagnose}' takes a path to an .xlsx or .xlsm "
                + "file"));
        }

        string? reportPath = commandLine.ValueOf(CliGrammar.ReportOption);
        if (reportPath is not null
            && ReportDestination.Refuse(reportPath) is { } refusal)
        {
            return CliDiagnostics.Refuse(diagnostics, refusal);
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
            return CliDiagnostics.Refuse(diagnostics, new UsageError(failure.Message));
        }

        // The first time this command opens the file, and a different question from the one
        // File.Exists answered above: a path can be there and still be unreadable — held exclusively
        // by another process, denied by an ACE or a mode, or gone in the moment between the two
        // calls. FS-00 §10 forbids all three surfacing as an unhandled crash, and none of them is a
        // fault of the workbook, so each is exit 3 naming the path.
        InputInfo identity;
        try
        {
            identity = Identify(input);
        }
        catch (Exception failure) when (IsUnreadableInput(failure))
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"'{input}' could not be read: {failure.Message}"));
        }

        // FS-10 §7.1's licenseMode row, for the one command in this build that actually writes a
        // report to a file. §7.1 admits every §2/§7 row "with its effective value", and says of a
        // null in a completed run that it "is a defect, as for `referenceDate`" — the sibling row
        // filled two lines below from host.Today for exactly that reason. A diagnose run has an
        // effective licence mode whether or not it renders anything: FS-15 §4's discovery is a
        // property of the host, not of what the run writes.
        //
        // FS-10 §3 gives this command no `--license` row, so the explicit path is null and only
        // items 2-4 of the order are read. An Invalid outcome from item 2's variable still refuses
        // the run — FS-15 §5 step 9 says "exit 3 in the CLI" without qualifying the command, and the
        // one command it is qualified for is `license info`, by §10's own "exit 0 always".
        if (!LicenseGate.TryResolve(
                host,
                license: null,
                LicenseGate.Remedy.ForDiagnose,
                out LicenseOutcome? license,
                out LicenseRefusal? unlicensed))
        {
            return LicenseGate.Refuse(diagnostics, unlicensed);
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
                // All three §7 rows this build resolves, not the one §3 gives a flag. FS-10 §7.1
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
                    ReferenceDate = host.Today,
                    LicenseMode = LicenseModes.For(license),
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
                    ReportDestination.Write(diagnostics, reportPath, report);
                });
        }
        catch (Exception failure) when (ReportDestination.IsWriteFailure(failure))
        {
            // The run itself finished; what failed is the destination the user named for its
            // report, which makes this the invalid-usage half of FS-10 §4's exit 3 rather than an
            // engine fault. The verdict is lost with the report, and saying so is the honest
            // outcome — a diagnose whose report could not be written has not answered the question
            // it was asked.
            diagnostics.WriteLine(
                $"{CliGrammar.Binary}: the report could not be written to '{reportPath}': "
                + failure.Message);
            return CliDiagnostics.InvalidUsage;
        }

        if (emitted is not null)
        {
            // No output path: FS-10 §3 says a diagnose "never writes documents", so §6's arrow has
            // no operand and the headline takes its diagnose shape. FS-10 §3's option list gives
            // this command `--report` and `--culture` only, so the three presentation flags are
            // convert's and the verbosity here is the default — FS-10 OPEN-14 carries the question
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

    /// <summary>
    /// Whether a failure is one of opening the input rather than of reading the workbook inside it.
    /// </summary>
    /// <param name="failure">The exception <see cref="Identify"/> raised.</param>
    /// <returns>Whether it names a file this process could not open.</returns>
    /// <remarks>
    /// <para>
    /// The two types <see cref="File.OpenRead(string)"/> raises for the three causes that are
    /// reachable after <see cref="File.Exists(string)"/> has already said yes: an exclusive lock and
    /// the check-then-open race are <see cref="IOException"/> (which
    /// <see cref="FileNotFoundException"/> derives from), and a denied read is
    /// <see cref="UnauthorizedAccessException"/>, which does not.
    /// </para>
    /// <para>
    /// Named rather than written inline in the <c>when</c> clause because the two platforms this
    /// repo gates on cannot both produce the same cause: an exclusive lock refuses on Windows and
    /// is advisory on Linux (<c>docs/DEVELOPMENT.md</c> §6 row 4), and the Linux gate runs as
    /// root, so a mode of <c>000</c> does not bite there either. The end-to-end refusal is
    /// therefore asserted where a cause exists, and this predicate — which is the whole of the
    /// classification — is asserted everywhere.
    /// </para>
    /// </remarks>
    internal static bool IsUnreadableInput(Exception failure) =>
        failure is IOException or UnauthorizedAccessException;

    /// <summary>
    /// The input's identity for FS-09 §2: SHA-256 of the bytes, their length, and the file name.
    /// </summary>
    /// <remarks>
    /// Streamed rather than read into an array: the hash is over the whole file, which is the
    /// largest thing a run touches, and there is no reason for the host to hold it while the engine
    /// reads it again through its own guards. The file <em>name</em> and never the path — FS-09 §2
    /// carries a name, and a path would put the caller's directory layout in the report.
    /// </remarks>
    private static InputInfo Identify(string path)
    {
        using FileStream bytes = File.OpenRead(path);
        string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return new InputInfo(digest, bytes.Length, Path.GetFileName(path));
    }
}
