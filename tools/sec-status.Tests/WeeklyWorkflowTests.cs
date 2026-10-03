using System.Text.RegularExpressions;

namespace SecStatus.Tests;

/// <summary>
/// Pins <c>.github/workflows/security-status.yml</c>'s use of this tool against the tool's own
/// command surface.
/// </summary>
/// <remarks>
/// <para>The rest of this suite proves the tool behaves; nothing proved the weekly job invokes it
/// the way it behaves. That asymmetry is worth closing even though the failure is loud — a broken
/// invocation is a red Friday job, not a silent one — because "red on a Friday" still means the
/// scoreboard has no number the week it is wanted, and the job runs on a schedule nobody watches
/// between Fridays. <c>tests/Rendlio.Fuzz.Tests</c> pins its workflow this thoroughly for the same
/// reason.</para>
/// <para>Deliberately not asserted: the cron expression's exact day. "Friday" is the operational
/// intent (FS-12 §14.6) and is asserted; moving the hour is an ops call that should not need a code
/// change to a test.</para>
/// </remarks>
public class WeeklyWorkflowTests
{
    private const string Workflow = ".github/workflows/security-status.yml";

    [Fact]
    public void The_job_passes_the_required_now_argument()
    {
        // `--now` is required and the tool exits 3 without it. A workflow that omitted it would
        // produce no artifact at all, every week, until someone looked.
        string yaml = Read();

        Regex
            .IsMatch(yaml, @"--now\s+""\$\(date -u \+%Y-%m-%dT%H:%M:%SZ\)""")
            .ShouldBeTrue(
                $"{Workflow} must pass --now as the run's own UTC timestamp; the tool reads no "
                    + "clock of its own and exits 3 without it.");
    }

    [Fact]
    public void The_job_writes_the_artifact_it_uploads()
    {
        // The path appears three times — the --out value, the summary `cat`, and the upload's
        // `path:`. Any two of them disagreeing produces an upload step that finds nothing.
        string yaml = Read();
        const string artifact = "artifacts/security-status.json";

        Regex
            .Count(yaml, Regex.Escape(artifact))
            .ShouldBeGreaterThanOrEqualTo(
                3,
                $"{Workflow} should name {artifact} as the --out target, in the job summary, and as "
                    + "the uploaded path.");

        yaml.ShouldContain("--out " + artifact);
        yaml.ShouldContain("if-no-files-found: error");
    }

    [Fact]
    public void The_job_runs_on_a_friday_schedule_and_on_demand()
    {
        string yaml = Read();

        // cron field 5 is the day of week; 5 is Friday.
        Regex
            .IsMatch(yaml, @"cron:\s*'[^']*\s5'")
            .ShouldBeTrue($"{Workflow} is the FS-12 §14.6 *Friday* artifact — its cron must fire on a Friday.");

        yaml.ShouldContain("workflow_dispatch:");
    }

    [Fact]
    public void The_job_is_not_gated_on_the_nightly_switch()
    {
        // Deliberate, and easy to "fix" wrongly by copying fuzz-nightly.yml's guard: this job
        // fuzzes nothing, touches no corpus, and reads only committed files, so gating it on
        // NIGHTLY_ENABLED would silence the status for exactly as long as the nightly stays
        // disarmed — which is the period the status matters most.
        //
        // The variable is checked for as an EXPRESSION, not as a word: the workflow header names
        // it in prose to say why it is absent, and that explanation is the thing most worth
        // keeping.
        Read().ShouldNotContain(
            "vars.NIGHTLY_ENABLED",
            customMessage: "The weekly status job must not be gated on the nightly's arming switch.");
    }

    private static string Read() =>
        File.ReadAllText(Path.Combine(RepoRoot.Path, Workflow.Replace('/', Path.DirectorySeparatorChar)));
}
