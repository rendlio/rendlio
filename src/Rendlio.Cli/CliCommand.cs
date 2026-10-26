namespace Rendlio.Cli;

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

    /// <summary>The command and its arguments, as one usage line fragment.</summary>
    public string Syntax => Arguments.Length == 0 ? Name : $"{Name} {Arguments}";
}
