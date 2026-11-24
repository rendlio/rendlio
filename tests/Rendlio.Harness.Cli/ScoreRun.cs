using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §7's <c>harness score --profile &lt;p&gt; [--ids …]</c>: steps 1–6 for the given files.
/// </summary>
/// <remarks>
/// <para><strong>The gate comes first, before anything is rendered.</strong> RUBRIC v1.0.0 §12
/// carries three blank signature rows and no fidelity result over a corpus file may be produced or
/// circulated until they are filled. So <see cref="RubricSignatureGate"/> runs before the oracle pin
/// is looked at, before a font profile is verified and before a single candidate is rendered: a
/// refusal that happened after the engine had already written a PDF into <c>runs/</c> would be a
/// refusal to <em>publish</em>, which is not what the rule says. The one thing ahead of it is the
/// corpus scan, because the gate's own question is which documents the run would read.</para>
/// <para><strong>Everything upstream of the corpus speaking is exit 2.</strong> No pinned oracle
/// build, an unverified font profile, an id that is not in the tree, a rubric that will not read —
/// each of those means nothing was judged (FS-13 §4.2). What comes back as exit 1 is a run that
/// judged: an error-severity HRN, which today is an oracle that will not rasterise, a text layer the
/// reader refuses, a page past the alignment bound, or a <c>score.json</c> that fails its own schema
/// check (HRN010).</para>
/// <para><strong>The process start is the adapter's, not this project's.</strong>
/// <c>tests/Rendlio.Harness.Cli</c> holds itself to no <c>Process.Start</c>; FS-13 §3 step 1 renders
/// the candidate by invoking the CLI, and <c>ICandidateAdapter</c> (§6.2) is the seam that crosses
/// the line. The factory is a parameter so a suite can drive the whole verb without the engine
/// binary — and it is what <see cref="CompetitorRun"/> hands a competitor adapter through.</para>
/// <para><strong>This is also the whole of FS-13 §6.</strong> §6 rule 1 makes a competitor run this
/// run with a different step 1, so <c>harness competitors</c> resolves a pin and then calls
/// <see cref="ExecuteAsync"/>; nothing below step 1 knows which engine it is measuring. The one
/// thing that does is <see cref="Version"/>, and that is §6 rule 3 rather than a branch in the
/// pipeline.</para>
/// </remarks>
internal static class ScoreRun
{
    /// <summary>The verb's own options, as FS-13 §7 writes them.</summary>
    /// <param name="Profile">The FS-13 §2.5 profile named by <c>--profile</c>.</param>
    /// <param name="Ids">The ids named by <c>--ids</c>, or null for every entry in the tree.</param>
    internal sealed record Options(string Profile, IReadOnlyList<string>? Ids);

    /// <summary>What one file's run produced, for the verdict line.</summary>
    /// <param name="Id">The corpus id.</param>
    /// <param name="Band">Its RUBRIC §6 band.</param>
    /// <param name="ScorePath">Where the <c>score.json</c> went, as output names it.</param>
    private sealed record Scored(string Id, char Band, string ScorePath);

