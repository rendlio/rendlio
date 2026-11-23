using System.Globalization;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The FS-13 §7 grammar and the FS-13 §4.2 exit codes: all nine verbs parse and route, the two
/// that are not implemented say so under exit 2, and no invocation that judged nothing exits 0.
/// </summary>
public sealed class UsageTests
{
    /// <summary>The nine verbs of FS-13 §7, verbatim and in the FS's order.</summary>
    private static readonly string[] Fs13VerbOrder =
    [
        "validate",
        "intake",
        "coverage",
        "oracle-export",
        "rebaseline",
        "score",
        "run",
        "competitors",
        "export-benchmarks",
    ];

    /// <summary>The same nine, one per theory case.</summary>
    public static TheoryData<string> Fs13Verbs
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string verb in Fs13VerbOrder)
            {
                data.Add(verb);
            }

            return data;
        }
    }

    /// <summary>The two §7 verbs no build carries out yet, with a satisfying command line each.</summary>
    public static TheoryData<string, string[]> UnimplementedVerbs =>
        new()
        {
            { "run", ["run", "--nightly"] },
            { "export-benchmarks", ["export-benchmarks"] },
        };

    [Fact]
    public void The_verb_table_is_exactly_the_nine_verbs_fs13_names()
    {
        // The grammar is settled in FS-13 §7. A tenth verb, or a renamed one, is an edit to that
        // table and has to redden this before it can be typed anywhere else — which is exactly the
        // route `intake` took to become the ninth.
        Verbs.All.Select(verb => verb.Name).ShouldBe(Fs13VerbOrder, ignoreOrder: false);
    }

    [Fact]
    public void The_verb_table_is_the_one_fs13_writes_down()
    {
        // The other half of the assertion above: the list here is a copy, and a copy nobody compares
        // is a copy that drifts. Read as text rather than through a markdown parser, the reason
        // HrnTableTests gives for the Warning-codes table.
        string[] lines = File.ReadAllText(Absolute("docs/FS/FS-13-corpus-oracle-harness.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith("## 7. Harness CLI verbs", StringComparison.Ordinal));
        start.ShouldBeGreaterThan(-1, "FS-13 has no '## 7. Harness CLI verbs' heading.");

        var declared = new List<string>();
        for (int index = start + 1; index < lines.Length && !lines[index].StartsWith("---", StringComparison.Ordinal); index++)
        {
            string line = lines[index].Trim();
            if (!line.StartsWith("| `harness ", StringComparison.Ordinal))
            {
                continue;
            }

            // "| `harness score --profile <p> [--ids ...]` | …" -> "score".
            string cell = line["| `harness ".Length..];
            declared.Add(cell.Split([' ', '`'], StringSplitOptions.RemoveEmptyEntries)[0]);
        }

        declared.ShouldBe(Fs13VerbOrder, ignoreOrder: false);
    }

    [Theory]
    [MemberData(nameof(Fs13Verbs))]
    public void Every_fs13_verb_is_recognised_rather_than_unknown(string verb)
    {
        Verbs.Find(verb).ShouldNotBeNull(
            $"'{verb}' is in FS-13 §7's table. A verb the dispatcher does not know answers 'unknown "
                + "verb', which reads exactly like a typo and sends the reader looking for one.");
    }

    [Theory]
    [MemberData(nameof(UnimplementedVerbs))]
    public void An_unimplemented_verb_parses_routes_and_exits_two(string verb, string[] args)
    {
        ToolRun run = TestCorpus.Run([.. args, "--repo-root", TestCorpus.RepoRoot]);

        // 2, not 1: FS-13 §4.2's gate failure means the corpus said no, and nothing here asked it.
        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("harness " + verb + ": not implemented in this build");
        run.Stdout.ShouldBeEmpty("a verb that did nothing must not write a verdict");
    }

    [Fact]
    public void Seven_verbs_are_implemented_in_this_build()
    {
        // Named rather than counted: which seven is the fact a reader wants, and a count would stay
        // green while a verb quietly swapped places with another. Asserted rather than derived, so
        // that flipping `Implemented` is a diff a reviewer sees.
        //
        // `competitors` is implemented in the sense the other six are — it parses, routes, and
        // carries FS-13 §6 out to the end. What it will not do while tools/competitors.lock.json
        // pins nothing is run a competitor, and that refusal is the verb working (FS-13 OPEN-6);
        // CompetitorVerbTests holds both halves.
        Verbs.All.Where(verb => verb.Implemented).Select(verb => verb.Name)
            .ShouldBe(
                ["validate", "intake", "coverage", "oracle-export", "rebaseline", "score", "competitors"],
                ignoreOrder: false);
    }

    [Fact]
    public void Every_verb_is_either_implemented_or_routed_and_never_both_lists()
    {
        // Self-check for the pair above: UnimplementedVerbs is hand-written theory data, so a verb
        // that gained an implementation without leaving that list would be asserted to exit 2 while
        // doing its job — and one dropped from both lists would be asserted nowhere at all.
        string[] routed = [.. UnimplementedVerbs.Select(row => (string)row[0]).Distinct(StringComparer.Ordinal)];
        string[] implemented = [.. Verbs.All.Where(verb => verb.Implemented).Select(verb => verb.Name)];

        routed.Intersect(implemented, StringComparer.Ordinal).ShouldBeEmpty();
        routed.Concat(implemented).Order(StringComparer.Ordinal).ShouldBe(
            [.. Fs13VerbOrder.Order(StringComparer.Ordinal)],
            ignoreOrder: false);
    }

    [Fact]
    public void Help_writes_the_grammar_to_stdout_and_exits_zero()
    {
        ToolRun run = TestCorpus.Run("--help");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldBeEmpty();
        foreach (Verb verb in Verbs.All)
        {
            run.Stdout.ShouldContain(verb.Usage);
        }

        run.Stdout.ShouldContain("0 pass, 1 gate failure, 2 infrastructure error");
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("validate --help")]
    [InlineData("rebaseline --help")]
    [InlineData("score -h")]
    [InlineData("run --nightly --help")]
    public void Help_is_answered_wherever_it_appears_on_the_line(string commandLine)
    {
        // `harness rebaseline --help` is the first thing typed after a verb exits 2 pointing at the
        // grammar. Parsed as an option of the verb it comes back as "takes no option '--help'" under
        // exit 2, which reads exactly like a typo — and `rebaseline --help` would additionally be
        // told it is missing --old and --new, neither of which the reader has yet been shown.
        ToolRun run = TestCorpus.Run(commandLine.Split(' '));

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldBeEmpty();
        run.Stdout.ShouldContain("usage: harness <verb> [options]");
    }

    [Fact]
    public void A_bare_invocation_writes_usage_to_stderr_and_exits_two()
    {
        ToolRun run = TestCorpus.Run();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("usage: no verb given");
        run.Stdout.ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_verb_names_the_ones_that_exist()
    {
        ToolRun run = TestCorpus.Run("scoreboard");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("unknown verb 'scoreboard'");
        run.Stderr.ShouldContain("export-benchmarks");
    }

    [Theory]
    [InlineData("rebaseline")]
    [InlineData("rebaseline --old 16.0.1-MEC")]
    [InlineData("rebaseline --new 16.0.2-MEC")]
    [InlineData("score")]
    [InlineData("run")]
    public void A_verb_missing_a_required_option_is_a_usage_error(string commandLine)
    {
        string[] args = commandLine.Split(' ');

        ToolRun run = TestCorpus.Run(args);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("usage: '" + args[0] + "' requires ");
    }

    [Fact]
    public void An_option_the_verb_does_not_take_is_a_usage_error()
    {
        ToolRun run = TestCorpus.Run("validate", "--profile", "ms-fonts");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("'validate' takes no option '--profile'");
    }

    [Fact]
    public void An_option_swallowing_the_next_option_is_a_usage_error()
    {
        // `score --profile --ids a b` would otherwise score a font profile called "--ids".
        ToolRun run = TestCorpus.Run("score", "--profile", "--ids", "PUB-0001");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("--profile requires a value, but the next argument is '--ids'");
    }

    [Fact]
    public void A_repeated_option_is_a_usage_error()
    {
        ToolRun run = TestCorpus.Run("score", "--profile", "ms-fonts", "--profile", "ofl-only");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("--profile was given twice");
    }

    [Fact]
    public void A_list_option_collects_every_value_up_to_the_next_option()
    {
        CommandLine.Result parsed = CommandLine.Parse(
            ["score", "--ids", "PUB-0001", "PUB-0002", "PUB-0003", "--profile", "ms-fonts"]);

        parsed.UsageError.ShouldBeNull();
        parsed.Invocation.ShouldNotBeNull();
        parsed.Invocation.Values["--ids"].ShouldBe(["PUB-0001", "PUB-0002", "PUB-0003"]);
        parsed.Invocation.Value("--profile").ShouldBe("ms-fonts");
    }

    [Fact]
    public void The_nightly_switch_is_a_flag_and_not_a_value_carrier()
    {
        CommandLine.Result parsed = CommandLine.Parse(["run", "--nightly"]);

        parsed.UsageError.ShouldBeNull();
        parsed.Invocation.ShouldNotBeNull();
        parsed.Invocation.Given("--nightly").ShouldBeTrue();
        parsed.Invocation.Value("--nightly").ShouldBeNull();
    }

    [Fact]
    public void The_three_exit_codes_are_the_ones_fs13_defines_and_no_others()
    {
        // Pinned because the engine's ladder (FS-10 §4) collides with this one on 1 and 2 with
        // different meanings, and a nightly workflow cannot tell them apart from the number alone.
        Program.ExitPass.ShouldBe(0);
        Program.ExitGateFailure.ShouldBe(1);
        Program.ExitInfrastructure.ShouldBe(2);
    }

    [Fact]
    public void A_repo_root_that_is_not_one_is_an_infrastructure_error()
    {
        string missing = Path.Combine(
            Path.GetTempPath(),
            "rh-not-a-repo-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

        ToolRun run = TestCorpus.Run("validate", "--repo-root", missing);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("could not locate the repo root");
    }

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
