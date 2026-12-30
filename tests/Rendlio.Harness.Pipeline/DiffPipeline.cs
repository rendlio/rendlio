using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>FS-13 §3's six steps, by number — the numbers <c>stepsSkipped</c> is written in.</summary>
internal enum DiffStep
{
    /// <summary>Render candidate (FS-13 §3 step 1).</summary>
    RenderCandidate = 1,

    /// <summary>Rasterise both PDFs at 150 dpi (step 2).</summary>
    Rasterise = 2,

    /// <summary>Page-count compare (step 3).</summary>
    PageCount = 3,

    /// <summary>Per-page SSIM + region analysis (step 4).</summary>
    RegionAnalysis = 4,

    /// <summary>Text-layer diff (step 5).</summary>
    TextDiff = 5,

    /// <summary>Emit <c>score.json</c> (step 6).</summary>
    EmitScore = 6,
}

/// <summary>FS-13 §3.1's <c>PageCounts</c>.</summary>
/// <param name="Oracle">Pages in the oracle PDF.</param>
/// <param name="Candidate">Pages in the candidate PDF.</param>
internal sealed record PageCounts(int Oracle, int Candidate)
{
    /// <summary>FS-13 §3 step 3's condition.</summary>
    internal bool Match => Oracle == Candidate;
}

/// <summary>
/// FS-13 §3 step 1's record of one candidate render, as the run state keeps it.
/// </summary>
/// <param name="EngineName">The engine, as it named itself.</param>
/// <param name="EngineVersion">Its version.</param>
/// <param name="CanonicalOptionsJson">The FS-10 §7.1 options object from the compat report, or null.</param>
/// <param name="ExitCode">The CLI exit code.</param>
/// <param name="DocumentExists">
/// Whether a document was produced, on FS-10 §4's scripting contract — <c>exit &lt;= 2</c>.
/// </param>
/// <param name="Diagnostics">Everything the engine wrote to stderr.</param>
internal sealed record CandidateRenderRecord(
    string EngineName,
    string EngineVersion,
    string? CanonicalOptionsJson,
    int ExitCode,
    bool DocumentExists,
    string Diagnostics)
{
    /// <summary>
    /// What the run's compat report said, or null when it wrote none — see
    /// <see cref="AdapterResult.Report"/>, whose value this is. Null on every run with no step 1 at
    /// all.
    /// </summary>
    /// <value>
    /// The <c>features[]</c> entries RUBRIC §8 tests and the two <c>fonts</c> lists its
    /// <c>ofl-only</c> clause tests.
    /// </value>
    internal CompatReportFacts? Report { get; init; }

    /// <summary>
    /// FS-09 §2's <c>fonts.substitutions</c> from the run's compat report — FS-13 §3 step 5e's
    /// input to <c>M-FONT-LINES</c> and <c>N-KERN</c>. Empty where no report was written, and empty
    /// on every run with no step 1 at all.
    /// </summary>
    internal IReadOnlyList<FontSubstitution> FontSubstitutions => Report?.Substitutions ?? [];

    /// <summary>Composes the record from what an adapter reported.</summary>
    /// <param name="result">The adapter's result.</param>
    /// <returns>The record.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> is null.</exception>
    internal static CandidateRenderRecord From(AdapterResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new CandidateRenderRecord(
            result.EngineName,
            result.EngineVersion,
            result.CanonicalOptionsJson,
            result.ExitCode,
            result.DocumentExpected,
            result.Diagnostics)
        {
            Report = result.Report,
        };
    }
}

