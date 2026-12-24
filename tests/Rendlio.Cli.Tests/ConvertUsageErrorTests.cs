using Rendlio.Ooxml;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The usage errors this build owns.
/// <para>
/// FS-10 §4 gives exit 3 two jobs — invalid input and invalid usage — and one requirement: "Message
/// says exactly what and the remedy". The tests below check the remedy as well as the code, because
/// a bare "invalid usage" satisfies the number and not the contract.
/// </para>
/// <para>
/// <b>The <c>Interim_</c> placeholders are gone, and the last of them went with RE-992.</b> They
/// pinned a refusal a command was scheduled to stop making, so that the child implementing it had to
/// delete a named test rather than discover the refusal was still there. All five FS-10 §1 commands
/// are served now, and
/// <see cref="No_command_is_refused_as_a_surface_this_build_does_not_carry"/> is what replaced the
/// population check they were counted by: it says the count is <em>zero</em>, which is the same
/// guard read the other way round and reds if a command ever starts refusing again.
/// </para>
/// </summary>
public sealed class ConvertUsageErrorTests
{
    private const int InvalidUsage = 3;

    /// <summary>FS-10 §4 row 2 — the highest code its scripting contract calls "the document exists".</summary>
    private const int UnsupportedContent = 2;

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
    public void A_short_name_with_an_equals_sign_is_told_how_the_grammar_writes_it()
    {
        // FS-10 §1 gives the `=` form to the long names.
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o=out.pdf");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("option '--output' takes its value as the next argument");
    }

    [Fact]
    public void A_flag_with_an_equals_sign_is_told_it_takes_no_value()
    {
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf", "--quiet=yes");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("option '--quiet' takes no value");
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
    public void A_convert_whose_input_is_not_there_is_refused_by_the_path()
    {
        // FS-10 §4's exit-3 row wants the message to say exactly what is wrong, and what is wrong
        // with a path that names nothing is the path. The clause that used to sit beside this —
        // that the build's own blanket refusal is not what comes back — is now true of every
        // convert there is, so it is asserted once, in the population check at the end of this file.
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", "out.pdf");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("cannot read 'in.xlsx'");
    }

    [Fact]
    public void An_output_that_cannot_work_is_refused_ahead_of_the_input_being_opened()
    {
        // The ordering claim OutputDestination's remarks make, asserted the only way it can be:
        // both faults are on one command line, both are exit 3, and the message says which one was
        // reached first. The row above is the same input with a usable `-o` and answers "cannot
        // read 'in.xlsx'" — so a pre-flight that ran after the input was opened would print that
        // sentence here too, and this test is what tells the two apart.
        //
        // It matters beyond tidiness: FS-12 §10 promotes the document at the very end, so a check
        // made after the input would be a check made after a whole conversion had been spent on a
        // destination that was never going to take it.
        string absent = Path.Combine(Path.GetTempPath(), "rendlio-no-such-directory", "out.pdf");
        var run = CliRun.Of("sheets", "convert", "in.xlsx", "-o", absent);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldNotContain(
            "cannot read 'in.xlsx'",
            Case.Sensitive,
            "a path that does not resolve is wrong whatever the input turns out to be, so the "
            + "destination is answered before the input is looked for.");
        run.Diagnostics.ShouldContain(absent, Case.Sensitive);
    }

    [Fact]
    public void An_unusable_output_refuses_a_real_workbook_with_FS10_section_4s_remedy()
    {
        // The same refusal over an input that WOULD have converted, which is what makes it a
        // refusal rather than an accident of the input: `PDF/workbook-to-pdf` is the workbook
        // A_well_formed_convert_of_a_real_workbook_writes_a_document drives, at a destination this
        // build will not write to. FS-10 §4's exit-3 row wants the remedy beside the diagnosis, and
        // ConvertCommand.Remedy.Output is the line written to be true of all four refusals
        // OutputDestination makes — asserted through the constant rather than transcribed, so the
        // day its wording changes this row follows it instead of pinning a copy.
        using var scratch = new ScratchOutput(
            "rendlio-usage-error-",
            "FS-10 §4's exit-3 row writes no output, and this run is refused before the input is "
            + "opened at all — so not even a '.rendlio-partial' may be left in the directory the "
            + "user named as a parent.");

        // A path two levels down: `scratch.Path` is a file name that does not exist, so naming it
        // as a PARENT is the absent-directory refusal without needing a second temp tree.
        string destination = Path.Combine(scratch.Path, "out.pdf");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            CliTestPaths.FixtureInput("PDF/workbook-to-pdf"),
            CliGrammar.ShortOutputOption,
            destination);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(ConvertCommand.Remedy.Output, Case.Sensitive);
        scratch.ShouldBeEmpty();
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
            Scratch,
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
    /// A destination for the rows that name one and do not care what lands there, under the temp
    /// directory rather than the worktree so that what a run does write goes somewhere harmless
    /// rather than into a tree the censuses read.
    /// </summary>
    /// <remarks>
    /// It said "no test here writes to" until RE-992, and renaming it was over-cautious rather than
    /// necessary: nothing in this file writes here even now. The row that comes closest is
    /// <see cref="ReachingInvocations"/>'s <c>convert</c> entry, which reaches the command's own
    /// body — that is its whole job — and then takes FS-10 <b>OPEN-19</b>'s zero-page refusal,
    /// because `PARSE/cli-diagnose`'s bytes are byte-for-byte `PARSE/workbook-sheets` and that
    /// workbook paginates to nothing. The name is neutral so that a row which one day does write
    /// here needs no third rename; the rows that must write <em>nothing</em> use
    /// <c>ScratchOutput</c>, which is a directory and can assert it.
    /// </remarks>
    private static string Scratch { get; } =
        Path.Combine(Path.GetTempPath(), "rendlio-usage-error.pdf");

    [Fact]
    public void A_well_formed_convert_of_a_real_workbook_writes_a_document()
    {
        // What the last `Interim_` row became. The shape is the same one it used: a real workbook
        // and a real destination, so the run reaches the command's implementation rather than an
        // arity check. What it asserts is the opposite claim — the implementation is there.
        //
        // The workbook is not the one that row used. `PARSE/cli-diagnose`'s reaches the command
        // just as well and paginates to nothing (FS-10 OPEN-19), which is exit 3 — a fine answer
        // and not this row's subject. `PDF/workbook-to-pdf`'s renders, which is.
        using var output = new DocumentOutput("rendlio-usage-error-");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            CliTestPaths.FixtureInput("PDF/workbook-to-pdf"),
            CliGrammar.ShortOutputOption,
            output.Path);

        run.ExitCode.ShouldBeLessThanOrEqualTo(
            UnsupportedContent,
            "FS-10 §4's scripting contract is that exit <= 2 means the document exists, and this "
            + $"one does. Got: {run.Diagnostics}");

        output.ShouldBeADocument();
    }

