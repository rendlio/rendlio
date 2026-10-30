using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// How this binary refuses a command line: the message, the usage block, and the FS-09 §4 exit
/// code — in one place, so every command refuses the same way.
/// </summary>
/// <remarks>
/// FS-10 §4 gives exit 3 one requirement, that the message says "exactly what and the remedy", and
/// FS-10 §1 sends it to stderr. Both are properties of a refusal rather than of a command, so
/// nothing that refuses composes them itself. The exit code is never a literal here either: FS-09
/// §4's ladder owns it and <see cref="ReportStatusLadder.ToExitCode"/> is its one implementation.
/// </remarks>
public static class CliDiagnostics
{
    /// <summary>The exit code FS-09 §4 gives an invalid input or an invalid usage.</summary>
    public static int InvalidUsage => ReportStatus.InvalidInput.ToExitCode();

    /// <summary>Writes a usage error and its remedy.</summary>
    /// <param name="diagnostics">Where human text goes — stderr, per FS-10 §1.</param>
    /// <param name="error">What was wrong.</param>
    /// <returns><see cref="InvalidUsage"/>.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static int Refuse(TextWriter diagnostics, UsageError error)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(error);

        diagnostics.WriteLine($"{CliGrammar.Binary}: {error.Message}");
        Usage.Write(diagnostics, error.OptionsFor);
        return InvalidUsage;
    }
}