/// <summary>
/// What one file's run through FS-13 §3 steps 1–5 established.
/// </summary>
/// <param name="CorpusId">The file, by its FS-13 §1.3 id — or a fixture id for a prepared pair.</param>
/// <param name="Candidate">
/// Step 1's record, or null when step 1 was skipped (a prepared pair, or <c>harness rebaseline</c>).
/// </param>
/// <param name="Pages">Step 3's two counts, or null when step 2 did not get that far.</param>
/// <param name="MediaBoxDeltas">
/// One signed media-box difference per paired page, in points — FS-13 §3 step 2's input to the
/// drift rule, which step 5e consumes: <see cref="DiffPipeline.RunAsync"/> hands these to
/// <see cref="TextLayerDiff.Run"/> in the same call that produced them. Empty when no page was
/// paired.
/// </param>
/// <param name="StepsSkipped">
/// The FS-13 §3 step numbers this run must not reach, ascending. Step 6 is never in it: a stopped
/// file still emits its <c>score.json</c>, which is what "emit <c>score.json</c> with band D, stop
/// for this file" means.
/// </param>
/// <param name="Findings">
/// Every RUBRIC finding steps 1–3 and step 5 produced. Step 5c's and 5d's classifications arrive
/// here through <see cref="DiffPipeline.RunAsync"/> and <see cref="Verdict"/> is derived from the
/// whole list, so this field is where <c>harness-number-typo</c>'s band D comes from. Step 4
/// measures and does not classify: its output is <see cref="Regions"/>, and its one degraded path
/// is an <c>HRN013</c> in <paramref name="Diagnostics"/>.
/// </param>
/// <param name="Diagnostics">Every HRN entry, at the moment of decision.</param>
/// <param name="OracleRasters">What the cache did for the oracle side.</param>
/// <param name="CandidateRasters">What it did for the candidate side.</param>
/// <remarks>
/// <para><strong>This is the run state, not <c>score.json</c>.</strong> FS-13 §3 step 6 emits the
/// document and that is a sibling change; what the steps before it owe is a value carrying
/// everything §3.1's record will need from them, which is what this is. The fields §3.1 has and
/// this has not — <c>Oracle</c>, <c>FontProfile</c>, <c>RubricVersion</c>, <c>WorstFindings</c> —
/// belong to the run's configuration, and a field no step here could fill would be a promise rather
/// than a value. Two have come off that list as their steps landed: <c>SsimPerPage</c> is now
/// reachable through <see cref="Regions"/>, and <c>TextDiffs</c> through
/// <see cref="DiffPipelineState.TextLayer"/>.</para>
/// <para><strong>The verdict is derived.</strong> <see cref="Verdict"/> is RUBRIC §6 applied to
/// <paramref name="Findings"/>, never a letter set alongside them: a band that could disagree with
/// its own findings is a band no reader could reproduce from the evidence RUBRIC §1.3 requires.
/// </para>
/// </remarks>
internal sealed record DiffPipelineState(
    string CorpusId,
    CandidateRenderRecord? Candidate,
    PageCounts? Pages,
    IReadOnlyList<MediaBoxDelta> MediaBoxDeltas,
    IReadOnlyList<int> StepsSkipped,
    IReadOnlyList<PipelineFinding> Findings,
    IReadOnlyList<HarnessDiagnostic> Diagnostics,
    RasterCacheOutcome OracleRasters,
    RasterCacheOutcome CandidateRasters)
{
    /// <summary>RUBRIC §6's band and §5's acceptance, computed from <see cref="Findings"/>.</summary>
    internal RubricVerdict Verdict => RubricVerdict.From(Findings);

    /// <summary>Whether steps 4 and 5 may run — nothing was skipped and nothing stopped the file.</summary>
    internal bool ReachedRegionAnalysis => !StepsSkipped.Contains((int)DiffStep.RegionAnalysis);

    /// <summary>The page pairs steps 4–5 read. Empty whenever <see cref="ReachedRegionAnalysis"/> is false.</summary>
    internal IReadOnlyList<RasterPagePair> Pairs { get; init; } = [];

    /// <summary>
    /// Why this file was not measured at all, or null when it was — FS-13 <c>OPEN-36</c>.
    /// </summary>
    /// <remarks>
    /// <para><strong>Not a stop.</strong> Every other early return here is a stop: a step recorded a
    /// finding, the finding decides the band, and FS-13 §3 step 6 emits a <c>score.json</c> saying
    /// so. This one says no step reached a measurement and none will — so there is no band to emit
    /// and no <c>score.json</c> to emit it in, which is what makes it a different shape rather than
    /// a fourth entry in <see cref="StepsSkipped"/>.</para>
    /// <para><strong>A caller composing <c>score.json</c> must read this before
    /// <see cref="Verdict"/>.</strong> The verdict of a finding-free state is band A, and a band A
    /// for a file nobody measured is the one outcome this whole shape exists to prevent. The
    /// diagnostic is in <see cref="Diagnostics"/> and is error severity, so a run that emitted the
    /// band anyway would at least fail — but it would fail while publishing a clean score, which is
    /// worse than failing.</para>
    /// </remarks>
    internal string? NotMeasured { get; init; }

    /// <summary>
    /// FS-13 §3 step 4's measurements, or null when step 4 has not run over this state.
    /// </summary>
    /// <value>The per-page SSIM, the per-region metrics and the region provenance.</value>
    /// <remarks>
    /// Filled by <see cref="RegionAnalysis.Run"/>, which is a separate call rather than part of
    /// <see cref="DiffPipeline.RunAsync"/>: step 4 needs the region sources, and the set of them a
    /// run has is a property of the run and not of the two documents. Null and an empty result are
    /// different states — the first says step 4 has not been asked for, the second that it ran and
    /// found the page unremarkable — and <see cref="StepsSkipped"/> says which of the two a skipped
    /// run is.
    /// </remarks>
    internal RegionAnalysisResult? Regions { get; init; }

    /// <summary>
    /// What FS-13 §3 step 5 measured, or null when the run stopped before it.
    /// </summary>
    /// <remarks>
    /// <para><strong>One property, not six.</strong> The six are one measurement: the extractions
    /// are the evidence RUBRIC §1.3 asks a finding to be reproducible from, the alignment is what
    /// the findings were derived through, and separating them on the run state would let a caller
    /// read a diff without the extraction it came out of. Step 6 emits <c>TextDiffs</c> from
    /// here.</para>
    /// <para><strong>Step 4 does not read <c>Oracle</c> off this property</strong>, though FS-13 §3
    /// step 4 takes its text-region masks "from step 5's PdfPig extraction of the ORACLE pdf". The
    /// sharing the FS names is satisfied one level down — <see cref="OracleRegionMasks"/> and step
    /// 5a call the same <see cref="PdfTextExtraction"/>, so the two steps get one answer about where
    /// a word is — but each calls it for itself, so the oracle is parsed twice in a run that does
    /// both. Closing that is <c>RE-1069</c>: it is a change to the step-4 seam, where region sources
    /// are built by the caller from bytes, and it carries a memory question this property would
    /// answer by force — the read holds every word box of every page, and this record is what step 6
    /// serialises.</para>
    /// </remarks>
    internal TextLayerDiffResult? TextLayer { get; init; }

    /// <summary>FS-13 §3.1's <c>TextDiffs</c> — empty when step 5 did not run.</summary>
    internal IReadOnlyList<TextDiff> TextDiffs => TextLayer?.TextDiffs ?? [];

    /// <summary>Every shared edge grid line step 5e measured — empty when step 5 did not run.</summary>
    internal IReadOnlyList<SharedEdge> Edges => TextLayer?.Edges ?? [];
}

