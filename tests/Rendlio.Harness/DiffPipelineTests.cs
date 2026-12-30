using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 steps 1–3, over the two <c>spec/fixtures/HARNESS/</c> pairs whose whole content is
/// steps 2–3, and over the exit-code ladder step 1 maps.
/// </summary>
/// <remarks>
/// <para>The two fixture rows are asserted <em>from their own committed
/// <c>expected.score.json</c></em> rather than from literals repeated here: FS-13 §Fixtures fixes
/// what each pair must conclude, the tree README §3 fixes the fragment's shape, and a test that
/// restated those values would be checking this file against itself.</para>
/// <para>Step 1 is exercised with a fake adapter for the ladder — a real render cannot be made to
/// exit 4 or 5 on demand — and with the real binary in <c>RendlioSheetsCliTests</c>. The two halves
/// are deliberately separate: this one is about what the run state records for each exit code, that
/// one about whether the command line reaches a real engine at all.</para>
/// </remarks>
public sealed class DiffPipelineTests
{
    /// <summary>The pins a fake render is recorded under; no file is opened with them.</summary>
    private static CandidateRenderOptions Options { get; } =
        new("fr-FR", new DateOnly(2000, 1, 1), "ofl-only", "/fonts/ofl-only");

    /// <summary>
    /// FS-13 §Fixtures row 1 — the whole pipeline on byte-identical PDFs — as far as steps 2–3 go.
    /// </summary>
    [Fact]
    public async Task The_identical_pair_reaches_step_4_with_no_findings_and_band_A()
    {
        var expected = ExpectedFragment.Read(HarnessPairs.IdenticalPair);
        DiffPipelineState state = await RunPair(HarnessPairs.IdenticalPair);

        state.CorpusId.ShouldBe(HarnessPairs.IdenticalPair);

        // Step 1 was skipped: a HARNESS pair has no workbook (FS-13 §Fixtures), so there is nothing
        // to render and no exit code to record. That is the step-1-skippable path, run by the
        // fixture rather than described.
        state.Candidate.ShouldBeNull();

        PageCounts pages = state.Pages.ShouldNotBeNull();
        pages.Oracle.ShouldBe(expected.OraclePages);
        pages.Candidate.ShouldBe(expected.CandidatePages);
        pages.Match.ShouldBeTrue();

        state.StepsSkipped.ShouldBe(expected.StepsSkipped);
        state.ReachedRegionAnalysis.ShouldBeTrue();
        state.Findings.ShouldBeEmpty();
        state.Diagnostics.ShouldBeEmpty();
        state.Verdict.Band.ShouldBe(expected.Band);
        state.Verdict.Acceptable.ShouldBe(expected.Acceptable);
        expected.TotalFindings.ShouldBe(0);

        // The pairs steps 4-5 read, and the media-box delta step 5's drift rule takes. Both halves
        // of this pair are byte-identical PDFs, so the delta is zero and the grayscale planes are
        // equal — which is what makes the fragment's own `ssimPerPage: exactly 1.0` reachable.
        state.Pairs.Count.ShouldBe(pages.Oracle);
        state.MediaBoxDeltas.Count.ShouldBe(pages.Oracle);
        state.MediaBoxDeltas.ShouldAllBe(static delta => delta.IsZero);
        state.Pairs[0].Candidate.Gray.ToArray().ShouldBe(state.Pairs[0].Oracle.Gray.ToArray());
    }

