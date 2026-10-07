using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// Row-level validation: everything the loader refuses to believe. A ledger is only worth having if
/// a row that says something impossible fails loudly rather than being read as a weaker claim.
/// </summary>
public sealed class LedgerTests
{
    [Fact]
    public void An_absent_ledger_is_a_usage_error_not_a_pass()
    {
        using var repo = TestRepo.Create();
        repo.Delete(Message.LedgerRelativePath);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("could not locate repo root");
    }

    [Fact]
    public void Malformed_json_is_unreadable_rather_than_violated()
    {
        using var repo = TestRepo.Create();
        repo.Write(Message.LedgerRelativePath, "{ not json\n");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(2);
        run.Codes.ShouldBe(["XLV002"]);
        run.Stdout.ShouldContain("no verdict was reached");
    }

    [Fact]
    public void An_unsupported_schema_version_stops_the_run()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger("[]", schemaVersion: 2);

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV003"]);
    }

    [Theory]
    [InlineData("/etc/passwd", "rooted")]
    [InlineData("spec/../secrets.xlsx", "dot-dot")]
    [InlineData("docs/thing.xlsx", "outside spec")]
    [InlineData("spec/fixtures/PARSE/thing/README.md", "not a workbook")]
    [InlineData("spec\\fixtures\\PARSE\\thing\\input.xlsx", "backslashes")]
    public void A_path_outside_the_spec_tree_is_rejected(string path, string why)
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(TestRepo.Row(path, Sha("x")));

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["XLV011"], why);
    }

    [Fact]
    public void A_duplicated_path_is_rejected()
    {
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        repo.WriteLedger(
            "[" + Body(TestRepo.Row(TestRepo.DefaultWorkbook, sha))
            + ", " + Body(TestRepo.Row(TestRepo.DefaultWorkbook, sha)) + "]");

        repo.Run("check").Codes.ShouldBe(["XLV012"]);
    }

    [Fact]
    public void Rows_out_of_ordinal_order_are_rejected_so_a_refresh_stays_a_one_line_diff()
    {
        using var repo = TestRepo.Create();
        string a = repo.WriteWorkbook("spec/fixtures/PARSE/a/input.xlsx", "a");
        string b = repo.WriteWorkbook("spec/fixtures/PARSE/b/input.xlsx", "b");
        repo.WriteLedger(
            "[" + Body(TestRepo.Row("spec/fixtures/PARSE/b/input.xlsx", b))
            + ", " + Body(TestRepo.Row("spec/fixtures/PARSE/a/input.xlsx", a)) + "]");

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["XLV013"]);
        run.Stderr.ShouldContain("must precede");
    }

    [Theory]
    [InlineData("refused")]
    [InlineData("Opens")]
    [InlineData("refuses_by_design")]
    public void A_verdict_outside_the_enum_is_rejected(string verdict)
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, Sha("x"), verdict));

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["XLV014"]);
        run.Stderr.ShouldContain("opens, refuses-by-design, refuses-undeclared");
    }

    [Theory]
    [InlineData("")]
    [InlineData("deadbeef")]
    [InlineData("0E01502E6ECCE222383D49189150D2D5E58E17D3522BD044810809F08D36F139")]
    [InlineData("0e01502e6ecce222383d49189150d2d5e58e17d3522bd044810809f08d36f13z")]
    public void A_hash_that_is_not_a_canonical_sha256_is_rejected(string sha)
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, sha));

        repo.Run("check").Codes.ShouldBe(["XLV015"]);
    }

    [Fact]
    public void Hashes_are_sha256_lower_case_hex_and_not_merely_self_consistent()
    {
        // A known answer, so a future switch to a different digest cannot pass by agreeing with
        // itself: sha256("rendlio").
        using var repo = TestRepo.Create();
        string observed = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "rendlio");

        observed.ShouldBe("0e01502e6ecce222383d49189150d2d5e58e17d3522bd044810809f08d36f139");
        WorkbookCensus.HashFile(repo.Absolute(TestRepo.DefaultWorkbook)).ShouldBe(observed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("see README")]
    [InlineData("it is fine, honestly, trust me")]
    [InlineData("spec/x")]
    public void A_row_with_no_usable_evidence_pointer_is_rejected(string evidence)
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, Sha("x"), evidence: evidence));

        repo.Run("check").Codes.ShouldBe(["XLV016"]);
    }

    [Fact]
    public void An_undeclared_refusal_must_name_the_work_item_that_owns_the_fix()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, Sha("x"), Verdict.RefusesUndeclared));

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["XLV017"]);
        run.Stderr.ShouldContain("must name the open work item that owns fixing it");
    }

    [Fact]
    public void A_remediation_pointer_on_a_row_that_behaves_as_declared_is_rejected()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(TestRepo.Row(
            TestRepo.DefaultWorkbook,
            Sha("x"),
            Verdict.RefusesByDesign,
            excelBuild: null,
            remediation: "Bug: something"));

        repo.Run("check").Codes.ShouldBe(["XLV018"]);
    }

    [Theory]
    [InlineData("sixteen")]
    [InlineData("16.0.")]
    [InlineData(".16")]
    [InlineData("16..0")]
    public void A_malformed_excel_build_is_rejected(string build)
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, Sha("x"), excelBuild: build));

        repo.Run("check").Codes.ShouldBe(["XLV019"]);
    }

    [Theory]
    [InlineData(Verdict.Opens)]
    [InlineData(Verdict.RefusesUndeclared)]
    public void An_observed_verdict_must_name_the_excel_that_observed_it(string verdict)
    {
        // No README can make a file loadable, and "nothing declares this refusal" is only knowable
        // by trying — so both of these verdicts are probe output or they are nothing.
        using var repo = TestRepo.Create();
        repo.WriteLedger(TestRepo.Row(
            TestRepo.DefaultWorkbook,
            Sha("x"),
            verdict,
            excelBuild: null,
            remediation: verdict == Verdict.RefusesUndeclared ? "Bug: something" : null));

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["XLV021"]);
        run.Stderr.ShouldContain("that verdict is an observation");
    }

    [Fact]
    public void A_by_design_refusal_may_be_declared_from_its_readme_alone()
    {
        // The asymmetry that lets spec/fixtures/SEC/billion-laughs stay out of Excel entirely: a
        // documented refusal fixture is a claim about the bytes, not about Excel.
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        repo.WriteLedger(TestRepo.Row(
            TestRepo.DefaultWorkbook,
            sha,
            Verdict.RefusesByDesign,
            excelBuild: null,
            unsafeToProbe: true));

        repo.Run("check").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_hostile_workbook_may_still_open_in_excel()
    {
        // SEC/deep-xml (threat T6) and SEC/ratio-bomb (threat T2) both load cleanly in desktop Excel:
        // their attack is on a reader's resource limits, not on a parser. A rule that called that a
        // contradiction would reject the truth, so there is deliberately no such rule.
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, sha, Verdict.Opens, unsafeToProbe: true));

        repo.Run("check").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_mistyped_field_name_is_reported_rather_than_read_as_absent()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(
            "[{\"path\": \"" + TestRepo.DefaultWorkbook + "\", \"sha256\": \"" + Sha("x")
            + "\", \"verdict\": \"opens\", \"unsafeToProbe\": false, \"evidenc\": \"a typo, so no "
            + "evidence at all\", \"excelBuild\": \"16.0.20326\"}]");

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["XLV022"]);
        run.Stderr.ShouldContain("unknown field 'evidenc'");
    }

    [Fact]
    public void The_probe_placeholder_cannot_ship()
    {
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, sha, evidence: ProbeRun.EvidencePlaceholder));

        ToolRun run = repo.Run("check");

        run.Codes.ShouldBe(["XLV023"]);
        run.Stderr.ShouldContain("only a human can say whether that is what the fixture is FOR");
    }

    [Fact]
    public void The_placeholder_is_a_shippability_failure_and_not_a_load_failure()
    {
        // Which is why the row above is rejected by the GATE and not by the loader: a row carrying
        // the placeholder is structurally sound, so it loads — and it has to, because the probe verb
        // reads its own output back. If the loader rejected it, Program.Dispatch would return before
        // reaching the verb switch and a run that discovered two fixtures could not be repeated
        // until both placeholders had been hand-edited. ProbeRunTests asserts that half.
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, sha, evidence: ProbeRun.EvidencePlaceholder));

        VerdictLedger.Result loaded = VerdictLedger.Load(repo.Root);

        loaded.Unreadable.ShouldBeFalse();
        loaded.Findings.ShouldBeEmpty();
        loaded.Rows.ShouldNotBeNull().ShouldHaveSingleItem().Evidence.ShouldBe(ProbeRun.EvidencePlaceholder);
    }

    private static string Sha(string content) =>
        Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));

    private static string Body(string oneElementArray) => oneElementArray[1..^1];
}
