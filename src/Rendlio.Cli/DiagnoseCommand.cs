using System.Security.Cryptography;
using Rendlio.Engine;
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
    /// Verbatim from <c>apps/stub-cli</c>, which the CLI-conformance suite runs against this
    /// binary's contract (row T13): the two binaries have to refuse the same thing the same way, or
    /// swap day is a diff in a message rather than a passing suite.
    /// </remarks>
    public const string OutputRefusal = "diagnose never writes documents (FS-10 section 3)";

    /// <summary>
    /// Runs <c>diagnose</c>.
    /// </summary>
    /// <param name="diagnostics">Where human text goes — stderr, per FS-10 §1.</param>
    /// <param name="rest">The tokens after <c>diagnose</c>.</param>
    /// <param name="sandbox">The run's FS-12 §16 policy.</param>
    /// <param name="today">
    /// The date FS-10 §2 makes <c>--reference-date</c>'s default, "today UTC". Resolved by the
    /// host and passed in, because engine code may not read a clock (FS-00 §3 R4) and FS-10 §7.1
    /// requires the options echo to carry an effective value rather than a null.
    /// </param>
    /// <returns>The FS-09 §4 exit code for the run, or the usage code when it never started.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    public static int Run(
        TextWriter diagnostics,
        IReadOnlyList<string> rest,
        SandboxPolicy sandbox,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(rest);
        ArgumentNullException.ThrowIfNull(sandbox);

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

        if (commandLine.ValueOf(CliGrammar.CultureOption) is { Length: 0 })
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"option '{CliGrammar.CultureOption}' needs a BCP-47 tag, not an empty value",
                CliGrammar.Diagnose));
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

        return Inspect(diagnostics, input, reportPath, commandLine, sandbox, today);
    }

    private static int Inspect(
        TextWriter diagnostics,
        string input,
        string? reportPath,
        ParsedCommandLine commandLine,
        SandboxPolicy sandbox,
        DateOnly today)
    {
        var request = new ConversionRequest
        {
            Input = Identify(input),
            Mode = ReportMode.Diagnose,

            // FS-12 §5's registry after the environment, which is the one boundary read FS-12
            // gives the host — so RENDLIO_TIMEOUT and the RENDLIO_MAX_* ceilings govern a diagnose
            // exactly as they govern a conversion.
            Limits = ResourceLimits.FromProcessEnvironment(),
            Options = new ConvertOptions
            {
                Culture = commandLine.ValueOf(CliGrammar.CultureOption) ?? ConvertOptions.DefaultCulture,
                ReferenceDate = today,
                Sandbox = sandbox.IsEnabled,
            },
        };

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
            HumanSummary.Write(diagnostics, emitted, ReportDestination.Names(reportPath));
        }

        if (outcome.Failure is { } bug && outcome.Status == ReportStatus.Error)
        {
            // FS-10 §4's exit-5 row: "Message asks to file an issue with --verbose log; never
            // silently swallowed." The type and message, not the stack: a stack on stderr is not a
            // remedy, and the report beside it carries the verdict.
            diagnostics.WriteLine(
                $"{CliGrammar.Binary}: internal error ({bug.GetType().Name}: {bug.Message}). "
                + "Please file an issue at rendlio.com/docs with the input that produced it.");
        }

        return outcome.ExitCode;
    }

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
