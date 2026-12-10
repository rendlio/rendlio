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
}
