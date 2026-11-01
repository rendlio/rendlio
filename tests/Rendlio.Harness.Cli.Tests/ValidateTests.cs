using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>harness validate</c> against FS-13 §1.3's five rules and §1.4's size bands, one rule broken at
/// a time on a temporary corpus tree.
/// </summary>
/// <remarks>
/// Each case starts from a sidecar that satisfies everything and breaks exactly one field, so a
/// failure names the rule that moved. The clean case comes first and is the one that would otherwise
/// rot: a validator that rejected everything would pass every negative test here.
/// </remarks>
public sealed class ValidateTests
{
    private static readonly byte[] Workbook = Encoding.UTF8.GetBytes("synthetic workbook bytes");

    [Fact]
    public void A_valid_mini_corpus_passes()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        corpus.WriteValidPublicEntry("PUB-0002");

        ToolRun run = corpus.Validate();

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("2 corpus entries validated against FS-13 §1.3 rules 1-5.");
    }

    [Fact]
    public void A_valid_confidential_entry_passes_beside_a_public_one()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        corpus.Write(
            CorpusScanner.ConfidentialTierDirectory,
            "CNF-0001",
            Confidential("CNF-0001", TestCorpus.Hash(Workbook)),
            Workbook);

        ToolRun run = corpus.Validate();

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("2 corpus entries");
    }

    [Fact]
    public void An_empty_corpus_root_is_an_infrastructure_error_not_a_pass()
    {
        // A gate that passes on an empty tree is worse than no gate, because it writes a green line
        // saying so. Same rule tools/test-gate exists for.
        using var corpus = new TestCorpus();

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty();
        run.Stderr.ShouldContain("holds no public/<id>/ or confidential/<id>/ entry");
    }

    [Fact]
    public void A_corpus_root_that_does_not_exist_is_an_infrastructure_error()
    {
        ToolRun run = TestCorpus.Run(
            "validate",
            "--corpus",
            Path.Combine(Path.GetTempPath(), "rh-absent-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)),
            "--repo-root",
            TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no corpus at ");
    }

    [Fact]
    public void A_missing_sidecar_is_hrn005_and_fails_the_run()
    {
        using var corpus = new TestCorpus();
        corpus.Write(CorpusScanner.PublicTierDirectory, "PUB-0001", sidecar: null, Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("public/PUB-0001");
        run.Stderr.ShouldContain("meta.yaml is missing");
    }

    [Fact]
    public void An_unparseable_sidecar_yields_exactly_one_hrn005()
    {
        // Nothing after a parse failure can be read, so the entry is excluded and the rules are not
        // evaluated against a document that does not exist.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            "id: PUB-0001\ntitle: \"never closed\n",
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
    }

    [Theory]
    [InlineData("PUB-1", "does not match ^(PUB|CNF)-")]
    [InlineData("PUB-00001", "does not match ^(PUB|CNF)-")]
    [InlineData("PUB-000a", "does not match ^(PUB|CNF)-")]
    [InlineData("pub-0001", "does not match ^(PUB|CNF)-")]
    public void Rule_one_rejects_an_id_of_the_wrong_shape(string id, string expected)
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            id,
            TestCorpus.ValidSidecar(id, TestCorpus.Hash(Workbook)),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("rule 1: id '" + id + "' " + expected);
    }

    [Fact]
    public void Rule_one_rejects_a_confidential_prefix_in_the_public_tier()
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "CNF-0001",
            TestCorpus.ValidSidecar("CNF-0001", TestCorpus.Hash(Workbook)),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("does not carry the 'PUB' prefix of the public tier");
    }

    [Fact]
    public void Rule_one_rejects_an_id_that_disagrees_with_its_directory()
    {
        // FS-13 §1.1 makes the blob prefix the id, so the two are not independent facts: a sidecar
        // that disagrees is a sidecar about a different file.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0002", TestCorpus.Hash(Workbook)),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("does not match its directory 'PUB-0001'");
    }

    [Fact]
    public void Rule_one_rejects_an_id_claimed_twice_across_the_tiers()
    {
        // "Unique across both tiers" is the half a per-tier check would miss, and the redacted
        // confidential index of §1.2 exists so the accounting still works.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        corpus.Write(
            CorpusScanner.ConfidentialTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook)),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("is already claimed by public/PUB-0001");
    }

    [Fact]
    public void Rule_two_rejects_a_hash_that_does_not_match_the_bytes()
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Encoding.UTF8.GetBytes("other bytes"))),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("hashes to " + TestCorpus.Hash(Workbook));
    }

    [Fact]
    public void Rule_two_accepts_a_hash_recorded_in_upper_case()
    {
        // FS-13 writes its example hash in lower case but states no canonical case, so a sidecar
        // recording the right bytes in upper case is not a violation to invent.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook).ToUpperInvariant()),
            Workbook);

        ToolRun run = corpus.Validate();

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
    }

    [Theory]
    [InlineData("not-a-hash")]
    [InlineData("3f5a")]
    public void Rule_two_rejects_a_hash_that_is_not_sha256_hex(string recorded)
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", recorded),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("is not 64 hexadecimal characters");
    }

    [Fact]
    public void A_sidecar_with_no_workbook_fails_under_open_nine()
    {
        // FS-13 covers the mirror case and not this one; OPEN-9 records the choice. Rule 2 cannot be
        // evaluated without the bytes, and an entry that cannot be measured is not one that measured
        // clean.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook)),
            workbook: null);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("neither workbook.xlsx / workbook.xlsm is there");
        run.Stderr.ShouldContain("FS-13 OPEN-9");
    }

    [Fact]
    public void An_entry_whose_workbook_is_macro_enabled_validates()
    {
        // FS-13 §2.2 rule 2 names workbook.xlsm ("opened with macros force-disabled") and the §Scope
        // table has .xlsm in scope, so an entry may carry that spelling. Until RE-663 the scanner
        // knew one name and every macro-enabled entry took HRN005 for a workbook that was there.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook)),
            Workbook,
            CorpusScanner.MacroWorkbookFileName);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Codes.ShouldBeEmpty();
    }

    [Fact]
    public void An_entry_holding_both_workbook_spellings_fails_rule_two()
    {
        // One sha256 and one sizeClass cannot describe two files, and a run that picked one would
        // score bytes nobody chose. §1.2 gives an entry one workbook.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook)),
            Workbook);
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            sidecar: null,
            Workbook,
            CorpusScanner.MacroWorkbookFileName);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("holds both workbook.xlsx / workbook.xlsm");
    }

    [Fact]
    public void A_declared_size_class_that_disagrees_with_the_bytes_fails_under_open_ten()
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook), "XL"),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("sizeClass declares XL");
        run.Stderr.ShouldContain("which is S (FS-13 OPEN-10)");
    }

    [Fact]
    public void Rule_three_reports_an_unregistered_feature_tag_as_hrn006()
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar(
                "PUB-0001",
                TestCorpus.Hash(Workbook),
                "S",
                "F-NUM-locale",
                "F-LAY-invented"), // registry:ignore — deliberately absent from the registry
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN006"]);
        run.Stderr.ShouldContain(
            "HRN006: Feature tag F-LAY-invented in PUB-0001 not present in spec/features.yaml"); // registry:ignore
    }

    [Fact]
    public void Rule_four_requires_a_permission_reference_for_a_contributed_file()
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            Contributed("PUB-0001", TestCorpus.Hash(Workbook), permissionRef: null),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("rule 4: source.kind is contributed, which requires source.permissionRef");
    }

    [Fact]
    public void Rule_four_requires_the_referenced_document_to_exist_for_a_contributed_file()
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            Contributed("PUB-0001", TestCorpus.Hash(Workbook), "legal/permissions/2026-03-ACME.pdf"),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("names no file under the repo root");
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("docs/FS/FS-13-corpus-oracle-harness.md")]
    public void Rule_four_accepts_a_contributed_file_whose_evidence_is_committed(string permissionRef)
    {
        // Committed repo files stand in for the legal document — the check is that the path resolves
        // inside the repo, and no file is a better stand-in than one every checkout has. The nested
        // one is here so a containment check that was too strict would fail something, rather than
        // leaving `legal/permissions/<x>.pdf` unreachable for the first real contributed file.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            Contributed("PUB-0001", TestCorpus.Hash(Workbook), permissionRef),
            Workbook);

        ToolRun run = corpus.Validate();

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
    }

    [Theory]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("/etc/hostname")]
    [InlineData(@"\\server\share\2026-03-ACME.pdf")]
    [InlineData("../../../../../../../../../Windows/win.ini")]
    public void Rule_four_rejects_evidence_that_does_not_resolve_inside_the_repo(string permissionRef)
    {
        // FS-13 OPEN-11. Resolved by Path.Combine alone, a rooted reference comes back unchanged —
        // on Windows AND on Linux — so each of these named a file that exists on the box running the
        // gate and rule 4 passed with no permission evidence committed anywhere. Both readings of
        // "rooted" are rejected on both platforms, so the four cases give one verdict everywhere
        // rather than four that depend on the runner.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            Contributed("PUB-0001", TestCorpus.Hash(Workbook), permissionRef),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("is not a repo-relative path inside the repo");
        run.Stderr.ShouldContain("FS-13 OPEN-11");

        // Distinct from the "the path is fine, the file is not there" reason: the two send a reader
        // to different places, and only one of them is fixed by committing the document.
        run.Stderr.ShouldNotContain("names no file under the repo root");
    }

    [Fact]
    public void A_file_lying_directly_in_a_tier_is_named_rather_than_skipped()
    {
        // §1.2 gives a tier `<id>/` directories and nothing else. A workbook that arrived one level
        // too high is a corpus file nothing measures and nothing reports missing — the silent shrink
        // the scanner exists to prevent, in its other form.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        corpus.WriteTierFile(CorpusScanner.PublicTierDirectory, "stray.txt", "one level too high");

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("public/stray.txt");
        run.Stderr.ShouldContain("§1.2 lays a tier out as <id>/ directories");
        run.Stdout.ShouldBeEmpty();
    }

    [Fact]
    public void A_tier_holding_only_a_stray_file_says_what_was_there_before_saying_nothing_was_validated()
    {
        using var corpus = new TestCorpus();
        corpus.WriteTierFile(CorpusScanner.ConfidentialTierDirectory, "workbook.xlsx", "one level too high");

        ToolRun run = corpus.Validate();

        // Still 2: no entry was judged. But the diagnostic has to reach the log, or a run reports
        // "nothing was validated" about a tree that was not empty — and the operator goes looking
        // for a fetch that did not fail.
        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("confidential/workbook.xlsx");
        run.Stderr.ShouldContain("holds no public/<id>/ or confidential/<id>/ entry");
    }

    [Fact]
    public void Rule_four_asks_only_for_presence_on_a_confidential_file()
    {
        // §1.6 puts the confidential legal store in a container this process cannot see, so asserting
        // the document exists would be a check that passes by pretending.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.ConfidentialTierDirectory,
            "CNF-0001",
            Confidential("CNF-0001", TestCorpus.Hash(Workbook)),
            Workbook);

        ToolRun clean = corpus.Validate();
        clean.Stderr.ShouldBeEmpty();
        clean.ExitCode.ShouldBe(Program.ExitPass);

        corpus.Write(
            CorpusScanner.ConfidentialTierDirectory,
            "CNF-0001",
            Confidential("CNF-0001", TestCorpus.Hash(Workbook), permissionRef: null),
            Workbook);

        ToolRun missing = corpus.Validate();
        missing.ExitCode.ShouldBe(Program.ExitGateFailure);
        missing.Stderr.ShouldContain("naming the document in the confidential legal store");
    }

    [Fact]
    public void Rule_five_requires_a_url_and_an_approved_licence_for_a_public_licence_file()
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            PublicLicence("PUB-0001", TestCorpus.Hash(Workbook), url: null, licence: "GPL-3.0-only"),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("rule 5: source.kind is public-licence, which requires source.url");
        run.Stderr.ShouldContain("rule 5: source.licence 'GPL-3.0-only' is not on the approved");
    }

    [Theory]
    [InlineData("CC0-1.0")]
    [InlineData("CC-BY-4.0")]
    [InlineData("MIT")]
    [InlineData("Apache-2.0")]
    public void Rule_five_accepts_every_licence_on_the_approved_list(string licence)
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            PublicLicence("PUB-0001", TestCorpus.Hash(Workbook), "https://example.invalid/x.xlsx", licence),
            Workbook);

        ToolRun run = corpus.Validate();

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
    }

    [Fact]
    public void An_undeclared_sidecar_field_is_a_violation()
    {
        // `smokes: true` is a file that silently left the PR-time smoke set of §4.1.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook)) + "smokes: true\n",
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("'smokes' is not a field FS-13 §1.3 declares");
    }

    [Theory]
    [InlineData("id")]
    [InlineData("title")]
    [InlineData("source")]
    [InlineData("sha256")]
    [InlineData("sizeClass")]
    [InlineData("locale")]
    [InlineData("features")]
    [InlineData("smoke")]
    [InlineData("addedDate")]
    public void A_missing_required_field_is_a_violation(string field)
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            WithoutField(TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook)), field),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("required field '" + field + "' is missing");
    }

    [Fact]
    public void Notes_is_the_one_field_a_sidecar_may_omit()
    {
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            WithoutField(TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(Workbook)), "notes"),
            Workbook);

        ToolRun run = corpus.Validate();

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
    }

    [Fact]
    public void Every_violation_of_one_sidecar_is_reported_rather_than_the_first()
    {
        // §1.3: "all violations are errors". A reader fixing a corpus wants the whole list.
        using var corpus = new TestCorpus();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            PublicLicence("PUB-0001", TestCorpus.Hash(Workbook), url: null, licence: "GPL-3.0-only")
                .Replace("sizeClass: S", "sizeClass: L", StringComparison.Ordinal),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.Length.ShouldBe(3, run.Stderr);
    }

    [Fact]
    public void A_broken_entry_does_not_stop_the_others_being_reported()
    {
        using var corpus = new TestCorpus();
        corpus.Write(CorpusScanner.PublicTierDirectory, "PUB-0001", sidecar: null, Workbook);
        corpus.WriteValidPublicEntry("PUB-0002");
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0003",
            TestCorpus.ValidSidecar("PUB-0003", "not-a-hash"),
            Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005", "HRN005"]);
        run.Stderr.ShouldContain("public/PUB-0001");
        run.Stderr.ShouldContain("public/PUB-0003");
        run.Stderr.ShouldNotContain("public/PUB-0002");
    }

    /// <summary>
    /// The sidecar with one top-level field removed, including the indented block under it.
    /// </summary>
    /// <remarks>
    /// Dropping only the <c>field:</c> line would orphan the children of <c>source:</c> and
    /// <c>features:</c> — an indent under nothing, which YAML refuses to parse. The test would then
    /// pass on a parse error rather than on the missing-field reason it is about.
    /// </remarks>
    private static string WithoutField(string sidecar, string field)
    {
        string[] lines = sidecar.Split('\n');
        var kept = new List<string>(lines.Length);
        bool skipping = false;

        foreach (string line in lines)
        {
            if (skipping && (line.StartsWith(' ') || line.StartsWith('\t')))
            {
                continue;
            }

            skipping = line.StartsWith(field + ":", StringComparison.Ordinal);
            if (!skipping)
            {
                kept.Add(line);
            }
        }

        // Self-check: a field name that matched nothing would leave the sidecar valid and the test
        // asserting a diagnostic that cannot appear.
        kept.Count.ShouldBeLessThan(lines.Length, $"'{field}:' is not a line of the valid sidecar.");

        return string.Join("\n", kept);
    }

    private static string Contributed(string id, string sha256, string? permissionRef) =>
        Sidecar(
            id,
            sha256,
            "contributed",
            permissionRef is null ? null : "permissionRef: " + permissionRef,
            "licence: written-permission");

    private static string Confidential(string id, string sha256, string? permissionRef = "vault/2026-03-ACME.pdf") =>
        Sidecar(
            id,
            sha256,
            "confidential",
            permissionRef is null ? null : "permissionRef: " + permissionRef,
            "licence: written-permission");

    private static string PublicLicence(string id, string sha256, string? url, string? licence) =>
        Sidecar(
            id,
            sha256,
            "public-licence",
            url is null ? null : "url: " + url,
            licence is null ? null : "licence: " + licence);

    private static string Sidecar(string id, string sha256, string kind, params string?[] sourceLines) =>
        "id: " + id + "\n"
        + "title: quarterly-invoice-fr\n"
        + "source:\n"
        + "  kind: " + kind + "\n"
        + "  origin: authored for this test\n"
        + string.Concat(sourceLines.Where(line => line is not null).Select(line => "  " + line + "\n"))
        + "sha256: " + sha256 + "\n"
        + "sizeClass: S\n"
        + "locale: fr-FR\n"
        + "features:\n"
        + "  - F-NUM-locale\n"
        + "smoke: false\n"
        + "addedDate: 2026-03-14\n";
}
