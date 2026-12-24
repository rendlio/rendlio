using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The parse itself, as a value: what <see cref="CommandLineParser.TryParse"/> keeps of a command
/// line, and what the accessors on <see cref="ParsedCommandLine"/> answer about it.
/// <para>
/// The rows that matter here are the repeated ones. FS-10 §2 marks exactly one option repeatable
/// (<c>--fonts-dir</c>) and states no rule for any other row passed twice; FS-10 OPEN-5 records the
/// gap and gives the fallback this build implements — <b>the parser records every occurrence and
/// collapses none</b>, so no behaviour depends on the answer and nothing has to be un-decided when
/// the ruling is taken. That promise is a property of the parse and of nothing else: a parser
/// changed to keep the last occurrence would decide OPEN-5 silently, in a direction the FS row
/// would then be wrong about, and the usage-error tests would not notice because a collapsed
/// command line is still a valid one.
/// </para>
/// </summary>
public sealed class CommandLineParserTests
{
    private const int InvalidUsage = 3;

    [Fact]
    public void Every_occurrence_of_a_repeated_option_survives_the_parse()
    {
        // FS-10 OPEN-5's documented fallback, on a row §2 does NOT mark repeatable — the case with
        // no ruling, and therefore the one that has to stay answerable.
        ParsedCommandLine parsed = Parse("in.xlsx", "-o", "out.pdf", "--dpi", "150", "--dpi", "300");

        string?[] dpi =
        [
            .. parsed.Options
                .Where(static option => string.Equals(option.Option.Name, "--dpi", StringComparison.Ordinal))
                .Select(static option => option.Value),
        ];

        dpi.ShouldBe(
            ["150", "300"],
            "FS-10 OPEN-5 says the parser records every occurrence and collapses none. Collapsing "
            + "here would take the ruling — last-wins — for every row of §2 at once, silently.");
    }

    [Fact]
    public void The_repeatable_row_keeps_its_occurrences_in_the_order_they_were_typed()
    {
        // --fonts-dir is the row §2 does mark repeatable, and FS-06 §1 makes the order load-bearing:
        // the directories are searched in it, so a parse that reordered them would resolve a
        // different font without failing anything.
        ParsedCommandLine parsed = Parse(
            "in.xlsx",
            "-o",
            "out.pdf",
            "--fonts-dir",
            "/fonts/first",
            "--fonts-dir",
            "/fonts/second");

        parsed.Options
            .Where(static option => string.Equals(option.Option.Name, "--fonts-dir", StringComparison.Ordinal))
            .Select(static option => option.Value)
            .ShouldBe(["/fonts/first", "/fonts/second"]);
    }

    [Fact]
    public void The_value_accessor_answers_with_the_last_occurrence_and_the_options_keep_both()
    {
        ParsedCommandLine parsed = Parse("in.xlsx", "-o", "out.pdf", "--culture", "de-DE", "--culture", "fr-FR");

        parsed.ValueOf("--culture").ShouldBe(
            "fr-FR",
            "'last' is the accessor's convenience, documented as such — it is not OPEN-5's ruling.");
        parsed.Options.Count(static option =>
                string.Equals(option.Option.Name, "--culture", StringComparison.Ordinal))
            .ShouldBe(2, "a caller that needs to know a row was passed twice reads Options.");
    }

    [Fact]
    public void An_option_that_was_not_passed_has_no_value_and_is_not_present()
    {
        ParsedCommandLine parsed = Parse("in.xlsx", "-o", "out.pdf");

        parsed.ValueOf("--culture").ShouldBeNull();
        parsed.Has("--culture").ShouldBeFalse();
        parsed.Has("--output").ShouldBeTrue();
    }

    public static TheoryData<string> ValueTakingOptions =>
        [.. CliGrammar.ConvertOptionTable
            .Where(static option => option.Value != OptionValue.None)
            .Select(static option => option.Name)];

    [Theory]
    [MemberData(nameof(ValueTakingOptions))]
    public void The_equals_form_of_every_option_that_takes_a_value_is_the_spaced_form(string name)
    {
        // The value carries an `=` of its own: the token is split at the first one only.
        Parse($"{name}=a=b").Options.ShouldBe(Parse(name, "a=b").Options);
        Parse($"{name}=").ValueOf(name).ShouldBe(string.Empty);
    }

    [Fact]
    public void A_flag_is_present_with_no_value()
    {
        ParsedCommandLine parsed = Parse("in.xlsx", "-o", "out.pdf", "--deterministic");

        parsed.Has("--deterministic").ShouldBeTrue();
        parsed.ValueOf("--deterministic").ShouldBeNull(
            "a flag takes nothing, so there is no value to answer with — and the token after it is "
            + "a positional argument rather than its value.");
    }