    /// <summary>
    /// Runs the verb.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="corpusRoot">The corpus root this run works over.</param>
    /// <param name="corpusName">That root, as output names it.</param>
    /// <param name="options">The verb's options.</param>
    /// <param name="stdout">Where the verdict goes.</param>
    /// <param name="stderr">Where diagnostics go.</param>
    /// <param name="adapters">
    /// How to build the engine adapter for one set of render pins, or null for the Rendlio Sheets
    /// CLI.
    /// </param>
    /// <param name="ct">Cancellation, threaded into every step of every file.</param>
    /// <returns>The FS-13 §4.2 exit code.</returns>
    /// <exception cref="ArgumentNullException">Any required argument is null.</exception>
    internal static async Task<int> ExecuteAsync(
        string repoRoot,
        HarnessConfig config,
        string corpusRoot,
        string corpusName,
        Options options,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(corpusRoot);
        ArgumentNullException.ThrowIfNull(corpusName);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        CorpusScanner.Result scanned = CorpusScanner.Scan(corpusRoot);
        if (scanned.Entries.Count == 0)
        {
            // The rule `validate`, `intake` and `oracle-export` all apply: a run that looked at
            // nothing must never report that nothing is wrong.
            stderr.WriteLine(
                "harness score: '" + corpusName + "' holds no " + CorpusScanner.PublicTierDirectory
                    + "/<id>/ or " + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry, so"
                    + " there is nothing to score.");
            return Program.ExitInfrastructure;
        }

        if (Select(scanned.Entries, options.Ids, stderr) is not { } entries)
        {
            return Program.ExitInfrastructure;
        }

        string oracleRoot = RepoLocator.Absolute(repoRoot, config.Paths.Oracle);

        // THE GATE, AND IT IS FIRST. Ahead of the oracle pin, ahead of the font profile, ahead of
        // every other reason this run might not proceed — because those are reasons the run cannot
        // score, and this is the one saying it may not. An operator who reads "pins no oracle build"
        // and registers a rig has been told to fix the wrong thing; worse, a run that failed the
        // other checks first would pass the gate the day they were fixed, without anyone having
        // looked at RUBRIC §12. The list is every document the run WOULD read, whether or not it
        // turns out to be scorable: one built from the scorable subset would let a corpus whose
        // oracles are all missing slip past the refusal on a technicality.
        if (Authorise(repoRoot, config, entries, oracleRoot, stderr) is not { } authority)
        {
            return Program.ExitInfrastructure;
        }

        if (config.Oracle.Baseline is not { } baseline)
        {
            stderr.WriteLine(
                "harness score: " + RepoLocator.ConfigRelativePath + " pins no oracle build, so"
                    + " there is no baseline to score against. FS-13 §2.1 registers the rig in"
                    + " docs/ops/oracle-rig.md and §2.3 copies its build and channel into the config.");
            return Program.ExitInfrastructure;
        }

        IReadOnlyList<OracleBacklogEntry> backlog =
            OracleBacklog.Compute(entries, baseline, oracleRoot);

        FontProfileSelector.Result selected =
            FontProfileSelector.Select(repoRoot, config, options.Profile, directoryOverride: null);
        if (selected.Profile is not { } profile)
        {
            foreach (string finding in selected.Findings)
            {
                stderr.WriteLine(finding);
            }

            return Program.ExitInfrastructure;
        }

        return await ScoreAllAsync(
                repoRoot,
                config,
                corpusName,
                entries,
                backlog,
                baseline,
                oracleRoot,
                profile,
                authority,
                stdout,
                stderr,
                adapters,
                ct)
            .ConfigureAwait(false);
    }

    /// <summary>Runs steps 1–6 over every entry that has an oracle, and writes the verdict.</summary>
    private static async Task<int> ScoreAllAsync(
        string repoRoot,
        HarnessConfig config,
        string corpusName,
        IReadOnlyList<CorpusEntry> entries,
        IReadOnlyList<OracleBacklogEntry> backlog,
        OracleBaseline baseline,
        string oracleRoot,
        ActiveFontProfile profile,
        ScoringAuthority authority,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        CancellationToken ct)
    {
        List<Scored> scored = [];
        bool failed = false;
        int skipped = 0;

        foreach (CorpusEntry entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            OracleBacklogEntry state = backlog.Single(row =>
                string.Equals(row.Id, entry.DirectoryName, StringComparison.Ordinal));

            switch (state.State)
            {
                case OracleState.Queued:
                    // HRN002 is warn: an oracle that has not been exported yet is a backlog item and
                    // not a fidelity result, so the file is not scored and the run is not failed by
                    // it. `harness oracle-export` is the verb that clears it.
                    stderr.WriteLine(Hrn.BaselineMissing(state.Id, baseline.Directory).Line);
                    stderr.WriteLine("  " + state.Reason);
                    skipped++;
                    continue;

                case OracleState.Refused:
                    stderr.WriteLine(Hrn.ConfidentialBreach(state.Id).Line);
                    stderr.WriteLine("  " + state.Reason);
                    failed = true;
                    continue;

                case OracleState.Exported:
                default:
                    break;
            }

            (Scored? file, bool errored) = await ScoreOneAsync(
                    repoRoot,
                    config,
                    entry,
                    baseline,
                    oracleRoot,
                    profile,
                    authority,
                    stderr,
                    adapters,
                    ct)
                .ConfigureAwait(false);

            failed |= errored;
            if (file is not null)
            {
                scored.Add(file);
            }
        }

        if (scored.Count == 0 && !failed)
        {
            stderr.WriteLine(
                "harness score: none of " + Count(entries.Count) + " in '" + corpusName + "' has an"
                    + " oracle under " + baseline.Directory + ", so nothing was scored.");
            return Program.ExitInfrastructure;
        }

        ConfidentialIsolation.WriteLines(stdout, [.. Lines(scored, corpusName, baseline, profile, skipped)]);
        return failed ? Program.ExitGateFailure : Program.ExitPass;
    }

