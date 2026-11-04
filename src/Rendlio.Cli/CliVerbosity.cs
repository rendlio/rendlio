namespace Rendlio.Cli;

/// <summary>
/// FS-10 §2's three presentation flags as a parsed value: <c>--quiet</c>, <c>--verbose</c> and
/// <c>--log-json</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read here, spent in FS-10 §6.</b> What each flag does to stderr is §6's contract — the human
/// summary, what <c>--quiet</c> still prints, and the NDJSON event stream <c>--log-json</c>
/// substitutes for it — and none of that is implemented yet. This type is the parse only: it says
/// which of the three a command line carried, so the front that gives them their stderr semantics
/// has one place to read them from rather than three <see cref="ParsedCommandLine.Has"/> calls
/// spread across the convert path.
/// </para>
/// <para>
/// <b>Two booleans and not one enum, deliberately.</b> FS-10 §2 gives <c>--quiet</c> and
/// <c>--verbose</c> one row and states no rule for a command line carrying both. Collapsing them
/// into a three-valued verbosity would be taking that ruling here, in the type, where nobody would
/// ever see it had been taken — and §2's row is the wrong place to guess, because "quieter wins"
/// and "louder wins" are both defensible and a script that passes both is asking for something.
/// So the parse records what was typed and the resolution stays open, which is the same shape
/// <see cref="ConvertOptionsReader"/> gives FS-10 OPEN-5's repeated rows.
/// </para>
/// <para>
/// <b>None of the three reaches the FS-10 §7.1 canonical options form</b>, and that is §7.1's own
/// exclusion class 3 rather than an omission here: how a run narrates itself on stderr cannot
/// change the document it writes, and including them would let <c>--quiet</c> move the FS-07 §8.2
/// document ID of a <c>--deterministic</c> run. That is why this is a CLI type and not a row of
/// <see cref="Rendlio.Engine.ConvertOptions"/> — the engine's option record is exactly the set the
/// echo carries.
/// </para>
/// </remarks>
/// <param name="Quiet">Whether <c>--quiet</c> was passed (FS-10 §6: "suppresses all but errors").</param>
/// <param name="Verbose">Whether <c>--verbose</c> was passed.</param>
/// <param name="LogJson">Whether <c>--log-json</c> was passed: stderr as NDJSON events.</param>
internal sealed record CliVerbosity(bool Quiet, bool Verbose, bool LogJson)
{
    /// <summary>What a command line that named none of the three asked for.</summary>
    internal static CliVerbosity Default { get; } = new(Quiet: false, Verbose: false, LogJson: false);

    /// <summary>Reads the three flags off a parsed command line.</summary>
    /// <param name="commandLine">A command line that already matched the grammar.</param>
    /// <returns>Which of the three it carried.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="commandLine"/> is null.</exception>
    /// <remarks>
    /// Presence and nothing else: all three are <see cref="OptionValue.None"/> rows, so there is no
    /// value to validate and FS-10 OPEN-5's question about a repeated row cannot arise — a flag
    /// passed twice is the flag.
    /// </remarks>
    internal static CliVerbosity From(ParsedCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);

        return new CliVerbosity(
            Quiet: commandLine.Has(CliGrammar.QuietOption),
            Verbose: commandLine.Has(CliGrammar.VerboseOption),
            LogJson: commandLine.Has(CliGrammar.LogJsonOption));
    }
}
