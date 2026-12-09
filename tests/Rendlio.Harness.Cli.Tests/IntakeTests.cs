namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>harness intake</c> over a corpus tree — FS-13 §1.5's five steps.
/// </summary>
/// <remarks>
/// <para>The hostile inputs are <em>bytes</em> from <c>Rendlio.Harness.HostileFileFactory</c>, built
/// into a temp tree, and not new <c>spec/fixtures/SEC/</c> fixtures. A SEC fixture is an FS-12
/// §Fixtures row, a <c>spec/excel-verdicts.json</c> row and a README — the FS-12 front's to author —
/// and what these tests need is a file that trips a named guard, which the factory already produces.
/// </para>
/// <para>The screen is the engine's own guarded parse, so a test that asserted "hostile input is
/// refused" without naming the code would pass on any refusal at all, including a broken temp file.
/// Every rejection here is pinned to the warning code FS-12 gives that threat.</para>
/// </remarks>
public sealed class IntakeTests
{
    /// <summary>A committed file every checkout has, standing in for a permission document.</summary>
    /// <remarks>
    /// Rule 4 and §1.5 step 1 ask one mechanical question — does the document the sidecar names
    /// exist inside the repo — so what these tests need is a path that resolves. Using the tree's own
    /// README keeps the assertion about the check rather than about a fixture nobody would recognise
    /// as evidence.
    /// </remarks>
    private const string EvidenceOnRecord = "legal/permissions/README.md";

    private const string EvidenceMissing = "legal/permissions/2099-01-nobody.pdf";