    /// <summary>FS-13 §3 steps 1–6 over one corpus entry.</summary>
    /// <returns>What it scored, and whether an error-severity diagnostic was recorded.</returns>
    private static async Task<(Scored? File, bool Errored)> ScoreOneAsync(
        string repoRoot,
        HarnessConfig config,
        CorpusEntry entry,
        OracleBaseline baseline,
        string oracleRoot,
        ActiveFontProfile profile,
        ScoringAuthority authority,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        CancellationToken ct)
    {
        string id = entry.DirectoryName;

        WorkbookLocation workbook = entry.LocateWorkbook();
        if (workbook.Path is null)
        {
            // The sidecar rules are `harness validate`'s and this verb does not run them (the rule
            // `oracle-export` states). What it cannot do is render a workbook that is not there.
            stderr.WriteLine(Hrn.Sidecar(entry.RelativePath, workbook.Name).Line);
            return (null, true);
        }

        if (Meta(entry, stderr) is not { } meta)
        {
            return (null, true);
        }

        if (Oracle(oracleRoot, baseline, id, stderr) is not { } oracle)
        {
            return (null, true);
        }

        CandidateRenderOptions render = profile.RenderOptions(meta.Locale, config.ReferenceDate);
        ICandidateAdapter adapter = adapters is null
            ? new RendlioSheetsCliAdapter(render)
            : adapters(render);

        string runsRoot = RepoLocator.Absolute(repoRoot, config.Paths.Runs);
        string runDirectory = Path.Combine(runsRoot, adapter.Version, profile.Name, id);
        Directory.CreateDirectory(runDirectory);

        DiffPipelineState state = await DiffPipeline
            .RunAsync(
                new DiffPipelineRequest(
                    id,
                    oracle.Pdf,
                    Path.Combine(runDirectory, CandidateFileName),
                    workbook.Path,
                    baseline.Directory),
                adapter,

                // No raster cache. FS-13 §3 step 1 makes candidate bytes a pure function of
                // (input, options, engine version) so that rasters CAN be cached on that key, and
                // §1.2's pin list has no directory to put one in — a cache root invented here would
                // be a path nobody pinned, and a stale entry under it would score a render nobody
                // made. It is a run-budget question for the nightly front, with a `paths.rasters`
                // beside the other four.
                cache: null,

                // The extraction store, though, is not optional: RUBRIC §1.3 asks every cited
                // finding to be reproducible "from the stored rasters and text extractions", and a
                // C-TEXT-NUM whose two token sequences were thrown away is a CRITICAL nobody can
                // check. Rooted at the configured runs path rather than at the store's own default,
                // which assumes `paths.runs` is still `runs`.
                new TextExtractionStore(Path.Combine(runsRoot, TextExtractionStore.DirectoryName)),
                ct)
            .ConfigureAwait(false);

        // Step 4. The workbook probe source is FS-13 §3 step 4's third, and this run HAS a workbook
        // — so it gets the two-argument factory. The no-argument one records "this run has no
        // workbook to probe", which its own remarks say "would be false" of a call site like this,
        // and every score run reaches here past a `workbook.Path is null` return.
        //
        // The two halves are separately available and the diagnostic says which is missing. The
        // workbook half reads the anchors and the @sqrefs; the layout half is unhosted, because the
        // model and style table FS-03 §13.1's route takes are read by FS-01 readers that take a
        // ReportBuilder this project may not bind (LayoutProbeGeometry.UnhostedReason). So a
        // workbook holding neither a chart nor a CF range is a MEASURED empty set with no HRN013 —
        // the geometry is never asked — and one that holds either records an HRN013 naming the
        // intake gap and how much the workbook half had already read.
        state = RegionAnalysis.Run(
            state,
            [
                new OracleRegionMasks(File.ReadAllBytes(oracle.Pdf)),
                RegionSources.WorkbookProbes(
                    new WorkbookProbeReader(workbook.Path),
                    LayoutProbeGeometry.Unhosted()),
            ],
            ct);

        foreach (HarnessDiagnostic diagnostic in state.Diagnostics)
        {
            stderr.WriteLine(diagnostic.Line);
        }

        bool errored = state.Diagnostics.Any(static diagnostic => diagnostic.IsError);

        // Step 6.
        var pins = new ScoreRunPins(
            new EngineInfo(state.Candidate?.EngineName ?? adapter.Name, Version(adapter, state)),
            new OracleInfo(oracle.Record.ExcelBuild, oracle.Record.Channel),
            profile.Name);

        ScoreJson score = ScoreDocument.Compose(authority, pins, state, ct);
        string path = Path.Combine(runDirectory, ScoreDocument.FileName);
        HarnessReports.Write(path, ScoreDocument.Render(score));

        // HRN010 — post-emit, over the bytes that were written rather than over the record the
        // serializer was handed. A composer that dropped a field would pass a check on its own input.
        if (ScoreSchema.Validate(File.ReadAllText(path), id) is { } invalid)
        {
            stderr.WriteLine(invalid.Line);

            // Which page could not be measured, and over how many window positions — the run-state
            // half of the refusal, which the written bytes have no field for. Not a guarantee that
            // holds only on the runs the guard happens to refuse: this list is non-empty only for a
            // state step 4 ran over, step 4 runs only when no FS-13 §3 stop fired, and ScoreSchema
            // refuses every empty ssimPerPage that carries no C-PAGE-COUNT — so a page nobody could
            // measure always reaches this loop. Empty on a refusal for any other reason.
            foreach (string absence in ScoreDocument.UnmeasuredPages(state))
            {
                stderr.WriteLine("  " + absence);
            }

            errored = true;
        }

        Adjudicate(runDirectory, id, score, state.Regions, authority);

        return (new Scored(id, score.Verdict.Band, RepoLocator.Display(repoRoot, path)), errored);
    }

