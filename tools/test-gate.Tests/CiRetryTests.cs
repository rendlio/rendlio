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
    }

    [Fact]
    public void Every_code_the_tool_can_emit_is_on_exactly_one_side_of_the_guard()
    {
        // The candidate set is derived from the tool rather than listed, so a TRN012 added later
        // lands in `tolerated` and reddens here until somebody rules on it — which is the point:
        // silently tolerated is the one place a new code could weaken the gate without a diff.
        (Regex trigger, Regex blocking) = Guard();
        string[] codes = [.. EveryFindingCode()];

        string[] triggers = [.. codes.Where(code => trigger.IsMatch(Finding(code)))];
        string[] blocks = [.. codes.Where(code => blocking.IsMatch(Finding(code)))];
        string[] tolerated = [.. codes.Except(triggers, StringComparer.Ordinal).Except(blocks, StringComparer.Ordinal)];

        triggers.ShouldBe(["TRN003", "TRN004", "TRN005"]);
        blocks.ShouldBe(["TRN001", "TRN002", "TRN007", "TRN008", "TRN009", "TRN010", "TRN011"]);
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
        // belt: it lives on the gate-GREEN branch, so it can never mask the crash — on the crash the
        // gate is red and the branch is not taken — and it catches the one case nothing else
        // watches, the runner and the gate disagreeing.
        string step = GateStep();

        TestStep().ShouldContain("id: test");
        step.ShouldContain("steps.test.outcome");

        // On the green branch, which is the branch before the guard.
        step.IndexOf("TEST_STEP_OUTCOME\" !=", StringComparison.Ordinal)
            .ShouldBeInRange(1, step.IndexOf("grep -qE", StringComparison.Ordinal));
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
            new(pattern, RegexOptions.Multiline, TimeSpan.FromSeconds(5));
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
}
