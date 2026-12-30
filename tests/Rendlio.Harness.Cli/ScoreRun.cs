using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §7's <c>harness score --profile &lt;p&gt; [--ids …]</c>: steps 1–6 for the given files.
/// </summary>
/// <remarks>
/// <para><strong>The gate comes first, before anything is rendered.</strong> No fidelity result
/// over a corpus file may be produced or circulated while RUBRIC §12 is unsigned. §12 was signed on
/// 2026-11-27 (RE-1144) and the oracle pin behind it was set the same day (RE-1143), so what stops
/// a corpus run here is now FS-13 §2.5's font-profile lock, two steps further on;
/// the order is unchanged and deliberately so, because an operator who registered a rig while the
/// rubric was still unsigned must not thereby start scoring.
/// So <see cref="RubricSignatureGate"/> runs before the oracle pin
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
    internal sealed record Options(string Profile, IReadOnlyList<string>? Ids)
    {
        /// <summary>How many files are measured at the same time. The numbers do not depend on it.</summary>
        internal int Jobs { get; init; } = 1;

        /// <summary>A directory the page-1 table is written to besides the run's own, or null.</summary>
        internal string? Table { get; init; }

        /// <summary>
        /// The directory of an earlier run's page-1 table, which is then what "before" and <see cref="NoWorse"/> mean,
        /// or null for the published one.
        /// </summary>
        internal string? Against { get; init; }

        /// <summary>
        /// Whether the verdict is the published page-1 table's: 1 when a file is worse than in it, and not for what
        /// the rubric says about a single file, which is in the table.
        /// </summary>
        internal bool NoWorse { get; init; }

        /// <summary>How to ask whether what makes the numbers is main's, given the repo root; nobody asks by default.</summary>
        internal Func<string, MainState> State { get; init; } = static _ => MainState.Unasked;

        /// <summary>Whether the program under test has the formula library, which the published table is taken without.</summary>
        internal Func<bool> HasFormulaLibrary { get; init; } = RendlioSheetsCli.HasFormulaLibrary;
    }

    /// <summary>What one file's run produced, for the verdict line and for FS-13 §4.2's gate.</summary>
    /// <param name="Id">The corpus id.</param>
    /// <param name="Band">Its RUBRIC §6 band.</param>
    /// <param name="Criticals">
    /// How many CRITICAL findings stood behind that band. Carried out of the run rather than
    /// re-derived from the letter, because FS-13 §4.2 rule 3's second disjunct — "or any new
    /// CRITICAL" — cannot be read off a band D that was already a band D.
    /// </param>
    /// <param name="ScorePath">Where the <c>score.json</c> went, as output names it.</param>
    /// <param name="WorstFindings">
    /// FS-13 §3 step 6's up-to-ten worst findings — what §4.2 rule 3's auto-filed issue carries.
    /// </param>
    /// <param name="Honesty">RUBRIC §8's verdict on the same file, under the same profile.</param>
    internal sealed record Scored(
        string Id,
        char Band,
        int Criticals,
        string ScorePath,
        IReadOnlyList<ScoreFinding> WorstFindings,
        HonestFlaggingResult Honesty);

    /// <summary>What one whole scoring run produced.</summary>
    /// <param name="ExitCode">The FS-13 §4.2 exit code this leg earns on its own.</param>
    /// <param name="Scored">Every file it scored, in the order it scored them.</param>
    /// <param name="Unmeasured">
    /// Every id the leg could not measure, in the order the loop met them: one that ended FS-13 §3
    /// with an unhandled exception, and one that was still inside §3 when its budget expired. The
    /// two are one list because a caller does with them the same thing — name them, gate nothing on
    /// them, carry them forward — and the line that named each one on stderr is where the two
    /// reasons are told apart. Ordinal ids and no profile: a leg runs under one profile and the
    /// caller knows which.
    /// </param>
    /// <remarks>
    /// <para>The list is what <c>run --nightly</c> gates on (FS-13 §4.2) and what <c>run --smoke</c>
    /// gates on (§4.1); <c>score</c> and <c>competitors</c> take the exit code and drop it. Handed
    /// back rather than re-read from the <c>runs/</c> tree, so a gate over two profiles is a gate
    /// over what those two legs measured and not over whatever happens to be on disk.</para>
    /// <para><strong><c>ExitCode</c> alone no longer says whether anything was measured.</strong>
    /// Before a crash could be survived, every exit 2 came from <see cref="Refused"/> and carried an
    /// empty <c>Scored</c>, so "exit 2 ⟹ this leg judged nothing" held by construction and a caller
    /// could branch on the code. It no longer does: a leg that scored 359 files and crashed on one
    /// exits 2 with 359 rows. A caller deciding whether it has anything to gate must ask
    /// <c>Scored</c>, and <c>Unmeasured</c> is what it names in its own verdict — <c>NightlyRun</c>
    /// is the caller where both matter.</para>
    /// </remarks>
    internal sealed record Outcome(
        int ExitCode,
        IReadOnlyList<Scored> Scored,
        IReadOnlyList<string> Unmeasured);

    /// <summary>
    /// Runs the verb.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="roots">Where each tier's corpus, oracle and run trees live.</param>
    /// <param name="isolation">
    /// What FS-13 §1.6 permits this run. A store entry's candidate render, compat report,
    /// <c>score.json</c> and adjudication sidecar are written under the store's run root, and the
    /// verdict that names them is admitted only because the run is on the registered machine.
    /// </param>
    /// <param name="options">The verb's options.</param>
    /// <param name="stdout">Where the verdict goes.</param>
    /// <param name="stderr">Where diagnostics go.</param>
    /// <param name="adapters">How to build the engine adapter, or null for the Rendlio Sheets CLI.</param>
    /// <param name="fileBudget">
    /// FS-13 §3's per-file budget, or null for <see cref="RunBudget.PerFile"/>. A parameter and not
    /// a constant read in place because the only way to assert the budget is to let one expire, and
    /// a suite that waited fifteen minutes to do it would not be run.
    /// </param>
    /// <param name="ct">Cancellation, threaded into every step of every file.</param>
    /// <returns>The FS-13 §4.2 exit code, and every file the run scored.</returns>
    /// <exception cref="ArgumentNullException">Any required argument is null.</exception>
    internal static async Task<Outcome> ExecuteAsync(
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy isolation,
        Options options,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters = null,
        TimeSpan? fileBudget = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(isolation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        // Asked before anything is measured, which takes minutes, and not at the end: main may move while this runs.
        MainState main = options.State(repoRoot);
        if (options.Table is not null
            && Path.GetRelativePath(Path.Combine(repoRoot, FirstPageTable.PublishedDirectory), options.Table) == ".")
        {
            if ((main.Refusal ?? (options.HasFormulaLibrary() ? RendlioSheetsCli.TablesAreWithoutTheLibrary : null)) is { } refusal)
            {
                stderr.WriteLine("harness score: " + refusal);
                return Refused();
            }

            if (main.Note is not null)
            {
                stderr.WriteLine("harness score: " + main.Note);
            }
        }

        // Read now as well: this run may write over the earlier one.
        string beforePath = Path.Combine(
            options.Against ?? Path.Combine(repoRoot, FirstPageTable.PublishedDirectory), FirstPageTable.JsonFileName);
        FirstPageTable? before = File.Exists(beforePath) ? FirstPageTable.Read(File.ReadAllText(beforePath)) : null;
        if (before?.FontProfile != options.Profile)
        {
            before = null;
        }

        if (options.Against is not null && before is null)
        {
            stderr.WriteLine(
                "harness score: there is no " + FirstPageTable.JsonFileName + " with the numbers of '" + options.Profile
                    + "' in " + options.Against + ". Every run leaves one beside its scores, and " + Verbs.TableOption
                    + " writes another.");
            return Refused();
        }

        string corpusName = roots.CorpusName;

        CorpusScanner.Result scanned = roots.Scan();
        if (scanned.Entries.Count == 0)
        {
            // The rule `validate`, `intake` and `oracle-export` all apply: a run that looked at
            // nothing must never report that nothing is wrong.
            stderr.WriteLine(
                "harness score: '" + corpusName + "' holds no " + CorpusScanner.PublicTierDirectory
                    + "/<id>/ or " + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry, so"
                    + " there is nothing to score.");
            return Refused();
        }

        if (options.Table is not null
            && Path.GetRelativePath(Path.Combine(repoRoot, FirstPageTable.PublishedDirectory), options.Table) == "."
            && File.Exists(Path.Combine(roots.Data, LeftOut.FileName)))
        {
            stderr.WriteLine(
                "harness score: the published table has a row for every public test workbook, and " + corpusName
                    + " is without some of them (" + LeftOut.FileName + "). It is written where all of them are.");
            return Refused();
        }

        if (Select(scanned.Entries, options.Ids, Verbs.ScoreVerb, stderr) is not { } entries)
        {
            return Refused();
        }

        // THE GATE, AND IT IS FIRST. Ahead of the oracle pin, ahead of the font profile, ahead of
        // every other reason this run might not proceed — because those are reasons the run cannot
        // score, and this is the one saying it may not. An operator who reads "pins no oracle build"
        // and registers a rig has been told to fix the wrong thing; worse, a run that failed the
        // other checks first would pass the gate the day they were fixed, without anyone having
        // looked at RUBRIC §12. The list is every document the run WOULD read, whether or not it
        // turns out to be scorable: one built from the scorable subset would let a corpus whose
        // oracles are all missing slip past the refusal on a technicality.
        if (Authorise(repoRoot, config, entries, roots.OracleFor, Verbs.ScoreVerb, stderr)
            is not { } authority)
        {
            return Refused();
        }

        if (config.Oracle.Baseline is not { } baseline)
        {
            stderr.WriteLine(
                "harness score: " + RepoLocator.ConfigRelativePath + " pins no oracle build, so"
                    + " there is no baseline to score against. FS-13 §2.1 registers the rig in"
                    + " docs/ops/oracle-rig.md and §2.3 copies its build and channel into the config.");
            return Refused();
        }

        IReadOnlyList<OracleBacklogEntry> backlog =
            OracleBacklog.Compute(entries, baseline, roots.OracleFor);

        FontProfileSelector.Result selected =
            FontProfileSelector.Select(repoRoot, config, options.Profile, directoryOverride: null);
        if (selected.Profile is not { } profile)
        {
            foreach (string finding in selected.Findings)
            {
                stderr.WriteLine(finding);
            }

            return Refused();
        }

        // RUBRIC §8's two run-wide inputs, read once and ahead of the first file. A registry that
        // will not read is exit 2 for the reason every other upstream refusal is: nothing was
        // judged, and a run that scored on without the milestones would report a clean corpus
        // because it could not compute a single obligation.
        HonestFlaggingPolicy.Result honesty = HonestFlaggingPolicy.Load(repoRoot, config.Release);
        if (honesty.Policy is not { } policy)
        {
            stderr.WriteLine(
                "harness score: spec/features.yaml does not read, so RUBRIC §8's honest-flagging"
                    + " test has no milestone for any tag. gen-features validate owns these"
                    + " findings.");
            foreach (string finding in honesty.Findings)
            {
                stderr.WriteLine("  " + finding);
            }

            return Refused();
        }

        return await ScoreAllAsync(
                repoRoot,
                config,
                roots,
                isolation,
                entries,
                backlog,
                baseline,
                profile,
                authority,
                policy,
                stdout,
                stderr,
                adapters,
                fileBudget ?? RunBudget.PerFile,
                options,
                main.Number,
                before,
                ct)
            .ConfigureAwait(false);
    }

    /// <summary>What measuring one file produced.</summary>
    /// <param name="File">Its score, or null when it has none.</param>
    /// <param name="Errored">Whether an error-severity diagnostic was recorded.</param>
    /// <param name="NotMeasurable">Whether the run gave the file up without judging it.</param>
    private sealed record Measured(Scored? File, bool Errored, bool NotMeasurable)
    {
        /// <summary>Its row of the page-1 table, or null when nothing was compared.</summary>
        internal FirstPageRow? Row { get; init; }

        /// <summary>What was written about the file, held until its turn to be reported comes.</summary>
        internal string Lines { get; init; } = string.Empty;

        /// <summary>The engine build that was run, or null when none was.</summary>
        internal string? EngineVersion { get; init; }
    }

    /// <summary>What the exporter wrote where a workbook's PDF would have stood, or null.</summary>
    private static string? Note(string oracleRoot, OracleBaseline baseline, CorpusEntry entry)
    {
        string path = Path.Combine(
            oracleRoot, baseline.Directory, entry.DirectoryName + OracleRecord.RefusedSuffix);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    /// <summary>Writes the page-1 table beside the run and prints its numbers.</summary>
    /// <remarks>
    /// A confidential file adds to the numbers and has no row, wherever the run is: the table is the one
    /// document of a run that is meant to be published.
    /// </remarks>
    /// <returns>What is worse than before, or null when there is no such table of this profile.</returns>
    private static IReadOnlyList<string>? WriteTable(
        string repoRoot,
        TierRoots roots,
        IsolationPolicy isolation,
        OracleBaseline baseline,
        ActiveFontProfile profile,
        string engineVersion,
        IReadOnlyList<(CorpusEntry Entry, FirstPageRow Row)> rows,
        Options options,
        string? mainContent,
        FirstPageTable? before,
        TextWriter stdout)
    {
        var composed = FirstPageTable.Compose(
            engineVersion,
            baseline,
            profile.Name,
            [.. rows.Where(static row => IsPublic(row.Entry)).Select(static row => row.Row)],
            [.. rows.Where(static row => !IsPublic(row.Entry)).Select(static row => row.Row)],
            mainContent);

        string own = Path.Combine(roots.Runs, engineVersion, profile.Name);
        foreach (string target in options.Table is null ? [own] : new[] { own, options.Table })
        {
            HarnessReports.Write(isolation, Path.Combine(target, FirstPageTable.JsonFileName), composed.ToJson());
            HarnessReports.Write(isolation, Path.Combine(target, FirstPageTable.MarkdownFileName), composed.ToMarkdown());
        }

        stdout.WriteLine();
        stdout.WriteLine("page 1: " + FirstPageTable.Sentence(composed.Summary) + ".");
        if (composed.Private is { } counts)
        {
            stdout.WriteLine("page 1, confidential files: " + FirstPageTable.Sentence(counts) + ".");
        }

        // The file from GitHub goes without a few of the workbooks, and names them. Those are no loss; any other that the
        // table has and this run has not is one.
        IReadOnlyList<string> elsewhere = before is null || options.Ids is not null
            ? []
            : LeftOut.Of(roots.Data, before.Files.Select(static row => row.Id), composed.Files.Select(static row => row.Id));
        if (elsewhere.Count > 0)
        {
            before = before! with { Files = [.. before.Files.Where(row => !elsewhere.Contains(row.Id, StringComparer.Ordinal))] };
            stdout.WriteLine(LeftOut.Said(elsewhere));
        }

        IReadOnlyList<string>? worse = null;
        if (before is not null)
        {
            string than = options.Against is null ? FirstPageTable.Published : FirstPageTable.Earlier;
            worse = composed.Worse(before, everything: options.Ids is null);
            string[] red = worse.Count == 0 ? [] : ["Worse than " + than + ":", .. worse.Select(static line => "  " + line)];
            foreach (string line in composed.Against(before, than).Concat(red))
            {
                stdout.WriteLine(line);
            }
        }

        stdout.WriteLine("table: " + RepoLocator.Display(repoRoot, Path.Combine(own, FirstPageTable.MarkdownFileName)));
        return worse;
    }

    private static bool IsPublic(CorpusEntry entry) =>
        entry is { Tier: CorpusTier.Public, InStore: false }
            && !ConfidentialIsolation.IsConfidentialId(entry.DirectoryName);

    /// <summary>A leg that judged nothing: FS-13 §4.2 exit 2, with no measurement to gate on.</summary>
    private static Outcome Refused() => new(Program.ExitInfrastructure, [], []);

    /// <summary>Runs steps 1–6 over every entry that has an oracle, and writes the verdict.</summary>
    private static async Task<Outcome> ScoreAllAsync(
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy isolation,
        IReadOnlyList<CorpusEntry> entries,
        IReadOnlyList<OracleBacklogEntry> backlog,
        OracleBaseline baseline,
        ActiveFontProfile profile,
        ScoringAuthority authority,
        HonestFlaggingPolicy policy,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        TimeSpan budget,
        Options options,
        string? mainContent,
        FirstPageTable? before,
        CancellationToken ct)
    {
        string corpusName = roots.CorpusName;
        List<Scored> scored = [];
        List<string> unmeasured = [];
        List<(CorpusEntry Entry, FirstPageRow Row)> rows = [];
        bool failed = false;
        bool refused = false;
        int skipped = 0;
        string? engineVersion = null;

        // Files are measured side by side and reported in tree order, each with its own lines: what a run
        // writes is the same whatever order the files finish in.
        using var gate = new SemaphoreSlim(Math.Max(1, options.Jobs));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var started = new List<(CorpusEntry Entry, Task<Measured> Work)>();

        foreach (CorpusEntry entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            // Keyed on the RELATIVE path, never on the id. Two roots are scanned in confidential
            // mode, and an id is unique only within one of them: a `CNF-0001` in the store and a
            // `CNF-0001` somebody planted in the checkout are two entries, two backlog rows and one
            // name, so keying on the name matches both and `Single` throws — turning the HRN008 that
            // FS-13 §1.6 requires for the checkout's copy into an unhandled exception and exit 2.
            // `Compute` emits one row per entry carrying that entry's own `RelativePath`, and
            // `CorpusScanner.StorePrefix` is there precisely so the two roots cannot collide in it,
            // so this lookup is unique by construction. `ExportPlan.Build` keys the same way.
            OracleBacklogEntry state = backlog.Single(row =>
                string.Equals(row.RelativePath, entry.RelativePath, StringComparison.Ordinal));

            string? note = state.State == OracleState.Queued ? Note(roots.OracleFor(entry), baseline, entry) : null;
            bool empty = string.Equals(note, OracleRecord.PrintsNothing, StringComparison.Ordinal);

            switch (state.State)
            {
                case OracleState.Queued when empty:
                    break;

                case OracleState.Queued:
                    // HRN002 is warn: an oracle that has not been exported yet is a backlog item and
                    // not a fidelity result, so the file is not scored and the run is not failed by
                    // it. `harness oracle-export` is the verb that clears it.
                    stderr.WriteLine(Hrn.BaselineMissing(state.Id, baseline.Directory).Line);
                    stderr.WriteLine("  " + (note is null ? state.Reason : "Excel's reason: " + note));
                    rows.Add((entry, note is null
                        ? FirstPageRow.Without(state.Id, FirstPageOutcomes.NotMeasured, "no PDF of Excel's yet")
                        : FirstPageRow.Without(state.Id, FirstPageOutcomes.NotInExcel, note)));
                    skipped++;
                    continue;

                case OracleState.Refused:
                    stderr.WriteLine(Hrn.ConfidentialBreach(state.Id).Line);
                    stderr.WriteLine("  " + state.Reason);
                    failed = refused = true;
                    continue;

                case OracleState.Exported:
                default:
                    break;
            }

            started.Add((entry, MeasureAsync(entry, empty, stop.Token)));
        }

        async Task<Measured> MeasureAsync(CorpusEntry entry, bool empty, CancellationToken token)
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using var lines = new StringWriter(CultureInfo.InvariantCulture) { NewLine = stderr.NewLine };

                // Synchronised, because a file that outlasts its budget is let go of and not ended: it may
                // still write while its lines are being read.
                var log = TextWriter.Synchronized(lines);
                Measured measured = await WithinBudgetAsync(
                        entry.DirectoryName,
                        budget,
                        log,
                        file => ScoreOneAsync(
                            repoRoot,
                            config,
                            entry,
                            baseline,
                            roots.OracleFor(entry),
                            empty,
                            roots.RunsFor(entry),
                            isolation,
                            profile,
                            authority,
                            policy,
                            log,
                            adapters,
                            file),
                        token)
                    .ConfigureAwait(false);
                lock (log)
                {
                    return measured with { Lines = lines.ToString() };
                }
            }
            finally
            {
                gate.Release();
            }
        }

        foreach ((CorpusEntry entry, Task<Measured> work) in started)
        {
            Measured measured;
            try
            {
                measured = await work.ConfigureAwait(false);
            }
            catch
            {
                // Not one file's failure but the run's own, so the files behind it are not begun.
                await stop.CancelAsync().ConfigureAwait(false);
                throw;
            }

            stderr.Write(measured.Lines);
            (Scored? file, bool errored, bool notMeasurable) = (measured.File, measured.Errored, measured.NotMeasurable);
            engineVersion ??= measured.EngineVersion;
            rows.Add((entry, measured.Row ?? FirstPageRow.Without(
                entry.DirectoryName, FirstPageOutcomes.NotMeasured, "see the run's log")));

            if (notMeasurable)
            {
                // The file has no verdict and the run goes on. Recorded here rather than counted in
                // `failed`, because the two are different answers: `failed` says the corpus was
                // judged and something in it was wrong, and this says part of the corpus was never
                // judged at all. FS-13 §4.2 gives them exit 1 and exit 2, and the exit code below is
                // where the distinction is spent.
                unmeasured.Add(entry.DirectoryName);
                continue;
            }

            failed |= errored;
            if (file is not null)
            {
                scored.Add(file);
            }
        }

        if (scored.Count == 0 && !failed && unmeasured.Count == 0
            && !rows.Any(static row => row.Row.Outcome == FirstPageOutcomes.NothingToPrint))
        {
            stderr.WriteLine(
                "harness score: none of " + Count(entries.Count) + " in '" + corpusName + "' has an"
                    + " oracle under " + baseline.Directory + ", so nothing was scored.");
            return Refused();
        }

        if (unmeasured.Count > 0)
        {
            // The roll-up names the ids and NOT the reason, because there are two of them and each
            // is already on the line that named its own file above — an unhandled exception, or a
            // file still inside §3 when the budget expired. A roll-up that picked one reason for
            // the list would be false of a run that met both.
            stderr.WriteLine(
                "harness score: " + Count(unmeasured.Count) + " could not be measured and "
                    + (unmeasured.Count == 1 ? "has" : "have") + " no verdict: "
                    + string.Join(", ", unmeasured) + ". The reason for each is on the line above"
                    + " that names it.");
        }

        ConfidentialIsolation.WriteLines(
            isolation,
            stdout,
            [.. Lines(scored, corpusName, baseline, profile, policy, skipped)]);

        IReadOnlyList<string>? worse = engineVersion is null
            ? null
            : WriteTable(repoRoot, roots, isolation, baseline, profile, engineVersion, rows, options, mainContent, before, stdout);

        // Three outcomes, in the order this repo's own rule ranks them — FS-13 §4.2 lists its three
        // codes and does not order them, exactly as `NightlyRun` and `CompetitorRun` say where they
        // make the same choice. Infrastructure first: a leg that could not measure part of the
        // corpus has not gated it, and reporting a gate failure instead would say the corpus was
        // judged and found wanting. The aggregate is still written above — an operator reading a
        // crashed run needs the bands of the files that did score, and withholding them would make
        // the one crash cost the whole report a second time.
        if (unmeasured.Count > 0)
        {
            return new Outcome(Program.ExitInfrastructure, scored, unmeasured);
        }

        if (options.NoWorse)
        {
            if (worse is null)
            {
                stderr.WriteLine(
                    "harness score: " + Verbs.NoWorseOption + " needs " + FirstPageTable.PublishedDirectory + "/"
                        + FirstPageTable.JsonFileName + " with the numbers of '" + profile.Name + "', and there is none.");
                return new Outcome(Program.ExitInfrastructure, scored, unmeasured);
            }

            failed = refused || worse.Count > 0;
        }

        return new Outcome(failed ? Program.ExitGateFailure : Program.ExitPass, scored, unmeasured);
    }

    /// <summary>
    /// FS-13 §3's per-file budget: steps 1–6 over one entry, or the run's word that it waited long
    /// enough.
    /// </summary>
    /// <param name="id">The corpus id, for the diagnostic.</param>
    /// <param name="budget">How long this run gives one file.</param>
    /// <param name="stderr">Where the diagnostic goes.</param>
    /// <param name="score">Steps 1–6, given the token this method will cancel if it gives up.</param>
    /// <param name="ct">The caller's cancellation, which is a different thing entirely.</param>
    /// <returns>What the file scored, or the not-measurable answer the budget produces.</returns>
    /// <remarks>
    /// <para><strong>THE BUDGET IS THE LOOP'S PATIENCE AND NOT A LIMIT ON THE WORK.</strong> Nothing
    /// here stops the file: <c>PDFtoImage</c>'s <c>Conversion.ToImage</c> takes no
    /// <see cref="CancellationToken"/> and the page it is inside is not interruptible from managed
    /// code, so a cooperative token threaded deeper would be observed at the next step boundary and
    /// a document that never reaches one would be exactly as unbounded as before. What this does is
    /// give the <em>run</em> a bound: past the budget the loop stops waiting, reports the file as
    /// unmeasured and moves to the next id, and the abandoned work finishes or does not on its own
    /// time. That is the whole of what makes a nightly over this corpus terminate (FS-13
    /// <c>OPEN-37</c>, measured 2026-12-04 on a run that was still on one document twenty-five
    /// minutes later).</para>
    /// <para><strong>What abandoning costs, stated rather than hidden.</strong> The work keeps its
    /// thread, its memory and whatever native call it is inside until the process exits. Three
    /// things bound the damage and none of them is luck: every artefact a scoring run writes is
    /// under <c>runs/&lt;version&gt;/&lt;profile&gt;/&lt;id&gt;/</c> or, for the extractions, under a
    /// directory named for the same id, so an abandoned writer and the files after it never reach
    /// one path; the token IS cancelled on the way out, so an abandoned file that is merely slow
    /// rather than stuck unwinds at its next step boundary instead of running to completion; and the
    /// one thing the two DO share — <paramref name="stderr"/>, which an abandoned file can still
    /// write a diagnostic to — is <c>Console.Error</c> under the verb, which
    /// <see cref="TextWriter"/> hands out synchronized. A line may therefore arrive out of order
    /// after a budget expiry, and cannot arrive interleaved with another.</para>
    /// <para><strong>Why the cancellation cannot be the caller's.</strong>
    /// <see cref="ScoreOneAsync"/> deliberately does not contain
    /// <see cref="OperationCanceledException"/> — a cancelled run is the caller's decision about the
    /// whole run and has no verdict to give — so a budget that surfaced as one would escape the loop
    /// and kill the run, which is the behaviour this whole change exists to end. The linked source
    /// below is therefore never awaited after it is cancelled: its exception is observed and
    /// dropped, and the only <see cref="OperationCanceledException"/> that can leave this method is
    /// <paramref name="ct"/>'s own.</para>
    /// </remarks>
    private static async Task<Measured> WithinBudgetAsync(
        string id,
        TimeSpan budget,
        TextWriter stderr,
        Func<CancellationToken, Task<Measured>> score,
        CancellationToken ct)
    {
        // Two locals for one object, and the pair is CA2000's own prescribed shape for a disposable
        // whose ownership leaves the method on one path: `owned` is what the `finally` disposes and
        // is nulled the instant the continuation below takes over, while `abandon` is the non-null
        // reference everything else — including that continuation's closure — reads.
        var owned = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            CancellationTokenSource abandon = owned;

            // NOT a bare call, and not `Task.Run` either.
            //
            // Not a bare call, because an async method runs SYNCHRONOUSLY until its first await that
            // actually yields, and steps 1–6 hold long stretches with no yield in them at all — the
            // rasterisation that provoked this budget is one — so calling `score` on this thread
            // would block here and the race below would never be reached.
            //
            // Not `Task.Run`, because that queues to the thread pool and the budget would then
            // measure the queue as well as the work: on a saturated pool the pool grows by one
            // thread every half-second, so a file could be reported over budget having never
            // started, which is a diagnostic about the machine wearing a corpus file's name. That
            // is not hypothetical — it is what the first draft of `ScoreVerbTests`'s budget row
            // measured. `LongRunning` gets a thread of its own and starts on it now.
            //
            // What it does NOT do, so that nothing later is built on the stronger reading: hold that
            // thread for the whole file. The delegate runs on it only as far as the first await that
            // yields, which in production is step 1 waiting on the engine process — everything after
            // that resumes on the pool as before. The claim here is about when the work STARTS.
            Task<Measured> work = Task.Factory
                .StartNew(
                    () => score(abandon.Token),
                    abandon.Token,
                    TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach,
                    TaskScheduler.Default)
                .Unwrap();

            using var timer = new CancellationTokenSource();
            var expiry = Task.Delay(budget, timer.Token);

            if (await Task.WhenAny(work, expiry).ConfigureAwait(false) == work)
            {
                // Cancelled and not left to fire: 360 live fifteen-minute timers is what the other
                // reading costs, and `timer` is disposed by the `using` either way.
                await timer.CancelAsync().ConfigureAwait(false);
                return await work.ConfigureAwait(false);
            }

            // Let go of the work FIRST, and decide what the expiry meant afterwards. Both exits from
            // here leave a task running that nobody will await, so both need the same hand-off — and
            // doing it before the branch is what keeps the caller-cancelled path from disposing a
            // source out from under work that is still holding its token.
            await abandon.CancelAsync().ConfigureAwait(false);

            // The abandoned task is never awaited, so its exception would go unobserved and the
            // source it holds a token from would be disposed under it. One continuation answers
            // both: it reads `Exception` to mark it observed, and it disposes the source exactly
            // when the work that held the token is done with it, however long that takes.
            _ = work.ContinueWith(
                finished =>
                {
                    _ = finished.Exception;
                    abandon.Dispose();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            owned = null;

            // The caller's cancellation, on its own terms. `Task.WhenAny` never throws, so without
            // this a run cancelled while a file was in flight would be reported as a file that spent
            // its budget — a diagnostic about the corpus for something that was not about it.
            ct.ThrowIfCancellationRequested();

            stderr.WriteLine(Hrn.ScoringBudget(id, RunBudget.Spell(budget)).Line);
            stderr.WriteLine(
                "  The file is not measured on either side and takes no band — a page this run gave"
                    + " up waiting for is the apparatus meeting a document, not a fidelity result."
                    + " The run continues to the next id and exits "
                    + Program.ExitInfrastructure.ToString(CultureInfo.InvariantCulture)
                    + " (FS-13 §4.2: infrastructure error). FS-13 OPEN-37 carries the budget.");

            return new Measured(null, false, true)
            {
                Row = FirstPageRow.Without(id, FirstPageOutcomes.NotMeasured, "not finished in time"),
            };
        }
        finally
        {
            owned?.Dispose();
        }
    }

    /// <summary>
    /// A multi-line block, indented two spaces per line, for stderr beneath the line that names it.
    /// </summary>
    /// <param name="block">The text — a stack trace, in the one place this is used.</param>
    /// <returns>One string per line, with no trailing empty line.</returns>
    /// <remarks>
    /// The stack is printed and not summarised. It is the only record of where an unpredicted
    /// failure came from — the run goes on, so the process that held it is gone by the time anyone
    /// reads the log — and this path is reached by no passing run, so nothing an operator compares
    /// between runs can be moved by it.
    /// </remarks>
    private static IEnumerable<string> Indent(string block) =>
        block.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(static line => "  " + line.TrimEnd());

    /// <summary>FS-13 §3 steps 1–6 over one corpus entry.</summary>
    /// <returns>
    /// What it scored; whether an error-severity diagnostic was recorded; and whether the file ended
    /// in an exception FS-13 §3 has no branch for. The third is not a stronger form of the second: a
    /// file that failed a gate was measured and a file with no verdict was not, and FS-13 §4.2 gives
    /// them different exit codes for that reason.
    /// </returns>
    private static async Task<Measured> ScoreOneAsync(
        string repoRoot,
        HarnessConfig config,
        CorpusEntry entry,
        OracleBaseline baseline,
        string oracleRoot,
        bool empty,
        string runsRoot,
        IsolationPolicy isolation,
        ActiveFontProfile profile,
        ScoringAuthority authority,
        HonestFlaggingPolicy policy,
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
            return new Measured(null, true, false);
        }

        if (Meta(entry, stderr) is not { } meta)
        {
            return new Measured(null, true, false);
        }

        (string Pdf, OracleRecord Record)? oracle = empty ? null : Oracle(oracleRoot, baseline, id, stderr);
        if (oracle is null && !empty)
        {
            return new Measured(null, true, false);
        }

        // Excel wrote numbers and dates the way its computer is set up, whatever language the workbook
        // was made in, and it printed on one particular day. Both are in the sidecar, and the engine is
        // asked under the same conditions. A sidecar that predates them leaves the entry's own locale and
        // the config's day.
        CandidateRenderOptions render = profile.RenderOptions(
            Culture(oracle?.Record.Regional) ?? meta.Locale,
            oracle?.Record.Day ?? config.ReferenceDate) with
        {
            Deterministic = oracle?.Record.Day is null,
        };
        ICandidateAdapter adapter = adapters is null
            ? new RendlioSheetsCliAdapter(render)
            : adapters(render);

        // ONE DOCUMENT MAY NOT COST EVERY DOCUMENT AFTER IT. FS-13 §3 is where a scoring run spends
        // its time and where it meets arbitrary third-party input, and a step that throws without
        // this takes down the entries the loop has not reached as well as the one it is on: no
        // verdict, no aggregate, and the §4.2 nightly gate unable to complete over the corpus at
        // all. Measured 2026-12-04 over the 360-entry public mirror, where `PDFtoImage` met a page
        // it could not allocate and the run ended at the sixtieth id. `PdfRaster`'s budget closes
        // that cause; this closes the class, because the shape being survived is by definition the
        // one nobody predicted.
        //
        // WHAT IS DELIBERATELY OUTSIDE IT. The adapter above, and everything before it. A factory
        // that builds an adapter other than the pin it was asked for is `CompetitorRun`'s own
        // invariant and is run-wide: every file after it would be filed under a version nobody
        // pinned, so surviving it would spread the fault rather than contain it. The rule this
        // try/catch draws is that a failure to measure ONE DOCUMENT is contained and a failure of
        // the run's own apparatus is not — which is why the seam is the adapter and not the loop.
        //
        // `OperationCanceledException` is filtered out for the second half of the same rule: a
        // cancelled run is the caller's decision about the whole run and has no verdict to give.
        try
        {
            // §1.2's run shape, under whichever root this entry's tier writes into: `paths.runs` for the
            // public tier, and `<store>/runs/` for an entry the registered store holds. The shape itself
            // is the same one under both — `Fs13RunLayoutContractTests` holds the artefact names to
            // §1.2's line, and a second shape for the store would put that line's contract in two
            // places.
            string runDirectory = Path.Combine(runsRoot, adapter.Version, profile.Name, id);

            // What an earlier run left here is not this run's. A render that dies would otherwise be judged
            // on the report of the one before it.
            if (Directory.Exists(runDirectory))
            {
                Directory.Delete(runDirectory, recursive: true);
            }

            Directory.CreateDirectory(runDirectory);

            byte[]? excel = oracle is { } printed ? await File.ReadAllBytesAsync(printed.Pdf, ct).ConfigureAwait(false) : null;
            string candidate = Path.Combine(runDirectory, CandidateFileName);
            if (excel is null || PdfRaster.PageCount(excel) == 0)
            {
                return await NothingInExcelAsync(
                        repoRoot, id, workbook.Path, candidate, runDirectory, baseline, adapter, profile, authority,
                        isolation, ct)
                    .ConfigureAwait(false);
            }

            DiffPipelineState state = await DiffPipeline
                .RunAsync(
                    new DiffPipelineRequest(
                        id,
                        oracle!.Value.Pdf,
                        candidate,
                        workbook.Path,
                        baseline.Directory,

                        // Step 3's per-sheet half (FS-13 §3 step 3, amended 2026-11-27). Null for a v1
                        // sidecar, which the pipeline reads as "no per-sheet comparison" rather than as
                        // a comparison against nothing — `harness pagecount` is the verb that reports
                        // such a file as uncounted, because its whole output is that comparison, and a
                        // scoring run still has every other measurement to make on it.
                        oracle.Value.Record.SheetPages),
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

            // FS-13 `OPEN-36`: a page past the raster budget, and so a file with nothing measured on
            // either side. Ahead of step 4, which would otherwise be asked to measure regions over a
            // page list that is empty because no raster exists — and ahead of step 6, which would
            // compose a `score.json` whose finding-free verdict is band A. The file is reported the way
            // every other unscorable file is reported, `(null, true)`: no row in the aggregate, and the
            // run fails on the error-severity diagnostic rather than on a band nobody measured.
            if (state.NotMeasured is { } unmeasured)
            {
                foreach (HarnessDiagnostic diagnostic in state.Diagnostics)
                {
                    stderr.WriteLine(diagnostic.Line);
                }

                stderr.WriteLine("  " + unmeasured);

                // Page 1 needs one page of each side, whatever the rest is.
                FirstPageFacts first = FirstPage.Measure(
                    excel, await File.ReadAllBytesAsync(candidate, ct).ConfigureAwait(false), ct);
                return new Measured(null, true, false)
                {
                    Row = first.Likeness is null ? null : FirstPageRow.Of(id, first, band: null),
                    EngineVersion = adapter.Version,
                };
            }

            // Step 4. The workbook probe source is FS-13 §3 step 4's third, and this run HAS a workbook
            // — so it gets the two-argument factory. The no-argument one records "this run has no
            // workbook to probe", which its own remarks say "would be false" of a call site like this,
            // and every score run reaches here past a `workbook.Path is null` return.
            //
            // Both halves are real. The workbook half reads the anchors and the @sqrefs; the layout half
            // runs FS-01 §3.1's report-free intake and then FS-03 §13.1's probe, under the pins THIS
            // run's candidate render was invoked with — the same `render` record the argument vector is
            // built from, so the probe and the document it measures cannot be given different fonts, a
            // different culture or a different reference date. The geometry defers its read to the first
            // sheet it is asked about, so a workbook holding neither a chart nor a CF range still costs
            // nothing and still records a MEASURED empty set with no HRN013 (FS-13 §3 step 4,
            // consequence (a)); what it records instead of the old intake-gap HRN013 is per-page
            // rectangles.
            state = RegionAnalysis.Run(
                state,
                [
                    new OracleRegionMasks(excel),
                    RegionSources.WorkbookProbes(
                        new WorkbookProbeReader(workbook.Path),
                        LayoutProbeGeometry.Hosted(workbook.Path, render)),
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
                new OracleInfo(baseline.Build, baseline.Channel),
                profile.Name);

            ScoreJson score = ScoreDocument.Compose(authority, pins, state, ct);
            string path = Path.Combine(runDirectory, ScoreDocument.FileName);
            HarnessReports.Write(isolation, path, ScoreDocument.Render(score));

            // HRN010 — post-emit, over the bytes that were written rather than over the record the
            // serializer was handed. A composer that dropped a field would pass a check on its own input.
            if (ScoreSchema.Validate(File.ReadAllText(path), id) is { } invalid)
            {
                stderr.WriteLine(invalid.Line);

                // Which page could not be measured, and over how many window positions — the run-state
                // half of the refusal, which the written bytes have no field for. Not a guarantee that
                // holds only on the runs the guard happens to refuse: this list is non-empty only for a
                // state step 4 ran over, step 4 runs only when no FS-13 §3 stop fired, and ScoreSchema
                // refuses every empty ssimPerPage that carries neither step-3 code — so a page nobody could
                // measure always reaches this loop. Empty on a refusal for any other reason.
                foreach (string absence in ScoreDocument.UnmeasuredPages(state))
                {
                    stderr.WriteLine("  " + absence);
                }

                errored = true;
            }

            // RUBRIC §8, over the compat report step 1 captured. It is not part of `score.json`: §3.1's
            // shape is closed and validated field for field above, so the honest-flagging verdict goes
            // where the run's other conclusions go — HRN012 per miss on stderr, the file's outcome and
            // the run's aggregate on stdout.
            (HonestFlaggingResult honesty, bool honestyErrored) =
                HonestFlaggingOf(id, meta, state, profile, policy, stderr);

            errored |= honestyErrored;

            Adjudicate(runDirectory, id, score, state.Regions, authority, isolation);

            FirstPageFacts facts = FirstPage.Explain(
                state.Candidate is { DocumentExists: false } dead
                    ? FirstPage.NoDocument(PdfRaster.PageCount(excel) ?? 0, dead.ExitCode, FoundNothing(dead.Report))
                    : FirstPage.Measure(excel, await File.ReadAllBytesAsync(candidate, ct).ConfigureAwait(false), ct),
                score.WorstFindings);

            return new Measured(
                new Scored(
                    id,
                    score.Verdict.Band,
                    score.Verdict.Criticals,
                    RepoLocator.Display(repoRoot, path),
                    score.WorstFindings,
                    honesty),
                errored,
                false)
            {
                Row = FirstPageRow.Of(id, facts, score.Verdict.Band),
                EngineVersion = adapter.Version,
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            stderr.WriteLine(
                "harness score: " + id + " ended FS-13 §3 with an unhandled "
                    + exception.GetType().FullName + ", so the file has no verdict. The run"
                    + " continues to the next id and exits "
                    + Program.ExitInfrastructure.ToString(CultureInfo.InvariantCulture)
                    + " (FS-13 §4.2: infrastructure error).");

            foreach (string line in Indent(exception.ToString()))
            {
                stderr.WriteLine(line);
            }

            return new Measured(null, false, true);
        }
    }

    /// <summary>The engine's side of a workbook Excel prints nothing of (FS-13 §3.2).</summary>
    /// <remarks>
    /// Printing nothing is Excel's answer, not a failed export. When the engine finds nothing to print
    /// either, the two agree: there is no page to compare, so the file has no band and no number, and it
    /// counts against nobody. When the engine prints it, the page counts differ, which is RUBRIC C1.
    /// </remarks>
    private static async Task<Measured> NothingInExcelAsync(
        string repoRoot,
        string id,
        string workbook,
        string candidatePdf,
        string runDirectory,
        OracleBaseline baseline,
        ICandidateAdapter adapter,
        ActiveFontProfile profile,
        ScoringAuthority authority,
        IsolationPolicy isolation,
        CancellationToken ct)
    {
        var candidate = CandidateRenderRecord.From(
            await adapter.ConvertAsync(workbook, candidatePdf, ct).ConfigureAwait(false));
        int pages = candidate.DocumentExists
            ? PdfRaster.PageCount(await File.ReadAllBytesAsync(candidatePdf, ct).ConfigureAwait(false)) ?? 0
            : 0;

        if (pages == 0 && (candidate.DocumentExists || FoundNothing(candidate.Report)))
        {
            return new Measured(null, false, false)
            {
                Row = FirstPageRow.Without(id, FirstPageOutcomes.NothingToPrint, null),
                EngineVersion = adapter.Version,
            };
        }

        var counts = new PageCounts(0, pages);
        PipelineFinding finding = pages > 0
            ? new PipelineFinding(
                FindingCodes.PageCount,
                null,
                "Excel prints nothing, candidate has " + pages.ToString(CultureInfo.InvariantCulture) + " page(s)")
            : new PipelineFinding(
                FindingCodes.RenderFail,
                null,
                FindingCodes.RenderFailExitPrefix + candidate.ExitCode.ToString(CultureInfo.InvariantCulture)
                    + " over a workbook Excel prints nothing of");
        var state = new DiffPipelineState(
            id,
            candidate,
            counts,
            [],
            [(int)DiffStep.RegionAnalysis, (int)DiffStep.TextDiff],
            [finding],
            [],
            RasterCacheOutcome.None,
            RasterCacheOutcome.None);

        ScoreJson score = ScoreDocument.Compose(
            authority,
            new ScoreRunPins(
                new EngineInfo(candidate.EngineName, Version(adapter, state)),
                new OracleInfo(baseline.Build, baseline.Channel),
                profile.Name),
            state,
            ct);
        string path = Path.Combine(runDirectory, ScoreDocument.FileName);
        HarnessReports.Write(isolation, path, ScoreDocument.Render(score));

        return new Measured(
            new Scored(
                id,
                score.Verdict.Band,
                score.Verdict.Criticals,
                RepoLocator.Display(repoRoot, path),
                score.WorstFindings,
                HonestFlagging.Evaluate(id, [], candidate.Report, profile.Name)),
            false,
            false)
        {
            Row = FirstPageRow.Of(
                id,
                pages > 0
                    ? FirstPage.NothingInExcel(pages)
                    : FirstPage.NoDocument(0, candidate.ExitCode, nothingToPrint: false),
                score.Verdict.Band),
            EngineVersion = adapter.Version,
        };
    }

    /// <summary>Whether the engine read the workbook and found no page in any of its sheets.</summary>
    private static bool FoundNothing(CompatReportFacts? report) =>
        report is { Sheets.Count: > 0 } && report.Sheets.All(static sheet => sheet.Pages == 0);

    /// <summary>The culture Excel's computer was set to, or null when the sidecar does not say.</summary>
    private static string? Culture(OracleRegionalSettings? regional) =>
        regional is not null
            && int.TryParse(regional.Lcid, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int lcid)
            && Cultures.TryGetValue(lcid, out string? name)
                ? name
                : null;

    // By number and not through CultureInfo, which answers differently on Windows and on Linux. One row
    // per computer Excel has exported on.
    private static readonly Dictionary<int, string> Cultures = new() { [0x0409] = "en-US" };

    /// <summary>
    /// RUBRIC §8's honest-flagging test over one scored file, and the diagnostics it produces.
    /// </summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="meta">The entry's sidecar, whose <c>features</c> list is <em>T(f)</em>.</param>
    /// <param name="state">The run state, whose step-1 record carries the compat report.</param>
    /// <param name="profile">The FS-13 §2.5 profile — the <c>ofl-only</c> clause turns on it.</param>
    /// <param name="policy">The release under test and the registry's milestones.</param>
    /// <param name="stderr">Where the diagnostics go.</param>
    /// <returns>The verdict, and whether an error-severity diagnostic was recorded.</returns>
    /// <remarks>
    /// <para>An unregistered tag is <c>HRN006</c>, FS-13 §1.3 rule 3's own code, and it fails the
    /// run: its milestone is unknown, so it can be neither inside <em>O(f)</em> nor outside it, and
    /// a run that passed over it would let one typo remove a file's whole obligation. That the
    /// sidecar rules belong to <c>harness validate</c> is unchanged — this is not a sixth rule, it
    /// is the one input §8 cannot do without.</para>
    /// <para>A run that produced no compat report is recorded and not judged, and the
    /// <c>C-RENDER-FAIL</c> beside it is what fails the file: RUBRIC §8's subject is "the compat
    /// report produced for <em>f</em>", and reading a report that does not exist as a report saying
    /// nothing would put one failure's blame on a different rule.</para>
    /// </remarks>
    private static (HonestFlaggingResult Result, bool Errored) HonestFlaggingOf(
        string id,
        CorpusMeta meta,
        DiffPipelineState state,
        ActiveFontProfile profile,
        HonestFlaggingPolicy policy,
        TextWriter stderr)
    {
        (IReadOnlyList<string> obligations, IReadOnlyList<string> unknown) = policy.Select(meta.Features);

        bool errored = false;
        foreach (string tag in unknown)
        {
            HarnessDiagnostic diagnostic = Hrn.UnknownTag(tag, id);
            stderr.WriteLine(diagnostic.Line);
            stderr.WriteLine(
                "  RUBRIC §8 needs its milestone to decide whether " + id + "'s report had to flag"
                    + " it.");
            errored |= diagnostic.IsError;
        }

        HonestFlaggingResult result = HonestFlagging.Evaluate(
            id,
            obligations,
            state.Candidate?.Report,
            profile.Name);

        if (!result.Evaluated)
        {
            if (obligations.Count > 0)
            {
                // Not an HRN012 and not a silent pass: the file is out of the aggregate and the run
                // says so, the way FS-13 §3 step 4 records a region source that could not produce
                // its set rather than an empty one.
                stderr.WriteLine(
                    "harness score: " + id + " was not tested against RUBRIC §8 — the run produced"
                        + " no compat report, so its " + Obligations(obligations.Count)
                        + " beyond " + policy.Release + " could not be checked.");
            }

            return (result, errored);
        }

        foreach (HonestFlaggingMiss miss in result.Misses)
        {
            stderr.WriteLine(Hrn.HonestFlagging(miss.Subject, id).Line);
            stderr.WriteLine("  " + miss.Reason);
        }

        return (result, errored || result.Misses.Count > 0);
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

            // Without the build metadata. A render that dies writes no report, the version is then read
            // off the binary, and that spelling carries the commit: one build would be on record as two.
            : (state.Candidate?.EngineVersion ?? adapter.Version).Split('+')[0];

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
        ScoringAuthority authority,
        IsolationPolicy isolation)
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
                isolation,
                Path.Combine(runDirectory, ChartCfAdjudication.FileName),
                ScoreDocument.Render(report));
        }
    }

    /// <summary>The rubric-signature gate over every document this run would read.</summary>
    /// <returns>The authority, or null when the run may not score.</returns>
    internal static ScoringAuthority? Authorise(
        string repoRoot,
        HarnessConfig config,
        IReadOnlyList<CorpusEntry> entries,
        string oracleRoot,
        string verb,
        TextWriter stderr) =>
        Authorise(repoRoot, config, entries, _ => oracleRoot, verb, stderr);

    /// <summary>The rubric-signature gate over every document this run would read.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="entries">Every entry the run would read.</param>
    /// <param name="oracleRootFor">Which oracle root each entry's export lives under.</param>
    /// <param name="verb">The verb, for the refusal.</param>
    /// <param name="stderr">Where the refusal goes.</param>
    /// <returns>The authority, or null when the run may not score.</returns>
    internal static ScoringAuthority? Authorise(
        string repoRoot,
        HarnessConfig config,
        IReadOnlyList<CorpusEntry> entries,
        Func<CorpusEntry, string> oracleRootFor,
        string verb,
        TextWriter stderr)
    {
        RubricDocument.Result rubric = RubricDocument.Version(repoRoot);
        if (rubric.Version is not { } documentVersion)
        {
            stderr.WriteLine("harness " + verb + ": " + rubric.Failure);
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
                Path.Combine(oracleRootFor(entry), entry.DirectoryName + OracleRecord.PdfSuffix),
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
    /// <param name="entries">Every entry the scan found.</param>
    /// <param name="ids">What <c>--ids</c> named, or null for the whole tree.</param>
    /// <param name="verb">The verb, for the diagnostic — <c>score</c> and <c>pagecount</c> share this rule.</param>
    /// <param name="stderr">Where a refusal is written.</param>
    /// <returns>The entries in tree order, or null when an id names no entry.</returns>
    internal static IReadOnlyList<CorpusEntry>? Select(
        IReadOnlyList<CorpusEntry> entries,
        IReadOnlyList<string>? ids,
        string verb,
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
                "harness " + verb + ": no corpus entry is called " + string.Join(", ", unknown)
                    + ". FS-13 §1.1 makes the entry directory's name the id.");
            return null;
        }

        // Tree order, not command-line order: two runs naming one set in two orders have to write
        // the same bytes and the same log.
        return [.. entries.Where(entry => ids.Contains(entry.DirectoryName, StringComparer.Ordinal))];
    }

    /// <summary>A sidecar's text, or the HRN005 that says why this run could not read it.</summary>
    /// <param name="path">The file to read.</param>
    /// <param name="reported">The path HRN005 names — relative, so the line is machine-independent.</param>
    /// <param name="stderr">Where an HRN005 is written.</param>
    /// <returns>The text, or null when the read itself failed.</returns>
    /// <remarks>
    /// <para><strong>Per-document I/O, contained per document.</strong> Both callers below run
    /// BEFORE <c>ScoreOneAsync</c>'s guarded region — deliberately, because the adapter factory
    /// between them is a run-wide invariant that must not be contained — so without this a sidecar
    /// that will not open takes down every entry the loop has not reached, which is the class of
    /// failure this change exists to end. An existence check cannot stand in for it: a file can be
    /// locked, or can move between the check and the read.</para>
    /// <para><strong>HRN005 is already the code for it.</strong> Its text is "meta.yaml missing or
    /// invalid" and its documented subject is a sidecar that is "missing, unreadable, or violates a
    /// §1.3 rule" — so an unreadable one is reported exactly as an unparseable one is, at error
    /// severity, which fails the run (§4.2 exit 1) without ending it. It is not the crash path's
    /// exit 2: the run reached this entry and has an answer about it, which is that its input does
    /// not read.</para>
    /// <para>The exception TYPE leads the reason because it is the same on every box, while
    /// <see cref="Exception.Message"/> is localised by the BCL; the message follows it because a
    /// reader diagnosing a locked file needs the detail the type does not carry.</para>
    /// </remarks>
    private static string? ReadSidecar(string path, string reported, TextWriter stderr)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine(
                Hrn.Sidecar(
                        reported,
                        "unreadable (" + exception.GetType().FullName + "): " + exception.Message)
                    .Line);
            return null;
        }
    }

    /// <summary>One entry's sidecar, for the <c>locale</c> that drives <c>--culture</c>.</summary>
    /// <param name="entry">The corpus entry.</param>
    /// <param name="stderr">Where an HRN005 is written.</param>
    /// <returns>The sidecar, or null when it does not read.</returns>
    internal static CorpusMeta? Meta(CorpusEntry entry, TextWriter stderr)
    {
        if (!File.Exists(entry.SidecarPath))
        {
            stderr.WriteLine(Hrn.Sidecar(entry.RelativePath, "no " + CorpusScanner.SidecarFileName).Line);
            return null;
        }

        // The check above answers the ordinary absent case in §1.3's own words; this answers the
        // file that was there a line ago and is not readable now.
        if (ReadSidecar(entry.SidecarPath, entry.SidecarRelativePath, stderr) is not { } text)
        {
            return null;
        }

        CorpusMetaReader.Result read = CorpusMetaReader.Read(text);
        if (read.Meta is { } meta)
        {
            return meta;
        }

        stderr.WriteLine(Hrn.Sidecar(entry.SidecarRelativePath, string.Join("; ", read.Reasons)).Line);
        return null;
    }

    /// <summary>One entry's oracle PDF and its <c>&lt;id&gt;.oracle.json</c>.</summary>
    /// <param name="oracleRoot">The <c>paths.oracle</c> tree.</param>
    /// <param name="baseline">The pinned build.</param>
    /// <param name="id">The corpus id.</param>
    /// <param name="stderr">Where an HRN005 or HRN003 is written.</param>
    /// <returns>The pair, or null when the sidecar does not read or names another build.</returns>
    internal static (string Pdf, OracleRecord Record)? Oracle(
        string oracleRoot,
        OracleBaseline baseline,
        string id,
        TextWriter stderr)
    {
        string tree = Path.Combine(oracleRoot, baseline.Directory);
        string pdf = Path.Combine(tree, id + OracleRecord.PdfSuffix);
        string sidecar = Path.Combine(tree, id + OracleRecord.FileSuffix);

        // Read through the guard and not with a bare `File.ReadAllText`: the comment below is right
        // that reaching here means the file moved under the run, and a file that MOVED is the case
        // that throws on the way in rather than the one `TryRead` is given a chance to judge.
        if (ReadSidecar(sidecar, id + OracleRecord.FileSuffix, stderr) is not { } text)
        {
            return null;
        }

        if (!OracleRecord.TryRead(text, out OracleRecord? record, out string? reason))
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
    internal const string CandidateFileName = "candidate.pdf";

    /// <summary>The verdict a run writes to stdout.</summary>
    private static List<string> Lines(
        List<Scored> scored,
        string corpusName,
        OracleBaseline baseline,
        ActiveFontProfile profile,
        HonestFlaggingPolicy policy,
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
            lines.Add(
                "  " + file.Id + " band " + file.Band + Honesty(file.Honesty) + " — " + file.ScorePath);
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

        lines.AddRange(HonestFlaggingLines(scored, policy));
        return lines;
    }

    /// <summary>
    /// The honest-flagging block of the verdict: FS-13 §5.2's aggregate, and every file that failed.
    /// </summary>
    /// <param name="scored">Every file the run scored.</param>
    /// <param name="policy">The release under test.</param>
    /// <returns>The lines, in the order they are written.</returns>
    /// <remarks>
    /// <para><strong>Two numbers, because one of them cannot be the verdict.</strong>
    /// <see cref="HonestFlaggingAggregate"/> counts the population RUBRIC §8's corpus-level
    /// requirement names — files with a non-empty <em>O(f)</em> — and FS-13 §5.2's
    /// <c>honestFlagging{files, pass, pct}</c> publishes exactly that. §8's own definition of "f
    /// passes" puts no such restriction on the <c>ofl-only</c> substitution clause, so a file with
    /// no obligation can still fail it, and printing the percentage alone would let a run that
    /// failed read as 100 %. The failure list is over every file, and it is what the exit code
    /// follows.</para>
    /// <para>Percentages are formatted to one decimal, as RUBRIC §10's own worked example writes
    /// them (89/97 = 91.8 %), invariant so two hosts write one verdict.</para>
    /// </remarks>
    private static List<string> HonestFlaggingLines(
        IReadOnlyList<Scored> scored,
        HonestFlaggingPolicy policy)
    {
        var aggregate = HonestFlaggingAggregate.Of([.. scored.Select(file => file.Honesty)]);

        List<string> lines =
        [
            "honest flagging (RUBRIC §8, beyond " + policy.Release + "): "
                + (aggregate.Pct is { } pct
                    ? aggregate.Pass.ToString(CultureInfo.InvariantCulture) + " of "
                        + Count(aggregate.Files) + " pass — "
                        + pct.ToString("0.0", CultureInfo.InvariantCulture) + " %"
                    : "no scored file carries a tag beyond " + policy.Release + "."),
        ];

        foreach (Scored file in scored
            .Where(static file => file.Honesty.Evaluated && !file.Honesty.Passed)
            .OrderBy(static file => file.Id, StringComparer.Ordinal))
        {
            lines.Add(
                "  " + file.Id + " fails: "
                    + string.Join(", ", file.Honesty.Misses.Select(static miss => miss.Subject)));
        }

        foreach (Scored file in scored
            .Where(static file => !file.Honesty.Evaluated && file.Honesty.Obligations.Count > 0)
            .OrderBy(static file => file.Id, StringComparer.Ordinal))
        {
            lines.Add(
                "  " + file.Id + " not tested: the run produced no compat report, so its "
                    + Obligations(file.Honesty.Obligations.Count) + " are unmeasured.");
        }

        return lines;
    }

    /// <summary>
    /// One file's RUBRIC §8 outcome, as its verdict line carries it.
    /// </summary>
    /// <param name="result">The file's result.</param>
    /// <returns>The clause, or the empty string when §8 had nothing to say about the file.</returns>
    /// <remarks>
    /// Nothing rather than "pass" for a file with no obligation under a profile the substitution
    /// clause does not run on: §8 tested it against nothing, and "pass" would claim it took a test
    /// it did not. A failure is always stated, obligations or not, because §8's definition of
    /// "<em>f</em> passes" does not restrict the <c>ofl-only</c> clause to the counted population.
    /// </remarks>
    private static string Honesty(HonestFlaggingResult result)
    {
        if (result.Evaluated)
        {
            return result.Passed
                ? result.Counted ? ", §8 pass" : string.Empty
                : ", §8 fail";
        }

        return result.Obligations.Count > 0 ? ", §8 not tested" : string.Empty;
    }

    private static string Count(int files) =>
        files == 1 ? "1 file" : files.ToString(CultureInfo.InvariantCulture) + " files";

    private static string Obligations(int count) =>
        count == 1
            ? "1 tag"
            : count.ToString(CultureInfo.InvariantCulture) + " tags";
}
