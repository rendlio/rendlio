namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// The grammar and the exit ladder. A command line that does not parse is an infrastructure error
/// and never a verdict: the tool judged nothing.
/// </summary>
public sealed class UsageTests
{
    private static int Run(out string stdout, out string stderr, params string[] args)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        int code = Program.Run(args, outWriter, errWriter, Path.GetTempPath());
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return code;
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public void Help_prints_the_grammar_on_stdout_and_exits_zero(string flag)
    {
        Run(out string stdout, out string stderr, flag).ShouldBe(Program.ExitOk);

        stderr.ShouldBeEmpty();
        foreach (string verb in CommandLine.Verbs)
        {
            stdout.ShouldContain(verb);
        }

        stdout.ShouldContain("FS-13 §2.5");
        stdout.ShouldContain("tools/font-profiles/README.md");
    }

    /// <summary>
    /// Answered rather than parsed, anywhere on the line — <c>font-profiles verify --help</c> is
    /// the first thing typed after a usage error, and replying "verify takes no option '--help'"
    /// sends the reader looking for a typo.
    /// </summary>
    [Fact]
    public void Help_is_answered_even_after_a_verb()
    {
        Run(out string stdout, out _, "verify", "--help").ShouldBe(Program.ExitOk);

        stdout.ShouldContain("usage: font-profiles");
    }

    [Theory]
    [InlineData(new string[0], "no verb given")]
    [InlineData(new[] { "polish" }, "is not one of")]
    [InlineData(new[] { "verify" }, "needs --profile")]
    [InlineData(new[] { "verify", "--profile" }, "--profile needs a value")]
    [InlineData(new[] { "verify", "--profile", "ofl-only", "--profile", "ms-fonts" }, "--profile is given twice")]
    [InlineData(new[] { "verify", "--profile", "ofl-only", "--nope" }, "takes no option")]
    [InlineData(new[] { "record", "--profile", "ms-fonts" }, "needs at least one --from")]
    [InlineData(new[] { "bind", "--profile", "ms-fonts" }, "needs at least one --from")]
    [InlineData(new[] { "hash-list" }, "needs --profile <name> or --dir <dir>")]

    // An option a verb does not use is refused, not dropped. Each of these parsed and was then
    // silently ignored, and the last one silently preferred the profile over the directory —
    // answering a question that was not the one asked.
    [InlineData(new[] { "verify", "--profile", "ofl-only", "--from", "d" }, "'verify' takes no --from")]
    [InlineData(new[] { "hash-list", "--dir", "d", "--from", "e" }, "'hash-list' takes no --from")]
    [InlineData(new[] { "record", "--profile", "ms-fonts", "--from", "d", "--dir", "e" }, "'record' takes no --dir")]
    [InlineData(new[] { "hash-list", "--profile", "ofl-only", "--dir", "d" }, "not both")]
    public void A_line_that_does_not_parse_exits_two_and_says_why(string[] args, string expected)
    {
        Run(out string stdout, out string stderr, args).ShouldBe(Program.ExitInfrastructure);

        stdout.ShouldBeEmpty();
        stderr.ShouldContain(expected);
        stderr.ShouldContain("usage: font-profiles");
    }

    /// <summary>
    /// FS-13 §2.5 defines exactly two profiles; a third is an amendment to that section. A
    /// misspelled one would otherwise look for a lock that is not there and read as a missing file.
    /// </summary>
    [Theory]
    [InlineData("suite")]
    [InlineData("ofl_only")]
    [InlineData("OFL-ONLY")]
    public void An_unknown_profile_is_refused_by_name(string profile)
    {
        Run(out _, out string stderr, "verify", "--profile", profile).ShouldBe(Program.ExitInfrastructure);

        stderr.ShouldContain("FNT008");
        stderr.ShouldContain("FS-13 §2.5 defines exactly ms-fonts and ofl-only");
    }

    [Fact]
    public void A_repo_root_that_is_not_one_is_refused()
    {
        string empty = Path.Combine(Path.GetTempPath(), "rendlio-fp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        try
        {
            Run(out _, out string stderr, "verify", "--profile", "ofl-only", "--repo-root", Path.Combine(empty, "nope"))
                .ShouldBe(Program.ExitInfrastructure);

            stderr.ShouldContain("could not locate the repo root");
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
        }
    }

    /// <summary>
    /// There is no exit code 1 anywhere in this tool, and that is a decision rather than an
    /// omission: FS-13 §4.2's 1 is a gate failure, which is a statement about the corpus, and
    /// nothing here has opened a workbook.
    /// </summary>
    [Fact]
    public void The_exit_ladder_is_zero_and_two_only()
    {
        Program.ExitOk.ShouldBe(0);
        Program.ExitInfrastructure.ShouldBe(2);
    }

    [Fact]
    public void Hash_list_over_a_directory_that_is_not_there_exits_two()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);

        tree.Run(out _, out string stderr, "hash-list", "--dir", Path.Combine(tree.Root, "absent"))
            .ShouldBe(Program.ExitInfrastructure);

        stderr.ShouldContain("FNT001");
    }
}
