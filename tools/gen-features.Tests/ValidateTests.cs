namespace GenFeatures.Tests;

/// <summary>AT-12..AT-15 — the registry cross-checks (§6.4–§6.6).</summary>
public sealed class ValidateTests
{
    private const string OneEntry =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03 }
        """;

    private const string FsModule =
        """
        # FS-03 — Layout

        ## 10. Feature registry entries

        | id | title | milestone |
        |---|---|---|
        | F-LAY-fit | fit | M1 |

        ## 11. Next section
        """;

    private static TestRepo Repo(string yaml = OneEntry, string gate = "none")
    {
        var repo = TestRepo.WithRegistry(yaml);
        repo.Write("spec/gate.current", gate + "\n");
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule);
        return repo;
    }

    [Fact]
    public void A_clean_repo_validates()
    {
        using TestRepo repo = Repo();

        ToolRun run = repo.Run("validate");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldBe("gen-features: registry valid — 1 ids, 0 fixture directories, gate none, 0 errors\n");
    }

    // ---- AT-12: REG001 reference scan and its escape hatch ----

    [Fact]
    public void AT12_an_unknown_id_in_source_is_reported_with_path_and_line()
    {
        using TestRepo repo = Repo();
        repo.Write("src/Rendlio.Layout/Fit.cs", "// nothing\n// see F-LAY-no-such for the plan\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG001: src/Rendlio.Layout/Fit.cs:2: unknown feature id 'F-LAY-no-such' — not in spec/features.yaml "
            + "(add the entry and regenerate, or fix the reference)");
    }

    [Fact]
    public void AT12_the_registry_ignore_token_exempts_a_line()
    {
        using TestRepo repo = Repo();
        repo.Write("src/Rendlio.Layout/Fit.cs", "// see F-LAY-no-such for the plan // registry:ignore\n");

        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT12_generated_files_are_not_scanned()
    {
        using TestRepo repo = Repo();
        repo.Write("src/Rendlio.Report/Features.g.cs", "// F-LAY-no-such\n");

        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT12_csharp_identifier_forms_never_match()
    {
        using TestRepo repo = Repo();
        repo.Write("src/Rendlio.Layout/Fit.cs", "// Features.F_LAY_FitToPage is the constant\n");

        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT12_docs_and_spec_files_are_scanned_too()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/notes.md", "The plan mentions F-LAY-no-such.\n");
        repo.Write("spec/plan.yaml", "note: F-PDF-no-such\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.Length.ShouldBe(2);
        run.Findings.ShouldContain(
            "REG001: docs/notes.md:1: unknown feature id 'F-LAY-no-such' — not in spec/features.yaml "
            + "(add the entry and regenerate, or fix the reference)");
    }

    // ---- AT-13: gate logic for REG002 ----

    [Fact]
    public void AT13_a_later_milestone_is_not_due_at_an_earlier_gate()
    {
        using TestRepo repo = Repo(M4Entry, "none");
        repo.Write("docs/FS/FS-03-layout-print.md", M4FsModule);

        repo.Run("validate", "--gate", "G1").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT13_a_milestone_is_due_at_its_own_gate()
    {
        using TestRepo repo = Repo(M4Entry, "none");
        repo.Write("docs/FS/FS-03-layout-print.md", M4FsModule);

        ToolRun run = repo.Run("validate", "--gate", "G4");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG002: 'F-LAY-fit' (milestone M4) needs at least one fixture at gate G4 — "
            + "create spec/fixtures/LAY/<name>/ and list it in the entry's fixtures field");
    }

    [Fact]
    public void AT13_forever_out_content_still_needs_a_fixture_at_G1()
    {
        using TestRepo repo = Repo(OutEntry, "none");
        repo.Write("docs/FS/FS-03-layout-print.md", OutFsModule);

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG002: 'F-LAY-fit' (milestone OUT) needs at least one fixture at gate G1 — "
            + "create spec/fixtures/LAY/<name>/ and list it in the entry's fixtures field");
    }

    [Fact]
    public void AT13_gate_none_switches_REG002_off()
    {
        using TestRepo repo = Repo(OutEntry, "none");
        repo.Write("docs/FS/FS-03-layout-print.md", OutFsModule);

        repo.Run("validate", "--gate", "none").ExitCode.ShouldBe(0);
        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    // ---- AT-14: fixture checks ----

    [Fact]
    public void AT14_a_listed_fixture_that_does_not_exist_is_REG003()
    {
        using TestRepo repo = Repo(WithFixture);
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule);

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG003: 'F-LAY-fit': listed fixture spec/fixtures/LAY/fit-basic/ does not exist");
    }

    [Fact]
    public void AT14_an_incomplete_fixture_is_REG004_once_per_missing_file()
    {
        using TestRepo repo = Repo(WithFixture);
        repo.CreateDirectory("spec/fixtures/LAY/fit-basic");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG004: spec/fixtures/LAY/fit-basic/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
        run.Findings.ShouldContain("REG004: spec/fixtures/LAY/fit-basic/ is missing README.md");
    }

    [Fact]
    public void AT14_a_gate_required_fixture_needs_an_executable_expectation()
    {
        using TestRepo repo = Repo(WithFixture);
        WriteCompleteFixture(repo, "LAY/fit-basic");

        ToolRun atG1 = repo.Run("validate", "--gate", "G1");

        atG1.ExitCode.ShouldBe(1);
        atG1.Findings.ShouldContain(
            "REG005: spec/fixtures/LAY/fit-basic/ has no expected.ir.json and is not referenced by any test "
            + "under tests/ — gate G1 requires an executable expectation");

        // Either a golden IR or a test that names the fixture satisfies it.
        repo.Write("tests/Rendlio.Layout.Tests/FitTests.cs", "// covers LAY/fit-basic\n");
        repo.Run("validate", "--gate", "G1").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT14_a_golden_ir_also_satisfies_REG005()
    {
        using TestRepo repo = Repo(WithFixture);
        WriteCompleteFixture(repo, "LAY/fit-basic");
        repo.Write("spec/fixtures/LAY/fit-basic/expected.ir.json", "{}\n");

        repo.Run("validate", "--gate", "G1").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT14_an_unlisted_fixture_is_an_orphan()
    {
        using TestRepo repo = Repo();
        WriteCompleteFixture(repo, "LAY/stray");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG006: spec/fixtures/LAY/stray/ is not listed by any entry in spec/features.yaml — "
            + "list it under a feature or delete it");
    }

    [Fact]
    public void AT14_a_directory_that_is_not_an_area_is_REG013()
    {
        using TestRepo repo = Repo();
        WriteCompleteFixture(repo, "REPORT/locations-truncate");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG013: spec/fixtures/REPORT/ is not a registry area or HARNESS");
    }

    [Fact]
    public void An_IR_fixture_needs_expected_ir_json_and_a_readme_but_no_workbook()
    {
        // FS-08 §Fixtures: an IR fixture's input IS its IR, so expected.ir.json takes the slot
        // input.xlsx holds for a workbook fixture. Resolves FS-08 OPEN-3.
        using TestRepo repo = Repo(IrEntry);
        repo.Write("spec/fixtures/IR/roundtrip-minimal/README.md", "# intent\n");
        repo.Write("spec/fixtures/IR/roundtrip-minimal/expected.ir.json", "{}\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        repo.Exists("spec/fixtures/IR/roundtrip-minimal/input.xlsx").ShouldBeFalse();
    }

    [Fact]
    public void An_IR_fixture_missing_its_golden_is_still_REG004()
    {
        using TestRepo repo = Repo(IrEntry);
        repo.Write("spec/fixtures/IR/roundtrip-minimal/README.md", "# intent\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/IR/roundtrip-minimal/ is missing expected.ir.json");

        // The IR branch returns before the workbook/generated one, so the golden is the only
        // slot it will accept — an IR directory is never told it could ship a gen.json instead.
        // `Findings` is a string[], so this compares whole findings: it has to name the generic
        // message exactly as emitted, or it asserts nothing.
        run.Findings.ShouldNotContain(
            "REG004: spec/fixtures/IR/roundtrip-minimal/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
    }

    [Fact]
    public void A_workbook_fixture_is_not_let_off_by_the_IR_carve_out()
    {
        // Also the one that separates the two IR filenames: expected.ir.json outside IR/ is a
        // golden that arrived early, not an emitter fixture's input, so it fills no input slot.
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/README.md", "# intent\n");
        repo.Write("spec/fixtures/LAY/fit-basic/expected.ir.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG004: spec/fixtures/LAY/fit-basic/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
    }

    [Fact]
    public void A_generated_fixture_needs_gen_json_and_a_readme_but_no_workbook()
    {
        // FS-12 §Fixtures: an input too large or too dangerous to commit is produced at test run
        // by Rendlio.Harness.HostileFileFactory, and its directory holds gen.json — the
        // parameters that reproduce it — where a workbook fixture holds input.xlsx.
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/README.md", "# intent\n");
        repo.Write("spec/fixtures/LAY/fit-basic/gen.json", "{}\n");
        repo.Write("tests/Rendlio.Layout.Tests/FitTests.cs", "// covers LAY/fit-basic\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        repo.Exists("spec/fixtures/LAY/fit-basic/input.xlsx").ShouldBeFalse();
    }

    [Theory]
    [InlineData(new[] { "input.xlsx" }, "input.xlsx")]
    [InlineData(new[] { "input.xlsx", "gen.json" }, "input.xlsx or gen.json")]
    [InlineData(new[] { "input.xlsx", "gen.json", "input.ir.json" }, "input.xlsx, gen.json or input.ir.json")]
    [InlineData(
        new[] { "input.xlsx", "gen.json", "input.ir.json", "expected.json" },
        "input.xlsx, gen.json, input.ir.json or expected.json")]
    public void REG004_offers_every_alternative_however_many_the_input_slot_grows(string[] fileNames, string expected)
    {
        // The message is derived from the accepted-filename list rather than written out, so the
        // day a fifth kind is added the finding cannot keep naming four. Covered directly because
        // the tool exercises only the three-name form.
        Rendlio.Tools.GenFeatures.Message.Alternatives(fileNames).ShouldBe(expected);
    }

    [Fact]
    public void An_emitter_fixture_needs_input_ir_json_and_a_readme_but_no_workbook()
    {
        // FS-07 §1 and §10: the PDF emitter's contract is stated over a DocumentIr and the PNG
        // rasteriser works from the same one, never from a workbook — so an emitter fixture's
        // input is a hand-authored display list, committed as input.ir.json. The directory here is
        // LAY/, not PDF/ or PNG/: the kind is keyed on the file, so any area may carry one.
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/README.md", "# intent\n");
        repo.Write("spec/fixtures/LAY/fit-basic/input.ir.json", "{}\n");
        repo.Write("tests/Rendlio.Layout.Tests/FitTests.cs", "// covers LAY/fit-basic\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        repo.Exists("spec/fixtures/LAY/fit-basic/input.xlsx").ShouldBeFalse();
    }

    [Fact]
    public void An_emitter_fixture_still_owes_its_readme()
    {
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/input.ir.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/LAY/fit-basic/ is missing README.md");
        run.Findings.ShouldNotContain(
            "REG004: spec/fixtures/LAY/fit-basic/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
    }

    [Fact]
    public void An_input_ir_json_does_not_stand_in_for_an_IR_fixtures_golden()
    {
        // The two files are both canonical IR and are not interchangeable: expected.ir.json is the
        // golden an IR fixture is checked against, input.ir.json is the input an emitter fixture is
        // fed. The IR branch returns before the area one, so an IR directory is never offered it.
        using TestRepo repo = Repo(IrEntry);
        repo.Write("spec/fixtures/IR/roundtrip-minimal/README.md", "# intent\n");
        repo.Write("spec/fixtures/IR/roundtrip-minimal/input.ir.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/IR/roundtrip-minimal/ is missing expected.ir.json");
        run.Findings.ShouldNotContain(
            "REG004: spec/fixtures/IR/roundtrip-minimal/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
    }

    [Fact]
    public void An_emitter_fixture_is_not_also_exempt_from_REG005()
    {
        // input.ir.json fills the *input* slot and nothing else — and unlike a golden it is not an
        // expectation, so it can never be the thing REG005 accepts in place of a test. An emitter
        // fixture at a gate that requires an executable expectation owes a test that names it.
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/README.md", "# intent\n");
        repo.Write("spec/fixtures/LAY/fit-basic/input.ir.json", "{}\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG005: spec/fixtures/LAY/fit-basic/ has no expected.ir.json and is not referenced by any test "
            + "under tests/ — gate G1 requires an executable expectation");
    }

    [Fact]
    public void A_fixture_with_neither_input_is_still_REG004()
    {
        // The carve-outs are keyed on gen.json and input.ir.json being there, not on the area or
        // the directory, so a directory that declares nothing is incomplete exactly as it was
        // before — and the finding names every way to complete it, all three of them.
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/README.md", "# intent\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG004: spec/fixtures/LAY/fit-basic/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
    }

    [Fact]
    public void A_generated_fixture_still_owes_its_readme()
    {
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/gen.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/LAY/fit-basic/ is missing README.md");
        run.Findings.ShouldNotContain(
            "REG004: spec/fixtures/LAY/fit-basic/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
    }

    [Fact]
    public void A_gen_json_does_not_stand_in_for_an_IR_fixtures_golden()
    {
        // The IR kind's slot is its golden, and nothing else fills it: a generated IR fixture
        // would be a display list nobody had authored, which is the opposite of FS-08's rule.
        using TestRepo repo = Repo(IrEntry);
        repo.Write("spec/fixtures/IR/roundtrip-minimal/README.md", "# intent\n");
        repo.Write("spec/fixtures/IR/roundtrip-minimal/gen.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/IR/roundtrip-minimal/ is missing expected.ir.json");
    }

    [Fact]
    public void A_generated_fixture_is_not_also_exempt_from_REG005()
    {
        // gen.json fills the *input* slot and nothing else. A generated fixture still owes an
        // executable expectation at a gate that requires one, and more so than a committed
        // one does: the test that names the fixture is what calls the harness that produces the
        // input, so with no such test the fixture has no bytes at all, not merely no assertion.
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/README.md", "# intent\n");
        repo.Write("spec/fixtures/LAY/fit-basic/gen.json", "{}\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG005: spec/fixtures/LAY/fit-basic/ has no expected.ir.json and is not referenced by any test "
            + "under tests/ — gate G1 requires an executable expectation");
    }

    [Fact]
    public void IR_is_a_fixture_directory_but_never_a_feature_id_area()
    {
        // The two sets are deliberately different: no feature is F-IR-*, and the compat-report
        // schema's id pattern does not admit one.
        using TestRepo repo = Repo(
            """
            version: 1
            features:
              - { id: F-IR-emit, area: IR, title: "ir", milestone: M1, fs: FS-08 }
            """);

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(finding => finding.StartsWith("GEN006:", StringComparison.Ordinal));
    }

    [Fact]
    public void REG005_does_not_credit_a_fixture_for_a_longer_siblings_test()
    {
        // "LAY/fit" must not be counted as covered by a test that names "LAY/fit-basic".
        using TestRepo repo = Repo(PrefixFixtures);
        foreach (string fixture in new[] { "LAY/fit", "LAY/fit-basic" })
        {
            repo.Write($"spec/fixtures/{fixture}/input.xlsx", "not a real workbook");
            repo.Write($"spec/fixtures/{fixture}/README.md", "# intent\n");
        }

        repo.Write("tests/Rendlio.Layout.Tests/T.cs", "// covers LAY/fit-basic\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG005: spec/fixtures/LAY/fit/ has no expected.ir.json and is not referenced by any test "
            + "under tests/ — gate G1 requires an executable expectation");
        run.Findings.ShouldNotContain(finding =>
            finding.StartsWith("REG005: spec/fixtures/LAY/fit-basic/", StringComparison.Ordinal));
    }

    [Fact]
    public void REG005_accepts_a_fixture_named_at_the_end_of_a_line_or_before_a_delimiter()
    {
        using TestRepo repo = Repo(WithFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/input.xlsx", "not a real workbook");
        repo.Write("spec/fixtures/LAY/fit-basic/README.md", "# intent\n");
        repo.Write("tests/Rendlio.Layout.Tests/T.cs", "// LAY/fit-basic\n");

        repo.Run("validate", "--gate", "G1").ExitCode.ShouldBe(0);

        repo.Write("tests/Rendlio.Layout.Tests/T.cs", "Fixture(\"LAY/fit-basic\");\n");
        repo.Run("validate", "--gate", "G1").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT14_the_harness_tree_is_exempt()
    {
        using TestRepo repo = Repo();
        repo.CreateDirectory("spec/fixtures/HARNESS/self-test");

        repo.Run("validate").ExitCode.ShouldBe(0);
        repo.Exists("spec/fixtures/HARNESS/self-test/input.xlsx").ShouldBeFalse();
    }

    // ---- AT-15: FS-module table checks ----

    [Fact]
    public void AT15_an_id_in_the_table_but_not_the_yaml_is_REG007()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            "| F-LAY-fit | fit | M1 |\n| F-LAY-ghost | ghost | M1 |",
            StringComparison.Ordinal));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG007: docs/FS/FS-03-layout-print.md:8: 'F-LAY-ghost' appears in the registry table "
            + "but not in spec/features.yaml");
    }

    [Fact]
    public void AT15_an_owned_id_missing_from_the_table_is_REG008()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            "| F-LAY-other | other | M1 |",
            StringComparison.Ordinal));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG008: docs/FS/FS-03-layout-print.md: 'F-LAY-fit' has fs: FS-03 in spec/features.yaml "
            + "but is missing from this module's registry table");
    }

    [Fact]
    public void AT15_a_milestone_disagreement_is_REG009()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            "| F-LAY-fit | fit | M2 |",
            StringComparison.Ordinal));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG009: docs/FS/FS-03-layout-print.md:7: 'F-LAY-fit': table milestone 'M2' disagrees "
            + "with spec/features.yaml 'M1'");
    }

    [Fact]
    public void AT15_an_annotated_milestone_cell_is_accepted()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            "| F-LAY-fit | fit | M1 (pending OPEN-8) |",
            StringComparison.Ordinal));

        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT15_a_title_disagreement_is_REG010()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            "| F-LAY-fit | fit to width | M1 |",
            StringComparison.Ordinal));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG010: docs/FS/FS-03-layout-print.md:7: 'F-LAY-fit': table title 'fit to width' disagrees "
            + "with spec/features.yaml 'fit' (module table wins — fix the yaml)");
    }

    [Theory]
    [InlineData("| F-LAY-fit | `fit` | M1 |")]
    [InlineData("| `F-LAY-fit` | Fit | M1 |")]
    [InlineData("| F-LAY-fit |   fit    | M1 |")]
    public void AT15_backticks_case_and_whitespace_do_not_count_as_drift(string row)
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            row,
            StringComparison.Ordinal));

        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT15_a_consumed_row_naming_the_wrong_owner_is_REG011()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule);
        repo.Write("docs/FS/FS-07-pdf-png-output.md",
            """
            # FS-07

            ## Feature registry entries

            | id | title | milestone |
            |---|---|---|
            | F-LAY-fit | fit (consumed; owned by FS-08) | M1 |
            """);

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG011: docs/FS/FS-07-pdf-png-output.md:7: 'F-LAY-fit' is marked consumed (owned by FS-08) "
            + "but spec/features.yaml says fs: FS-03");
    }

    [Fact]
    public void AT15_a_correct_consumed_row_is_clean_and_is_not_an_ownership_claim()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-07-pdf-png-output.md",
            """
            # FS-07

            ## Feature registry entries

            | id | title | milestone |
            |---|---|---|
            | F-LAY-fit | anything at all (consumed; owned by FS-03) | M1 |
            """);

        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AT15_a_table_without_the_three_columns_is_REG016()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md",
            """
            # FS-03

            ## 10. Feature registry entries

            | id | note |
            |---|---|
            | F-LAY-fit | fit |
            """);

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG016: docs/FS/FS-03-layout-print.md:5: registry table needs columns id, title, milestone "
            + "(found: id, note)");
    }

    [Fact]
    public void AT15_non_feature_rows_such_as_harness_ids_are_ignored()
    {
        using TestRepo repo = Repo();
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            "| F-LAY-fit | fit | M1 |\n| H-CORPUS-run | harness row | M1 |",
            StringComparison.Ordinal));

        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_missing_fs_module_is_REG014()
    {
        using var repo = TestRepo.WithRegistry(OneEntry);
        repo.Write("spec/gate.current", "none\n");
        repo.CreateDirectory("docs/FS");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG014: 'F-LAY-fit': fs 'FS-03' has no matching file docs/FS/FS-03-*.md");
    }

    [Fact]
    public void An_area_block_split_in_two_is_REG015()
    {
        using TestRepo repo = Repo(
            """
            version: 1
            features:
              - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03 }
              - { id: F-PDF-a2b, area: PDF, title: "a2b", milestone: M1, fs: FS-03 }
              - { id: F-LAY-zoom, area: LAY, title: "zoom", milestone: M1, fs: FS-03 }
            """);
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            "| F-LAY-fit | fit | M1 |\n| F-PDF-a2b | a2b | M1 |\n| F-LAY-zoom | zoom | M1 |",
            StringComparison.Ordinal));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG015: spec/features.yaml: area LAY appears in more than one block (lines 3 and 5)");
    }

    [Fact]
    public void Ids_out_of_order_within_a_block_are_REG012()
    {
        using TestRepo repo = Repo(
            """
            version: 1
            features:
              - { id: F-LAY-zoom, area: LAY, title: "zoom", milestone: M1, fs: FS-03 }
              - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03 }
            """);
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule.Replace(
            "| F-LAY-fit | fit | M1 |",
            "| F-LAY-fit | fit | M1 |\n| F-LAY-zoom | zoom | M1 |",
            StringComparison.Ordinal));

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG012: spec/features.yaml:4: 'F-LAY-fit' is out of alphabetical order within area LAY "
            + "(must precede 'F-LAY-zoom')");
    }

    [Fact]
    public void Service_scoped_entries_are_excluded_from_fixture_coverage()
    {
        using var repo = TestRepo.WithRegistry(
            """
            version: 1
            features:
              - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-16, scope: service }
            """);
        repo.Write("spec/gate.current", "G1\n");
        repo.CreateDirectory("docs/FS");

        // No FS-16 in the engine repo, no fixture, milestone M1 at gate G1: still clean.
        repo.Run("validate").ExitCode.ShouldBe(0);
    }

    private const string IrEntry =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03, fixtures: [ IR/roundtrip-minimal ] }
        """;

    private const string PrefixFixtures =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03, fixtures: [ LAY/fit, LAY/fit-basic ] }
        """;

    private const string WithFixture =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03, fixtures: [ LAY/fit-basic ] }
        """;

    private const string M4Entry =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M4, fs: FS-03 }
        """;

    private const string OutEntry =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: OUT, fs: FS-03 }
        """;

    private static readonly string M4FsModule = FsModule.Replace(
        "| F-LAY-fit | fit | M1 |",
        "| F-LAY-fit | fit | M4 |",
        StringComparison.Ordinal);

    private static readonly string OutFsModule = FsModule.Replace(
        "| F-LAY-fit | fit | M1 |",
        "| F-LAY-fit | fit | OUT |",
        StringComparison.Ordinal);

    private static void WriteCompleteFixture(TestRepo repo, string fixture)
    {
        repo.Write($"spec/fixtures/{fixture}/input.xlsx", "not a real workbook");
        repo.Write($"spec/fixtures/{fixture}/README.md", "# intent\n");
    }
}

