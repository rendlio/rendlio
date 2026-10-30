using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>rendlio sheets diagnose</c>'s own command line: what it accepts, what it refuses and why
/// (FS-10 §3, FS-10 §4). The run itself — the report, the exit code, the fact that nothing is
/// written — is <see cref="CliDiagnoseFixtureTests"/>, over a committed workbook.
/// </summary>
public sealed class DiagnoseCommandTests
{
    private static readonly int InvalidUsage = ReportStatus.InvalidInput.ToExitCode();

    /// <summary>
    /// A committed workbook, for the refusals that happen <em>after</em> the input is checked.
    /// </summary>
    /// <remarks>
    /// The input's existence is tested before the report destination is, because a path that is not
    /// there is the commoner mistake and the message a user needs first. So a test of the later
    /// refusal has to give the earlier one nothing to say.
    /// </remarks>
    private static string Workbook => CliTestPaths.FixtureInput("PARSE/cli-diagnose");

    [Fact]
    public void An_output_flag_is_refused_with_FS10_section_3s_reason()
    {
        // FS-10 §3: "never writes documents". The message is the stub CLI's, verbatim, because the
        // CLI-conformance suite (row T13) runs the same vector against both binaries.
        foreach (string flag in new[] { "-o", "--output" })
        {
            var run = CliRun.Of("sheets", "diagnose", "in.xlsx", flag, "out.pdf");

            run.ExitCode.ShouldBe(InvalidUsage, flag);
            run.Diagnostics.ShouldContain(DiagnoseCommand.OutputRefusal, Case.Sensitive, flag);
        }
    }

    [Fact]
    public void The_output_flag_is_refused_for_what_it_is_and_not_as_an_unknown_option()
    {
        // The reason `-o` is parsed at all: refusing it as unknown would consume nothing, so
        // `out.pdf` would then be reported as a second input — two messages, neither of them the
        // one that matters.
        var run = CliRun.Of("sheets", "diagnose", "in.xlsx", "-o", "out.pdf");

        run.Diagnostics.ShouldNotContain("unknown option");
        run.Diagnostics.ShouldNotContain("unexpected argument");
    }

    [Fact]
    public void The_output_flag_is_never_advertised_as_a_diagnose_option()
    {
        // It is parsed and refused, not accepted — so a usage block for this command must not list
        // it, or the remedy would point at the thing that was just refused.
        CliGrammar.OptionTableFor(CliGrammar.Diagnose)
            .Select(static option => option.Name)
            .ShouldNotContain(CliGrammar.OutputOption);

        CliGrammar.DiagnoseParseTable
            .Select(static option => option.Name)
            .ShouldContain(CliGrammar.OutputOption);
    }

    [Fact]
    public void The_option_table_is_the_two_rows_FS10_section_3_gives_diagnose()
    {
        // §3: `diagnose <input> [--report <path|->] [--culture …]`.
        CliGrammar.DiagnoseOptionTable
            .Select(static option => option.Name)
            .ShouldBe([CliGrammar.ReportOption, CliGrammar.CultureOption]);

        CliTestPaths.Fs10Section(3).ShouldContain(
            $"`{CliGrammar.Binary} {CliGrammar.ProductSegment} {CliGrammar.Diagnose} <input> "
            + $"[{CliGrammar.ReportOption} <path|->] [{CliGrammar.CultureOption} ",
            Case.Sensitive,
            "the two rows above are read off FS-10 §3's own signature for this command.");
    }

    [Fact]
    public void The_two_rows_are_FS10_section_2s_own_objects()
    {
        // Not copies: one description of `--report` in this repo, not two.
        foreach (CliOption option in CliGrammar.DiagnoseOptionTable)
        {
            CliGrammar.ConvertOptionTable.ShouldContain(option, option.Name);
        }
    }

    [Fact]
    public void An_input_is_required_and_only_one_is_accepted()
    {
        CliRun.Of("sheets", "diagnose").Diagnostics.ShouldContain("requires an input");
        CliRun.Of("sheets", "diagnose").ExitCode.ShouldBe(InvalidUsage);

        var two = CliRun.Of("sheets", "diagnose", "a.xlsx", "b.xlsx");
        two.ExitCode.ShouldBe(InvalidUsage);
        two.Diagnostics.ShouldContain("unexpected argument 'b.xlsx'");
    }

    [Fact]
    public void Stdin_is_refused_rather_than_read_without_the_guard_FS10_section_2_asks_for()
    {
        // FS-10 §2 requires piped bytes to be buffered to a guarded temp file; that buffering is
        // the convert path's and has not landed. Refusing says so rather than reading the pipe
        // into memory past FS-12's limits.
        var run = CliRun.Of("sheets", "diagnose", CliGrammar.StreamToken);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("not available in this build");
        run.Diagnostics.ShouldContain("stdin");
    }

    [Fact]
    public void A_missing_input_names_the_path_and_the_remedy()
    {
        var run = CliRun.Of("sheets", "diagnose", "no-such-workbook.xlsx");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("no file at 'no-such-workbook.xlsx'");
    }

    [Fact]
    public void An_empty_culture_is_refused_rather_than_echoed()
    {
        // FS-10 §2 states no validation rule for a BCP-47 tag and this build states none either —
        // a tag's validity is the host's ICU build's answer, which differs between machines
        // (docs/DEVELOPMENT.md §6 row 3). The empty string is the one value that is wrong
        // whatever ICU says, because §7.1 would echo it as the culture the run used.
        var run = CliRun.Of("sheets", "diagnose", Workbook, "--culture", string.Empty);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("--culture");
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-such-directory/report.json")]
    public void A_report_destination_that_cannot_be_written_is_refused_before_the_run(string destination)
    {
        // Before, and not during: FS-12 §10.4 emits the report at the very end, so a destination
        // that was never going to work would otherwise throw away a verdict already reached.
        var run = CliRun.Of("sheets", "diagnose", Workbook, "--report", destination);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(CliGrammar.ReportOption);
    }

    [Fact]
    public void A_report_destination_that_is_a_directory_is_refused()
    {
        var run = CliRun.Of("sheets", "diagnose", Workbook, "--report", CliTestPaths.Root);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("is a directory");
    }

    [Fact]
    public void The_stream_token_is_a_report_destination_and_not_a_bad_path()
    {
        // FS-10 §2's row: "path or `-` (stderr)". `-` must not be tested for a parent directory.
        ReportDestination.Refuse(CliGrammar.StreamToken).ShouldBeNull();
        ReportDestination.Names(CliGrammar.StreamToken).ShouldBeNull();
        ReportDestination.Names(null).ShouldBeNull();
        ReportDestination.Names("r.json").ShouldBe("r.json");
    }
}
