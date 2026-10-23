using System.Globalization;
using Rendlio.Playground.Worker.Jobs;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// <see cref="ScratchPaths"/>' contract: a per-job directory a child process can really be launched
/// in, whatever the row is called and wherever the temporary directory sits.
/// </summary>
/// <remarks>
/// <para><b>Every row here but the last needs no emulator, no daemon and no child</b> — the subject
/// composes a string. The last one launches a real child on purpose: it is the regression, and it is
/// the shape two rows of this assembly failed in, reduced to a name whose length is the point rather
/// than an accident of what some row is called this month.</para>
/// <para><b>The long temporary directories are strings and are never touched.</b> A row that had to
/// create a 200-character directory to check arithmetic would be checking the filesystem instead. The
/// arithmetic is the same on both platforms because a separator is one character on each — and
/// <c>/tmp/</c> ends in one that Windows accepts as well, so <see cref="Path.Combine(string, string)"/>
/// adds no second separator on either.</para>
/// </remarks>
public sealed class ScratchPathsTests
{
    /// <summary>The worker container's own temporary directory, and the shortest worth testing against.</summary>
    private const string ShortTemporaryDirectory = "/tmp/";

    /// <summary>A four-digit stand-in, so the budget arithmetic in the remarks below is checkable.</summary>
    private const int ProcessId = 4242;

    /// <summary>
    /// What <see cref="ShortTemporaryDirectory"/> and <see cref="ProcessId"/> leave for a row name:
    /// 258 less the 31 of <c>/tmp/rendlio-worker-tests/4242-</c>, less the separator and the 36
    /// characters of the job id beneath it.
    /// </summary>
    private const int ShortTemporaryDirectoryBudget = 190;

    [Fact]
    public void Given_a_row_name_that_fits_When_the_work_root_is_composed_Then_it_is_the_name_verbatim()
    {
        // Every row of this suite but seven, and the reason budgeting the name renames no scratch
        // directory a developer already recognises.
        string root = ScratchPaths.WorkRoot(ShortTemporaryDirectory, ProcessId, "Given_a_short_row_name");

        Path.GetFileName(root).ShouldBe("4242-Given_a_short_row_name");
    }

    [Fact]
    public void Given_a_row_name_at_the_budget_When_it_is_composed_Then_it_is_verbatim_and_the_job_directory_is_exactly_the_cap()
    {
        // The boundary, inclusive: 258 is a working directory a child launches in, so the longest name
        // that fits is used whole rather than cut one character early.
        string name = new('n', ShortTemporaryDirectoryBudget);

        string root = ScratchPaths.WorkRoot(ShortTemporaryDirectory, ProcessId, name);

        Path.GetFileName(root).ShouldBe("4242-" + name);
        Path.Combine(root, JobMessages.JobId).Length.ShouldBe(ScratchPaths.MaxWorkingDirectory);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(40)]
    [InlineData(87)]
    [InlineData(150)]
    public void Given_any_row_name_length_When_it_is_composed_Then_the_job_directory_never_exceeds_the_cap(
        int temporaryDirectoryLength)
    {
        // The four are the worker container's `/tmp/`, a plain Windows user temp, the 87 characters an
        // developer's temp runs to on this project's own loop, and a long one that still leaves a readable
        // name. The invariant is stated over lengths rather than over row names so that renaming,
        // adding or deleting a row cannot quietly stop it holding.
        string temporaryDirectory = "/" + new string('t', temporaryDirectoryLength - 2) + "/";
        temporaryDirectory.Length.ShouldBe(temporaryDirectoryLength);

        for (int length = 1; length <= 300; length++)
        {
            string root = ScratchPaths.WorkRoot(temporaryDirectory, ProcessId, new string('n', length));

            Path.Combine(root, JobMessages.JobId).Length.ShouldBeLessThanOrEqualTo(
                ScratchPaths.MaxWorkingDirectory,
                string.Create(CultureInfo.InvariantCulture, $"a {length}-character row name"));
        }
    }

    [Fact]
    public void Given_two_row_names_that_differ_only_past_the_cut_When_both_are_composed_Then_the_roots_still_differ()
    {
        // Truncation on its own would give these two one directory, and the suite deletes a leftover
        // work root on the way in — so the second row to run would delete the first row's job under it.
        string name = new('n', 220);
        string sibling = new string('n', 219) + "m";

        string root = ScratchPaths.WorkRoot(ShortTemporaryDirectory, ProcessId, name);
        string siblingRoot = ScratchPaths.WorkRoot(ShortTemporaryDirectory, ProcessId, sibling);

        root.ShouldNotBe(siblingRoot);
        siblingRoot.Length.ShouldBe(root.Length);
    }

    [Fact]
    public void Given_a_cut_row_name_When_it_is_composed_Then_its_digest_is_the_same_on_every_run()
    {
        // Pinned as a literal because the property is cross-PROCESS stability, and nothing inside one
        // process can observe it: `string.GetHashCode` is randomised per process, so a digest taken
        // from it would give two rows cut to the same prefix one directory on some runs and two on
        // others. It would also stop the leftover delete in `WorkerScenario.Create` from finding what
        // the previous run of the same row left behind.
        string name = new('n', 220);

        Path.GetFileName(ScratchPaths.WorkRoot(ShortTemporaryDirectory, ProcessId, name))
            .ShouldBe("4242-" + new string('n', ShortTemporaryDirectoryBudget - 9) + "-bc0edcf2");
    }

    [Fact]
    public void Given_a_temporary_directory_with_no_room_left_When_a_work_root_is_composed_Then_it_says_so_rather_than_returning_a_path_nothing_can_launch_in()
    {
        // 200 characters leaves a negative budget, and the failure a composed path would produce four
        // frames later is the one this whole file exists because of: a `Win32Exception` quoting a
        // directory that is on disk.
        string temporaryDirectory = "/" + new string('t', 198) + "/";

        InvalidOperationException refusal = Should.Throw<InvalidOperationException>(
            () => ScratchPaths.WorkRoot(temporaryDirectory, ProcessId, "Given_a_row"));

        refusal.Message.ShouldContain(temporaryDirectory);
        refusal.Message.ShouldContain("TMP and TEMP");
        refusal.Message.ShouldContain(
            ScratchPaths.MaxWorkingDirectory.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Given_a_row_name_longer_than_the_cap_When_a_job_runs_Then_the_child_is_launched_and_the_job_completes()
    {
        // The regression, end to end through a real `Process.Start`. A name of this length composed a
        // per-job directory past `CreateProcess`'s ceiling; the directory was created, the launch was
        // refused, and the two rows it reached read as "the per-job working directory is never
        // created". Nothing about the name matters except that it cannot fit under any temporary
        // directory — which is why the row carries its own instead of leaning on whichever row happens
        // to be verbosely named today.
        using var scenario = WorkerScenario.Create(new string('n', ScratchPaths.MaxWorkingDirectory));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
    }
}