    /// <summary>
    /// One command line per verb that reaches that verb's <em>implementation</em> rather than its
    /// own arity check.
    /// </summary>
    /// <remarks>
    /// The distinction is the whole point of the population check below. Probing every verb with
    /// the same <c>sheets &lt;verb&gt; in.xlsx</c> shape would exclude <c>convert</c> for the wrong
    /// reason — it is refused for the missing <c>-o</c>, and then for an input path that names
    /// nothing, before the command's own body is reached — so a verb could stop being served and
    /// the check would still read empty. <c>convert</c> and <c>diagnose</c> both get a real
    /// workbook for that reason, and <c>convert</c>'s destination is a temp path it now really
    /// writes to.
    /// </remarks>
    private static (string Verb, string[] Args)[] ReachingInvocations { get; } =
    [
        (CliGrammar.Convert,
            ["sheets", "convert", CliTestPaths.FixtureInput("PARSE/cli-diagnose"), "-o", Scratch]),
        (CliGrammar.Diagnose, ["sheets", "diagnose", CliTestPaths.FixtureInput("PARSE/cli-diagnose")]),
        (CliGrammar.Fonts, ["sheets", "fonts", "list"]),
        (CliGrammar.Version, ["sheets", "version"]),
    ];

    [Fact]
    public void No_command_is_refused_as_a_surface_this_build_does_not_carry()
    {
        // The population check, now read the other way round. It counted the commands FS-10 §2's
        // "not available in this build" wording still covered — two once, then one — and the count
        // is zero as of RE-992: every verb FS-10 §1 lists reaches its own implementation.
        //
        // Kept rather than deleted with the last `Interim_` row, because zero is the interesting
        // number: a command that started refusing again would be caught here and nowhere else, and
        // the row below keeps this a population rather than a sample.
        //
        // One surface is still refused and is deliberately outside this: `--recalculate strict-v1`
        // is a value of a row rather than a command (FS-11 §3.8), and no invocation below passes it.
        string[] refused =
        [
            .. ReachingInvocations
                .Where(static row => CliRun.Of(row.Args).Diagnostics
                    .Contains("is not available in this build", StringComparison.Ordinal))
                .Select(static row => row.Verb),
        ];

        refused.ShouldBeEmpty(
            "`license` fell off this list when LicenseCommand landed FS-10 §3's two verbs, and "
            + "`convert` when RE-992 cut it over to Rendlio.Engine's pipeline. A verb here again is "
            + "a command that stopped being served.");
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
