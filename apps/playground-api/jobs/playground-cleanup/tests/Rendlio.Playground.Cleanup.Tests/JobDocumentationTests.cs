using System.Globalization;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// The job's own documentation and image, held against the running code.
/// </summary>
/// <remarks>
/// The README is what an operator reads at 02:15 when a scheduled run went red, and the Dockerfile
/// is what actually runs. Nothing else in this suite compares either against the code, so a renamed
/// setting or a changed exit code would otherwise leave the README describing a job nobody has.
/// </remarks>
public sealed class JobDocumentationTests
{
    [Fact]
    public void Every_setting_the_job_reads_is_documented()
    {
        // A PLAY_* key that exists in code and nowhere in the README is a setting an operator
        // cannot know to set — and one of them decides whether a key is in play at all.
        string readme = JobFiles.ReadText(JobFiles.ReadmeRelativePath);

        foreach (string key in SettingsTheJobReads)
        {
            readme.ShouldContain(key, Case.Sensitive);
        }
    }

    [Fact]
    public void The_readme_documents_no_setting_the_job_does_not_read()
    {
        // The other direction: a documented PLAY_* key nobody reads is an operator setting a value
        // that does nothing. The same pairing the lane README carries for the API.
        string[] documented =
        [
            .. JobFiles.ReadText(JobFiles.ReadmeRelativePath)
                .Split(
                    [' ', '\n', '`', '(', ')', ',', '=', '"', ':', '*', '|', '/', '.', ';'],
                    StringSplitOptions.RemoveEmptyEntries)
                // "PLAY_*" — the namespace itself, written as prose — tokenises to the bare prefix.
                .Where(word => word.StartsWith("PLAY_", StringComparison.Ordinal) && word.Length > "PLAY_".Length)
                .Distinct(StringComparer.Ordinal),
        ];

        documented.Order(StringComparer.Ordinal)
            .ShouldBe([.. SettingsTheJobReads.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void The_readme_names_the_metric_and_the_ttl_the_spec_fixes()
    {
        string readme = JobFiles.ReadText(JobFiles.ReadmeRelativePath);

        readme.ShouldContain(CleanupMetrics.DeletedBlobsTotal, Case.Sensitive);
        readme.ShouldContain(
            CleanupSettings.DefaultTtlMinutes.ToString(CultureInfo.InvariantCulture),
            Case.Sensitive);
    }

    [Fact]
    public void The_readme_documents_every_exit_code_the_job_returns()
    {
        // Exit codes are the only thing an ACA Job schedule can see. A code the README does not
        // list is a page nobody can act on.
        string readme = JobFiles.ReadText(JobFiles.ReadmeRelativePath);

        foreach (int code in new[]
        {
            CleanupJob.Success,
            CleanupJob.StorageFailure,
            CleanupJob.ConfigurationFailure,
        })
        {
            readme.ShouldContain(
                "| `" + code.ToString(CultureInfo.InvariantCulture) + "` |",
                Case.Sensitive,
                "the README's exit-code table has no row for this code");
        }
    }

    [Fact]
    public void The_readme_names_both_containers_the_job_sweeps_and_both_it_does_not()
    {
        string readme = JobFiles.ReadText(JobFiles.ReadmeRelativePath);

        foreach (string container in PlaygroundContainers.Swept.Concat(PlaygroundContainers.NeverSwept))
        {
            readme.ShouldContain(container, Case.Sensitive);
        }
    }

    [Fact]
    public void The_image_runs_as_the_unprivileged_user_the_work_item_fixes()
    {
        string dockerfile = JobFiles.ReadText(JobFiles.DockerfileRelativePath);

        dockerfile.ShouldContain("\nUSER 10001", Case.Sensitive);

        // The last USER instruction is the one the container runs as, so a later `USER root` would
        // undo the line above while leaving it in the file.
        string[] users =
        [
            .. dockerfile.Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("USER ", StringComparison.Ordinal)),
        ];

        users.ShouldNotBeEmpty();
        users[^1].ShouldBe("USER 10001");
    }

    [Fact]
    public void The_image_starts_the_assembly_this_project_builds()
    {
        // A renamed AssemblyName that left the ENTRYPOINT behind would build, publish, push, and
        // then fail on the first scheduled run.
        JobFiles.ReadText(JobFiles.DockerfileRelativePath)
            .ShouldContain("Rendlio.Playground.Cleanup.dll", Case.Sensitive);
    }

    private static string[] SettingsTheJobReads =>
    [
        CleanupSettings.StorageAccountKey,
        CleanupSettings.StorageConnectionKey,
        CleanupSettings.TtlMinutesKey,
    ];
}
