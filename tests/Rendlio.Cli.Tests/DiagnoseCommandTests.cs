using System.Text;
using Rendlio.Engine;
using Rendlio.Ooxml;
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
        // Asserted against the FOLDED reason, not the constant: this binary writes through
        // AsciiWriter, so the `§` in the constant reaches stderr as `section `. That is the one
        // difference between the two binaries' bytes here, and stating it is what keeps the pin
        // below honest.
        foreach (string flag in new[] { "-o", "--output" })
        {
            var run = CliRun.Of("sheets", "diagnose", "in.xlsx", flag, "out.pdf");

            run.ExitCode.ShouldBe(InvalidUsage, flag);
            run.Diagnostics.ShouldContain(
                AsciiWriter.Fold(DiagnoseCommand.OutputRefusal),
                Case.Sensitive,
                flag);
        }
    }

    [Fact]
    public void The_output_refusal_is_the_string_the_stub_CLI_refuses_with()
    {
        // apps/cli-conformance runs one contract against both binaries (row T13), so the two should
        // not come to refuse the same thing in two wordings. Pinned by reading the stub's source
        // rather than by a shared constant: the two live in different solutions, and the apps lane
        // owns its own tree. Same shape as Rfc0002ProductNamePinTests.
        string stub = File.ReadAllText(
            Path.Combine(CliTestPaths.Root, "apps", "stub-cli", "Program.cs"),
            Encoding.UTF8);

        stub.ShouldContain(
            $"Usage(\"{DiagnoseCommand.OutputRefusal}\")",
            Case.Sensitive,
            "apps/stub-cli/Program.cs and DiagnoseCommand.OutputRefusal have to be the same string. "
            + "If the stub's wording moved, move this constant with it — the printed bytes still "
            + "differ, because this binary folds the section sign and the stub does not.");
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
    public void The_option_table_is_the_rows_FS10_section_3_gives_diagnose()
    {
        // §3: `diagnose <input> [--report <path|->] [--culture …] [--reference-date …]`.
        CliGrammar.DiagnoseOptionTable
            .Select(static option => option.Name)
            .ShouldBe([CliGrammar.ReportOption, CliGrammar.CultureOption, CliGrammar.ReferenceDateOption]);

        CliTestPaths.Fs10Section(3).ShouldContain(
            $"`{CliGrammar.Binary} {CliGrammar.ProductSegment} {CliGrammar.Diagnose} <input> "
            + $"[{CliGrammar.ReportOption} <path|->] [{CliGrammar.CultureOption} …] "
            + $"[{CliGrammar.ReferenceDateOption} …]`",
            Case.Sensitive,
            "the rows above are read off FS-10 §3's own signature for this command.");
    }

    [Fact]
    public void The_rows_are_FS10_section_2s_own_objects()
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
        // The buffering FS-10 §2 requires has landed (spec/fixtures/PARSE/cli-stdin-stdout), and
        // this refusal is still right — for a reason that has nothing to do with whether the guard
        // exists. FS-10 scopes `-` = stdin to §2's `convert` grammar; `diagnose`'s own grammar (§3)
        // offers `-` for `--report <path|->` and says nothing about a piped input. Reusing
        // StdinStaging here would be implementing an unstated rule, which this project forbids, so
        // "not available in this build" stays the honest answer until FS-10 §3 asks for one.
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
        run.Diagnostics.ShouldBe(
            $"rendlio: cannot read 'no-such-workbook.xlsx': no such file\n  {InputFile.PathRemedy}\n");
    }

    [Fact]
    public void An_empty_culture_is_refused_rather_than_echoed()
    {
        // FS-10 §2 states no validation rule for a BCP-47 tag, and asking the host's ICU build for
        // one would give a different answer on each of the two platforms this repo gates on
        // (docs/DEVELOPMENT.md §6 row 3). What decides instead is FS-02 §15.4's committed
        // snapshot, which is the same everywhere and is the whole of what the engine can render a
        // locale from (FS-02 OPEN-26, and ConvertFontCultureRecalcTests for the tag half). The
        // empty string is the one value that is wrong under any reading, because §7.1 would echo it
        // as the culture the run used.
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

    [Theory]
    [InlineData("RENDLIO_TIMEOUT", "abc")]
    [InlineData("RENDLIO_TIMEOUT", "30s")]
    [InlineData("RENDLIO_MAX_MEMORY", "lots")]
    [InlineData("RENDLIO_MAX_SHEETS", "-1")]
    public void A_malformed_FS12_section_5_override_is_a_usage_error_and_not_a_crash(
        string variable,
        string value)
    {
        // FS-12 §5 is normative: "An unparseable override value is a usage error, exit 3", which is
        // also what LimitOverrideException's own summary says. Before this was caught, the exception
        // escaped `Main` and the process exited 0xE0434352 — a number that is none of FS-09 §4's
        // six — with a stack trace where the remedy should be. `RENDLIO_TIMEOUT=30s` is the shape an
        // operator actually types into a compose file.
        var run = CliRun.With(
            CliRun.Host with
            {
                Environment = name => string.Equals(name, variable, StringComparison.Ordinal)
                    ? value
                    : null,
            },
            "sheets",
            "diagnose",
            Workbook);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(variable, Case.Sensitive);
        run.Diagnostics.ShouldContain(value, Case.Sensitive, "the message names the value it read.");
    }

    [Fact]
    public void A_well_formed_override_reaches_the_run_rather_than_being_refused()
    {
        // The other half: the refusal above must not be reachable by any override at all, or it
        // would refuse the runs FS-12 §5 exists to configure.
        var run = CliRun.With(
            CliRun.Host with
            {
                Environment = static name =>
                    string.Equals(name, "RENDLIO_TIMEOUT", StringComparison.Ordinal) ? "45" : null,
            },
            "sheets",
            "diagnose",
            Workbook);

        run.ExitCode.ShouldBe(ReportStatus.UnsupportedContent.ToExitCode());
    }

    [Fact]
    public void An_input_that_goes_away_after_the_existence_check_is_a_usage_error_and_not_a_crash()
    {
        // `File.Exists` answers a different question from `File.OpenRead`: a path can be there and
        // still be unopenable — held exclusively by another process, denied by an ACE or a mode, or
        // gone in the moment between the two calls. FS-00 §10 forbids all three surfacing as an
        // unhandled crash (exit 0xE0434352, none of FS-09 §4's six), and FS-12 §10.4 would otherwise
        // leave `--report` naming a file nothing ever wrote.
        //
        // The check-then-open race is the one of the three a test can create on EITHER platform, so
        // it is the one asserted here — the other two are Windows-scoped below. It is created
        // through the environment lookup because the command reads FS-12 §5's registry between the
        // existence check and the open; a lookup with a side effect is a blunt instrument, and it is
        // the only hand on the clock between those two lines. If the two reads are ever reordered
        // this test stops reproducing a race and starts reproducing nothing, so it says so here.
        //
        // The command now reads the environment TWICE — FS-10 §7's option layer before the
        // existence check, and the FS-12 §5 registry after it — so the side effect is hung on
        // RENDLIO_SANDBOX, which only the second of the two asks for (ResourceLimits.FromEnvironment
        // resolves SandboxPolicy first). Deleting on any lookup would fire before File.Exists and
        // reproduce a missing file rather than a vanishing one.
        string path = Path.Combine(
            Path.GetTempPath(),
            "rendlio-vanishing-" + Guid.NewGuid().ToString("N") + ".xlsx");
        File.WriteAllBytes(path, File.ReadAllBytes(Workbook));

        var run = CliRun.With(
            CliRun.Host with
            {
                Environment = name =>
                {
                    if (string.Equals(
                            name,
                            ResourceLimitRegistry.SandboxVariable,
                            StringComparison.Ordinal))
                    {
                        File.Delete(path);
                    }

                    return null;
                },
            },
            "sheets",
            "diagnose",
            path);

        File.Exists(path).ShouldBeFalse("the lookup is what makes this a race and it has to have run.");
        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain($"cannot read '{path}': ", Case.Sensitive);
        run.Diagnostics.ShouldNotContain(
            "internal error",
            Case.Sensitive,
            "an input this process cannot open is the caller's problem, not a bug (FS-10 §4).");
    }

    [Fact]
    public void An_input_another_process_holds_exclusively_is_a_usage_error_on_Windows()
    {
        // The commonest real cause, and the one this repo's two platforms disagree about: an
        // exclusive lock refuses on Windows and is advisory on Linux (docs/DEVELOPMENT.md §6
        // row 4), and the Linux gate runs as root, so a mode of 000 does not bite there either.
        // xunit v2 has no runtime skip, so the guard is a return — and the name carries the
        // platform, so a green row in a Linux TRX is not read as a claim that this ran. What the
        // Linux leg does cover is the whole of the contract: the race above reproduces it there,
        // and the classification the refusal turns on is asserted below.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string path = Path.Combine(
            Path.GetTempPath(),
            "rendlio-locked-" + Guid.NewGuid().ToString("N") + ".xlsx");
        File.WriteAllBytes(path, File.ReadAllBytes(Workbook));

        try
        {
            using FileStream exclusive = new(path, FileMode.Open, FileAccess.Read, FileShare.None);

            var run = CliRun.Of("sheets", "diagnose", path);

            run.ExitCode.ShouldBe(InvalidUsage);
            run.Diagnostics.ShouldContain($"cannot read '{path}': ", Case.Sensitive);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_unreadable_input_classification_is_the_two_types_OpenRead_raises()
    {
        // The whole of what the refusal above turns on, asserted where every platform can see it.
        // FileNotFoundException is the check-then-open race and derives from IOException;
        // UnauthorizedAccessException does not, which is why both are named.
        InputFile.IsUnreadable(new IOException()).ShouldBeTrue();
        InputFile.IsUnreadable(new FileNotFoundException()).ShouldBeTrue();
        InputFile.IsUnreadable(new UnauthorizedAccessException()).ShouldBeTrue();

        // Not a failure to open anything — a bug, and FS-10 §4 gives a bug exit 5, not exit 3.
        InputFile.IsUnreadable(new InvalidOperationException()).ShouldBeFalse();
        InputFile.IsUnreadable(new ArgumentOutOfRangeException()).ShouldBeFalse();
    }

    [Fact]
    public void A_report_write_failure_is_the_three_types_a_destination_can_raise()
    {
        // ArgumentException is deliberately absent: ReportDestination.Refuse has already rejected an
        // unusable path, and the type is what ConversionEngine.Convert raises for an undeclared
        // format and what OutputProtocol.Run re-raises for a W-code its table cannot spell. Catching
        // it would report a bug as "the report could not be written to ''", with a null destination.
        ReportDestination.IsWriteFailure(new IOException()).ShouldBeTrue();
        ReportDestination.IsWriteFailure(new UnauthorizedAccessException()).ShouldBeTrue();
        ReportDestination.IsWriteFailure(new ReservedOutputPathException("Book.xlsx", "the input workbook itself"))
            .ShouldBeTrue("the last look before the rename, FS-10 §2's rule and not a bug.");
        ReportDestination.IsWriteFailure(new ArgumentException()).ShouldBeFalse();
        ReportDestination.IsWriteFailure(new ArgumentOutOfRangeException()).ShouldBeFalse();
    }

    [Fact]
    public void A_report_that_can_no_longer_be_written_at_the_end_is_exit_3_naming_the_place()
    {
        // The destination is approved before the run and written after it (FS-12 §10.4), so it can go
        // away in between. The lookup of RENDLIO_SANDBOX is the hand on the clock, as in the test of
        // the vanishing input above: only the FS-12 §5 registry asks for it, and it is read after the
        // destination was approved.
        string folder = Directory.CreateTempSubdirectory("rendlio-lost-report-").FullName;
        string report = Path.Combine(folder, "report.json");

        var run = CliRun.With(
            CliRun.Host with
            {
                Environment = name =>
                {
                    if (string.Equals(name, ResourceLimitRegistry.SandboxVariable, StringComparison.Ordinal)
                        && Directory.Exists(folder))
                    {
                        Directory.Delete(folder);
                    }

                    return null;
                },
            },
            "sheets",
            "diagnose",
            Workbook,
            "--report",
            report);

        Directory.Exists(folder).ShouldBeFalse("the lookup is what takes the folder away.");
        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldStartWith($"rendlio: the report could not be written to '{report}': ");
        run.Diagnostics.ShouldEndWith(
            $"\n  {ConvertCommand.Remedy.Destination}\n",
            Case.Sensitive,
            "FS-10 §4: a place that cannot be written gets one line on what to do, and no usage block.");
    }

    [Fact]
    public void A_failure_nobody_predicted_is_FS10_section_4s_exit_5_and_not_an_unhandled_crash()
    {
        // FS-00 §10 and FS-10 §4's exit-5 row. The trigger is an environment lookup that throws
        // something that is NOT a LimitOverrideException, so it goes straight past the refusal above
        // and out through the last-resort handler in RendlioCli.Run — which is exactly the shape of
        // the two defects this round fixed, and the net that catches the next one.
        var run = CliRun.With(
            CliRun.Host with
            {
                Environment = static _ => throw new InvalidOperationException("the unforeseen"),
            },
            "sheets",
            "diagnose",
            Workbook);

        run.ExitCode.ShouldBe(ReportStatus.Error.ToExitCode());
        run.Diagnostics.ShouldContain("internal error (InvalidOperationException: the unforeseen)");
        run.Diagnostics.ShouldContain(Usage.IssuesLink, Case.Sensitive);
        run.Diagnostics.ShouldNotContain(
            "   at ",
            Case.Sensitive,
            "FS-10 §4 asks for an issue with a --verbose log, not for a stack trace on stderr.");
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
