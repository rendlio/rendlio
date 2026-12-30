namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness pagecount</c>: the rubric-signature gate in front of it, and step 3's
/// per-sheet comparison behind it.
/// </summary>
/// <remarks>
/// <para>The same two-world arrangement <see cref="ScoreVerbTests"/> uses, and for the same reason.
/// The signature-refusal row runs against a <em>synthetic</em> repository whose
/// <c>rubric.signedDate</c> is null — the committed one was signed on 2026-11-27 (RE-1144), so that
/// arm is only reachable on a repository built to have it — and proves the refusal happens before
/// the engine is asked for anything. The measuring rows run against a synthetic repository in a
/// temp directory too: a prepared oracle sidecar, a prepared compat report, and an attestation that
/// is true of nothing outside it.</para>
/// <para>What is asserted is the verb's own contract — which files it counts, what it prints, what
/// it refuses, and which of FS-13 §4.2's three exit codes each outcome takes. The pairing rule
/// itself is <c>SheetPageCountTests</c>' in <c>tests/Rendlio.Harness</c>, against the committed
/// fixture.</para>
/// </remarks>
public sealed class PageCountVerbTests
{
    private const string Id = "PUB-0001";
    private const string Pair = SyntheticRepo.IdenticalPair;

    [Fact]
    public async Task It_refuses_an_unsigned_rubric_before_the_engine_is_asked_for_anything()
    {
        // A synthetic repository with signedDate null — which is what keeps this arm reachable now
        // that the committed configuration is signed (RE-1144). A C-SHEET-PAGE-COUNT is a RUBRIC
        // §3.1 CRITICAL about a corpus file, and §3.1's gate forbids PRODUCING one — so the refusal
        // has to land ahead of the render, not in front of the printing.
        using var repo = new SyntheticRepo(signed: false);
        repo.SheetPagesOf[Id] = [new OracleSheetPages("Summary", true, 2)];
        repo.WriteEntry(Id, Pair);

        (int exit, string stdout, string stderr) = await repo.PageCount();

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Renders.ShouldBe(0, "the gate is checked before any candidate is rendered");
        stderr.ShouldContain("rubric");
        stdout.ShouldBeEmpty("a refused run prints no table");
    }

    [Fact]
    public async Task A_sheet_whose_counts_differ_is_reported_by_name_and_fails_the_gate()
    {
        using var repo = new SyntheticRepo(signed: true);

        // Totals agree at 6 and the sheets do not: the case the document-level rule cannot see, and
        // the reason the per-sheet comparison exists at all. Set before the entry is written,
        // because the sidecar is written with it.
        repo.SheetPagesOf[Id] =
        [
            new OracleSheetPages("Summary", true, 2),
            new OracleSheetPages("Detail", true, 4),
        ];
        repo.WriteEntry(Id, Pair);
        repo.ReportOf[Id] = CompatReportFacts.Empty with
        {
            Sheets =
            [
                new ReportedSheet("Summary", 0, true, 3),
                new ReportedSheet("Detail", 1, true, 3),
            ],
        };

        (int exit, string stdout, string stderr) = await repo.PageCount();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stdout.ShouldContain("sheet 'Summary': oracle prints 2 page(s), candidate prints 3");
        stdout.ShouldContain("sheet 'Detail': oracle prints 4 page(s), candidate prints 3");
        stdout.ShouldContain("2 " + FindingCodes.SheetPageCount + ".");

        // The document-level code is step 3's other half and is measured over the two rasters, which
        // this verb never opens. A run that emitted it from the engine's own page count would be
        // reporting a page-count mismatch on a file whose totals agree.
        stdout.ShouldNotContain(FindingCodes.PageCount + ":");

        // Both columns' sums, labelled as sums — not as document page counts.
        stdout.ShouldContain("= total  6/6 over 2 sheets compared");
    }

