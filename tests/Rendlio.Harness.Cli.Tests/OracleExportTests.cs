using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>harness oracle-export</c> — FS-13 §7's row, which is §2.2's export queue.
/// </summary>
/// <remarks>
/// <para><strong>The verb builds the queue; it does not start Excel.</strong> §7's cell reads "drive
/// the rig runner", and this project cannot drive anything: it is held to no <c>Process.Start</c> and
/// no clock so that two runs over one corpus write identical bytes, and the rig is a licensed Windows
/// machine with an interactive desktop session (§2.1). The half that IS a pure function of the corpus
/// and the pin is here; <c>oracle-runner export</c> does the rest, and the last line of stdout names
/// it. The deviation is stated in the README rather than papered over.</para>
/// <para>A temp repo throughout, in two kinds. Every row but the last runs over a synthetic one;
/// the last runs over a temp root carrying the COMMITTED configuration, which is what
/// <see cref="CommittedConfigRepo"/> is for. That row reads what an operator meets, out of a copy
/// rather than out of this checkout, so the corpus absence it asserts in the same breath is a tree
/// state the test owns. What an operator meets changed on 2026-11-27: RE-1143 registered FS-13
/// §2.1's rig, so <c>spec/harness-config.yaml</c> pins a build — <c>16.0.20326.20144-CC</c> since
/// the RE-1341 re-baseline, <c>16.0.20326.20132-CC</c> before it — and the run stops at the absent
/// corpus rather than at the pin.</para>
/// </remarks>
public sealed class OracleExportTests
{
    [Fact]
    public void The_queue_is_every_entry_with_no_oracle_under_the_pinned_build()
    {
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001")
            .WithEntry("public", "PUB-0002")
            .WithEntry("public", "PUB-0003")
            .WithOracle("PUB-0002");

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(0);
        run.Codes.ShouldBe(["HRN002", "HRN002"]);
        run.StderrLines.ShouldContain(
            "HRN002: Oracle baseline missing for PUB-0001 under build 16.0.19029.20144-MEC; queued");
        run.Stdout.ShouldContain("2 of 3 corpus entries have no oracle under 16.0.19029.20144-MEC.");
        run.Stdout.ShouldContain("public/PUB-0001 — no PUB-0001.pdf in 16.0.19029.20144-MEC");
        run.Stdout.ShouldNotContain("public/PUB-0002 —");
    }

    [Fact]
    public void A_full_backlog_is_reported_rather_than_failed()
    {
        // HRN002 is warn-severity in FS-13's table, and the table is the contract: a corpus nobody
        // has exported yet is a backlog, not a gate failure. Commissioning the rig on 2026-11-27
        // did not change that — it produced one smoke export and no corpus baselines.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001");

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(0);
        run.Codes.ShouldBe(["HRN002"]);
    }

    [Fact]
    public void An_exported_corpus_has_an_empty_queue_and_says_so()
    {
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001").WithOracle("PUB-0001");

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(0);
        run.Codes.ShouldBeEmpty();
        run.Stdout.ShouldContain("0 of 1 corpus entry has no oracle");
        run.Stdout.ShouldContain("Nothing to export.");
    }

    [Fact]
    public void The_queue_names_the_runner_invocation_rather_than_starting_one()
    {
        // The stated deviation, asserted: §7 says "drive the rig runner" and this verb names it.
        // Without the sentence an operator reads an empty-looking success and waits for exports
        // that were never going to happen.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001");

        ToolRun run = repo.Export();

        run.Stdout.ShouldContain("oracle-runner export --build 16.0.19029.20144-MEC");
        run.Stdout.ShouldContain("never starts Excel");
    }

