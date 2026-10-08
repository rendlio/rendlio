namespace TestGate.Tests;

/// <summary>
/// <c>spec/test-assemblies.json</c> is the gate's only statement of what a full run covers, so a
/// manifest that cannot be trusted has to stop the gate rather than narrow it.
/// </summary>
public class ManifestTests
{
    [Fact]
    public void A_missing_manifest_is_unreadable_not_a_pass()
    {
        using var repo = TestRepo.Create();
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(2);
        run.Codes.ShouldBe(["TRN010"]);
        run.Stderr.ShouldContain("could not be read");
    }

    [Fact]
    public void A_manifest_that_is_not_json_is_unreadable()
    {
        using var repo = TestRepo.Create();
        repo.WriteManifestText("{ not json\n");
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(2);
        run.Codes.ShouldBe(["TRN010"]);
    }

    [Fact]
    public void An_empty_assembly_list_is_refused()
    {
        // It would make the gate pass for a run that executed nothing at all, which is the exact
        // shape of false green this tool exists to refuse.
        using var repo = TestRepo.Create();
        repo.WriteManifestText("{\n  \"schemaVersion\": 1,\n  \"assemblies\": []\n}\n");
        repo.WriteTrx("Rendlio.Cli.Tests", "net10.0", executed: 31);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN010"]);
        run.Stderr.ShouldContain("'assemblies' is empty");
    }

    [Fact]
    public void A_duplicated_row_is_refused_rather_than_resolved()
    {
        // One of the two floors would be silently unenforced, and which one would depend on
        // iteration order.
        using var repo = TestRepo.Create();
        repo.WriteManifestText(
            "{\n  \"schemaVersion\": 1,\n  \"assemblies\": [\n"
            + "    { \"assembly\": \"A.Tests\", \"framework\": \"net10.0\", \"minimumExecuted\": 10 },\n"
            + "    { \"assembly\": \"A.Tests\", \"framework\": \"net10.0\", \"minimumExecuted\": 1 }\n"
            + "  ]\n}\n");
        repo.WriteTrx("A.Tests", "net10.0", executed: 10);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Stderr.ShouldContain("'A.Tests (net10.0)' is declared more than once");
    }

    [Fact]
    public void An_unsorted_manifest_is_refused_so_the_file_keeps_diffing_cleanly()
    {
        using var repo = TestRepo.Create();
        repo.WriteManifestText(
            "{\n  \"schemaVersion\": 1,\n  \"assemblies\": [\n"
            + "    { \"assembly\": \"B.Tests\", \"framework\": \"net10.0\", \"minimumExecuted\": 1 },\n"
            + "    { \"assembly\": \"A.Tests\", \"framework\": \"net10.0\", \"minimumExecuted\": 1 }\n"
            + "  ]\n}\n");
        repo.WriteTrx("A.Tests", "net10.0", executed: 1);
        repo.WriteTrx("B.Tests", "net10.0", executed: 1);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Stderr.ShouldContain("must be sorted by assembly then framework");
    }

    [Theory]
    [InlineData("{ \"assembly\": \"A.Tests\", \"framework\": \"net10.0\" }", "needs a non-empty")]
    [InlineData("{ \"assembly\": \"\", \"framework\": \"net10.0\", \"minimumExecuted\": 1 }", "needs a non-empty")]
    [InlineData("{ \"assembly\": \"A.Tests\", \"framework\": \"net10.0\", \"minimumExecuted\": -1 }", "negative")]
    public void A_malformed_row_is_a_finding_naming_its_index(string row, string expected)
    {
        using var repo = TestRepo.Create();
        repo.WriteManifestText("{\n  \"schemaVersion\": 1,\n  \"assemblies\": [\n    " + row + "\n  ]\n}\n");
        repo.WriteTrx("A.Tests", "net10.0", executed: 1);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["TRN010"]);
        run.Stderr.ShouldContain("row 0 ");
        run.Stderr.ShouldContain(expected);
    }

    [Fact]
    public void A_future_schema_version_is_refused()
    {
        using var repo = TestRepo.Create();
        repo.WriteManifestText(
            "{\n  \"schemaVersion\": 2,\n  \"assemblies\": [\n"
            + "    { \"assembly\": \"A.Tests\", \"framework\": \"net10.0\", \"minimumExecuted\": 1 }\n"
            + "  ]\n}\n");
        repo.WriteTrx("A.Tests", "net10.0", executed: 1);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Stderr.ShouldContain("schemaVersion must be 1");
    }

    [Fact]
    public void The_rendered_file_has_LF_endings_a_trailing_newline_and_no_BOM()
    {
        // It is committed and diffed, so a Windows run and a CI run must produce the same bytes.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("B.Tests", "net10.0", 2), ("A.Tests", "net8.0", 1));

        string text = repo.Read(Rendlio.Tools.TestGate.TestAssemblyManifest.RelativePath);

        text.ShouldNotContain("\r");
        text[0].ShouldBe('{');
        text.ShouldEndWith("\n}\n");
        text.IndexOf("A.Tests", StringComparison.Ordinal)
            .ShouldBeLessThan(text.IndexOf("B.Tests", StringComparison.Ordinal));
    }
}
