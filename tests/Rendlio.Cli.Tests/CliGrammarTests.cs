namespace Rendlio.Cli.Tests;

/// <summary>
/// The FS-10 §1 grammar, driven through the binary's own entry point: <c>rendlio sheets
/// &lt;command&gt;</c>, with <c>rendlio --version</c> kept valid top-level and everything else on
/// exit 3 with usage on stderr.
/// <para>
/// The product segment is the part with a history. URS Addendum A2 moved the grammar from
/// <c>rendlio convert</c> to <c>rendlio sheets convert</c>, and the pre-A2 spelling is still what a
/// reader of an older document, a cached shell history or a sibling repo's script will type — so
/// <see cref="A_command_written_without_the_product_segment_is_refused_and_told_where_it_goes"/>
/// asserts both halves: that it is refused, and that the message names the segment rather than
/// leaving the user to diff two command lines.
/// </para>
/// </summary>
public sealed class CliGrammarTests
{
    private const int Ok = 0;
    private const int InvalidUsage = 3;

    [Fact]
    public void No_arguments_prints_usage_and_exits_3()
    {
        var run = CliRun.Of();

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("usage: rendlio sheets <command>");
    }

    [Theory]
    [InlineData("bogus")]
    [InlineData("Sheets")]
    [InlineData("sheets/convert")]
    [InlineData("-o")]
    public void An_unknown_top_level_token_is_refused(string token)
    {
        var run = CliRun.Of(token);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("usage: rendlio sheets <command>");
    }

    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    [InlineData("fonts")]
    [InlineData("version")]
    public void A_command_written_without_the_product_segment_is_refused_and_told_where_it_goes(string command)
    {
        var run = CliRun.Of(command, "in.xlsx");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(
            $"rendlio sheets {command}",
            Case.Sensitive,
            "the pre-A2 grammar is what an older document tells a user to type, so the message has "
            + "to name the segment rather than only rejecting the token.");
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("sheets --help")]
    [InlineData("sheets -h")]
    [InlineData("sheets version --help")]
    [InlineData("sheets fonts --help")]
    [InlineData("sheets fonts list -h")]
    public void Help_prints_the_usage_block_and_ends_with_0(string line)
    {
        var run = CliRun.Of(line.Split(' '));

        run.ExitCode.ShouldBe(0);
        run.Diagnostics.ShouldStartWith("usage: rendlio sheets <command>");
    }

    [Theory]
    [InlineData("convert", "sheets convert --help")]
    [InlineData("convert", "sheets convert in.xlsx -o out.pdf -h")]
    [InlineData("diagnose", "sheets diagnose --help")]
    public void Help_on_a_command_lists_its_options(string command, string line)
    {
        var run = CliRun.Of(line.Split(' '));

        run.ExitCode.ShouldBe(0);
        run.Diagnostics.ShouldContain($"{command} options:");
        run.Diagnostics.ShouldContain("--report <path>");
    }

    [Fact]
    public void Help_as_the_value_of_an_option_is_that_value()
    {
        // Exit 0 with no document would tell a script that its conversion had worked.
        var run = CliRun.Of("sheets", "convert", "no-such-file.xlsx", "-o", "out.pdf", "--title", "-h");

        run.ExitCode.ShouldBe(3);
        run.Diagnostics.ShouldContain("cannot read 'no-such-file.xlsx'");
    }

    [Fact]
    public void The_product_segment_alone_is_not_a_command()
    {
        var run = CliRun.Of("sheets");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("names the product, not a command");
    }

    [Fact]
    public void An_unknown_verb_is_refused_by_name()
    {
        var run = CliRun.Of("sheets", "renderise");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("unknown command 'renderise'");
    }

    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    [InlineData("fonts")]
    [InlineData("version")]
    public void Every_FS10_command_is_routed_rather_than_reported_unknown(string command)
    {
        // The one thing that must hold for all five whatever each does yet: the grammar knows them.
        // A verb that fell through to "unknown command" would be a hole in FS-10 §1's list, and the
        // command's own child would have to notice rather than fail.
        var run = CliRun.Of("sheets", command);

        run.Diagnostics.ShouldNotContain($"unknown command '{command}'");
    }

    [Fact]
    public void The_top_level_version_flag_prints_the_FS10_section_3_banner()
    {
        var run = CliRun.Of("--version");

        run.ExitCode.ShouldBe(Ok);
        run.Diagnostics.Trim().ShouldBe(VersionBanner.Line);
        run.Diagnostics.ShouldContain("Rendlio Sheets");
    }

    [Fact]
    public void The_version_command_prints_the_same_banner_line()
    {
        // FS-10 §3 says the two print the same banner *line*, so they share one renderer —
        // `sheets version` then adds `irVersion` and `reportSchemaVersion` below it, which is why
        // this compares the first line and not the whole of what each printed.
        string command = CliRun.Of("sheets", "version").Diagnostics;
        string flag = CliRun.Of("--version").Diagnostics;

        command.Split('\n')[0].ShouldBe(flag.Split('\n')[0]);
        flag.Trim().ShouldBe(VersionBanner.Line);
    }

    [Fact]
    public void The_banner_carries_the_development_release_date_on_a_development_build()
    {
        // The release-date stamp's development fallback, visible where a user reads it. A build with SOURCE_DATE_EPOCH set
        // legitimately prints another date, so the assertion is on the stamp rather than the literal
        // — and ReleaseDateStampTests holds the literal from the other side.
        CliRun.Of("--version").Diagnostics
            .ShouldContain(Rendlio.Report.RendlioBuild.ReleaseDate);
    }

    [Fact]
    public void The_version_flag_takes_no_arguments()
    {
        var run = CliRun.Of("--version", "extra");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("'--version' takes no arguments");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => RendlioCli.Run(null!, new StringWriter()));
        Should.Throw<ArgumentNullException>(() => RendlioCli.Run([], null!));
    }
}
