using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// The gate rules, each broken in exactly one way from a clean tree. These are the failures the
/// whole mechanism exists to produce, so the assertions cover the finding code, the exit code, and —
/// for the two a developer will actually hit — that the message tells them what to do.
/// </summary>
public sealed class GateFailureTests
{
    [Fact]
    public void Touching_a_workbook_bytes_fails_with_the_recorded_and_observed_hashes()
    {
        using var repo = TestRepo.Clean();

        // Exactly the situation a fixture regeneration creates: same path, different bytes.
        string moved = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a-regenerated");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV032"]);
        run.Stderr.ShouldContain(moved);
        run.Stderr.ShouldContain("the workbook changed, so its recorded Excel verdict no longer describes it");
        run.Stdout.ShouldContain("does not match the committed workbooks");
    }

    [Fact]
    public void The_stale_hash_message_tells_the_developer_to_re_run_the_probe()
    {
        // The gate runs where no Excel exists, so its message is the only thing standing between a
        // developer and a hand-edited hash. It has to name the command.
        using var repo = TestRepo.Clean();
        repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a-regenerated");

        ToolRun run = repo.Run("check");

        run.Stderr.ShouldContain("tools/fixture-verdicts -- probe");
        run.Stderr.ShouldContain("spec/fixtures/README.md");
    }

    [Fact]
    public void Deleting_a_row_fails_and_names_the_orphaned_workbook()
    {
        using var repo = TestRepo.Clean();
        repo.WriteLedger("[]");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV030"]);
        run.Stderr.ShouldContain(TestRepo.DefaultWorkbook);
        run.Stderr.ShouldContain("lands with its ledger row in the SAME PR");
        run.Stderr.ShouldContain("tools/fixture-verdicts -- probe");
    }

    [Fact]
    public void A_new_workbook_with_no_row_fails()
    {
        using var repo = TestRepo.Clean();
        repo.WriteWorkbook("spec/fixtures/STY/other/input.xlsm", "workbook-b");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV030"]);
        run.Stderr.ShouldContain("spec/fixtures/STY/other/input.xlsm");
    }

    [Fact]
    public void A_row_whose_workbook_is_gone_fails()
    {
        using var repo = TestRepo.Clean();
        repo.Delete(TestRepo.DefaultWorkbook);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV031"]);
        run.Stderr.ShouldContain("delete the row in the commit that removed the file");
    }

    [Fact]
    public void A_fuzz_seed_is_ledger_eligible_too()
    {
        // The seeds are committed workbooks under spec/ like any other, and one of them is a
        // deliberately unopenable traversal package — exactly the kind of file that must not be able
        // to arrive unrecorded.
        using var repo = TestRepo.Create();
        repo.WriteWorkbook("spec/fuzz-seeds/OoxmlPackage/seed.xlsx", "seed");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV030"]);
        run.Stderr.ShouldContain("spec/fuzz-seeds/OoxmlPackage/seed.xlsx");
    }

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".xlsm")]
    [InlineData(".xlsb")]
    public void Every_workbook_extension_is_in_scope(string extension)
    {
        using var repo = TestRepo.Create();
        repo.WriteWorkbook("spec/fixtures/PARSE/thing/input" + extension, "workbook");

        repo.Run("check").Codes.ShouldBe(["XLV030"]);
    }

    [Fact]
    public void A_non_workbook_under_spec_is_ignored()
    {
        // spec/ is full of README.md, features.yaml, expected.ir.json and fuzz seeds that are bare
        // XML parts. A gate that demanded a verdict for those would be unusable.
        using var repo = TestRepo.Create();
        repo.Write("spec/fixtures/PARSE/thing/README.md", "not a workbook\n");
        repo.Write("spec/fuzz-seeds/SheetXml/minimal-sheet1.xml", "<worksheet/>\n");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0);

        // Anchored on the separator, not on the bare digit: "0 committed workbooks" is also a
        // substring of "40 committed workbooks", which is how the mirror image of this assertion
        // went wrong in RealRepositoryTests.
        run.Stdout.ShouldContain("— 0 committed workbooks");
    }

    [Fact]
    public void An_undeclared_refusal_with_no_owner_fails_the_gate()
    {
        // A shippability rule, not a well-formedness one (round-2 finding 8): the row LOADS, because
        // the probe verb writes exactly this shape when it discovers a workbook Excel refuses and has
        // to be able to read its own output back. What it may not do is ship.
        using var repo = TestRepo.Clean(Verdict.RefusesUndeclared);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV017"]);
        run.Stderr.ShouldContain("must name the open work item that owns fixing it");
    }

    [Fact]
    public void An_undeclared_refusal_that_names_its_owner_passes()
    {
        // The other half: naming the work item is all it takes. Without this the rule above could be
        // satisfied by rejecting every undeclared refusal, which would make the ledger unable to
        // record the four the operator's report is about.
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        repo.WriteLedger(TestRepo.Row(
            TestRepo.DefaultWorkbook,
            sha,
            Verdict.RefusesUndeclared,
            remediation: "8dea97f773c14662bcfc5429bdbdb873 — Bug: something owns this"));

        repo.Run("check").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_clean_tree_reports_its_census_so_a_vacuous_pass_is_visible()
    {
        using var repo = TestRepo.Create();
        string a = repo.WriteWorkbook("spec/fixtures/PARSE/a/input.xlsx", "a");
        string b = repo.WriteWorkbook("spec/fixtures/PARSE/b/input.xlsx", "b");
        repo.WriteLedger(
            "["
            + Body(TestRepo.Row("spec/fixtures/PARSE/a/input.xlsx", a))
            + ", "
            + Body(TestRepo.Row("spec/fixtures/PARSE/b/input.xlsx", b, Verdict.RefusesByDesign, excelBuild: null))
            + "]");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldContain("2 committed workbooks under spec/, 1 opens / 1 refuses-by-design / 0 refuses-undeclared");
    }

    private static string Body(string oneElementArray) => oneElementArray[1..^1];
}