    [Fact]
    public void A_clean_entry_is_admitted()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("admit public/PUB-0001");
        run.Stdout.ShouldContain("guarded parse clean over");
        run.Stdout.ShouldContain("1 candidate screened against FS-13 §1.5 — 1 admitted, 0 refused, 0 rejected");
    }

    [Fact]
    public void A_macro_enabled_entry_is_screened_and_admitted()
    {
        // The first real intake batch (RE-663) carried 14 .xlsm candidates. FS-13 §2.2 rule 2 names
        // workbook.xlsm and the §Scope table has .xlsm in scope, so the screen has to open the
        // spelling that is there rather than the one §1.2's layout block happens to illustrate.
        byte[] workbook = HostileFileFactory.BuildBenign();
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(workbook)),
            workbook,
            CorpusScanner.MacroWorkbookFileName);

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("admit public/PUB-0001");
        run.Stdout.ShouldContain("guarded parse clean over");
    }

    [Fact]
    public void An_entry_holding_both_workbook_spellings_is_refused_before_the_screen()
    {
        // There is no one file to screen, so step 2 never runs and the row says so. Step 4 reports
        // the same entry against §1.2, which is where the tree-level verdict belongs.
        byte[] workbook = HostileFileFactory.BuildBenign();
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(workbook)),
            workbook);
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            sidecar: null,
            workbook,
            CorpusScanner.MacroWorkbookFileName);

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("holds both workbook.xlsx / workbook.xlsm");
        run.Stdout.ShouldContain("0 admitted");
    }

    [Fact]
    public void An_entry_whose_workbook_is_not_there_is_refused_with_step_two_s_own_reason()
    {
        // The other half of the state LocateWorkbook reports, and the half that reaches step 4 as
        // well: validate raises HRN005 under OPEN-9 on stderr, and the intake row on stdout says why
        // the screen never ran. The two consequence clauses are deliberately different — the screen
        // cannot truthfully cite sha256 verification as its reason — so the full clause is asserted
        // rather than the prefix the two messages share, which would pass on either one.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(HostileFileFactory.BuildBenign())),
            workbook: null);

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain(
            "refuse public/PUB-0001 — neither workbook.xlsx / workbook.xlsm is there,"
                + " so there is nothing to take in");
        run.Stdout.ShouldContain("0 admitted");
        run.Codes.ShouldContain("HRN005");
        run.Stderr.ShouldContain("so the recorded sha256 cannot be verified");
    }

    [Fact]
    public void A_file_with_no_permission_evidence_is_refused()
    {
        using var corpus = new TestCorpus();
        byte[] workbook = HostileFileFactory.BuildBenign();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            Contributed("PUB-0001", TestCorpus.Hash(workbook), EvidenceMissing),
            workbook);

        ToolRun run = corpus.Intake();

        // Exit 1 and not 2: the corpus was screened and a gate over it said no.
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("refuse public/PUB-0001");
        run.Stdout.ShouldContain("names no file under the repo root: no evidence, no intake");
    }

    [Fact]
    public void Permission_evidence_that_is_on_record_admits_a_contributed_file()
    {
        // The other arm of the test above. Without it, "refused" would be satisfied by an intake that
        // refuses every contributed file for any reason at all.
        using var corpus = new TestCorpus();
        byte[] workbook = HostileFileFactory.BuildBenign();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            Contributed("PUB-0001", TestCorpus.Hash(workbook), EvidenceOnRecord),
            workbook);

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("admit public/PUB-0001");
        run.Stdout.ShouldContain("evidence on record at " + EvidenceOnRecord);
    }

    [Fact]
    public void A_permission_reference_that_climbs_out_of_the_repo_is_refused()
    {
        // FS-13 OPEN-11, from the intake side: unconstrained, the rule is satisfied by any file on
        // the machine running the gate, and the evidence never has to be committed at all.
        using var corpus = new TestCorpus();
        byte[] workbook = HostileFileFactory.BuildBenign();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            Contributed("PUB-0001", TestCorpus.Hash(workbook), "../../../../etc/hostname"),
            workbook);

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("is not a repo-relative path inside the repo");
    }

    [Fact]
    public void A_limit_tripping_input_is_rejected_and_carries_the_sec_fixture_recommendation()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.Build(HostileFileFactory.RatioBomb));

        ToolRun run = corpus.Intake("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("reject public/PUB-0001");

        // W8004 by name: FS-12's compression-ratio cap is the guard this fixture is built for, and a
        // rejection under any other code would mean the file was refused for the wrong reason.
        run.Stdout.ShouldContain("W8004");

        string report = corpus.Report();
        report.ShouldContain("\"code\": \"W8004\"");
        report.ShouldContain("candidate spec/fixtures/SEC/ limits fixture");
        report.ShouldContain("Never admitted unannotated");
    }

    [Fact]
    public void A_structurally_hostile_input_is_rejected_under_its_own_code()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.Build(HostileFileFactory.ZipSlip));

        ToolRun run = corpus.Intake("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("reject public/PUB-0001");
        run.Stdout.ShouldContain("W8005");

        // Structural hostility is not a limits-fixture candidate: a traversal name is refused
        // outright, and offering it to the FS-12 front would be offering to keep it.
        corpus.Report().ShouldContain("\"recommendation\": null");
    }

    [Fact]
    public void A_rejection_line_carries_its_code_once()
    {
        // GuardFault.Format puts "{code}: " in front of every message it builds, and the summary
        // line writes the code itself — so a naive join reads "W8005: W8005: Invalid OPC part name".
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.Build(HostileFileFactory.ZipSlip));

        ToolRun run = corpus.Intake();

        string line = run.Stdout.Split('\n').Single(candidate =>
            candidate.StartsWith("reject ", StringComparison.Ordinal));

        line.Split("W8005", StringSplitOptions.None).Length.ShouldBe(
            2,
            "the code belongs in exactly one place on the line: " + line);
        line.ShouldContain("Invalid OPC part name");
    }

    [Fact]
    public void A_dtd_in_a_part_is_found_by_the_screen_rather_than_by_the_container_walk()
    {
        // The billion-laughs payload is in a part, not in the archive around it, so a screen that
        // stopped at the central directory would admit it. W8009 is what proves the XML half of the
        // guarded parse ran.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.Build(HostileFileFactory.BillionLaughs));

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("reject public/PUB-0001");
        run.Stdout.ShouldContain("W8009");
    }

    [Fact]
    public void Bytes_that_are_not_a_container_at_all_are_rejected()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.Build(HostileFileFactory.NotAZip));

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("reject public/PUB-0001");
        run.Stdout.ShouldContain("W1001");
    }

    [Fact]
    public void A_part_that_is_not_well_formed_xml_is_rejected_and_the_rejection_names_the_part()
    {
        // FS-13 OPEN-13's documented fallback, both halves of it. A sound container holding one part
        // no parser can read trips no limit and is not structurally hostile either, so neither of
        // step 2's two outcomes covers it — and the FS row says the rejection names the part and
        // carries no warning code. The name is the whole of what an operator can act on:
        // XmlException.Message is a line and a position, and a corpus workbook has tens of parts.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry(
            "PUB-0001",
            HostileFileFactory.BuildWithSheet("<worksheet><sheetData>"));

        ToolRun run = corpus.Intake("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("reject public/PUB-0001");
        run.Stdout.ShouldContain("part 'xl/worksheets/sheet1.xml' is not well-formed XML");
        run.Stdout.ShouldContain("FS-13 OPEN-13");

        // No engine warning code and no SEC-fixture recommendation: no guard fired here, the reader
        // simply ran out of document, and a file no parser can read is not a limits candidate.
        string report = corpus.Report();
        report.ShouldContain("\"code\": null");
        report.ShouldContain("\"recommendation\": null");
    }

    [Fact]
    public void A_tree_that_does_not_validate_admits_nothing_from_it()
    {
        // Step 4 is a verdict about the tree, not about an entry: ids are unique across both tiers,
        // so no entry can be validated alone. A sound file beside a broken one is still held.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.BuildBenign());
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0002",
            TestCorpus.ValidSidecar("PUB-0002", new string('0', 64)),
            HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Intake("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("refuse public/PUB-0001");
        run.Stdout.ShouldContain("run harness validate");
        run.Stdout.ShouldContain("0 admitted");
        run.Codes.ShouldContain("HRN005");
        corpus.Report().ShouldContain("\"sidecarsValidate\": false");
    }

    [Fact]
    public void A_sidecar_that_is_not_there_is_reported_once_and_not_by_the_screen_and_step_four_both()
    {
        // The screen has to read the sidecar for the entry's own row, and step 4 validates the whole
        // tree; one missing meta.yaml is found by both, in the same words. stderr is where a consumer
        // counts HRN codes, so the same line twice is an occurrence that never happened.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            sidecar: null,
            HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN005");
        run.StderrLines
            .Count(line => line.Contains("meta.yaml is missing", StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void Every_admitted_id_with_no_baseline_is_queued_and_named_by_HRN002()
    {
        // An admitted id with no oracle under the pinned build is queued, and — since RE-1143
        // registered the rig and FS-13 §2.3's pin became real — the queueing is also announced,
        // because HRN002's message names the build a baseline is missing UNDER and there is now one
        // to name. While the pin was null the queue was identical and the diagnostic was withheld,
        // rather than rendered with an invented build token no rig had produced.
        //
        // The id is deliberately ABOVE the corpus of record's range. TestCorpus isolates the corpus
        // and not the repo root, so `paths.oracle` resolves to the real `oracle/` tree — which is
        // git-ignored and empty on CI and on a fresh checkout, and holds a baseline per corpus id on
        // any machine that has run an export. This test asserts an oracle is ABSENT, so with a
        // real id it passed on one of those machines and failed on the other, and it failed for the
        // first time on 2026-12-04 when RE-1155 exported the whole public mirror. Four digits is
        // what `CorpusValidator.IsWellFormedId` requires; 9002 is what no entry has, which is the
        // same throwaway convention `docs/ops/oracle-rig.md` §7.4 uses and for the same reason.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-9002", HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Intake("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("1 queued for oracle export");
        run.Codes.ShouldContain("HRN002");
        corpus.Report().ShouldContain("\"oracleQueue\": [\n    \"PUB-9002\"\n  ]");
    }

    [Fact]
    public void An_empty_tree_is_an_infrastructure_error_rather_than_a_pass()
    {
        using var corpus = new TestCorpus();

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("holds no candidate, so nothing was screened");
        run.Stdout.ShouldBeEmpty("a run that screened nothing must not write a verdict");
    }

    [Fact]
    public void No_report_is_written_unless_one_is_asked_for()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.BuildBenign());

        corpus.Intake().ExitCode.ShouldBe(Program.ExitPass);

        File.Exists(corpus.ReportPath).ShouldBeFalse(
            "a verb that wrote files nobody asked for could not be run just to look at something.");
    }

    [Fact]
    public void The_report_is_the_same_bytes_on_a_second_run()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.BuildBenign());
        corpus.WriteValidPublicEntry("PUB-0002", HostileFileFactory.Build(HostileFileFactory.ZipSlip));

        corpus.Intake("--report", corpus.ReportPath);
        string first = corpus.Report();
        corpus.Intake("--report", corpus.ReportPath);
        string second = corpus.Report();

        // No timestamp anywhere in it, deliberately: this is what lets a reviewer diff one run's
        // summary against the next and see only what the corpus did.
        second.ShouldBe(first);
        first.ShouldNotContain("generatedAt");
        first.ShouldEndWith("}\n");
    }

    [Fact]
    public void Intake_authors_no_evidence_for_the_file_it_refused()
    {
        // "It NEVER authors evidence" is the one rule with no override, so it is asserted rather than
        // trusted: the document the sidecar named must still not exist after the run.
        using var corpus = new TestCorpus();
        byte[] workbook = HostileFileFactory.BuildBenign();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            Contributed("PUB-0001", TestCorpus.Hash(workbook), EvidenceMissing),
            workbook);

        corpus.Intake().ExitCode.ShouldBe(Program.ExitGateFailure);

        File.Exists(Path.Combine(
            TestCorpus.RepoRoot,
            EvidenceMissing.Replace('/', Path.DirectorySeparatorChar))).ShouldBeFalse();
    }

    [Fact]
    public void The_screened_bytes_are_the_bytes_that_were_there()
    {
        // Step 3 from the other side: nothing in the screen writes, so the hash the report records
        // has to be the hash of the file on disk after the run.
        using var corpus = new TestCorpus();
        byte[] workbook = HostileFileFactory.BuildBenign();
        corpus.WriteValidPublicEntry("PUB-0001", workbook);

        corpus.Intake("--report", corpus.ReportPath).ExitCode.ShouldBe(Program.ExitPass);

        corpus.Report().ShouldContain("\"sha256\": \"" + TestCorpus.Hash(workbook) + "\"");
        File.ReadAllBytes(Path.Combine(corpus.Root, "public", "PUB-0001", "workbook.xlsx"))
            .ShouldBe(workbook);
    }

    /// <summary>A sidecar whose provenance is <c>contributed</c>, so §1.3 rule 4 applies to it.</summary>
    private static string Contributed(string id, string sha256, string permissionRef) =>
        $"""
        id: {id}
        title: quarterly-invoice-fr
        source:
          kind: contributed
          origin: authored for this test
          licence: written-permission
          permissionRef: {permissionRef}
        sha256: {sha256}
        sizeClass: S
        locale: fr-FR
        features:
          - F-NUM-locale
        smoke: false
        addedDate: 2026-03-14
        notes: null

        """;
}
