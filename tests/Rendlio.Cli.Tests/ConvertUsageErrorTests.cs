using Rendlio.Ooxml;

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
/// <c>license</c> parses and then refuses; <c>convert</c> reads its input, answers for it, and
/// then refuses if the input was one it accepts — because the pipeline stages after MODEL do not
/// exist yet. FS-10 §2 sets the precedent with <c>--recalculate strict-v1</c>, which is exit 3
/// "not available in this build" until the recalc engine ships. They are pinned so that the child
/// implementing each command has to delete a named test rather than discover that a refusal is
/// still there. <c>diagnose</c>, <c>fonts list</c> and <c>version</c> have landed and their
/// placeholders are gone.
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
    [InlineData("--dpi", "601")]
    [InlineData("--format", "jpeg")]
    [InlineData("--pages", "0")]
    [InlineData("--sheets", "A,,B")]
    public void An_option_value_FS10_section_2_does_not_admit_is_refused_before_the_input_is_opened(
        string option,
        string value)
    {
        // The other side of the test above, and the pair is the point: the same missing input, and
        // the answer changes because the command line now also carries a value §2 does not admit.
        // Both faults are exit 3, so the code cannot tell them apart and only the message can — and
        // FS-10 §4's exit-3 row asks for "exactly what and the remedy". A value the option table
        // refuses is wrong whatever the input turns out to be, so reporting the path instead would
        // send the user to fix a file for a command line that was never going to run.
        //
        // The same claim `--timeout` already has below, now for the rows this front owns. It is a
        // statement about WHERE the read happens — RendlioCli.Convert, ahead of ConvertCommand.Run
        // and so ahead of Identify — and it survives no other way: hoisting the input read in front
        // of the option read leaves every other row in this assembly green.
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf", option, value);

        run.ExitCode.ShouldBe(InvalidUsage);

        run.Diagnostics.ShouldContain(
            $"'{option} {value}'",
            Case.Sensitive,
            "the refusal names the flag and the value as typed, which is what makes it actionable.");

        run.Diagnostics.ShouldNotContain(
            "cannot read",
            Case.Sensitive,
            "nothing was opened: the option table is read before the input, so a command line that "
            + "was never going to run does not get a diagnosis of the file behind it.");
    }

    [Fact]
    public void A_timeout_flag_the_limits_cannot_read_names_the_flag_its_unit_and_the_way_out()
    {
        // FS-10 §7's "flag > environment > default" is only a precedence if `convert` hands the
        // flag to the FS-12 §5 registry at all. The grammar's own row accepts `--timeout <value>`
        // either way, and this command line is exit 3 either way — the ladder input below is
        // refused on its own bytes — so the wiring is asserted by WHICH refusal comes back.
        // Dropping the resolver call leaves W1001 here, and nothing else in this assembly passes
        // this flag.
        var run = CliRun.Of(
            "sheets",
            "convert",
            LadderInput,
            "-o",
            Unwritten,
            ResourceLimits.TimeoutFlag,
            "0");

        run.ExitCode.ShouldBe(InvalidUsage);

        run.Diagnostics.ShouldContain(
            ResourceLimits.TimeoutFlag,
            Case.Sensitive,
            "FS-10 §4's exit-3 row wants the message to say exactly what is wrong, and what is "
            + "wrong is the flag the operator typed — not the file behind it.");

        run.Diagnostics.ShouldContain(
            "seconds",
            Case.Sensitive,
            "the unit is the half of a limit's usage error that stops an operator retrying the "
            + "same value in the wrong scale. LimitOverrideException.UnitOf owns the row.");

        run.Diagnostics.ShouldContain(
            ConvertCommand.Remedy.Override,
            Case.Sensitive,
            "an unreadable override is its own row of FS-10 §4, so the remedy is how to spell the "
            + "value or how to drop it — not the .xlsx advice a refused input gets.");

        run.Diagnostics.ShouldNotContain(
            ParseWarnings.NotAZipArchive,
            Case.Sensitive,
            "FS-12 §5 makes an unreadable limit a usage error rather than a run that proceeds "
            + "uncapped, so the input is never opened and its own refusal never happens.");
    }

    [Fact]
    public void A_convert_reading_stdin_is_never_reported_as_a_missing_path()
    {
        // FS-10 §2's `-` is implemented (spec/fixtures/PARSE/cli-stdin-stdout), and what survives
        // from the interim refusal this replaced is the half that was never about the interim: `-`
        // must not fall through to a path lookup that reports a file called "-" is missing. This
        // run pipes nothing, so it ends in the engine's own W1001 — also exit 3, which is exactly
        // why the message and not the code is what distinguishes the two.
        string directory = Directory.CreateTempSubdirectory("rendlio-usage-stdin-").FullName;
        try
        {
            var run = CliRun.With(
                CliRun.Host with
                {
                    StdinStagingPath = Path.Combine(directory, "staged" + StdinStaging.NameSuffix),
                },
                "sheets",
                "convert",
                CliGrammar.StreamToken,
                "-o",
                CliGrammar.StreamToken);

            run.ExitCode.ShouldBe(InvalidUsage);
            run.Diagnostics.ShouldContain(ParseWarnings.NotAZipArchive, Case.Sensitive);

            run.Diagnostics.ShouldNotContain(
                "cannot read",
                Case.Sensitive,
                $"'{CliGrammar.StreamToken}' is not a path and must not be reported as one.");

            run.Diagnostics.ShouldNotContain(
                "not available in this build",
                Case.Sensitive,
                "the interim refusal is gone: FS-10 §2's stdin half is served.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The ladder fixture's exit-3 input — bytes this engine refuses, on any platform.</summary>
    private static string LadderInput { get; } = Path.Combine(
        CliTestPaths.Root, "spec", "fixtures", "PARSE", "cli-exitcodes-ladder", "input.xlsx");

    /// <summary>
    /// A destination no test here writes to, under the temp directory rather than the worktree so
    /// that a regression writes somewhere harmless rather than into a tree the censuses read.
    /// </summary>
    private static string Unwritten { get; } =
        Path.Combine(Path.GetTempPath(), "rendlio-usage-error.pdf");

    [Fact]
    public void Interim_convert_refuses_a_well_formed_command_line_with_exit_3()
    {
        // The one command left whose implementation has not landed, and the shape that reaches its
        // refusal rather than an arity check: a real workbook and a real destination. `license`
        // used to be the second row of this theory and is now served in full (LicenseCommand), so
        // the sibling population check below moved with it.
        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            CliTestPaths.FixtureInput("PARSE/cli-diagnose"),
            CliGrammar.ShortOutputOption,
            Unwritten);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("is not available in this build");
    }

    /// <summary>
    /// One command line per verb that reaches that verb's <em>implementation</em> rather than its
    /// own arity check.
    /// </summary>
    /// <remarks>
    /// The distinction is the whole point of the population check below. Probing every verb with
    /// the same <c>sheets &lt;verb&gt; in.xlsx</c> shape would exclude <c>convert</c> for the wrong
    /// reason — it is refused for the missing <c>-o</c>, and then for an input path that names
    /// nothing, before <c>NotInThisBuild</c> is reached — so the assertion would read "only
    /// `license` has not landed", which is not true and not what the shape was measuring.
    /// <c>convert</c> and <c>diagnose</c> both get a real workbook for that reason.
    /// </remarks>
    private static (string Verb, string[] Args)[] ReachingInvocations { get; } =
    [
        (CliGrammar.Convert,
            ["sheets", "convert", CliTestPaths.FixtureInput("PARSE/cli-diagnose"), "-o", Unwritten]),
        (CliGrammar.Diagnose, ["sheets", "diagnose", CliTestPaths.FixtureInput("PARSE/cli-diagnose")]),
        (CliGrammar.License, ["sheets", "license", "info"]),
        (CliGrammar.Fonts, ["sheets", "fonts", "list"]),
        (CliGrammar.Version, ["sheets", "version"]),
    ];

    [Fact]
    public void The_interim_refusal_covers_only_the_commands_this_build_does_not_serve()
    {
        // The population check for the fact above, which on its own would still pass if every other
        // verb had quietly stopped working. FS-10 §1 lists five commands; one of them still has no
        // implementation, and the day it lands this test and its neighbour move together.
        string[] refused =
        [
            .. ReachingInvocations
                .Where(static row => CliRun.Of(row.Args).Diagnostics
                    .Contains("is not available in this build", StringComparison.Ordinal))
                .Select(static row => row.Verb),
        ];

        refused.ShouldBe(
            [CliGrammar.Convert],
            "`license` was the second row until LicenseCommand landed FS-10 §3's two verbs. Only "
            + "`convert` is left, and it waits on a layout stage and an output stage rather than on "
            + "anything of its own.");
    }

    [Fact]
    public void Every_command_is_probed_by_the_population_check()
    {
        // Which is what makes the assertion above a population rather than a sample: a sixth verb
        // added to FS-10 §1 has to be given a reaching invocation before this suite is green again.
        ReachingInvocations
            .Select(static row => row.Verb)
            .ShouldBe([.. CliGrammar.CommandTable.Select(static command => command.Name)]);
    }
}
