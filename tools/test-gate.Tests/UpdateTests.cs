using Rendlio.Tools.TestGate;

namespace TestGate.Tests;

/// <summary>
/// <c>update</c> re-records the floors. Its one dangerous mistake would be recording them from a
/// run that had already lost something, which would bless the loss permanently — so it refuses any
/// run it would not itself pass.
/// </summary>
public class UpdateTests
{
    [Fact]
    public void A_clean_run_writes_one_sorted_row_per_assembly()
    {
        using var repo = TestRepo.Create();
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1830);
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 1830);
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);

        ToolRun run = repo.Run("update");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("spec/test-assemblies.json: 3 assemblies recorded.");
        repo.Read(TestAssemblyManifest.RelativePath).ShouldBe(
            """
            {
              "schemaVersion": 1,
              "assemblies": [
                { "assembly": "Rendlio.Cli.Tests", "framework": "net10.0", "minimumExecuted": 31 },
                { "assembly": "Rendlio.Ooxml.Tests", "framework": "net10.0", "minimumExecuted": 1830 },
                { "assembly": "Rendlio.Ooxml.Tests", "framework": "net8.0", "minimumExecuted": 1830 }
              ]
            }

            """.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void What_update_writes_is_what_check_accepts()
    {
        using var repo = TestRepo.Create();
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 1830);
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);

        repo.Run("update").ExitCode.ShouldBe(0);
        ToolRun check = repo.Run("check");

        check.ExitCode.ShouldBe(0, check.Stderr);
    }

    [Fact]
    public void An_aborted_run_is_refused_so_a_lost_assembly_is_never_recorded_as_the_floor()
    {
        using var repo = TestRepo.Create();
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1744, outcome: "Failed");

        ToolRun run = repo.Run("update");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN003"]);
        run.Stderr.ShouldContain("refusing to record floors from a run that did not come back clean");
        File.Exists(repo.Absolute(TestAssemblyManifest.RelativePath)).ShouldBeFalse();
    }

    [Fact]
    public void A_failing_run_is_refused_too()
    {
        using var repo = TestRepo.Create();
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1830, failed: 2);

        ToolRun run = repo.Run("update");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN008"]);
    }

    [Fact]
    public void A_run_carrying_an_unattributable_file_is_refused()
    {
        using var repo = TestRepo.Create();
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);
        repo.WriteUnattributedTrx();

        ToolRun run = repo.Run("update");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN003", "TRN004"]);
    }

    [Fact]
    public void Update_overwrites_a_stale_manifest_including_downwards()
    {
        // The documented way to remove or skip a test: the floor drops in the same commit, so the
        // shrinking suite is a diff a reviewer sees rather than a number nobody was watching.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("A.Tests", "net10.0", 100), ("Gone.Tests", "net10.0", 5));
        repo.WriteTrx("A.Tests", "net10.0", executed: 90);

        repo.Run("update").ExitCode.ShouldBe(0);

        string written = repo.Read(TestAssemblyManifest.RelativePath);
        written.ShouldContain("\"minimumExecuted\": 90");
        written.ShouldNotContain("Gone.Tests");
    }

    [Fact]
    public void A_run_no_row_can_be_derived_from_is_refused_rather_than_written_as_an_empty_manifest()
    {
        // The erasure this pins: `update` screened a null assembly while the row-builder also
        // dropped a null framework, so a directory of RID-scoped results blocked on nothing, derived
        // nothing, wrote `"assemblies": []` over the committed file, and exited 0.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Cli.Tests", "net10.0", 31));
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31, outputDirectory: "net10.0/win-x64");

        ToolRun run = repo.Run("update");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN011"]);
        repo.Read(TestAssemblyManifest.RelativePath).ShouldContain("\"minimumExecuted\": 31");
    }

    [Fact]
    public void One_underivable_report_among_good_ones_still_refuses_the_whole_run()
    {
        // Recording the rest and dropping the odd one out is the same silent omission in a smaller
        // form: a manifest that looks complete and is short by a row nobody will miss.
        using var repo = TestRepo.Create();
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 2251, outputDirectory: "net10.0/win-x64");

        ToolRun run = repo.Run("update");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN011"]);
        File.Exists(repo.Absolute(TestAssemblyManifest.RelativePath)).ShouldBeFalse();
    }

    [Fact]
    public void Update_on_an_empty_directory_refuses_rather_than_erasing_the_manifest()
    {
        // Otherwise a mistyped --results would replace the whole manifest with an empty list and
        // every later `check` would pass on nothing.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("A.Tests", "net10.0", 100));

        ToolRun run = repo.Run("update");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN001"]);
        repo.Read(TestAssemblyManifest.RelativePath).ShouldContain("\"minimumExecuted\": 100");
    }
}
