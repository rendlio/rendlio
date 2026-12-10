using System.Globalization;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness pdfa-sample</c>: FS-07 §7's corpus half, and the refusals that keep its
/// zero-failed-rules bar a statement about the whole sample.
/// </summary>
/// <remarks>
/// <para>The same synthetic-repository arrangement <see cref="PageCountVerbTests"/> uses, with one
/// document more: this verb's population is <c>spec/corpus-sample.json</c>, so the fixture writes
/// one. Synthetic and not the committed file — that one names thirty-one ids of the real mirror,
/// which is git-ignored (FS-13 §1.1), and a suite that had to materialise them would be asserting
/// the mirror rather than the verb.
/// <c>CorpusSmokeSetTests.The_committed_corpus_sample_is_the_smoke_set</c> is what holds the real
/// file to the real set.</para>
/// <para><strong>What is asserted here and what is not.</strong> Here: which entries are rendered,
/// under which format, where the documents land, and which of FS-13 §4.2's three exit codes each
/// outcome takes. Not here: that <c>--format pdfa</c> reaches a real engine — the pair adapter
/// copies a committed PDF whatever it is handed, so that is
/// <c>RendlioSheetsCliTests.The_vector_carries_the_format_it_was_given</c>, over the one argument
/// vector in this tree; and not the conformance verdict, which is veraPDF's and lives in
/// <c>tools/verapdf-gate</c>.</para>
/// </remarks>
public sealed class PdfaSampleVerbTests
{
    private const string First = "PUB-0001";
    private const string Second = "PUB-0002";
    private const string Pair = SyntheticRepo.IdenticalPair;

    // What an engine that reported a render can leave at the document's path without the document
    // being whole — the three readings PdfaSampleRun's own check takes of it.
    private const string EmptyFile = "an empty file";
    private const string NoFile = "no file";
    private const string WholeDocument = "a whole document";

    // What an operator's file at the destination says, so a row can tell it was left alone.
    private const string OperatorsFile = "an operator's file";

    /// <summary>A repository with two sample entries, both renderable.</summary>
    private static SyntheticRepo Ready()
    {
        var repo = new SyntheticRepo(signed: true);
        repo.WriteCorpusSample([First, Second]);
        repo.WriteEntry(First, Pair);
        repo.WriteEntry(Second, Pair);

        // This verb needs a compat report only as evidence the render happened; it reads no sheet
        // from it. The fixture's default is null, which is the render-failed shape.
        repo.Report = CompatReportFacts.Empty;
        return repo;
    }

    [Fact]
    public async Task It_renders_every_sample_entry_under_pdfa_and_says_where_each_went()
    {
        using SyntheticRepo repo = Ready();

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitPass, stderr);
        repo.Renders.ShouldBe(2);

        // The whole of what makes this verb different from a scoring render. Every render, not the
        // last: a verb that switched format after the first file would satisfy a single reading.
        repo.RenderedFormats.ShouldBe([CandidateFormat.Pdfa, CandidateFormat.Pdfa]);

        string root = Path.Combine(repo.Root, "artifacts", "pdf-a2b-corpus");
        foreach (string id in new[] { First, Second })
        {
            string document = Path.Combine(root, id, id + ".pdf");
            File.Exists(document).ShouldBeTrue(document + " was not written");
            new FileInfo(document).Length.ShouldBeGreaterThan(0);
            stdout.ShouldContain(id);
        }

        // ONE DIRECTORY PER ENTRY, which is the layout and not a detail. A real adapter writes the
        // engine's compat report beside the document under a FIXED name
        // (ICandidateAdapter.ReportFileName, and PdfaSampleRun.ReportFileName is this project's
        // handle on it), so two documents sharing a directory would leave one report describing
        // whichever render finished last. The pair adapter writes no report at all — that is the
        // real adapter's half, and RendlioSheetsCliAdapter.ConvertAsync is where it lives — so what
        // is assertable here is the property that makes the collision impossible: as many
        // directories as documents, each named for its id.
        string[] directories =
        [
            .. Directory.EnumerateDirectories(root).Select(Path.GetFileName).Order(StringComparer.Ordinal)!,
        ];

        directories.ShouldBe([First, Second]);
        PdfaSampleRun.ReportFileName.ShouldNotBe(
            First + ".pdf",
            "the report's fixed name must not collide with a document's, or one entry's directory "
                + "could not hold both");