/// <summary>Everything one file's run needs to know before it starts.</summary>
/// <param name="CorpusId">The file's FS-13 §1.3 id, or a fixture id.</param>
/// <param name="OraclePdfPath">The pinned oracle PDF.</param>
/// <param name="CandidatePdfPath">
/// Where step 1 writes the candidate, or the prepared candidate when step 1 is skipped.
/// </param>
/// <param name="WorkbookPath">
/// The workbook step 1 renders. Null when step 1 is skipped — which is also the only shape in which
/// an adapter may be absent.
/// </param>
/// <param name="OracleBuild">
/// The <c>&lt;build&gt;-&lt;channelCode&gt;</c> the oracle was exported under (FS-13 §2.3), for the
/// oracle raster key. Null leaves oracle rasters uncached: an oracle whose build is unknown cannot
/// be keyed on one, and inventing a token would make two builds' rasters one entry.
/// </param>
/// <param name="OracleSheetPages">
/// The oracle sidecar's <c>sheetPages</c> (FS-13 §2.2 rule 3), or null where the run has none —
/// a prepared pair, <c>harness rebaseline</c>, or a v1 sidecar. Step 3's per-sheet comparison is
/// made only when this and the candidate's own <c>sheets[]</c> are both there; a null makes no
/// comparison rather than a comparison against nothing.
/// </param>
internal sealed record DiffPipelineRequest(
    string CorpusId,
    string OraclePdfPath,
    string CandidatePdfPath,
    string? WorkbookPath = null,
    string? OracleBuild = null,
    IReadOnlyList<OracleSheetPages>? OracleSheetPages = null);

