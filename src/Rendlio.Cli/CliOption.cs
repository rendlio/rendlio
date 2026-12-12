namespace Rendlio.Cli;

/// <summary>
/// What an option takes after its name. Drives the parser's arity, the placeholder a usage line
/// prints, and the <c>valueHint</c> field of the FS-10 §8 <c>cli-spec.json</c>
/// (<see cref="CliOption.ValueHint"/>).
/// </summary>
public enum OptionValue
{
    /// <summary>Nothing — a flag. Present or absent, never a value.</summary>
    None,

    /// <summary>A filesystem path, or <c>-</c> where FS-10 §2 admits a stream.</summary>
    Path,

    /// <summary>Free text: a culture tag, a sheet list, a file-name pattern.</summary>
    Text,

    /// <summary>A whole number.</summary>
    Number,

    /// <summary>An ISO <c>yyyy-MM-dd</c> date.</summary>
    Date,

    /// <summary>One of a fixed set — <see cref="CliOption.Choices"/>.</summary>
    Choice,
}

/// <summary>
/// One row of the FS-10 §2 option table, as data. The parser reads its arity, a usage error prints
/// its help, and the FS-10 §8 machine-readable spec is generated from the same rows — so a flag has
/// exactly one description in this repo and the three cannot drift apart.
/// </summary>
/// <remarks>
/// <para>
/// Hand-rolled rather than delegated to a parser package, deliberately. FS-10 §8 needs a
/// machine-readable model of the surface whatever parses it, so the table has to exist either way;
/// a package would then add a second model of the same thing, a dependency to licence-check
/// (FS-00 §5) and an ADR, and buy nothing this table does not already do. FS-10 §9 also promises
/// flags are never repurposed, which is a promise about rows in a table more than about a parser.
/// </para>
/// <para>
/// <see cref="Default"/> and <see cref="Help"/> are display strings; the effective default a run
/// actually applies lives on <see cref="Rendlio.Engine.ConvertOptions"/>, which is what FS-09 §2's
/// echo is built from. Two places, on purpose: this one is what a user reads in a usage error, that
/// one is what the engine does, and a test holds each against FS-10 §2 rather than against the
/// other.
/// </para>
/// </remarks>
public sealed record CliOption
{
    /// <summary>The long name, dashes included — <c>--format</c>. The spelling FS-10 §2 uses.</summary>
    public required string Name { get; init; }

    /// <summary>The one-letter alias, dashes included, or <see langword="null"/>.</summary>
    /// <remarks>FS-10 §2 gives exactly one: <c>-o</c> for <c>--output</c>.</remarks>
    public string? ShortName { get; init; }

    /// <summary>What the option takes after its name.</summary>
    public required OptionValue Value { get; init; }

    /// <summary>Whether FS-10 §2 marks the option repeatable.</summary>
    public bool Repeatable { get; init; }

    /// <summary>
    /// Whether the grammar requires the option on every invocation of its command.
    /// </summary>
    /// <remarks>
    /// True for exactly one row: FS-10 §2 writes the command as <c>convert &lt;input&gt; -o
    /// &lt;output&gt; [options]</c>, so <c>-o</c> is part of the command's shape where every other
    /// row is one of the <c>[options]</c>. The refusal a missing <c>-o</c> earns is
    /// <c>RendlioCli</c>'s, by name, because its message is about the output specifically; this
    /// flag is what the FS-10 §8 spec reads, and <c>CliSpecModelContractTests</c> holds the two
    /// against each other so a row cannot be required in the spec and optional in the parser.
    /// </remarks>
    public bool Required { get; init; }

    /// <summary>
    /// The FS-10 §7 environment variable that supplies the row's value when the flag is not
    /// passed, or <see langword="null"/> for a row that has none.
    /// </summary>
    /// <remarks>
    /// FS-10 §7's precedence — flag &gt; env &gt; default — pairs five variables with five rows, and
    /// the pairing is recorded here so the FS-10 §8 spec can print it beside the flag. The
    /// <em>reading</em> of each variable stays where it is (<c>ConvertOptionsReader</c>,
    /// <see cref="Rendlio.Ooxml.ResourceLimits"/>);
    /// every name here is one of <c>CliEnvironment.Names</c>, which is what keeps this from being a
    /// second list of what the binary reads.
    /// </remarks>
    public string? EnvironmentVariable { get; init; }

