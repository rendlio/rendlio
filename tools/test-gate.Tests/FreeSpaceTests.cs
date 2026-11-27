using Rendlio.Tools.TestGate;

namespace TestGate.Tests;

/// <summary>
/// <c>TRN012</c> — the free-space precondition, and the properties that keep one machine-dependent
/// input from costing this tool the thing it sells.
/// </summary>
/// <remarks>
/// <para>RE-1150 measured <c>C:</c> at exactly zero bytes free on a development box during a gate run,
/// recovering to 4.7 GB minutes later. What a full volume does to this tool is produce codes that
/// blame the repository — <c>TRN002</c> for a TRX truncated mid-write, <c>TRN005</c> for one never
/// written, <c>TRN006</c> for one that stopped early — and <c>TRN005</c> is on the side of
/// <c>build.yml</c>'s retry rule that spends a second whole suite asking the same full box again.
/// </para>
/// <para>Every test whose verdict is about a volume drives an injected probe. The real one is
/// <see cref="FreeSpace.OnVolumeHolding"/>, and the three tests at the bottom are the whole of
/// what reaches it: two that call it directly, and one that drives the tool with no probe at all
/// so that the production wiring is covered by something. All three assert only what is true of
/// any readable volume and hold the floor out of the way, because a suite whose verdict moved with
/// the free space of the box running it would be the defect this code exists to catch, wearing the
/// gate's own clothes.</para>
/// </remarks>
public class FreeSpaceTests
{
    [Fact]
    public void A_full_volume_reddens_a_run_that_is_otherwise_green()
    {
        // The shape that matters. Every assembly reported, nothing aborted, nothing short — the
        // run reads perfect, and the box it was recorded on had no room to record it.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun green = repo.Run("check");
        ToolRun full = repo.RunOnVolume(TestRepo.Full, "check");

        green.ExitCode.ShouldBe(0, green.Stderr);
        full.ExitCode.ShouldBe(1, full.Stdout);
        full.Codes.ShouldBe(["TRN012"]);
    }

    [Fact]
    public void The_green_verdict_line_is_not_printed_under_a_full_volume()
    {
        // The gate step greps a log that merges stdout and stderr, and so does a person. A
        // "none aborted, none short" line under a TRN012 is the sentence this whole tool exists
        // to stop being printed.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun run = repo.RunOnVolume(TestRepo.Full, "check");

        run.Stdout.ShouldBeEmpty();
        run.Stderr.ShouldContain("TRN012");
    }

    [Fact]
    public void The_precondition_is_reported_before_the_codes_it_explains()
    {
        // The tool's ordering rule, pointed at the machine: an abort explains a short count, a
        // missing assembly explains both, and a full volume explains all three. So it is met
        // first, and a log read top-down tells the story in the right direction.
        using var repo = TestRepo.Create();
        repo.WriteManifest(
            ("Rendlio.Ooxml.Tests", "net10.0", 1830),
            ("Rendlio.Harness", "net10.0", 93));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1674, outcome: "Failed");

        ToolRun run = repo.RunOnVolume(TestRepo.Full, "check");

