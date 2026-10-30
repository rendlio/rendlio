using Rendlio.Ooxml;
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
        Run(args, diagnostics, SandboxPolicy.Current, DateOnly.FromDateTime(DateTime.UtcNow));

    /// <summary>
    /// Runs the binary with the two host-resolved values supplied.
    /// </summary>
    /// <param name="args">The process arguments, without the executable name.</param>
    /// <param name="diagnostics">Where every human and diagnostic line goes (stderr).</param>
    /// <param name="sandbox">
    /// The FS-12 §16 policy for this process — <see cref="SandboxPolicy.Current"/> in the real one.
    /// </param>
    /// <param name="today">
    /// Today's date in UTC, which FS-10 §2 makes <c>--reference-date</c>'s default.
    /// </param>
    /// <returns>The process exit code, from the FS-09 §4 ladder.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    /// <remarks>
    /// The two boundary reads — the environment and the clock — are the host's, and this overload
    /// is where they arrive as values. FS-00 §3 R4 keeps both out of the engine; keeping them out
    /// of the routing as well is what lets a test drive a sandboxed run, or a run on a stated date,
    /// without setting a process-wide variable that every other test in the assembly would then see.
    /// </remarks>
    public static int Run(
        IReadOnlyList<string> args,
        TextWriter diagnostics,
        SandboxPolicy sandbox,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(sandbox);

        // Everything below writes through the fold, so the ASCII promise is a property of the one
        // way out rather than of every string in the project — which stopped being enough the
        // moment the FS-10 §6 summary began printing other modules' prose. See AsciiWriter.
        //
        // Disposed although it owns nothing: TextWriter is IDisposable and CA2000 is an error in
        // this repo. AsciiWriter does not close the writer it wraps, so the stream this process was
        // handed is still open when Main returns.
        using var folded = new AsciiWriter(diagnostics);
        return Route(args, folded, sandbox, today);
    }

    private static int Route(
        IReadOnlyList<string> args,
        TextWriter diagnostics,
        SandboxPolicy sandbox,
        DateOnly today)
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
            CliGrammar.Convert => Convert(diagnostics, rest),
            CliGrammar.Diagnose => DiagnoseCommand.Run(diagnostics, rest, sandbox, today),
            CliGrammar.Fonts => FontsCommand.Run(diagnostics, rest, sandbox),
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

    private static int Convert(TextWriter diagnostics, IReadOnlyList<string> rest)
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

        // Past the grammar. What the command line asked for is now the run's business, and the
        // exit code comes back from FS-09 §4's ladder applied to that run — not from this file.
        return ConvertCommand.Run(diagnostics, commandLine).ExitCode;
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
