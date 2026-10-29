using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// The <c>rendlio</c> binary, as a function of its arguments and one writer. Routes the FS-10 §1
/// grammar, reports the FS-10 §4 usage errors, and prints the FS-10 §3 version banner.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stream discipline (FS-10 §1).</b> Every human and diagnostic line goes to the writer
/// <see cref="Run"/> is handed — stderr in the real process — and stdout stays byte-silent,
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
/// <b>What this build does not do yet.</b> <c>diagnose</c>, <c>license</c> and <c>fonts</c> parse
/// and then refuse; <c>convert</c> gets as far as accepting or refusing its input and then refuses
/// too (<see cref="ConvertCommand"/>), because the pipeline stages after MODEL do not exist. FS-10
/// §2 sets the precedent for a surface a build cannot carry — <c>--recalculate strict-v1</c>
/// "before M4/gate → exit 3 'not available in this build'". The refusals are pinned by tests marked
/// interim so the children that implement each command replace them deliberately rather than by
/// noticing.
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
    public static int Run(IReadOnlyList<string> args, TextWriter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(diagnostics);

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
            CliGrammar.Diagnose or CliGrammar.License or CliGrammar.Fonts =>
                NotInThisBuild(diagnostics, command),
            _ => Refuse(diagnostics, new UsageError($"unknown command '{command}'")),
        };
    }

    /// <summary>The exit code FS-09 §4 gives an invalid input or an invalid usage.</summary>
    private static int InvalidUsage => ReportStatus.InvalidInput.ToExitCode();

    private static int Version(TextWriter diagnostics, IReadOnlyList<string> rest)
    {
        if (rest.Count == 0)
        {
            return Banner(diagnostics);
        }

        // FS-10 §3 gives `version` a `--json` variant, `irVersion` and `reportSchemaVersion`; all
        // three arrive with that command's own work. Naming the argument rather than calling it
        // unknown is the difference between "you typed something wrong" and "this build does not
        // have it yet", and only one of those is true.
        return Refuse(diagnostics, new UsageError(
            $"'{CliGrammar.ProductSegment} {CliGrammar.Version}' takes no arguments in this build, "
            + $"so '{rest[0]}' is not accepted"));
    }

    private static int Banner(TextWriter diagnostics)
    {
        diagnostics.WriteLine(VersionBanner.Line);
        return ReportStatus.Success.ToExitCode();
    }

    private static int Convert(TextWriter diagnostics, IReadOnlyList<string> rest)
    {
        if (!CommandLineParser.TryParse(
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
                ShowConvertOptions: true));
        }

        if (commandLine.Arguments.Count > 1)
        {
            return Refuse(diagnostics, new UsageError(
                $"unexpected argument '{commandLine.Arguments[1]}'; "
                + $"'{CliGrammar.Convert}' takes one input",
                ShowConvertOptions: true));
        }

        if (!commandLine.Has(CliGrammar.OutputOption))
        {
            return Refuse(diagnostics, new UsageError(
                $"'{CliGrammar.Convert}' requires an output: "
                + $"'{CliGrammar.ShortOutputOption} <path>', or "
                + $"'{CliGrammar.ShortOutputOption} {CliGrammar.StreamToken}' to write stdout",
                ShowConvertOptions: true));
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

    private static int Refuse(TextWriter diagnostics, UsageError error)
    {
        diagnostics.WriteLine($"{CliGrammar.Binary}: {error.Message}");
        Usage.Write(diagnostics, error.ShowConvertOptions);
        return InvalidUsage;
    }
}