        run.ExitCode.ShouldBe(1, run.Stdout);
        run.Codes.ShouldBe(["TRN012", "TRN003", "TRN005", "TRN006"]);
    }

    [Fact]
    public void The_precondition_only_ever_adds_a_finding()
    {
        // One-directional, and this is what that phrase has to mean to be worth anything: the
        // codes a run produces on a healthy volume are still all there on a full one, in order.
        // A precondition that suppressed a finding would be a way to make a red run quieter.
        using var repo = TestRepo.Create();
        repo.WriteManifest(
            ("Rendlio.Ooxml.Tests", "net10.0", 1830),
            ("Rendlio.Harness", "net10.0", 93));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1674, outcome: "Failed");

        ToolRun healthy = repo.Run("check");
        ToolRun full = repo.RunOnVolume(TestRepo.Full, "check");

        healthy.Codes.ShouldBe(["TRN003", "TRN005", "TRN006"]);
        full.Codes.ShouldBe([.. healthy.Codes.Prepend("TRN012")]);
        full.Stderr.ShouldEndWith(healthy.Stderr);
    }

    [Fact]
    public void Update_refuses_and_leaves_the_committed_manifest_exactly_as_it_found_it()
    {
        // The irreversible one. `update` truncates the manifest and rewrites it, so a write that
        // fails after the truncation leaves the floors gone — on a volume that just proved it
        // cannot take a write. Refusing before the write is the only place this is fixable.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 2000);
        string before = repo.Read(TestAssemblyManifest.RelativePath);

        ToolRun run = repo.RunOnVolume(TestRepo.Full, "update");

        run.ExitCode.ShouldBe(1, run.Stdout);
        run.Codes.ShouldBe(["TRN012"]);
        run.Stderr.ShouldContain("refusing to record floors from a volume that cannot hold them");
        repo.Read(TestAssemblyManifest.RelativePath).ShouldBe(before);
    }

    [Fact]
    public void Update_on_a_volume_with_room_still_records_the_floors()
    {
        // The control. Without it the test above passes just as well against an `update` that
        // refuses everything.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 2000);

        ToolRun run = repo.Run("update");

        run.ExitCode.ShouldBe(0, run.Stderr);
        repo.Read(TestAssemblyManifest.RelativePath).ShouldContain("2000");
    }

    [Fact]
    public void Space_passes_on_a_volume_with_room_and_names_what_it_measured()
    {
        // The half of the gate path that runs BEFORE the suite, so twenty minutes are not spent
        // producing a results directory nothing can be concluded from.
        using var repo = TestRepo.Create();

        ToolRun run = repo.Run("space");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stderr.ShouldBeEmpty();
        run.Stdout.ShouldContain("65536 MiB free");
        run.Stdout.ShouldContain("above the 1024 MiB floor");
    }

    [Theory]
    [InlineData("space")]
    [InlineData("check")]
    [InlineData("update")]
    public void The_volume_is_read_once_per_invocation(string command)
    {
        // Free space is ambient and moves — two consecutive probes of the box this was written on
        // read 33075 then 33078 MiB. A tool that measured twice could therefore apply the floor to
        // one number and print the other: "<N> MiB free … at or above the <M> MiB floor" with N
        // below M, from the one tool here whose entire product is not printing sentences that are
        // untrue. The sharper shape is a false green — the first read fails, so no finding is
        // raised, and the second comes back short and is printed as a pass. One reading per
        // invocation closes both, and nothing else would notice if a second one came back.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);
        int probes = 0;

        ToolRun run = repo.RunOnVolume(
            path =>
            {
                probes++;
                return TestRepo.RoomToSpare(path);
            },
            command);

        run.ExitCode.ShouldBe(0, run.Stderr);
        probes.ShouldBe(1, "the floor and the line reporting it have to be about one reading");
    }

    [Fact]
    public void Space_needs_no_results_directory_at_all()
    {
        // `rm -rf artifacts/test-results` is the line before it in the documented path, and on a
        // fresh checkout the directory has never existed. A precondition that required the thing
        // it precedes would be checkable only after it was too late to act on.
        using var repo = TestRepo.Create();
        Directory.Delete(repo.ResultsDirectory, recursive: true);

        ToolRun run = repo.Run("space");

        run.ExitCode.ShouldBe(0, run.Stderr);
    }

    [Fact]
    public void Space_is_the_precondition_alone_and_reads_no_results()
    {
        // A full volume and a directory full of reasons to be red: `space` reports the one thing
        // it is about. Reading the run too would make it a second `check` under another name,
        // and its whole value is that it can be answered before the run exists.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1, outcome: "Failed");

        ToolRun run = repo.RunOnVolume(TestRepo.Full, "space");

        run.ExitCode.ShouldBe(1, run.Stdout);
        run.Codes.ShouldBe(["TRN012"]);
    }

    [Fact]
    public void A_floor_of_zero_switches_the_precondition_off()
    {
        // The escape hatch for reading an archived results directory on a box whose free space
        // says nothing about the run that produced it. An explicit number in a log, not a silent
        // default — which is why it is the same option as the floor rather than one of its own.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun run = repo.RunOnVolume(TestRepo.Full, "check", "--min-free-mb", "0");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void The_floor_is_applied_rather_than_the_constant()
    {
        // 64 GiB of room fails a 128 GiB floor. Without this the suite passes against a tool that
        // ignores --min-free-mb and compares against its own default.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun run = repo.Run("check", "--min-free-mb", "131072");

        run.ExitCode.ShouldBe(1, run.Stdout);
        run.Stderr.ShouldContain("65536 MiB free");
        run.Stderr.ShouldContain("below the 131072 MiB floor");
    }

    [Theory]
    [InlineData(1024L * 1024L * 1024L, 0)]
    [InlineData((1024L * 1024L * 1024L) + 1, 0)]
    [InlineData((1024L * 1024L * 1024L) - 1, 1)]
    [InlineData(0L, 1)]
    public void The_floor_is_inclusive_and_the_reported_number_never_rounds_up(long bytes, int expected)
    {
        // Exactly at the floor passes; one byte below fails. The division is truncating for the
        // same reason: 1023.99 MiB must read as 1023 and fail, never as 1024 and pass.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun run = repo.RunOnVolume(_ => bytes, "check");

        run.ExitCode.ShouldBe(expected, run.Stdout + run.Stderr);
    }

    [Fact]
    public void A_volume_that_cannot_be_measured_produces_no_finding()
    {
        // A UNC results directory, or one this user may not stat. A precondition that cannot be
        // evaluated must not invent a verdict — the run's own codes still decide, and here they
        // say the run was sound.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun run = repo.RunOnVolume(_ => null, "check");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void Space_says_so_when_the_volume_cannot_be_measured()
    {
        // Rather than printing a floor it did not apply. The exit code is still 0 — nothing was
        // found wrong — but the line may not claim a measurement nobody took.
        using var repo = TestRepo.Create();

        ToolRun run = repo.RunOnVolume(_ => null, "space");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("could not be measured");
    }

    [Fact]
    public void The_finding_names_the_directory_it_was_asked_about()
    {
        // TRN012's whole job is to say where to look, and "where" is a directory the caller chose:
        // `--results artifacts/test-results-retry` is the directory CONTRIBUTING.md's re-run rule writes
        // its second run into, and it can sit on another volume entirely. A finding that named the
        // default — or an absolute path out of a temp tree no reader will recognise — would send
        // somebody to reclaim space on a volume that never had a floor applied to it. Repo-relative
        // for the reason every other finding here is: the tool and the reader say the same path.
        using var repo = TestRepo.Create();

        ToolRun run = repo.RunOnVolume(
            TestRepo.Full,
            "space",
            "--results",
            repo.Absolute("artifacts/test-results-retry"));

        run.ExitCode.ShouldBe(1, run.Stdout);
        run.Codes.ShouldBe(["TRN012"]);
        run.Stderr.ShouldContain("volume holding 'artifacts/test-results-retry'");
    }

    [Fact]
    public void The_pass_line_names_the_directory_it_was_asked_about()
    {
        // The green half, and the half nothing else witnesses: `space` passing is one line in a
        // twenty-minute log, and a line naming the default directory while the floor was applied
        // to another one is precisely the shape of untrue sentence this tool sells not printing.
        using var repo = TestRepo.Create();

        ToolRun run = repo.Run("space", "--results", repo.Absolute("artifacts/test-results-retry"));

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("volume holding 'artifacts/test-results-retry'");
    }

    [Fact]
    public void The_full_volume_is_reported_before_the_truncated_TRX_it_explains()
    {
        // The first pair README.md §"What it checks" names — "a full volume explains an unreadable
        // file" — and the one ordering the other ordering test here cannot reach, because an
        // unreadable results file leaves by a different door: exit 2, returned before the manifest
        // is loaded at all, rather than joining the findings a run accumulates. A TRX that stops
        // mid-element is what a volume filling during the write leaves behind, and TRN002 on its
        // own says the tree produced a corrupt file.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteResultsFile("truncated.trx", "<?xml version=\"1.0\"?><TestRun><ResultSummary outcome=\"Comp");

        ToolRun run = repo.RunOnVolume(TestRepo.Full, "check");

        // Exit 2 survives. One-directional cuts this way too: the volume adds a finding, it does
        // not reclassify the one under it into the exit code a finding would carry.
        run.ExitCode.ShouldBe(2, run.Stdout + run.Stderr);
        run.Codes.ShouldBe(["TRN012", "TRN002"]);
    }

    [Theory]
    [InlineData("space")]
    [InlineData("check")]
    [InlineData("update")]
    public void The_floor_the_caller_gave_governs_every_command(string command)
    {
        // --min-free-mb is documented on the invocation line rather than on one verb, and the two
        // ends of the gate path have to be asking the same question: a `space` that passed on the
        // default floor while the `check` twenty minutes later applied a raised one would put the
        // whole suite between two different preconditions. `check` is the covered control; `space`
        // and `update` are what this adds. 64 GiB of room against a 128 GiB floor, so a verdict
        // that came from the constant instead of the option is red rather than green.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun raised = repo.Run(command, "--min-free-mb", "131072");
        ToolRun off = repo.RunOnVolume(TestRepo.Full, command, "--min-free-mb", "0");

        raised.ExitCode.ShouldBe(1, raised.Stdout);
        raised.Codes.ShouldBe(["TRN012"]);
        off.ExitCode.ShouldBe(0, off.Stderr);
        off.Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void The_real_probe_resolves_a_volume_for_a_directory_that_exists()
    {
        // One of the three that read this machine, and the plainest of them: the probe called
        // directly, on a path that is there, with no tool and so no floor around it. It asserts
        // only what is true of any volume on any platform — that the probe resolved one and came
        // back with a number rather than throwing. `new DriveInfo(path)` reduces to the drive root
        // on Windows and answers for the containing mount on Unix (docs/DEVELOPMENT.md §6
        // row 2), and null here on the Linux leg would mean the precondition silently never
        // applies on the platform CI runs.
        long? bytes = FreeSpace.OnVolumeHolding(Path.GetTempPath());

        bytes.ShouldNotBeNull();
        bytes.Value.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void The_tool_measures_a_real_volume_when_no_probe_is_supplied()
    {
        // The production wiring — `available ?? FreeSpace.OnVolumeHolding` — which every other test
        // in this project routes around by injecting a volume, and which the two tests either side
        // of this one miss from the other direction by calling the probe directly. Between them a
        // refactor that dropped that default, or replaced it with one that measures nothing (the
        // same shape as the legitimate "volume cannot be read" path, and so not obviously wrong to
        // read), would leave this suite entirely green while `check`, `space`, README §"What it
        // costs, in full" and build.yml's blocking pattern all went on promising a precondition
        // that never applies on any real box. That is this item's own defect wearing the gate's
        // clothes, and it is the class CiRetryTests already guards against for the retry rule.
        //
        // The bargain: the floor is put out of the way, so what is asserted is only that a number
        // was measured at all — true of any readable volume, and not of a tool that stopped asking.
        using var repo = TestRepo.Create();

        ToolRun run = repo.RunOnTheRealVolume("space", "--min-free-mb", "0");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("MiB free");
        run.Stdout.ShouldNotContain("could not be measured");
    }

    [Fact]
    public void The_real_probe_resolves_a_volume_for_a_path_that_does_not_exist_yet()
    {
        // What `space` asks about: a results directory the line before it has just deleted. The
        // walk to the nearest existing ancestor is the whole of it, and on Unix it is load-bearing
        // — statvfs on a path that is not there fails.
        string absent = Path.Combine(Path.GetTempPath(), "rendlio-testgate-" + Guid.NewGuid().ToString("N"), "a", "b");

        FreeSpace.OnVolumeHolding(absent).ShouldNotBeNull();
    }
}