    /// <summary>
    /// The milestone from which FS-10 documents the row — the leading token of the FS-10 registry
    /// row that owns the option's command, and the <c>milestone</c> field of the FS-10 §8 spec.
    /// </summary>
    /// <remarks>
    /// <c>M1</c> for every row of FS-10 §2 and §3, which is why the default is the only value in
    /// use today: the whole surface is <c>F-PARSE-cli-convert</c>'s and that entry is M1. A row
    /// added after first public release carries the milestone it lands in, which is how the docs
    /// site's readers see what is new — and FS-10 §9 is what makes such a row additive only.
    /// </remarks>
    public string Milestone { get; init; } = "M1";

    /// <summary>
    /// The default as FS-10 §2 prints it, or <see langword="null"/> when §2 states none.
    /// </summary>
    /// <remarks>
    /// Null for most flags, and deliberately: a flag is off unless it is passed, so "(default off)"
    /// in a usage line is noise — and §2 prints a default for only two of them
    /// (<c>--use-system-fonts</c> and <c>--recalculate</c>). Declaring one anyway would advertise a
    /// default the FS does not state, which is what
    /// <c>CliGrammarContractTests.Every_declared_default_is_the_default_FS10_section_2_prints_for_that_row</c>
    /// refuses.
    /// </remarks>
    public string? Default { get; init; }

    /// <summary>
    /// The accepted values for <see cref="OptionValue.Choice"/>, in FS-10 §2's order; empty
    /// otherwise.
    /// </summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>One line, for a usage error and for the FS-10 §8 spec's help text.</summary>
    /// <remarks>
    /// ASCII only, like every string this binary prints: a published apphost writes redirected
    /// stderr in the console's OEM code page on Windows and UTF-8 on Linux
    /// (<c>docs/DEVELOPMENT.md</c> §6 row 5), so a non-ASCII character here reads correctly on
    /// one platform and not the other. FS-10 §6's Unicode summary is a separate, deliberate
    /// decision with a stated ASCII fallback.
    /// </remarks>
    public required string Help { get; init; }

    /// <summary>
    /// The placeholder for the option's value — <c>pdf|pdfa|png</c>, <c>path</c>, <c>n</c>,
    /// <c>yyyy-mm-dd</c>, <c>value</c> — or <see langword="null"/> for a flag.
    /// </summary>
    /// <remarks>
    /// One rendering for two readers: <see cref="Syntax"/> wraps it in angle brackets for a usage
    /// line, and the FS-10 §8 spec carries it as the row's <c>valueHint</c>, so the docs site and a
    /// usage error describe a value with the same word. FS-10 §8 lists "types" among what the spec
    /// carries; this is the type, in the form a reader can act on.
    /// </remarks>
    public string? ValueHint => Value switch
    {
        OptionValue.None => null,
        OptionValue.Choice => string.Join('|', Choices),
        OptionValue.Path => "path",
        OptionValue.Number => "n",
        OptionValue.Date => "yyyy-mm-dd",
        _ => "value",
    };

    /// <summary>
    /// How the option is written in a usage line: <c>--format &lt;pdf|pdfa|png&gt;</c>,
    /// <c>--deterministic</c>.
    /// </summary>
    public string Syntax => ValueHint is null ? Name : $"{Name} <{ValueHint}>";

    /// <summary>Whether a command-line token names this option, by long or short name.</summary>
    /// <param name="token">A token from argv, compared ordinally.</param>
    /// <returns>Whether it names this option.</returns>
    public bool Matches(string token) =>
        string.Equals(token, Name, StringComparison.Ordinal)
        || (ShortName is not null && string.Equals(token, ShortName, StringComparison.Ordinal));
}
