using System.Globalization;
using Rendlio.Harness.Pipeline;
using Rendlio.Ooxml;

namespace Rendlio.Harness.Cli;

/// <summary>Which of FS-13 §7's three battery modes a command line asked for.</summary>
internal enum BatteryMode
{
    /// <summary>Walk a directory, sample it, screen the sample, write the ledger and the plan.</summary>
    Plan,

    /// <summary>Run FS-13 §3 steps 1–6 over every handle desktop Excel opened.</summary>
    Score,

    /// <summary>Compose the counts, and nothing but the counts.</summary>
    Aggregate,
}

/// <summary>
/// FS-13 §7's <c>harness battery (--plan | --score | --aggregate)</c> — §1.8's local fidelity
/// battery.
/// </summary>
/// <remarks>
/// <para><strong>Everything this verb writes is under the registered confidential store, and the
/// verb refuses to run anywhere else.</strong> §1.8's population is third-party workbooks with no
/// redistribution licence, or the operator's own business data; the ruling that admits them admits
/// them to one machine. A run on any other box has no store to write into and is refused before it
/// walks anything — not because the walk would fail, but because a battery that wrote its ledger
/// into a checkout would have created exactly the record §1.8 exists to avoid.</para>
/// <para><strong>The three modes are one verb because they are one run.</strong> A plan mints the
/// handles, an export fills the oracle tree, a score measures the handles that opened and an
/// aggregate composes the counts — all keyed on one run id, all under one directory. They are
/// separate modes rather than separate verbs because the second of the four is not this binary's at
/// all: <c>harness</c> starts no process and drives no Excel, so <c>--plan</c> prints the
/// <c>oracle-runner battery-export</c> line the way <c>oracle-export</c> prints
/// <c>oracle-runner export</c>, and the operator runs it on the rig.</para>
/// <para><strong>The rubric-signature gate, the oracle pin and the font-profile lock are checked in
/// that order and before anything is rendered</strong> — <c>score</c>'s order, for <c>score</c>'s
/// reason. A battery result is a fidelity result: FS-13 §3.1 forbids <em>producing</em> one before
/// RUBRIC §12 is signed, not merely publishing it, and a population with no licence is not a reason
/// to relax a rule about what this engine may claim.</para>
/// </remarks>
internal static class BatteryRun
{
    /// <summary>The verb's own options, as FS-13 §7 writes them.</summary>
    /// <param name="Mode">Which of the three the line asked for.</param>
    /// <param name="Directory">The <c>--dir</c> root — <c>--plan</c> only.</param>
    /// <param name="Dataset">The <c>--dataset</c> name — <c>--plan</c> only.</param>
    /// <param name="Sample">The <c>--sample</c> count — <c>--plan</c> only.</param>
    /// <param name="Seed">The <c>--seed</c> value — <c>--plan</c> only.</param>
    /// <param name="RunId">The <c>--run</c> id — <c>--score</c> and <c>--aggregate</c>.</param>
    /// <param name="Profile">The <c>--profile</c> name — <c>--score</c> only.</param>
    /// <param name="ReportPath">The <c>--report</c> destination — <c>--aggregate</c> only.</param>
    internal sealed record Options(
        BatteryMode Mode,
        string? Directory,
        string? Dataset,
        int? Sample,
        string? Seed,
        string? RunId,
        string? Profile,
        string? ReportPath);

    /// <summary>The machine facts a run may not disclose, read at the process entry point.</summary>
    /// <param name="MachineName">This machine's name, or null when the caller named none.</param>
    /// <param name="UserName">This account's name, or null when the caller named none.</param>
    internal sealed record Host(string? MachineName, string? UserName);

    /// <summary>The markdown rendering's extension, beside a <c>--report</c> aggregate.</summary>
    internal const string MarkdownSuffix = ".md";

    /// <summary>
    /// The committed home of a published aggregate — FS-13 §1.8, and never <c>data/benchmarks/</c>.
    /// </summary>
    /// <remarks>
    /// <c>data/benchmarks/</c> is §5's scoreboard export, whose denominators are the corpus's. A
    /// battery aggregate placed there would move a population nobody licensed into a published
    /// percentage, which is the one thing §1.8 forbids in so many words. This path is documentation:
    /// the verb writes wherever <c>--report</c> points, and the guard is what decides whether the
    /// bytes may go there at all.
    /// </remarks>
    internal const string PublishedDirectory = "docs/internal/fidelity-battery";