/// <summary>
/// The licence-vector fixture kind of §6.5 — <c>input.license</c> under <c>spec/fixtures/LIC/</c>.
/// </summary>
/// <remarks>
/// Its own class because the kind is keyed on two things where the others are keyed on one, and the
/// pair of negatives is what states the rule: <c>input.license</c> fills the slot inside
/// <c>LIC/</c> and nowhere else, and inside <c>LIC/</c> it is an alternative rather than an
/// exemption, so a workbook fixture there still owes its <c>input.xlsx</c>.
/// </remarks>
public sealed class LicenceFixtureKindTests
{
    private const string LicenceEntry =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03, fixtures: [ LIC/valid-professional ] }
        """;

    private const string WorkbookUnderLic =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03, fixtures: [ LIC/watermark-evaluation ] }
        """;

    private const string LayFixture =
        """
        version: 1
        features:
          - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03, fixtures: [ LAY/fit-basic ] }
        """;

    private const string FsModule =
        """
        # FS-03 — Layout

        ## 10. Feature registry entries

        | id | title | milestone |
        |---|---|---|
        | F-LAY-fit | fit | M1 |

        ## 11. Next section
        """;

    /// <summary>The constant REG004 keys the kind on is one of the FS-00 §7 areas, not a new one.</summary>
    /// <remarks>
    /// <c>LIC</c> is an ordinary feature area and stays one: no <c>REG013</c> entry is added, the
    /// I3 id pattern is unchanged, and no feature is <c>F-LIC-*</c> by virtue of this kind that was
    /// not already. The only thing the constant buys is that REG004 knows what a <c>LIC/</c>
    /// directory may carry.
    /// </remarks>
    [Fact]
    public void The_licence_area_is_one_of_the_registry_areas() =>
        Rendlio.Tools.GenFeatures.RegistryAreas.All.ShouldContain(
            Rendlio.Tools.GenFeatures.RegistryAreas.LicenceArea);

    [Fact]
    public void A_licence_vector_needs_input_license_and_a_readme_but_no_workbook()
    {
        // FS-15 §15: a licence vector's input is a licence — one ASCII line of compact JWS — so
        // input.license takes the slot input.xlsx holds for a workbook fixture.
        using TestRepo repo = Repo(LicenceEntry);
        repo.Write("spec/fixtures/LIC/valid-professional/README.md", "# intent\n");
        repo.Write("spec/fixtures/LIC/valid-professional/input.license", "aaa.bbb.ccc\n");
        repo.Write("tests/Rendlio.Licensing.Tests/LicenseVectors.cs", "// covers LIC/valid-professional\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        repo.Exists("spec/fixtures/LIC/valid-professional/input.xlsx").ShouldBeFalse();
    }

    [Fact]
    public void A_licence_vector_missing_its_licence_text_is_REG004()
    {
        using TestRepo repo = Repo(LicenceEntry);
        repo.Write("spec/fixtures/LIC/valid-professional/README.md", "# intent\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG004: spec/fixtures/LIC/valid-professional/ is missing input.xlsx, gen.json, input.ir.json, expected.json or input.license");
    }

    [Fact]
    public void A_licence_vector_still_owes_its_readme()
    {
        using TestRepo repo = Repo(LicenceEntry);
        repo.Write("spec/fixtures/LIC/valid-professional/input.license", "aaa.bbb.ccc\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/LIC/valid-professional/ is missing README.md");
        run.Findings.ShouldNotContain(
            "REG004: spec/fixtures/LIC/valid-professional/ is missing input.xlsx, gen.json, input.ir.json, expected.json or input.license");
    }

    [Fact]
    public void An_input_license_outside_LIC_fills_nothing()
    {
        // The half of the rule that keeps the kind from being blanket. A licence is the subject of
        // LIC and of nowhere else, so a LAY directory that had lost its workbook must not be able
        // to complete itself with one — and the finding it gets must not advertise that it could.
        using TestRepo repo = Repo(LayFixture);
        repo.Write("spec/fixtures/LAY/fit-basic/README.md", "# intent\n");
        repo.Write("spec/fixtures/LAY/fit-basic/input.license", "aaa.bbb.ccc\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG004: spec/fixtures/LAY/fit-basic/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
        run.Findings.ShouldNotContain(
            "REG004: spec/fixtures/LAY/fit-basic/ is missing input.xlsx, gen.json, input.ir.json, expected.json or input.license");
    }

    [Fact]
    public void A_workbook_fixture_under_LIC_is_not_let_off_by_the_licence_kind()
    {
        // The other half. FS-15 §15 puts watermark workbook fixtures under LIC/ beside the text
        // vectors, so LIC/ cannot be a reserved directory the way IR/ is: a LIC workbook fixture
        // that lost its input.xlsx is still incomplete.
        using TestRepo repo = Repo(WorkbookUnderLic);
        repo.Write("spec/fixtures/LIC/watermark-evaluation/README.md", "# intent\n");
        repo.Write("spec/fixtures/LIC/watermark-evaluation/expected.ir.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG004: spec/fixtures/LIC/watermark-evaluation/ is missing input.xlsx, gen.json, input.ir.json, expected.json or input.license");
    }

    [Fact]
    public void A_workbook_under_LIC_validates_on_its_own_input()
    {
        using TestRepo repo = Repo(WorkbookUnderLic);
        repo.Write("spec/fixtures/LIC/watermark-evaluation/README.md", "# intent\n");
        repo.Write("spec/fixtures/LIC/watermark-evaluation/input.xlsx", "not a real workbook");
        repo.Write("tests/Rendlio.Layout.Tests/WatermarkTests.cs", "// covers LIC/watermark-evaluation\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void An_input_license_does_not_stand_in_for_an_IR_fixtures_golden()
    {
        // The IR branch returns before the licence one, so a golden is still the only slot an IR
        // directory will accept — the same argument that keeps a gen.json out of it.
        using TestRepo repo = Repo(
            """
            version: 1
            features:
              - { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03, fixtures: [ IR/roundtrip-minimal ] }
            """);
        repo.Write("spec/fixtures/IR/roundtrip-minimal/README.md", "# intent\n");
        repo.Write("spec/fixtures/IR/roundtrip-minimal/input.license", "aaa.bbb.ccc\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/IR/roundtrip-minimal/ is missing expected.ir.json");
    }

    private static TestRepo Repo(string yaml)
    {
        var repo = TestRepo.WithRegistry(yaml);
        repo.Write("spec/gate.current", "none\n");
        repo.Write("docs/FS/FS-03-layout-print.md", FsModule);
        return repo;
    }
}

/// <summary>
/// The CLI-spec snapshot fixture kind of §6.5 — <c>cli-spec.json</c> at the one directory
/// <c>spec/fixtures/PARSE/cli-spec-snapshot/</c> (FS-10 §8).
/// </summary>
/// <remarks>
/// Its own class because the kind is keyed on an exact directory where the others are keyed on a
/// file, an area, or both, and the pair of negatives is what states the rule: the file fills the
/// slot in that directory and nowhere else, so a <c>PARSE/</c> workbook fixture that lost its
/// <c>input.xlsx</c> cannot complete itself with a stray copy of the spec, and an <c>IR/</c>
/// fixture still owes its golden.
/// </remarks>
public sealed class CliSpecSnapshotFixtureKindTests
{
    private const string SnapshotEntry =
        """
        version: 1
        features:
          - { id: F-PARSE-cli, area: PARSE, title: "cli", milestone: M1, fs: FS-10, fixtures: [ PARSE/cli-spec-snapshot ] }
        """;

    private const string OtherParseFixture =
        """
        version: 1
        features:
          - { id: F-PARSE-cli, area: PARSE, title: "cli", milestone: M1, fs: FS-10, fixtures: [ PARSE/cli-other ] }
        """;

    private const string IrFixture =
        """
        version: 1
        features:
          - { id: F-PARSE-cli, area: PARSE, title: "cli", milestone: M1, fs: FS-10, fixtures: [ IR/roundtrip-minimal ] }
        """;

    private const string FsModule =
        """
        # FS-10 — CLI

        ## Feature registry entries

        | id | title | milestone |
        |---|---|---|
        | F-PARSE-cli | cli | M1 |

        ## Fixtures
        """;

    /// <summary>The kind is one directory under an ordinary area, spelled like any listed fixture.</summary>
    /// <remarks>
    /// <c>PARSE</c> stays an ordinary feature area: no REG013 entry is added, the I3 id pattern is
    /// unchanged, and the constant is a fixture path the I8 shape already admits. The only thing it
    /// buys is that REG004 knows what that one directory owes.
    /// </remarks>
    [Fact]
    public void The_snapshot_directory_is_one_fixture_under_an_ordinary_area()
    {
        string fixture = Rendlio.Tools.GenFeatures.RegistryValidator.CliSpecSnapshotFixture;

        fixture.ShouldBe("PARSE/cli-spec-snapshot");
        Rendlio.Tools.GenFeatures.RegistryAreas.All.ShouldContain(fixture.Split('/')[0]);
        Rendlio.Tools.GenFeatures.RegistryAreas.FixturePath().IsMatch(fixture).ShouldBeTrue();
        Rendlio.Tools.GenFeatures.RegistryValidator.CliSpecFile.ShouldBe("cli-spec.json");
    }

    [Fact]
    public void The_snapshot_needs_cli_spec_json_and_a_readme_but_no_workbook()
    {
        // FS-10 §8: the fixture's expectation is the spec the build emits, and its input is the
        // grammar the binary was built from — so cli-spec.json takes the slot input.xlsx holds for
        // a workbook fixture, and nothing else is owed.
        using TestRepo repo = Repo(SnapshotEntry);
        repo.Write("spec/fixtures/PARSE/cli-spec-snapshot/README.md", "# intent\n");
        repo.Write("spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json", "{}\n");
        repo.Write("tests/Rendlio.Cli.Tests/CliSpecSnapshotTests.cs", "// covers PARSE/cli-spec-snapshot\n");

        ToolRun run = repo.Run("validate", "--gate", "G1");

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        repo.Exists("spec/fixtures/PARSE/cli-spec-snapshot/input.xlsx").ShouldBeFalse();
    }

    [Fact]
    public void The_snapshot_missing_its_spec_is_REG004_and_is_not_offered_a_workbook_instead()
    {
        // The slot holds a golden, so the finding names the golden — not the three inputs a
        // workbook-area directory is offered, none of which could stand in for it.
        using TestRepo repo = Repo(SnapshotEntry);
        repo.Write("spec/fixtures/PARSE/cli-spec-snapshot/README.md", "# intent\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/PARSE/cli-spec-snapshot/ is missing cli-spec.json");
        run.Findings.ShouldNotContain(
            "REG004: spec/fixtures/PARSE/cli-spec-snapshot/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
    }

    [Fact]
    public void The_snapshot_still_owes_its_readme()
    {
        using TestRepo repo = Repo(SnapshotEntry);
        repo.Write("spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/PARSE/cli-spec-snapshot/ is missing README.md");
        run.Findings.ShouldNotContain("REG004: spec/fixtures/PARSE/cli-spec-snapshot/ is missing cli-spec.json");
    }

    [Fact]
    public void A_cli_spec_json_in_any_other_PARSE_directory_fills_nothing()
    {
        // The half of the rule that keeps the kind from being a carve-out for the area. FS-10 §8
        // defines one artifact and its Fixtures table names one directory for it, so a PARSE
        // workbook fixture that lost its input.xlsx must not be able to complete itself with a copy
        // of the spec — and the finding it gets must not advertise that it could.
        using TestRepo repo = Repo(OtherParseFixture);
        repo.Write("spec/fixtures/PARSE/cli-other/README.md", "# intent\n");
        repo.Write("spec/fixtures/PARSE/cli-other/cli-spec.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "REG004: spec/fixtures/PARSE/cli-other/ is missing input.xlsx, gen.json, input.ir.json or expected.json");
        run.Findings.ShouldNotContain("REG004: spec/fixtures/PARSE/cli-other/ is missing cli-spec.json");
    }

    [Fact]
    public void A_cli_spec_json_does_not_stand_in_for_an_IR_fixtures_golden()
    {
        // The IR branch returns before this kind's, so a golden is still the only slot an IR
        // directory will accept — the same argument that keeps a gen.json out of it.
        using TestRepo repo = Repo(IrFixture);
        repo.Write("spec/fixtures/IR/roundtrip-minimal/README.md", "# intent\n");
        repo.Write("spec/fixtures/IR/roundtrip-minimal/cli-spec.json", "{}\n");

        ToolRun run = repo.Run("validate");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain("REG004: spec/fixtures/IR/roundtrip-minimal/ is missing expected.ir.json");
    }

    [Fact]
    public void The_snapshot_is_still_held_to_every_other_fixture_check()
    {
        // Narrower than a HARNESS-style exemption, as the IR kind is: an unlisted snapshot
        // directory is still an orphan, and a listed one that is not referenced by any test is
        // still REG005 at a gate that requires an executable expectation.
        using TestRepo orphan = Repo(OtherParseFixture);
        orphan.Write("spec/fixtures/PARSE/cli-other/README.md", "# intent\n");
        orphan.Write("spec/fixtures/PARSE/cli-other/input.xlsx", "not a real workbook");
        orphan.Write("spec/fixtures/PARSE/cli-spec-snapshot/README.md", "# intent\n");
        orphan.Write("spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json", "{}\n");

        ToolRun unlisted = orphan.Run("validate");

        unlisted.ExitCode.ShouldBe(1);
        unlisted.Findings.ShouldContain(
            "REG006: spec/fixtures/PARSE/cli-spec-snapshot/ is not listed by any entry in spec/features.yaml — "
            + "list it under a feature or delete it");

        using TestRepo untested = Repo(SnapshotEntry);
        untested.Write("spec/fixtures/PARSE/cli-spec-snapshot/README.md", "# intent\n");
        untested.Write("spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json", "{}\n");

        ToolRun atG1 = untested.Run("validate", "--gate", "G1");

        atG1.ExitCode.ShouldBe(1);
        atG1.Findings.ShouldContain(
            "REG005: spec/fixtures/PARSE/cli-spec-snapshot/ has no expected.ir.json and is not referenced by any "
            + "test under tests/ — gate G1 requires an executable expectation");
    }

    private static TestRepo Repo(string yaml)
    {
        var repo = TestRepo.WithRegistry(yaml);
        repo.Write("spec/gate.current", "none\n");
        repo.Write("docs/FS/FS-10-cli.md", FsModule);
        return repo;
    }
}
