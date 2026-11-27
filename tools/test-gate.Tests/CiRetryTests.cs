using System.Text.RegularExpressions;
using Rendlio.Tools.TestGate;

namespace TestGate.Tests;

/// <summary>
/// The one whole-suite retry <c>build.yml</c>'s gate step is allowed, held to the properties that
/// keep it a retry rather than a hole in the gate.
/// </summary>
/// <remarks>
/// <para>RE-197 measured why it exists. The host does not stop because of anything in this tree: it
/// stops on a <see cref="NullReferenceException"/> thrown out of the test platform's own symbol
/// reader during the xunit adapter's end-of-run teardown. <c>tools/test-gate/README.md</c>
/// §"Why a host stops" carries the trace. A run that hit it has no verdict to give, so taking a
/// second one is not a second opinion about the code.</para>
/// <para>That reasoning is one step away from a suite that is green because it was asked twice, and
/// the distance between the two is a handful of properties. Left in the YAML's comments they are a
/// promise; here they are a gate.</para>
/// <para>The guard's two patterns are lifted out of the workflow and <em>executed</em> against real
/// multi-code log bodies rather than string-matched, because the property that matters is what the
/// shell will decide, not how it is spelled. Round 1 of review caught exactly the difference: a
/// guard asking "is a retryable code present" retries a run that also failed a test.</para>
/// <para>Round 2 caught the other half: a decision is not a behaviour. The same guard, with its
/// refusal's <c>exit 1</c> deleted, refuses and then re-runs anyway; the same belt, hoisted out of
/// the gate-green branch, fires on the crash it was written to stay clear of. So the branch a line
/// sits in is asserted as containment (<see cref="CloseOf"/>), not as a position in the file —
/// position is exactly what those two mutations preserve.</para>
/// </remarks>
public sealed partial class CiRetryTests
{
    private const string Workflow = ".github/workflows/build.yml";
    private const string MessageSource = "tools/test-gate/Message.cs";

    [Fact]
    public void The_retry_re_runs_the_whole_solution_exactly_once()
    {
        // Re-running only the assembly that died would leave the other twenty-five unaccounted for
        // in the directory that decides the verdict, and a --filter would do the same thing more
        // quietly. "Exactly once" is the other half: a loop until green is not a retry.
        // Commands the step *runs*, not lines that mention one: the step also echoes a message
        // about the Test step, and a diagnostic is not a second suite.
        string[] reruns = [.. Commands(GateStep()).Where(IsRerun)];

        reruns.Length.ShouldBe(1, "the gate step re-runs the suite once, or not at all");
        reruns[0].ShouldContain(RepoLocator.Marker);
        reruns[0].ShouldNotContain("--filter");
    }

    [Fact]
    public void The_retry_writes_to_a_directory_of_its_own_and_is_gated_there()
    {
        // dotnet test adds to --results-directory, it does not clear it. A retry that landed in the
        // first run's directory would be two runs in one place, which the gate refuses (TRN009)
        // precisely because no count in such a directory belongs to a single run.
        string gateStep = GateStep();
        string first = ResultsDirectoryOf(TestStep());
        string retry = ResultsDirectoryOf(gateStep);

        retry.ShouldNotBe(first);

        string[] gated =
            [.. Gated()
                .Matches(gateStep)
                .Select(static match => match.Groups["dir"].Value)];

        gated.ShouldBe([first, retry], "the run is gated, then the retry — in that order");
    }

