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
    public void The_binary_this_workflow_runs_on_ubuntu_carries_the_native_it_shapes_with()
    {
        // THE DEFECT THIS EXISTS FOR, and it shipped once. HarfBuzzSharp's own nuspec brings the
        // Win32 and macOS satellites and no Linux one, so `libHarfBuzzSharp` is simply absent on the
        // runner and the first shaping call throws DllNotFoundException. RE-1086 made `ScoreRun`
        // compose FS-03 §13.1's probe for real, which put this binary on that path — pass 1's
        // AutoHeightCells lays a cell out for FS-03 §3.2's row measurement — while the project
        // carried no Linux native asset. This job `dotnet run`s that binary on ubuntu, so the first
        // corpus entry with a chart frame or a CF range AND an auto-height-eligible row would have
        // ended the whole run at Program's top-level handler.
        //
        // NEITHER HALF OF THIS IS REDUNDANT WITH THE SUITE AROUND IT, which is the reason it is a
        // test and not a comment on the csproj. `tools/linux-gate` builds and tests assemblies and
        // never runs this binary, and tests/Rendlio.Harness.Cli.Tests declares the package itself —
        // so every Linux row in the tree stays green with the tool's own copy missing. Green *with*
        // the package is not red *without* it (docs/DEVELOPMENT.md §6 row 7).
        string cli = File.ReadAllText(Absolute(CliProject + "/Rendlio.Harness.Cli.csproj"));

        cli.ShouldContain(
            "HarfBuzzSharp.NativeAssets.Linux",
            customMessage: CliProject + " is an Exe that shapes text, and this workflow runs it on "
                + "ubuntu-latest. Without the Linux native asset the first workbook whose rows FS-03 "
                + "§3.2 measures throws DllNotFoundException. The package is pinned in "
                + "Directory.Packages.props and spec/dependency-policy.json gives it "
                + "\"restriction\": \"none\", so adding it back is one line.");

        // And the declaration is not the claim — the produced output is. A RID-less build puts each
        // satellite under runtimes/<rid>/native/ and the host resolves it through the deps file at
        // run time, so this file is present in a Windows build too and the row is not platform-
        // conditional. Read out of the tool's OWN output directory rather than this suite's: this
        // one carries the same native from its own PackageReference, so it cannot tell the two apart.
        string native = Path.Combine(
            Absolute(CliProject),
            "bin",
            BuiltConfiguration(),
            "net10.0",
            "runtimes",
            "linux-x64",
            "native",
            "libHarfBuzzSharp.so");

        File.Exists(native).ShouldBeTrue(
            "the harness binary's own output must carry libHarfBuzzSharp.so and does not: " + native);
    }

    /// <summary>The configuration this suite was built in, for reading a sibling project's output.</summary>
    /// <returns><c>Debug</c> or <c>Release</c>.</returns>
    /// <remarks>
    /// Taken from this assembly's own path rather than from <see cref="Configuration"/>: that
    /// constant is what the *workflow* builds, and a local run is Debug. `Platform` is pinned to
    /// AnyCPU repo-wide (Directory.Build.props, FS-00 §5), so the output tree has no platform
    /// segment to account for and `bin/&lt;Configuration&gt;/&lt;TFM&gt;` is the whole of it.
    /// </remarks>
    private static string BuiltConfiguration() =>
        new DirectoryInfo(AppContext.BaseDirectory).Parent?.Name ?? Configuration;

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
    public void The_corpus_half_of_fs07_7_is_emitted_here_and_then_validated_over_what_was_emitted()
    {
        // FS-07 §7's veraPDF row runs "on every PdfA2b fixture and on the corpus sample". build.yml
        // does the fixture half; this workflow is the only one with a corpus, so it does the other.
        // Two steps, and the failure this pins is the one that would leave both of them green while
        // measuring nothing: a gate pointed at a directory the emission did not write. `-Documents`
        // has a DEFAULT, so a dropped `--out` or a mistyped path does not fail the script — it
        // validates the fixture half's directory instead, or an absent one, and neither answer is
        // about the corpus sample.
        List<HarnessStep> steps = HarnessSteps();
        string yaml = Read();

        int emit = IndexOfVerb(steps, Verbs.PdfaSampleVerb);
        emit.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Workflow} no longer runs `harness {Verbs.PdfaSampleVerb}`. FS-13 §7's row for that "
                + "verb and FS-07 §7's own paragraph both name this workflow as where the corpus "
                + "half runs; a tree where neither does is one where that half is unclaimed again.");

        string[] arguments = steps[emit].Arguments;
        int flag = Array.IndexOf(arguments, Verbs.OutOption);
        flag.ShouldBeGreaterThanOrEqualTo(0, $"the `{Verbs.PdfaSampleVerb}` step names no {Verbs.OutOption}.");
        (flag + 1).ShouldBeLessThan(arguments.Length, $"{Verbs.OutOption} has no value.");
        string emitted = arguments[flag + 1];

        // The gate, over that directory and not over the default.
        Match gate = Regex.Match(
            yaml,
            @"verapdf-gate\.ps1\s+-Documents\s+(?<documents>\S+)\s+-Output\s+(?<output>\S+)");

        gate.Success.ShouldBeTrue(
            $"{Workflow} runs no `verapdf-gate.ps1 -Documents <dir> -Output <dir>` step, so nothing "
                + "here takes FS-07 §7's zero-failed-rules bar over the documents the step above "
                + "wrote. Emitting them and not validating them is the half of that sentence this "
                + "workflow exists to close.");

        gate.Groups["documents"].Value.ShouldBe(
            emitted,
            $"the gate validates '{gate.Groups["documents"].Value}' and `harness "
                + $"{Verbs.PdfaSampleVerb}` wrote '{emitted}'. -Documents defaults to the FIXTURE "
                + "half's directory, so a mismatch is a green step measuring the wrong population.");

        gate.Groups["output"].Value.ShouldNotBe(
            "artifacts/verapdf",
            "that is build.yml's fixture-half artefact. Two halves of one sentence sharing one "
                + "output directory is an evidence pack whose contents depend on which job wrote it "
                + "last.");

        // And the binary a candidate render starts. This project references src/Rendlio.Cli
        // deliberately NOT at all (RendlioSheetsCli.Binary), so the harness build above produces no
        // `rendlio` and the adapter fails naming a build that did not happen.
        yaml.ShouldContain(
            "dotnet build src/Rendlio.Cli -c " + Configuration,
            customMessage: $"{Workflow} renders candidates, and every render starts the shipped CLI "
                + "as a process. Nothing in the harness build produces it: the pipeline holds no "
                + "ProjectReference to src/Rendlio.Cli so that a byte factory cannot follow the code "
                + "under test.");
    }

    /// <summary>
    /// The documents under <c>runs/</c> that may be uploaded whole, and the reason each may.
    /// </summary>
    /// <remarks>
    /// FS-13 §1.6's rule is about what a confidential file's ROW may reach, and there are two ways to
    /// satisfy it. A per-file tree like <c>runs/&lt;version&gt;/&lt;profile&gt;/&lt;id&gt;/</c> is
    /// satisfied by the glob, because the id is in the path. The §4 gate documents are not: they are
    /// one file per run, and what makes them safe is that <see cref="NightlyRun"/> composes them with
    /// public rows and confidential COUNTS and writes every one of them through
    /// <see cref="HarnessReports.Write(string, string)"/> — the public-mode overload, which refuses a
    /// document carrying a confidential reference on every machine, registered store or not, because
    /// a nightly reads no store (FS-13 <c>OPEN-34</c>). So they are listed here by name and the list
    /// is the writer's own constants — a
    /// fourth document appearing in an upload has to be added here deliberately, and the reason above
    /// has to be true of it.
    /// </remarks>
    private static readonly string[] GuardedGateDocuments =
    [
        NightlyRun.GateFileName,
        NightlyRun.SummaryFileName,
        NightlyRun.IssueFileName,
    ];

    [Fact]
    public void The_uploaded_artefact_names_the_public_tier_only()
    {
        // FS-13 §1.6: a confidential file may never reach a public CI log, artefact or scoreboard,
        // and `runs/` holds both tiers side by side. So the glob is what enforces the isolation, not
        // the directory — HRN008 is the code for getting this wrong, and an upload is the one step
        // that gets it wrong irreversibly.
        string[] artefacts =
        [
            .. UploadedPaths(Read()).Where(path => path.Contains("runs", StringComparison.Ordinal)),
        ];

        // Self-check: no upload of the runs tree at all would make the assertion below pass over
        // nothing, and this workflow's whole output is that tree.
        artefacts.ShouldNotBeEmpty($"{Workflow} uploads nothing from the runs/ tree.");

        foreach (string artefact in artefacts)
        {
            bool guarded = GuardedGateDocuments.Any(name =>
                artefact.EndsWith("runs/nightly/" + name, StringComparison.Ordinal));

            (artefact.Contains("PUB-", StringComparison.Ordinal) || guarded).ShouldBeTrue(
                $"{Workflow} uploads '{artefact}', which neither restricts itself to the public tier "
                    + "nor is one of the §4 gate documents the harness writes through the isolation "
                    + "guard. FS-13 §1.6 keeps confidential files out of artefacts.");
        }
    }

    [Fact]
    public void The_workflow_runs_the_section_1_7_coverage_verb()
    {
        // FS-13 §1.7 plans its weekly cadence as a step in THIS workflow rather than a second
        // scheduled job, because the verb needs the corpus tree this job's blob fetch produces and
        // nothing else in CI has one. Informational until OPEN-18 — which is a `continue-on-error`
        // on the step and not a property of the verb, whose own exit code is already blocking.
        List<HarnessStep> steps = HarnessSteps();

        IndexOfVerb(steps, "coverage").ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Workflow} no longer runs `harness coverage`; FS-13 §1.7 names this workflow as where "
                + "that check is scheduled.");

        Read().ShouldContain(
            "continue-on-error: true",
            customMessage: $"{Workflow}'s coverage step must not block while FS-13 OPEN-18 leaves the "
                + "M1 row unsatisfiable by any corpus.");
    }

    [Fact]
    public void The_write_back_and_the_issue_have_the_permissions_they_need()
    {
        // FS-13 §4.2 rules 3 and 4 commit two files and file an issue. A workflow that did the work
        // and could not record it would leave a freeze nobody can see, which is worse than no freeze:
        // the run would be red for a reason the repository does not carry.
        string yaml = Read();

        yaml.ShouldContain("contents: write");
        yaml.ShouldContain("issues: write");
        yaml.ShouldContain("git push origin HEAD:main");
        yaml.ShouldContain(BandBaseline.RelativePath);
        yaml.ShouldContain(MergeFreeze.RelativePath);
        yaml.ShouldContain("gh issue create");
        yaml.ShouldContain(
            "runs/nightly/" + NightlyRun.IssueFileName,
            customMessage: "the issue body is a document the verb wrote, not markdown built in YAML");
    }

    [Fact]
    public void The_gates_exit_code_is_still_the_jobs_verdict()
    {
        // The scoring step carries `continue-on-error` so that FS-13 §4.2 rule 3's consequences — the
        // freeze, the write-back, the issue — run at all on the run that needs them. That flag is a
        // hole unless something re-asserts the outcome afterwards, and this pins that something does.
        string yaml = Read();

        yaml.ShouldContain("id: gate");
        yaml.ShouldContain("steps.gate.outcome");
        yaml.ShouldContain(
            "The gate's verdict is the job's verdict",
            customMessage: "a `continue-on-error` scoring step with nothing re-asserting its outcome "
                + "is a nightly that reports a band regression as green.");
    }

    /// <summary>
    /// Every <c>path:</c> an <c>upload-artifact</c> step names, block scalars included.
    /// </summary>
    /// <param name="yaml">The workflow.</param>
    /// <returns>One entry per path.</returns>
    /// <remarks>
    /// A single-line <c>path:</c> and a <c>path: |</c> block are the same declaration to Actions and
    /// have to be the same declaration here: a scan that read only the first would report an
    /// unrestricted upload as absent the moment somebody added a second line to the step.
    /// </remarks>
    internal static IReadOnlyList<string> UploadedPaths(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);

        var paths = new List<string>();
        string[] lines = yaml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        for (int index = 0; index < lines.Length; index++)
        {
            Match declaration = Regex.Match(lines[index], @"^(?<indent>\s*)path:\s*(?<value>.*)$");
            if (!declaration.Success)
            {
                continue;
            }

            string value = declaration.Groups["value"].Value.Trim();
            if (value.Length > 0 && !string.Equals(value, "|", StringComparison.Ordinal))
            {
                paths.Add(value);
                continue;
            }

            int indent = declaration.Groups["indent"].Value.Length;
            for (int item = index + 1; item < lines.Length; item++)
            {
                string line = lines[item];
                if (line.Trim().Length == 0)
                {
                    continue;
                }

                if (line.Length - line.TrimStart().Length <= indent)
                {
                    break;
                }

                paths.Add(line.Trim());
            }
        }

        return paths;
    }

    /// <summary>Every harness invocation in the workflow, in file order.</summary>
    private static List<HarnessStep> HarnessSteps()
    {
        // The workflow writes one argument per line so the command can be read a line at a time; it
        // is only a command once the trailing backslashes are joined up, as the shell joins them.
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
