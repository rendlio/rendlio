namespace TestGate.Tests;

/// <summary>
/// The holes a solution-wide <c>dotnet test</c> can leave, and the finding each one produces.
/// </summary>
/// <remarks>
/// Every shape here was measured before it was asserted; <c>tools/test-gate/README.md</c> §"How the
/// crash was reproduced" records the probe. The two that matter most are the first two: a crashed
/// host leaves a clean-looking short run behind (<c>TRN003</c>), and an assembly that reported
/// nothing leaves nothing at all (<c>TRN005</c>). In both cases every other assembly's
/// <c>Passed!</c> line is true, which is exactly why the run reads as green.
/// </remarks>
public class GateTests
{
    [Fact]
    public void A_run_that_aborted_with_every_counter_clean_is_a_finding()
    {
        // The measured signature, exactly: 300 tests reported Passed, 0 failed, 0 skipped, and the
        // host was already dead. `Passed!  - Failed: 0, Passed: 300, Skipped: 0` is what the console
        // printed for this. The only thing that says otherwise is the outcome attribute.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 300));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 300, outcome: "Failed");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN003"]);
        run.Stderr.ShouldContain("Rendlio.Ooxml.Tests (net10.0) did not complete");
        run.Stderr.ShouldContain("outcome is 'Failed'");
    }

    [Fact]
    public void An_assembly_that_wrote_no_results_at_all_is_a_finding()
    {
        // An assembly that reported nothing leaves nothing: measured with a project that failed to
        // build inside a solution-wide run — one error line among the output, exit 1, and no trx.
        // Nothing in the results directory can say it is missing; only the manifest can.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31), ("Rendlio.Harness", "net10.0", 93));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN005"]);
        run.Stderr.ShouldContain("Rendlio.Harness (net10.0) is declared in spec/test-assemblies.json");
    }

    [Fact]
    public void One_target_framework_of_a_multi_targeted_assembly_going_missing_is_a_finding()
    {
        // The reported anomaly had the two TFMs of one project disagree with each other in the same
        // run (1744 net10.0 against 1675 net8.0), so the rows are per TFM rather than per project.
        using var repo = TestRepo.Create();
        repo.WriteManifest(
            ("Rendlio.Ooxml.Tests", "net8.0", 1830),
            ("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1830);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN005"]);
        run.Stderr.ShouldContain("Rendlio.Ooxml.Tests (net8.0)");
        run.Stderr.ShouldNotContain("Rendlio.Ooxml.Tests (net10.0)");
    }

    [Fact]
    public void A_short_run_that_completed_everywhere_is_still_a_finding()
    {
        // The originally reported numbers: 1744 where 1830 was recorded, nothing aborted, nothing
        // failed, nothing skipped. Without the floor this run has no signal in it at all.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1744);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN006"]);
        run.Stderr.ShouldContain("executed 1744 tests, below the recorded 1830");
    }

    [Fact]
    public void A_run_that_grew_is_not_a_finding()
    {
        // The floor is a floor. Adding tests must never need a manifest edit, or the manifest
        // becomes a tax on writing tests and someone will delete it.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1900);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldContain("1 assemblies reported, 1900 tests executed, none aborted, none short.");
    }

    [Fact]
    public void A_results_file_that_names_no_assembly_is_a_finding()
    {
        // What a host that dies before its first batch writes when run project-scoped: a summary
        // saying Failed, zero counters, and no TestDefinitions to attribute it to anything.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);
        repo.WriteUnattributedTrx();

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);

