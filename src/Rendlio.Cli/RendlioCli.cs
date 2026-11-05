using Rendlio.Engine;
using Rendlio.Licensing;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// The <c>rendlio</c> binary, as a function of its arguments and one writer. Routes the FS-10 §1
/// grammar, reports the FS-10 §4 usage errors, and prints the FS-10 §3 version banner.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stream discipline (FS-10 §1).</b> Every human and diagnostic line goes to the writer
/// <see cref="Run(IReadOnlyList{string}, TextWriter)"/> is handed — stderr in the real process —
/// and stdout stays byte-silent,
/// because stdout is reserved for document bytes under <c>-o -</c>. Nothing in this project reaches
/// standard output at all, which <c>StreamDisciplineTests</c> asserts at the source level:
/// a behavioural test can only show that stdout was silent for the cases it thought to try.
/// </para>
/// <para>
/// <b>Exit codes are never mapped here.</b> FS-09 §4 owns the status → code ladder and
/// <see cref="ReportStatusLadder.ToExitCode"/> is its one implementation, so a usage error exits
/// with whatever that ladder gives <see cref="ReportStatus.InvalidInput"/> rather than with a 3
/// typed into this file. The same ladder will carry a conversion's own verdict out.
/// </para>
/// <para>
/// <b>What this build does not do yet.</b> <c>convert</c> gets as far as accepting or refusing its
/// input — and, now, its licence — and then refuses too (<see cref="ConvertCommand"/>), because the
/// pipeline stages after MODEL do not exist. FS-10 §2 sets the precedent for a surface a build
/// cannot carry — <c>--recalculate strict-v1</c> "before M4/gate → exit 3 'not available in this
/// build'". The refusal is pinned by tests marked interim so the child that implements the command
/// replaces it deliberately rather than by noticing. <c>diagnose</c>, <c>license</c>,
/// <c>fonts list</c> and <c>version</c> are served in full: none of the four needs a stage after
/// MODEL.
/// </para>
/// </remarks>
public static class RendlioCli
{
    /// <summary>
    /// Runs the binary.
    /// </summary>
    /// <param name="args">The process arguments, without the executable name.</param>
    /// <param name="diagnostics">Where every human and diagnostic line goes (stderr).</param>
    /// <returns>The process exit code, from the FS-09 §4 ladder.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static int Run(IReadOnlyList<string> args, TextWriter diagnostics) =>
        Run(args, diagnostics, CliHost.Process());

    /// <summary>
    /// Runs the binary against a stated host context.
    /// </summary>
    /// <param name="args">The process arguments, without the executable name.</param>
    /// <param name="diagnostics">Where every human and diagnostic line goes (stderr).</param>
    /// <param name="host">
    /// What this run reads from outside its arguments — <see cref="CliHost.Process"/> in the real
    /// process. FS-00 §3 R4 keeps ambient state out of the engine; keeping it out of the routing as
    /// well is what lets a test drive a sandboxed run, a run on a stated date, or a run whose
    /// environment holds a malformed FS-12 §5 override, without setting a process-wide variable
    /// every other test in the assembly would then see.
    /// </param>
    /// <returns>The process exit code, from the FS-09 §4 ladder.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    public static int Run(IReadOnlyList<string> args, TextWriter diagnostics, CliHost host)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(host);

        // Every line this binary writes leaves through one wrapper, chosen once, here — which is
        // what makes each of the two promises below a property of the stream rather than of every
        // string in the project. Disposed although neither wrapper owns the stream it wraps:
        // TextWriter is IDisposable and CA2000 is an error in this repo, and neither closes its
        // inner writer, so the stream this process was handed is still open when Main returns.
        using TextWriter? wrapper = Wrapper(args, diagnostics, host);
        TextWriter sink = wrapper ?? diagnostics;

