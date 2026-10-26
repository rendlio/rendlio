using System.Text.RegularExpressions;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// Pins <c>.github/workflows/corpus-nightly.yml</c>'s use of this tool against the tool's own
/// FS-13 §7 grammar.
/// </summary>
/// <remarks>
/// <para>The rest of this suite proves the grammar behaves; nothing proved the one workflow that
/// invokes it speaks that grammar. That gap is not hypothetical here: before this change the job ran
/// <c>score --corpus … --baseline … --out …</c> against <c>tests/Rendlio.Harness</c> — three options
/// §7 does not define, without the <c>--profile</c> it requires, against a project that has no entry
/// point to run. Every part of it was impossible, and it survived because the job is disarmed
/// (<c>NIGHTLY_ENABLED</c>) and because the two files were only ever read one at a time.</para>
/// <para>So the invocation is replayed through <see cref="CommandLine.Parse"/> rather than matched as
/// a string: a string match pins the spelling that happens to be committed, while a parse pins the
/// property that matters — that the workflow's command line is one this build can carry out. The
/// same arrangement <c>tools/sec-status.Tests/WeeklyWorkflowTests</c> and
/// <c>tests/Rendlio.Fuzz.Tests/FuzzNightlyMatrixTests</c> use for their own workflows.</para>
/// <para>Deliberately not asserted: the cron expression, the <c>NIGHTLY_ENABLED</c> arming, the
/// missing <c>[self-hosted, corpus]</c> runner and the az-CLI OIDC fetch. Those are operator matters
/// (FS-13 §4.2), and a test that pinned them would make an ops decision need a code change.</para>
/// </remarks>
public sealed class NightlyWorkflowTests
{
    private const string Workflow = ".github/workflows/corpus-nightly.yml";

    /// <summary>The project that carries the <c>harness</c> entry point.</summary>
    private const string CliProject = "tests/Rendlio.Harness.Cli";

    /// <summary>
    /// The configuration the build step writes and every run step therefore has to read. Both halves
    /// are asserted because <c>--no-build</c> against the other configuration reads an assembly this
    /// job never built — which fails as "not found" on a clean runner and, on anything with a warm
    /// tree, silently measures stale bits.
    /// </summary>
    private const string Configuration = "Release";

    /// <summary>One <c>dotnet run --project … -- &lt;args&gt;</c> of the workflow.</summary>
    /// <param name="Project">The <c>--project</c> value.</param>
    /// <param name="DotnetOptions">What lies between the project and the <c>--</c> separator.</param>
    /// <param name="Arguments">Everything after the separator — the tool's own command line.</param>
    private sealed record HarnessStep(string Project, string DotnetOptions, string[] Arguments);

    [Fact]
    public void Every_harness_invocation_parses_against_the_fs13_grammar()
    {
        List<HarnessStep> steps = HarnessSteps();

        foreach (HarnessStep step in steps)
        {
            string line = string.Join(' ', step.Arguments);
            CommandLine.Result parsed = CommandLine.Parse(step.Arguments);

            parsed.UsageError.ShouldBeNull(
                $"{Workflow} runs `harness {line}`, which this build answers with a usage error and "
                    + "exit 2 (FS-13 §4.2 infrastructure error) — the job would fail having measured "
                    + "nothing, and the failure would name the command line rather than the corpus.");
            parsed.Invocation.ShouldNotBeNull($"`harness {line}` did not parse.");

            // A verb that routes to exit 2 today is fine and expected — `run --nightly` lands with
            // the FS-13 §3/§4 children. A verb §7 does not define is not: it would mean the workflow
            // and the FS have diverged, which is the state this class exists to make loud.
            Verbs.Find(step.Arguments[0]).ShouldNotBeNull(
                $"{Workflow} names verb '{step.Arguments[0]}', which FS-13 §7 does not define.");
        }
    }

    [Fact]
    public void Every_harness_invocation_runs_the_project_that_carries_the_entry_point()
    {
        // tests/Rendlio.Harness is an xUnit assembly of hostile-input byte factories with no entry
        // point, and `dotnet run` against it cannot start. It is one character away from this
        // project's name, it is what the workflow used to name, and the failure it produces —
        // "cannot find a project to run" — reads as a broken checkout rather than a wrong path.
        foreach (HarnessStep step in HarnessSteps())
        {
            step.Project.ShouldBe(
                CliProject,
                $"{Workflow} must run the harness from {CliProject}, the project whose "
                    + "OutputType is Exe.");
        }

        string cli = File.ReadAllText(Absolute(CliProject + "/Rendlio.Harness.Cli.csproj"));
        cli.ShouldContain("<OutputType>Exe</OutputType>");
        cli.ShouldContain("<AssemblyName>harness</AssemblyName>");
    }

