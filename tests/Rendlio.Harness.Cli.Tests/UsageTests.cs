using System.Globalization;
using System.Text.RegularExpressions;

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

    /// <summary>Number words as README §2 spells them, over the range a verb count can take.</summary>
    /// <remarks>
    /// Extended past <c>ten</c> by RE-1277, which is what a table like this is for: the index is the
    /// count, so an eleventh verb whose cardinal the table cannot express throws
    /// <see cref="IndexOutOfRangeException"/> before any assertion can fail — a red nobody can read
    /// as a drifted document. The range ends where a verb count plausibly ends and is widened, not
    /// wrapped, when it does not.
    /// </remarks>
    private static readonly string[] Cardinals =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen",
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

    [Fact]
    public void The_pagecount_default_profile_is_the_one_fs13_states()
    {
        // `--profile` is optional on this verb alone, so the parser cannot refuse a run that omits
        // it and something has to choose. FS-13 §7's row states the choice; Program holds a copy of
        // it. A copy nobody compares is a copy that drifts — and this one drifts silently, because
        // every test that omits `--profile` would go on passing under whatever the new default is.
        string row = Fs13VerbRow(Verbs.PageCountVerb);

        Match stated = Regex.Match(row, @"`--profile` defaults to `(?<profile>[^`]+)`");

        stated.Success.ShouldBeTrue(
            "FS-13 §7's `" + Verbs.PageCountVerb + "` row states the default in the form "
                + "``--profile` defaults to `<name>``. Found: " + row);
        Program.DefaultPageCountProfile.ShouldBe(stated.Groups["profile"].Value);
    }

    [Fact]
    public void The_pdfa_sample_defaults_are_the_ones_fs13_states()
    {
        // Both of this verb's options are optional, so the parser refuses neither and Program
        // chooses both. FS-13 §7's row states both choices; two copies nobody compares are two
        // copies that drift, and these drift silently — every test that omits the options goes on
        // passing under whatever the new defaults are.
        //
        // The profile default is the interesting half: it is deliberately NOT `pagecount`'s, because
        // PDF/A-2b conformance is not a font-profile measurement and the free choice was spent on
        // the profile a runner can materialise from the committed lock. A change that quietly made
        // it `ms-fonts` would put FS-07 §7's corpus bar out of reach of every machine that is not
        // the licensed rig, and would do it without a failing test — this is that test.
        string row = Fs13VerbRow(Verbs.PdfaSampleVerb);

        Match profile = Regex.Match(row, @"`--profile` defaults to `(?<profile>[^`]+)`");
        profile.Success.ShouldBeTrue(
            "FS-13 §7's `" + Verbs.PdfaSampleVerb + "` row states the default in the form "
                + "``--profile` defaults to `<name>``. Found: " + row);
        Program.DefaultPdfaSampleProfile.ShouldBe(profile.Groups["profile"].Value);

        Match destination = Regex.Match(row, @"`--out` defaults to `(?<out>[^`]+)`");
        destination.Success.ShouldBeTrue(
            "FS-13 §7's `" + Verbs.PdfaSampleVerb + "` row states the destination in the form "
                + "``--out` defaults to `<dir>``. Found: " + row);
        PdfaSampleRun.DefaultOutputDirectory.ShouldBe(destination.Groups["out"].Value);

        // And it is not the fixture half's directory. Fs07PdfA2bChecklistTests clears that tree and
        // asserts its exact contents, and verapdf-gate.ps1 searches it recursively — so a default
        // inside it would either lose these documents to that clear or count them as fixtures.
        PdfaSampleRun.DefaultOutputDirectory.ShouldNotBe("artifacts/pdf-a2b");
        PdfaSampleRun.DefaultOutputDirectory.StartsWith("artifacts/pdf-a2b/", StringComparison.Ordinal)
            .ShouldBeFalse(
                "FS-13 §7 puts this verb's documents BESIDE the fixture half's directory, never "
                    + "inside it");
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
    public void The_projects_readme_states_the_same_verb_table_this_build_carries()
    {
        // `tests/Rendlio.Harness.Cli/README.md` §2 is the table an operator reads before typing
        // anything, and it is a public file. Nothing else in the tree compares it with `Verbs.All`,
        // so a verb that gained an implementation — as `competitors` just did — could leave the
        // document saying it exits 2, which is worse than silence: it reads as a decision.
        //
        // Both halves are read back. The rows, because a verb missing from the table is a verb an
        // operator does not know exists; and the cardinal of the sentence above it, because a number
        // in prose has nothing behind it unless something counts the thing it claims. One cardinal
        // rather than the three that sentence carried while a verb was still unimplemented: it now
        // states a single count and claims implementation of all of them, so what is left to check
        // is that the count is the table's length and that every row agrees — which the loop above
        // does, row by row, against `Verbs.All`.
        // §2 alone: §11's runbook has a table of `harness competitors` invocations whose rows begin
        // the same way, and a sweep of the whole file reads three of them as verbs.
        string readme = Section(
            File.ReadAllText(Path.Combine(TestCorpus.RepoRoot, "tests", "Rendlio.Harness.Cli", "README.md")),
            "## 2. Verbs");

        (string Verb, string Status)[] rows =
        [
            .. readme
                .Split('\n')
                .Where(line => line.StartsWith("| `harness ", StringComparison.Ordinal))
                .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
                .Select(cells => (Verb: cells[1].Split(' ')[1].TrimEnd('`'), Status: cells[2])),
        ];

        rows.Select(row => row.Verb).Order(StringComparer.Ordinal)
            .ShouldBe(
                Verbs.All.Select(verb => verb.Name).Order(StringComparer.Ordinal),
                ignoreOrder: false,
                "README §2's table must carry every FS-13 §7 verb and no others");

        foreach ((string verb, string status) in rows)
        {
            bool documented = status.StartsWith("implemented", StringComparison.Ordinal);
            status.StartsWith(documented ? "implemented" : "routes", StringComparison.Ordinal).ShouldBeTrue(
                "'" + verb + "' has a status this row cannot read: " + status);

            documented.ShouldBe(
                Verbs.All.Single(row => string.Equals(row.Name, verb, StringComparison.Ordinal)).Implemented,
                "README §2 and Verbs.All disagree about 'harness " + verb + "'");
        }

        int implemented = rows.Count(row => row.Status.StartsWith("implemented", StringComparison.Ordinal));
        Match stated = new Regex(
            @"All (?<all>[A-Za-z]+) verbs of FS-13 §7 parse, route and are implemented",
            RegexOptions.None)
            .Match(readme);

        stated.Success.ShouldBeTrue(
            "README §2 no longer states its counts in the form this row reads them back");

        // Case-insensitively: whether the cardinal is capitalised is the prose's business and not
        // this row's.
        static void Same(Match match, string group, string expected) =>
            string.Equals(match.Groups[group].Value, expected, StringComparison.OrdinalIgnoreCase)
                .ShouldBeTrue(
                    "README §2 says '" + match.Groups[group].Value + "' " + group + " verbs; the table"
                        + " has '" + expected + "'");

        Same(stated, "all", Cardinals[rows.Length]);
        implemented.ShouldBe(
            rows.Length,
            "README §2's sentence says every verb of FS-13 §7 is implemented; its own table does not");
    }

    /// <summary>One markdown section of a document: its heading, down to the next one of any level.</summary>
    /// <remarks>
    /// Self-checking on the heading, so a renamed or renumbered section reddens rather than
    /// silently handing back an empty string for the assertions above to pass over.
    /// </remarks>
    private static string Section(string document, string heading)
    {
        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, "the document no longer carries the heading '" + heading + "'");

        int end = document.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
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

    /// <summary>One row of FS-13 §7's verb table.</summary>
    /// <param name="verb">The verb the row names.</param>
    /// <returns>The whole line.</returns>
    private static string Fs13VerbRow(string verb) =>
        Fs13VerbRows()
            .Where(row => string.Equals(row.Verb, verb, StringComparison.Ordinal))
            .Select(static row => row.Line)
            .SingleOrDefault()
        ?? throw new InvalidOperationException($"FS-13 §7's table has no '{verb}' row.");

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
