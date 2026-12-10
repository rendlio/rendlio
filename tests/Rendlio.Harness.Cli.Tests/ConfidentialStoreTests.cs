using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §1.6's other mode: the machine that IS the registered confidential store, and what changes
/// there — and, just as much, what does not.
/// </summary>
/// <remarks>
/// <para><strong>Why the confidential arm lives in one class rather than a row inside each verb's
/// suite.</strong> The public-mode assertions for every one of these verbs already exist, in
/// <see cref="ConfidentialIsolationTests"/>, <see cref="OracleExportTests"/>,
/// <see cref="ScoreVerbTests"/>, <see cref="IntakeTests"/>, <see cref="StagingSweepTests"/>,
/// <see cref="CoverageTests"/> and <see cref="ExportBenchmarksVerbTests"/>, and they are the proof
/// that RE-1274 moved nothing for CI — so they are left alone and this class holds the other arm.
/// Each row below is named for the verb whose public-mode row it pairs with. The runner's two arms
/// are in <c>tests/Rendlio.Harness.OracleRunner.Tests</c>, which is the project that can reference
/// it.</para>
/// <para><strong>Both modes are drivable on either operating system, and no row depends on the
/// machine it runs on.</strong> <c>Program.Run</c> and <c>OracleRunner.Program.Run</c> take the
/// machine name; a run given none is public whatever box it is on, which is why the rest of this
/// suite is unaffected on the registered workstation itself. Confidential mode here is a name this
/// class invents and a store under <c>%TEMP%</c>, never the committed pin and never
/// <see cref="Environment.MachineName"/> — a suite that read the real machine would pass or fail
/// depending on whose desk it ran at.</para>
/// <para>Everything is driven with <strong>synthetic</strong> ids. There is no confidential corpus
/// to test against, and a suite that reached for a real one to prove the guard would be committing
/// the breach it asserts.</para>
/// </remarks>
public sealed class ConfidentialStoreTests
{
    /// <summary>The machine this class's configurations register. Not this one, ever.</summary>
    private const string RegisteredMachine = "SYNTHETIC-STORE-HOST";

    /// <summary>A machine name that is not the pin — the public-mode arm of every row below.</summary>
    private const string OtherMachine = "SYNTHETIC-OTHER-HOST";

    private const string StoreId = "CNF-0001";

    /// <summary>The committed pair whose halves stand in for a render and an oracle.</summary>
    private const string IdenticalPair = "harness-identical-pair";

    [Fact]
    public void The_committed_config_registers_the_rig_as_the_store()
    {
        // The pin itself, read through the real reader over the real file. Its three equalities are
        // ConfigTests'; this is the shape.
        HarnessConfigReader.Result loaded = HarnessConfigReader.Load(TestCorpus.RepoRoot);

        loaded.Findings.ShouldBeEmpty();
        ConfidentialRunnerPin pin = loaded.Config.ShouldNotBeNull().ConfidentialRunner.ShouldNotBeNull(
            "spec/harness-config.yaml no longer registers a confidential store, so FS-13 §1.6's "
                + "tier has nowhere to live and OPEN-5's sign-off has been undone.");

        pin.Machine.ShouldNotBeNullOrWhiteSpace();
        RepoLocator.LooksRooted(pin.Store).ShouldBeTrue(
            "the store lives outside every checkout (FS-13 §1.6), so it is named absolutely.");
    }

    [Fact]
    public void A_run_that_names_no_machine_is_public_whatever_machine_it_is_on()
    {
        // The property the rest of this suite rests on, asserted rather than assumed: on the
        // registered workstation itself, a test that names no machine still gets public mode, so
        // every public-mode assertion in this project is the same assertion on every box.
        using var corpus = new TestCorpus();
        WriteConfidentialEntry(corpus.Root, StoreId);

        ToolRun run = TestCorpus.Run("validate", "--corpus", corpus.Root, "--repo-root", TestCorpus.RepoRoot);

        run.Stderr.ShouldNotContain("confidential-runner mode");
    }

    [Fact]
    public void A_machine_that_is_not_the_pin_is_public_mode()
    {
        // A store is registered and holds an entry; this machine is not the one the block names, so
        // the run sees neither the store nor its entry, and the entry planted in the checkout is
        // refused exactly as it was before any store existed.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);
        WriteConfidentialEntry(repo.CorpusRoot, "CNF-0002");

        ToolRun run = repo.Run(OtherMachine, "intake");

        run.Stderr.ShouldNotContain("confidential-runner mode");
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN008");
        run.Stdout.ShouldBeEmpty("the whole verdict is checked before any of it is written.");
    }

    [Fact]
    public void The_registered_machine_says_so_on_stderr_before_it_does_anything()
    {
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);

        ToolRun run = repo.Run(RegisteredMachine, "validate");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldContain("confidential-runner mode");
        run.Stderr.ShouldContain(ConfidentialRunnerMode.RecordPath);
        run.Stderr.ShouldContain(repo.Store.Replace('\\', '/'));

