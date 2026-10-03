using System.Text.RegularExpressions;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// FS-12 OPEN-4 — "SharpFuzz on Linux CI runners only, or add Windows-native jobs" — is resolved
/// in favour of Linux only. This pins the resolution to the thing it constrains.
/// </summary>
/// <remarks>
/// <para>A resolved open decision that lives only in prose is a decision that gets re-made by
/// accident. The specific accident here is cheap and plausible: a matrix gains
/// <c>runs-on: [ubuntu-latest, windows-latest]</c> because a Windows leg looks like free coverage.
/// It is not — the fork server AFL++ needs is POSIX, so the Windows arm falls back to a process
/// per input, which measured three to four orders of magnitude slower on this project's own
/// targets. The numbers and the method are in <c>docs/internal/fuzzing-ops.md</c> §5.</para>
/// <para>Timings are not asserted here. A throughput assertion on a shared CI runner is a flaky
/// test, and the decision does not turn on the absolute numbers — it turns on the ratio, which is
/// structural. What is assertable is that the FS, the workflow and the runbook still say the same
/// thing.</para>
/// </remarks>
public class Fs12Open4Tests
{
    [Fact]
    public void The_nightly_job_runs_on_linux_only()
    {
        string yaml = File.ReadAllText(RepoTree.Absolute(RepoTree.NightlyWorkflow));

        yaml.ShouldContain("runs-on: ubuntu-latest");
        Regex
            .IsMatch(yaml, @"runs-on:.*(windows|macos)", RegexOptions.IgnoreCase)
            .ShouldBeFalse(
                "FS-12 OPEN-4 is resolved: Linux runners only. A Windows or macOS leg here would "
                    + "re-open it silently — AFL++'s fork server is POSIX, so that arm would fuzz "
                    + "at a process launch per input. See docs/internal/fuzzing-ops.md §5.");
    }

    [Fact]
    public void The_FS_records_OPEN4_as_resolved_with_an_owner()
    {
        // The Open-decisions table gained State and Owner columns so a resolution is a fact in the
        // table rather than a sentence someone has to notice. If this fails, either the row was
        // reverted to `open` — in which case the workflow above is now unexplained — or the table
        // shape changed and this test needs to follow it.
        string fs = File.ReadAllText(RepoTree.Absolute(RepoTree.SecurityFs));
        Match row = Regex.Match(fs, @"^\| OPEN-4 \| (?<state>[^|]+?) \| (?<owner>[^|]+?) \|", RegexOptions.Multiline);

        row.Success.ShouldBeTrue($"No OPEN-4 row with State and Owner columns in {RepoTree.SecurityFs}.");
        row.Groups["state"].Value.ShouldStartWith("resolved ");
        row.Groups["owner"].Value.ShouldNotBe("—", "A resolved decision with no owner is not resolved.");
    }

    [Fact]
    public void The_runbook_the_FS_points_at_exists_and_carries_the_measurement()
    {
        // FS-12 §14.4 sends the reader here for the OPEN-4 evidence and the arming procedure. A
        // dangling pointer would leave the resolution with nothing behind it.
        const string runbook = "docs/internal/fuzzing-ops.md";
        string fs = File.ReadAllText(RepoTree.Absolute(RepoTree.SecurityFs));

        fs.ShouldContain(runbook);
        File.Exists(RepoTree.Absolute(runbook)).ShouldBeTrue();

        string text = File.ReadAllText(RepoTree.Absolute(runbook));
        text.ShouldContain("execs/sec");
        text.ShouldContain("NIGHTLY_ENABLED");
    }
}
