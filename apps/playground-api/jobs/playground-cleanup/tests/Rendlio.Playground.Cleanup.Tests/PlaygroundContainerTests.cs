namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// Which containers the TTL applies to — pinned, because the blast radius of this job is a delete.
/// </summary>
public sealed class PlaygroundContainerTests
{
    [Fact]
    public void The_swept_containers_are_the_two_FS16_section_6_names()
    {
        // FS-16 §6: "deletes every blob under uploads/ and results/". Two, in that order, and no
        // third one arriving by way of a widened glob.
        PlaygroundContainers.Swept.ShouldBe(["uploads", "results"]);
    }

    [Fact]
    public void The_containers_that_accumulate_by_design_are_not_swept()
    {
        // `samples` is the FS-16 §3.3 public-read gallery, seeded once and read forever;
        // `corpus-inbox` accumulates by design (FAMILY-CONTRACTS). Held from both sides so a future
        // container cannot be added to one list without a reviewer seeing it leave the other.
        PlaygroundContainers.NeverSwept.ShouldBe(["samples", "corpus-inbox"]);

        foreach (string container in PlaygroundContainers.NeverSwept)
        {
            PlaygroundContainers.Swept.ShouldNotContain(container);
        }
    }

    [Fact]
    public void The_entry_point_hands_the_job_no_container_list()
    {
        // CleanupJob.RunAsync takes an optional `sweep` so the suite can watch a real deletion
        // without emptying containers a parallel writer — another test assembly in the same
        // solution run, or a developer's own playground — is holding blobs in. The safety of that
        // parameter rests on one fact, and this is it asserted rather than stated: the shape the
        // image runs passes none. So the list the deployed job sweeps is the constant above, which
        // is code a reviewer reads, and no setting can widen it to a third container.
        string program = JobFiles.ReadText("src/Rendlio.Playground.Cleanup/Program.cs");

        int start = program.IndexOf("CleanupJob.RunAsync(", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "Program.cs no longer calls CleanupJob.RunAsync");

        // From the call onward: the word `sweep` appears in a comment further up, about SIGTERM.
        string call = program[start..];
        call.ShouldNotContain("sweep", Case.Sensitive);

        foreach (string container in PlaygroundContainers.Swept.Concat(PlaygroundContainers.NeverSwept))
        {
            call.ShouldNotContain(container, Case.Sensitive);
        }
    }

    [Fact]
    public void Every_named_container_is_a_name_azure_storage_would_accept()
    {
        // 3-63 characters, lower-case letters, digits and single hyphens. A name the service would
        // reject is one the job could never sweep, and the failure would arrive in production.
        foreach (string container in PlaygroundContainers.Swept.Concat(PlaygroundContainers.NeverSwept))
        {
            container.Length.ShouldBeInRange(3, 63);
            container.ShouldBe(container.ToLowerInvariant());
            container.ShouldNotStartWith("-", Case.Sensitive);
            container.ShouldNotEndWith("-", Case.Sensitive);
            container.ShouldNotContain("--", Case.Sensitive);

            foreach (char character in container)
            {
                (character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-').ShouldBeTrue(
                    $"'{container}' carries a character a container name may not have");
            }
        }
    }
}