    [Fact]
    public async Task Every_sheet_agreeing_is_exit_zero_and_a_table_that_says_what_it_compared()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.SheetPagesOf[Id] =
        [
            new OracleSheetPages("Summary", true, 2),

            // Hidden on the oracle side with a page count that is nothing like the candidate's:
            // compared, it would be the only finding in this run, so the row's exit 0 is what says
            // the exclusion happened.
            new OracleSheetPages("Scratch", false, 9),
        ];
        repo.WriteEntry(Id, Pair);
        repo.ReportOf[Id] = CompatReportFacts.Empty with
        {
            Sheets =
            [
                new ReportedSheet("Summary", 0, true, 2),
                new ReportedSheet("Scratch", 1, false, 0),
            ],
        };

        (int exit, string stdout, string stderr) = await repo.PageCount();

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("1 file(s) compared, 0 " + FindingCodes.SheetPageCount + ".");

        // A run that compared nothing would also report zero findings, so the count of compared
        // sheets is what tells the two apart.
        stdout.ShouldContain("= total  2/2 over 1 sheet compared");
        stdout.ShouldContain("? Scratch  candidate only");
    }

    [Fact]
    public async Task A_v1_sidecar_is_reported_and_not_counted_as_agreement()
    {
        // No SheetPagesOf entry, so SyntheticRepo writes the nine-field sidecar FS-13 §2.2 rule 3's
        // amendment keeps readable. This verb's whole output is the per-sheet comparison, so a file
        // with nothing on the oracle side must not print as a file whose sheets all agreed.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, Pair);
        repo.ReportOf[Id] = CompatReportFacts.Empty with
        {
            Sheets = [new ReportedSheet("Summary", 0, true, 2)],
        };

        (int exit, string stdout, string stderr) = await repo.PageCount();

        // Exit 1, which is `score`'s reading of FS-13 §4.2's ladder for an error-severity
        // diagnostic: exit 2 is what a run takes when it looked at nothing — a corpus with no
        // entries, an unpinned build, an unsigned rubric — and this run read the file and found it
        // unusable.
        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain("HRN005");
        stderr.ShouldContain(OracleRecord.SheetPagesField);

        // The table is printed and says it counted nothing, which is the half that matters: a
        // v1 sidecar must never read as a file whose sheets all agreed.
        stdout.ShouldContain("0 file(s) compared, 0 " + FindingCodes.SheetPageCount + ".");
        stdout.ShouldNotContain(Id);
    }

    [Fact]
    public async Task A_candidate_that_rendered_nothing_takes_its_own_code_and_not_the_sidecars()
    {
        // The oracle side is fine and the candidate side is missing, which is the opposite of the
        // row above — and a corpus workbook this engine exits non-zero on is the tree's state today,
        // so this is a likely path for the first real run rather than a corner. HRN005's fixed text
        // is "meta.yaml missing or invalid for {path}", so reporting it here would put an
        // error-severity claim on a file that is fine and send the operator to the wrong one;
        // HRN020 exists for this, and FS-13 §7's pagecount amendment names both.
        using var repo = new SyntheticRepo(signed: true);
        repo.SheetPagesOf[Id] = [new OracleSheetPages("Summary", true, 2)];
        repo.WriteEntry(Id, Pair);
        repo.ReportOf[Id] = CompatReportFacts.Empty with
        {
            Sheets = [new ReportedSheet("Summary", 0, true, 2)],
        };
        repo.RenderExitCode = 4;

        (int exit, string stdout, string stderr) = await repo.PageCount();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain("HRN020");
        stderr.ShouldContain("exit 4");
        stderr.ShouldNotContain("HRN005", Case.Sensitive);
        stderr.ShouldNotContain("meta.yaml", Case.Sensitive);

        // And the file is not counted: a candidate with no sheets[] must not read as a file whose
        // sheets all agreed, exactly as a v1 sidecar must not.
        stdout.ShouldContain("0 file(s) compared, 0 " + FindingCodes.SheetPageCount + ".");
    }

    [Fact]
    public async Task A_cancelled_token_is_answered_before_the_first_file_is_rendered()
    {
        // ExecuteAsync documents OperationCanceledException and a corpus run is the long one, so the
        // per-file loop is where a Ctrl-C has to land — not at the end of the tree, and not after a
        // render this run will never read. The same assertion RunVerbTests makes of the nightly.
        using var repo = new SyntheticRepo(signed: true);
        repo.SheetPagesOf[Id] = [new OracleSheetPages("Summary", true, 2)];
        repo.WriteEntry(Id, Pair);

        await Should.ThrowAsync<OperationCanceledException>(
            () => repo.PageCount(new CancellationToken(canceled: true)));

        repo.Renders.ShouldBe(0, "the token is checked before the candidate is rendered");
    }

    [Fact]
    public void The_committed_config_refuses_a_run_driven_through_the_verb_dispatcher()
    {
        // Every row above calls PageCountRun.ExecuteAsync directly, so none of them touches
        // Program's own `pagecount` arm: a dispatcher that never routed the verb — or routed it and
        // dropped the outcome's exit code — would leave this whole file green while
        // `harness pagecount` did nothing at all. ScoreVerbTests holds `score` the same way.
        //
        // No --profile, so this also runs on DefaultPageCountProfile — `ms-fonts`, whose fonts are in no
        // clone. The checkout below has none either, so the refusal is the same on every machine.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry(Id);

        ToolRun run = TestCorpus.Run(
            "pagecount", "--corpus", corpus.Root, "--repo-root", corpus.CheckoutWithoutFonts());

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty("a refused run prints no table");

        // It refused on the signature until 2026-11-27 and this row asserted that. RUBRIC §12 was
        // signed (RE-1144) and the oracle build pinned at the rig's commissioning (RE-1143), so
        // what refuses now is the font profile behind both — asserted together with the absence of
        // the two cleared gates, because the exit code alone cannot tell the three apart.
        run.Stderr.ShouldNotContain("RUBRIC §12", Case.Sensitive);
        run.Stderr.ShouldNotContain("rubric.signedDate", Case.Sensitive);
        run.Stderr.ShouldNotContain("pins no oracle build", Case.Sensitive);
        run.Stderr.ShouldContain("FNT001");
        run.Stderr.ShouldContain(Program.DefaultPageCountProfile);
    }

    [Fact]
    public void An_id_no_entry_carries_is_an_infrastructure_error()
    {
        // The one row that reads `--ids` end to end. Program.PageCount is what carries the parsed
        // list from the command line into the run, and nothing else exercises that argument —
        // SyntheticRepo hands the option null — so dropping the plumbing would make
        // `pagecount --ids PUB-0001` silently count the whole corpus.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry(Id);

        ToolRun run = TestCorpus.Run(
            "pagecount",
            "--ids",
            "PUB-9999",
            "--corpus",
            corpus.Root,
            "--repo-root",
            TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no corpus entry is called PUB-9999");

        // And ahead of the rubric gate, which is the order the verb fixes: a command line that named
        // nothing is answered before a run that could not have happened anyway is refused.
        run.Stderr.ShouldNotContain("rubric.signedDate");
    }

    [Fact]
    public void An_empty_tree_is_an_infrastructure_error_rather_than_a_clean_run()
    {
        // FS-13 §4.2's exit 2 and not exit 0: a run that looked at nothing must never report that
        // nothing is wrong, which is the rule `validate`, `intake`, `oracle-export` and `score`
        // share. Exit 0 here would make the cheap gate green on a mistyped --corpus.
        using var corpus = new TestCorpus();

        ToolRun run = TestCorpus.Run(
            "pagecount", "--corpus", corpus.Root, "--repo-root", TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("there is nothing to count");
    }

    [Fact]
    public void The_verb_takes_profile_as_an_option_rather_than_a_requirement()
    {
        // FS-13 §7's row writes `--profile` inside square brackets: a page count is not a
        // font-profile measurement. `--ids` is optional on `score` too, and both are read from the
        // table rather than from a per-verb branch in the parser.
        Verb verb = Verbs.Find(Verbs.PageCountVerb).ShouldNotBeNull();

        verb.Implemented.ShouldBeTrue();
        verb.Options.Single(option => option.Name == Verbs.ProfileOption).Required.ShouldBeFalse();
        verb.Options.Single(option => option.Name == Verbs.IdsOption).Arity.ShouldBe(OptionArity.List);
        verb.ExactlyOneOf.ShouldBeEmpty();
    }
}
