using System.Text;

namespace GenFeatures.Tests;

/// <summary>AT-10, AT-11 — the freshness gate CI runs on every build (§6).</summary>
public sealed class CheckTests
{
    [Fact]
    public void AT10_fresh_file_passes()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");
        repo.Run().ExitCode.ShouldBe(0);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldBe("gen-features: src/Rendlio.Report/Features.g.cs is fresh (3 ids)\n");
        run.Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void AT10_one_flipped_byte_is_stale()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");
        repo.Run().ExitCode.ShouldBe(0);
        repo.Write(
            TestRepo.GeneratedRelativePath,
            repo.Read(TestRepo.GeneratedRelativePath).Replace("F_LAY_Fit", "F_LAY_FIt", StringComparison.Ordinal));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem();
        run.Findings[0].ShouldBe(
            "GEN100: src/Rendlio.Report/Features.g.cs is stale relative to spec/features.yaml — "
            + "run: dotnet run --project tools/gen-features");
    }

    [Fact]
    public void AT10_a_missing_file_is_reported_separately()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem();
        run.Findings[0].ShouldBe(
            "GEN101: src/Rendlio.Report/Features.g.cs not found — run: dotnet run --project tools/gen-features");
    }

    [Fact]
    public void AT10_check_never_writes()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");

        repo.Run("check").ExitCode.ShouldBe(1);

        repo.Exists(TestRepo.GeneratedRelativePath).ShouldBeFalse();
    }

    [Fact]
    public void AT11_a_crlf_working_copy_is_still_fresh()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");
        repo.Run().ExitCode.ShouldBe(0);
        repo.Write(
            TestRepo.GeneratedRelativePath,
            repo.Read(TestRepo.GeneratedRelativePath).Replace("\n", "\r\n", StringComparison.Ordinal));

        repo.Run("check").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_bom_counts_as_stale()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");
        repo.Run().ExitCode.ShouldBe(0);
        string path = repo.Absolute(TestRepo.GeneratedRelativePath);
        File.WriteAllBytes(
            path,
            [.. Encoding.UTF8.Preamble, .. File.ReadAllBytes(path)]);

        repo.Run("check").ExitCode.ShouldBe(1);
    }
}
