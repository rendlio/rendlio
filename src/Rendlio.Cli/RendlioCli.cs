using Rendlio.Engine;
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
/// <b>What this build does not do yet.</b> <c>license</c> parses and then refuses, and
/// <c>convert</c> gets as far as accepting or refusing its input and then refuses too
/// (<see cref="ConvertCommand"/>), because the pipeline stages after MODEL do not exist. FS-10
/// §2 sets the precedent for a surface a build cannot carry — <c>--recalculate strict-v1</c>
/// "before M4/gate → exit 3 'not available in this build'". The refusals are pinned by tests marked
/// interim so the children that implement each command replace them deliberately rather than by
/// noticing. <c>diagnose</c>, <c>fonts list</c> and <c>version</c> are served in full: none of the
/// three needs a stage after MODEL.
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

        // Everything below writes through the fold, so the ASCII promise is a property of the one
        // way out rather than of every string in the project — which stopped being enough the
        // moment the FS-10 §6 summary began printing other modules' prose. See AsciiWriter.
        //
        // Disposed although it owns nothing: TextWriter is IDisposable and CA2000 is an error in
        // this repo. AsciiWriter does not close the writer it wraps, so the stream this process was
        // handed is still open when Main returns.
        using var folded = new AsciiWriter(diagnostics);

        try
        {
            return Route(args, folded, host);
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
            return Crash(folded, bug);
        }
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

        return command switch
        {
            CliGrammar.Version => Version(diagnostics, rest),
            CliGrammar.Convert => Convert(diagnostics, rest, host),
            CliGrammar.Diagnose => DiagnoseCommand.Run(diagnostics, rest, host),
            CliGrammar.Fonts => FontsCommand.Run(diagnostics, rest, host.Sandbox),
            CliGrammar.License => NotInThisBuild(diagnostics, command),
            _ => Refuse(diagnostics, new UsageError($"unknown command '{command}'")),
        };
    }

    /// <summary>The exit code FS-09 §4 gives an invalid input or an invalid usage.</summary>
    private static int InvalidUsage => CliDiagnostics.InvalidUsage;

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

        // Past the grammar. What the command line asked for is now the run's business, and the
        // exit code comes back from FS-09 §4's ladder applied to that run — not from this file.
        return ConvertCommand.Run(diagnostics, commandLine, options, host).ExitCode;
    }

    /// <summary>
    /// The interim refusal: the command line was well formed and this build cannot serve it.
    /// </summary>
    /// <remarks>
    /// Exit 3 and the wording "not available in this build" are FS-10 §2's own, from the
    /// <c>--recalculate strict-v1</c> row — the one case FS-10 already defines for a surface the
    /// build does not carry. The usage block is deliberately not printed: nothing the user typed was
    /// wrong, so there is no remedy in it.
    /// </remarks>
    private static int NotInThisBuild(TextWriter diagnostics, string command)
    {
        diagnostics.WriteLine(
            $"{CliGrammar.Binary}: '{CliGrammar.ProductSegment} {command}' is not available in this "
            + "build.");
        diagnostics.WriteLine(
            $"  This build serves the command grammar, its usage errors and "
            + $"'{CliGrammar.Binary} {CliGrammar.VersionFlag}'. Run that to see which build it is.");
        return InvalidUsage;
    }

    private static int Refuse(TextWriter diagnostics, UsageError error) =>
        CliDiagnostics.Refuse(diagnostics, error);
}