        try
        {
            return Route(args, sink, host);
        }
        catch (Exception bug)
        {
            // FS-10 §4's exit-5 row, as a last resort: "Bug. Message asks to file an issue with
            // --verbose log; never silently swallowed." FS-00 §10 is the rule behind it — a bug
            // surfaces as exit 5, not as an unhandled crash, which on .NET means a stack trace on
            // stderr and process exit 0xE0434352, a number that is none of §4's six.
            //
            // Deliberately blanket, and deliberately last. Every failure a command can *predict* is
            // refused where it happens, with the code §4 gives it: this is for the one nobody
            // predicted, and a filtered catch here would let exactly that one through. It cannot
            // hide a failing test either — the exit code is 5 and the message names the type.
            return Crash(sink, bug);
        }
    }

    /// <summary>
    /// The wrapper every line of this run leaves through, or <see langword="null"/> when the stream
    /// as handed is already what FS-10 asks for.
    /// </summary>
    /// <param name="args">The process arguments, read for FS-10 §2's <c>--log-json</c>.</param>
    /// <param name="diagnostics">The stream this process was handed.</param>
    /// <param name="host">What the run reads from outside its arguments.</param>
    /// <returns>The wrapper, or null.</returns>
    /// <remarks>
    /// <para>
    /// <b><c>--log-json</c> first, because it is the stronger claim.</b> FS-10 §2's row makes the
    /// whole of stderr "NDJSON events", so it replaces the fold rather than nesting inside it:
    /// <see cref="NdjsonLog"/>'s JSON escapes every non-ASCII character as <c>\uXXXX</c> already, so
    /// the stream is ASCII on the wire and lossless in the values — where folding first would put
    /// <see cref="AsciiWriter"/>'s transliterations inside the JSON strings and lose the bytes a
    /// machine consumer is reading them for.
    /// </para>
    /// <para>
    /// <b>Read off argv and not off the parse</b>, because the parse is what a usage error means
    /// failed: a worker that passes <c>--log-json</c> and mistypes another flag would otherwise get
    /// the one thing this row exists to prevent, human prose in a stream it parses a record at a
    /// time. The cost is that a value whose text is literally <c>--log-json</c> turns the stream on
    /// — and that is the direction to be wrong in, because over-detecting still yields well-formed
    /// NDJSON, where under-detecting breaks the consumer's parser.
    /// </para>
    /// <para>
    /// <b>Otherwise the fold, unless the console has been shown to carry §6's glyphs.</b>
    /// <see cref="AsciiWriter"/> is FS-10 §6's "plain ASCII fallback" applied to the whole stream,
    /// which is what a console that cannot carry <c>→</c> needs for the report prose as much as for
    /// the summary's markers. When <see cref="CliHost.Glyphs"/> says the console can, there is
    /// nothing to fold and the stream is written as handed.
    /// </para>
    /// </remarks>
    private static TextWriter? Wrapper(IReadOnlyList<string> args, TextWriter diagnostics, CliHost host)
    {
        if (args.Any(static argument =>
            string.Equals(argument, CliGrammar.LogJsonOption, StringComparison.Ordinal)))
        {
            return new NdjsonLog(diagnostics);
        }

        return host.Glyphs.IsUnicode ? null : new AsciiWriter(diagnostics);
    }

    /// <summary>Reports an unhandled failure as FS-10 §4's exit 5.</summary>
    /// <remarks>
    /// The type and the message, never the stack: FS-10 §4 asks the message to request an issue
    /// with a <c>--verbose</c> log, and a stack trace on stderr is not a remedy — it is what the
    /// log the message asks for is for. Shared with the diagnose path, which reports the same way
    /// for a failure the engine classified rather than one that escaped.
    /// </remarks>
    internal static int Crash(TextWriter diagnostics, Exception bug)
    {
        diagnostics.WriteLine(
            $"{CliGrammar.Binary}: internal error ({bug.GetType().Name}: {bug.Message}). "
            + $"Please file an issue at {Usage.DocsLink} with the input that produced it.");
        return ReportStatus.Error.ToExitCode();
    }

    private static int Route(IReadOnlyList<string> args, TextWriter diagnostics, CliHost host)
    {
        if (args.Count == 0)
        {
            return Refuse(diagnostics, new UsageError("no command given"));
        }

        string first = args[0];

        // FS-10 §1 keeps exactly one thing valid without the product segment.
        if (string.Equals(first, CliGrammar.VersionFlag, StringComparison.Ordinal))
        {
            return args.Count == 1
                ? Banner(diagnostics)
                : Refuse(diagnostics, new UsageError(
                    $"'{CliGrammar.VersionFlag}' takes no arguments; did you mean "
                    + $"'{CliGrammar.Binary} {CliGrammar.ProductSegment} <command>'?"));
        }

        if (!string.Equals(first, CliGrammar.ProductSegment, StringComparison.Ordinal))
        {
            // The likeliest way to land here is the pre-A2 grammar — `rendlio convert ...` — so the
            // message names the missing segment rather than only rejecting the token.
            return Refuse(diagnostics, new UsageError(
                CliGrammar.IsCommand(first)
                    ? $"'{first}' is a command of '{CliGrammar.Binary} {CliGrammar.ProductSegment}': "
                        + $"write '{CliGrammar.Binary} {CliGrammar.ProductSegment} {first} ...'"
                    : $"unknown argument '{first}'"));
        }

        if (args.Count == 1)
        {
            return Refuse(diagnostics, new UsageError(
                $"'{CliGrammar.ProductSegment}' names the product, not a command"));
        }

        string command = args[1];
        IReadOnlyList<string> rest = [.. args.Skip(2)];

        // The NDJSON stream's opening record, once the run has a command to name. Guarded by the
        // grammar so an unknown token is refused as one rather than announced as a command that is
        // about to start.
        if (CliGrammar.IsCommand(command) && diagnostics is NdjsonLog log)
        {
            log.Start(command);
        }

        return command switch
        {
            CliGrammar.Version => Version(diagnostics, rest),
            CliGrammar.Convert => Convert(diagnostics, rest, host),
            CliGrammar.Diagnose => DiagnoseCommand.Run(diagnostics, rest, host),
            CliGrammar.Fonts => FontsCommand.Run(diagnostics, rest, host.Sandbox),
            CliGrammar.License => LicenseCommand.Run(diagnostics, rest, host),
            _ => Refuse(diagnostics, new UsageError($"unknown command '{command}'")),
        };
    }

    private static int Version(TextWriter diagnostics, IReadOnlyList<string> rest)
    {
        if (!CommandLineParser.TryParse(
                CliGrammar.Version,
                CliGrammar.VersionOptionTable,
                rest,
                out ParsedCommandLine? commandLine,
                out UsageError? error))
        {
            return Refuse(diagnostics, error);
        }

        if (commandLine.Arguments.Count > 0)
        {
            return Refuse(diagnostics, new UsageError(
                $"unexpected argument '{commandLine.Arguments[0]}'; "
                + $"'{CliGrammar.ProductSegment} {CliGrammar.Version}' takes options only",
                CliGrammar.Version));
        }

        // FS-10 §3: the banner, `irVersion` and `reportSchemaVersion`, or the same facts as one
        // JSON object. Both shapes are VersionBanner's, so `rendlio --version` and
        // `rendlio sheets version` cannot come to disagree about what this build is.
        if (commandLine.Has(CliGrammar.JsonOption))
        {
            diagnostics.WriteLine(VersionBanner.Json());
            return ReportStatus.Success.ToExitCode();
        }

        foreach (string line in VersionBanner.Lines)
        {
            diagnostics.WriteLine(line);
        }

        return ReportStatus.Success.ToExitCode();
    }

    private static int Banner(TextWriter diagnostics)
    {
        diagnostics.WriteLine(VersionBanner.Line);
        return ReportStatus.Success.ToExitCode();
    }

    private static int Convert(TextWriter diagnostics, IReadOnlyList<string> rest, CliHost host)
    {
        if (!CommandLineParser.TryParse(
                CliGrammar.Convert,
                CliGrammar.ConvertOptionTable,
                rest,
                out ParsedCommandLine? commandLine,
                out UsageError? error))
        {
            return Refuse(diagnostics, error);
        }

        // The grammar's own required arguments, before anything a later child owns. FS-10 §2 writes
        // the command as `convert <input> -o <output> [options]`, so all three of these are usage
        // errors whatever the conversion itself will one day do with them.
        if (commandLine.Arguments.Count == 0)
        {
            return Refuse(diagnostics, new UsageError(
                $"'{CliGrammar.Convert}' requires an input: a path to an .xlsx or .xlsm file, or "
                + $"'{CliGrammar.StreamToken}' to read stdin",
                CliGrammar.Convert));
        }

        if (commandLine.Arguments.Count > 1)
        {
            return Refuse(diagnostics, new UsageError(
                $"unexpected argument '{commandLine.Arguments[1]}'; "
                + $"'{CliGrammar.Convert}' takes one input",
                CliGrammar.Convert));
        }

        if (!commandLine.Has(CliGrammar.OutputOption))
        {
            return Refuse(diagnostics, new UsageError(
                $"'{CliGrammar.Convert}' requires an output: "
                + $"'{CliGrammar.ShortOutputOption} <path>', or "
                + $"'{CliGrammar.ShortOutputOption} {CliGrammar.StreamToken}' to write stdout",
                CliGrammar.Convert));
        }

        // FS-12 §16, before any value is read and long before the input is opened: a sandboxed host
        // that asked for a font directory or the strict-v1 engine has widened the attack surface
        // the sandbox exists to close, and the run is refused rather than hardened. Ahead of the
        // value checks below because the deny-list is about the option that was asked for, not
        // about whether its value was well formed — and because a refusal that read the workbook
        // first would have done the work the sandbox exists to avoid.
        if (SandboxRefusal.For(host.Sandbox, commandLine) is { Count: > 0 } refusals)
        {
            return SandboxRefusal.Refuse(diagnostics, refusals);
        }

        // Every FS-10 §2 value the table admits, before anything is opened: a flag the user
        // mistyped is wrong whatever the input turns out to be, and reading the file first would
        // report the file's problem for a command line that was never going to run. The same
        // ordering the `--timeout` row already has.
        if (!ConvertOptionsReader.TryRead(
                commandLine,
                host,
                out ConvertOptions? options,
                out UsageError? inadmissible))
        {
            return Refuse(diagnostics, inadmissible);
        }

        string? licenseValue = commandLine.ValueOf(LicenseProbe.CommandLineOption);

        // §2's own cell for this row — "path | community" — applied where every other row's value
        // check is applied: before anything is opened. An empty value is the one thing the cell does
        // not admit, and ignoring it would ignore a flag the user typed.
        if (LicenseGate.Inadmissible(licenseValue) is UsageError malformed)
        {
            return Refuse(diagnostics, malformed);
        }

        // FS-10 §5, before the input is opened and after every value the option table admits: the
        // licence is an input (FS-15 §12) and an invalid explicit one is exit 3 with "no conversion
        // attempted", so it is resolved here rather than inside the run. After the reader because a
        // flag the user mistyped is wrong whatever the licence turns out to be, and §2's table order
        // puts `--license` below every row the reader owns.
        if (!LicenseGate.TryResolve(
                host,
                licenseValue,
                LicenseGate.Remedy.ForConvert,
                out LicenseOutcome? license,
                out LicenseRefusal? unlicensed))
        {
            return LicenseGate.Refuse(diagnostics, unlicensed);
        }

        // Past the grammar. What the command line asked for is now the run's business, and the
        // exit code comes back from FS-09 §4's ladder applied to that run — not from this file.
        return ConvertCommand.Run(
            diagnostics,
            commandLine,
            options with { LicenseMode = LicenseModes.For(license) },
            license,
            host).ExitCode;
    }

    private static int Refuse(TextWriter diagnostics, UsageError error) =>
        CliDiagnostics.Refuse(diagnostics, error);
}