        // The verdict is not this verb's, and the last thing it prints is the command that takes it.
        stdout.ShouldContain("verapdf-gate.ps1 -Documents " + PdfaSampleRun.DefaultOutputDirectory);
    }

    [Fact]
    public async Task A_corpus_missing_one_sample_id_is_exit_two_and_names_it()
    {
        // The property the bar rests on. "Zero failed rules" over thirty documents when the sample
        // names thirty-one is a green row over a population nobody declared — the same reasoning
        // verapdf-gate.ps1 applies to an empty input directory, one level up.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteCorpusSample([First, Second]);
        repo.WriteEntry(First, Pair);
        repo.Report = CompatReportFacts.Empty;

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Renders.ShouldBe(0, "the selection is refused before anything is rendered");
        stderr.ShouldContain(Second);
        stdout.ShouldBeEmpty("a refused run prints no table");
    }

    [Fact]
    public async Task A_missing_declaration_is_exit_two_before_the_corpus_is_read()
    {
        // No spec/corpus-sample.json at all. The population comes first: a tree that cannot say
        // what the sample is has nothing to render whatever it holds, and the refusal has to name
        // the file rather than the corpus.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(First, Pair);
        repo.Report = CompatReportFacts.Empty;

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Renders.ShouldBe(0);
        stderr.ShouldContain(CorpusSample.RelativePath);
        stderr.ShouldContain("RE-1155", customMessage: "the refusal must name the ruling to follow");
        stdout.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_confidential_id_in_the_sample_is_refused_by_name()
    {
        // FS-13 §1.6, and the third question §1's ruling settled. This verb hands its documents to a validator whose
        // report names every file it read, so a CNF- id in the sample is refused at the reader —
        // before a tier scan, before a render, and whatever the `tier` field claims.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteCorpusSample([First, "CNF-0001"]);
        repo.WriteEntry(First, Pair);
        repo.Report = CompatReportFacts.Empty;

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Renders.ShouldBe(0);
        stderr.ShouldContain("CNF-0001");
        stderr.ShouldContain("§1.6");
        stdout.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_sample_claiming_another_tier_is_refused_even_when_every_id_is_public()
    {
        // The field and the ids are two readings and both are checked: a file whose ids are all
        // PUB- but which declares itself confidential is a declaration this verb must not act on,
        // because the next change to it is the one that adds a CNF- id under a header that already
        // said so.
        using SyntheticRepo repo = Ready();
        repo.WriteCorpusSample([First, Second], tier: "confidential");

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Renders.ShouldBe(0);
        stderr.ShouldContain("\"tier\": \"public\"");
        stdout.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_schema_version_is_refused_rather_than_read_hopefully()
    {
        using SyntheticRepo repo = Ready();
        repo.WriteCorpusSample([First, Second], schemaVersion: 2);

        (int exit, _, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Renders.ShouldBe(0);
        stderr.ShouldContain("schemaVersion");
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    public async Task A_schema_version_that_is_a_number_but_not_an_int32_is_still_a_finding(
        string schemaVersion)
    {
        // Both of these are ValueKind.Number, so the reader reaches the version comparison holding
        // them — and GetInt32 would THROW there rather than answer, out of a method whose stated
        // contract is that every failure is a finding. Measured with GetInt32 put back: both rows
        // fail with System.FormatException out of System.Text.Json. In the shipped CLI that throw
        // does not escape — Program.Run's catch-all prints it and returns the same exit 2 asserted
        // here — so the exit code alone cannot tell the two apart and the DIAGNOSTIC is what does:
        // the file named, not the parser. The row above covers `2`, which IS an Int32 and so cannot
        // reach this.
        using SyntheticRepo repo = Ready();
        repo.WriteCorpusSampleText(
            $$"""
              {
                "schemaVersion": {{schemaVersion}},
                "tier": "public",
                "ids": [
                  "{{First}}",
                  "{{Second}}"
                ]
              }
              """);

        (int exit, _, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        repo.Renders.ShouldBe(0);
        stderr.ShouldContain("schemaVersion");
        stderr.ShouldNotContain("FormatException");
    }

    [Fact]
    public async Task An_empty_sample_is_refused_and_not_a_clean_run_over_nothing()
    {
        using SyntheticRepo repo = Ready();
        repo.WriteCorpusSample([]);

        (int exit, _, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Renders.ShouldBe(0);
        stderr.ShouldContain("no id");
    }

    [Fact]
    public async Task A_render_that_produced_no_document_fails_the_run_rather_than_shrinking_it()
    {
        // FS-07 §7's bar is zero failed rules over every entry of the sample, so a file that did not
        // render is a FAILURE here. The alternative — carrying on and handing the validator one
        // document fewer — is how a gate comes back green having measured less than it was asked to.
        // The validator is a second line and not the reason this refuses: an absent document has no
        // failed rules of its own, so all verapdf-gate.ps1 can do is count what it validated against
        // spec/corpus-sample.json and fail the shortfall (note `PARTIAL`, exit 1). WHICH entry went
        // missing, and why, exists only here.
        using SyntheticRepo repo = Ready();
        repo.RenderExitCode = 4;

        (int exit, _, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        stderr.ShouldContain("HRN020");
    }

    [Fact]
    public async Task One_failed_render_among_several_is_exit_one_and_the_rest_are_still_written()
    {
        // Exit 1 and not 2: the run reached these entries and has an answer about them, which is
        // FS-13 §4.2's gate-failure rung. Exit 2 stays for the refusals that rendered nothing.
        using SyntheticRepo repo = Ready();
        repo.ReportOf[Second] = null;

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain(Second);
        stdout.ShouldContain(First);

        File.Exists(Path.Combine(repo.Root, "artifacts", "pdf-a2b-corpus", First, First + ".pdf"))
            .ShouldBeTrue("the entries that did render are still there for the operator to look at");
    }

    [Fact]
    public async Task A_stale_document_from_an_earlier_run_is_cleared_before_this_one_writes()
    {
        // The gate searches the destination RECURSIVELY and reports every document it finds, so an
        // id that has since left the sample would otherwise be validated and counted as evidence
        // for a set it is no longer in.
        using SyntheticRepo repo = Ready();

        string root = Path.Combine(repo.Root, "artifacts", "pdf-a2b-corpus");
        string stale = Path.Combine(root, "PUB-9999");
        Directory.CreateDirectory(stale);
        File.WriteAllText(Path.Combine(stale, "PUB-9999.pdf"), "not a pdf");

        // And something this verb does not own, in the same directory. `--out` is a path an operator
        // typed; clearing it wholesale would make a mistyped one destructive.
        File.WriteAllText(Path.Combine(root, "notes.txt"), "kept");

        (int exit, _, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitPass, stderr);
        Directory.Exists(stale).ShouldBeFalse("PUB-9999 is not in the sample and must not be validated");
        File.Exists(Path.Combine(root, "notes.txt")).ShouldBeTrue(
            "this verb clears the entry directories it wrote, never the destination itself");
    }

    [Fact]
    public async Task An_unverified_font_profile_refuses_before_anything_is_rendered()
    {
        // FS-13 §2.5's lock is the one gate this verb does take: a render still has to be handed a
        // font directory, and an unverified profile has none to hand.
        using SyntheticRepo repo = Ready();
        repo.BreakFontProfile(repo.Profile);

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Renders.ShouldBe(0);
        stderr.ShouldNotBeEmpty();
        stdout.ShouldBeEmpty();
    }

    [Fact]
    public async Task It_renders_without_a_signed_rubric_and_without_a_pinned_oracle_build()
    {
        // The distinction this verb is built on, and the one a reader is most likely to get wrong.
        // `score` and `pagecount` refuse both of these because they produce RUBRIC findings about
        // corpus files. This verb produces none: no band, no score.json, nothing compared against
        // Excel. What it asserts about a document is ISO 19005-2's, and veraPDF says it — so gating
        // it on a signed rubric or a pinned Excel build would block a conformance bar on a rig it
        // never reads.
        using var repo = new SyntheticRepo(signed: false, pinned: false);
        repo.WriteCorpusSample([First]);
        repo.WriteEntry(First, Pair);
        repo.Report = CompatReportFacts.Empty;

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitPass, stderr);
        repo.Renders.ShouldBe(1);
        stdout.ShouldContain(First);
    }

    [Fact]
    public async Task The_destination_is_the_one_the_run_was_given()
    {
        using SyntheticRepo repo = Ready();

        (int exit, string stdout, string stderr) = await repo.PdfaSample("artifacts/elsewhere");

        exit.ShouldBe(Program.ExitPass, stderr);
        File.Exists(Path.Combine(repo.Root, "artifacts", "elsewhere", First, First + ".pdf"))
            .ShouldBeTrue();
        Directory.Exists(Path.Combine(repo.Root, "artifacts", "pdf-a2b-corpus")).ShouldBeFalse(
            "the default must not be written when --out named somewhere else");
        stdout.ShouldContain("-Documents artifacts/elsewhere");
    }

    [Fact]
    public async Task A_rooted_destination_is_taken_as_it_stands_and_not_resolved_against_the_repo()
    {
        // `--out` is documented as "repo-relative or rooted, as --out gave it", and those are two
        // branches: the row above takes the relative one, and this is the other. It is not a
        // hypothetical spelling — the whole point of the option is that a CI job or an operator can
        // send the documents somewhere the gate is already pointed at.
        //
        // What this row pins is the far end of that path and NOT the branch at the start of it:
        // documents land under the rooted directory, the default is left unwritten, and the gate
        // line the run prints names a directory an operator can paste. It cannot pin the branch,
        // and no assertion over this input could: `RepoLocator.Absolute` is `Path.Combine`, which
        // returns a rooted second operand unchanged, so for a path this absolute the two arms are
        // one string on both platforms. The row that does discriminate them is
        // `A_rooted_out_resolves_as_it_stands_and_a_relative_one_under_the_repo` below, which names
        // which of its rows is decisive on which platform.
        using SyntheticRepo repo = Ready();
        string rooted = Path.Combine(repo.Root, "rooted-out");
        RepoLocator.LooksRooted(rooted).ShouldBeTrue(
            "this row is only about the rooted branch if the path it passes is rooted");

        (int exit, string stdout, string stderr) = await repo.PdfaSample(rooted);

        exit.ShouldBe(Program.ExitPass, stderr);
        File.Exists(Path.Combine(rooted, First, First + ".pdf")).ShouldBeTrue();
        Directory.Exists(Path.Combine(repo.Root, "artifacts", "pdf-a2b-corpus")).ShouldBeFalse(
            "the default must not be written when --out named somewhere else");

        // And the gate invocation the run ends with names that same directory: this verb does not
        // take the verdict, so the line it prints has to be one an operator can paste.
        stdout.ShouldContain("-Documents " + rooted);
    }

    [Theory]
    [InlineData("artifacts/elsewhere", true)]
    [InlineData("/fs07-rooted-out", false)]
    [InlineData("C:/fs07-rooted-out", false)]
    public void A_rooted_out_resolves_as_it_stands_and_a_relative_one_under_the_repo(
        string outputDirectory,
        bool underRepoRoot)
    {
        // The row above cannot see `PdfaSampleRun.Destination`'s branch, and this one is written so
        // that each platform has a spelling that does. Both assertions are true of every row under
        // the implementation as written; what differs is WHICH row goes red when the branch is
        // collapsed to `RepoLocator.Absolute` alone:
        //
        //   * `/fs07-rooted-out` is decisive HERE. `Path.Combine(root, @"\fs07-rooted-out")` gives
        //     `\fs07-rooted-out` — rooted to Windows but drive-RELATIVE, so the destination follows
        //     whichever drive the process sits on. `IsPathFullyQualified` is the difference.
        //   * `C:/fs07-rooted-out` is decisive on the Ubuntu leg corpus-nightly.yml names.
        //     `Path.IsPathRooted` is false for it there, so combining buries it at
        //     `<repoRoot>/C:/fs07-rooted-out` — inside the checkout `--out` exists to escape.
        //
        // Neither is decisive on the other platform, which is the whole reason both are here rather
        // than one (`docs/DEVELOPMENT.md` §6 checklist row 2). The relative row is the control:
        // it is the arm that must keep combining, and it fails if the branch is collapsed the other
        // way. Nothing is created — these are string resolutions, and two of the three name places
        // no test may write.
        string repoRoot = Path.GetFullPath("fs07-corpus-sample-repo-root");

        string destination = PdfaSampleRun.Destination(repoRoot, outputDirectory);

        Path.IsPathFullyQualified(destination).ShouldBeTrue(
            "a destination this verb clears and writes into is absolute, not resolved against the"
                + " process's current drive or directory: " + destination);
        destination.StartsWith(repoRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            .ShouldBe(
                underRepoRoot,
                "'" + outputDirectory + "' resolved to '" + destination + "', which is "
                    + (underRepoRoot ? "outside" : "inside") + " the repo root '" + repoRoot + "'");
    }

    [Fact]
    public async Task A_cancelled_token_is_answered_before_the_first_file_is_rendered()
    {
        // ExecuteAsync documents OperationCanceledException and threads the token into the per-file
        // loop, which is where a Ctrl-C over thirty-one corpus renders has to land — not at the end
        // of the tree, and not after a render this run will never hand to a validator. The same
        // assertion PageCountVerbTests makes of `pagecount` and RunVerbTests of the nightly, and it
        // is the assertion rather than the parameter that holds it: the token reaches this verb
        // through the same signature either way, and only a check inside the loop makes it mean
        // anything.
        using SyntheticRepo repo = Ready();

        await Should.ThrowAsync<OperationCanceledException>(
            () => repo.PdfaSample(ct: new CancellationToken(canceled: true)));

        repo.Renders.ShouldBe(0, "the token is checked before the candidate is rendered");
    }

    [Fact]
    public async Task A_sample_id_found_outside_the_public_tier_is_refused_before_any_render()
    {
        // FS-13 §1.6's guard has two readings and this is the one CorpusSample cannot take: that
        // reader keys on the id's NAME, and this keys on which tier directory the entry was found
        // under. `harness validate` rule 1 is what normally couples the two and this verb does not
        // run it, so a PUB- directory sitting under confidential/ is exactly the state a header
        // check passes and a published validator report — which names every document it read —
        // would carry out of the confidential tier.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteCorpusSample([First]);
        repo.WriteEntryIn(CorpusScanner.ConfidentialTierDirectory, First, Pair);
        repo.Report = CompatReportFacts.Empty;

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        repo.Renders.ShouldBe(0, "nothing is rendered once an id is found off its tier");

        // HRN008 by code and not only by prose: FS-13 §4.2's diagnostics are what a log is grepped
        // for, and this is the one refusal here that reuses a numbered one.
        stderr.ShouldContain("HRN008");
        stderr.ShouldContain(First);
        stderr.ShouldContain(CorpusScanner.PublicTierDirectory);
        stdout.ShouldBeEmpty("a refused run prints no table");
    }

    /// <summary>
    /// The malformed shapes of <c>spec/corpus-sample.json</c> that the typed fixture writer cannot
    /// express, each answered by a finding naming the file.
    /// </summary>
    /// <param name="json">The declaration's exact text.</param>
    /// <param name="expected">The finding it has to produce.</param>
    /// <remarks>
    /// <para>One row per branch of <see cref="CorpusSample.Read"/> that no other test reaches. The
    /// shapes above it — absent file, wrong tier, <c>schemaVersion</c> 2, a number that is not an
    /// <c>Int32</c>, a <c>CNF-</c> id, an empty list — are held by facts of their own; these are the
    /// rest, and they are the ones a reader written for the happy path gets wrong.</para>
    /// <para><strong>Each row states its own finding</strong> rather than asserting "some refusal
    /// happened": every one of these exits 2, so a single shared assertion would pass with the
    /// reader answering the wrong question about the wrong field — which is the failure this table
    /// exists to catch, since the diagnostic is the whole of what a reader of a CI log acts on.</para>
    /// </remarks>
    [Theory]
    [InlineData("not json at all", "is not readable JSON")]
    [InlineData("""[]""", "is not a JSON object")]
    [InlineData("""{"schemaVersion": "1", "tier": "public", "ids": ["PUB-0001"]}""", "schemaVersion")]
    [InlineData("""{"tier": "public", "ids": ["PUB-0001"]}""", "schemaVersion")]
    [InlineData("""{"schemaVersion": 1, "ids": ["PUB-0001"]}""", "\"tier\": \"public\"")]
    [InlineData("""{"schemaVersion": 1, "tier": "public"}""", "declares no `ids` array")]
    [InlineData("""{"schemaVersion": 1, "tier": "public", "ids": "PUB-0001"}""", "declares no `ids` array")]
    [InlineData("""{"schemaVersion": 1, "tier": "public", "ids": [7]}""", "is not a name")]
    [InlineData("""{"schemaVersion": 1, "tier": "public", "ids": [""]}""", "is not a name")]
    public async Task A_malformed_declaration_is_a_finding_that_names_the_file(
        string json,
        string expected)
    {
        using SyntheticRepo repo = Ready();
        repo.WriteCorpusSampleText(json);

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        repo.Renders.ShouldBe(0, "the declaration is read before the corpus is scanned");
        stdout.ShouldBeEmpty("a refused run prints no table");

        stderr.ShouldContain(expected);

        // The contract this class of failure is written for, in the reader's own words: "a stack
        // trace out of a JSON reader would name the parser instead of the file". So the file, the
        // verb, and nothing that reads as a crash — these run through PdfaSampleRun directly, so a
        // throw would fail the await above rather than reaching an assertion, and what is left to
        // assert is that the refusal a caller PRINTS is the one a human can act on.
        stderr.ShouldContain(CorpusSample.RelativePath);
        stderr.ShouldContain("harness " + Verbs.PdfaSampleVerb + ": ");
        stderr.ShouldNotContain("Exception");
    }

    /// <summary>
    /// A render the engine reported and did not finish fails its own entry, and is neither counted
    /// nor printed as a document of the sample.
    /// </summary>
    /// <param name="exitCode">What the stand-in engine exits with for <see cref="Second"/>.</param>
    /// <param name="leaves">What it leaves at that entry's document path.</param>
    /// <remarks>
    /// <para>The pair adapter cannot reach this check, which is why no row above does: it either
    /// copies a whole committed PDF and exits 0, or exits non-zero with no compat report — and a
    /// missing report is refused one step earlier, as <c>HRN020</c>. What is left is a render that
    /// DID report, and whose document the verb has to judge from the disk and the exit code rather
    /// than from the report's presence.</para>
    /// <para><strong>Exit 5 for the third row, and not 3 or 4.</strong> FS-10 §4 promises "No
    /// output" on exit 3 and deletes partial outputs on exit 4, so a whole document beside either
    /// would be an engine defect. Exit 5 is the internal-error rung, which promises nothing about what
    /// was written before it, so bytes on disk are not evidence of a finished render there. The verb
    /// refuses them on the exit code alone, and this row is what holds that half of the check.</para>
    /// </remarks>
    [Theory]
    [InlineData(0, EmptyFile)]
    [InlineData(0, NoFile)]
    [InlineData(5, WholeDocument)]
    public async Task A_render_reported_without_a_whole_document_fails_its_entry_and_is_not_counted(
        int exitCode,
        string leaves)
    {
        // PdfaSampleRun calls this check its last line: after it the only reader is veraPDF, and a
        // document that is not there has no failed rules of its own. So an empty document, an absent
        // one, or one beside an exit FS-10 §4 does not stand behind has to fail ITS entry here. That
        // means exit 1, the entry named, and the entry left out of the table, rather than counted as
        // one of the sample's documents.
        using SyntheticRepo repo = Ready();
        byte[] whole = File.ReadAllBytes(SyntheticRepo.Fixture(Pair, SyntheticRepo.CandidatePdf));

        (int exit, string stdout, string stderr) = await repo.PdfaSample(
            adapter: _ => new LeavingAdapter(repo, whole, exitCode, leaves));

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        repo.Renders.ShouldBe(2, "an unfinished entry is not a reason to stop rendering the rest");

        string state = leaves switch
        {
            EmptyFile => "0 bytes",
            NoFile => "no file",
            _ => whole.Length.ToString(CultureInfo.InvariantCulture) + " bytes",
        };

        stderr.ShouldContain(
            "harness " + Verbs.PdfaSampleVerb + ": " + Second + " produced no PDF/A-2b document (exit "
                + exitCode.ToString(CultureInfo.InvariantCulture) + ", " + state + " at "
                + PdfaSampleRun.DefaultOutputDirectory + "/" + Second + "/" + Second + ".pdf)");

        // What the engine said, which is the half of a refusal that makes it reproducible.
        stderr.ShouldContain(LeavingAdapter.Said);

        // And the table is the run's claim about what it wrote: the entry that rendered and only
        // that one, counted in the singular.
        stdout.ShouldContain(First);
        stdout.ShouldNotContain(Second);
        stdout.ShouldContain("1 document written to " + PdfaSampleRun.DefaultOutputDirectory + ".");
    }

    [Fact]
    public async Task A_corpus_root_that_holds_no_entry_is_refused_by_where_it_looked()
    {
        // This is the state of a nightly whose mirror fetch came back empty. The corpus root is
        // there, so the dispatcher's no-corpus check lets the run through, and no tier directory
        // under it holds an entry. FS-13 §4.2's rule for a run that looked at nothing applies:
        // exit 2. The refusal has to say WHERE it looked and what fills it, because that is what an
        // operator reading a CI log cannot reconstruct. The id-by-id refusal one step later would
        // also exit 2, but it names every declared id as missing, which reads as a fault in the
        // sample rather than in the fetch.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteCorpusSample([First, Second]);
        Directory.CreateDirectory(Path.Combine(repo.CorpusRoot, CorpusScanner.PublicTierDirectory));
        repo.Report = CompatReportFacts.Empty;

        (int exit, string stdout, string stderr) = await repo.PdfaSample();

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        repo.Renders.ShouldBe(0);
        stdout.ShouldBeEmpty("a refused run prints no table");

        stderr.ShouldContain(
            "'corpus' holds no " + CorpusScanner.PublicTierDirectory + "/<id>/ or "
                + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry");
        stderr.ShouldContain("not one of the 2 ids " + CorpusSample.RelativePath + " names is here");
        stderr.ShouldContain(".github/workflows/corpus-nightly.yml");
    }

    [Fact]
    public async Task An_out_that_names_a_file_is_refused_by_name_and_the_file_is_left_alone()
    {
        // `--out` is a path an operator typed, and the verb's first act on it is to clear the entry
        // directories a previous run left. On a path that names a FILE, that is an IOException out
        // of Directory.CreateDirectory. The verb catches it and says which option it could not use.
        // If the exception reached Program's catch-all instead, the answer would be the same exit 2
        // with a stack trace that names the framework rather than the option. The exit code cannot
        // tell the two apart; the diagnostic and the untouched file are what do.
        using SyntheticRepo repo = Ready();
        string occupied = Occupy(repo, "artifacts/occupied");

        (int exit, string stdout, string stderr) = await repo.PdfaSample("artifacts/occupied");

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        repo.Renders.ShouldBe(0, "nothing is rendered into a destination that could not be prepared");
        stdout.ShouldBeEmpty("a refused run prints no table");
        stderr.ShouldContain("harness " + Verbs.PdfaSampleVerb + ": could not clear 'artifacts/occupied'");
        File.ReadAllText(occupied).ShouldBe(OperatorsFile);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("artifacts/occupied")]
    public void The_dispatcher_routes_the_verb_and_hands_it_its_out_and_its_default_profile(
        string? outputDirectory)
    {
        // Every row above calls PdfaSampleRun.ExecuteAsync directly, so none of them touches
        // Program's own `pdfa-sample` arm. PageCountVerbTests and ScoreVerbTests close the same gap
        // for their verbs. Here it is sharper, because Program.PdfaSample builds the options record
        // positionally out of two strings: `--out` and `--profile` swapped, or a default dropped,
        // compiles and leaves every row above green.
        //
        // The run is over the synthetic repository rather than the committed one. The default
        // profile is `ofl-only`, and whether the committed lock verifies depends on whether this box
        // has fetched it; the synthetic lock is true of its own directory everywhere. The
        // destination is a FILE, so the run stops at the clear. By then the declaration, the corpus,
        // the tier guard and the profile have all been passed, and the real engine the dispatcher
        // hands this verb has not been started.
        using SyntheticRepo repo = Ready();
        string destination = outputDirectory ?? PdfaSampleRun.DefaultOutputDirectory;
        string occupied = Occupy(repo, destination);

        string[] args = outputDirectory is null
            ? [Verbs.PdfaSampleVerb, Verbs.RepoRootOption, repo.Root]
            : [Verbs.PdfaSampleVerb, Verbs.OutOption, outputDirectory, Verbs.RepoRootOption, repo.Root];

        ToolRun run = TestCorpus.Run(args);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure, run.Stderr);
        run.Stdout.ShouldBeEmpty("a refused run prints no table");

        // The route reached the run, the run was handed this destination, and the profile it was
        // handed is one this repository locks. A swapped pair would have refused at the profile
        // instead, with the destination named as a profile that does not exist.
        run.Stderr.ShouldContain(
            "harness " + Verbs.PdfaSampleVerb + ": could not clear '" + destination + "'");
        run.Stderr.ShouldNotContain("FNT", Case.Sensitive);
        run.Stderr.ShouldNotContain("is not in fontProfiles", Case.Sensitive);
        File.ReadAllText(occupied).ShouldBe(OperatorsFile);
    }

    [Fact]
    public void The_dispatcher_hands_the_verb_the_profile_it_was_given()
    {
        // The other string in the options record. `ms-fonts` is a profile FS-13 §2.5 defines and
        // this repository does not run, so the run refuses at the profile and names the profile it
        // was asked for. It refuses before the destination is touched, which is the order
        // ExecuteAsync fixes. If the run were handed the destination in the profile's place, it
        // would name that as an unknown profile instead.
        using SyntheticRepo repo = Ready();
        Occupy(repo, "artifacts/occupied");

        ToolRun run = TestCorpus.Run(
            Verbs.PdfaSampleVerb,
            Verbs.ProfileOption,
            "ms-fonts",
            Verbs.OutOption,
            "artifacts/occupied",
            Verbs.RepoRootOption,
            repo.Root);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure, run.Stderr);
        run.Stdout.ShouldBeEmpty("a refused run prints no table");
        run.Stderr.ShouldContain("profile 'ms-fonts' is not in fontProfiles");
        run.Stderr.ShouldNotContain("could not clear", Case.Sensitive);
    }

    /// <summary>Puts an operator's file where a run's destination directory would go.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="relative">The destination, repo-relative and forward-slashed.</param>
    /// <returns>The file's absolute path.</returns>
    private static string Occupy(SyntheticRepo repo, string relative)
    {
        string occupied = Path.Combine(repo.Root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(occupied)!);
        File.WriteAllText(occupied, OperatorsFile);
        return occupied;
    }

    /// <summary>
    /// An engine stand-in that renders every entry the way the pair adapter does, except
    /// <see cref="Second"/>, which it reports as rendered and leaves in the state a row names.
    /// </summary>
    /// <param name="repo">The repository whose render count it keeps.</param>
    /// <param name="whole">A whole committed PDF, which is what a finished render writes.</param>
    /// <param name="exitCode">What it exits with for <see cref="Second"/>.</param>
    /// <param name="leaves">What it leaves at <see cref="Second"/>'s document path.</param>
    private sealed class LeavingAdapter(SyntheticRepo repo, byte[] whole, int exitCode, string leaves)
        : ICandidateAdapter
    {
        /// <summary>What it writes to stderr for the entry it leaves unfinished.</summary>
        internal const string Said = "the stand-in engine stopped before the document was whole";

        public string Name => SyntheticRepo.EngineName;

        public string Version => SyntheticRepo.EngineVersion;

        public string CacheIdentity => "synthetic:leaving";

        public Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct)
        {
            repo.CountRender();

            // The entry directory's name is the corpus id (FS-13 §1.2), the same reading the pair
            // adapter takes.
            string id = Path.GetFileName(Path.GetDirectoryName(xlsxPath)!);
            if (!string.Equals(id, Second, StringComparison.Ordinal))
            {
                File.WriteAllBytes(pdfOutPath, whole);
                return Reported(0, string.Empty);
            }

            if (string.Equals(leaves, EmptyFile, StringComparison.Ordinal))
            {
                File.WriteAllBytes(pdfOutPath, []);
            }
            else if (string.Equals(leaves, WholeDocument, StringComparison.Ordinal))
            {
                File.WriteAllBytes(pdfOutPath, whole);
            }

            return Reported(exitCode, Said);
        }

        // A compat report on every render, the unfinished one included. Without one the verb refuses
        // as HRN020 before it looks at the document, which is a different row's check.
        private static Task<AdapterResult> Reported(int exit, string diagnostics) =>
            Task.FromResult(
                new AdapterResult(exit, SyntheticRepo.EngineName, SyntheticRepo.EngineVersion, null, diagnostics)
                {
                    Report = CompatReportFacts.Empty,
                });
    }
}