    /// <summary>Runs the verb.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="policy">What FS-13 §1.6 permits this run — a store is required.</param>
    /// <param name="options">The verb's options.</param>
    /// <param name="host">The machine facts the leak guard refuses.</param>
    /// <param name="stdout">Where the verdict goes.</param>
    /// <param name="stderr">Where diagnostics go.</param>
    /// <param name="adapters">How to build the engine adapter, or null for the Rendlio Sheets CLI.</param>
    /// <param name="ct">Cancellation, threaded into every handle.</param>
    /// <returns>The FS-13 §4.2 exit code.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than the adapter factory is null.</exception>
    internal static async Task<int> ExecuteAsync(
        string repoRoot,
        HarnessConfig config,
        IsolationPolicy policy,
        Options options,
        Host host,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        if (policy.Store is not { } store)
        {
            // Before the options are validated and before anything is walked: §1.8's population may
            // be read on one registered machine, and a refusal that came after the walk would have
            // read a quarter of a million third-party files to say so.
            stderr.WriteLine(
                "harness battery: FS-13 §1.8 runs only on the registered confidential machine — its"
                    + " population has no redistribution licence, and everything a run writes lives"
                    + " under the store. This machine is not it ("
                    + ConfidentialRunnerMode.RecordPath + ").");
            return Program.ExitInfrastructure;
        }

        return options.Mode switch
        {
            BatteryMode.Plan => Plan(store, options, host, stdout, stderr),
            BatteryMode.Score => await ScoreAsync(
                    repoRoot,
                    config,
                    policy,
                    store,
                    options,
                    stdout,
                    stderr,
                    adapters,
                    ct)
                .ConfigureAwait(false),
            _ => Aggregate(store, options, host, stdout, stderr),
        };
    }

    /// <summary>
    /// <c>--plan</c>: walk the directory, sample it, screen the sample, write the ledger and the
    /// plan, and print the line that runs the export.
    /// </summary>
    private static int Plan(
        ConfidentialStore store,
        Options options,
        Host host,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (Required(options, stderr, ("--dir", options.Directory), ("--dataset", options.Dataset))
            || options.Sample is not { } sample
            || options.Seed is not { } seed)
        {
            if (options.Sample is null || options.Seed is null)
            {
                stderr.WriteLine(
                    "usage: 'battery --plan' requires --dir, --dataset, --sample and --seed —"
                        + " a sample nobody stated a size or a seed for is not reproducible.");
            }

            return Program.ExitInfrastructure;
        }

        if (sample <= 0)
        {
            stderr.WriteLine(
                "harness battery --plan: --sample is "
                    + sample.ToString(CultureInfo.InvariantCulture)
                    + ", and a plan over no file measures nothing. FS-13 §1.8's sample is the n"
                    + " smallest selection keys, and n is at least 1.");
            return Program.ExitInfrastructure;
        }

        // Bounded above as well, and here rather than where the handle is minted. §1.8 rule 4's
        // handle is four digits, so position 10000 has no handle — and the walk and the screen run
        // BEFORE the first handle is minted, so a ceiling left to `Handle`'s own throw would spend
        // the expensive half of the verb over a quarter of a million files and then exit on a stack
        // trace, with no ledger written and nothing naming the limit.
        if (sample > BatteryPopulation.MaxPosition)
        {
            stderr.WriteLine(
                "harness battery --plan: --sample is "
                    + sample.ToString(CultureInfo.InvariantCulture)
                    + ", and FS-13 §1.8 rule 4's handle is "
                    + BatteryPopulation.HandleDigits.ToString(CultureInfo.InvariantCulture)
                    + " digits, so one run samples at most "
                    + BatteryPopulation.MaxPosition.ToString(CultureInfo.InvariantCulture)
                    + " files. Take a larger population in several runs, each with its own seed:"
                    + " a handle is a position in one run's ledger and means nothing across two.");
            return Program.ExitInfrastructure;
        }

        string root = Path.GetFullPath(options.Directory!);
        if (!Directory.Exists(root))
        {
            stderr.WriteLine(
                "harness battery --plan: there is no directory at '" + Forward(root)
                    + "'. FS-13 §1.8's population is a local directory of third-party workbooks; it"
                    + " is never fetched and never committed.");
            return Program.ExitInfrastructure;
        }

        long cap = ResourceLimits.Defaults.MaxFileSizeBytes;
        var census = new Dictionary<BatteryFileClass, int>();
        var inScope = new List<string>();

        foreach (string relativePath in BatteryPopulation.Enumerate(root))
        {
            BatteryFileClass measured = BatteryPopulation.Classify(
                Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)),
                cap);

