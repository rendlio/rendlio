using System.Security.Cryptography;
using Rendlio.Engine;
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
/// <b>What this build does.</b> It resolves the run's FS-12 §5 limits, establishes the input's
/// FS-09 §2 identity, and runs the FS-12 §10 output protocol over an <b>input-acceptance</b> body:
/// the guarded container walk (FS-12 §3.1) and the workbook part (FS-01 §4.1). That is enough to
/// answer two rows of the FS-10 §4 exit-code table for real — <b>exit 3</b> when the input is not
/// a workbook this engine accepts, and <b>exit 4</b> when a resource limit trips — and the code it
/// returns is the report's own <see cref="ConversionResult.ExitCode"/> rather than a literal typed
/// here.
/// </para>
/// <para>
/// <b>What it does not do, and why it still refuses.</b> The FS-00 §3 stages after the workbook
/// model do not exist in this tree: <c>Rendlio.Layout</c> publishes <c>ILayoutEngine</c> with no
/// implementation, and <c>Rendlio.Render.Pdf</c> holds no code at all. So an input this engine
/// accepts still produces no document, and the invocation is refused with FS-10 §2's own wording
/// for a surface a build does not carry — the <c>--recalculate strict-v1</c> row's "not available
/// in this build", exit 3. <b>No report is emitted on that branch</b>, deliberately: FS-10 §4's
/// scripting contract is that exit ≤ 2 means the document exists, and a report claiming
/// <c>success</c> for a run that wrote nothing would be the one lie the whole report exists to
/// prevent. A refusal is not a conversion, so there is nothing for it to disagree with.
/// </para>
/// <para>
/// <b>Which options this build honours.</b> Three groups, reaching the run three ways. The two
/// FS-10 §2 rows that are also FS-12 §5 limits — <c>--timeout</c> and <c>--max-memory</c>, with
/// the <c>RENDLIO_*</c> variables behind them — are resolved here, because they are the only rows
/// that can change the answer to "is this an input this engine accepts". The format and selection
/// rows and the font, culture and recalculation rows are read by
/// <see cref="ConvertOptionsReader"/> before this method is reached, refused there when the value
/// is one §2 does not admit, and carried in on <see cref="ConversionRequest.Options"/> so the
/// FS-10 §7.1 echo a terminal run seals is this run's own. <c>--sheets</c> needs both halves: its
/// value comes off argv, and whether a name is <em>known</em> is a question about the workbook, so
/// it is asked below.
/// </para>
/// <para>
/// <b>What the echo still does not carry.</b> The rows no front has landed —
/// <c>--deterministic</c> and <c>--license</c> — stay at <see cref="ConvertOptions"/>' defaults,
/// which is what a report would say the run used. Nothing can observe it today (<c>--report</c> is
/// unwired and no echo reaches stderr), and each of those fronts wires its own row into
/// <see cref="ConvertOptionsReader"/> rather than into this file.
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
    /// <returns>The outcome.</returns>
    internal static ConvertOutcome Run(
        TextWriter diagnostics,
        ParsedCommandLine commandLine,
        ConvertOptions options)
    {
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
                + $"'{CliGrammar.RecalculateOption}={RecalcMode.Off.ToToken()}', which is the default."));
        }

        string input = commandLine.Arguments[0];

        if (string.Equals(input, CliGrammar.StreamToken, StringComparison.Ordinal))
        {
            // FS-10 §2 buffers stdin to a guarded temp file under the FS-12 limits. That buffering
            // is F-PARSE-cli-stdin-stdout's own work and is not written here; refusing is what
            // keeps this build from reporting on a stream it never opened.
            return Refused(NotInThisBuild(
                diagnostics,
                $"reading the input from '{CliGrammar.StreamToken}' (standard input)",
                "Piping a workbook in is the stdin half of the convert grammar; it arrives with "
                + "the streaming command."));
        }

        ResourceLimits limits;
        try
        {
            // FS-10 §7's precedence, left to right: the FS-12 §5 defaults, then the RENDLIO_*
            // variables, then the two flags §2 gives those rows. FromProcessEnvironment is the one
            // ambient read a conversion makes, and the host is where FS-00 §3 R4 puts it.
            limits = ResourceLimits.FromProcessEnvironment()
                .WithMaxMemoryFlag(commandLine.ValueOf(ResourceLimits.MaxMemoryFlag))
                .WithTimeoutFlag(commandLine.ValueOf(ResourceLimits.TimeoutFlag));
        }
        catch (LimitOverrideException exception)
        {
            // FS-12 §5 makes a limit that cannot be read a usage error, never a run that quietly
            // proceeds without the cap that was asked for.
            return Refused(Refuse(diagnostics, exception.Message, Remedy.Override));
        }

        InputInfo identity;
        try
        {
            identity = Identify(input);
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
        {
            // Not the engine's refusal and not one of FS-09 §4's terminal conditions: the run
            // never began, because there was nothing to hand it. FS-10 §4 puts it on the same row
            // as a usage error, which is where the message and the exit code come from.
            return Refused(Refuse(diagnostics, $"cannot read '{input}': {exception.Message}", Remedy.Path));
        }

        // Filled by the body below, and read after it: FS-10 §2's `--sheets` filter matches the
        // workbook's sheet names, and this is the only way out of a pipeline delegate whose shape
        // the engine fixes.
        List<string> sheetNames = [];

        // The report is not emitted anywhere: `--report` is unwired, and the FS-12 §10.4 report of
        // a run that ends in a terminal condition leaves on the outcome, where Describe reads it.
        // Ignoring it here is what ConversionEngine's `emitReport` documents for "the host only
        // wants the stderr summary", and it is what keeps the accepted-input branch below from
        // publishing a report for a run that wrote nothing.
        ConversionOutcome outcome = ConversionEngine.ConvertFromConsole(
            new ConversionRequest
            {
                Input = identity,
                Options = options,
                Limits = limits,
            },
            (context, _) => AcceptInput(input, context, sheetNames),
            static _ => { });

        if (outcome.Failure is null)
        {
            // FS-10 §2's "unknown name → exit 3", now that there is a workbook for a name to be
            // unknown to. Ahead of the build's own refusal, because what is wrong is a value the
            // user typed, and "this build cannot convert" is not what is wrong with it.
            if (ConvertOptionsReader.ForWorkbook(options, sheetNames) is UsageError unknownSheet)
            {
                return Refused(Refuse(diagnostics, unknownSheet.Message, Remedy.Sheet));
            }

            // The input is one this engine accepts, and there is still no renderer behind it.
            return Refused(NotInThisBuild(
                diagnostics,
                $"'{CliGrammar.ProductSegment} {CliGrammar.Convert}'",
                "The workbook was read and accepted; this build carries no layout stage and no "
                + "output stage, so no document was written."));
        }

        Describe(diagnostics, outcome);
        return new ConvertOutcome(outcome.ExitCode, outcome.Report);
    }

    /// <summary>
    /// The input-acceptance body: the guarded container walk and the workbook part, between the
    /// stage checkpoints FS-12 §6 item 1 requires.
    /// </summary>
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
        string path,
        ConversionContext context,
        List<string> sheetNames)
    {
        context.Governor.RunStage(PipelineStage.Parse, () =>
        {
            using var package = GuardedPackage.Open(path, context.Governor);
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
    /// FS-09 §2's <c>input</c> block for a file: the SHA-256 of the bytes, their length, and the
    /// file name — which §2 omits only for stdin.
    /// </summary>
    /// <remarks>
    /// The hash is taken before the run because the envelope carries it into a report that FS-12
    /// §10.4 produces however the run ends, including for an input the FS-12 §3.1 step 1 size
    /// ceiling refuses. Streamed rather than buffered: the ceiling is enforced inside the run, so
    /// this read must stay bounded in memory for an input above it.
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
    /// <remarks>
    /// The usage block is deliberately not printed: nothing the user typed was wrong, so there is
    /// no remedy in it.
    /// </remarks>
    private static int NotInThisBuild(TextWriter diagnostics, string what, string detail) =>
        Refuse(diagnostics, $"{what} is not available in this build.", detail);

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