        // TRN003 as well: the file says the run failed, and that is true whoever it belongs to.
        run.Codes.ShouldBe(["TRN003", "TRN004"]);
        run.Stderr.ShouldContain("reported no test result, so which assembly it covers is unknowable");
    }

    [Fact]
    public void An_assembly_that_did_not_run_out_of_a_framework_directory_is_a_finding()
    {
        // A RID-scoped `dotnet test -r win-x64` writes bin/<Config>/<TFM>/<rid>/, so the directory
        // beside the dll is the RID. There is no row such a run can honestly be matched to.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31, outputDirectory: "net10.0/win-x64");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);

        // TRN011 rather than TRN007, whose text tells the reader to run `update` — advice that for
        // this shape would have silently done nothing. TRN005 too: the declared row really did get
        // no usable result.
        run.Codes.ShouldBe(["TRN011", "TRN005"]);
        run.Stderr.ShouldContain("running out of 'win-x64', which is not a target framework directory");
    }

    [Fact]
    public void An_assembly_the_manifest_does_not_declare_is_a_finding()
    {
        // Otherwise a new test project would be unfloored and unnoticed the day it stopped
        // reporting — the gate would be watching 24 assemblies and the suite would have 25.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);
        repo.WriteTrx("Rendlio.NewArea.Tests", "net10.0", executed: 12);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN007"]);
        run.Stderr.ShouldContain("Rendlio.NewArea.Tests (net10.0) reported results but is not in");
    }

    [Fact]
    public void Two_results_files_for_one_assembly_are_a_finding()
    {
        // A stale directory, or a second `dotnet test` writing into the first one's results. Either
        // way no count in the directory belongs to a single run, so the floors below mean nothing.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31, fileName: "first.trx");
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 4, fileName: "second.trx");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN009"]);
        run.Stderr.ShouldContain("has results in more than one file");
        run.Stderr.ShouldContain("first.trx");
        run.Stderr.ShouldContain("second.trx");
    }

    [Fact]
    public void A_short_second_run_cannot_hide_behind_a_full_first_one()
    {
        // The floor is deliberately skipped when an assembly reported twice: TRN009 has already
        // said the directory is unusable, and picking one of the two files to floor would be a
        // guess. What must not happen is the pair passing.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31, fileName: "full.trx");
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 1, fileName: "partial.trx");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void An_empty_results_directory_fails_rather_than_passing_vacuously()
    {
        // A gate that passes when it read nothing is worse than no gate: it prints a green line
        // saying the suite was covered.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN001"]);
        run.Stderr.ShouldContain("a gate with nothing to read cannot pass");
    }

    [Fact]
    public void A_results_directory_that_does_not_exist_fails_the_same_way()
    {
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));

        ToolRun run = repo.Run("check", "--results", repo.Absolute("artifacts/nowhere"));

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN001"]);
    }

    [Fact]
    public void Ordinary_failures_are_reported_too_so_one_command_is_the_whole_verdict()
    {
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 2270));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 2270, failed: 1);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN008"]);
        run.Stderr.ShouldContain("reported 1 failing test.");
    }

    [Theory]
    [InlineData(1, 1, null)]
    [InlineData(10, 10, null)]
    [InlineData(13, 10, "  and 3 more")]
    public void Failing_tests_are_named_with_the_first_line_of_their_message(int failed, int named, string? rest)
    {
        // The message in the fixture begins with an empty line and quotes a code of this tool: the first
        // stays out, and the second must not become a finding of its own.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 20));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 20, failed: failed);

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["TRN008"]);
        string[] expected =
        [
            .. Enumerable.Range(0, named).Select(index => $"  T{index}: TRN003: line one of {index}"),
            .. rest is null ? Array.Empty<string>() : [rest],
        ];
        run.Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => line.TrimEnd('\r'))
            .ShouldBe(expected);
    }

    [Fact]
    public void A_run_that_covered_everything_passes_and_says_what_it_saw()
    {
        using var repo = TestRepo.Create();
        repo.WriteManifest(
            ("Rendlio.Ooxml.Tests", "net8.0", 1830),
            ("Rendlio.Ooxml.Tests", "net10.0", 1830),
            ("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 1830);
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1830);
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stderr.ShouldBeEmpty();
        run.Stdout.ShouldBe("test-gate: 3 assemblies reported, 3691 tests executed, none aborted, none short.\n");
    }

    [Fact]
    public void Findings_come_in_reading_order_structural_before_arithmetic()
    {
        // An abort explains a short count and a missing assembly explains both, so a log read
        // top-down should meet the cause before the symptom.
        using var repo = TestRepo.Create();
        repo.WriteManifest(
            ("A.Tests", "net10.0", 10),
            ("B.Tests", "net10.0", 10),
            ("C.Tests", "net10.0", 10));
        repo.WriteTrx("A.Tests", "net10.0", executed: 10, outcome: "Failed");
        repo.WriteTrx("C.Tests", "net10.0", executed: 3, failed: 1);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN003", "TRN005", "TRN006", "TRN008"]);
    }

    [Fact]
    public void Trx_files_are_found_below_the_results_directory_too()
    {
        // --results-directory nests per-run subdirectories in some configurations; a gate that
        // only looked at the top level would report the whole suite missing and be ignored.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31, fileName: "nested/run.trx");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0, run.Stderr);
    }

    [Fact]
    public void Two_target_frameworks_of_one_assembly_disagreeing_is_a_finding_naming_only_the_short_one()
    {
        // The reported run, reduced. Both TFMs present, both outcomes Completed, nothing failed,
        // nothing skipped — and net8.0 carrying 1675 against net10.0's 1830, on a project with no
        // TFM conditionals in it. No file in that directory is wrong on its own; the two rows only
        // disagree with each other and with what the last full run covered, which is why the
        // console had nothing to say and why the floor is the only thing that can speak.
        using var repo = TestRepo.Create();
        repo.WriteManifest(
            ("Rendlio.Ooxml.Tests", "net8.0", 1830),
            ("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1830);
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 1675);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN006"]);
        run.Stderr.ShouldContain("Rendlio.Ooxml.Tests (net8.0) executed 1675 tests, below the recorded 1830");

        // The TFM that did cover its floor must not be dragged into the finding: an operator who
        // cannot tell which half of a multi-targeted project lost tests re-runs both.
        run.Stderr.ShouldNotContain("(net10.0)");
    }

    [Fact]
    public void An_assembly_that_both_crashed_and_failed_is_still_red_and_still_named()
    {
        // TRN003 deliberately needs clean counters, because VSTest writes outcome="Failed" for an
        // ordinary failing run too — so a host that died after a test had already failed is
        // reported as a failure rather than as a crash, and the crash is not named. That gap is
        // documented. What must hold across it, and what this pins, is the property the whole tool
        // exists for: the run is red, and the assembly that lost tests is named.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 1830));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 900, outcome: "Failed", failed: 1);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Stderr.ShouldContain("Rendlio.Ooxml.Tests (net10.0)");

        // The floor is the half that survives the gap: 900 of 1830 is the loss itself, reported
        // even though the crash that caused it is not.
        run.Codes.ShouldBe(["TRN006", "TRN008"]);
    }

    [Fact]
    public void A_test_that_became_a_Skip_lowers_the_floor_and_is_a_finding()
    {
        // `executed`, not `total`, is what the manifest floors, and this is the case that decides
        // between the two: 2251 tests are still declared and 40 of them no longer run. A gate
        // reading `total` would see 2251, pass, and let the suite quietly cover forty fewer
        // things. CONTRIBUTING.md's rule — "removing or skipping a test lowers a floor: refresh it with
        // `test-gate update` from a clean run, in the same commit" — is only enforceable if a new
        // Skip reddens here first.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net10.0", 2251));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 2211, skipped: 40);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN006"]);
        run.Stderr.ShouldContain("executed 2211 tests, below the recorded 2251");
    }

    [Fact]
    public void Every_assembly_lost_in_one_run_is_named_not_just_the_first()
    {
        // The escalation that promoted this work item measured four aborts in a single
        // solution-wide run — 156 Ooxml, 4 Cli and 63 Harness tests gone — with every surviving
        // assembly still printing `Passed!`. A gate that stopped at its first finding would leave
        // three of the four for a later run to rediscover, one per red build.
        using var repo = TestRepo.Create();
        repo.WriteManifest(
            ("Rendlio.Cli.Tests", "net10.0", 31),
            ("Rendlio.Harness", "net10.0", 93),
            ("Rendlio.Ooxml.Tests", "net10.0", 1830),
            ("Rendlio.Report.Tests", "net10.0", 116));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 27, outcome: "Failed");
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1674, outcome: "Failed");
        repo.WriteTrx("Rendlio.Report.Tests", "net10.0", executed: 116);

        // Rendlio.Harness left nothing behind at all, which is what the fourth abort looks like
        // when the host dies before the assembly's first batch reports.
        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN003", "TRN003", "TRN005", "TRN006", "TRN006"]);
        run.Stderr.ShouldContain("Rendlio.Cli.Tests (net10.0) did not complete");
        run.Stderr.ShouldContain("Rendlio.Ooxml.Tests (net10.0) did not complete");
        run.Stderr.ShouldContain("Rendlio.Harness (net10.0) is declared in");
        run.Stderr.ShouldNotContain("Rendlio.Report.Tests");
    }
}
