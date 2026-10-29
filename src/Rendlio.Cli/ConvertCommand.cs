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
/// <b>Which options this build honours.</b> Only the two FS-10 §2 rows that are also FS-12 §5
/// limits — <c>--timeout</c> and <c>--max-memory</c> — together with the <c>RENDLIO_*</c>
/// variables behind them, because those are the only rows that can change the answer to "is this
/// an input this engine accepts". Every other row selects or shapes a document, and this build
/// writes none; nothing is silently approximated by not reading them, because the invocation
/// refuses either way.
/// </para>
/// </remarks>
internal static class ConvertCommand
{
    /// <summary>Runs the command against an already-parsed command line.</summary>
    /// <param name="diagnostics">Where every human line goes (FS-10 §1: stderr).</param>
    /// <param name="commandLine">The parse, with the grammar's own requirements already checked.</param>
    /// <returns>The outcome.</returns>
    internal static ConvertOutcome Run(TextWriter diagnostics, ParsedCommandLine commandLine)
    {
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

        CompatibilityReport? unrendered = null;
        ConversionOutcome outcome = ConversionEngine.ConvertFromConsole(
            new ConversionRequest
            {
                Input = identity,
                Limits = limits,
            },
            (context, _) => AcceptInput(input, context),
            report => unrendered = report);

        if (outcome.Failure is null)
        {
            // The input is one this engine accepts, and there is still no renderer behind it.
            // `unrendered` is dropped rather than emitted anywhere — see the type's remarks.
            _ = unrendered;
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
    private static ReportEnvelope AcceptInput(string path, ConversionContext context)
    {
        context.Governor.RunStage(PipelineStage.Parse, () =>
        {
            using var package = GuardedPackage.Open(path, context.Governor);
            var graph = OpcPartGraph.Build(package, context.Governor, context.Report);
            _ = WorkbookReader.Read(package, graph, context.Governor, context.Report);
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
    /// <remarks>
    /// The <em>what</em> is the report's own entry for the cause, so the CLI and the report cannot
    /// describe one failure two ways. The <em>remedy</em> is chosen from the run's FS-09 §4 status
    /// — one line per row of the FS-10 §4 table this build can reach — rather than per warning
    /// code, which would be a table FS-10 does not state.
    /// </remarks>
    private static void Describe(TextWriter diagnostics, ConversionOutcome outcome)
    {
        // A guard names its own cause, which is the exact entry to print: a run refused by a
        // limit can also carry unrelated warnings recorded before the breach, and the one the user
        // needs is the one that ended the run.
        string? cause = (outcome.Failure as ContainerGuardException)?.Fault.Code;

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

        diagnostics.WriteLine("  " + outcome.Status switch
        {
            ReportStatus.InvalidInput => Remedy.Input,
            ReportStatus.ResourceLimit => Remedy.Limit,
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
    private static class Remedy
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

        /// <summary>Exit 3, an FS-12 §5 limit override could not be read.</summary>
        internal const string Override =
            "Pass a positive whole number, or drop the option to run without that cap.";

        /// <summary>Exit 4 — "message names the limit and the override env/flag".</summary>
        internal const string Limit =
            "The limit is named above. Raise it with that limit's RENDLIO_MAX_* variable, or with "
            + ResourceLimits.MaxMemoryFlag + " / " + ResourceLimits.TimeoutFlag
            + ", or convert a smaller workbook.";

        /// <summary>Exit 5 — "Message asks to file an issue".</summary>
        internal const string Bug =
            "This is a bug in Rendlio Sheets rather than a problem with the input. Please file an "
            + "issue at rendlio.com with the command line and this message.";
    }
}