    [Fact]
    public void The_run_configuration_is_the_one_the_build_step_wrote()
    {
        string yaml = Read();

        yaml.ShouldContain(
            "dotnet build " + CliProject + " -c " + Configuration,
            customMessage: $"{Workflow} runs the harness --no-build, so it has to build the same "
                + "project in the same configuration first.");

        foreach (HarnessStep step in HarnessSteps())
        {
            // Not "-c Release appears somewhere in the file": each run step carries its own dotnet
            // options, and a step that lost the switch would resolve bin/Debug/ on its own.
            step.DotnetOptions.ShouldContain("-c " + Configuration);
            step.DotnetOptions.ShouldContain("--no-build");
        }
    }

    [Fact]
    public void The_corpus_is_validated_before_it_is_scored()
    {
        // FS-13 §1.3: an invalid sidecar excludes the file and fails the run. Scored first, a corpus
        // whose metadata does not describe it produces bands attributed to ids nobody can trust —
        // and a partial blob fetch, which is what the step above these two does, shows up as exactly
        // that. The order is the check; the workflow's own comment states it.
        List<HarnessStep> steps = HarnessSteps();

        int validate = IndexOfVerb(steps, "validate");
        int nightly = IndexOfVerb(steps, "run");

        validate.ShouldBeGreaterThanOrEqualTo(0, $"{Workflow} no longer validates the corpus at all.");
        nightly.ShouldBeGreaterThanOrEqualTo(0, $"{Workflow} no longer scores the corpus at all.");
        validate.ShouldBeLessThan(
            nightly,
            $"{Workflow} must validate the sidecars before it scores against them.");
    }

    [Fact]
    public void The_uploaded_artefact_names_the_public_tier_only()
    {
        // FS-13 §1.6: a confidential file may never reach a public CI log, artefact or scoreboard,
        // and `runs/` holds both tiers side by side. So the glob is what enforces the isolation, not
        // the directory — HRN008 is the code for getting this wrong, and an upload is the one step
        // that gets it wrong irreversibly.
        var artefacts = new List<string>();

        foreach (Match match in Regex.Matches(Read(), @"^\s*path:\s*(?<path>\S+)\s*$", RegexOptions.Multiline))
        {
            string path = match.Groups["path"].Value;
            if (path.Contains("runs", StringComparison.Ordinal))
            {
                artefacts.Add(path);
            }
        }

        // Self-check: no upload of the runs tree at all would make the assertion below pass over
        // nothing, and this workflow's whole output is that tree.
        artefacts.ShouldNotBeEmpty($"{Workflow} uploads nothing from the runs/ tree.");

        foreach (string artefact in artefacts)
        {
            artefact.ShouldContain(
                "PUB-",
                customMessage: $"{Workflow} uploads '{artefact}', which does not restrict itself to "
                    + "the public tier. FS-13 §1.6 keeps confidential files out of artefacts.");
        }
    }

    /// <summary>Every harness invocation in the workflow, in file order.</summary>
    private static List<HarnessStep> HarnessSteps()
    {
        // The workflow writes one argument per line so a reviewer can read the command; it is only a
        // command once the trailing backslashes are joined up, which is what the shell does with it.
        string joined = Regex.Replace(
            Read().Replace("\r\n", "\n", StringComparison.Ordinal),
            @"\\\n\s*",
            " ");

        var steps = new List<HarnessStep>();
        foreach (Match match in Regex.Matches(
            joined,
            @"dotnet run --project (?<project>\S+)(?<options>[^\n]*?) -- (?<args>[^\n]+)"))
        {
            steps.Add(new HarnessStep(
                match.Groups["project"].Value,
                match.Groups["options"].Value,
                [.. match.Groups["args"].Value.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]));
        }

        // Self-check rather than a bare foreach over nothing: every assertion in this class is a loop
        // over this list, so a workflow whose `dotnet run` lines this scan cannot read has to fail
        // here and not silently everywhere. A floor and not an equality: which verbs the nightly runs
        // is the business of the two tests below, and a sibling child adding a step should red on
        // what its command line says rather than on the number of them.
        steps.ShouldNotBeEmpty(
            $"{Workflow} runs no `harness` verb this scan can read — every assertion in this class "
                + "would pass over nothing.");

        return steps;
    }

    private static int IndexOfVerb(List<HarnessStep> steps, string verb)
    {
        for (int index = 0; index < steps.Count; index++)
        {
            if (string.Equals(steps[index].Arguments[0], verb, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static string Read() => File.ReadAllText(Absolute(Workflow));

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
