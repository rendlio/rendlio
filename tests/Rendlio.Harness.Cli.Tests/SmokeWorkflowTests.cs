using System.Text.RegularExpressions;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// Pins <c>.github/workflows/corpus-smoke.yml</c> — FS-13 §4.1 rule 2's PR-time gate — and the one
/// thing in <c>build.yml</c> that enforces §4.2's merge freeze.
/// </summary>
/// <remarks>
/// <para>Same arrangement, and the same reason, as <see cref="NightlyWorkflowTests"/>: the suite
/// proves the grammar behaves and nothing otherwise proves the workflows speak it. The invocation is
/// replayed through <see cref="CommandLine.Parse"/> rather than matched as a string, so what is
/// pinned is that the command line is one this build can carry out.</para>
/// <para><strong>The arming discipline is pinned as behaviour, not as a spelling.</strong> GitHub
/// reports a skipped job as success to a branch-protection rule, so a gate written as one
/// <c>if:</c>-ed job would read to a reviewer and to a ruleset as a gate that passed — on a runner
/// that by design has no corpus. What the rows below hold is the two-job shape that makes an unarmed
/// run say so.</para>
/// </remarks>
public sealed class SmokeWorkflowTests
{
    private const string Workflow = ".github/workflows/corpus-smoke.yml";
    private const string Build = ".github/workflows/build.yml";
    private const string CliProject = "tests/Rendlio.Harness.Cli";

    [Fact]
    public void Every_harness_invocation_parses_against_the_fs13_grammar()
    {
        IReadOnlyList<string[]> steps = HarnessSteps();

        steps.ShouldNotBeEmpty($"{Workflow} runs no `harness` verb this scan can read.");

        foreach (string[] args in steps)
        {
            CommandLine.Result parsed = CommandLine.Parse(args);
            string line = string.Join(' ', args);

            parsed.UsageError.ShouldBeNull(
                $"{Workflow} runs `harness {line}`, which this build answers with a usage error and "
                    + "exit 2 (FS-13 §4.2 infrastructure error) — the job would fail having measured "
                    + "nothing.");
            parsed.Invocation.ShouldNotBeNull($"`harness {line}` did not parse.");
        }
    }

    [Fact]
    public void The_gate_runs_the_smoke_mode_and_never_the_nightly_one()
    {
        // FS-13 §4.1 is a read of §4.2's baseline over the `smoke: true` set. `--nightly` here would
        // score the whole corpus on a pull-request runner, ratchet the baseline from a branch, and
        // let that branch freeze main.
        string[][] steps = [.. HarnessSteps()];

        steps.ShouldContain(args =>
            args.Length == 2
            && args[0] == Verbs.RunVerb
            && args[1] == Verbs.SmokeOption);
        steps.ShouldNotContain(args => args.Contains(Verbs.NightlyOption, StringComparer.Ordinal));
    }

    [Fact]
    public void The_corpus_is_validated_before_it_is_smoked()
    {
        // §1.3 first, and here the order carries more than it does in the nightly: the smoke
        // SELECTION is a sidecar field, so an unreadable sidecar does not merely misattribute a band
        // — it silently drops a file out of the set the gate is made of.
        string[][] steps = [.. HarnessSteps()];

        int validate = Array.FindIndex(steps, args => args[0] == "validate");
        int smoke = Array.FindIndex(steps, args => args[0] == Verbs.RunVerb);

        validate.ShouldBeGreaterThanOrEqualTo(0, $"{Workflow} no longer validates the corpus.");
        smoke.ShouldBeGreaterThanOrEqualTo(0, $"{Workflow} no longer runs the smoke gate.");
        validate.ShouldBeLessThan(smoke);
    }

    [Fact]
    public void Every_harness_invocation_runs_the_project_that_carries_the_entry_point_in_release()
    {
        string yaml = Read(Workflow);

        yaml.ShouldContain("dotnet build " + CliProject + " -c Release");
        foreach (Match match in Regex.Matches(Joined(yaml), @"dotnet run --project (?<project>\S+)(?<options>[^\n]*?) -- "))
        {
            match.Groups["project"].Value.ShouldBe(CliProject);
            match.Groups["options"].Value.ShouldContain("-c Release");
            match.Groups["options"].Value.ShouldContain("--no-build");
        }
    }

    [Fact]
    public void An_unarmed_run_says_so_rather_than_being_absent()
    {
        // The whole point of the two-job shape. A reviewer reading a green pull request must be able
        // to tell "the smoke set passed" from "no corpus file was scored", and a skipped job says
        // neither — it says success.
        string yaml = Read(Workflow);

        yaml.ShouldContain("needs: arming");
        yaml.ShouldContain("needs.arming.outputs.armed == 'true'");
        yaml.ShouldContain("NOT ARMED");
        yaml.ShouldContain("No corpus file was scored");
        yaml.ShouldContain(
            "GITHUB_STEP_SUMMARY",
            customMessage: "the unarmed state has to reach the pull request's own summary; a log "
                + "line inside a job nobody opens is not a signal.");
    }