    /// <summary>
    /// FS-13 §Fixtures row 2 — step 3's early exit.
    /// </summary>
    /// <remarks>
    /// FS-13 §3 step 3: "oraclePages != candidatePages → finding C-PAGE-COUNT (CRITICAL), verdict
    /// band D, skip steps 4-5, emit score.json." Every clause of that sentence is a line below, and
    /// the fragment's <c>forbiddenCodes</c> is what rules out the plausible misreading — that a
    /// document one page short would be reported as missing text.
    /// </remarks>
    [Fact]
    public async Task The_pagecount_mismatch_pair_is_a_single_critical_and_skips_steps_4_and_5()
    {
        var expected = ExpectedFragment.Read(HarnessPairs.PageCountMismatch);
        DiffPipelineState state = await RunPair(HarnessPairs.PageCountMismatch);

        PageCounts pages = state.Pages.ShouldNotBeNull();
        pages.Oracle.ShouldBe(expected.OraclePages);
        pages.Candidate.ShouldBe(expected.CandidatePages);
        pages.Match.ShouldBeFalse();

        state.StepsSkipped.ShouldBe(expected.StepsSkipped);
        state.ReachedRegionAnalysis.ShouldBeFalse();

        state.Findings.Count.ShouldBe(expected.TotalFindings.ShouldNotBeNull());
        state.Findings
            .Where(static finding => finding.Severity == FindingSeverity.Critical)
            .Select(static finding => finding.Code)
            .Distinct(StringComparer.Ordinal)
            .ShouldBe(expected.CriticalCodes);
        state.Findings
            .Where(static finding => finding.Severity == FindingSeverity.Major)
            .Select(static finding => finding.Code)
            .Distinct(StringComparer.Ordinal)
            .ShouldBe(expected.MajorCodes);

        foreach (string forbidden in expected.ForbiddenCodes)
        {
            state.Findings.ShouldNotContain(finding => string.Equals(finding.Code, forbidden, StringComparison.Ordinal));
        }

        state.Verdict.Band.ShouldBe(expected.Band);
        state.Verdict.Acceptable.ShouldBe(expected.Acceptable);

        // No page was paired, so no media-box delta exists — pairing is what produces one, and
        // RasterPairing refuses an unequal count rather than pairing a common prefix.
        state.Pairs.ShouldBeEmpty();
        state.MediaBoxDeltas.ShouldBeEmpty();

        // The finding says which counts it saw. RUBRIC §1.3 asks that every cited finding be
        // reproducible, and "page count mismatch" without the two numbers is not.
        state.Findings[0].Detail.ShouldContain("oracle has 2 page(s)");
        state.Findings[0].Detail.ShouldContain("candidate has 1");
        state.Findings[0].Page.ShouldBeNull();
    }

    /// <summary>
    /// FS-10 §4's scripting contract, as step 1 reads it: <c>exit &lt;= 2</c> ⇒ the document exists.
    /// </summary>
    /// <param name="exitCode">The exit code the engine returned.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task An_exit_of_0_1_or_2_is_a_document_and_the_pipeline_carries_on(int exitCode)
    {
        DiffPipelineState state = await RunWorkbook(HarnessPairs.IdenticalPair, exitCode);

        CandidateRenderRecord candidate = state.Candidate.ShouldNotBeNull();
        candidate.ExitCode.ShouldBe(exitCode);
        candidate.DocumentExists.ShouldBeTrue();
        candidate.EngineName.ShouldBe("Rendlio Sheets");
        candidate.EngineVersion.ShouldBe("9.9.9");
        candidate.CanonicalOptionsJson.ShouldBe("{\"culture\":\"fr-FR\"}");

        // Steps 2 and 3 ran over the document the fake adapter left behind.
        state.StepsSkipped.ShouldBeEmpty();
        state.Pages.ShouldNotBeNull().Match.ShouldBeTrue();
        state.Verdict.Band.ShouldBe('A');
    }