    [Theory]
    [InlineData("no-pdf")]
    [InlineData("no-sidecar")]
    [InlineData("unreadable-sidecar")]
    [InlineData("wrong-id")]
    [InlineData("wrong-build")]
    public void Half_an_export_is_queued_again_rather_than_counted_as_a_baseline(string damage)
    {
        // FS-13 §2.2 rule 3 makes the sidecar part of the export, and §2.3 keys the baseline on the
        // build it records. A PDF whose sidecar will not parse cannot be tied to a build, so it is
        // not something a score may be measured against — and re-exporting it costs one file, while
        // publishing a fidelity number against an unattributable one costs the number.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001").WithOracle("PUB-0001");
        repo.Damage("PUB-0001", damage);

        ToolRun run = repo.Export();

        run.Codes.ShouldBe(["HRN002"], damage);
        run.Stdout.ShouldContain("1 of 1 corpus entry has no oracle");
    }

    [Fact]
    public void A_confidential_entry_is_HRN008_and_fails_the_run()
    {
        // FS-13 §1.2 puts the oracle tree in blob container corpus-public; §1.6 says any harness
        // invocation that would copy a CNF- file outside the confidential paths aborts with HRN008.
        // Queuing one would be an instruction to write real Excel output derived from a permissioned
        // user file into the public container. FS-13 states no confidential oracle tree —
        // OPEN-16 — and until it does, refusing is the only behaviour that cannot cause the incident.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("confidential", "CNF-0001");

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["HRN002", "HRN008"]);
        run.StderrLines.ShouldContain(
            "HRN008: Confidential file CNF-0001 referenced outside confidential runner paths");
        run.Stdout.ShouldNotContain("CNF-0001");
    }

    [Fact]
    public void A_confidential_id_misfiled_under_the_public_tier_is_HRN008_too()
    {
        // The case the tier check alone lets through, and the one a human filing a corpus entry is
        // most likely to reach: §1.6 and HRN008's template are both about the FILE, so a CNF- id is
        // a confidential file wherever it sits. Queued, it would be exported and its PDF written
        // into the tree §1.2 places in container corpus-public.
        //
        // `harness validate` reports the same entry as a rule-1 breach — but this verb documents
        // that it does not validate, and docs/ops/oracle-rig.md §7.2 runs the export with no
        // validate in front of it. A refusal that needs another verb to have been run is not one.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "CNF-0007");

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(1);

        // HRN008 first: entries are reported ordinal by id within a tier, and "CNF-0007" sorts
        // before "PUB-0001". The order is asserted rather than ignored because it is the property
        // that makes two runs over one corpus produce identical bytes.
        run.Codes.ShouldBe(["HRN008", "HRN002"]);
        run.StderrLines.ShouldContain(
            "HRN008: Confidential file CNF-0007 referenced outside confidential runner paths");
        run.Stdout.ShouldNotContain("CNF-0007");
    }

    [Theory]
    [InlineData("cnf-0007")]
    [InlineData("Cnf-0007")]
    [InlineData("cNf-0007")]
    public void The_confidential_id_arm_is_not_defeated_by_a_shift_key(string id)
    {
        // Ordinal, the round-1 defect survived in case-variant form: `cnf-0007` under public/ was
        // queued, exported, and its PDF written into the tree §1.2 places in container
        // corpus-public — the same incident as `CNF-0007`, reached by a lower-case id.
        //
        // `harness validate` does catch it (§1.3 rule 1 pins ^(PUB|CNF)-\d{4}$), and that is exactly
        // the argument this arm exists to reject: this verb does not validate, and §7.2 exports with
        // no validate in front of it.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", id);

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldContain("HRN008");
        run.StderrLines.ShouldContain(
            "HRN008: Confidential file " + id + " referenced outside confidential runner paths");
        run.Stdout.ShouldNotContain(id);
    }

    [Theory]
    [InlineData("PUB-0001")]
    [InlineData("PUB-9999")]
    public void The_case_insensitive_arm_still_cannot_over_refuse_a_public_id(string id)
    {
        // The control for the theory above, and the reason case-insensitivity is safe here: a
        // legitimate public id is ^PUB-\d{4}$ (§1.3 rule 1), so no id this verb should queue starts
        // with any case-variant of "cnf". Widening the match must not widen the refusal.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", id);

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(0);
        run.Codes.ShouldBe(["HRN002"]);
        run.Stdout.ShouldContain("public/" + id);
    }

    [Fact]
    public void A_public_id_misfiled_under_the_confidential_tier_stays_refused()
    {
        // The mirror case, refused by the tier arm: a file the confidential tier holds is a
        // confidential file whatever its id claims. Both directions are a corpus fault and both
        // cost one re-file; only one of them can cause the incident, and neither is queued.
        using var repo = new TestOracleRepo();
        repo.WithEntry("confidential", "PUB-0009");

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["HRN008"]);
        run.Stdout.ShouldNotContain("PUB-0009");
    }

    [Fact]
    public void A_well_filed_public_entry_is_still_queued()
    {
        // The control for the pair above. A refusal keyed too widely would take the ordinary case
        // with it, and every other assertion in this class would still pass — they are about ids
        // that are already PUB- under public/, which is the shape this must NOT refuse.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001");

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(0);
        run.Codes.ShouldBe(["HRN002"]);
        run.Stdout.ShouldContain("public/PUB-0001");
    }

    [Fact]
    public void A_build_other_than_the_pinned_one_is_HRN003()
    {
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001");

        ToolRun run = repo.Export("--build", "16.0.20228.20190-MEC");

        run.ExitCode.ShouldBe(1);
        run.StderrLines.ShouldBe(
            ["HRN003: Excel build 16.0.20228.20190-MEC does not match pinned baseline 16.0.19029.20144-MEC"]);
        run.Stdout.ShouldBeEmpty();
    }

    [Fact]
    public void The_pinned_build_may_be_named_explicitly()
    {
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001").WithOracle("PUB-0001");

        ToolRun run = repo.Export("--build", "16.0.19029.20144-MEC");

        run.ExitCode.ShouldBe(0);
        run.Codes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("16.0.19029.20144")]
    [InlineData("MEC")]
    [InlineData("16.0.19029.20144-MEC-x")]
    public void A_build_that_is_not_a_build_and_channel_pair_is_an_infrastructure_error(string build)
    {
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001");

        ToolRun run = repo.Export("--build", build);

        run.ExitCode.ShouldBe(2);
        run.Stderr.ShouldContain("<build>-<channelCode>");
    }

    [Fact]
    public void An_unpinned_config_is_an_infrastructure_error_and_not_HRN003()
    {
        // HRN003's template names the baseline a run does not match, and an unregistered rig has
        // none. FS-13 §4.2: everything upstream of the corpus having spoken is a 2.
        using var repo = new TestOracleRepo(build: null, channel: null);
        repo.WithEntry("public", "PUB-0001");

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(2);
        run.Codes.ShouldBeEmpty();
        run.Stderr.ShouldContain("pins no oracle build");
        run.Stderr.ShouldContain("docs/ops/oracle-rig.md");
    }

    [Fact]
    public void An_empty_corpus_tree_is_an_infrastructure_error_and_never_a_clean_pass()
    {
        // The same rule `validate` follows and tools/test-gate exists for: a run that looked at
        // nothing must not print the line a fully-exported corpus prints.
        using var repo = new TestOracleRepo();
        Directory.CreateDirectory(Path.Combine(repo.CorpusRoot, "public"));

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(2);
        run.Stderr.ShouldContain("no export queue could be built");
    }

    [Fact]
    public void A_missing_corpus_is_an_infrastructure_error()
    {
        using var repo = new TestOracleRepo();

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(2);
        run.Stderr.ShouldContain("no corpus at");
    }

    [Fact]
    public void An_oracle_root_that_does_not_exist_yet_queues_everything()
    {
        // The oracle tree is git-ignored working storage the runner creates. Before the first export
        // there is no directory at all, and that is a full backlog rather than a configuration
        // problem.
        using var repo = new TestOracleRepo();
        repo.WithEntry("public", "PUB-0001");
        Directory.Exists(repo.OracleRoot).ShouldBeFalse();

        ToolRun run = repo.Export();

        run.ExitCode.ShouldBe(0);
        run.Codes.ShouldBe(["HRN002"]);
    }

    [Fact]
    public void The_verb_is_implemented_and_routes_to_the_queue()
    {
        Verbs.Find("oracle-export")!.Implemented.ShouldBeTrue();
    }

    [Fact]
    public void The_committed_repo_resolves_its_pin_and_stops_at_the_corpus_it_does_not_have()
    {
        // The one test here that reads the committed configuration, and the message an operator
        // meets today. Until 2026-11-27 that message was "pins no oracle build"; RE-1143 registered
        // the rig, so the pin and the docs/ops/rebaseline-log.md entry it cites now both resolve and
        // the verb gets one step further — to the corpus, which is not in this repository (FS-13
        // §1.1) and is fetched rather than committed.
        //
        // Still exit 2 and still the same shape of assertion, but it now says something stronger
        // than it did: reaching the corpus check at all means the config loaded, the build parsed,
        // and the citation resolved to an accepted entry for this build. A pin that had lost its
        // review would stop before this line with a different message.
        //
        // Over a copy of the committed config rather than this checkout's own root, because the
        // corpus absence in the name is the OTHER half of the claim and the live root does not
        // guarantee it: the rig fetches a corpus, and the tools/oracle-probe drivers that write at
        // FS-13 §1.2's probe tier leave one behind — fs02-probe-inputs.ps1 and fs19-open-rows.ps1
        // today. Against either of those this read the "holds no public/<id>/ entry" message from
        // one step further on. See CommittedConfigRepo.
        using var repo = new CommittedConfigRepo();

        ToolRun run = TestCorpus.Run("oracle-export", "--repo-root", repo.Root);

        run.ExitCode.ShouldBe(2);
        run.Stderr.ShouldNotContain(
            "pins no oracle build",
            customMessage: "the committed config pins a build since the rig was registered; this "
                + "message means the pin was dropped rather than that the corpus is absent.");
        run.Stderr.ShouldContain("no corpus at");
    }
}