    [Fact]
    public void The_arming_job_itself_is_never_conditional()
    {
        // If the job that reports the state could itself be skipped, the state would be unreported
        // in exactly the case it matters. Measured on the job's own block rather than on the file, so
        // the gated job's `if:` — which must be there — cannot satisfy this by accident.
        //
        // A `if:` KEY, not the characters: this job's own comments discuss the gate job's `if:`, and
        // a substring scan called that a conditional. What may not appear is a mapping key at any
        // indent inside the block.
        string[] conditions =
        [
            .. Job(Read(Workflow), "arming")
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("if:", StringComparison.Ordinal)
                    || line.StartsWith("- if:", StringComparison.Ordinal)),
        ];

        conditions.ShouldBeEmpty(
            "the arming job must run on every pull request; it is the only thing that reports "
                + "whether FS-13 §4.1 rule 2 measured anything. Found: "
                + string.Join(" | ", conditions));
    }

    [Fact]
    public void A_fork_pull_request_is_never_armed()
    {
        // Not reachable today — the repo is private, SMOKE_ENABLED is unset and the runner does not
        // exist. It is here because FS-13 has this repository going PUBLIC at M2, and from that day
        // an unguarded gate would build and run a fork's own code on a trusted self-hosted runner
        // holding an Azure identity that can read the private corpus.
        //
        // Folded into the arming decision rather than added to the gate job's `if:`, so a fork's
        // pull request gets a summary saying why it measured nothing instead of a silent skip — the
        // same reason the whole two-job shape exists.
        string arming = Job(Read(Workflow), "arming");

        arming.ShouldContain("github.event.pull_request.head.repo.full_name == github.repository");
        arming.ShouldContain(
            "NOT ARMED (fork pull request)",
            customMessage: "a fork's pull request must say in its own summary that no corpus file "
                + "was scored, and why.");
    }

    [Fact]
    public void The_gate_is_armed_by_a_repository_variable_and_the_corpus_runner()
    {
        // The same two things corpus-nightly.yml is behind, and for the same reason: the corpus is in
        // a private container and a GitHub-hosted runner may not hold the confidential tier (§1.6).
        string yaml = Read(Workflow);

        yaml.ShouldContain("vars.SMOKE_ENABLED");
        yaml.ShouldContain("runs-on: [self-hosted, corpus]");

        // The login step is pinned on its PRESENCE, and its version is deliberately not pinned at
        // all: dependabot.yml's `actions-all` group rewrites every `uses:` in this file and cannot
        // edit this test in the same pull request, so a version literal here reds the merge-blocking
        // build on every weekly bump — which is what RE-1107 measured. FS-13 §4.1 asks for no
        // version either; it asks for federated OIDC. `uses:` is what anchors it to a step rather
        // than to this file's prose, which names the action twice. Same shape as
        // SupplyChainWiringTests' `uses: actions/upload-artifact@`; ActionVersionPinTests keeps it.
        yaml.ShouldContain(
            "uses: azure/login@",
            customMessage: "the gate has to federate an Azure identity to reach the private corpus "
                + "container — a GitHub-hosted runner holds no credential for it.");
    }

    [Fact]
    public void The_gate_writes_nothing_back()
    {
        // FS-13 §4.1's half of the split: the baseline ratchet and the merge freeze are §4.2's.
        string yaml = Read(Workflow);

        yaml.ShouldContain("contents: read");
        yaml.ShouldNotContain("contents: write");
        yaml.ShouldNotContain("gh issue create");
        yaml.ShouldNotContain("git push");
    }

    [Fact]
    public void The_job_timeout_is_well_above_the_budget_the_verb_enforces()
    {
        // FS-13 §4.1's budget is HRN018's, measured in the verb. A `timeout-minutes` at or near ten
        // would race it and cancel the job — which produces no verdict, no artefact and no sentence
        // naming the budget, which is the whole reason the budget is not a timeout.
        //
        // Read off the GATE job and not off the file: the arming job has a short timeout of its own,
        // and a whole-file scan finds whichever comes first — which would pass or fail on job order.
        Match timeout = Regex.Match(
            Job(Read(Workflow), "smoke"),
            @"timeout-minutes:\s*(?<minutes>\d+)");

        timeout.Success.ShouldBeTrue($"{Workflow} declares no timeout for the gate job.");
        int.Parse(timeout.Groups["minutes"].Value, System.Globalization.CultureInfo.InvariantCulture)
            .ShouldBeGreaterThan(
                (int)RunBudget.Smoke.TotalMinutes,
                $"{Workflow}'s job timeout must sit above FS-13 §4.1's {RunBudget.Smoke.TotalMinutes}"
                    + "-minute budget, so the verb is always what reports a budget failure.");
    }

    [Fact]
    public void The_uploaded_artefact_is_a_gate_document_and_not_a_render()
    {
        // §1.6 again, and this job fetches only the public tier — but a candidate render uploaded
        // from a pull-request runner would be a corpus file's pixels in a public artefact whatever
        // tier it came from, and this gate has no reason to produce one.
        IReadOnlyList<string> paths = NightlyWorkflowTests.UploadedPaths(Read(Workflow));

        paths.ShouldNotBeEmpty($"{Workflow} uploads nothing.");
        foreach (string path in paths)
        {
            path.ShouldNotContain(".pdf");
            path.ShouldStartWith("runs/smoke/");
        }
    }

    [Fact]
    public void Build_yml_is_what_enforces_the_merge_freeze()
    {
        // FS-13 §4.2 rule 3's freeze is a committed marker, and a marker nothing reads is a note.
        // This is the one thing in the repository that turns it into a gate: build.yml runs on every
        // pull request and on every push to main, and fails while the marker says frozen.
        string yaml = Read(Build);

        yaml.ShouldContain(MergeFreeze.RelativePath);
        yaml.ShouldContain("Merge freeze");
        yaml.ShouldContain(
            "exit 1",
            customMessage: "a freeze step that did not fail the build would be a freeze that only "
                + "printed.");
    }

    [Fact]
    public void The_freeze_read_fails_closed_on_a_marker_nobody_can_parse()
    {
        // The shape, because the shape IS the property. `if [ "$(jq …)" = "true" ]` swallows jq's
        // exit status — the substitution is an argument to `[`, not the command `set -e` inspects —
        // so a missing or malformed marker printed "off" and exited 0. Measured both ways in the SDK
        // image with jq 1.7; the assertions below pin the spelling that came back non-zero.
        //
        // This step is the ONLY enforcement in the whole of FS-13 §4.2's freeze design, and its own
        // message invites the hand-edit most likely to produce a malformed marker, so a fail-open
        // read here is the difference between a gate and a note.
        string step = Step(Read(Build), "Merge freeze");

        step.ShouldNotContain(
            "[ \"$(jq",
            customMessage: "the freeze value must not be read inside a `[` test: jq's exit status is "
                + "discarded there and an unreadable marker passes the build.");

        step.ShouldContain(
            "if ! frozen=$(jq",
            customMessage: "the read has to be a command whose failure the step can see — an "
                + "assignment in an `if !` condition, so a missing or malformed marker takes the "
                + "explicit failure branch.");

        step.ShouldNotContain(
            "jq -er",
            customMessage: "`jq -e` reports the VALUE, so `-e` on `.frozen` would fail every "
                + "UNfrozen build; the filter asserts the shape instead.");

        step.ShouldContain(
            "boolean",
            customMessage: "a `.frozen` that is not a boolean is a state nobody can act on and must "
                + "fail like a missing file.");
    }

    /// <summary>One step's block: its `- name:` line, down to the next step at the same indent.</summary>
    /// <param name="yaml">The workflow.</param>
    /// <param name="name">A distinctive part of the step's name.</param>
    /// <returns>The step's text.</returns>
    /// <remarks>
    /// Scoped to the step, because <c>build.yml</c> is twenty of them and a whole-file assertion
    /// would be satisfied by any other step happening to carry the same characters.
    /// </remarks>
    private static string Step(string yaml, string name)
    {
        string[] lines = yaml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int start = Array.FindIndex(
            lines,
            line => line.TrimStart().StartsWith("- name:", StringComparison.Ordinal)
                && line.Contains(name, StringComparison.Ordinal));

        start.ShouldBeGreaterThanOrEqualTo(0, $"{Build} declares no step named '{name}'.");

        int indent = lines[start].Length - lines[start].TrimStart().Length;
        var block = new List<string> { lines[start] };
        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index];
            if (line.Trim().Length > 0
                && line.Length - line.TrimStart().Length <= indent
                && line.TrimStart().StartsWith("- ", StringComparison.Ordinal))
            {
                break;
            }

            block.Add(line);
        }

        return string.Join('\n', block);
    }

    /// <summary>Every <c>harness</c> command line the smoke workflow runs, in file order.</summary>
    private static List<string[]> HarnessSteps()
    {
        var steps = new List<string[]>();
        foreach (Match match in Regex.Matches(
            Joined(Read(Workflow)),
            @"dotnet run --project \S+[^\n]*? -- (?<args>[^\n]+)"))
        {
            steps.Add([.. match.Groups["args"].Value.Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]);
        }

        return steps;
    }

    /// <summary>One job's block: its key line, down to the next line at the same indent.</summary>
    private static string Job(string yaml, string name)
    {
        string[] lines = yaml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int start = Array.FindIndex(lines, line => line.StartsWith("  " + name + ":", StringComparison.Ordinal));
        start.ShouldBeGreaterThanOrEqualTo(0, $"{Workflow} declares no job '{name}'.");

        var block = new List<string>();
        for (int index = start + 1; index < lines.Length; index++)
        {
            if (lines[index].Length > 0 && !lines[index].StartsWith("    ", StringComparison.Ordinal))
            {
                break;
            }

            block.Add(lines[index]);
        }

        return string.Join('\n', block);
    }

    /// <summary>The workflow with its shell line-continuations joined, as the shell joins them.</summary>
    private static string Joined(string yaml) =>
        Regex.Replace(yaml.Replace("\r\n", "\n", StringComparison.Ordinal), @"\\\n\s*", " ");

    private static string Read(string relativePath) =>
        File.ReadAllText(
            Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
}