        // stdout is the verdict; the notice is not part of it.
        run.Stdout.ShouldNotContain("confidential-runner mode");
    }

    [Fact]
    public void A_registered_machine_whose_store_is_missing_is_exit_2_and_never_a_public_run()
    {
        // FS-13 §1.6 has no fall-back here, and the reason is in the message: public mode is the
        // STRICTER of the two, so falling back would fail closed — and that is exactly why it must
        // not happen quietly, because the confidential tier would simply stop being there.
        using var repo = new StoreRepo(createStore: false);

        ToolRun run = repo.Run(RegisteredMachine, "validate");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("registers this machine");
        run.Stderr.ShouldContain("there is no store at");
        run.Stderr.ShouldContain(ConfidentialRunnerMode.RecordPath);
    }

    [Fact]
    public void A_store_pin_this_platform_cannot_resolve_is_a_config_error_too()
    {
        // An embedded NUL, which every platform's `Path.GetFullPath` refuses — so this row is the
        // same row on both. Unguarded it would leave `Resolve` as an `ArgumentException`, and the
        // run would end as a stack trace under exit 2: a config the operator can fix, reported as
        // though the harness had broken.
        ConfidentialRunnerMode.Resolution resolved = ConfidentialRunnerMode.Resolve(
            new ConfidentialRunnerPin(RegisteredMachine, "C:/rendlio\0store"),
            RegisteredMachine,
            "harness");

        resolved.Policy.ShouldBeNull("there is no store, so there is no mode to run in.");
        resolved.Notice.ShouldBeNull();
        resolved.Error.ShouldNotBeNull().ShouldContain("is not one this platform can resolve");
        resolved.Error.ShouldContain(ConfidentialRunnerMode.RecordPath);
    }

    [Fact]
    public void A_store_that_is_not_rooted_is_a_config_error_on_every_machine()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            ConfigText("machine: " + RegisteredMachine + "\n  store: relative/store\n"));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding =>
            finding.Contains("which is not a rooted path", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("store: \"C:/rendlio-store\"\n", "no 'machine'")]
    [InlineData("machine: SOME-HOST\n  ", "no 'store'")]
    public void Half_a_confidential_runner_block_is_a_config_error(string half, string expected)
    {
        // Absent is a statement a repository is entitled to make; half-written is not. A block with
        // one key would put the store nowhere while reading as though it were somewhere.
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(ConfigText(half));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void An_undeclared_key_under_the_block_is_refused()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            ConfigText("machine: SOME-HOST\n  store: \"C:/s\"\n  container: corpus-confidential\n"));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding =>
            finding.Contains("'confidentialRunner.container'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_config_with_no_block_registers_no_machine_and_every_run_it_drives_is_public()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(ConfigText(null));

        loaded.Findings.ShouldBeEmpty();
        loaded.Config.ShouldNotBeNull().ConfidentialRunner.ShouldBeNull();

        ConfidentialRunnerMode.Resolution resolved = ConfidentialRunnerMode.Resolve(
            loaded.Config!.ConfidentialRunner,
            RegisteredMachine,
            "harness");

        resolved.Error.ShouldBeNull();
        resolved.Notice.ShouldBeNull();
        resolved.Policy.ShouldNotBeNull().IsConfidential.ShouldBeFalse();
    }

    [Fact]
    public void The_machine_comparison_is_case_insensitive()
    {
        // A NetBIOS computer name is case-insensitive by definition. Ordinal here would demote the
        // registered machine on the strength of how somebody typed its name into the pin.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);

        ToolRun run = repo.Run(RegisteredMachine.ToLowerInvariant(), "validate");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldContain("confidential-runner mode");
    }

    [Fact]
    public void Validate_reads_the_store_tier_and_names_it_in_the_verdict_it_reaches()
    {
        // `validate` is §1.3's five rules over whatever tiers it was given, and it never emitted
        // HRN008 for a valid confidential entry — the refusal belongs to the verbs that would
        // EXPORT or SCORE one. What moves here is only which tiers there are to validate.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);
        repo.WritePublicEntry("PUB-0001");

        ToolRun run = repo.Run(RegisteredMachine, "validate");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("2 corpus entries validated");
    }

    [Fact]
    public void Intake_admits_the_stores_entry_and_still_refuses_one_planted_in_a_checkout()
    {
        // The rule that makes the whole design one rule rather than two: "confidential, and not in
        // the store". A checkout is not the store on ANY machine — it is removed, and §1.6's KILL
        // clause needs one known location — so the entry in `paths.corpus/confidential/` aborts the
        // run here exactly as it does everywhere else, while the identically-shaped entry in the
        // store is screened.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);
        WriteConfidentialEntry(repo.CorpusRoot, "CNF-0002");

        ToolRun refused = repo.Run(RegisteredMachine, "intake");

        refused.ExitCode.ShouldBe(Program.ExitGateFailure);
        refused.Codes.ShouldContain("HRN008");
        refused.Stderr.ShouldContain(
            "Confidential file CNF-0002 referenced outside confidential runner paths");

        // And with the checkout's entry gone, the store's own is screened and named.
        Directory.Delete(
            Path.Combine(repo.CorpusRoot, CorpusScanner.ConfidentialTierDirectory),
            recursive: true);

        ToolRun admitted = repo.Run(RegisteredMachine, "intake");

        admitted.Codes.ShouldNotContain("HRN008");
        admitted.Stdout.ShouldContain(CorpusScanner.StorePrefix + "confidential/" + StoreId);
    }

    [Fact]
    public void A_public_directory_inside_the_store_is_stray_and_never_scanned_as_a_tier()
    {
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);
        Directory.CreateDirectory(Path.Combine(repo.Store, "corpus", CorpusScanner.PublicTierDirectory));

        ToolRun run = repo.Run(RegisteredMachine, "validate");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain(CorpusScanner.StorePrefix + CorpusScanner.PublicTierDirectory + "/");
    }

    [Fact]
    public void The_corpus_override_re_points_the_public_root_and_leaves_the_store_where_it_is()
    {
        // `--corpus` overrides the PUBLIC root and nothing else: the store is a pin, and a pin a
        // command line may re-point is not one — `TierRoots`' own summary says so and nothing asked
        // it. The two roots are resolved in one expression and only one of them reads the override,
        // so the shapes this separates are real: an override that also moved the store, and one
        // that dropped it (`policy.Store` behind the same `corpusOverride is null`).
        //
        // Three trees in play, which is what makes the row readable: `paths.corpus` holds
        // PUB-0001 and is the tree the override REPLACES, the override's own tree holds PUB-0002,
        // and the store holds CNF-0001 and must be read from exactly where the pin says.
        using var repo = new StoreRepo();
        using var elsewhere = new TestCorpus();
        repo.WriteStoreEntry(StoreId);
        repo.WritePublicEntry("PUB-0001");
        elsewhere.WriteValidPublicEntry("PUB-0002");

        ToolRun run = repo.Run(RegisteredMachine, "intake", "--corpus", elsewhere.Root);

        run.Codes.ShouldNotContain("HRN008");
        run.Stdout.ShouldContain(CorpusScanner.StorePrefix + "confidential/" + StoreId);
        run.Stdout.ShouldContain("public/PUB-0002");
        run.Stdout.ShouldNotContain("PUB-0001");
    }

    [Fact]
    public void Coverage_counts_the_store_tier_and_reports_the_index_beside_the_verdict()
    {
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);
        repo.WritePublicEntry("PUB-0001");

        ToolRun run = repo.Run(RegisteredMachine, "coverage");

        // A one-file public tier leaves gaps, so this is a verdict the run reached rather than an
        // abort: §1.7's M1 rule is judged on the public tier alone and did not move.
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldNotContain("HRN008");
        run.Stdout.ShouldContain("over 1 public and 1 confidential");

        // This fixture's index is empty and the store holds one entry: the divergence is printed
        // rather than resolved silently in favour of either number.
        run.Stdout.ShouldContain("Redacted index: 0 rows.");
        run.Stdout.ShouldNotContain(ConfidentialIsolation.IdPrefix);
    }

    [Fact]
    public void Oracle_export_queues_a_store_entry_into_the_stores_own_tree()
    {
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);

        ToolRun run = repo.Run(RegisteredMachine, "oracle-export");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Codes.ShouldNotContain("HRN008");

        // FS-13 OPEN-16's answer, in the queue an operator reads: the confidential tree is named,
        // keyed exactly like the public one, and the entry is queued rather than refused.
        run.Stdout.ShouldContain("Confidential tree: '"
            + Path.Combine(repo.Store, "oracle", StoreRepo.Baseline).Replace('\\', '/') + "'");
        run.Stdout.ShouldContain(CorpusScanner.StorePrefix + "confidential/" + StoreId);
        run.Codes.ShouldContain("HRN002");
    }

    [Fact]
    public void Oracle_export_refuses_a_checkout_entry_on_the_registered_machine_too()
    {
        using var repo = new StoreRepo();
        WriteConfidentialEntry(repo.CorpusRoot, StoreId);

        ToolRun run = repo.Run(RegisteredMachine, "oracle-export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN008");
    }

    [Fact]
    public void A_public_id_inside_the_stores_confidential_tier_is_refused()
    {
        // The mirror misfiling, and the arm that only exists because the tier arm no longer fires
        // inside the store. Exporting it would put a public corpus file in the confidential oracle
        // tree — nothing publishes from there, so the file's only render would be unreachable.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry("PUB-9001");

        ToolRun run = repo.Run(RegisteredMachine, "oracle-export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN008");
        run.Stderr.ShouldContain("Confidential file PUB-9001");
    }

    [Fact]
    public void A_report_outside_the_store_is_refused_and_the_refusal_names_the_store()
    {
        // The destination rule, head on. The verdict is admitted — stdout carries the id — and the
        // artefact is not, because `paths.corpus` is not inside the store.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);

        string outside = Path.Combine(repo.Root, "report.json");
        ToolRun run = repo.Run(RegisteredMachine, "intake", "--report", outside);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN008");
        run.Stderr.ShouldContain("the run stopped before writing the report at ");
        run.Stderr.ShouldContain(repo.Store.Replace('\\', '/'));
        File.Exists(outside).ShouldBeFalse("the guard runs before a byte reaches the disk.");

        // The VERDICT went out and carried the id — which is what makes this a destination rule
        // rather than a mode switch: stdout is admitted on this machine and the artefact is not.
        run.Stdout.ShouldContain(StoreId);
    }

    [Fact]
    public void A_report_inside_the_store_is_written_with_its_confidential_rows_intact()
    {
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);
        repo.WritePublicEntry("PUB-0001");

        string inside = Path.Combine(repo.Store, "report.json");
        ToolRun run = repo.Run(RegisteredMachine, "intake", "--report", inside);

        run.Codes.ShouldNotContain("HRN008");
        File.Exists(inside).ShouldBeTrue("an artefact inside the store is what §1.6 admits.");
        File.ReadAllText(inside).ShouldContain(StoreId);
    }

    [Fact]
    public void A_confidential_sidecars_permission_ref_resolves_in_the_stores_legal_tree()
    {
        // FS-13 §1.3 rule 4 asks for presence "in the confidential legal store". Off the registered
        // machine there is nothing to resolve against and presence of the REFERENCE is all validate
        // can assert; here the store exists, so the rule means what it says.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId, permissionRef: "2026-09-ACME.pdf");

        ToolRun missing = repo.Run(RegisteredMachine, "validate");

        missing.ExitCode.ShouldBe(Program.ExitGateFailure);
        missing.Stderr.ShouldContain("names no document in the confidential legal store");

        Directory.CreateDirectory(Path.Combine(repo.Store, "legal"));
        File.WriteAllText(Path.Combine(repo.Store, "legal", "2026-09-ACME.pdf"), "a scanned grant");

        repo.Run(RegisteredMachine, "validate").ExitCode.ShouldBe(Program.ExitPass);
    }

    [Fact]
    public void A_confidential_permission_ref_that_climbs_out_of_the_legal_store_is_refused()
    {
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId, permissionRef: "../corpus/confidential/" + StoreId + "/meta.yaml");

        ToolRun run = repo.Run(RegisteredMachine, "validate");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("does not resolve inside the confidential legal store");
    }

    [Fact]
    public void A_checkout_entrys_evidence_is_never_looked_for_in_the_stores_legal_tree()
    {
        // The predicate is "confidential, and NOT in the store", and rule 4's store arm applies it
        // like every other consumer. A checkout is not the confidential tier on any machine, so its
        // evidence is not the store's to vouch for: resolving it there would make the verdict on a
        // checkout depend on a tree it has no relationship to — passing when some store entry's
        // grant happens to share the name, failing with a diagnostic that tells an operator to file
        // evidence for a checkout entry into the store.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId, permissionRef: "2026-09-ACME.pdf");
        WriteConfidentialEntry(repo.CorpusRoot, "CNF-0002", permissionRef: "not-in-the-store.pdf");

        ToolRun run = repo.Run(RegisteredMachine, "validate");

        // The arm is still live where it belongs: the STORE's entry names a grant that is not in
        // <store>/legal/, and that is still a rule-4 breach.
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("names no document in the confidential legal store");
        run.Stderr.ShouldContain(CorpusScanner.StorePrefix + "confidential/" + StoreId);

        // And it does not reach across to the checkout's entry, whose reference names nothing in
        // that tree either. Off the store, presence of the reference is all rule 4 can ask — so
        // nothing is said about that entry at all.
        run.Stderr.ShouldNotContain("CNF-0002");
    }

    [Fact]
    public void Intake_reads_rule_4_the_way_validate_does_for_an_entry_outside_the_store()
    {
        // The same predicate as the row above — "confidential, and NOT in the store" — asked of the
        // OTHER verb that implements §1.3 rule 4. `CorpusValidator` gates its store arm on
        // `entry.InStore`; `IntakeProcedure.Evidence` gates its own on there merely BEING a store,
        // and `ScreenCorpusEntry`'s refusal does not cover the difference: that one throws for a
        // confidential-TIER entry outside the store, and this entry is in the public tier. Nothing
        // in §1.3 forbids that combination — rule 1 reads the id's prefix, rule 4 reads the kind —
        // so the entry below validates, and rule 4's two implementations must not reach opposite
        // verdicts on it.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);
        repo.WritePublicEntry("PUB-0002", permissionRef: "not-in-the-store.pdf");

        // `validate` is the verb whose whole job is rules 1-5, and it says nothing about the entry:
        // off the store, presence of the reference is all rule 4 can ask.
        ToolRun validated = repo.Run(RegisteredMachine, "validate");

        validated.ExitCode.ShouldBe(Program.ExitPass, validated.Stderr);

        // So `intake`'s step 1 must not refuse it on the strength of the confidential legal store.
        // Resolving a PUBLIC entry's evidence there is the defect rule 4's store arm was gated
        // against: the verdict would depend on a tree the entry has no relationship to — passing
        // when some store entry's grant happens to share the name — and the refusal tells an
        // operator to file a public corpus file's permission document into the confidential store.
        ToolRun screened = repo.Run(RegisteredMachine, "intake");

        // Both halves of the store arm: a public-tier entry is not the store's to vouch for, and
        // its evidence is not looked for there either. (No message argument — Shouldly binds a
        // second string on a string assertion to the char-predicate overload, not to a message.)
        screened.Stdout.ShouldNotContain("does not resolve inside the confidential legal store");
        screened.Stdout.ShouldNotContain("names no document in the confidential legal store");

        // The positive anchor under those two negatives, without which an `intake` that aborted
        // before step 1 — or that never emitted this row at all — would satisfy them while
        // asserting nothing. The row has to be shown to have been REACHED and to have passed step
        // 1: `W1001` is step 2's verdict on the synthetic workbook these fixtures write, which is
        // deliberately not a ZIP, so getting that far is what proves step 1 admitted the entry
        // rather than refusing it on the strength of the store's legal tree.
        screened.Stdout.ShouldContain("reject public/PUB-0002 — W1001");
    }

    [Fact]
    public void Intake_resolves_a_store_entrys_permission_ref_in_the_stores_legal_tree()
    {
        // The positive control for the row above, and the row that tells "`intake` asked rule 4 of
        // the store" apart from "`intake` waved rule 4 through". The row above asserts only that a
        // rule-4 refusal is ABSENT for an entry outside the store, which an `intake` that never
        // consulted <store>/legal/ at all satisfies just as well; and
        // `Intake_admits_the_stores_entry_and_still_refuses_one_planted_in_a_checkout` writes the
        // grant, so its entry is admitted either way. Neither distinguishes the arm, and with the
        // arm cut out of `IntakeProcedure.Evidence` this assembly was still green.
        //
        // `validate`'s pair of this is
        // `A_confidential_sidecars_permission_ref_resolves_in_the_stores_legal_tree`. Both verbs ask
        // `IsolationPolicy.LegalStoreFor` for the same entry, which is what makes rule 4 one rule;
        // one rule asked at two sites has to be pinned at both, or the site nothing watches is free
        // to drift back to a spelling of its own.
        using var repo = new StoreRepo();

        // Named in the sidecar and filed nowhere: `WriteStoreEntry` writes the grant only for the
        // reference it defaults to.
        repo.WriteStoreEntry(StoreId, permissionRef: "2026-09-ACME.pdf");

        ToolRun missing = repo.Run(RegisteredMachine, "intake");

        missing.ExitCode.ShouldBe(Program.ExitGateFailure);
        missing.Stdout.ShouldContain(
            "names no document in the confidential legal store: no evidence, no intake");

        // Filed where §1.3 rule 4 says it lives, step 1 is satisfied and the entry goes on to step
        // 2. That it reaches the workbook screen at all is the positive half: the step-1 refusal is
        // gone because the reference resolved, not because it stopped being asked. The synthetic
        // workbook these fixtures write is deliberately not a ZIP, so what step 2 then says is
        // stable and is the marker for "got past step 1".
        Directory.CreateDirectory(Path.Combine(repo.Store, "legal"));
        File.WriteAllText(Path.Combine(repo.Store, "legal", "2026-09-ACME.pdf"), "a scanned grant");

        ToolRun held = repo.Run(RegisteredMachine, "intake");

        held.Stdout.ShouldContain("W1001");
        held.Stdout.ShouldNotContain("names no document in the confidential legal store");
    }

    [Fact]
    public void Intake_refuses_a_permission_ref_that_climbs_out_of_the_stores_legal_tree()
    {
        // The containment half of rule 4, at the second of its two sites. `validate`'s pair of
        // this is `A_confidential_permission_ref_that_climbs_out_of_the_legal_store_is_refused`;
        // `intake` calls `RepoLocator.TryResolveInside` for itself, and nothing pinned that call.
        // The row above proves only that a reference which DOES resolve is admitted, which an
        // `intake` that joined the path and asked `File.Exists` would satisfy just as well — and
        // that `intake` would then read evidence from outside <store>/legal/ and call it held.
        // A reference that climbs out is the shape that separates the two, and containment is
        // what OPEN-11 asks of a permission reference.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId, permissionRef: "../corpus/confidential/" + StoreId + "/meta.yaml");

        ToolRun run = repo.Run(RegisteredMachine, "intake");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldContain("does not resolve inside the confidential legal store");

        // And it was refused at step 1 rather than reaching the bytes: this fixture's workbook is
        // not a ZIP, so `W1001` is what step 2 would have said, and it must not have been said.
        run.Stdout.ShouldNotContain("W1001");
    }

    [Fact]
    public async Task Score_writes_a_store_entrys_run_directory_under_the_store()
    {
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitPass, stderr);

        // The verdict names the id — admitted, because the run is on the registered machine — and
        // §1.2's three artefacts are under the STORE's run root rather than under `paths.runs`.
        stdout.ShouldContain(StoreId);
        File.Exists(repo.StoreRunFile(StoreId, ScoreDocument.FileName)).ShouldBeTrue(
            "a store entry's score.json belongs under <store>/runs/, not in the checkout.");
        File.Exists(repo.RunFile(StoreId, ScoreDocument.FileName)).ShouldBeFalse(
            "nothing derived from a confidential file may be written into the repository.");
        File.ReadAllText(repo.StoreRunFile(StoreId, ScoreDocument.FileName)).ShouldContain(StoreId);
    }

    [Fact]
    public async Task Score_refuses_the_checkouts_copy_of_an_id_the_store_also_holds()
    {
        // ONE id, TWO roots — the arrangement confidential mode makes possible and the only one in
        // which an id stops identifying an entry. `CorpusScanner.StorePrefix` exists so the two are
        // distinguishable, and every lookup over a two-root scan has to key on something that
        // carries it: keyed on the NAME, the backlog lookup matches both rows and throws out of
        // LINQ, so the refusal FS-13 §1.6 requires for the checkout's copy would leave as an
        // unhandled exception under exit 2 instead of as HRN008 under exit 1.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");
        repo.WriteEntryIn(
            CorpusScanner.ConfidentialTierDirectory,
            StoreId,
            IdenticalPair,
            oracle: false,
            features: "F-NUM-locale");

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain(
            "Confidential file " + StoreId + " referenced outside confidential runner paths");
        stderr.Contains(nameof(InvalidOperationException), StringComparison.Ordinal).ShouldBeFalse(
            "the run has to end as a refusal, not as a stack trace.");

        // And the store's own copy is still measured: the checkout's entry is refused, not the id.
        stdout.ShouldContain(StoreId);
        File.Exists(repo.StoreRunFile(StoreId, ScoreDocument.FileName)).ShouldBeTrue(
            "the entry that IS in the store is scored, under the store's run root.");
        File.Exists(repo.RunFile(StoreId, ScoreDocument.FileName)).ShouldBeFalse(
            "nothing derived from the checkout's copy may be written at all.");
    }

    [Fact]
    public async Task Pagecount_writes_a_store_entrys_candidate_render_under_the_store()
    {
        // The run-root question for the verb that writes a render and no score.json. It is a row of
        // its own because the refusal below cannot answer it: that run aborts before anything is
        // rendered, so a `pagecount` resolving a STORE entry's run root to `paths.runs` would leave
        // every assertion in it true while putting a confidential workbook's candidate PDF inside
        // the repository — which is the one thing FS-13 §1.6 forbids outright, and which no
        // write-time guard would catch, because a PDF is bytes rather than a document the guard
        // scans.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);

        // Set before the entry is written: the oracle sidecar is written with it, and without one
        // the store's entry is a v1 sidecar that this verb reports and does not count.
        repo.SheetPagesOf[StoreId] = [new OracleSheetPages("Summary", true, 2)];
        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");
        repo.ReportOf[StoreId] = CompatReportFacts.Empty with
        {
            Sheets = [new ReportedSheet("Summary", 0, true, 2)],
        };

        (int exit, string stdout, string stderr) = await repo.PageCount();

        // A run that compared nothing would also report no findings, so the compared count is what
        // says the store's oracle was the one read — `paths.oracle` holds no sidecar for this id.
        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("1 file(s) compared, 0 " + FindingCodes.SheetPageCount + ".");
        stdout.ShouldContain(StoreId);

        File.Exists(repo.StoreRunFile(StoreId, ScoreRun.CandidateFileName)).ShouldBeTrue(
            "a store entry's candidate render belongs under <store>/runs/, not in the checkout.");
        File.Exists(repo.RunFile(StoreId, ScoreRun.CandidateFileName)).ShouldBeFalse(
            "nothing rendered from a confidential file may be written into the repository.");
    }

    [Fact]
    public async Task Pagecount_refuses_the_checkouts_copy_of_an_id_the_store_also_holds()
    {
        // `pagecount` reads the backlog through the same lookup `score` does, so it breaks and is
        // fixed the same way. Driven separately because the two verbs share no code path here.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");
        repo.WriteEntryIn(
            CorpusScanner.ConfidentialTierDirectory,
            StoreId,
            IdenticalPair,
            oracle: false,
            features: "F-NUM-locale");

        (int exit, _, string stderr) = await repo.PageCount();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain(
            "Confidential file " + StoreId + " referenced outside confidential runner paths");
        stderr.Contains(nameof(InvalidOperationException), StringComparison.Ordinal).ShouldBeFalse(
            "the run has to end as a refusal, not as a stack trace.");
    }

    [Fact]
    public async Task Export_benchmarks_counts_a_store_score_and_names_it_in_no_row()
    {
        // §1.6's aggregate rule, on the one machine that can now produce a confidential score at
        // all: counted inside the percentages, named nowhere. `data/benchmarks/` is not inside the
        // store under any configuration, so the same destination guard that admits the run
        // directory refuses a row here.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteEntry("PUB-0001", IdenticalPair, features: "F-NUM-locale");
        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");

        (int scored, _, string scoreErr) = await repo.Score();
        scored.ShouldBe(Program.ExitPass, scoreErr);

        (int exit, string stdout, string stderr) = repo.Export(
            new DateTimeOffset(2026, 9, 13, 8, 0, 0, TimeSpan.Zero));

        exit.ShouldBe(Program.ExitPass, stderr);

        string aggregate = repo.ReadBenchmark("latest.json");
        aggregate.ShouldNotContain(ConfidentialIsolation.IdPrefix);

        using var document = JsonDocument.Parse(aggregate);
        JsonElement profile = document.RootElement.GetProperty("profiles").GetProperty(repo.Profile);

        profile.GetProperty("files").GetInt32().ShouldBe(
            2,
            "both tiers' scores are aggregated — the confidential one as a count.");

        string[] rows =
        [
            .. profile.GetProperty("perFile").EnumerateArray()
                .Select(row => row.GetProperty("id").GetString() ?? string.Empty),
        ];

        rows.ShouldBe(["PUB-0001"], ignoreOrder: false);
        stdout.ShouldNotContain(ConfidentialIsolation.IdPrefix);
    }

    [Fact]
    public async Task Export_benchmarks_refuses_a_score_whose_id_both_roots_claim()
    {
        // The third site of the two-root keying class, and the one that does not throw: this walk
        // resolves a score's id back to a corpus entry to read RUBRIC §7's denominator off its
        // sidecar. With one id in both roots the checkout's entry is the one a first-match lookup
        // finds, so a STORE score would be aggregated against the feature tags of a file in the one
        // tree §1.6 says is not the corpus — a wrong percentage, published, with nothing said.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteEntry("PUB-0001", IdenticalPair, features: "F-NUM-locale");
        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");

        (int scored, _, string scoreErr) = await repo.Score();
        scored.ShouldBe(Program.ExitPass, scoreErr);

        // Planted AFTER the store's score exists, which is the only order this tree can arise in:
        // `score` refuses the checkout's copy, so it can never have written one of its own.
        repo.WriteEntryIn(
            CorpusScanner.ConfidentialTierDirectory,
            StoreId,
            IdenticalPair,
            oracle: false,
            features: "F-NUM-locale");

        (int exit, _, string stderr) = repo.Export(
            new DateTimeOffset(2026, 9, 13, 8, 0, 0, TimeSpan.Zero));

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain("entries of that name");
        stderr.ShouldContain(CorpusScanner.StorePrefix + "confidential/" + StoreId);
        stderr.ShouldContain("no aggregate was written");
    }

    [Fact]
    public async Task Export_benchmarks_refuses_one_files_score_held_by_both_run_trees()
    {
        // The half of FS-13 OPEN-32 the build guard cannot reach, and it is reachable only here.
        // That guard refuses a tree holding two <engineVersion> segments of the engine under test;
        // two ROOTS holding ONE segment agree on it, so a file scored into both is two documents,
        // one build, and no disagreement to find. `ProfileAggregate.Files` counts documents, so the
        // file is counted twice in `files`, in a band, in `acceptablePct` and in `honestFlagging` —
        // and a PUBLIC id would then appear twice in `perFile`, which FS-13 §5's amendment gives a
        // scoreboard no reading for. Measured once already, across builds rather than roots:
        // docs/internal/fidelity/first-score/README.md §9.
        //
        // The corpus holds ONE entry for the id, which is what separates this from
        // `Export_benchmarks_refuses_a_score_whose_id_both_roots_claim` above: that row is two
        // SIDECARS and this one is two SCORES, and the sidecar lookup here resolves cleanly.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteEntry("PUB-0001", IdenticalPair, features: "F-NUM-locale");

        (int scored, _, string scoreErr) = await repo.Score();
        scored.ShouldBe(Program.ExitPass, scoreErr);

        // The public tier's score, copied into the store's run tree at the same three segments. A
        // `score` run cannot write this — it files an entry under its own tier's root — so the tree
        // is assembled here, which is exactly the tree §5.1's "all score.json files" walks and says
        // nothing about.
        string source = repo.RunFile("PUB-0001", ScoreDocument.FileName);
        string planted = repo.StoreRunFile("PUB-0001", ScoreDocument.FileName);

        Directory.CreateDirectory(Path.GetDirectoryName(planted)!);
        File.Copy(source, planted);

        (int exit, string stdout, string stderr) = repo.Export(
            new DateTimeOffset(2026, 9, 13, 8, 0, 0, TimeSpan.Zero));

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("OPEN-32");
        stderr.ShouldContain("more than one score for the same file and profile");

        // Both documents, because a refusal an operator cannot act on is a refusal that gets
        // worked around: one of these two paths is the one to move, and only they say which. Each
        // in the form `RepoLocator.Display` gives it — repo-relative for the checkout's, absolute
        // for the store's, which is outside every checkout by construction.
        stderr.ShouldContain(Path.GetRelativePath(repo.Root, source).Replace('\\', '/'));
        stderr.ShouldContain(planted.Replace('\\', '/'));

        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse(
            "a population that counts one file twice is not published while it is being refused.");
    }

    [Fact]
    public void Export_benchmarks_names_every_file_both_run_trees_hold_each_beside_its_own_twin()
    {
        // The refusal above over a whole tier rather than one file, which is the shape a run
        // directory copied from one root into the other actually has. Every file held twice is
        // named in the one run, so the list an operator works from is complete after it — the rule
        // this verb's reads already keep — and each file's two documents are joined to each other,
        // so nobody pairs them by eye out of one flat list of paths.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        List<string> twins = [];

        foreach (string id in (string[])["PUB-0001", "PUB-0002"])
        {
            repo.WriteEntry(id, IdenticalPair, oracle: false, features: "F-NUM-locale");
            string score = SyntheticScores.BandA(id, repo.Profile, repo.RubricVersion);
            repo.WriteScore(id, score);

            string planted = repo.StoreRunFile(id, ScoreDocument.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(planted)!);
            File.WriteAllText(planted, score);

            string[] documents =
            [
                Path.GetRelativePath(repo.Root, repo.RunFile(id, ScoreDocument.FileName))
                    .Replace('\\', '/'),
                planted.Replace('\\', '/'),
            ];

            twins.Add(string.Join(" and ", documents.Order(StringComparer.Ordinal)));
        }

        (int exit, string stdout, string stderr) = repo.Export(
            new DateTimeOffset(2026, 9, 13, 8, 0, 0, TimeSpan.Zero));

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("more than one score for the same file and profile");

        foreach (string twin in twins)
        {
            stderr.ShouldContain(twin);
        }
    }

    [Fact]
    public void Export_benchmarks_refuses_three_builds_of_one_version_spread_over_both_run_trees()
    {
        // The tree RE-1444 was filed from, in miniature; docs/internal/fidelity/first-score/README.md
        // §9 has the measurement. The checkout's run root holds one build, the store's two others, and
        // the later of those two holds one score for an id the earlier already holds. Every
        // document carries one engine.version, as every build of 1.0.0 does, so the only thing that
        // tells the builds apart is the <engineVersion> directory each was filed under — and the
        // aggregate published from that tree counted all three under one version.
        //
        // The rows in ExportBenchmarksVerbTests hold the build guard on one root. This one holds it
        // over the walk of both roots together, which is the reading the measured tree needed: a
        // guard asked per root would find one build in the checkout and nothing to refuse there.
        const string Checkout = SyntheticRepo.EngineVersion + "+cf00d4cc69";
        const string Earlier = SyntheticRepo.EngineVersion + "+8c936ae0ee";
        const string Later = SyntheticRepo.EngineVersion + "+a8405c1323";

        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteEntry("PUB-0001", IdenticalPair, oracle: false, features: "F-NUM-locale");
        repo.WriteScore(
            "PUB-0001",
            SyntheticScores.BandA("PUB-0001", repo.Profile, repo.RubricVersion),
            version: Checkout);

        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");
        foreach (string build in (string[])[Earlier, Later])
        {
            string score = Path.Combine(
                repo.Store!.Runs,
                build,
                repo.Profile,
                StoreId,
                ScoreDocument.FileName);

            Directory.CreateDirectory(Path.GetDirectoryName(score)!);
            File.WriteAllText(score, SyntheticScores.BandA(StoreId, repo.Profile, repo.RubricVersion));
        }

        (int exit, string stdout, string stderr) = repo.Export(
            new DateTimeOffset(2026, 9, 17, 17, 10, 12, TimeSpan.Zero));

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("OPEN-32");

        // All three, by directory. OPEN-32's fallback promises a refusal "naming both", and with
        // three builds that has to mean every one of them: a message naming two would send an
        // operator to move one directory and meet the same refusal again over the next.
        foreach (string build in (string[])[Checkout, Earlier, Later])
        {
            stderr.ShouldContain("runs/" + build + "/");
        }

        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse(
            "a population drawn from three builds is not published under one engine.version.");
    }

    [Fact]
    public void Export_benchmarks_names_both_run_trees_when_neither_holds_a_score()
    {
        // A refusal is a claim about what was searched, and on the registered machine this verb
        // searches two trees. Naming only `paths.runs` sends an operator to look in the tree their
        // confidential score was never going to be in. `Program.Tiers` names both corpus roots in
        // exactly this situation, so one of two would be the only refusal on this front that does
        // not — and the store root is not guessable from the message, because it is a pin.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);

        (int exit, string stdout, string stderr) = repo.Export(
            new DateTimeOffset(2026, 9, 13, 8, 0, 0, TimeSpan.Zero));

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("there is nothing to aggregate");

        // Both halves: the public root is still named exactly as it was in public mode, and the
        // store's run root is named beside it.
        stderr.ShouldContain("'runs'");
        stderr.ShouldContain(repo.Store!.Runs.Replace('\\', '/'));
    }

    [Fact]
    public async Task A_nightly_reads_the_public_tier_and_no_store_even_where_one_is_registered()
    {
        // The other arm of this branch, and the one it is easiest to leave unasserted because
        // nothing about it changed: FS-13 `OPEN-34` is the row RE-1274 files, and until it is
        // decided `run --nightly` gates on a band baseline that a confidential file cannot have —
        // `spec/corpus-baseline.json` is committed, so a `CNF-` row in it is the per-file record
        // §1.6 forbids. Four comments now rest on the sentence "a nightly reads the public tier and
        // no store, on every machine including the registered one" — `NightlyRun`'s, `NightlyGate`'s,
        // `MergeFreeze`'s and `BandBaseline`'s — and no test said it. The one nightly row that
        // mentions the tier, `RunVerbTests.A_confidential_entry_stops_the_run_…`, plants its entry in
        // the CHECKOUT, where it is refused for the other reason and would be refused whether or not
        // the store were read; that row cannot separate the two and says so itself.
        //
        // So this one puts the entry where it IS admissible. The store here holds exactly what
        // `Score_writes_a_store_entrys_run_directory_under_the_store` scores on this machine, which
        // makes "the nightly did not measure it" a statement about the verb rather than about a
        // fixture that could not have been measured anyway.
        //
        // And it is run ON the registered machine, which is the half the name claims and the half a
        // fixture can get wrong without noticing: `NightlyRun` is handed the world `Program` would
        // have resolved for this name over this configuration, so the negatives below are asserted
        // of a run that believes it is standing on the store. Driven from the name rather than from
        // a mode this class picked, so the belief is the production rule's — and never
        // `Environment.MachineName`, which is not this invented one on any box.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteEntry("PUB-0001", IdenticalPair);
        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");

        (int exit, string stdout, string stderr) = await repo.Run(
            RunMode.Nightly,
            machineName: RegisteredMachine);

        // The positive half, and what makes every negative below a statement about this run rather
        // than about a run that was never told where it was: the gate knew it was on the registered
        // machine, and said which tier it was going to measure anyway — citing this gate's own
        // section, which is why the needle reaches past the sentence and into the citation. The
        // section is chosen per mode; the smoke twin below carries the other arm, §4.1 rule 2.
        stderr.Contains(
            "the confidential tier is not read by this gate. §4.2 gates on ",
            StringComparison.Ordinal)
            .ShouldBeTrue(
                "the run was given the registered machine, so it has to have been in confidential "
                    + "mode — a green row without this line is a row whose whole arrangement went "
                    + "missing.");

        // Green, because the tier it read is clean — not because it stopped: a run that failed would
        // satisfy every negative below while proving nothing about which roots it walked.
        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("PUB-0001");
        repo.Renders.ShouldBe(
            1,
            "one entry was in scope — the public tier's — so one candidate was rendered.");

        // Named nowhere, and — the half a naming assertion cannot make, because the id is elided
        // from published documents by design rather than by absence — nothing was written into the
        // store either. A nightly that read it would have scored it there.
        stdout.ShouldNotContain(StoreId);
        stderr.ShouldNotContain(StoreId);
        Directory.Exists(repo.Store!.Runs).ShouldBeFalse(
            "a nightly that never read the store has nothing to write into it.");

        // And the committed document the whole refusal exists to protect carries the public row and
        // only it (FS-13 §4.2, §1.6).
        repo.Baseline().Entries.Select(row => row.FileId).ShouldBe(["PUB-0001"]);
    }

    [Fact]
    public async Task A_smoke_run_on_the_store_host_reads_the_public_tier_and_cites_its_own_gate()
    {
        // The nightly row's twin, and the arm of that row's line which nothing in this tree ever
        // executed: `NightlyRun` picks the citation off `options.Mode`, so the smoke gate's readers
        // get §4.1 rule 2 and the nightly's get §4.2. Swap the two arms and the whole solution
        // stayed green — the nightly row's needle stopped immediately before the citation, and no
        // run on the registered machine was ever a smoke run. Both halves are asserted now: the row
        // above carries §4.2 into its needle, and this one carries §4.1 rule 2.
        //
        // Measuring rather than refusing, which the line alone would not need but the row does: the
        // line is written ahead of `BandBaseline.Load` and of any scan, so a row that let the run
        // stop would assert the citation off a gate that never ran, and would say nothing about the
        // tier. The smoke set is the CHECKOUT's — `SmokeSet` scans `corpusRoot` and not the roots —
        // so the store entry below is out of its reach for the nightly's reason, and is here to say
        // so rather than to be found.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteEntry("PUB-0001", IdenticalPair);
        MarkSmoke(repo, "PUB-0001");
        repo.WriteStoreEntry(StoreId, IdenticalPair, "F-NUM-locale");

        (int exit, string stdout, string stderr) = await repo.Run(
            RunMode.Smoke,
            machineName: RegisteredMachine);

        exit.ShouldBe(Program.ExitPass, stderr);
        stderr.Contains(
            "harness run --smoke: the confidential tier is not read by this gate. "
                + "§4.1 rule 2 gates on ",
            StringComparison.Ordinal)
            .ShouldBeTrue(
                "the smoke gate is §4.1 rule 2's, so a run citing §4.2 sends half of this line's "
                    + "readers to the other gate's section — and a green row with no line at all "
                    + "is a row whose whole arrangement went missing.");

        // The same two negatives the nightly row makes, and for the same reason: this gate takes
        // `TierRoots.PublicOnly` and `IsolationPolicy.Public` on every machine, so the mode it was
        // told about changes what it SAYS and not one root it walks.
        stdout.ShouldContain("PUB-0001");
        stdout.ShouldNotContain(StoreId);
        stderr.ShouldNotContain(StoreId);
        Directory.Exists(repo.Store!.Runs).ShouldBeFalse(
            "a smoke gate that never read the store has nothing to write into it.");
    }

    [Fact]
    public async Task A_run_off_the_registered_machine_says_nothing_about_a_tier_it_was_never_in()
    {
        // The guard's other direction, and the half a green suite could not see. The two rows above
        // assert the line is THERE in confidential mode, so inverting
        // `isolation == IsolationMode.Confidential` reddens them; DROPPING the guard reddens
        // nothing, and every public-mode nightly in CI would then print a confidential-runner line
        // about a store its box has never had — a log claiming a world it was not in, which is the
        // class this branch exists to close.
        //
        // The store is registered and the run is simply somewhere else, which is this suite's
        // public arm throughout: the mode is the production resolver's answer for this name over
        // this configuration, not one the fixture picked.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: RegisteredMachine);
        repo.WriteEntry("PUB-0001", IdenticalPair);

        (int exit, string stdout, string stderr) = await repo.Run(
            RunMode.Nightly,
            machineName: OtherMachine);

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("PUB-0001");
        stderr.ShouldNotContain("the confidential tier is not read by this gate");
    }

    [Fact]
    public void The_dispatcher_hands_the_run_verb_the_mode_it_resolved_and_the_verb_says_it_first()
    {
        // The two rows above drive `NightlyRun.ExecuteAsync` directly, so they assert what the verb
        // does with the mode and say nothing about how it comes by one. `Program.Dispatch` is the
        // only production caller, and it is a line this change wrote — hand the verb
        // `IsolationMode.Public` there instead of `policy.Mode` and an operator on the registered
        // machine silently stops being told, with both rows above still green. This row is the real
        // dispatcher over a real command line, which is the one place that wiring exists.
        //
        // The run REFUSES, and is meant to: `StoreRepo` is this suite's tool-level fixture and
        // carries no band baseline, so §4.2 has nothing to compare against. That is exactly the
        // shape the claim needs — the line is written before the gate inputs are read, so a verb
        // that never judged anything still says which world it did not judge in.
        using var repo = new StoreRepo();
        repo.WriteStoreEntry(StoreId);

        ToolRun run = repo.Run(RegisteredMachine, "run", "--nightly");

        run.ExitCode.ShouldBe(
            Program.ExitInfrastructure,
            "a gate with no baseline to read judged nothing, which is the arrangement this row wants "
                + "and not an accident of it.");

        int announcement = run.Stderr.IndexOf("confidential-runner mode", StringComparison.Ordinal);
        int mode = run.Stderr.IndexOf(
            "harness run --nightly: the confidential tier is not read by this gate. §4.2 gates on ",
            StringComparison.Ordinal);
        int firstFinding = run.Stderr.IndexOf(
            "spec/corpus-baseline.json is missing",
            StringComparison.Ordinal);

        announcement.ShouldBeGreaterThanOrEqualTo(
            0,
            "the machine name reached `ConfidentialRunnerMode` — without this the row is measuring a "
                + "public run and every assertion under it is vacuous.");
        mode.ShouldBeGreaterThan(
            announcement,
            "`Program` says which world the run is in and the verb then says which tier it reads in "
                + "it; a mode the dispatcher never passed on leaves this at -1.");
        firstFinding.ShouldBeGreaterThan(
            mode,
            "first of this verb's own lines, which is the whole point of saying it: a log has to "
                + "name the world a verdict was produced in before it reports one.");
    }

    /// <summary>Marks a public-tier entry into FS-13 §4.1's smoke set.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="id">The entry's corpus id.</param>
    /// <remarks>
    /// A rewrite of the committed field rather than an argument, because the sidecar is written by
    /// <c>TestCorpus.ValidSidecar</c>, which has no smoke parameter. The same rewrite
    /// <c>RunVerbTests</c> makes, and local to each suite for the reason this class's own summary
    /// gives: each suite owns its arrangement, and the public-mode rows are left alone.
    /// </remarks>
    private static void MarkSmoke(SyntheticRepo repo, string id)
    {
        string sidecar = Path.Combine(
            repo.CorpusRoot,
            CorpusScanner.PublicTierDirectory,
            id,
            CorpusScanner.SidecarFileName);

        File.WriteAllBytes(
            sidecar,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(
                File.ReadAllText(sidecar)
                    .Replace("smoke: false", "smoke: true", StringComparison.Ordinal)));
    }

    /// <summary>A valid sidecar for a store entry, with a confidential source block.</summary>
    private static string ConfidentialSidecar(string id, string sha256, string? permissionRef) =>
        "id: " + id + "\n"
            + "title: a synthetic confidential workbook\n"
            + "source:\n"
            + "  kind: confidential\n"
            + "  origin: authored for this test\n"
            + "  permissionRef: " + (permissionRef ?? "a-grant-on-record.pdf") + "\n"
            + "sha256: " + sha256 + "\n"
            + "sizeClass: S\n"
            + "locale: fr-FR\n"
            + "features:\n"
            + "  - F-NUM-locale\n"
            + "smoke: false\n"
            + "addedDate: 2026-03-14\n"
            + "notes: null\n";

    /// <summary>Writes a confidential entry into a CHECKOUT's corpus tree — the refused shape.</summary>
    /// <param name="corpusRoot">The checkout's <c>paths.corpus</c>.</param>
    /// <param name="id">The corpus id.</param>
    /// <param name="permissionRef">
    /// When given, the entry claims <c>source.kind: confidential</c> and names this document — the
    /// shape §1.3 rule 4's store arm reads. Null writes the suite's ordinary synthetic sidecar,
    /// whose source kind never reaches that arm at all.
    /// </param>
    private static void WriteConfidentialEntry(string corpusRoot, string id, string? permissionRef = null)
    {
        string entry = Path.Combine(corpusRoot, CorpusScanner.ConfidentialTierDirectory, id);
        Directory.CreateDirectory(entry);
        byte[] workbook = Encoding.UTF8.GetBytes("a synthetic confidential workbook");
        File.WriteAllBytes(Path.Combine(entry, CorpusScanner.WorkbookFileName), workbook);
        File.WriteAllBytes(
            Path.Combine(entry, CorpusScanner.SidecarFileName),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(permissionRef is null
                    ? TestCorpus.ValidSidecar(id, TestCorpus.Hash(workbook))
                    : ConfidentialSidecar(id, TestCorpus.Hash(workbook), permissionRef)));
    }

    /// <summary>The committed config's text with one <c>confidentialRunner</c> body, or none.</summary>
    private static string ConfigText(string? body)
    {
        string committed = File
            .ReadAllText(Path.Combine(TestCorpus.RepoRoot, "spec", "harness-config.yaml"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        int at = committed.IndexOf("\nconfidentialRunner:\n", StringComparison.Ordinal);
        Assert.True(
            at >= 0,
            "spec/harness-config.yaml no longer declares a confidentialRunner block, so these cases "
                + "are built from a file that never had one.");

        string without = committed[..(at + 1)];
        return body is null ? without : without + "confidentialRunner:\n  " + body;
    }

    /// <summary>
    /// A temporary repository whose config registers <see cref="RegisteredMachine"/> as the store,
    /// with the store itself outside it.
    /// </summary>
    /// <remarks>
    /// The committed <c>spec/features.yaml</c> is copied rather than stood in for, so rule 3 is the
    /// real registry's; the config is rewritten because its two pins are the subject.
    /// </remarks>
    private sealed class StoreRepo : IDisposable
    {
        /// <summary>The <c>&lt;build&gt;-&lt;channelCode&gt;</c> this repository pins.</summary>
        internal const string Baseline = "16.0.19029.20144-MEC";

        internal StoreRepo(bool createStore = true)
        {
            string stem = "rh-store-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
            Root = Path.Combine(Path.GetTempPath(), stem);

            // OUTSIDE the repository root, which is the whole point of the pin: a store inside a
            // checkout is removed with the checkout.
            Store = Path.Combine(Path.GetTempPath(), stem + "-store");

            Directory.CreateDirectory(Path.Combine(Root, "spec"));
            Directory.CreateDirectory(CorpusRoot);
            if (createStore)
            {
                Directory.CreateDirectory(Path.Combine(Store, "corpus"));
            }

            File.Copy(
                Path.Combine(TestCorpus.RepoRoot, "spec", "features.yaml"),
                Path.Combine(Root, "spec", "features.yaml"));
            // An index this fixture owns, not a copy of the committed one. The store rows below are
            // what these cases vary, and the verdict prints the store's count BESIDE the index's —
            // so a copied index would make every expectation here a function of whichever corpus
            // batch landed last (the committed file has carried rows since RE-1275, 2026-12-04).
            // Empty is the right fixed value: it is the state in which store-versus-index drift is
            // maximal and therefore visible.
            Write(
                Path.Combine(Root, "spec", "corpus-confidential-index.yaml"),
                "version: 1\nentries: []\n");

            Write(
                Path.Combine(Root, RebaselineLog.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
                TestCorpus.RebaselineLogText(Baseline));

            Write(
                Path.Combine(Root, "spec", "harness-config.yaml"),
                "version: 1\n"
                    + "oracle:\n"
                    + "  build: 16.0.19029.20144\n"
                    + "  channel: MEC\n"
                    + "  reviewRef: " + TestCorpus.ReviewEntry + "\n"
                    + "fontProfiles:\n"
                    + "  - ofl-only\n"
                    + "paths:\n"
                    + "  corpus: corpus\n"
                    + "  oracle: oracle\n"
                    + "  runs: runs\n"
                    + "  fonts: fonts\n"
                    + "referenceDate: 2000-01-01\n"
                    + "release: M1\n"
                    + "rubric:\n"
                    + "  version: " + RubricDocument.Version(TestCorpus.RepoRoot).Version + "\n"
                    + "  signedDate: 2026-09-01\n"
                    + "confidentialRunner:\n"
                    + "  machine: " + RegisteredMachine + "\n"
                    + "  store: \"" + Store.Replace('\\', '/') + "\"\n");

            File.Copy(
                Path.Combine(TestCorpus.RepoRoot, "docs", "RUBRIC.md"),
                Path.Combine(Root, "docs", "RUBRIC.md"));
        }

        /// <summary>The repository root, to pass as <c>--repo-root</c>.</summary>
        internal string Root { get; }

        /// <summary>The registered store, outside <see cref="Root"/>.</summary>
        internal string Store { get; }

        /// <summary>The checkout's corpus root — <c>paths.corpus</c>.</summary>
        internal string CorpusRoot => Path.Combine(Root, "corpus");

        /// <summary>Writes a public-tier entry into the checkout.</summary>
        /// <param name="id">The corpus id.</param>
        /// <param name="permissionRef">
        /// When given, the sidecar claims <c>source.kind: confidential</c> and names this document.
        /// Nothing in FS-13 §1.3 ties a tier to a source kind — rule 1 reads the id's prefix and
        /// rule 4 reads the kind — so this shape is a misfiling that validates, and it is the one
        /// that reaches rule 4's confidential arm from OUTSIDE the store.
        /// </param>
        internal void WritePublicEntry(string id, string? permissionRef = null)
        {
            string entry = Path.Combine(CorpusRoot, CorpusScanner.PublicTierDirectory, id);
            Directory.CreateDirectory(entry);
            byte[] workbook = Encoding.UTF8.GetBytes("a synthetic public workbook for " + id);
            File.WriteAllBytes(Path.Combine(entry, CorpusScanner.WorkbookFileName), workbook);
            Write(
                Path.Combine(entry, CorpusScanner.SidecarFileName),
                permissionRef is null
                    ? TestCorpus.ValidSidecar(id, TestCorpus.Hash(workbook))
                    : ConfidentialSidecar(id, TestCorpus.Hash(workbook), permissionRef));
        }

        /// <summary>Writes an entry into the registered store's confidential tier.</summary>
        /// <param name="id">The corpus id.</param>
        /// <param name="permissionRef">
        /// What the sidecar's <c>source.permissionRef</c> says, or null for a grant this fixture
        /// also writes into the store's legal tree.
        /// </param>
        internal void WriteStoreEntry(string id, string? permissionRef = null)
        {
            string entry = Path.Combine(
                Store,
                "corpus",
                CorpusScanner.ConfidentialTierDirectory,
                id);
            Directory.CreateDirectory(entry);
            byte[] workbook = Encoding.UTF8.GetBytes("a synthetic confidential workbook for " + id);
            File.WriteAllBytes(Path.Combine(entry, CorpusScanner.WorkbookFileName), workbook);
            Write(
                Path.Combine(entry, CorpusScanner.SidecarFileName),
                ConfidentialSidecar(id, TestCorpus.Hash(workbook), permissionRef));

            if (permissionRef is null)
            {
                Directory.CreateDirectory(Path.Combine(Store, "legal"));
                File.WriteAllText(
                    Path.Combine(Store, "legal", "a-grant-on-record.pdf"),
                    "a scanned grant");
            }
        }

        /// <summary>Runs the tool over this repository, on a named machine.</summary>
        /// <param name="machineName">The machine the run is told it is on.</param>
        /// <param name="args">The command line, verb first; <c>--repo-root</c> is added.</param>
        /// <returns>The exit code and both streams, LF-normalised.</returns>
        internal ToolRun Run(string machineName, params string[] args)
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            int exit = Program.Run(
                [.. args, "--repo-root", Root],
                stdout,
                stderr,
                Root,
                machineName);

            return new ToolRun(
                exit,
                stdout.ToString().Replace("\r\n", "\n", StringComparison.Ordinal),
                stderr.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
        }

        public void Dispose()
        {
            foreach (string tree in new[] { Store, Root })
            {
                try
                {
                    Directory.Delete(tree, recursive: true);
                }
                catch (IOException)
                {
                    // A leaked handle on a temp tree is not worth failing a suite over.
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        private static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(
                path,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                    .GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal)));
        }
    }
}
