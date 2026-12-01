using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>harness intake --staging</c> — FS-13 §1.5 over the operator staging tree of the
/// amendment of 2026-10-07.
/// </summary>
/// <remarks>
/// <para>The operator's own staging folder does not exist yet (verified 2026-10-20), so the sweep is
/// built against a configurable path and exercised here on synthetic trees. That is also why the
/// <c>NOTES.md</c> grammar is FS-13 <c>OPEN-14</c> rather than a settled contract: the amendment
/// states the four facts a note carries and not how it spells them, and the first real file decides
/// whether the reader moves to meet it.</para>
/// <para>The path is a command-line option and not a pin in <c>spec/harness-config.yaml</c>: that
/// file holds repo-relative paths and pins a run may not choose for itself, and a machine-specific
/// desktop directory is neither.</para>
/// </remarks>
public sealed class StagingSweepTests
{
    /// <summary>A committed file every checkout has, standing in for the operator's own record.</summary>
    private const string EvidenceOnRecord = "legal/permissions/README.md";

    [Fact]
    public void A_publishable_file_with_evidence_on_record_is_a_public_candidate()
    {
        using TestCorpus corpus = Staged(
            publishable: "yes",
            permissionRef: EvidenceOnRecord,
            workbook: HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Sweep("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("admit quarterly-invoice-fr.xlsx");

        string report = corpus.Report();
        report.ShouldContain("\"mode\": \"staging\"");
        report.ShouldContain("\"tier\": \"public-candidate\"");
        report.ShouldContain("\"locale\": \"fr-FR\"");
        report.ShouldContain("\"sizeClass\": \"S\"");

        // No id: ids are allocated by the operator, and nothing here may invent one.
        report.ShouldContain("\"id\": null");

        // No sidecar to validate yet, and no oracle to owe: both belong to the corpus tree.
        report.ShouldContain("\"sidecarsValidate\": null");
        report.ShouldContain("\"oracleQueue\": []");
    }

    [Fact]
    public void A_file_the_operator_may_not_publish_is_parked_as_a_confidential_hold()
    {
        using TestCorpus corpus = Staged(
            publishable: "no",
            permissionRef: EvidenceOnRecord,
            workbook: HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Sweep("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("refuse quarterly-invoice-fr.xlsx");

        // The reason the row carries moved with RE-1274 and the outcome did not. It used to be "M1
        // onboards none until FS-13 OPEN-5's storage hardening is signed off", which stopped being
        // true when OPEN-5 was signed off for the workstation; the hold itself stands on every
        // machine, because a sweep allocates no id and moves no bytes whatever store exists.
        run.Stdout.ShouldContain("a sweep allocates no id and moves no bytes");
        corpus.Report().ShouldContain("\"tier\": \"confidential-hold\"");
    }

    [Fact]
    public void A_hold_is_still_screened()
    {
        // "Never admit a limit-tripper unannotated" is not a rule about the public tier only, and a
        // hostile file is worth knowing about whichever tier it was headed for.
        using TestCorpus corpus = Staged(
            publishable: "no",
            permissionRef: EvidenceOnRecord,
            workbook: HostileFileFactory.Build(HostileFileFactory.RatioBomb));

        ToolRun run = corpus.Sweep();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("reject quarterly-invoice-fr.xlsx");
        run.Stdout.ShouldContain("W8004");
    }

    [Fact]
    public void A_file_the_notes_say_nothing_about_is_refused()
    {
        using var corpus = new TestCorpus();
        corpus.Stage("undocumented.xlsx", HostileFileFactory.BuildBenign());
        corpus.StageNotes("Nothing triaged yet.\n\n## other.xlsx\norigin: x\npermissionRef: "
            + EvidenceOnRecord + "\npublishable: yes\nlocale: en-GB\n");

        ToolRun run = corpus.Sweep();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("refuse undocumented.xlsx");
        run.Stdout.ShouldContain("NOTES.md says nothing about it");

        // And the other direction: a note whose file is not there is reported rather than ignored,
        // because the usual cause is a rename and a renamed file silently loses its triage.
        run.Stdout.ShouldContain("refuse other.xlsx");
        run.Stdout.ShouldContain("which is not in the staging tree");
    }

    [Fact]
    public void A_permission_record_that_is_not_on_file_refuses_the_candidate()
    {
        using TestCorpus corpus = Staged(
            publishable: "yes",
            permissionRef: "legal/permissions/2099-01-nobody.md",
            workbook: HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Sweep();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("refuse quarterly-invoice-fr.xlsx");
        run.Stdout.ShouldContain("the operator writes that record before the file can be taken in");
    }

    [Fact]
    public void A_permission_reference_outside_the_repo_refuses_the_candidate()
    {
        using TestCorpus corpus = Staged(
            publishable: "yes",
            permissionRef: "C:/Windows/win.ini",
            workbook: HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Sweep();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("is not a repo-relative path inside the repo");
    }

    [Fact]
    public void Reference_pdfs_are_set_aside_and_never_screened()
    {
        // FS-13 §2.2 and §2.3 pin an oracle baseline to a recorded Excel build and an oracle.json
        // sidecar. A PDF somebody exported by hand has neither, so it is human context and can never
        // be stored or scored as one — scoring against anything else is HRN003.
        using TestCorpus corpus = Staged(
            publishable: "yes",
            permissionRef: EvidenceOnRecord,
            workbook: HostileFileFactory.BuildBenign());
        corpus.Stage("quarterly-invoice-fr.reference.pdf", Encoding.UTF8.GetBytes("%PDF-1.7 not an oracle"));
        corpus.Stage("scratch.txt", Encoding.UTF8.GetBytes("operator's own notes"));

        ToolRun run = corpus.Sweep("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("1 candidate screened");

        string report = corpus.Report();
        report.ShouldContain("\"quarterly-invoice-fr.reference.pdf\"");
        report.ShouldContain("\"scratch.txt\"");
        report.ShouldContain("\"candidates\": 1");
    }

    [Fact]
    public void A_staging_tree_that_is_not_there_is_an_infrastructure_error()
    {
        using var corpus = new TestCorpus();

        ToolRun run = corpus.Sweep();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no staging tree at ");
        run.Stdout.ShouldBeEmpty();
    }

    [Fact]
    public void A_staging_tree_with_no_notes_is_an_infrastructure_error()
    {
        using var corpus = new TestCorpus();
        corpus.Stage("something.xlsx", HostileFileFactory.BuildBenign());

        ToolRun run = corpus.Sweep();

        // 2 and not 1: the triage is the input, and without it nothing there has been judged at all.
        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("NOTES.md is missing from the staging tree");
    }

    [Theory]
    [InlineData(
        "origin: x\npermissionRef: y\npublishable: yes\nlocale: en-GB\npublishible: yes",
        "'publishible' is not one of")]
    [InlineData(
        "origin: x\npermissionRef: y\npublishable: perhaps\nlocale: en-GB",
        "declares publishable 'perhaps', not yes or no")]
    [InlineData("origin: x\npermissionRef: y\npublishable: yes", "declares no 'locale'")]
    [InlineData("origin: x\npublishable: yes\nlocale: en-GB", "declares no 'permissionRef'")]
    [InlineData(
        "origin: x\norigin: y\npermissionRef: y\npublishable: yes\nlocale: en-GB",
        "'origin' is given twice")]
    public void The_note_shape_is_closed(string block, string expected)
    {
        StagingNotes.Result notes = StagingNotes.Read("## a.xlsx\n" + block + "\n");

        notes.Notes.ShouldBeNull();
        notes.Findings.ShouldContain(finding => finding.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void A_wrapped_sentence_inside_a_block_is_a_finding_and_not_a_continuation()
    {
        // A reader that guessed at continuations would silently swallow a mistyped key — and the key
        // most worth mistyping is the one that decides the tier.
        StagingNotes.Result notes = StagingNotes.Read(
            "## a.xlsx\norigin: x\npermissionRef: y\npublishable: yes\nlocale: en-GB\n"
                + "visual: data bars on column G\nand negative currency in red\n");

        notes.Notes.ShouldBeNull();
        notes.Findings.ShouldContain(finding =>
            finding.Contains("is not 'key: value'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_second_block_for_one_file_is_a_finding()
    {
        StagingNotes.Result notes = StagingNotes.Read(
            "## a.xlsx\norigin: x\npermissionRef: y\npublishable: yes\nlocale: en-GB\n"
                + "## a.xlsx\norigin: z\npermissionRef: y\npublishable: no\nlocale: en-GB\n");

        notes.Notes.ShouldBeNull();
        notes.Findings.ShouldContain(finding =>
            finding.Contains("has a second block", StringComparison.Ordinal));
    }

    [Fact]
    public void Preamble_before_the_first_block_is_prose_and_not_a_finding()
    {
        StagingNotes.Result notes = StagingNotes.Read(
            "Files pulled off the old invoicing box, 2026-08.\n\nSome of these are drafts.\n\n"
                + "## a.xlsx\norigin: x\npermissionRef: y\npublishable: yes\nlocale: en-GB\n"
                + "visual: data bars on column G\n");

        notes.Findings.ShouldBeEmpty();
        notes.Notes.ShouldNotBeNull();
        StagingNote note = notes.Notes.ShouldHaveSingleItem();
        note.File.ShouldBe("a.xlsx");
        note.Publishable.ShouldBeTrue();
        note.Visual.ShouldBe("data bars on column G");
    }

    [Fact]
    public void A_notes_file_with_no_block_at_all_is_a_finding()
    {
        StagingNotes.Result notes = StagingNotes.Read("Nothing triaged yet.\n");

        notes.Notes.ShouldBeNull();
        notes.Findings.ShouldContain(finding =>
            finding.Contains("holds no '## <file>' block", StringComparison.Ordinal));
    }

    [Fact]
    public void The_sweep_reads_the_same_bytes_it_was_given()
    {
        using TestCorpus corpus = Staged(
            publishable: "yes",
            permissionRef: EvidenceOnRecord,
            workbook: HostileFileFactory.BuildBenign());
        byte[] before = File.ReadAllBytes(Path.Combine(corpus.StagingRoot, "quarterly-invoice-fr.xlsx"));

        corpus.Sweep("--report", corpus.ReportPath).ExitCode.ShouldBe(Program.ExitPass);

        // Step 3: strip nothing. The sweep triages and screens; it never edits, never copies and
        // never moves a file.
        File.ReadAllBytes(Path.Combine(corpus.StagingRoot, "quarterly-invoice-fr.xlsx")).ShouldBe(before);
        corpus.Report().ShouldContain(
            "\"sha256\": \"" + TestCorpus.Hash(before) + "\"");
    }

    [Fact]
    public void Files_are_matched_ordinally_so_one_tree_gets_one_verdict_on_both_platforms()
    {
        // Windows would match a differently-cased name and Linux would not
        // (docs/DEVELOPMENT.md §6 checklist row 2). Ordinal here means the file is un-triaged on
        // both, which is a verdict an operator can act on.
        using var corpus = new TestCorpus();
        corpus.Stage("Quarterly.xlsx", HostileFileFactory.BuildBenign());
        corpus.StageNotes(
            "## quarterly.xlsx\norigin: x\npermissionRef: " + EvidenceOnRecord
                + "\npublishable: yes\nlocale: en-GB\n");

        ToolRun run = corpus.Sweep("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("refuse Quarterly.xlsx");
        run.Stdout.ShouldContain("NOTES.md says nothing about it");

        // Both halves of the mismatch, and the count: the staged file is un-triaged *and* the note
        // names a file that is not in the tree. Asserting only the first row passes on either
        // comparison rule, which is how a host-dependent match hid behind this test's own name — on a
        // case-insensitive filesystem the second row was simply absent, and the report another gate
        // consumes said "candidates": 1 on Windows and 2 on Linux for one tree.
        run.Stdout.ShouldContain("refuse quarterly.xlsx");
        run.Stdout.ShouldContain("which is not in the staging tree");
        run.Stdout.ShouldContain("2 candidates screened against FS-13 §1.5 — 0 admitted, 2 refused");
        corpus.Report().ShouldContain("\"candidates\": 2");
        corpus.Report().ShouldContain("\"refused\": 2");
    }

    [Fact]
    public void A_workbook_in_a_subdirectory_is_named_with_forward_slashes_on_both_platforms()
    {
        // An operator's staging folder is a folder, so it has folders in it — and Path.GetRelativePath
        // answers with the host's separator. The sweep normalises to '/' before anything compares,
        // reports or writes a name, so one staging tree does not become '2026-Q1\quarterly.xlsx' here
        // and '2026-Q1/quarterly.xlsx' on the Linux leg (docs/DEVELOPMENT.md §6 checklist row 2).
        // Both ends of that normalisation matter: the note lookup is keyed on the same string, so a
        // host that spelled it the other way would un-triage every nested file it holds.
        using var corpus = new TestCorpus();
        corpus.Stage("2026-Q1/quarterly.xlsx", HostileFileFactory.BuildBenign());
        corpus.StageNotes(
            "## 2026-Q1/quarterly.xlsx\norigin: the operator's own copy\npermissionRef: "
                + EvidenceOnRecord + "\npublishable: yes\nlocale: en-GB\n");

        ToolRun run = corpus.Sweep("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("admit 2026-Q1/quarterly.xlsx");
        run.Stdout.ShouldContain("1 candidate screened against FS-13 §1.5 — 1 admitted");

        string report = corpus.Report();
        report.ShouldContain("\"candidate\": \"2026-Q1/quarterly.xlsx\"");

        // A separator that reached the artefact would be escaped, so this is what the Windows
        // spelling looks like in the document another gate reads.
        report.ShouldNotContain("""2026-Q1\\quarterly.xlsx""");
    }

    [Fact]
    public void A_note_heading_spelled_with_a_backslash_names_no_staged_file()
    {
        // The counterpart: the sweep normalises the tree's names and does not normalise the notes'.
        // A heading written the Windows way therefore matches nothing — on Windows too, which is the
        // point. The NOTES.md grammar is one grammar (FS-13 OPEN-14, docs/CORPUS-INTAKE.md §4)
        // rather than whichever one the operator's machine happens to speak, and a heading that
        // matched here and not on the Linux leg would give one tree two reports again.
        using var corpus = new TestCorpus();
        corpus.Stage("2026-Q1/quarterly.xlsx", HostileFileFactory.BuildBenign());
        corpus.StageNotes(
            """## 2026-Q1\quarterly.xlsx""" + "\norigin: the operator's own copy\npermissionRef: "
                + EvidenceOnRecord + "\npublishable: yes\nlocale: en-GB\n");

        ToolRun run = corpus.Sweep("--report", corpus.ReportPath);

        // Both rows and the count, not just the first: a run that reported only the un-triaged file
        // would read the same under either matching rule, which is how the host-dependent match hid
        // behind a passing test once already.
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("refuse 2026-Q1/quarterly.xlsx");
        run.Stdout.ShouldContain("NOTES.md says nothing about it");
        run.Stdout.ShouldContain("which is not in the staging tree");
        run.Stdout.ShouldContain("2 candidates screened against FS-13 §1.5 — 0 admitted, 2 refused");
        corpus.Report().ShouldContain("\"candidates\": 2");
    }

    [Fact]
    public void A_run_given_both_roots_says_which_one_it_did_not_read()
    {
        // --corpus is global and --staging chooses the other input shape entirely, so a line carrying
        // both has a root that is never read. The operator who passes both is the one who thinks
        // intake screens the corpus as well, and silence is what leaves them thinking it.
        using TestCorpus corpus = Staged(
            publishable: "yes",
            permissionRef: EvidenceOnRecord,
            workbook: HostileFileFactory.BuildBenign());

        ToolRun run = TestCorpus.Run(
            "intake",
            "--staging",
            corpus.StagingRoot,
            "--corpus",
            corpus.Root,
            "--repo-root",
            TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldContain("--corpus root is not read on this run");
        run.Stdout.ShouldContain("admit quarterly-invoice-fr.xlsx");
    }

    [Fact]
    public void The_notes_grammar_is_the_one_docs_corpus_intake_writes_down()
    {
        // FS-13 OPEN-14 does not state the grammar: it delegates it to docs/CORPUS-INTAKE.md §4,
        // which makes that document the contract and StagingNotes one side of it. A contract only one
        // side of which is checked has a side that drifts — the reason HrnTableTests reads the FS's
        // own table — and this shape is closed, so the two sides have to be the same list. A key the
        // reader accepts and the document does not name is a key no operator would ever type; a key
        // the document names and the reader does not is a finding on a block written exactly as
        // documented.
        string[] documented = DocumentedKeys();

        documented.ShouldBe(
            StagingNotes.Keys,
            ignoreOrder: false,
            customMessage: "§4's example block is the grammar an operator copies, and "
                + "StagingNotes.Keys is what the reader accepts, in the order the documentation "
                + "writes them.");
    }

    [Fact]
    public void Section_four_states_the_two_name_matching_rules_the_reader_implements()
    {
        // Neither rule is inferable from the example block, both decide whether a file is triaged at
        // all, and the reader implements each deliberately rather than normalising its way out of it
        // — so an operator who has only the document has to be told. The behaviour is pinned by the
        // two tests above; this is the half that reaches the person writing NOTES.md, and §4 is where
        // FS-13's OPEN-14 row says it lives.
        string section = SectionFour();

        section.Contains("ordinally", StringComparison.Ordinal).ShouldBeTrue(
            "§4 no longer states that names are matched ordinally, which is what keeps one staging "
                + "tree to one verdict on Windows and on Linux alike.");
        section.Contains("forward-slashed", StringComparison.Ordinal).ShouldBeTrue(
            "§4 no longer states how a heading spells a nested file, and the backslash is the "
                + "spelling a Windows operator reaches for first.");
    }

    /// <summary>The keys of §4's example block, in document order, each once.</summary>
    private static string[] DocumentedKeys()
    {
        var keys = new List<string>();
        foreach (string line in FencedExample().Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                continue;
            }

            int colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            string key = line[..colon].Trim();
            if (!keys.Contains(key, StringComparer.Ordinal))
            {
                keys.Add(key);
            }
        }

        // Self-check: a fence that moved would otherwise hand the assertion an empty list.
        keys.Count.ShouldBeGreaterThan(0, "no 'key: value' line in §4's example block");
        return [.. keys];
    }

    /// <summary>The first fenced block of §4 — the <c>NOTES.md</c> an operator copies.</summary>
    private static string FencedExample()
    {
        string[] lines = SectionFour().Split('\n');

        int open = Array.FindIndex(lines, line => line.StartsWith("```", StringComparison.Ordinal));
        open.ShouldBeGreaterThan(-1, "§4 has no fenced example block");

        int close = Array.FindIndex(lines, open + 1, line => line.StartsWith("```", StringComparison.Ordinal));
        close.ShouldBeGreaterThan(open, "§4's fenced example block is never closed");

        return string.Join('\n', lines[(open + 1)..close]);
    }

    /// <summary>The text of <c>docs/CORPUS-INTAKE.md</c> §4, up to the next top-level heading.</summary>
    private static string SectionFour()
    {
        string[] lines = File
            .ReadAllText(Path.Combine(TestCorpus.RepoRoot, "docs", "CORPUS-INTAKE.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith("## 4. ", StringComparison.Ordinal));
        start.ShouldBeGreaterThan(-1, "docs/CORPUS-INTAKE.md has no '## 4. ' heading");

        // "### " subheadings stay inside the section: only another "## " ends it — and only outside a
        // fence, because §4's example block is a NOTES.md, whose blocks open with '## <file>'. A scan
        // that did not track the fence would end the section three lines into the grammar it
        // documents, and every assertion over it would then be about the heading alone.
        bool fenced = false;
        int end = lines.Length;
        for (int index = start + 1; index < lines.Length; index++)
        {
            if (lines[index].StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
                continue;
            }

            if (!fenced && lines[index].StartsWith("## ", StringComparison.Ordinal))
            {
                end = index;
                break;
            }
        }

        return string.Join('\n', lines[start..end]);
    }

    /// <summary>A staging tree holding one triaged workbook.</summary>
    private static TestCorpus Staged(string publishable, string permissionRef, byte[] workbook)
    {
        var corpus = new TestCorpus();
        corpus.Stage("quarterly-invoice-fr.xlsx", workbook);
        corpus.StageNotes(string.Create(
            CultureInfo.InvariantCulture,
            $"""
            Files pulled off the old invoicing box.

            ## quarterly-invoice-fr.xlsx
            origin: the operator's own copy
            permissionRef: {permissionRef}
            publishable: {publishable}
            locale: fr-FR
            visual: three sheets, fr-FR grouping with NBSP, data bars on column G

            """));

        return corpus;
    }
}