    [Theory]
    // A crash code alone: the case the retry exists for.
    [InlineData(true, "TRN003")]
    [InlineData(true, "TRN004")]
    [InlineData(true, "TRN005")]
    // A crash that also came up short. This is the 2026-10-07 crash-that-LOSES-tests signature and
    // is the case most worth retrying, so TRN006 must not block — it just cannot trigger alone.
    [InlineData(true, "TRN003", "TRN006")]
    [InlineData(true, "TRN006", "TRN004")]
    // The round-1 finding, and the reason this is a decision test and not an alphabet one: a
    // failing test alongside a crash. Retrying it would put TRN008 on a green job with the failure
    // surviving only as a line in a log.
    [InlineData(false, "TRN003", "TRN008")]
    [InlineData(false, "TRN008", "TRN003")]
    [InlineData(false, "TRN003", "TRN001")]
    [InlineData(false, "TRN004", "TRN011")]
    // A full volume (RE-1150) — the one code here that is a fact about the BOX rather than the
    // tree, and it blocks in every shape. Alone there is nothing to re-run for; alongside a crash
    // code the shape is exactly the one the retry exists for, and the retry is still wrong, because
    // it writes a second whole run's results to the volume that just reported it has no room for
    // the first. The one case where asking again is not merely useless but the wrong direction.
    [InlineData(false, "TRN012")]
    [InlineData(false, "TRN003", "TRN012")]
    [InlineData(false, "TRN012", "TRN005", "TRN006")]
    // Facts about the tree, with no crash to explain them.
    [InlineData(false, "TRN006")]
    [InlineData(false, "TRN008")]
    [InlineData(false, "TRN001")]
    [InlineData(false, "TRN009")]
    public void A_run_is_retried_only_when_every_finding_is_one_a_re_run_could_change(
        bool retried,
        params string[] codes)
    {
        RetriesOn(string.Join('\n', codes.Select(Finding))).ShouldBe(retried, string.Join(" + ", codes));
    }

    [Fact]
    public void A_code_named_inside_a_finding_is_not_a_finding()
    {
        // Both patterns anchor at the start of a line because that is where the tool puts a code —
        // the same rule TestRepo.ToolRun.Codes reads by. Without the anchor, prose mentioning a code
        // would decide a merge-blocking retry, and "grep the log for TRN008" is a guard that a
        // reworded message could switch off.
        RetriesOn(Finding("TRN003") + "\n  and see TRN008: for the failing one").ShouldBeTrue();
        RetriesOn("test-gate: 26 assemblies reported, 7134 tests executed, none aborted.").ShouldBeFalse();
        // The trigger's anchor is the half that fails open: unanchored, prose naming a crash code
        // starts a second whole suite on a run that never crashed. Mutation-tested — dropping the
        // `^` from the trigger alone left every other assertion in this file green.
        RetriesOn("test-gate: none aborted — had one, TRN003: would have said so.").ShouldBeFalse();
    }

