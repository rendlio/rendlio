namespace Rendlio.Cli.Tests;

/// <summary>
/// The usage errors this build owns, and the interim refusals it does not.
/// <para>
/// FS-10 §4 gives exit 3 two jobs — invalid input and invalid usage — and one requirement: "Message
/// says exactly what and the remedy". The tests below check the remedy as well as the code, because
/// a bare "invalid usage" satisfies the number and not the contract.
/// </para>
/// <para>
/// <b>The tests named <c>Interim_</c> are placeholders for behaviour that is scheduled to change.</b>
/// <c>diagnose</c>, <c>license</c> and <c>fonts</c> parse and then refuse; <c>convert</c> reads its
/// input, answers for it, and then refuses if the input was one it accepts — because the pipeline
/// stages after MODEL do not exist yet. FS-10 §2 sets the precedent with
/// <c>--recalculate strict-v1</c>, which is exit 3 "not available in this build" until the recalc
/// engine ships. They are pinned so that the child implementing each command has to delete a named
/// test rather than discover that a refusal is still there.
/// </para>
/// </summary>
public sealed class ConvertUsageErrorTests
{
    private const int InvalidUsage = 3;

    /// <summary>Every option that takes a value — one test per row, from the table itself.</summary>
    public static TheoryData<string> ValueTakingOptions
    {
        get
        {
            TheoryData<string> data = [];
            foreach (CliOption option in CliGrammar.ConvertOptionTable
                .Where(static option => option.Value != OptionValue.None))
            {
                data.Add(option.Name);
            }

            return data;
        }
    }

    /// <summary>Every flag — the rows that must NOT consume the next token.</summary>
    public static TheoryData<string> Flags
    {
        get
        {
            TheoryData<string> data = [];
            foreach (CliOption option in CliGrammar.ConvertOptionTable
                .Where(static option => option.Value == OptionValue.None))
            {
                data.Add(option.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ValueTakingOptions))]
    public void An_option_at_the_end_of_the_line_with_no_value_is_refused(string option)
    {
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf", option);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain($"option '{option}' requires a value");
    }

    [Theory]
    [MemberData(nameof(Flags))]
    public void A_flag_does_not_swallow_the_token_after_it(string flag)
    {
        // The inverse arity error, and the one that fails silently rather than loudly: a flag typed
        // as value-taking would eat the input path and the command would then be refused for having
        // no input, which is a message about the wrong thing.
        var run = CliRun.Of("sheets", "convert", flag, "in.xlsx", "-o", "out.pdf");

        run.Diagnostics.ShouldNotContain("requires an input");
        run.Diagnostics.ShouldNotContain("requires a value");
    }

    [Theory]
    [InlineData("--dpi-x")]
    [InlineData("--Format")]
    [InlineData("--pdfa")]
    [InlineData("-x")]
    public void An_unknown_option_is_refused_by_name(string option)
    {
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf", option);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain($"unknown option '{option}'");
    }

    [Fact]
    public void A_usage_error_inside_convert_lists_the_option_table()
    {
        // §4's "the remedy": the flag the user needed is in the table, and a usage block that only
        // listed the five commands would not contain it.
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf", "--dpy", "200");

        run.Diagnostics.ShouldContain("convert options:");
        run.Diagnostics.ShouldContain("--dpi <n>");
        run.Diagnostics.ShouldContain("(default 150)");
    }

    [Fact]
    public void An_option_written_with_an_equals_sign_is_told_how_the_grammar_writes_it()
    {
        // FS-10 §2 writes every option and its value as two tokens and defines no `=` form, so this
        // is genuinely unknown — but "unknown option '--format=pdf'" is not a remedy.
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf", "--format=pdf");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("option '--format' takes its value as the next argument");
        run.Diagnostics.ShouldContain("--format <pdf|pdfa|png>");
    }

    [Fact]
    public void Convert_without_an_input_is_refused()
    {
        var run = CliRun.Of("sheets", "convert", "-o", "out.pdf");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("requires an input");
    }

    [Fact]
    public void Convert_without_an_output_is_refused()
    {
        var run = CliRun.Of("sheets", "convert", "in.xlsx");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("requires an output");
    }

    [Fact]
    public void Convert_with_two_inputs_is_refused_and_names_the_second()
    {
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "other.xlsx", "-o", "out.pdf");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("unexpected argument 'other.xlsx'");
    }

    [Theory]
    [InlineData("-", "out.pdf")]
    [InlineData("in.xlsx", "-")]
    [InlineData("-", "-")]
    public void The_stream_token_is_an_argument_and_not_a_malformed_option(string input, string output)
    {
        // FS-10 §2 gives `-` to both sides of a conversion. Read as an option it would be unknown,
        // and `cat in.xlsx | rendlio sheets convert - -o -` — an example §2 documents verbatim —
        // would be a usage error.
        var run = CliRun.Of("sheets", "convert", input, "-o", output);

        run.Diagnostics.ShouldNotContain("unknown option");
        run.Diagnostics.ShouldNotContain("requires an input");
        run.Diagnostics.ShouldNotContain("requires an output");
    }

    [Fact]
    public void The_short_output_alias_satisfies_the_output_requirement()
    {
        CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf").Diagnostics
            .ShouldNotContain("requires an output");
        CliRun.Of("sheets", "convert", "in.xlsx", "--output", "out.pdf").Diagnostics
            .ShouldNotContain("requires an output");
    }

    [Fact]
    public void Interim_a_convert_of_an_accepted_workbook_is_refused_as_not_available_in_this_build()
    {
        // Narrower than it was: `convert` now reads its input before it refuses, so the blanket
        // refusal only survives for a workbook the engine ACCEPTS — everything else is answered by
        // the engine's own W-code and its own exit code (CliExitCodeLadderTests). This is the
        // remainder, and it is the part that needs a layout stage and an emitter.
        var run = CliRun.Of(
            "sheets",
            "convert",
            Path.Combine(CliTestPaths.Root, "spec", "fixtures", "PARSE", "workbook-sheets", "input.xlsx"),
            "-o",
            Path.Combine(Path.GetTempPath(), "rendlio-interim-refusal.pdf"));

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("'sheets convert' is not available in this build");

        // Nothing the user typed was wrong, so the usage block is not the remedy and is not printed.
        run.Diagnostics.ShouldNotContain("usage: rendlio");
    }

    [Fact]
    public void Interim_a_convert_whose_input_is_not_there_is_refused_by_the_path_and_not_by_the_build()
    {
        // The half that stopped being interim. FS-10 §4's exit-3 row wants the message to say
        // exactly what is wrong, and "this build cannot convert" is not what is wrong with a path
        // that names nothing.
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("cannot read 'in.xlsx'");
        run.Diagnostics.ShouldNotContain("not available in this build");
    }

    [Theory]
    [InlineData("diagnose")]
    [InlineData("license")]
    [InlineData("fonts")]
    public void Interim_the_commands_whose_implementations_have_not_landed_refuse_with_exit_3(string command)
    {
        var run = CliRun.Of("sheets", command, "in.xlsx");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain($"'sheets {command}' is not available in this build");
    }

    [Fact]
    public void Interim_the_version_command_takes_no_arguments_yet()
    {
        // FS-10 §3 gives `version` a `--json` variant; the message says which of the two is true —
        // that this build has not got it, not that the user mistyped.
        var run = CliRun.Of("sheets", "version", "--json");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("takes no arguments in this build");
        run.Diagnostics.ShouldContain("--json");
    }
}