    /// <summary>
    /// FS-13 §3 step 1: "Exit code 3/4/5 → finding <c>C-RENDER-FAIL</c> (CRITICAL), emit
    /// <c>score.json</c> with band D, stop for this file."
    /// </summary>
    /// <param name="exitCode">The exit code the engine returned.</param>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task An_exit_of_3_4_or_5_is_c_render_fail_band_D_and_a_stop(int exitCode)
    {
        DiffPipelineState state = await RunWorkbook(HarnessPairs.IdenticalPair, exitCode);

        CandidateRenderRecord candidate = state.Candidate.ShouldNotBeNull();
        candidate.ExitCode.ShouldBe(exitCode);
        candidate.DocumentExists.ShouldBeFalse();

        state.Findings.Count.ShouldBe(1);
        state.Findings[0].Code.ShouldBe(FindingCodes.RenderFail);
        state.Findings[0].Severity.ShouldBe(FindingSeverity.Critical);
        state.Findings[0].Detail.ShouldContain(exitCode.ToString(CultureInfo.InvariantCulture));

        state.Verdict.Band.ShouldBe('D');
        state.Verdict.Acceptable.ShouldBeFalse();
        state.Verdict.Criticals.ShouldBe(1);

        // Stop for this file: nothing downstream ran, so there are no page counts and no pairs.
        // Step 6 is NOT skipped — the FS says the score is emitted.
        state.StepsSkipped.ShouldBe([2, 3, 4, 5]);
        state.StepsSkipped.ShouldNotContain((int)DiffStep.EmitScore);
        state.Pages.ShouldBeNull();
        state.Pairs.ShouldBeEmpty();

        // No HRN: a candidate engine that cannot render is a fidelity result about the engine, not a
        // fault in the measuring apparatus, and FS-13's Warning-codes table gives it no code.
        state.Diagnostics.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-13 §3 step 2's failure path, driven by a candidate PDF the rasteriser cannot read.
    /// </summary>
    /// <remarks>
    /// "Rasterisation failure → HRN004, band D, stop." The band is a property of a finding list
    /// under RUBRIC §6, so the stop carries a <c>C-RENDER-FAIL</c> beside the HRN — RUBRIC §3.1 rule
    /// C6's "render error" — because a band D with no finding could not be reproduced from the
    /// rubric.
    /// </remarks>
    [Fact]
    public async Task A_candidate_that_will_not_rasterise_is_hrn004_and_band_D()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            string candidate = Path.Combine(temp.FullName, "candidate.pdf");
            File.WriteAllBytes(candidate, "%PDF-1.7 and then nothing that parses"u8.ToArray());

            DiffPipelineState state = await DiffPipeline.RunAsync(
                new DiffPipelineRequest(
                    "harness-corrupt-candidate",
                    HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName),
                    candidate),
                adapter: null);

            HarnessDiagnostic diagnostic = state.Diagnostics.ShouldHaveSingleItem();
            diagnostic.Code.Id.ShouldBe("HRN004");
            diagnostic.IsError.ShouldBeTrue();
            diagnostic.Message.ShouldContain("candidate.pdf");
            diagnostic.Message.ShouldEndWith("page 1");

            state.Verdict.Band.ShouldBe('D');
            state.Findings.ShouldHaveSingleItem().Code.ShouldBe(FindingCodes.RenderFail);

            // The oracle rasterised, so step 2 got as far as the candidate. Step 3 never ran.
            state.StepsSkipped.ShouldBe([3, 4, 5]);
            state.Pages.ShouldBeNull();
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A candidate whose page is past the raster budget is HRN023 with <em>no</em> finding and no
    /// band: the file is not measured (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <remarks>
    /// <para>The row directly above is the contrast this one exists against, and the two differ in
    /// every field a reader acts on. A rasterisation <em>failure</em> is step 2's own sentence —
    /// HRN004, a <c>C-RENDER-FAIL</c>, band D — and it is a verdict about a render. A refusal is the
    /// harness declining to allocate a raster it cannot hold, which says nothing about either
    /// document: a band D here would publish this front's ceiling as a fidelity result, and against
    /// an oracle it would publish it as one against Excel.</para>
    /// <para><strong><c>Verdict</c> is deliberately not asserted.</strong> A finding-free state reads
    /// band A, and reading it at all is the mistake <see cref="DiffPipelineState.NotMeasured"/>
    /// exists to stop — so what is asserted is that the property is set and the finding list is
    /// empty, which is what the caller composing <c>score.json</c> branches on.</para>
    /// </remarks>
    [Fact]
    public async Task A_candidate_past_the_raster_budget_is_hrn023_with_no_finding_and_no_score()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            string candidate = Path.Combine(temp.FullName, "candidate.pdf");

            // 14400 pt square is the largest page ISO 32000-1 Annex C.2 admits, and at 150 dpi it is
            // 900 million pixels against a budget of `Array.MaxLength / 4`.
            File.WriteAllBytes(
                candidate,
                MinimalPdf.Write(new MinimalPdfDocument(14400, 14400, [], [MinimalPdfPage.OfText()])));