    [Fact]
    public void The_guard_reads_the_bytes_the_tool_actually_writes_for_a_crash()
    {
        // Every case above feeds the guard a finding this file spells itself, so the whole suite
        // stays green on a tool whose output the grep can no longer match — findings indented by a
        // space, or prefixed with the file they came from, and both patterns anchor at `^`. Measured
        // by running the committed script under `bash -e` with the crash finding indented two
        // spaces: it refuses and exits 1, so the retry would never fire again and CI would be
        // permanently red on the flake, with nothing in this suite to say why. Hence one pass of the
        // guard over what `check` really prints, for the signature RE-197 reproduced.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301, outcome: "Failed");

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["TRN003"]);
        RetriesOn(GateLog(run))
            .ShouldBeTrue("the reproduced crash signature is the one run the retry exists for:\n" + GateLog(run));
    }

    [Fact]
    public void A_real_crash_beside_a_real_failing_test_is_refused_on_the_tools_own_output()
    {
        // The round-1 finding, held against the tool instead of against a synthetic log: two
        // assemblies, one that stopped and one that failed a test. Retrying this run would put a
        // green tick on a job whose failure survives only as a line in a log.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 300), ("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 300, outcome: "Failed");
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31, failed: 1);

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["TRN003", "TRN008"]);
        RetriesOn(GateLog(run))
            .ShouldBeFalse("a run that crashed and failed a test is still a run that failed a test:\n" + GateLog(run));
    }

    [Fact]
    public void A_real_crash_that_lost_tests_is_retried_and_a_real_short_count_alone_is_not()
    {
        // The 2026-10-07 signature — a host that stopped AND came up short — is the case most worth
        // re-running, and a short count with no crash to explain it is a fact about the tree. Both
        // decided on the tool's own stderr, so the pair cannot drift apart from what `check` emits.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2145, outcome: "Failed");

        ToolRun crashed = repo.Run("check");

        crashed.Codes.ShouldBe(["TRN003", "TRN006"]);
        RetriesOn(GateLog(crashed)).ShouldBeTrue(GateLog(crashed));

        using var shortOnly = TestRepo.Create();
        shortOnly.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        shortOnly.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2145);

        ToolRun shortRun = shortOnly.Run("check");

        shortRun.Codes.ShouldBe(["TRN006"]);
        RetriesOn(GateLog(shortRun)).ShouldBeFalse(GateLog(shortRun));
    }

    [Fact]
    public void A_clean_run_is_never_retried_on_the_tools_own_verdict_line()
    {
        // The verdict goes to stdout and a finding to stderr, and the step merges the two into one
        // file. So the guard reads the verdict line too, and it has to be inert — a green run that
        // spent a second whole suite proving it was green would be the retry costing what it saves.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0, run.Stderr);
        RetriesOn(GateLog(run)).ShouldBeFalse(GateLog(run));
    }

    [Fact]
    public void Every_code_the_tool_can_emit_is_on_exactly_one_side_of_the_guard()
    {
        // The candidate set is derived from the tool rather than listed, so a TRN013 added later
        // lands in `tolerated` and reddens here until somebody rules on it — which is the point:
        // silently tolerated is the one place a new code could weaken the gate without a diff. It
        // did its job once already: TRN012 (RE-1150) arrived and had to be ruled on here before it
        // could be emitted, and it blocks — a retry writes a second whole run's results to the
        // volume that just reported it has none left.
        (Regex trigger, Regex blocking) = Guard();
        string[] codes = [.. EveryFindingCode()];

        string[] triggers = [.. codes.Where(code => trigger.IsMatch(Finding(code)))];
        string[] blocks = [.. codes.Where(code => blocking.IsMatch(Finding(code)))];
        string[] tolerated = [.. codes.Except(triggers, StringComparer.Ordinal).Except(blocks, StringComparer.Ordinal)];

        triggers.ShouldBe(["TRN003", "TRN004", "TRN005"]);
        blocks.ShouldBe(["TRN001", "TRN002", "TRN007", "TRN008", "TRN009", "TRN010", "TRN011", "TRN012"]);
        tolerated.ShouldBe(["TRN006"], "a code on neither side rides along with a crash unnoticed");
        triggers.Intersect(blocks, StringComparer.Ordinal).ShouldBeEmpty();
    }

    [Fact]
    public void Nothing_is_re_run_before_the_code_is_checked()
    {
        // The order is the guarantee. A re-run that started ahead of the guard would spend a second
        // whole suite on a red the second opinion cannot change, and would leave the guard's own
        // refusal reachable only after the cost it exists to avoid had already been paid.
        string[] commands = Commands(GateStep());
        int guard = Array.FindIndex(commands, static line => line.Contains("grep -qE", StringComparison.Ordinal));
        int rerun = Array.FindIndex(commands, IsRerun);

        // Not `guard < rerun`: a deleted guard is index -1, and -1 is less than anything.
        guard.ShouldBeGreaterThanOrEqualTo(0, "the re-run is not guarded by a code check at all");
        rerun.ShouldBeGreaterThan(guard);
    }

    [Fact]
    public void The_run_that_may_crash_cannot_fail_the_job_on_its_own()
    {
        // Without this the retry rescues nothing: dotnet test exits 1 on the crash, a failed step
        // fails the job, and the gate step could come back green into a red build. It is safe
        // because the gate misses nothing that step can fail on — failing tests are TRN008, a
        // project that did not build is TRN005, a run that never started is TRN001 — and `always()`
        // is what guarantees the gate is reached to say so.
        TestStep().ShouldContain("continue-on-error: true");
        GateStep().ShouldContain("if: always()");
    }

    [Fact]
    public void A_runner_that_fails_while_the_gate_stays_green_still_fails_the_job()
    {
        // "The gate misses nothing that step could fail on" is an unbounded claim about VSTest's
        // exit codes, and continue-on-error turns the counterexample into an annotation. This is the
        // belt against that, and WHERE it sits is the whole of it. Inside the branch the gate took
        // green it can never mask the crash; hoisted anywhere ahead of that branch it fires on the
        // crash itself — dotnet test exits 1 there, so TEST_STEP_OUTCOME is `failure` on exactly the
        // runs the retry exists for — and the retry is dead with CI permanently red on the flake.
        // Hence containment in the branch rather than a position in the file: the position is what
        // the hoisting mutation preserves.
        string step = GateStep();
        string[] commands = Commands(step);

        TestStep().ShouldContain("id: test");
        step.ShouldContain("steps.test.outcome");

        int green = Only(
            commands,
            static line => line.StartsWith("if gate ", StringComparison.Ordinal),
            "an `if gate …` opening the branch the gate takes when it is green");
        int belt = Only(
            commands,
            static line => Opens(line) && line.Contains("TEST_STEP_OUTCOME", StringComparison.Ordinal),
            "an `if` over the Test step's outcome");
        int closes = CloseOf(commands, green);

        belt.ShouldBeInRange(
            green + 1,
            closes - 1,
            "the belt holds only inside the branch the gate took green — ahead of that branch it"
                + " fires on the crash the retry exists to absorb, and kills the retry");
        commands[CloseOf(commands, belt) - 1]
            .ShouldBe("exit 1", "a belt that does not fail the job is an annotation");
        commands[closes - 1]
            .ShouldBe(
                "exit 0",
                "the green branch has to end the step: falling out of it reaches the guard, and the"
                    + " guard refuses a log with no crash code in it");
    }

    [Fact]
    public void The_guards_refusal_ends_the_job_instead_of_falling_through_into_the_retry()
    {
        // What the guard DECIDES is pinned above; this is what the script does with the decision,
        // and it is a separate line. Without the `exit 1` the refusal prints its ::error::, walks
        // out of the `fi`, and reaches the ::warning:: and the re-run anyway — so every red run is
        // retried and the step exits 0 on whatever the second run says. Round 1's finding in a
        // worse form, one deleted line away, and no predicate test can see it: they model the
        // boolean, not the branch it sits in.
        string[] commands = Commands(GateStep());

        int guard = Only(
            commands,
            static line => Opens(line) && line.Contains("grep -qE", StringComparison.Ordinal),
            "an `if` over the codes in the gate's log");
        int closes = CloseOf(commands, guard);
        int announced = Only(
            commands,
            static line => line.StartsWith("echo \"::warning::", StringComparison.Ordinal),
            "one ::warning:: announcing the retry");

        commands[closes - 1]
            .ShouldBe("exit 1", "a refusal the script continues past has refused nothing");
        closes.ShouldBeLessThan(
            announced,
            "the retry starts inside the branch that refuses it, so refusing is what starts it");
    }

    [Fact]
    public void The_retrys_own_runner_is_watched_the_way_the_first_ones_is()
    {
        // Capturing the re-run's exit code instead of `|| true` is the retry's continue-on-error:
        // without something to stop `bash -e`, the crash would exit the step before the gate meant
        // to judge it ever ran. Same swallow, same hole — a retry whose runner failed while its
        // gate came back green — and the first run's belt is on the far side of the guard, so the
        // second run needs its own.
        string[] commands = Commands(GateStep());

        int rerun = Only(commands, IsRerun, "one re-run of the suite");
        Match captured = CapturedExitCode().Match(commands[rerun]);

        captured.Success.ShouldBeTrue(
            "the re-run's exit code is thrown away, so nothing downstream can check it:\n"
                + commands[rerun]);

        string code = "$" + captured.Groups["name"].Value;
        int gated = Only(
            commands,
            static line => line.StartsWith("gate artifacts/", StringComparison.Ordinal),
            "one bare `gate` call, the retry's");
        int belt = Only(
            commands,
            line => Opens(line) && line.Contains(code, StringComparison.Ordinal),
            "an `if` over " + code);

        belt.ShouldBeGreaterThan(
            gated,
            "the belt belongs after the retry's gate, so it speaks only when that gate came back"
                + " green — a crash on the retry is the gate's to report, not the runner's");
        commands[CloseOf(commands, belt) - 1]
            .ShouldBe("exit 1", "a belt that does not fail the job is an annotation");
    }

    [Fact]
    public void The_second_test_host_in_this_job_cannot_block_the_queue_on_its_own()
    {
        // The crash is in the adapter's teardown, so it applies to ANY VSTest xunit run — including
        // the filtered re-run this job does for a nicely named check. Left blocking, that step
        // reddens the queue on its own at the same per-host rate, with no gate behind it to say why.
        // It is safe to let it continue because its blocking power is redundant: the assembly it
        // filters has a manifest row, so the solution-wide run above executes those same tests
        // unfiltered and a real drift is TRN008 there.
        string step = Step("CLI spec snapshot check");
        string project = Commands(step)[0].Split(' ')[2];
        string assembly = project.Split('/')[^1];

        step.ShouldContain("continue-on-error: true");
        step.ShouldContain("--filter");

        TestAssemblyManifest.Result manifest = TestAssemblyManifest.Load(RepoRoot);

        manifest.Manifest.ShouldNotBeNull(string.Join("\n", manifest.Findings));
        manifest.Manifest.Rows
            .Select(static row => row.Subject)
            .ShouldContain(
                subject => subject.StartsWith(assembly, StringComparison.Ordinal),
                $"{assembly} has no row, so nothing floors the tests this step re-runs and letting"
                + " it continue would drop them from the merge gate entirely");
    }

    [Fact]
    public void The_retrys_results_are_uploaded_beside_the_run_that_needed_them()
    {
        // The retry directory exists only on the runs the crash hit, so its presence in the
        // artifact is the only durable record that a run needed one. Without it the ::warning::
        // annotation is the whole account, and annotations expire with the log.
        Step("Upload test results").ShouldContain(ResultsDirectoryOf(GateStep()));
    }

    /// <summary>What the shell decides for a first-run gate log holding <paramref name="log"/>.</summary>
    /// <remarks>
    /// The refusal reads <c>if ! grep -qE trigger || grep -qE blocking</c>, so a retry is
    /// <c>trigger &amp;&amp; !blocking</c>. The boolean shape is not modelled on trust — the
    /// extraction in <see cref="Guard"/> only matches that shape, so flipping the <c>||</c> to an
    /// <c>&amp;&amp;</c> or dropping the <c>!</c> reddens every test that calls this.
    /// </remarks>
    private static bool RetriesOn(string log)
    {
        (Regex trigger, Regex blocking) = Guard();

        return trigger.IsMatch(log) && !blocking.IsMatch(log);
    }

    /// <summary>
    /// The log the workflow's <c>gate()</c> leaves behind for <paramref name="run"/>: the tool's
    /// stdout and stderr in one file, because the step redirects with
    /// <c>&gt; "$2" 2&gt;&amp;1</c>. A finding goes to stderr and the clean verdict to stdout, and
    /// the guard greps whatever that merge produced.
    /// </summary>
    /// <param name="run">The invocation whose output the guard would read.</param>
    /// <returns>The merged log body.</returns>
    private static string GateLog(ToolRun run) => run.Stdout + run.Stderr;

    /// <summary>The guard's two patterns, lifted from the workflow.</summary>
    private static (Regex Trigger, Regex Blocking) Guard()
    {
        Match match = RetryGuard().Match(GateStep());

        match.Success.ShouldBeTrue(
            "the gate step no longer refuses with `! grep -qE '<crash codes>' … || grep -qE"
            + " '<blocking codes>'`, so what it decides is no longer what this file executes");

        // Multiline so that `^` means "start of a line", which is what grep's `^` means. Both
        // patterns are plain EREs precisely so the two engines cannot disagree about them.
        return (Compile(match.Groups["trigger"].Value), Compile(match.Groups["blocking"].Value));

        static Regex Compile(string pattern) =>
            new(pattern, RegexOptions.Multiline);
    }

    // A finding as the tool writes one: the code at the start of the line, then a colon.
    private static string Finding(string code) => code + ": Rendlio.Ooxml.Tests (net8.0) — synthetic";

    private static bool IsRerun(string command) => command.StartsWith("dotnet test", StringComparison.Ordinal);

    private static string ResultsDirectoryOf(string step)
    {
        Match match = ResultsDirectory().Match(string.Join('\n', Commands(step)));

        match.Success.ShouldBeTrue("no --results-directory in:\n" + step);
        return match.Groups["dir"].Value;
    }

    // Every code the tool can emit, from the one file that spells them.
    private static IEnumerable<string> EveryFindingCode() =>
        FindingCode()
            .Matches(File.ReadAllText(RepoLocator.Absolute(RepoRoot, MessageSource)))
            .Select(static match => match.Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

    /// <summary>
    /// The step's commands, one per element. A folded (<c>run: &gt;</c>) step is a single command
    /// spread over several lines; a literal (<c>run: |</c>) one is several commands, any of which
    /// may be continued with a trailing backslash. Both are folded back here, so an option that
    /// landed on its own line is still found on the command it belongs to.
    /// </summary>
    private static string[] Commands(string step)
    {
        string body = string.Join(
            '\n',
            step.Split('\n')
                .SkipWhile(static line => !line.TrimStart().StartsWith("run:", StringComparison.Ordinal))
                .Skip(1));

        string joined = step.Contains("run: >", StringComparison.Ordinal)
            ? body.Replace('\n', ' ')
            : body.Replace("\\\n", " ", StringComparison.Ordinal);

        return [.. joined.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    /// <summary>
    /// The index of the one command matching <paramref name="match"/> — <paramref name="what"/>
    /// names it for the failure message. An assertion that quietly took the first of two similar
    /// lines would pin whichever one the author happened to have in mind.
    /// </summary>
    private static int Only(string[] commands, Func<string, bool> match, string what)
    {
        int[] hits = [.. Enumerable.Range(0, commands.Length).Where(index => match(commands[index]))];

        hits.Length.ShouldBe(1, $"the gate step has {hits.Length} of what has to be exactly one: {what}");
        return hits[0];
    }

    /// <summary>
    /// The index of the <c>fi</c> closing the <c>if</c> at <paramref name="open"/>, counted the way
    /// the shell counts it rather than by indentation, which <see cref="Commands"/> has already
    /// trimmed away.
    /// </summary>
    /// <remarks>
    /// <para>Containment is the property the tests above need, and neither string order gives it:
    /// "after the <c>if</c>" is also true of code the branch never reaches, and "before the guard"
    /// is true of code lifted out of the branch altogether. Both of those are mutations that leave
    /// this suite green while changing what CI does.</para>
    /// <para>Only the shapes this workflow uses are handled — an <c>if … ; then</c> opening a line,
    /// a bare <c>fi</c> closing one. A one-line <c>if …; fi</c> throws rather than parsing into
    /// something plausible.</para>
    /// </remarks>
    private static int CloseOf(string[] commands, int open)
    {
        Opens(commands[open]).ShouldBeTrue("not an `if`, so it closes nothing: " + commands[open]);

        int depth = 0;
        for (int index = open; index < commands.Length; index++)
        {
            depth += Opens(commands[index]) ? 1 : 0;
            depth -= commands[index] == "fi" ? 1 : 0;

            if (depth == 0)
            {
                return index;
            }
        }

        throw new InvalidOperationException(
            "Unclosed `if` in the gate step, or one written on a single line:\n" + commands[open]);
    }

    private static bool Opens(string command) => command.StartsWith("if ", StringComparison.Ordinal);

    private static string GateStep() => Step("Test gate");

    private static string TestStep() => Step("Test");

    /// <summary>
    /// The lines of the step whose name is <paramref name="name"/>. Matched on the whole name so
    /// that <c>Test</c> is the test step and not <c>Test gate — …</c>.
    /// </summary>
    /// <remarks>
    /// The span ends at the last line of the step's own mapping, not at the next <c>- name:</c>.
    /// A workflow's comments sit between the two, so the naive span runs through the block
    /// documenting whatever comes next — and a test about this step then reddens because a comment
    /// on a neighbouring one was reworded. Only YAML-level comments are trimmed (six spaces, the
    /// steps' own indent); a shell comment inside a <c>run: |</c> body is indented further and stays.
    /// </remarks>
    private static string Step(string name)
    {
        const string Marker = "      - name: ";
        const string Comment = "      #";
        string[] lines = File.ReadAllLines(RepoLocator.Absolute(RepoRoot, Workflow));
        int start = Array.FindIndex(
            lines,
            line => line.StartsWith(Marker, StringComparison.Ordinal)
                && line[Marker.Length..].Split('—')[0].Trim() == name);

        start.ShouldBeGreaterThanOrEqualTo(0, Workflow + " has no step named '" + name + "'");

        int end = Array.FindIndex(lines, start + 1, line => line.StartsWith(Marker, StringComparison.Ordinal));
        if (end < 0)
        {
            end = lines.Length;
        }

        while (end > start + 1 && BelongsToWhateverIsNext(lines[end - 1]))
        {
            end--;
        }

        return string.Join('\n', lines[start..end]);

        static bool BelongsToWhateverIsNext(string line) =>
            line.Length == 0 || line.StartsWith(Comment, StringComparison.Ordinal);
    }

    private static string RepoRoot { get; } =
        RepoLocator.Locate(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException(
            $"Could not find {RepoLocator.Marker} above '{AppContext.BaseDirectory}'.");

    [GeneratedRegex(@"--results-directory\s+(?<dir>\S+)")]
    private static partial Regex ResultsDirectory();

    // Either shape of a gate call: the helper the step defines, or an inlined `check --results`.
    [GeneratedRegex(@"(?:check --results|\bgate)\s+(?<dir>artifacts/\S+)")]
    private static partial Regex Gated();

    // Deliberately matches only the `! trigger || blocking` refusal: the boolean shape is half the
    // property, so it is pinned by being the only thing this can read.
    [GeneratedRegex(@"!\s*grep -qE '(?<trigger>[^']+)'[^|]*\|\|\s*grep -qE '(?<blocking>[^']+)'")]
    private static partial Regex RetryGuard();

    [GeneratedRegex(@"TRN0\d\d")]
    private static partial Regex FindingCode();

    // `… || rc=$?` closing a command: the exit code kept rather than discarded. The variable is
    // read out rather than named here, so the belt is pinned to the code the re-run actually
    // captured and not to a spelling both could drift from independently.
    [GeneratedRegex(@"\|\|\s*(?<name>\w+)=\$\?\s*$")]
    private static partial Regex CapturedExitCode();
}
