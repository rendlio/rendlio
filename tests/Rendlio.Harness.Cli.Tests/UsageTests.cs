using System.Globalization;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The FS-13 §7 grammar and the FS-13 §4.2 exit codes: all twelve verbs parse, route and are
/// implemented, and no invocation that judged nothing exits 0.
/// </summary>
public sealed class UsageTests
{
    /// <summary>The twelve verbs of FS-13 §7, verbatim and in the FS's order.</summary>
    private static readonly string[] Fs13VerbOrder =
    [
        "validate",
        "intake",
        "coverage",
        "oracle-export",
        "rebaseline",
        "score",
        "pagecount",
        "run",
        "competitors",
        "export-benchmarks",
        "battery",
        "pdfa-sample",
    ];

    /// <summary>The same twelve, one per theory case.</summary>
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

    [Fact]
    public void The_verb_table_is_exactly_the_twelve_verbs_fs13_names()
    {
        // The grammar is settled in FS-13 §7. A thirteenth verb, or a renamed one, is an edit to
        // that table and has to redden this before it can be typed anywhere else — which is exactly
        // the route `intake` took to become the ninth, `pagecount` the tenth, `battery` the
        // eleventh and `pdfa-sample` the twelfth.
        Verbs.All.Select(verb => verb.Name).ShouldBe(Fs13VerbOrder, ignoreOrder: false);
    }

    [Fact]
    public void The_verb_table_is_the_one_fs13_writes_down()
    {
        // The other half of the assertion above: the list here is a copy, and a copy nobody compares
        // is a copy that drifts.
        Fs13VerbRows().Select(static row => row.Verb).ShouldBe(Fs13VerbOrder, ignoreOrder: false);
    }

    [Theory]
    [MemberData(nameof(Fs13Verbs))]
    public void Every_fs13_verb_is_recognised_rather_than_unknown(string verb)
    {
        Verbs.Find(verb).ShouldNotBeNull(
            $"'{verb}' is in FS-13 §7's table. A verb the dispatcher does not know answers 'unknown "
                + "verb', which reads exactly like a typo and sends the reader looking for one.");
    }

    [Fact]
    public void Twelve_verbs_are_implemented_in_this_build()
    {
        // Named rather than counted: which twelve is the fact a reader wants, and a count would stay
        // green while a verb quietly swapped places with another. Asserted rather than derived, so
        // that flipping `Implemented` is a diff a reviewer sees.
        //
        // `competitors` is implemented in the sense the other eleven are — it parses, routes, and
        // carries FS-13 §6 out to the end. What it will not do while tools/competitors.lock.json
        // pins nothing is run a competitor, and that refusal is the verb working (FS-13 OPEN-6);
        // CompetitorVerbTests holds both halves. `run` is the same shape against RUBRIC §12's blank
        // signatures, through the scoring legs it is made of — RunVerbTests holds both of its — and
        // `export-benchmarks` is that shape one section over: it carries FS-13 §5 out to the end and
        // refuses a run tree while §12 is unsigned, which ExportBenchmarksVerbTests holds both
        // halves of.
        //
        // Every row of the table is `Implemented` as of this change, and this row is what says so.
        // There is no companion list of unimplemented verbs to cross-check it against any more, and
        // none is needed: FS-13 §7 settles the grammar and lets a verb enter its table "only by an
        // edit to this table in the change that implements it", so a twelfth verb arrives already
        // implemented and `Implemented: false` cannot recur without that FS edit. The table itself
        // is pinned by The_verb_table_is_exactly_the_twelve_verbs_fs13_names above.
        //
        // `pdfa-sample` is the twelfth and is the same shape a third way over: it carries FS-07 §7's
        // corpus half out to the end and refuses a tree that does not hold every id
        // spec/corpus-sample.json names, which PdfaSampleVerbTests holds both halves of. Its
        // precondition is the corpus rather than a rule, so it is the one row here whose refusal a
        // signed rubric and a pinned oracle build would not move.
        Verbs.All.Where(verb => verb.Implemented).Select(verb => verb.Name)
            .ShouldBe(
                [
                    "validate",
                    "intake",
                    "coverage",
                    "oracle-export",
                    "rebaseline",
                    "score",
                    "pagecount",
                    "run",
                    "competitors",
                    "export-benchmarks",
                    "battery",
                    "pdfa-sample",
                ],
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
    public void A_verb_missing_a_required_option_is_a_usage_error(string commandLine)
    {
        string[] args = commandLine.Split(' ');

        ToolRun run = TestCorpus.Run(args);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("usage: '" + args[0] + "' requires ");
    }

    [Theory]
    [InlineData("run", "neither")]
    [InlineData("run --nightly --smoke", "both")]
    public void A_verb_with_an_exclusive_option_group_needs_exactly_one_of_them(
        string commandLine,
        string given)
    {
        // `run` is the only verb FS-13 §7 writes with a `(a | b)` clause, and it is a different
        // usage error from a missing required option: neither arm is required on its own, and both
        // together are a full-corpus run under a ten-minute budget, which is neither of §4's gates.
        ToolRun run = TestCorpus.Run([.. commandLine.Split(' '), "--repo-root", TestCorpus.RepoRoot]);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain(
            "usage: 'run' takes exactly one of --nightly or --smoke and was given " + given);
        run.Stdout.ShouldBeEmpty();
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

    /// <summary>FS-13 §7's verb table, one entry per row, in the FS's order.</summary>
    /// <returns>Each row's verb and the whole line it was read from.</returns>
    /// <remarks>
    /// Read as text rather than through a markdown parser, the reason <see cref="HrnTableTests"/>
    /// gives for the Warning-codes table.
    /// </remarks>
    private static List<(string Verb, string Line)> Fs13VerbRows()
    {
        string[] lines = File.ReadAllText(Absolute("docs/FS/FS-13-corpus-oracle-harness.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith("## 7. Harness CLI verbs", StringComparison.Ordinal));
        start.ShouldBeGreaterThan(-1, "FS-13 has no '## 7. Harness CLI verbs' heading.");

        var rows = new List<(string Verb, string Line)>();
        for (int index = start + 1; index < lines.Length && !lines[index].StartsWith("---", StringComparison.Ordinal); index++)
        {
            string line = lines[index].Trim();
            if (!line.StartsWith("| `harness ", StringComparison.Ordinal))
            {
                continue;
            }

            // "| `harness score --profile <p> [--ids ...]` | …" -> "score".
            string cell = line["| `harness ".Length..];
            rows.Add((cell.Split([' ', '`'], StringSplitOptions.RemoveEmptyEntries)[0], line));
        }

        return rows;
    }

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