    /// <summary>
    /// The version FS-13 §3.1's <c>engine.version</c> carries for one run.
    /// </summary>
    /// <param name="adapter">The step-1 adapter this run used.</param>
    /// <param name="state">The run state, for what the render reported about itself.</param>
    /// <returns>The version to record.</returns>
    /// <remarks>
    /// <para><strong>A competitor records its pin; the engine under test records what ran.</strong>
    /// FS-13 §6 rule 3 says it outright — "Every competitor <c>score.json</c> records the pinned
    /// version" — and the two halves of that rule are what make a benchmark figure attributable: the
    /// document names the build the manifest asked for, and an <c>HRN009</c> beside it in the run's
    /// log names the one that answered. Recording the reported version instead would put the drift
    /// into the document and leave the pin nowhere, so a reader could not tell a rebuilt container
    /// from a re-pinned one.</para>
    /// <para>The engine under test has no pin to record. Its
    /// <see cref="ICandidateAdapter.Version"/> is read off the binary the harness is about to run,
    /// so the reported value is the better of two readings of one fact, and the fallback to the
    /// adapter's own is for a run that wrote no compat report.</para>
    /// </remarks>
    private static string Version(ICandidateAdapter adapter, DiffPipelineState state) =>
        adapter is ICompetitorAdapter
            ? adapter.Version
            : state.Candidate?.EngineVersion ?? adapter.Version;