            DiffPipelineState state = await DiffPipeline.RunAsync(
                new DiffPipelineRequest(
                    "harness-oversized-candidate",
                    HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName),
                    candidate),
                adapter: null);

            HarnessDiagnostic diagnostic = state.Diagnostics.ShouldHaveSingleItem();
            diagnostic.Code.Id.ShouldBe("HRN023");
            diagnostic.IsError.ShouldBeTrue();
            diagnostic.Message.ShouldContain("candidate.pdf");
            diagnostic.Message.ShouldContain("30000 x 30000 px");

            state.NotMeasured.ShouldNotBeNull().ShouldContain("OPEN-36");
            state.Findings.ShouldBeEmpty();
            state.StepsSkipped.ShouldBe([3, 4, 5]);
            state.Pages.ShouldBeNull();
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(RasterConstants.MaxDocumentPages + 1, "HRN025")]
    [InlineData(3, null)]
    public async Task Two_documents_too_long_to_hold_are_refused_before_a_page_of_them_is_drawn(int pages, string? code)
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            string document = Path.Combine(temp.FullName, "long.pdf");
            File.WriteAllBytes(
                document,
                MinimalPdf.Write(new MinimalPdfDocument(72, 72, [], [.. Enumerable.Repeat(MinimalPdfPage.OfText(), pages)])));

            DiffPipelineState state = await DiffPipeline.RunAsync(
                new DiffPipelineRequest("harness-long-document", document, document), adapter: null);

            state.Diagnostics.Select(static diagnostic => diagnostic.Code.Id).ShouldBe(code is null ? [] : [code]);
            (state.NotMeasured is null).ShouldBe(code is null);
            state.Findings.ShouldBeEmpty();
            (state.Pages?.Oracle).ShouldBe(code is null ? pages : null);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// An <em>oracle</em> past the raster budget is the same refusal, and this is the side on which
    /// getting it wrong is worst (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <remarks>
    /// <para><strong>The two sides are two branches, and the row above only exercises one of
    /// them.</strong> Step 2 rasterises the oracle first and the candidate second, each behind its
    /// own <c>NotMeasured</c> test; an oracle-side branch that fell through to the failure path
    /// instead would produce a <c>C-RENDER-FAIL</c> and band D, and would pass every assertion in
    /// this file. That is precisely the outcome FS-13 <c>OPEN-36</c> and the <c>HRN023</c> row name
    /// as the thing not to do — on the oracle side the band would be published as a fidelity result
    /// <em>against Excel</em>, for a page Excel had nothing to do with.</para>
    /// <para><c>Verdict</c> is not asserted, for the row above's reason: a finding-free state reads
    /// band A and reading it at all is the mistake. What says band D is impossible is that the
    /// finding list is empty.</para>
    /// </remarks>
    [Fact]
    public async Task An_oracle_past_the_raster_budget_is_hrn023_with_no_finding_and_no_band()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            string oracle = Path.Combine(temp.FullName, "oracle.pdf");

            File.WriteAllBytes(
                oracle,
                MinimalPdf.Write(new MinimalPdfDocument(14400, 14400, [], [MinimalPdfPage.OfText()])));

            DiffPipelineState state = await DiffPipeline.RunAsync(
                new DiffPipelineRequest(
                    "harness-oversized-oracle",
                    oracle,
                    HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.CandidateFileName)),
                adapter: null);

            HarnessDiagnostic diagnostic = state.Diagnostics.ShouldHaveSingleItem();
            diagnostic.Code.Id.ShouldBe("HRN023");
            diagnostic.Message.ShouldContain("oracle.pdf");

            state.NotMeasured.ShouldNotBeNull().ShouldContain("OPEN-36");

            // NO C-RENDER-FAIL, which is the whole difference from the HRN004 row below. An oracle
            // the harness declined to hold has said nothing about the candidate.
            state.Findings.ShouldBeEmpty();
            state.StepsSkipped.ShouldBe([3, 4, 5]);

            // And the candidate was never reached, so the refusal is the oracle's own.
            state.CandidateRasters.Disposition.ShouldBe(RasterCacheDisposition.NotAttempted);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task An_oracle_that_will_not_rasterise_is_hrn004_against_the_oracle()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            string oracle = Path.Combine(temp.FullName, "oracle.pdf");
            File.WriteAllBytes(oracle, []);

            DiffPipelineState state = await DiffPipeline.RunAsync(
                new DiffPipelineRequest(
                    "harness-corrupt-oracle",
                    oracle,
                    HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.CandidateFileName)),
                adapter: null);

            state.Diagnostics.ShouldHaveSingleItem().Message.ShouldContain("oracle.pdf");
            state.Verdict.Band.ShouldBe('D');

            // The candidate was never rasterised, so its cache lookup never happened either.
            state.CandidateRasters.Disposition.ShouldBe(RasterCacheDisposition.NotAttempted);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A run with a cache: the oracle keys on its build and its bytes, the candidate on the FS-13
    /// §3 step 1 triple, and a second run of the same file is two hits.
    /// </summary>
    [Fact]
    public async Task A_second_run_of_one_file_hits_the_cache_on_both_sides()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            var cache = new RasterCache(Path.Combine(temp.FullName, "raster-cache"));
            DiffPipelineRequest request = Prepared(temp.FullName, HarnessPairs.IdenticalPair) with
            {
                WorkbookPath = HarnessFixturePaths.SpecFixtureFile("LAY/centering", "input.xlsx"),
                OracleBuild = "16.0.19029.20144-MEC",
            };
            var adapter = new FakeAdapter(0, request.CandidatePdfPath);

            DiffPipelineState first = await DiffPipeline.RunAsync(request, adapter, cache);
            first.OracleRasters.Disposition.ShouldBe(RasterCacheDisposition.Miss);
            first.CandidateRasters.Disposition.ShouldBe(RasterCacheDisposition.Miss);

            DiffPipelineState second = await DiffPipeline.RunAsync(request, adapter, cache);
            second.OracleRasters.Disposition.ShouldBe(RasterCacheDisposition.Hit);
            second.CandidateRasters.Disposition.ShouldBe(RasterCacheDisposition.Hit);

            // The same keys both times, and the two sides are different entries.
            second.OracleRasters.Key.ShouldBe(first.OracleRasters.Key);
            second.CandidateRasters.Key.ShouldBe(first.CandidateRasters.Key);
            first.CandidateRasters.Key.ShouldNotBe(first.OracleRasters.Key);

            // The oracle key is the build and the bytes; recomputing it here is what proves the
            // pipeline composed the key FS-13 §2.3 describes rather than some other one.
            first.OracleRasters.Key.ShouldBe(RasterCache.Digest(new OracleRasterKey(
                "16.0.19029.20144-MEC",
                RasterCache.Sha256(File.ReadAllBytes(request.OraclePdfPath)))));

            first.CandidateRasters.Key.ShouldBe(RasterCache.Digest(new CandidateRasterKey(
                RasterCache.Sha256(File.ReadAllBytes(request.WorkbookPath!)),
                adapter.CacheIdentity,
                adapter.Name,
                adapter.Version)));

            // A hit changes nothing a score is computed from.
            second.Verdict.ShouldBe(first.Verdict);
            second.Pages.ShouldBe(first.Pages);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// With no oracle build to key on, the oracle rasters are not cached rather than keyed on an
    /// invented token.
    /// </summary>
    /// <remarks>
    /// This was the state every run in this repo was in until RE-1143 registered the rig on
    /// 2026-11-27 and <c>spec/harness-config.yaml</c> pinned a build; it is still the state of any
    /// checkout whose config names none, which is what this test covers. Two builds' rasters sharing
    /// one entry would be the one failure the key exists to prevent, and a fabricated build number
    /// is how you get there.
    /// </remarks>
    [Fact]
    public async Task Without_an_oracle_build_the_oracle_rasters_are_not_cached()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            var cache = new RasterCache(Path.Combine(temp.FullName, "raster-cache"));

            DiffPipelineState state = await DiffPipeline.RunAsync(
                Prepared(temp.FullName, HarnessPairs.IdenticalPair),
                adapter: null,
                cache);

            state.OracleRasters.Disposition.ShouldBe(RasterCacheDisposition.NotAttempted);
            state.OracleRasters.Key.ShouldBe(string.Empty);
            state.CandidateRasters.Disposition.ShouldBe(RasterCacheDisposition.NotAttempted);
            state.Verdict.Band.ShouldBe('A');
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task An_adapter_with_no_workbook_to_render_is_refused()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            DiffPipelineRequest request = Prepared(temp.FullName, HarnessPairs.IdenticalPair);

            await Should.ThrowAsync<ArgumentException>(
                () => DiffPipeline.RunAsync(request, new FakeAdapter(0, request.CandidatePdfPath)));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A cancelled token stops the pipeline on the step-1-skipped path, which is the shape most runs
    /// take.
    /// </summary>
    /// <remarks>
    /// Every <c>spec/fixtures/HARNESS/</c> pair and every <c>harness rebaseline</c> comparison runs
    /// with no adapter, so step 1 — which was the only step that read the token — never executes at
    /// all. The token was accepted and ignored entirely on the path the tree README calls the common
    /// one, and a caller cancelling a rebaseline over two prepared trees got tens of seconds of
    /// uninterruptible work per file.
    /// </remarks>
    [Fact]
    public async Task A_cancelled_token_stops_the_pipeline_with_no_adapter_to_observe_it()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        DiffPipelineRequest request = new(
            HarnessPairs.IdenticalPair,
            HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName),
            HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.CandidateFileName));

        await Should.ThrowAsync<OperationCanceledException>(
            () => DiffPipeline.RunAsync(request, adapter: null, cache: null, ct: cancelled.Token));

        // The same request runs clean with a live token, so the throw above is the cancellation.
        DiffPipelineState state = await DiffPipeline.RunAsync(request, adapter: null);
        state.Verdict.Band.ShouldBe('A');
    }

    /// <summary>
    /// A rasterisation failure names which side of the pair would not rasterise.
    /// </summary>
    /// <remarks>
    /// RUBRIC §3.1 rule C6's wording is about the *candidate* engine, and FS-13 §3 step 2 says
    /// "band D" without distinguishing the sides — so an oracle that will not rasterise scores a
    /// CRITICAL whose code reads as a claim about the engine. What this front owes, having no second
    /// code to reach for, is that a reader can tell the two apart without opening the run.
    /// </remarks>
    [Theory]
    [InlineData(true, "oracle")]
    [InlineData(false, "candidate")]
    public async Task A_rasterisation_failure_says_which_document_it_was(bool breakOracle, string side)
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            string broken = Path.Combine(temp.FullName, "broken.pdf");
            File.WriteAllBytes(broken, "not a PDF at all"u8.ToArray());
            string sound = HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName);

            DiffPipelineState state = await DiffPipeline.RunAsync(
                new DiffPipelineRequest(
                    "harness-broken-" + side,
                    breakOracle ? broken : sound,
                    breakOracle ? sound : broken),
                adapter: null);

            PipelineFinding finding = state.Findings.ShouldHaveSingleItem();
            finding.Code.ShouldBe(FindingCodes.RenderFail);
            finding.Detail.ShouldStartWith("the " + side + " document did not rasterise");
            finding.Detail.ShouldContain("HRN004");
            finding.Detail.ShouldContain("broken.pdf");

            state.Verdict.Band.ShouldBe('D');
            state.StepsSkipped.ShouldBe([3, 4, 5]);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task The_pipeline_refuses_a_null_request()
    {
        await Should.ThrowAsync<ArgumentNullException>(() => DiffPipeline.RunAsync(null!, adapter: null));
    }

    /// <summary>
    /// FS-13 §3 step 3's per-sheet half stops the file even where the document counts agree.
    /// </summary>
    /// <remarks>
    /// The identical pair: two byte-identical PDFs, so the document-level rule is silent and every
    /// downstream step would otherwise run and find nothing. What is added is an oracle sidecar
    /// reading and a candidate report that disagree about one sheet, and the whole of the amendment
    /// of 2026-11-27 follows from it — band D, steps 4–5 skipped, no <c>C-PAGE-COUNT</c>.
    /// </remarks>
    [Fact]
    public async Task A_per_sheet_divergence_stops_the_file_though_the_document_counts_agree()
    {
        DiffPipelineState state = await DiffPipeline.RunAsync(
            new DiffPipelineRequest(
                HarnessPairs.IdenticalPair,
                HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName),
                HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.CandidateFileName),

                // Any real path: the adapter below does not open it, and step 1 only needs the
                // request to name one.
                WorkbookPath: HarnessFixturePaths.FixtureFile(
                    HarnessPairs.IdenticalPair,
                    HarnessPairs.OracleFileName),
                OracleSheetPages:
                [
                    new OracleSheetPages("Summary", true, 2),
                    new OracleSheetPages("Detail", true, 4),
                ]),
            new ReportingAdapter(
                CompatReportFacts.Empty with
                {
                    Sheets =
                    [
                        new ReportedSheet("Summary", 0, true, 3),
                        new ReportedSheet("Detail", 1, true, 3),
                    ],
                }));

        PageCounts pages = state.Pages.ShouldNotBeNull();
        pages.Match.ShouldBeTrue("the two documents are byte-identical, so step 3's document rule is silent");

        state.Findings.Select(static finding => finding.Code)
            .ShouldBe([FindingCodes.SheetPageCount, FindingCodes.SheetPageCount]);
        state.Findings.ShouldNotContain(
            static finding => string.Equals(finding.Code, FindingCodes.PageCount, StringComparison.Ordinal));

        // The consequence is step 3's own, unchanged: band D and steps 4-5 skipped. A run that
        // recorded the findings and carried on would pair pages the oracle never intended to pair.
        state.Verdict.Band.ShouldBe('D');
        state.StepsSkipped.ShouldBe([(int)DiffStep.RegionAnalysis, (int)DiffStep.TextDiff]);
        state.ReachedRegionAnalysis.ShouldBeFalse();
        state.Pairs.ShouldBeEmpty();

        // Both sheets were compared and both diverged, so the findings name both — which is also
        // what says the comparison ran at all. The agreeing half is not on the state: nothing in
        // the pipeline reads it, and `harness pagecount` takes the whole comparison from
        // SheetPageCounts.Compare rather than from a run state it never builds.
        state.Findings.Select(static finding => finding.Detail)
            .ShouldBe(
                [
                    "sheet 'Summary': oracle prints 2 page(s), candidate prints 3",
                    "sheet 'Detail': oracle prints 4 page(s), candidate prints 3",
                ]);

        // And step 6's document, from this state, is one HRN010 accepts. Step 4 was skipped, so
        // `ssimPerPage` is empty — the shape FS-13 §3.1 gives a run that stopped — and the only
        // thing that makes it legal here is ScoreDocument.Measured reading the per-sheet code as a
        // stop. This file carries no C-PAGE-COUNT to satisfy that predicate's other disjunct, which
        // is the whole point of the per-sheet half; without the amendment `harness score` refuses
        // its own output on exactly the files the amendment exists to report. RegionAnalysis.Run is
        // not called because the run never reached it (it short-circuits on the same flag).
        ScoreJson score = ScoreDocument.Compose(FixtureAuthority(HarnessPairs.IdenticalPair), Pins, state);

        score.SsimPerPage.ShouldBeEmpty();
        score.Findings.Select(static finding => finding.Code)
            .ShouldBe([FindingCodes.SheetPageCount, FindingCodes.SheetPageCount]);
        ScoreSchema.Validate(ScoreDocument.Render(score), HarnessPairs.IdenticalPair).ShouldBeNull();
    }

    /// <summary>The pins a fixture-only run carries; no rig has answered, so neither names a build.</summary>
    private static ScoreRunPins Pins { get; } = new(
        new EngineInfo("Rendlio Sheets", "0.0.0-fixture"),
        new OracleInfo("0.0.0.0", "NONE"),
        "ofl-only");

    /// <summary>The fixture-only authority §3.1's gate grants over one prepared pair.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The authority.</returns>
    private static ScoringAuthority FixtureAuthority(string fixtureId)
    {
        string version = RubricDocument.Version(HarnessFixturePaths.Root).Version!;

        RubricSignatureGate.Result gate = RubricSignatureGate.Check(
            HarnessFixturePaths.Root,
            version,
            signedDate: null,
            version,
            [
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName),
            ]);

        gate.Refusal.ShouldBeNull("a prepared pair is exempt while RUBRIC §12 is unsigned");
        return gate.Authority.ShouldNotBeNull();
    }

    /// <summary>A step-1 adapter that renders nothing and reports one prepared compat report.</summary>
    /// <param name="report">What its compat report says.</param>
    private sealed class ReportingAdapter(CompatReportFacts report) : ICandidateAdapter
    {
        public string Name => "synthetic";

        public string Version => "0.0.0-synthetic";

        public string CacheIdentity => "synthetic";

        public Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct) =>
            Task.FromResult(
                new AdapterResult(0, Name, Version, null, string.Empty) { Report = report });
    }

    /// <summary>Steps 2–3 over one committed pair, step 1 skipped.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The run state.</returns>
    private static Task<DiffPipelineState> RunPair(string fixtureId) =>
        DiffPipeline.RunAsync(
            new DiffPipelineRequest(
                fixtureId,
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName)),
            adapter: null);

    /// <summary>Steps 1–3 with a fake adapter that returns one exit code.</summary>
    /// <param name="fixtureId">The pair whose oracle and candidate stand in for the render's output.</param>
    /// <param name="exitCode">What the fake engine returns.</param>
    /// <returns>The run state.</returns>
    private static async Task<DiffPipelineState> RunWorkbook(string fixtureId, int exitCode)
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-pipeline-");
        try
        {
            DiffPipelineRequest request = Prepared(temp.FullName, fixtureId) with
            {
                // Any workbook: the fake adapter does not open it, and only its bytes reach the
                // cache key. A unit fixture rather than an invented file, so the path is real.
                WorkbookPath = HarnessFixturePaths.SpecFixtureFile("LAY/centering", "input.xlsx"),
            };

            return await DiffPipeline.RunAsync(request, new FakeAdapter(exitCode, request.CandidatePdfPath));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A request over one committed pair with the candidate copied into a scratch directory.
    /// </summary>
    /// <param name="directory">The scratch directory.</param>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The request.</returns>
    /// <remarks>
    /// The candidate is copied rather than read in place because step 1 writes to
    /// <see cref="DiffPipelineRequest.CandidatePdfPath"/>, and a run pointed at
    /// <c>spec/fixtures/</c> would have a committed fixture as its output path.
    /// </remarks>
    private static DiffPipelineRequest Prepared(string directory, string fixtureId)
    {
        string candidate = Path.Combine(directory, "candidate.pdf");
        File.Copy(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName), candidate, overwrite: true);

        return new DiffPipelineRequest(
            fixtureId,
            HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
            candidate);
    }

    /// <summary>
    /// An adapter that returns a stated exit code and leaves the document that is already there.
    /// </summary>
    /// <remarks>
    /// The only way to exercise FS-13 §3 step 1's ladder: a real engine cannot be asked for exit 4
    /// or exit 5 on demand, and exits 0, 1 and 2 differ in what the compat report says rather than
    /// in what the pipeline then does. <c>RendlioSheetsCliTests</c> drives the real binary for the
    /// exits it can produce.
    /// </remarks>
    /// <param name="exitCode">What to return.</param>
    /// <param name="candidatePath">The document the fake render is to have produced.</param>
    private sealed class FakeAdapter(int exitCode, string candidatePath) : ICandidateAdapter
    {
        /// <inheritdoc/>
        public string Name => "Rendlio Sheets";

        /// <inheritdoc/>
        public string Version => "9.9.9";

        /// <inheritdoc/>
        public string CacheIdentity => RendlioSheetsCli.CacheIdentity(Options);

        /// <inheritdoc/>
        public Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct)
        {
            pdfOutPath.ShouldBe(candidatePath, "step 1 renders to the path the request names");

            if (exitCode > 2)
            {
                // FS-10 §4's exit 3/4/5 rows: no output, and exit 4 deletes any partial one.
                File.Delete(pdfOutPath);
            }

            return Task.FromResult(new AdapterResult(
                exitCode,
                Name,
                Version,
                "{\"culture\":\"fr-FR\"}",
                "fake adapter, exit " + exitCode.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
