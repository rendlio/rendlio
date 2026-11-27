namespace Rendlio.Cli;

/// <summary>
/// FS-10 §2's three presentation flags and FS-10 §7's one presentation variable as a parsed value:
/// <c>--quiet</c>, <c>--verbose</c>, <c>--log-json</c> and <c>NO_COLOR</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read here, spent in FS-10 §6.</b> What each flag does to stderr is §6's contract, and this
/// type is the parse only: it says which of the three a command line carried, so the renderer has
/// one place to read them from rather than three <see cref="ParsedCommandLine.Has"/> calls spread
/// across the convert path. <see cref="HumanSummary"/> spends the first two —
/// <see cref="Quiet"/> collapses the block to the error warnings and the exit line,
/// <see cref="Verbose"/> lifts the <see cref="HumanSummary.MaxRows"/> cap and prints every location
/// rather than the first. <see cref="LogJson"/> is spent one level up, in
/// <see cref="RendlioCli"/>, because §2's row makes it a claim about the whole of stderr rather
/// than about the summary: it replaces the stream, and <see cref="NdjsonLog"/> is what it replaces
/// it with.
/// </para>
/// <para>
/// <b>Neither of the first two changes a report byte or an exit code.</b> FS-09 §4 settles that
/// outright: severity reaches the verdict only through §4's own floor, which is computed from the
/// report the run built and not from what stderr showed a human — so a run narrated quietly and
/// the same run narrated verbosely write the same document, the same report and the same code.
/// <c>--quiet</c> filters this display by severity, and that is the one place severity filters
/// anything (<see cref="Rendlio.Cli.HumanSummary"/>).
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
/// <b>None of the four reaches the FS-10 §7.1 canonical options form</b>, and that is §7.1's own
/// exclusion class 3 rather than an omission here: it names all four, <c>NO_COLOR</c> included. How
/// a run narrates itself on stderr cannot change the document it writes, and including them would
/// let <c>--quiet</c> move the FS-07 §8.2 document ID of a <c>--deterministic</c> run. That is why
/// this is a CLI type and not a row of <see cref="Rendlio.Engine.ConvertOptions"/> — the engine's
/// option record is exactly the set the echo carries.
/// </para>
/// <para>
/// <b><c>NO_COLOR</c> is recognised and spent nowhere yet.</b> Nothing in this build emits an ANSI
/// sequence — <see cref="AsciiWriter"/> folds the diagnostic stream to plain ASCII — so honouring
/// the variable is currently a run that looks exactly like a run without it. It is read all the
/// same, because §7's list is what this binary recognises and a variable nothing reads is a
/// variable an operator's CI file sets in vain; the front that colours the FS-10 §6 summary takes
/// <see cref="Colour"/> from here rather than reading the environment a second time.
/// </para>
/// </remarks>
/// <param name="Quiet">Whether <c>--quiet</c> was passed (FS-10 §6: "suppresses all but errors").</param>
/// <param name="Verbose">Whether <c>--verbose</c> was passed.</param>
/// <param name="LogJson">Whether <c>--log-json</c> was passed: stderr as NDJSON events.</param>
/// <param name="NoColor">
/// Whether <c>NO_COLOR</c> is set to anything but the empty string (FS-10 §7).
/// </param>
internal sealed record CliVerbosity(bool Quiet, bool Verbose, bool LogJson, bool NoColor)
{
    /// <summary>What a run that named none of the four asked for.</summary>
    internal static CliVerbosity Default { get; } =
        new(Quiet: false, Verbose: false, LogJson: false, NoColor: false);

    /// <summary>Whether the diagnostic stream may carry colour.</summary>
    /// <remarks>
    /// The one thing <see cref="NoColor"/> is for, named positively so a caller reads a capability
    /// rather than a double negative. The cross-vendor convention is that the variable's
    /// <em>presence</em> disables colour whatever it is set to, which is why this is not a parse of
    /// its value: <c>NO_COLOR=0</c> disables colour, because a host that wanted colour would unset
    /// the variable instead. The empty string is the one exception, and it is the same exception
    /// FS-12 §5 makes for its own overrides — <see cref="CliEnvironment.Value"/> applies it, so
    /// clearing the variable is how a host takes it back on Windows too.
    /// </remarks>
    internal bool Colour => !NoColor;

    /// <summary>Reads the three flags off a parsed command line and the variable off the host.</summary>
    /// <param name="commandLine">A command line that already matched the grammar.</param>
    /// <param name="host">What the run reads from outside its arguments.</param>
    /// <returns>Which of the four it carried.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// Presence and nothing else: all three flags are <see cref="OptionValue.None"/> rows, so there
    /// is no value to validate and FS-10 OPEN-5's question about a repeated row cannot arise — a
    /// flag passed twice is the flag. FS-10 §7's precedence has nothing to arbitrate here either,
    /// because §2 gives <c>NO_COLOR</c> no flag to outrank it.
    /// </remarks>
    internal static CliVerbosity From(ParsedCommandLine commandLine, CliHost host)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(host);

        return new CliVerbosity(
            Quiet: commandLine.Has(CliGrammar.QuietOption),
            Verbose: commandLine.Has(CliGrammar.VerboseOption),
            LogJson: commandLine.Has(CliGrammar.LogJsonOption),
            NoColor: CliEnvironment.Value(host, CliEnvironment.NoColorVariable) is not null);
    }
}