    /// <summary>
    /// FS-13 OPEN-4's two-reviewer review report, for a run that is not a fixture self-test.
    /// </summary>
    /// <remarks>
    /// FS-13 §3.1 splits the two: a fixture's expected chart structure is recorded in its README and
    /// asserted mechanically, and a corpus file's candidates go to two reviewers. So the report is
    /// written exactly where §3.1 asks for it, and <see cref="ScoringAuthority.FixtureOnly"/> is
    /// what says which run this is.
    /// </remarks>
    private static void Adjudicate(
        string runDirectory,
        string id,
        ScoreJson score,
        RegionAnalysisResult? measured,
        ScoringAuthority authority)
    {
        if (authority.FixtureOnly || measured is null)
        {
            return;
        }

        IReadOnlyList<ProbeRegion> regions =
        [
            .. measured.Regions.Select(measurement =>
                new ProbeRegion(measurement.Page, measurement.Kind, measurement.Bounds, measurement.Source)),
        ];

        if (ChartCfAdjudication.Build(id, score.Findings, regions) is { } report)
        {
            HarnessReports.Write(
                Path.Combine(runDirectory, ChartCfAdjudication.FileName),
                ScoreDocument.Render(report));
        }
    }

    /// <summary>The rubric-signature gate over every document this run would read.</summary>
    /// <returns>The authority, or null when the run may not score.</returns>
    private static ScoringAuthority? Authorise(
        string repoRoot,
        HarnessConfig config,
        IReadOnlyList<CorpusEntry> entries,
        string oracleRoot,
        TextWriter stderr)
    {
        RubricDocument.Result rubric = RubricDocument.Version(repoRoot);
        if (rubric.Version is not { } documentVersion)
        {
            stderr.WriteLine("harness score: " + rubric.Failure);
            return null;
        }

        // The entry directory and the oracle tree, per file. The baseline directory is deliberately
        // not part of it: the pin is checked after this, so a run with no pin still has to pass the
        // gate, and what the gate needs to know is where the documents live — not which build
        // exported them.
        string[] inputs =
        [
            .. entries.SelectMany(entry => new[]
            {
                entry.Directory,
                Path.Combine(oracleRoot, entry.DirectoryName + OracleRecord.PdfSuffix),
            }),
        ];

        RubricSignatureGate.Result gate = RubricSignatureGate.Check(
            repoRoot,
            config.Rubric.Version,
            config.Rubric.SignedDate,
            documentVersion,
            inputs);

        if (gate.Authority is { } authority)
        {
            return authority;
        }

        stderr.WriteLine(gate.Refusal);
        return null;
    }

