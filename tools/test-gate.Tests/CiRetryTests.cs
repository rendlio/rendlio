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
/// <para>That reasoning is one step away from a suite that is green because it was asked twice,
/// and the distance between the two is exactly three properties — the whole solution re-runs, it
/// re-runs into a directory of its own, and the codes that describe the tree are never retried.
/// Left in the YAML's comments they are a promise; here they are a gate.</para>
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
        string[] reruns =
            [.. Commands(GateStep()).Where(static line => line.Contains("dotnet test", StringComparison.Ordinal))];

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

    [Fact]
    public void Only_the_three_codes_a_re_run_can_change_are_retried()
    {
        // The candidate set is derived from the tool rather than listed here, so a code added later
        // reddens this until somebody decides whether a re-run could change it. TRN006 (short) and
        // TRN008 (failing tests) are the two that must stay out: they are facts about the tree, and
        // asking again until they go away is how a flaky suite becomes a green one.
        var guard = new Regex(RetryGuardPattern(), RegexOptions.None, TimeSpan.FromSeconds(5));
        string[] codes = [.. EveryFindingCode()];

        codes.ShouldContain("TRN006");
        codes.ShouldContain("TRN008");

        string[] retried = [.. codes.Where(code => guard.IsMatch(code))];

        retried.ShouldBe(["TRN003", "TRN004", "TRN005"]);
    }

    [Fact]
    public void Nothing_is_re_run_before_the_code_is_checked()
    {
        // The order is the guarantee. A re-run that started ahead of the guard would spend a second
        // whole suite on a red the second opinion cannot change, and would leave the guard's own
        // refusal reachable only after the cost it exists to avoid had already been paid.
        string step = GateStep();
        int guard = step.IndexOf("grep -qE", StringComparison.Ordinal);
        int rerun = step.IndexOf("dotnet test", StringComparison.Ordinal);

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
    public void The_retrys_results_are_uploaded_beside_the_run_that_needed_them()
    {
        // The retry directory exists only on the runs the crash hit, so its presence in the
        // artifact is the only durable record that a run needed one. Without it the ::warning::
        // annotation is the whole account, and annotations expire with the log.
        Step("Upload test results").ShouldContain(ResultsDirectoryOf(GateStep()));
    }

    private static string ResultsDirectoryOf(string step)
    {
        Match match = ResultsDirectory().Match(string.Join('\n', Commands(step)));

        match.Success.ShouldBeTrue("no --results-directory in:\n" + step);
        return match.Groups["dir"].Value;
    }

    private static string RetryGuardPattern()
    {
        Match match = RetryGuard().Match(GateStep());

        match.Success.ShouldBeTrue("the gate step no longer guards its re-run with grep -qE '<codes>'");
        return match.Groups["pattern"].Value;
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
    /// The lines of the step whose name is <paramref name="name"/>, up to the next step. Matched on
    /// the whole name so that <c>Test</c> is the test step and not <c>Test gate — …</c>.
    /// </summary>
    private static string Step(string name)
    {
        const string Marker = "      - name: ";
        string[] lines = File.ReadAllLines(RepoLocator.Absolute(RepoRoot, Workflow));
        int start = Array.FindIndex(
            lines,
            line => line.StartsWith(Marker, StringComparison.Ordinal)
                && line[Marker.Length..].Split('—')[0].Trim() == name);

        start.ShouldBeGreaterThanOrEqualTo(0, Workflow + " has no step named '" + name + "'");

        int end = Array.FindIndex(lines, start + 1, line => line.StartsWith(Marker, StringComparison.Ordinal));

        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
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

    [GeneratedRegex(@"grep -qE '(?<pattern>[^']+)'")]
    private static partial Regex RetryGuard();

    [GeneratedRegex(@"TRN0\d\d")]
    private static partial Regex FindingCode();
}