    [Fact]
    public void The_short_alias_and_the_long_name_are_one_row()
    {
        // Has() and ValueOf() are keyed on the long name, so an invocation written with `-o` has to
        // answer to `--output` or every later reader has to check two spellings.
        Parse("in.xlsx", "-o", "out.pdf").ValueOf("--output").ShouldBe("out.pdf");
        Parse("in.xlsx", "--output", "out.pdf").ValueOf("--output").ShouldBe("out.pdf");
    }

    [Fact]
    public void Positional_arguments_keep_their_order()
    {
        // `convert` refuses a second input, but that is RendlioCli's rule and not the parser's: the
        // parse records what was typed, and the error message names the second argument.
        Parse("first.xlsx", "second.xlsx", "-o", "out.pdf").Arguments.ShouldBe(["first.xlsx", "second.xlsx"]);
    }

    [Fact]
    public void A_repeated_option_is_not_a_usage_error()
    {
        // The other half of OPEN-5's "no behaviour depends on the answer": until the ruling is
        // taken, passing a row twice must not be refused — a refusal is one of the three candidate
        // rulings, and taking it here would be taking it for every row.
        var run = CliRun.Of(
            "sheets", "convert", "in.xlsx", "-o", "out.pdf", "--dpi", "150", "--dpi", "300");

        run.Diagnostics.ShouldNotContain("unknown option");
        run.Diagnostics.ShouldNotContain("requires a value");
        run.Diagnostics.ShouldNotContain("usage: rendlio");
    }

    [Fact]
    public void An_option_named_by_a_token_is_the_row_the_table_carries()
    {
        CliOption? format = CliGrammar.FindConvertOption("--format");
        format.ShouldNotBeNull();
        format.Name.ShouldBe("--format");

        CliOption? shortOutput = CliGrammar.FindConvertOption(CliGrammar.ShortOutputOption);
        shortOutput.ShouldNotBeNull();
        shortOutput.Name.ShouldBe(
            CliGrammar.OutputOption,
            "the short alias names the same row, or a reader keyed on the long name misses it.");

        CliGrammar.FindConvertOption("--nope").ShouldBeNull();
        CliGrammar.FindConvertOption("--Format").ShouldBeNull(
            "the comparison is ordinal, so a differently-cased token names no row — FS-10 §2's "
            + "spellings are the whole of what the grammar accepts.");
    }

    [Fact]
    public void An_unparseable_line_yields_an_error_and_no_parse()
    {
        bool parsed = CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            ["in.xlsx", "--nope"],
            out ParsedCommandLine? commandLine,
            out UsageError? error);

        parsed.ShouldBeFalse();
        commandLine.ShouldBeNull();
        error.ShouldNotBeNull();
        error.Message.ShouldContain("--nope");
        error.OptionsFor.ShouldBe(
            CliGrammar.Convert,
            "the remedy for an unknown option is the option table of the command it was typed "
            + "against (FS-10 §4).");
    }

    [Fact]
    public void An_empty_command_line_parses_to_nothing_rather_than_failing()
    {
        // Arity is all this type decides. "convert with no input" is a rule about the command, and
        // RendlioCli is where it is applied and where its message comes from.
        ParsedCommandLine parsed = Parse();

        parsed.Arguments.ShouldBeEmpty();
        parsed.Options.ShouldBeEmpty();
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => CommandLineParser.TryParse(
            CliGrammar.Convert,
            null!,
            [],
            out ParsedCommandLine? _,
            out UsageError? _));

        Should.Throw<ArgumentNullException>(() => CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            null!,
            out ParsedCommandLine? _,
            out UsageError? _));

        Should.Throw<ArgumentNullException>(() => CommandLineParser.TryParse(
            null!,
            CliGrammar.ConvertOptionTable,
            [],
            out ParsedCommandLine? _,
            out UsageError? _));

        Should.Throw<ArgumentNullException>(() => CliGrammar.FindConvertOption(null!));
    }

    [Fact]
    public void The_exit_code_is_the_ladders_and_not_a_literal()
    {
        // Recorded here because it is the one number this file's sibling tests assert: FS-10 §4's
        // exit 3 reaches the CLI through FS-09 §4's status ladder, never as a constant in
        // Rendlio.Cli. The two have to keep agreeing, and this is the assertion that says so.
        ReportStatus.InvalidInput.ToExitCode().ShouldBe(InvalidUsage);
    }

    /// <summary>Parses tokens against the <c>convert</c> table, requiring them to be well formed.</summary>
    private static ParsedCommandLine Parse(params string[] tokens)
    {
        CommandLineParser.TryParse(
                CliGrammar.Convert,
                CliGrammar.ConvertOptionTable,
                tokens,
                out ParsedCommandLine? parsed,
                out UsageError? error)
            .ShouldBeTrue($"'{string.Join(' ', tokens)}' did not parse: {error?.Message}");

        return parsed!;
    }
}
