namespace Rendlio.Cli;

/// <summary>
/// One positional argument of a command, as data: what it is called, the placeholder for its
/// value, whether the command can run without it, and one line of help.
/// </summary>
/// <remarks>
/// The structured half of <see cref="CliCommand.Arguments"/>. The usage line keeps FS-10's own
/// spelling — <c>info | validate &lt;file&gt;</c> — because that is what §3 writes and what a user
/// reads on exit 3; the FS-10 §8 spec needs the same facts one argument at a time, which is what
/// this record is. <c>CliSpecModelContractTests</c> holds each row against the usage line it
/// describes, so the two cannot name different arguments.
/// </remarks>
public sealed record CliArgument
{
    /// <summary>The name a usage line prints in angle brackets — <c>input</c>, <c>file</c>.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The placeholder for the value — <c>path</c>, or the accepted words joined with <c>|</c>
    /// where the argument selects a subcommand.
    /// </summary>
    public required string ValueHint { get; init; }

    /// <summary>Whether the command refuses to run without it.</summary>
    public required bool Required { get; init; }

    /// <summary>One line of help. ASCII only, for the reason <see cref="CliOption.Help"/> gives.</summary>
    public required string Help { get; init; }
}

/// <summary>
/// One documented invocation of a command: the line as a user types it, and what it does.
/// </summary>
/// <remarks>
/// The lines are FS-10's own — §2's "Examples (documented verbatim in quickstart)" block for
/// <c>convert</c>, and the invocations §3 spells for the other commands — and
/// <c>CliSpecModelContractTests</c> holds every <c>convert</c> example against that block in both
/// directions. The help is this repo's one-line reading of what the FS says the line does.
/// </remarks>
public sealed record CliExample
{
    /// <summary>The command line, verbatim, product segment included.</summary>
    public required string Command { get; init; }

    /// <summary>What it does, in one ASCII line.</summary>
    public required string Help { get; init; }
}

/// <summary>
/// One of the five verbs of <c>rendlio sheets &lt;command&gt;</c> (FS-10 §1), as data: what it is
/// called, how its arguments are written, and one line of help.
/// </summary>
/// <remarks>
/// The command list is a table for the same reason the option table is: the parser, the usage block
/// a user sees on exit 3, and the FS-10 §8 <c>cli-spec.json</c> the docs site renders from are three
/// readers of one model, and a verb described in three places would eventually be described three
/// ways. <c>CliGrammarContractTests</c> holds these names against FS-10 §1's own list.
/// </remarks>
public sealed record CliCommand
{
    /// <summary>The verb as it is typed — <c>convert</c>.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The arguments after the verb, as a usage line writes them —
    /// <c>&lt;input&gt; -o &lt;output&gt; [options]</c>.
    /// </summary>
    public required string Arguments { get; init; }

    /// <summary>One line of help. ASCII only, for the reason <see cref="CliOption.Help"/> gives.</summary>
    public required string Help { get; init; }

    /// <summary>
    /// The positional arguments of <see cref="Arguments"/>, one row each, in the order they are
    /// typed. Empty for a command that takes none.
    /// </summary>
    public IReadOnlyList<CliArgument> PositionalArguments { get; init; } = [];

    /// <summary>The invocations FS-10 documents for the command, verbatim. Empty when it gives none.</summary>
    public IReadOnlyList<CliExample> Examples { get; init; } = [];

    /// <summary>The command and its arguments, as one usage line fragment.</summary>
    public string Syntax => Arguments.Length == 0 ? Name : $"{Name} {Arguments}";
}