/// <summary>
/// A throwaway repo whose <c>spec/harness-config.yaml</c> pins an oracle build, plus a corpus and an
/// oracle tree in the FS-13 §1.2 shape.
/// </summary>
/// <remarks>
/// <see cref="TestCorpus"/> runs against the REAL repo, which is right for <c>validate</c> — those
/// tests exercise the committed pins. It cannot serve <c>oracle-export</c>: the committed tree has
/// no corpus and no oracle tree (FS-13 §1.1 — both are fetched, not committed), and every queue
/// assertion needs entries and a tree keyed on a build. The pin itself stopped being the obstacle
/// on 2026-11-27, when RE-1143 registered the rig.
/// </remarks>
internal sealed class TestOracleRepo : IDisposable
{
    internal const string PinnedBuild = "16.0.19029.20144";
    internal const string PinnedChannel = "MEC";

    private const string ConfigTemplate = """
        version: 1
        oracle:
          build: {BUILD}
          channel: {CHANNEL}
          reviewRef: {REVIEWREF}
        fontProfiles:
          - ms-fonts
          - ofl-only
        paths:
          corpus: corpus
          oracle: oracle
          runs: runs
          fonts: fonts
        referenceDate: 2000-01-01
        release: M1
        rubric:
          version: 1.0.0
          signedDate: null
        """;

