using static Rendlio.Harness.Cli.Tests.ScoreVerbCorpus;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>One file that throws, hangs or is too big, and the files after it: they are scored all the same.</summary>
public sealed class ScoreVerbOneBadFileTests
{
    /// <summary>
    /// One file that throws inside FS-13 §3 does not cost the files after it: the run scores them,
    /// names the one with no verdict, and takes §4.2's exit 2.
    /// </summary>
    /// <remarks>
    /// <para><strong>Measured, not hypothetical.</strong> On 2026-12-04 a full-corpus
    /// <c>harness score</c> over the 360-entry public mirror met a page pdfium would not allocate,
    /// took a bare <c>System.Exception</c> out of <c>PDFtoImage</c>, and ended at exit 2 on the
    /// sixtieth id — which left every id after it unscored, with no verdict and no partial
    /// aggregate. FS-13 §4.2's nightly gate runs the same pipeline, so a corpus holding one such
    /// file could not be gated at all. <c>PdfRaster</c>'s budget closes the cause this one had; this
    /// row is about the class, so what it injects is a throw the loop has no branch for.</para>
    /// <para><strong>Exit 2 and not 1.</strong> The run did not measure part of the corpus, so it has
    /// not gated it — a gate failure would say the corpus was judged and found wanting. It is the
    /// code every other refusal upstream of the corpus speaking already takes.</para>
    /// <para><strong>And the aggregate is still written.</strong> Withholding the bands of the files
    /// that did score would make the one crash cost the whole report a second time, which is the
    /// failure this row exists to end rather than to relocate.</para>
    /// </remarks>
    [Fact]
    public async Task One_file_that_throws_does_not_stop_the_files_after_it()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true);
        repo.WriteEntry(SecondId, IdenticalPair, oracle: true);
        repo.WriteEntry(ThirdId, IdenticalPair, oracle: true);
        repo.ThrowOnRenderOf.Add(SecondId);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitInfrastructure, stderr);

        // THE ASSERTION. The corpus is walked in id order, so the third file is the one a run that
        // died on the second would never have reached: its `score.json` on disk is the proof that
        // the loop carried on, and it is proof no stream assertion can give.
        File.Exists(repo.RunFile(ThirdId, ScoreDocument.FileName)).ShouldBeTrue();
        repo.Renders.ShouldBe(3);

        // Two files scored out of three, and the aggregate says two rather than three or nothing.
        stdout.ShouldContain("band A: 2 files");
        stdout.ShouldContain("  " + Id + " band A");
        stdout.ShouldContain("  " + ThirdId + " band A");
        stdout.ShouldNotContain("  " + SecondId + " band");

        // The file with no verdict is named where it happened and again in the run's own summary,
        // so neither a reader scrolling to the end nor one reading the log in order can miss it.
        stderr.ShouldContain(
            "harness score: " + SecondId + " ended FS-13 §3 with an unhandled System.Exception, so"
                + " the file has no verdict. The run continues to the next id and exits 2 (FS-13"
                + " §4.2: infrastructure error).");
        stderr.ShouldContain("  System.Exception: Unable to allocate pixels for the bitmap.");
        stderr.ShouldContain(
            "harness score: 1 file could not be measured and has no verdict: " + SecondId
                + ". The reason for each is on the line above that names it.");
    }

    /// <summary>
    /// A cancellation raised inside FS-13 §3 is <em>not</em> contained: it ends the run, and the run
    /// reports no verdict at all.
    /// </summary>
    /// <remarks>
    /// <para><strong>The seam that survives a throw has to not survive this one</strong>, and its
    /// exception filter is the whole of the difference. A cancelled run is the caller's decision
    /// about the run rather than a fact about a document, so there is nothing to say about the file
    /// it interrupted and nothing to say about the files after it — whereas a contained
    /// cancellation would walk the rest of the corpus, cancel on each, and come back with an exit
    /// code and a list of files it "could not measure", which reads as a run that finished.</para>
    /// <para><strong>Not the same drive as the cancelled nightly's row.</strong> That one starts
    /// with an already-cancelled token, so the scheduled task never enters §3 and this filter is
    /// never reached; here the pipeline is entered and the cancellation is raised inside it, which is the
    /// only way to the branch. Widening the filter to a bare <c>catch (Exception)</c> — the one edit
    /// it exists to forbid — turns the throw below into exit 2 and reddens this row alone.</para>
    /// </remarks>
    [Fact]
    public async Task A_cancellation_inside_the_pipeline_ends_the_run_rather_than_being_contained()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true);
        repo.WriteEntry(SecondId, IdenticalPair, oracle: true);
        repo.WriteEntry(ThirdId, IdenticalPair, oracle: true);
        repo.CancelOnRenderOf.Add(SecondId);

        await Should.ThrowAsync<OperationCanceledException>(() => repo.Score());

        // THE ASSERTION, and it is the crash row's read backwards: there, the third id's document on
        // disk is the proof the loop went on. Here its absence is the proof the loop stopped, which
        // is what a contained cancellation would have got wrong.
        File.Exists(repo.RunFile(ThirdId, ScoreDocument.FileName)).ShouldBeFalse();
        repo.Renders.ShouldBe(2);
    }

    /// <summary>
    /// One file that outlasts FS-13 §3's per-file budget does not cost the files after it either:
    /// the run abandons it, records <c>HRN024</c>, scores the rest and takes §4.2's exit 2.
    /// </summary>
    /// <remarks>
    /// <para><strong>The other half of the same measured failure, and the half no throw can
    /// model.</strong> The 2026-12-04 mirror run produced two presentations of one fault: a page the
    /// allocator refused, which threw (the row above), and a page that simply never came back — a
    /// nightly was still on <c>PUB-0289</c> twenty-five minutes later, with nothing to stop it. A
    /// run that never returns has no verdict, no aggregate and no exit code at all, which is worse
    /// than the crash rather than milder, and it is why FS-13 <c>OPEN-37</c> gives §3 a budget.</para>
    /// <para><strong>The fixture blocks WITHOUT observing its token</strong>, because that is what
    /// the real call does — <c>PDFtoImage</c>'s <c>Conversion.ToImage</c> takes no
    /// <see cref="CancellationToken"/>, so a block that unwound the moment the loop gave up would
    /// assert a cooperation the budget cannot rely on. What the run therefore has to do, and what
    /// this row measures, is stop waiting rather than stop the work.</para>
    /// <para><strong>Exit 2, for the crash row's reason</strong>, and the budget is the run's
    /// patience rather than a verdict about the document: the file is not measured on either side,
    /// so it takes no band, no finding and no <c>score.json</c>.</para>
    /// </remarks>
    [Fact]
    public async Task One_file_that_outlasts_its_budget_does_not_stop_the_files_after_it()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true);
        repo.WriteEntry(SecondId, IdenticalPair, oracle: true);
        repo.WriteEntry(ThirdId, IdenticalPair, oracle: true);
        repo.BlockOnRenderOf.Add(SecondId);

        // A budget a sixth of the block — far enough under it that the run cannot still be waiting
        // when the assertions below are made, and far enough OVER a healthy file's own cost that the
        // two identical pairs beside it are not timed out as well. That second bound is the one that
        // bites and it has been measured rather than guessed: `SyntheticRepo.ShortBudget`'s remarks
        // record both drafts that were too small and what each one did. The shipped figure is
        // `RunBudget.PerFile`, and a suite that waited fifteen minutes out would not be run — which
        // is why `ExecuteAsync` takes the budget at all.
        (int exit, string stdout, string stderr) = await repo.Score(SyntheticRepo.ShortBudget);

        exit.ShouldBe(Program.ExitInfrastructure, stderr);

        // THE ASSERTION, and it is the crash row's: the third id is the one a run still stuck on the
        // second could never have reached, and its `score.json` on disk is the proof the loop moved.
        File.Exists(repo.RunFile(ThirdId, ScoreDocument.FileName)).ShouldBeTrue();

        // And no `score.json` for the abandoned one. A run that gave up on a file must not have left
        // a document behind claiming it measured it.
        File.Exists(repo.RunFile(SecondId, ScoreDocument.FileName)).ShouldBeFalse();

        stdout.ShouldContain("band A: 2 files");
        stdout.ShouldNotContain("  " + SecondId + " band");

        // HRN024 names the file and the budget — and the budget in the message is the one this run
        // was given, so a message that printed the shipped constant instead would be red here.
        stderr.ShouldContain(
            "HRN024: Scoring budget exceeded for " + SecondId + ": FS-13 §3 was still running after"
                + " the 20 s budget");
        stderr.ShouldContain(
            "harness score: 1 file could not be measured and has no verdict: " + SecondId + ".");

        // NOT the crash wording. The two reasons share a consequence and a list, and the line that
        // names each file is where they are told apart.
        stderr.ShouldNotContain(SecondId + " ended FS-13 §3 with an unhandled");
    }

    /// <summary>
    /// A file whose candidate page is past the raster budget gets HRN023 and no <c>score.json</c> at
    /// all — never a band, and never a row in the aggregate (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <remarks>
    /// <para>The outcome the pipeline's own row cannot show. <c>DiffPipelineTests</c> proves the run
    /// state carries the refusal and no finding; what a reader of a scoring run sees is decided
    /// here, and the failure mode being closed is a specific one: a finding-free state reads band A
    /// under RUBRIC §6, so a verb that composed step 6 anyway would write a clean score for a file
    /// nobody measured. It would fail the run on the error-severity diagnostic — and it would fail
    /// while publishing a band A, which is worse than failing.</para>
    /// <para>Exit 1 and not 2, matching <c>HRN015</c>, which FS-13 <c>OPEN-22</c> settled the same
    /// way for a text layer the reader refuses. Whether either should be §4.2's exit 2 instead is
    /// the half both rows leave open; what is not open is that a file with no verdict cannot leave a
    /// run reporting exit 0.</para>
    /// </remarks>
    [Fact]
    public async Task A_candidate_past_the_raster_budget_is_not_scored_and_gets_no_band()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true);
        repo.WriteEntry(SecondId, IdenticalPair, oracle: true);
        repo.OversizedCandidateOf.Add(Id);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitGateFailure, stderr);

        // Not measured: no document on disk for it, and no row anywhere in the verdict block.
        File.Exists(repo.RunFile(Id, ScoreDocument.FileName)).ShouldBeFalse();
        stdout.ShouldNotContain(Id + " band");
        stdout.ShouldContain("band A: 1 file");

        // The second file is scored, which is what makes the first one's absence a refusal of that
        // file rather than a run that stopped.
        File.Exists(repo.RunFile(SecondId, ScoreDocument.FileName)).ShouldBeTrue();
        stdout.ShouldContain("  " + SecondId + " band A");

        // The diagnostic names the document, the page and the extent. This repository lives in a temp
        // directory, so the document is named with the folder it lies in, which is the id, and nothing
        // above it: such a line can end in the published table.
        stderr.ShouldContain(
            "HRN023: Raster budget exceeded for " + Id + "/candidate.pdf page 1: 30000 x 30000 px exceed the ");
        stderr.Split('\n')
            .Where(static line => line.Contains("candidate.pdf", StringComparison.Ordinal))
            .ShouldAllBe(line => !line.Contains(repo.Root, StringComparison.Ordinal));

        // And the reason under it, which is where the run says what the ceiling was and what it
        // therefore did not do.
        stderr.ShouldContain("  FS-13 OPEN-36: page 1 of ");
        stderr.ShouldContain("no score.json is emitted for it");
    }

    /// <summary>
    /// An oracle sidecar that will not open is an HRN005 and not an exception out of the loop.
    /// </summary>
    /// <remarks>
    /// <para><strong>The gap.</strong> <c>Oracle</c> reads its sidecar with a bare
    /// <c>File.ReadAllText</c> and has no existence check at all, and it runs BEFORE
    /// <c>ScoreOneAsync</c>'s guarded region — deliberately before it, because the adapter factory
    /// between the two is a run-wide invariant that must not be contained. So the read throwing was
    /// the very failure this WI exists to end, arriving by a second route: one entry whose per-entry
    /// input will not open, costing every entry after it.</para>
    /// <para><strong>Driven with the file simply absent</strong>, which is what <c>Oracle</c>'s own
    /// comment already anticipates — "reaching here means the file moved under the run" — and is
    /// the one form of it a fixture can produce on both platforms. A LOCKED file is the shape an
    /// operator meets more often and is deliberately not used: <c>docs/DEVELOPMENT.md</c> §6 row
    /// 4 is that Windows refuses a read against a held handle where Linux simply succeeds, so a row
    /// built on one would pass here and fail on the runner. <c>Meta</c>'s read is the same helper
    /// and is reachable only by a genuine race, its <c>File.Exists</c> having answered the ordinary
    /// absent case a line earlier; this row is what pins the helper for both.</para>
    /// <para><strong>Error, not exit 2.</strong> HRN005's documented subject is a sidecar that is
    /// "missing, unreadable, or violates a §1.3 rule", so an unreadable one is reported exactly as
    /// an unparseable one — at error severity, which fails the run without ending it. The run
    /// reached this entry and has an answer about it: its input does not read.</para>
    /// </remarks>
    [Fact]
    public void An_oracle_sidecar_that_will_not_open_is_reported_rather_than_thrown()
    {
        var baseline = new OracleBaseline("16.0.19029.20144", "MEC");
        using var oracleRoot = new TempDirectory();

        // The build's tree exists and the sidecar inside it does not, which is the state the backlog
        // classified this entry as Exported from and something then moved. A missing TREE would be a
        // different case and is already HRN002's.
        Directory.CreateDirectory(Path.Combine(oracleRoot.Path, baseline.Directory));

        using var stderr = new StringWriter();

        // No throw is half the assertion, and `Should.NotThrow` is not how it is stated: the value
        // coming back null is what makes the caller skip this entry and go on to the next.
        ScoreRun.Oracle(oracleRoot.Path, baseline, Id, stderr).ShouldBeNull();

        string written = stderr.ToString();
        written.ShouldContain("HRN005");
        written.ShouldContain(Id + ".oracle.json");

        // The exception TYPE and not its message: `Exception.Message` is localised by the BCL, so a
        // log keyed on it would read differently on a runner in another language.
        written.ShouldContain("System.IO.FileNotFoundException");
    }
}