    /// <summary>The entries a run works over: every one, or the ones <c>--ids</c> named.</summary>
    /// <returns>The entries in tree order, or null when an id names no entry.</returns>
    private static IReadOnlyList<CorpusEntry>? Select(
        IReadOnlyList<CorpusEntry> entries,
        IReadOnlyList<string>? ids,
        TextWriter stderr)
    {
        if (ids is null)
        {
            return entries;
        }

        string[] unknown =
        [
            .. ids
                .Where(id => !entries.Any(entry =>
                    string.Equals(entry.DirectoryName, id, StringComparison.Ordinal)))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        if (unknown.Length > 0)
        {
            // A typo in an id is a command line that named nothing, and a run that quietly scored
            // the other four would report a clean corpus while the file somebody asked about went
            // unmeasured.
            stderr.WriteLine(
                "harness score: no corpus entry is called " + string.Join(", ", unknown)
                    + ". FS-13 §1.1 makes the entry directory's name the id.");
            return null;
        }

        // Tree order, not command-line order: two runs naming one set in two orders have to write
        // the same bytes and the same log.
        return [.. entries.Where(entry => ids.Contains(entry.DirectoryName, StringComparer.Ordinal))];
    }

    /// <summary>One entry's sidecar, for the <c>locale</c> that drives <c>--culture</c>.</summary>
    private static CorpusMeta? Meta(CorpusEntry entry, TextWriter stderr)
    {
        if (!File.Exists(entry.SidecarPath))
        {
            stderr.WriteLine(Hrn.Sidecar(entry.RelativePath, "no " + CorpusScanner.SidecarFileName).Line);
            return null;
        }

        CorpusMetaReader.Result read = CorpusMetaReader.Read(File.ReadAllText(entry.SidecarPath));
        if (read.Meta is { } meta)
        {
            return meta;
        }

        stderr.WriteLine(Hrn.Sidecar(entry.SidecarRelativePath, string.Join("; ", read.Reasons)).Line);
        return null;
    }

    /// <summary>One entry's oracle PDF and its <c>&lt;id&gt;.oracle.json</c>.</summary>
    private static (string Pdf, OracleRecord Record)? Oracle(
        string oracleRoot,
        OracleBaseline baseline,
        string id,
        TextWriter stderr)
    {
        string tree = Path.Combine(oracleRoot, baseline.Directory);
        string pdf = Path.Combine(tree, id + OracleRecord.PdfSuffix);
        string sidecar = Path.Combine(tree, id + OracleRecord.FileSuffix);

        if (!OracleRecord.TryRead(File.ReadAllText(sidecar), out OracleRecord? record, out string? reason))
        {
            // OracleBacklog already classified this entry as Exported, which reads the same sidecar
            // through the same parser — so reaching here means the file moved under the run.
            stderr.WriteLine(Hrn.Sidecar(id + OracleRecord.FileSuffix, reason!).Line);
            return null;
        }

        // §2.3: exactly one build is current. The backlog check above compares the sidecar's baseline
        // with the pin, so a disagreement here is the same "it moved under the run" case; HRN003 is
        // the code for a build that is not the pinned one, and it is the honest one to raise.
        if (record!.Baseline != baseline)
        {
            stderr.WriteLine(Hrn.BuildNotPinned(record.Baseline.Directory, baseline.Directory).Line);
            return null;
        }

        return (pdf, record);
    }

    /// <summary>The candidate render's file name inside a run directory (FS-13 §1.2).</summary>
    private const string CandidateFileName = "candidate.pdf";

    /// <summary>The verdict a run writes to stdout.</summary>
    private static List<string> Lines(
        IReadOnlyList<Scored> scored,
        string corpusName,
        OracleBaseline baseline,
        ActiveFontProfile profile,
        int skipped)
    {
        List<string> lines =
        [
            corpusName + ": " + Count(scored.Count) + " scored under " + profile.Name + " against "
                + baseline.Directory
                + (skipped == 0
                    ? "."
                    : ", " + skipped.ToString(CultureInfo.InvariantCulture) + " skipped for want of"
                        + " an oracle."),
        ];

        foreach (Scored file in scored.OrderBy(static file => file.Id, StringComparer.Ordinal))
        {
            lines.Add("  " + file.Id + " band " + file.Band + " — " + file.ScorePath);
        }

        // Counted rather than listed: FS-13 §6's bands are what a scoreboard aggregates, and a run
        // over a hundred files should not need a hundred lines read to find the D.
        foreach (char band in "ABCD")
        {
            int count = scored.Count(file => file.Band == band);
            if (count > 0)
            {
                lines.Add(
                    "band " + band + ": " + count.ToString(CultureInfo.InvariantCulture)
                        + (count == 1 ? " file" : " files"));
            }
        }

        return lines;
    }

    private static string Count(int files) =>
        files == 1 ? "1 file" : files.ToString(CultureInfo.InvariantCulture) + " files";
}