/// <summary>
/// FS-13 §3 steps 1–3 and step 5: render the candidate, rasterise both documents at 150 dpi,
/// compare page counts, and diff the two text layers.
/// </summary>
/// <remarks>
/// <para><strong>Step 1 is optional by construction.</strong> Pass no adapter and the run starts at
/// step 2 over two prepared PDFs — which is how <c>harness rebaseline</c> diffs two oracle trees
/// (FS-13 §2.4) and how every pair under <c>spec/fixtures/HARNESS/</c> runs (FS-13 §Fixtures: "inputs
/// are prepared PDF pairs … not workbooks"). It is not a special case bolted on: skipping step 1 is
/// half of what the module asks of this pipeline, so the entry point takes the adapter as
/// nullable rather than requiring a no-op one that would have to invent an exit code.</para>
/// <para><strong>Step 5 runs here; steps 4 and 6 do not.</strong> Step 4 is
/// <see cref="RegionAnalysis.Run"/>, a separate call because it needs the region sources and the set
/// of them is a property of the run rather than of the two documents; step 6 emits the document and
/// is a sibling change. Step 5 is in this call because it needs neither — the two documents' bytes
/// and step 2's media-box deltas are all it takes, and both are already here — and because FS-13 §3
/// step 4 depends on it rather than the other way round. What this produces is
/// <see cref="DiffPipelineState"/> — including the page pairs steps 4–5 read and the media-box
/// deltas step 5e's drift rule takes — and the two <c>stepsSkipped</c> entries FS-13 §3 step 3
/// fixes.</para>
/// <para><strong>Nothing here scores a corpus.</strong> No fidelity result may be produced or
/// circulated before RUBRIC §12 is signed (M1-WORK-PLAN §1.2) — it was, on 2026-11-27 — and none
/// has been, because FS-13 §2.5's font-profile lock refuses a corpus run two gates further on.
/// This type measures either way; the verb that
/// emits and publishes a score is the one that checks <c>spec/harness-config.yaml</c>'s
/// <c>rubric.signedDate</c>. The only inputs this type sees are fixtures and unit-fixture
/// workbooks.</para>
/// </remarks>
internal static class DiffPipeline
{
    /// <summary>
    /// Runs steps 1–3 and step 5 for one file.
    /// </summary>
    /// <param name="request">The file's paths and pins.</param>
    /// <param name="adapter">
    /// The candidate engine, or null to skip step 1 and take
    /// <see cref="DiffPipelineRequest.CandidatePdfPath"/> as already prepared.
    /// </param>
    /// <param name="cache">The raster cache, or null to rasterise without one.</param>
    /// <param name="extractions">
    /// Where step 5a's normalised extraction is persisted, or null not to persist it. RUBRIC §1.3
    /// asks that every cited finding be reproducible "from the stored rasters and text
    /// extractions", so a scoring run passes one; a unit test that only reads the findings does
    /// not, for the same reason it passes no raster cache.
    /// </param>
    /// <param name="ct">
    /// Cancellation, observed by every step — including on the step-1-skipped path, which is the
    /// shape most runs take. A token the entry point accepts and only step 1 reads is a promise the
    /// next sibling would believe: `rebaseline` over two prepared trees, or a hundred-page document
    /// at 150 dpi, would run to completion whatever the caller asked for.
    /// </param>
    /// <returns>The run state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="ArgumentException">An adapter was given with no workbook to render.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static async Task<DiffPipelineState> RunAsync(
        DiffPipelineRequest request,
        ICandidateAdapter? adapter,
        RasterCache? cache = null,
        TextExtractionStore? extractions = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();

        if (adapter is not null && request.WorkbookPath is null)
        {
            throw new ArgumentException(
                "An adapter renders a workbook, and the request names none. A run with no workbook "
                    + "is the step-1-skipped shape and takes no adapter.",
                nameof(request));
        }