    private const string Hash =
        "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    internal TestOracleRepo(string? build = PinnedBuild, string? channel = PinnedChannel)
    {
        Root = Path.Combine(
            Path.GetTempPath(),
            "hox-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(Path.Combine(Root, "spec"));
        Write(Path.Combine(Root, "rendlio.sln"), "Microsoft Visual Studio Solution File\n");

        // FS-13 §2.4 step 5: a pinned build cites the review that authorised it, and the citation is
        // resolved on every run. A repo that pins one therefore writes a log too — the guard working,
        // not a fixture detail: without this the config is refused and every row below would fail on
        // the configuration rather than on the queue it is about.
        bool pinned = build is not null && channel is not null;
        if (pinned)
        {
            Write(
                Path.Combine(Root, RebaselineLog.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
                TestCorpus.RebaselineLogText(build + "-" + channel));
        }

        Write(
            Path.Combine(Root, "spec", "harness-config.yaml"),
            ConfigTemplate
                    .Replace("{BUILD}", build ?? "null", StringComparison.Ordinal)
                    .Replace("{CHANNEL}", channel ?? "null", StringComparison.Ordinal)
                    .Replace(
                        "{REVIEWREF}",
                        pinned ? TestCorpus.ReviewEntry : "null",
                        StringComparison.Ordinal)
                + "\n");
    }

    internal string Root { get; }

    internal string CorpusRoot => Path.Combine(Root, "corpus");

    internal string OracleRoot => Path.Combine(Root, "oracle");

    internal string Tree => Path.Combine(OracleRoot, PinnedBuild + "-" + PinnedChannel);

    /// <summary>Writes one corpus entry. No sidecar: <c>oracle-export</c> does not read one.</summary>
    /// <param name="tier"><c>public</c> or <c>confidential</c>.</param>
    /// <param name="id">The corpus id, which FS-13 §1.1 makes the directory name.</param>
    /// <returns>This, so calls chain.</returns>
    internal TestOracleRepo WithEntry(string tier, string id)
    {
        string directory = Path.Combine(CorpusRoot, tier, id);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(
            Path.Combine(directory, "workbook.xlsx"),
            Encoding.UTF8.GetBytes("workbook bytes for " + id));
        return this;
    }

    /// <summary>Writes a complete oracle for an id under the pinned build.</summary>
    /// <param name="id">The corpus id.</param>
    /// <returns>This, so calls chain.</returns>
    internal TestOracleRepo WithOracle(string id)
    {
        Directory.CreateDirectory(Tree);
        File.WriteAllBytes(Path.Combine(Tree, id + ".pdf"), Encoding.UTF8.GetBytes("%PDF-1.7 " + id));
        Write(Path.Combine(Tree, id + ".oracle.json"), Record(id, PinnedBuild).ToJson());
        return this;
    }

    /// <summary>Breaks one half of an existing oracle, in one of the ways a run can find it.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="damage">Which half, and how.</param>
    /// <returns>This, so calls chain.</returns>
    internal TestOracleRepo Damage(string id, string damage)
    {
        string pdf = Path.Combine(Tree, id + ".pdf");
        string sidecar = Path.Combine(Tree, id + ".oracle.json");

        switch (damage)
        {
            case "no-pdf":
                File.Delete(pdf);
                break;

            case "no-sidecar":
                File.Delete(sidecar);
                break;

            case "unreadable-sidecar":
                Write(sidecar, "{ this is not json");
                break;

            case "wrong-id":
                Write(sidecar, Record("PUB-9999", PinnedBuild).ToJson());
                break;

            default:
                Write(sidecar, Record(id, "16.0.20228.20190").ToJson());
                break;
        }

        return this;
    }

    /// <summary>Runs <c>harness oracle-export</c> over this repo.</summary>
    /// <param name="args">Extra arguments after the verb.</param>
    /// <returns>The exit code and the bytes.</returns>
    internal ToolRun Export(params string[] args) =>
        TestCorpus.Run(["oracle-export", .. args, "--repo-root", Root]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static OracleRecord Record(string id, string build) => new(
        id,
        Hash,
        build,
        PinnedChannel,
        new DateTimeOffset(2026, 8, 29, 10, 0, 0, TimeSpan.Zero),
        "RIG-01",
        Hash,
        Hash,
        Hash);

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(
            path,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal)));
    }
}
