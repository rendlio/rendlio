using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// How this binary refuses a command line: the message, the usage block or the one-line remedy, and
/// the FS-09 §4 exit code — in one place, so every command refuses the same way.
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
        if (error.Remedy is null)
        {
            Usage.Write(diagnostics, error.OptionsFor);
        }
        else
        {
            diagnostics.WriteLine("  " + error.Remedy);
        }

        return InvalidUsage;
    }

    /// <summary>
    /// Narrates a completed run: FS-10 §6's summary block, or the NDJSON events §2's
    /// <c>--log-json</c> substitutes for it.
    /// </summary>
    /// <param name="diagnostics">Where human text goes — stderr, per FS-10 §1.</param>
    /// <param name="report">The sealed report, which is the only source (FS-09 §7).</param>
    /// <param name="context">What the report cannot carry — see <see cref="SummaryContext"/>.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para>
    /// One place, so <c>convert</c> and <c>diagnose</c> cannot come to narrate a run two ways —
    /// FS-10 §6 gives them one block, and §2's <c>--log-json</c> row replaces it for both.
    /// </para>
    /// <para>
    /// The choice is made from the stream's own type rather than from a flag threaded alongside it,
    /// and that is the point of <see cref="NdjsonLog"/> being a <see cref="TextWriter"/>: the flag
    /// is spent once, where the wrapper is chosen (<see cref="RendlioCli"/>), and every writer
    /// downstream is holding the answer already. A second copy of the flag is a second thing that
    /// can disagree with the stream it is describing.
    /// </para>
    /// <para>
    /// <b><c>--log-json</c> outranks <c>--quiet</c>, and the event set is not filtered by it.</b>
    /// <c>--quiet</c> is a rule about FS-10 §6's block — "suppresses all but errors" — and under
    /// <c>--log-json</c> that block is not printed at all, so there is nothing for it to suppress.
    /// Filtering the events to match would give the flag a second, unstated meaning and hand the
    /// playground worker a truncated stream on an argument it does not control. Recorded in FS-10
    /// <b>OPEN-14</b> (a) beside the rest of the flag's rules.
    /// </para>
    /// </remarks>
    internal static void Summarize(
        TextWriter diagnostics,
        CompatibilityReport report,
        SummaryContext context)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        if (diagnostics is NdjsonLog log)
        {
            log.Result(report, context.OutputPath, context.ReportPath);
            return;
        }

        HumanSummary.Write(diagnostics, report, context);
    }
}