        // ---- Step 1: render candidate -----------------------------------------------------------
        CandidateRenderRecord? candidate = null;
        if (adapter is not null)
        {
            AdapterResult rendered = await adapter
                .ConvertAsync(request.WorkbookPath!, request.CandidatePdfPath, ct)
                .ConfigureAwait(false);
            candidate = CandidateRenderRecord.From(rendered);

            if (!candidate.DocumentExists)
            {
                // FS-13 §3 step 1: "Exit code 3/4/5 → finding C-RENDER-FAIL (CRITICAL), emit
                // score.json with band D, stop for this file." Everything downstream is skipped —
                // there is no document to rasterise, so steps 2, 3, 4 and 5 all go.
                return Stopped(
                    request,
                    candidate,
                    [(int)DiffStep.Rasterise, (int)DiffStep.PageCount, (int)DiffStep.RegionAnalysis, (int)DiffStep.TextDiff],
                    new PipelineFinding(
                        FindingCodes.RenderFail,
                        null,
                        FindingCodes.RenderFailExitPrefix
                            + candidate.ExitCode.ToString(CultureInfo.InvariantCulture)
                            + " and wrote no document (FS-10 §4: exit <= 2 is the contract that one "
                            + "exists)"),
                    []);
            }
        }

        // ---- Step 2: rasterise both PDFs at 150 dpi ---------------------------------------------
        // After step 1, whether or not step 1 ran: on the step-1-skipped path this is the first
        // point at which the token can be read at all.
        ct.ThrowIfCancellationRequested();

        byte[] oracleBytes = File.ReadAllBytes(request.OraclePdfPath);
        byte[] candidateBytes = File.ReadAllBytes(request.CandidatePdfPath);

        // Step 3's answer needs no raster, and a file it stops never uses one. Asked first, because the
        // longest documents are the likeliest to differ in length: four of the public files, the longest
        // with 4,180 pages against 3,826, took more than ten minutes and 39 GB of memory for a comparison
        // that was never going to be made. A document pdfium does not count goes on to the rasteriser,
        // which has the diagnostic for it.
        if (PdfRaster.PageCount(oracleBytes) is > 0 and { } oraclePages
            && PdfRaster.PageCount(candidateBytes) is > 0 and { } candidatePages
            && PageCountStop(
                request,
                candidate,
                new PageCounts(oraclePages, candidatePages),
                RasterCacheOutcome.None,
                RasterCacheOutcome.None) is { } unequal)
        {
            return unequal;
        }

        if (PdfRaster.PageCount(oracleBytes) is > RasterConstants.MaxDocumentPages and { } pages)
        {
            return RasterRefused(
                request,
                candidate,
                new RasterResult(null, Hrn.TooLong(request.CorpusId, pages))
                {
                    NotMeasured = "FS-13 §3 step 2: so many pages are not compared in the time a file has."
                        + " No score.json is emitted; page 1 is measured by itself.",
                },
                RasterCacheOutcome.None,
                RasterCacheOutcome.None);
        }

        (RasterResult oracle, RasterCacheOutcome oracleCache) = Rasterise(
            cache,
            OracleKey(request, oracleBytes),
            oracleBytes,
            Name(request.OraclePdfPath),
            ct);

        if (oracle.Document is null)
        {
            return oracle.NotMeasured is not null
                ? RasterRefused(request, candidate, oracle, oracleCache, RasterCacheOutcome.None)
                : RasterFailed(request, candidate, oracle, oracleCache, RasterCacheOutcome.None, "oracle");
        }

        (RasterResult rendered2, RasterCacheOutcome candidateCache) = Rasterise(
            cache,
            CandidateKey(adapter, request, candidateBytes),
            candidateBytes,
            Name(request.CandidatePdfPath),
            ct);

        if (rendered2.Document is null)
        {
            return rendered2.NotMeasured is not null
                ? RasterRefused(request, candidate, rendered2, oracleCache, candidateCache)
                : RasterFailed(request, candidate, rendered2, oracleCache, candidateCache, "candidate");
        }

        var counts = new PageCounts(oracle.Document.PageCount, rendered2.Document.PageCount);

        // ---- Step 3: page-count compare ---------------------------------------------------------
        if (PageCountStop(request, candidate, counts, oracleCache, candidateCache) is { } stopped)
        {
            return stopped;
        }

        ct.ThrowIfCancellationRequested();

        IReadOnlyList<RasterPagePair> pairs = RasterPairing.Pair(oracle.Document, rendered2.Document);
        IReadOnlyList<MediaBoxDelta> deltas = RasterPairing.Deltas(oracle.Document, rendered2.Document);

