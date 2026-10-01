namespace GenFeatures.Tests;

/// <summary>AT-16 — usage errors, all exit 3 with the exact message (§7).</summary>
public sealed class UsageTests
{
    [Fact]
    public void AT16_an_unknown_verb_is_rejected()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");

        ToolRun run = repo.Run("regenerate");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: unknown verb 'regenerate' (expected generate, check or validate)\n");
    }

    [Fact]
    public void AT16_a_bad_gate_token_is_rejected()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");

        ToolRun run = repo.Run("validate", "--gate", "G3");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: --gate must be one of G1, G2, G4, G5, G6 (or 'none')\n");
    }

    [Fact]
    public void AT16_a_missing_gate_file_with_no_flag_is_rejected()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: spec/gate.current not found and --gate not given\n");
    }

    [Fact]
    public void AT16_an_invalid_token_in_the_gate_file_is_rejected()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");
        repo.Write("spec/gate.current", "G0\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: --gate must be one of G1, G2, G4, G5, G6 (or 'none')\n");
    }

    [Fact]
    public void AT16_an_unlocatable_repo_root_is_rejected()
    {
        string outside = Path.Combine(Path.GetTempPath(), "rendlio-not-a-repo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            ToolRun run = TestRepo.RunRaw([], outside);

            run.ExitCode.ShouldBe(3);
            run.Stderr.ShouldBe(
                $"usage: could not locate repo root (no spec/features.yaml above {outside}) — pass --repo-root\n");
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void AT16_a_repo_root_that_has_no_registry_is_rejected()
    {
        string outside = Path.Combine(Path.GetTempPath(), "rendlio-not-a-repo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            ToolRun run = TestRepo.RunRaw(["--repo-root", outside]);

            run.ExitCode.ShouldBe(3);
            run.Stderr.ShouldBe(
                $"usage: could not locate repo root (no spec/features.yaml above {outside}) — pass --repo-root\n");
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void An_option_without_its_value_is_rejected()
    {
        ToolRun run = TestRepo.RunRaw(["--repo-root"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: --repo-root requires a value\n");
    }

    [Fact]
    public void The_repo_root_is_found_by_walking_up_from_the_current_directory()
    {
        using var repo = TestRepo.WithTestData("sample.features.yaml");
        repo.CreateDirectory("src/Rendlio.Report");

        ToolRun run = TestRepo.RunRaw(["check"], repo.Absolute("src/Rendlio.Report"));

        // Located the root, so it got as far as the freshness check rather than a usage error.
        run.ExitCode.ShouldBe(1);
        run.Findings[0].ShouldStartWith("GEN101:");
    }
}