            census[measured] = census.GetValueOrDefault(measured) + 1;
            if (measured == BatteryFileClass.InScope)
            {
                inScope.Add(relativePath);
            }
        }

        IReadOnlyList<string> sampled = BatteryPopulation.Sample(inScope, seed, sample);

        // The screen runs over the SAMPLE and not over the population, which is FS-13 §1.8's own
        // rule and is a cost decision stated in the FS rather than an optimisation taken here: a
        // guarded parse of seventeen thousand arbitrary files is an unwatched hour, and this project
        // has no per-file watchdog (zoo-sweep does, and is the tool for that question). What the
        // battery owes instead is that the denominator is reported — which is what `screenedOut` is.
        var rows = new List<BatteryLedgerRow>();
        for (int index = 0; index < sampled.Count; index++)
        {
            string absolute = Path.Combine(
                root,
                sampled[index].Replace('/', Path.DirectorySeparatorChar));
            ScreenResult screened = HostileFileScreen.Run(absolute);

            rows.Add(new BatteryLedgerRow(
                BatteryPopulation.Handle(index + 1),
                sampled[index],
                BatteryLedger.Sha256Of(absolute),
                BatteryFileClass.InScope,
                BatteryLedger.Verdict(screened),
                screened.Code));
        }

        string runId = BatteryLedger.RunId(rows);
        string directory = BatteryRunPaths.Root(store, runId);
        Directory.CreateDirectory(directory);

        var plan = new BatteryPlanDocument(
            BatteryDocuments.SchemaVersion,
            options.Dataset!,

            // Resolved once, here. FS-13 §1.8 records "the dir as given", and what a later --score
            // can act on is where that directory actually is: the workbooks are read back through
            // this value from a working directory the scoring run cannot assume.
            Forward(root),
            runId,
            census.Values.Sum(),
            [
                .. Enum.GetValues<BatteryFileClass>()
                    .Where(census.ContainsKey)
                    .Select(value => new BatteryClassCount(value.ToString(), census[value])),
            ],
            census.GetValueOrDefault(BatteryFileClass.InScope),
            census.GetValueOrDefault(BatteryFileClass.MacroEnabled),
            rows.Count,
            seed,
            ScreenedOut(rows));

        File.WriteAllBytes(
            Path.Combine(directory, BatteryLedger.FileName),
            Utf8(BatteryLedger.Render(rows)));
        HarnessReports.Write(
            IsolationPolicy.Public,
            Path.Combine(directory, BatteryDocuments.PlanFileName),
            BatteryDocuments.Render(plan));

        // The plan's own stdout is counts, the run id and the export line — and it goes through the
        // same guard the aggregate does, because a verdict is a thing an operator pastes.
        return Write(
            stdout,
            stderr,
            "the --plan verdict",
            Identities(rows, plan, store, host),
            [
                .. BatteryAggregate.Lines(new BatteryAggregateDocument(
                    plan.SchemaVersion,
                    plan.Dataset,
                    plan.RunId,
                    plan.Enumerated,
                    plan.Classes,
                    plan.InScope,
                    plan.MacroExcluded,
                    plan.Sample,
                    plan.Seed,
                    plan.ScreenedOut,
                    Opened: 0,
                    Refused: 0,
                    Hrn001: 0,
                    Profiles: [])).Take(1),
                "  " + Count(rows.Count(row => row.ParsedCleanly))
                    + " of the sample parsed cleanly under FS-12 §5's default limits; "
                    + Count(rows.Count(row => !row.ParsedCleanly)) + " screened out.",
                "Export them with `oracle-runner battery-export --run " + runId + "` on the rig"
                    + " (FS-13 §2.1). This verb computes the ledger and never starts Excel.",
            ]);
    }

    /// <summary>
    /// <c>--score</c>: FS-13 §3 steps 1–6 over every handle desktop Excel opened, under one profile.
    /// </summary>
    /// <remarks>
    /// <para><strong>Through <see cref="DiffPipeline"/> directly and not through
    /// <see cref="ScoreRun"/>.</strong> That verb's every step reads a corpus entry — a directory
    /// under a tier, a <c>meta.yaml</c> for the locale and the feature tags, an
    /// <c>OracleBacklog</c> row keyed on a relative path under a corpus root — and a battery handle
    /// has none of them. Routing one through it would mean inventing a sidecar for a file with no
    /// licence to have one, which is the record §1.8 exists to avoid. What the two share is
    /// everything below step 1: the same pipeline, the same region analysis, the same
    /// <see cref="ScoreDocument"/>, the same post-emit <c>HRN010</c>.</para>
    /// <para><strong>Every file is rendered under <c>en-US</c>, and that is a stated bias of the
    /// score rather than a measurement.</strong> FS-13 §3 step 1 takes <c>--culture</c> from the
    /// entry's sidecar <c>locale</c>; a battery file has no sidecar and its locale is unknown, so one
    /// culture is chosen for the whole population and named. A file whose numbers Excel formatted
    /// under another locale therefore compares two regional shapes and lands at band D through
    /// <c>C-TEXT-NUM</c> — the same shape §3 step 1 already states for built-in ids 15–17, and
    /// FS-13 <c>OPEN-35</c> carries the measurement that would size it.</para>
    /// <para><strong>RUBRIC §8's honest-flagging test is not evaluated.</strong> §8 measures a
    /// report against a corpus file's own <c>features</c> tags, and a battery file has no tags: a
    /// run that evaluated it over an empty obligation set would report a hundred per cent honest
    /// flagging over a population it asked nothing of. FS-13 §1.8 says so, and the aggregate carries
    /// no honest-flagging row.</para>
    /// </remarks>
    private static async Task<int> ScoreAsync(
        string repoRoot,
        HarnessConfig config,
        IsolationPolicy policy,
        ConfidentialStore store,
        Options options,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        CancellationToken ct)
    {
        if (Required(options, stderr, ("--run", options.RunId), ("--profile", options.Profile)))
        {
            return Program.ExitInfrastructure;
        }

        if (Load(store, options.RunId!, BatteryMode.Score, stderr) is not { } run)
        {
            return Program.ExitInfrastructure;
        }

        BatteryExportDocument? export = ReadExport(run.Directory);
        if (export is null)
        {
            stderr.WriteLine(
                "harness battery --score: run " + run.Plan.RunId + " has no "
                    + BatteryDocuments.ExportFileName + ". FS-13 §1.8 scores what desktop Excel"
                    + " opened, so `oracle-runner battery-export --run " + run.Plan.RunId
                    + "` comes first.");
            return Program.ExitInfrastructure;
        }

        var opened = new HashSet<string>(
            export.Handles
                .Where(row => string.Equals(row.Outcome, BatteryExport.Opened, StringComparison.Ordinal))
                .Select(row => row.Handle),
            StringComparer.Ordinal);

        BatteryLedgerRow[] scorable =
            [.. run.Ledger.Where(row => row.ParsedCleanly && opened.Contains(row.Handle))];

        string oracleRoot = BatteryRunPaths.Oracle(run.Directory);

        // THE GATE, AND IT IS FIRST — ahead of the oracle pin and the font-profile lock, which is
        // `score`'s order and `score`'s argument: those are reasons a run cannot score, and this is
        // the one saying it may not. The list is every document the run would read.
        RubricDocument.Result rubric = RubricDocument.Version(repoRoot);
        if (rubric.Version is not { } documentVersion)
        {
            stderr.WriteLine("harness battery --score: " + rubric.Failure);
            return Program.ExitInfrastructure;
        }

        RubricSignatureGate.Result gate = RubricSignatureGate.Check(
            repoRoot,
            config.Rubric.Version,
            config.Rubric.SignedDate,
            documentVersion,
            [
                .. scorable.SelectMany(row => new[]
                {
                    Path.Combine(oracleRoot, row.Handle + OracleRecord.PdfSuffix),
                    Path.Combine(oracleRoot, row.Handle + OracleRecord.FileSuffix),
                }),
            ]);

        if (gate.Authority is not { } authority)
        {
            stderr.WriteLine(gate.Refusal);
            return Program.ExitInfrastructure;
        }

        if (config.Oracle.Baseline is not { } baseline)
        {
            stderr.WriteLine(
                "harness battery --score: " + RepoLocator.ConfigRelativePath + " pins no oracle"
                    + " build, so there is no baseline to score against (FS-13 §2.3).");
            return Program.ExitInfrastructure;
        }

        FontProfileSelector.Result selected =
            FontProfileSelector.Select(repoRoot, config, options.Profile!, directoryOverride: null);
        if (selected.Profile is not { } profile)
        {
            foreach (string finding in selected.Findings)
            {
                stderr.WriteLine(finding);
            }

            return Program.ExitInfrastructure;
        }

        var scored = new List<string>();
        bool errored = false;

        foreach (BatteryLedgerRow row in scorable)
        {
            ct.ThrowIfCancellationRequested();

            (bool measured, bool failed) = await ScoreOneAsync(
                    run,
                    row,
                    oracleRoot,
                    baseline,
                    profile,
                    authority,
                    config,
                    policy,
                    stderr,
                    adapters,
                    ct)
                .ConfigureAwait(false);

            errored |= failed;
            if (measured)
            {
                scored.Add(row.Handle);
            }
        }

        stdout.WriteLine(
            "battery run " + run.Plan.RunId + ": " + Count(scored.Count) + " scored under "
                + profile.Name + " against " + baseline.Directory + ", of " + Count(scorable.Length)
                + " opened and parse-clean.");

        return errored ? Program.ExitGateFailure : Program.ExitPass;
    }

    /// <summary>FS-13 §3 steps 1–6 over one handle.</summary>
    /// <returns>Whether a score was written, and whether an error-severity diagnostic was recorded.</returns>
    private static async Task<(bool Measured, bool Errored)> ScoreOneAsync(
        BatteryRunDirectory run,
        BatteryLedgerRow row,
        string oracleRoot,
        OracleBaseline baseline,
        ActiveFontProfile profile,
        ScoringAuthority authority,
        HarnessConfig config,
        IsolationPolicy policy,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        CancellationToken ct)
    {
        string workbook = Path.Combine(
            run.Plan.Dir.Replace('/', Path.DirectorySeparatorChar),
            row.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        string oraclePdf = Path.Combine(oracleRoot, row.Handle + OracleRecord.PdfSuffix);

        if (!File.Exists(workbook) || !File.Exists(oraclePdf))
        {
            // Named by handle and never by path: §1.8's guard is about artefacts, and a diagnostic
            // is a log. The operator has the ledger.
            stderr.WriteLine(Hrn.Sidecar(
                row.Handle,
                !File.Exists(workbook)
                    ? "the workbook the ledger records is no longer under the --dir root"
                    : "no oracle was exported for this handle").Line);
            return (false, true);
        }

        CandidateRenderOptions render = profile.RenderOptions(BatteryCulture, config.ReferenceDate);
        ICandidateAdapter adapter = adapters is null
            ? new RendlioSheetsCliAdapter(render)
            : adapters(render);

        string runDirectory = Path.Combine(run.Directory, profile.Name, row.Handle);
        Directory.CreateDirectory(runDirectory);

        OracleRecord? sidecar = Sidecar(oracleRoot, row.Handle);

        // NO PER-FILE BUDGET HERE, and that is a recorded gap rather than an oversight — FS-13
        // `OPEN-38`. §3's amendment of 2026-12-04 budgets one corpus file and every verb that scores
        // one against an oracle; this is the §3 pipeline reached from §1.8 instead, so the page that
        // cannot be rasterised is still unbounded here. §1.8's population is arbitrary third-party
        // input, which makes this the likeliest place to meet one and the gap worth naming twice.
        //
        // What blocks the budget is not the wait but the OUTCOME: §3 answers a file it gave up on
        // with §4.2's exit 2, and this verb has no infrastructure arm for a scored run (the loop
        // above ends `errored ? ExitGateFailure : ExitPass`), so a timed-out handle could only be
        // reported as a gate failure — the corpus speaking about a file nobody measured, which is
        // the misattribution `HRN023` and `HRN024` exist to prevent. Giving §1.8 an answer is §1.8's
        // decision, and `OPEN-38` carries it.
        DiffPipelineState state = await DiffPipeline
            .RunAsync(
                new DiffPipelineRequest(
                    row.Handle,
                    oraclePdf,
                    Path.Combine(runDirectory, ScoreRun.CandidateFileName),
                    workbook,
                    baseline.Directory,
                    sidecar?.SheetPages),
                adapter,

                // No raster cache and no extraction store, the reason `score` gives for the first
                // and §1.8 gives for the second: RUBRIC §1.3's "reproducible from the stored rasters
                // and text extractions" is a rule about a corpus finding somebody will cite, and a
                // battery finding is never cited per file — it is one row of a histogram. Storing a
                // third-party file's text layer under the store would be keeping the content of a
                // workbook this project has no licence to keep.
                cache: null,
                extractions: null,
                ct)
            .ConfigureAwait(false);

        state = RegionAnalysis.Run(
            state,
            [
                new OracleRegionMasks(File.ReadAllBytes(oraclePdf)),
                RegionSources.WorkbookProbes(
                    new WorkbookProbeReader(workbook),
                    LayoutProbeGeometry.Hosted(workbook, render)),
            ],
            ct);

        foreach (HarnessDiagnostic diagnostic in state.Diagnostics)
        {
            stderr.WriteLine(diagnostic.Line);
        }

        bool errored = state.Diagnostics.Any(static diagnostic => diagnostic.IsError);

        var pins = new ScoreRunPins(
            new EngineInfo(state.Candidate?.EngineName ?? adapter.Name, adapter.Version),
            new OracleInfo(
                sidecar?.ExcelBuild ?? baseline.Build,
                sidecar?.Channel ?? baseline.Channel),
            profile.Name);

        ScoreJson score = ScoreDocument.Compose(authority, pins, state, ct);
        string path = Path.Combine(runDirectory, ScoreDocument.FileName);
        HarnessReports.Write(policy, path, ScoreDocument.Render(score));

        if (ScoreSchema.Validate(File.ReadAllText(path), row.Handle) is { } invalid)
        {
            stderr.WriteLine(invalid.Line);
            foreach (string absence in ScoreDocument.UnmeasuredPages(state))
            {
                stderr.WriteLine("  " + absence);
            }

            errored = true;
        }

        return (true, errored);
    }

    /// <summary>
    /// <c>--aggregate</c>: the counts, checked, then written and printed.
    /// </summary>
    private static int Aggregate(
        ConfidentialStore store,
        Options options,
        Host host,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (Required(options, stderr, ("--run", options.RunId)))
        {
            return Program.ExitInfrastructure;
        }

        if (Load(store, options.RunId!, BatteryMode.Aggregate, stderr) is not { } run)
        {
            return Program.ExitInfrastructure;
        }

        BatteryExportDocument export = ReadExport(run.Directory)
            ?? new BatteryExportDocument(
                BatteryDocuments.SchemaVersion,
                run.Plan.RunId,
                string.Empty,
                Opened: 0,
                Refused: 0,
                Hrn001: 0,
                Abandoned: null,
                Handles: []);

        // The one thing a battery run produces that may leave the store is this document, and its
        // whole claim is that the counts are over the sample §1.8 says they are over. An export that
        // stopped before the end of its queue cannot support that claim: the handles behind the stop
        // were never handed to Excel, so an aggregate would report bands over the part of the
        // population the rig got to and name the sample size the run was planned for. Refused rather
        // than qualified, because there is no honest number to put in the published counts and a
        // qualifier in a document of counts is a footnote a reader of the JSON does not get.
        if (export.Abandoned is { } stopped)
        {
            stderr.WriteLine(
                "harness battery --aggregate: run " + run.Plan.RunId + " did not finish its export — "
                    + stopped + ". FS-13 §1.8's aggregate is counts over the sample, so a run that"
                    + " stopped part-way through the queue has none to publish. Re-run"
                    + " `oracle-runner battery-export --run " + run.Plan.RunId + "` on the rig.");
            return Program.ExitInfrastructure;
        }

        var scored = new List<BatteryScoredHandle>();
        foreach (string profile in Profiles(run.Directory))
        {
            foreach (BatteryLedgerRow row in run.Ledger)
            {
                string directory = Path.Combine(run.Directory, profile, row.Handle);
                string scorePath = Path.Combine(directory, ScoreDocument.FileName);
                if (!File.Exists(scorePath))
                {
                    continue;
                }

                string json = File.ReadAllText(scorePath);
                if (ScoreSchema.Validate(json, row.Handle) is { } invalid)
                {
                    stderr.WriteLine(invalid.Line);
                    return Program.ExitGateFailure;
                }

                if (!ScoreSummary.TryRead(json, out ScoreSummary? summary, out string? unreadable))
                {
                    stderr.WriteLine(Hrn.Sidecar(row.Handle, unreadable!).Line);
                    return Program.ExitGateFailure;
                }

                string reportPath = Path.Combine(directory, ICandidateAdapter.ReportFileName);
                scored.Add(new BatteryScoredHandle(
                    profile,
                    summary!,
                    File.Exists(reportPath) ? CompatReportFacts.Read(File.ReadAllText(reportPath)) : null));
            }
        }

        BatteryAggregateDocument aggregate =
            BatteryAggregate.Compose(run.Plan, export, scored);
        BatteryIdentities identities = Identities(run.Ledger, run.Plan, store, host);

        string json2 = BatteryDocuments.Render(aggregate);
        string markdown = BatteryDocuments.RenderMarkdown(aggregate);

        string aggregatePath = Path.Combine(run.Directory, BatteryDocuments.AggregateFileName);
        if (Guard(stderr, json2, aggregatePath, identities)
            || Guard(stderr, markdown, aggregatePath + MarkdownSuffix, identities))
        {
            return Program.ExitGateFailure;
        }

        HarnessReports.Write(IsolationPolicy.Public, aggregatePath, json2);

        if (options.ReportPath is { } report)
        {
            // Both halves, and the markdown beside the JSON under the same stem: FS-13 §1.8's
            // committed home is a pair, because the numbers are read by a person and diffed by a
            // run, and those are different documents of the same thing.
            if (Guard(stderr, json2, report, identities)
                || Guard(stderr, markdown, report + MarkdownSuffix, identities))
            {
                return Program.ExitGateFailure;
            }

            HarnessReports.Write(IsolationPolicy.Public, report, json2);
            HarnessReports.Write(IsolationPolicy.Public, report + MarkdownSuffix, markdown);
        }

        return Write(stdout, stderr, "the --aggregate verdict", identities, BatteryAggregate.Lines(aggregate));
    }

    /// <summary>The culture every battery render is invoked under (FS-13 §1.8).</summary>
    /// <remarks>
    /// One culture for the whole population, because a battery file's own is unknown and there is no
    /// sidecar to read it from. <c>en-US</c> and not the invariant culture: FS-02 §16.3 composes ten
    /// of the thirteen machine-dependent built-in formats out of a real locale's patterns, and the
    /// invariant one is not a locale any Excel exports under.
    /// </remarks>
    internal const string BatteryCulture = "en-US";

    /// <summary>One battery run directory, as a mode reads it back.</summary>
    /// <param name="Directory">Absolute path of <c>&lt;store&gt;/battery/&lt;runId&gt;/</c>.</param>
    /// <param name="Plan">The plan document.</param>
    /// <param name="Ledger">The ledger's rows, in handle order.</param>
    private sealed record BatteryRunDirectory(
        string Directory,
        BatteryPlanDocument Plan,
        IReadOnlyList<BatteryLedgerRow> Ledger);

    /// <summary>Reads a run's plan and ledger, or says why there is none.</summary>
    private static BatteryRunDirectory? Load(
        ConfidentialStore store,
        string runId,
        BatteryMode mode,
        TextWriter stderr)
    {
        string directory = BatteryRunPaths.Root(store, runId);
        string ledgerPath = Path.Combine(directory, BatteryLedger.FileName);
        string planPath = Path.Combine(directory, BatteryDocuments.PlanFileName);

        if (!File.Exists(ledgerPath) || !File.Exists(planPath))
        {
            stderr.WriteLine(
                "harness battery " + Mode(mode) + ": run '" + runId + "' has no "
                    + BatteryLedger.FileName + " and " + BatteryDocuments.PlanFileName
                    + " under the store. FS-13 §1.8 keys everything of one run on its run id, which"
                    + " `battery --plan` mints.");
            return null;
        }

        if (!BatteryLedger.TryRead(File.ReadAllText(ledgerPath), out IReadOnlyList<BatteryLedgerRow>? rows, out string? reason))
        {
            stderr.WriteLine(Hrn.Sidecar(BatteryLedger.FileName, reason!).Line);
            return null;
        }

        if (BatteryDocuments.ReadPlan(File.ReadAllText(planPath)) is not { } plan)
        {
            stderr.WriteLine(Hrn.Sidecar(BatteryDocuments.PlanFileName, "is not a plan document").Line);
            return null;
        }

        return new BatteryRunDirectory(directory, plan, rows!);
    }

    private static BatteryExportDocument? ReadExport(string directory)
    {
        string path = Path.Combine(directory, BatteryDocuments.ExportFileName);
        return File.Exists(path) ? BatteryDocuments.ReadExport(File.ReadAllText(path)) : null;
    }

    /// <summary>The profile directories a run holds, ordinally.</summary>
    /// <remarks>
    /// Ordinal, and not the enumeration order: two aggregates of one run have to write the same
    /// bytes, and the order profiles appear in is one of the two places a host's behaviour could
    /// otherwise reach a committed document.
    /// </remarks>
    private static IReadOnlyList<string> Profiles(string directory) =>
    [
        .. Directory.EnumerateDirectories(directory)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => !string.Equals(name, BatteryRunPaths.OracleDirectory, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>The oracle sidecar beside one handle's export, or null.</summary>
    /// <remarks>
    /// Read through the battery grammar, which is the one place FS-13 §1.3 rule 1's id rule is not
    /// what a sidecar is held to: a handle is not an id, so the corpus reader would refuse a file the
    /// runner correctly wrote. Absent or unreadable is not a refusal here — §3 step 3's per-sheet
    /// half is what it feeds, and that half is unrun for a sidecar that carries no reading (§3's
    /// amendment of 2026-11-27, consequence 4).
    /// </remarks>
    private static OracleRecord? Sidecar(string oracleRoot, string handle)
    {
        string path = Path.Combine(oracleRoot, handle + OracleRecord.FileSuffix);
        return File.Exists(path)
            && OracleRecord.TryRead(
                File.ReadAllText(path),
                OracleIdGrammar.BatteryHandle,
                out OracleRecord? record,
                out _)
                ? record
                : null;
    }

    /// <summary>The sampled files the FS-12 §5 screen refused, counted by warning code.</summary>
    private static IReadOnlyList<BatteryCodeCount> ScreenedOut(IReadOnlyList<BatteryLedgerRow> rows) =>
    [
        .. rows
            .Where(row => !row.ParsedCleanly)
            .GroupBy(row => row.Code ?? row.Screen, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new BatteryCodeCount(group.Key, group.Count())),
    ];

    /// <summary>What this run may not disclose.</summary>
    private static BatteryIdentities Identities(
        IReadOnlyList<BatteryLedgerRow> rows,
        BatteryPlanDocument plan,
        ConfidentialStore store,
        Host host) =>
        new(
            [.. rows.Select(row => row.RelativePath)],
            plan.Dir,
            store.Root,
            plan.RunId,
            plan.Seed,
            host.MachineName,
            host.UserName);

    /// <summary>Writes a verdict, having checked all of it against FS-13 §1.8's guard first.</summary>
    private static int Write(
        TextWriter stdout,
        TextWriter stderr,
        string destination,
        BatteryIdentities identities,
        IReadOnlyList<string> lines)
    {
        if (Guard(stderr, string.Join("\n", lines), destination, identities))
        {
            return Program.ExitGateFailure;
        }

        foreach (string line in lines)
        {
            stdout.WriteLine(line);
        }

        return Program.ExitPass;
    }

    /// <summary>Whether the guard refused, having written the HRN022 when it did.</summary>
    private static bool Guard(
        TextWriter stderr,
        string text,
        string destination,
        BatteryIdentities identities)
    {
        if (BatteryLeakGuard.Check(text, Forward(destination), identities) is not { } leak)
        {
            return false;
        }

        stderr.WriteLine(leak.Line);
        stderr.WriteLine(
            "  FS-13 §1.8's aggregate is counts. Nothing was written: a battery artefact naming a"
                + " file would be the per-file record the section exists to forbid.");
        return true;
    }

    /// <summary>Refuses a mode that was given none of the options FS-13 §7 requires of it.</summary>
    /// <returns><see langword="true"/> when something required is missing.</returns>
    private static bool Required(
        Options options,
        TextWriter stderr,
        params (string Name, string? Value)[] required)
    {
        string[] missing = [.. required.Where(pair => pair.Value is null).Select(pair => pair.Name)];
        if (missing.Length == 0)
        {
            return false;
        }

        // A usage error and not a gate failure: FS-13 §7's row states the whole grammar, and the
        // per-mode requirements are checked here rather than in the parser because the table's
        // option list is per verb and these are per mode.
        stderr.WriteLine(
            "usage: 'battery " + Mode(options.Mode) + "' requires " + string.Join(" and ", missing)
                + " — " + Verbs.Find(Verbs.BatteryVerb)!.Usage);
        return true;
    }

    private static string Mode(BatteryMode mode) => mode switch
    {
        BatteryMode.Plan => Verbs.PlanOption,
        BatteryMode.Score => Verbs.ScoreOption,
        _ => Verbs.AggregateOption,
    };

    private static byte[] Utf8(string text) =>
        new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);

    private static string Forward(string path) => path.Replace('\\', '/');

    private static string Count(int files) =>
        files == 1 ? "1 file" : files.ToString(CultureInfo.InvariantCulture) + " files";
}