        // ---- Step 5: text-layer diff -------------------------------------------------------------
        // Step 4 is not run here and step 5 does not wait for it. FS-13 §3 step 4 depends on step 5
        // rather than the other way round — its text-region masks come "from step 5's PdfPig
        // extraction of the ORACLE pdf" — so the FS's numbering is not the dependency, and
        // RegionAnalysis.Run folds step 4 onto whatever this produced (`state with`) rather than
        // replacing it: the text layer, the findings and the alignments all survive that call.
        TextLayerDiffResult text = TextLayerDiff.Run(
            request.CorpusId,
            oracleBytes,
            candidateBytes,
            deltas,
            candidate?.FontSubstitutions ?? [],
            extractions,
            ct);

        return new DiffPipelineState(
            request.CorpusId,
            candidate,
            counts,
            deltas,
            [],
            text.Findings,
            text.Diagnostics,
            oracleCache,
            candidateCache)
        {
            Pairs = pairs,
            TextLayer = text,
        };
    }

    /// <summary>FS-13 §3 step 3: the stop two page sequences that diverge earn, or null.</summary>
    private static DiffPipelineState? PageCountStop(
        DiffPipelineRequest request,
        CandidateRenderRecord? candidate,
        PageCounts counts,
        RasterCacheOutcome oracleCache,
        RasterCacheOutcome candidateCache)
    {
        // Two comparisons, one step. The document-level one is over the two rasters and is the
        // sentence step 3 has always been; the per-sheet one is the amendment of 2026-11-27, over
        // the oracle sidecar's `sheetPages` and the candidate compat report's `sheets[]`. Both
        // record CRITICALs and both stop the file, because either one means the page sequences
        // diverge and everything downstream pairs pages index-to-index.
        IReadOnlyList<PipelineFinding> sheetFindings = request.OracleSheetPages is { } sheetPages
            ? SheetPageCounts.Compare(sheetPages, candidate?.Report?.Sheets ?? []).Findings
            : [];

        if (!counts.Match || sheetFindings.Count > 0)
        {
            // FS-13 §3 step 3: "oraclePages != candidatePages → finding C-PAGE-COUNT (CRITICAL),
            // verdict band D, skip steps 4-5, emit score.json." No pairing happens, so no
            // media-box delta exists either — pairing is what produces one, and RasterPairing
            // refuses an unequal count rather than pairing a common prefix.
            //
            // Both findings are recorded when both fire, and the document-level one first: the
            // per-sheet rows say WHICH sheets diverged and the document row says by how much in
            // total, and a reader given only the second learns nothing a run of twenty sheets could
            // act on. A per-sheet divergence whose totals happen to agree stops the file too — the
            // sequences still diverge from the first diverging sheet onward, so a step 4 that ran
            // would compare pages the oracle never intended to pair.
            List<PipelineFinding> findings = [];
            if (!counts.Match)
            {
                findings.Add(new PipelineFinding(
                    FindingCodes.PageCount,
                    null,
                    "oracle has "
                        + counts.Oracle.ToString(CultureInfo.InvariantCulture)
                        + " page(s), candidate has "
                        + counts.Candidate.ToString(CultureInfo.InvariantCulture)));
            }

            findings.AddRange(sheetFindings);

            return new DiffPipelineState(
                request.CorpusId,
                candidate,
                counts,
                [],
                [(int)DiffStep.RegionAnalysis, (int)DiffStep.TextDiff],
                findings,
                [],
                oracleCache,
                candidateCache);
        }

        return null;
    }

    /// <summary>The oracle raster key, or null when the request names no build to key it on.</summary>
    /// <param name="request">The request.</param>
    /// <param name="bytes">The oracle PDF's bytes.</param>
    /// <returns>The key, or null.</returns>
    private static OracleRasterKey? OracleKey(DiffPipelineRequest request, byte[] bytes) =>
        request.OracleBuild is { Length: > 0 } build
            ? new OracleRasterKey(build, RasterCache.Sha256(bytes))
            : null;

    /// <summary>
    /// The candidate raster key, or null when there is no adapter to name the options and version.
    /// </summary>
    /// <param name="adapter">The adapter, or null for a prepared candidate.</param>
    /// <param name="request">The request.</param>
    /// <param name="candidateBytes">The candidate PDF's bytes.</param>
    /// <returns>The key, or null.</returns>
    /// <remarks>
    /// FS-13 §3 step 1's key is <c>(input, options, engine version)</c> — the inputs to the render,
    /// not its output — which is what makes it a key at all: it is knowable before the render and
    /// identifies the document the render will produce. When step 1 was skipped there is no such
    /// triple, so a prepared candidate is keyed on its own bytes under the oracle key's shape
    /// instead. That is not a shortcut: two prepared PDF trees are what <c>harness rebaseline</c>
    /// compares, and each side there really is identified by nothing but its build and its bytes.
    /// </remarks>
    private static IRasterKey? CandidateKey(
        ICandidateAdapter? adapter,
        DiffPipelineRequest request,
        byte[] candidateBytes)
    {
        if (adapter is null)
        {
            return request.OracleBuild is { Length: > 0 } build
                ? new OracleRasterKey(build, RasterCache.Sha256(candidateBytes))
                : null;
        }

        byte[] workbook = File.ReadAllBytes(request.WorkbookPath!);

        return new CandidateRasterKey(
            RasterCache.Sha256(workbook),
            adapter.CacheIdentity,
            adapter.Name,
            adapter.Version);
    }

    /// <summary>Rasterises one document, through the cache when there is one and a key for it.</summary>
    /// <param name="cache">The cache, or null.</param>
    /// <param name="key">The key, or null when the document cannot be keyed.</param>
    /// <param name="bytes">The document.</param>
    /// <param name="name">What to call it in an HRN004.</param>
    /// <param name="ct">Cancellation, threaded into the cache and the per-page loop.</param>
    /// <returns>The rasters and what the lookup did.</returns>
    private static (RasterResult Result, RasterCacheOutcome Outcome) Rasterise(
        RasterCache? cache,
        IRasterKey? key,
        byte[] bytes,
        string name,
        CancellationToken ct) =>
        cache is null || key is null
            ? (PdfRaster.Rasterise(bytes, name, ct), RasterCacheOutcome.None)
            : cache.GetOrAdd(key, () => PdfRaster.Rasterise(bytes, name, ct), ct);

    /// <summary>The state a rasterisation failure leaves: HRN004, band D, nothing downstream.</summary>
    /// <param name="request">The request.</param>
    /// <param name="candidate">Step 1's record, or null.</param>
    /// <param name="failed">The failed rasterisation.</param>
    /// <param name="oracleCache">What the cache did for the oracle side.</param>
    /// <param name="candidateCache">What it did for the candidate side.</param>
    /// <param name="side">Which document would not rasterise: <c>oracle</c> or <c>candidate</c>.</param>
    /// <returns>The run state.</returns>
    /// <remarks>
    /// <para>FS-13 §3 step 2: "Rasterisation failure → HRN004, band D, stop." Band D is a property
    /// of a finding list under RUBRIC §6, so the stop carries a <c>C-RENDER-FAIL</c> — RUBRIC §3.1
    /// rule C6's "candidate engine fails to produce a PDF … render error" — beside the HRN. A band D
    /// with no finding could not be reproduced from the rubric, and there is no finding code for "the
    /// harness could not read it": the honest reading of a document that will not rasterise is that
    /// no usable PDF came out of the render.</para>
    /// <para><strong>Which is why the side is named in the detail.</strong> C6's wording is about the
    /// *candidate* engine, and an oracle that will not rasterise is a bad baseline — so on that side
    /// the code is a faithful reading of a step that says "band D" without distinguishing the two,
    /// rather than a claim about the engine. FS-13 gives no second code, so what this front owes is
    /// that a reader can tell them apart without opening the run: the detail says which document,
    /// and the HRN004 line beside it names the file.</para>
    /// </remarks>
    private static DiffPipelineState RasterFailed(
        DiffPipelineRequest request,
        CandidateRenderRecord? candidate,
        RasterResult failed,
        RasterCacheOutcome oracleCache,
        RasterCacheOutcome candidateCache,
        string side) =>
        Stopped(
            request,
            candidate,
            [(int)DiffStep.PageCount, (int)DiffStep.RegionAnalysis, (int)DiffStep.TextDiff],
            new PipelineFinding(
                FindingCodes.RenderFail,
                null,
                "the " + side + " document did not rasterise: "
                    + (failed.Diagnostic?.Line ?? "no diagnostic")),
            failed.Diagnostic is null ? [] : [failed.Diagnostic],
            oracleCache,
            candidateCache);

    /// <summary>
    /// The state a rasterisation <em>refusal</em> leaves: HRN023, no finding, no band, no document
    /// (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="candidate">Step 1's record, or null.</param>
    /// <param name="refused">The refused rasterisation.</param>
    /// <param name="oracleCache">What the cache did for the oracle side.</param>
    /// <param name="candidateCache">What it did for the candidate side.</param>
    /// <returns>The run state.</returns>
    /// <remarks>
    /// <para><strong>The side is not named, and that is the difference from
    /// <see cref="RasterFailed"/>.</strong> That one names it because <c>C-RENDER-FAIL</c> is a claim
    /// about a render and a reader has to be able to tell whose. This one makes no claim about either
    /// render: the page is past a ceiling of this harness's, so which document happens to carry it
    /// says nothing about that document — and the <c>HRN023</c> line already names the file and the
    /// page, which is the whole of what an operator needs to go and look.</para>
    /// <para><strong>No finding, so no band.</strong> Step 1's record is kept — it cost an engine run
    /// and it is evidence about the candidate whether or not the pair was ever compared — and
    /// nothing else is: <see cref="DiffPipelineState.Findings"/> is empty, so
    /// <see cref="DiffPipelineState.Verdict"/> would read band A, which is exactly why
    /// <see cref="DiffPipelineState.NotMeasured"/> is set beside it. Reading the one without the
    /// other is a clean pass for a file nobody measured, and the caller that composes
    /// <c>score.json</c> checks <c>NotMeasured</c> first for that reason.</para>
    /// </remarks>
    private static DiffPipelineState RasterRefused(
        DiffPipelineRequest request,
        CandidateRenderRecord? candidate,
        RasterResult refused,
        RasterCacheOutcome oracleCache,
        RasterCacheOutcome candidateCache) =>
        new(
            request.CorpusId,
            candidate,
            null,
            [],
            [(int)DiffStep.PageCount, (int)DiffStep.RegionAnalysis, (int)DiffStep.TextDiff],
            [],
            refused.Diagnostic is null ? [] : [refused.Diagnostic],
            oracleCache,
            candidateCache)
        {
            NotMeasured = refused.NotMeasured,
        };

    /// <summary>The state a stop leaves.</summary>
    /// <param name="request">The request.</param>
    /// <param name="candidate">Step 1's record, or null.</param>
    /// <param name="skipped">The step numbers not reached.</param>
    /// <param name="finding">The finding that stopped the file.</param>
    /// <param name="diagnostics">Any HRN entries recorded on the way.</param>
    /// <param name="oracleCache">What the cache did for the oracle side.</param>
    /// <param name="candidateCache">What it did for the candidate side.</param>
    /// <returns>The run state.</returns>
    private static DiffPipelineState Stopped(
        DiffPipelineRequest request,
        CandidateRenderRecord? candidate,
        IReadOnlyList<int> skipped,
        PipelineFinding finding,
        IReadOnlyList<HarnessDiagnostic> diagnostics,
        RasterCacheOutcome? oracleCache = null,
        RasterCacheOutcome? candidateCache = null) =>
        new(
            request.CorpusId,
            candidate,
            null,
            [],
            skipped,
            [finding],
            diagnostics,
            oracleCache ?? RasterCacheOutcome.None,
            candidateCache ?? RasterCacheOutcome.None);

    /// <summary>
    /// A document's name for a diagnostic: repo-relative where it is under the repo, and with the one folder
    /// it lies in where it is not. That folder is the corpus id or Excel's build. What is above it stays out:
    /// the diagnostic ends in a finding, and the finding may end in a published table.
    /// </summary>
    /// <param name="path">The document's path.</param>
    /// <returns>The name to print.</returns>
    private static string Name(string path)
    {
        string full = Path.GetFullPath(path);

        return full.StartsWith(HarnessRepoPaths.Root, StringComparison.Ordinal)
            ? HarnessRepoPaths.Relative(full)
            : Path.GetFileName(Path.GetDirectoryName(full)) + "/" + Path.GetFileName(full);
    }
}
