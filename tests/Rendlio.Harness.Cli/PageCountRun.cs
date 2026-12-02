using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §7's <c>pagecount</c>: step 1 and step 3's per-sheet half, and nothing else.
/// </summary>
/// <remarks>
/// <para><strong>What it leaves out is the point.</strong> Step 2 rasterises two documents at 150
/// dpi and step 4 walks every 11×11 window of every page; this verb does neither, so it costs one
/// candidate render per file and two file reads. That is what makes it runnable over a corpus on a
/// PR-time budget, and it is the whole of the gate FS-13 §4's cheap-gate row asks for.</para>
/// <para><strong>It does not compare document totals, and that is honest rather than
/// incomplete.</strong> Step 3's document-level rule is defined over the two <em>rasters</em> — what
/// pdfium counts in the bytes — and this verb opens neither PDF. The totals it prints are the sums
/// of the two columns it did read, labelled as such; a <c>C-PAGE-COUNT</c> emitted from the engine's
/// own <c>pages.count</c> would be a different measurement wearing step 3's code.</para>
/// <para><strong>It takes the rubric-signature gate, for the same reason <c>score</c> does.</strong>
/// A <c>C-SHEET-PAGE-COUNT</c> is a RUBRIC §3.1 CRITICAL about a corpus file — a fidelity result —
/// and §3.1's gate forbids producing one before RUBRIC §12 is signed, not merely publishing it. The
/// refusal is checked before the oracle pin and before any candidate is rendered, which is the
/// ordering that section fixes.</para>
/// </remarks>
internal static class PageCountRun
{
    /// <summary>What a <c>pagecount</c> run was asked for.</summary>
    /// <param name="Profile">The FS-13 §2.5 font profile the candidate is rendered under.</param>
    /// <param name="Ids">The corpus ids, or null for every entry in the tree.</param>
    internal sealed record Options(string Profile, IReadOnlyList<string>? Ids);

    /// <summary>One file's per-sheet comparison.</summary>
    /// <param name="CorpusId">The file.</param>
    /// <param name="Pairs">Every sheet both sides declared with a page count, in the oracle's order.</param>
    /// <param name="Findings">The <c>C-SHEET-PAGE-COUNT</c> rows, one per diverging sheet.</param>
    /// <param name="OracleOnly">
    /// Visible oracle sheets no pair carries — the report either does not declare that sheet at all
    /// or declares it without a <c>pages</c>, which the pairing treats alike because neither gives a
    /// candidate count to compare.
    /// </param>
    /// <param name="CandidateOnly">
    /// Report sheets carrying a <c>pages</c> that no pair carries, each named once. Not the same as
    /// "the sidecar did not declare it": a sheet the sidecar declares <c>visible: false</c> is
    /// skipped before pairing and so lands here too, which is the committed fixture's <c>Scratch</c>.
    /// </param>
    internal sealed record Counted(
        string CorpusId,
        IReadOnlyList<SheetPagePair> Pairs,
        IReadOnlyList<PipelineFinding> Findings,
        IReadOnlyList<string> OracleOnly,
        IReadOnlyList<string> CandidateOnly);

    /// <summary>What the verb did.</summary>
    /// <param name="ExitCode">FS-13 §4.2's ladder: 0 pass, 1 gate failure, 2 infrastructure error.</param>
    /// <param name="Counted">One entry per file that was compared, in tree order.</param>
    internal sealed record Outcome(int ExitCode, IReadOnlyList<Counted> Counted);

    /// <summary>
    /// Renders each named file and compares its per-sheet page counts against the pinned oracle.
    /// </summary>
    /// <param name="repoRoot">The repo root.</param>
    /// <param name="config">The harness config.</param>
    /// <param name="roots">Where each tier's corpus, oracle and run trees live.</param>
    /// <param name="isolation">What FS-13 §1.6 permits this run.</param>
    /// <param name="options">The profile and the id selection.</param>
    /// <param name="stdout">Where the table goes.</param>
    /// <param name="stderr">Where refusals and HRN lines go.</param>
    /// <param name="adapters">The candidate engine factory, or null for the real CLI.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The exit code and every file's comparison.</returns>
    /// <exception cref="ArgumentNullException">Any required argument is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static async Task<Outcome> ExecuteAsync(
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy isolation,
        Options options,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(isolation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        string corpusName = roots.CorpusName;

        CorpusScanner.Result scanned = roots.Scan();
        if (scanned.Entries.Count == 0)
        {
            // A run that looked at nothing must never report that nothing is wrong — the rule
            // `validate`, `intake`, `oracle-export` and `score` all apply.
            stderr.WriteLine(
                "harness " + Verbs.PageCountVerb + ": '" + corpusName + "' holds no "
                    + CorpusScanner.PublicTierDirectory + "/<id>/ or "
                    + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry, so there is nothing"
                    + " to count.");
            return Refused();
        }

        if (ScoreRun.Select(scanned.Entries, options.Ids, Verbs.PageCountVerb, stderr) is not { } entries)
        {
            return Refused();
        }

        // The gate, and it is first — ScoreRun's own remarks carry the argument for the ordering.
        if (ScoreRun.Authorise(repoRoot, config, entries, roots.OracleFor, Verbs.PageCountVerb, stderr)
            is null)
        {
            return Refused();
        }

        if (config.Oracle.Baseline is not { } baseline)
        {
            stderr.WriteLine(
                "harness " + Verbs.PageCountVerb + ": " + RepoLocator.ConfigRelativePath
                    + " pins no oracle build, so there is no baseline to count against. FS-13 §2.1"
                    + " registers the rig in docs/ops/oracle-rig.md and §2.3 copies its build and"
                    + " channel into the config.");
            return Refused();
        }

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

        return await CountAllAsync(
                repoRoot,
                config,
                roots,
                isolation,
                entries,
                baseline,
                profile,
                stdout,
                stderr,
                adapters,
                ct)
            .ConfigureAwait(false);
    }

    /// <summary>A run that counted nothing: FS-13 §4.2 exit 2.</summary>
    private static Outcome Refused() => new(Program.ExitInfrastructure, []);

    private static async Task<Outcome> CountAllAsync(
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy isolation,
        IReadOnlyList<CorpusEntry> entries,
        OracleBaseline baseline,
        ActiveFontProfile profile,
        TextWriter stdout,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        CancellationToken ct)
    {
        string corpusName = roots.CorpusName;
        IReadOnlyList<OracleBacklogEntry> backlog =
            OracleBacklog.Compute(entries, baseline, roots.OracleFor);
        List<Counted> counted = [];
        bool failed = false;

        foreach (CorpusEntry entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            // Keyed on the RELATIVE path for the reason `ScoreRun` gives at the same lookup: in
            // confidential mode two roots are scanned, an id is unique only within one of them, and
            // a name-keyed `Single` over a `CNF-0001` held by both throws instead of refusing the
            // checkout's copy under HRN008.
            OracleBacklogEntry state = backlog.Single(row =>
                string.Equals(row.RelativePath, entry.RelativePath, StringComparison.Ordinal));

            switch (state.State)
            {
                case OracleState.Queued:
                    // HRN002 is warn, and `score` reads it the same way: a file whose oracle has not
                    // been exported is a backlog item rather than a fidelity result, so it is not
                    // counted and it does not fail the run.
                    stderr.WriteLine(Hrn.BaselineMissing(state.Id, baseline.Directory).Line);
                    stderr.WriteLine("  " + state.Reason);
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

            (Counted? file, bool errored) = await CountOneAsync(
                    config,
                    entry,
                    baseline,
                    roots.OracleFor(entry),
                    roots.RunsFor(entry),
                    profile,
                    stderr,
                    adapters,
                    ct)
                .ConfigureAwait(false);

            failed |= errored;
            if (file is not null)
            {
                counted.Add(file);
            }
        }

        if (counted.Count == 0 && !failed)
        {
            // A run that measured nothing has no verdict to give, and exit 0 would be one. Exit 2
            // for `score`'s reason: the corpus has said nothing.
            stderr.WriteLine(
                "harness " + Verbs.PageCountVerb + ": none of the "
                    + entries.Count.ToString(CultureInfo.InvariantCulture) + " entr"
                    + (entries.Count == 1 ? "y" : "ies") + " in '" + corpusName + "' has an oracle"
                    + " under " + baseline.Directory + " with a per-sheet reading, so nothing was"
                    + " counted.");
            return Refused();
        }

        ConfidentialIsolation.WriteLines(isolation, stdout, [.. Lines(counted, profile.Name)]);

        // FS-13 §4.2's ladder, read as `score` reads it: an error-severity diagnostic and a
        // divergence are both exit 1, and exit 2 is reserved for the refusals above, which are the
        // cases where nothing was measured at all.
        return new Outcome(
            failed || counted.Any(static file => file.Findings.Count > 0)
                ? Program.ExitGateFailure
                : Program.ExitPass,
            counted);
    }

    private static async Task<(Counted? File, bool Errored)> CountOneAsync(
        HarnessConfig config,
        CorpusEntry entry,
        OracleBaseline baseline,
        string oracleRoot,
        string runsRoot,
        ActiveFontProfile profile,
        TextWriter stderr,
        Func<CandidateRenderOptions, ICandidateAdapter>? adapters,
        CancellationToken ct)
    {
        string id = entry.DirectoryName;

        WorkbookLocation workbook = entry.LocateWorkbook();
        if (workbook.Path is null)
        {
            stderr.WriteLine(Hrn.Sidecar(entry.RelativePath, workbook.Name).Line);
            return (null, true);
        }

        if (ScoreRun.Meta(entry, stderr) is not { } meta)
        {
            return (null, true);
        }

        if (ScoreRun.Oracle(oracleRoot, baseline, id, stderr) is not { } oracle)
        {
            return (null, true);
        }

        if (oracle.Record.SheetPages is not { } oracleSheets)
        {
            // A v1 sidecar. Reported and skipped rather than counted as agreement: this verb's whole
            // output is the per-sheet comparison, and a file with nothing on the oracle side would
            // otherwise print as a file whose sheets all agreed.
            stderr.WriteLine(
                Hrn.Sidecar(
                    id + OracleRecord.FileSuffix,
                    "carries no '" + OracleRecord.SheetPagesField + "', so there is no per-sheet"
                        + " reading to compare against (FS-13 §2.2 rule 3: a v1 sidecar). Re-export"
                        + " this file to take one").Line);
            return (null, true);
        }

        CandidateRenderOptions render = profile.RenderOptions(meta.Locale, config.ReferenceDate);
        ICandidateAdapter adapter = adapters is null
            ? new RendlioSheetsCliAdapter(render)
            : adapters(render);

        string runDirectory = Path.Combine(runsRoot, adapter.Version, profile.Name, id);
        Directory.CreateDirectory(runDirectory);

        AdapterResult rendered = await adapter
            .ConvertAsync(workbook.Path, Path.Combine(runDirectory, ScoreRun.CandidateFileName), ct)
            .ConfigureAwait(false);

        if (rendered.Report is not { } report)
        {
            // No compat report is no candidate side at all. Not a C-RENDER-FAIL: that finding is
            // step 1's and belongs to a scoring run, and this verb neither emits a score.json nor
            // computes a band — what it has is a file it could not count, which is HRN020's row.
            stderr.WriteLine(Hrn.CandidateReportUnavailable(id, rendered.ExitCode).Line);
            stderr.WriteLine(
                "  no candidate sheets[] to compare against " + id + OracleRecord.FileSuffix
                    + "'s '" + OracleRecord.SheetPagesField + "'");
            return (null, true);
        }

        // One call, and the table is built from what the comparison itself could not pair rather
        // than from a second reading of the same two lists: the pairing's filters — the hidden
        // sheet, the missing `pages`, the name a report declares twice — live in one place.
        SheetPageComparison compared = SheetPageCounts.Compare(oracleSheets, report.Sheets);
        return (
            new Counted(
                id,
                compared.Pairs,
                compared.Findings,
                compared.OracleOnly,
                compared.CandidateOnly),
            false);
    }

    /// <summary>The per-sheet table, as the verb prints it.</summary>
    /// <param name="counted">Every file that was compared.</param>
    /// <param name="profile">The font profile the candidates were rendered under.</param>
    /// <returns>The lines, in order.</returns>
    /// <remarks>
    /// One row per sheet and a total row per file, because both halves are the answer: the totals
    /// are what a report quotes ("28 against 22") and the rows are what the totals hide. The totals
    /// are labelled as sums of this table rather than as document page counts — see this class's
    /// remarks.
    /// </remarks>
    private static List<string> Lines(List<Counted> counted, string profile)
    {
        List<string> lines =
        [
            "harness " + Verbs.PageCountVerb + " — FS-13 §3 step 3, per sheet (profile " + profile + ")",
            string.Empty,
        ];

        foreach (Counted file in counted)
        {
            lines.Add(file.CorpusId);
            foreach (SheetPagePair pair in file.Pairs)
            {
                lines.Add(
                    "  " + (pair.Match ? " " : "!") + " " + pair.Name + "  "
                        + pair.Oracle.ToString(CultureInfo.InvariantCulture) + "/"
                        + pair.Candidate.ToString(CultureInfo.InvariantCulture));
            }

            foreach (string name in file.OracleOnly)
            {
                lines.Add("  ? " + name + "  oracle only — no candidate sheets[] row with a page count");
            }

            foreach (string name in file.CandidateOnly)
            {
                lines.Add("  ? " + name + "  candidate only — no visible oracle sheetPages row");
            }

            lines.Add(
                "  = total  " + file.Pairs.Sum(static pair => pair.Oracle).ToString(CultureInfo.InvariantCulture)
                    + "/" + file.Pairs.Sum(static pair => pair.Candidate).ToString(CultureInfo.InvariantCulture)
                    + " over " + Sheets(file.Pairs.Count) + " compared");

            foreach (PipelineFinding finding in file.Findings)
            {
                lines.Add("  " + finding.Code + ": " + finding.Detail);
            }

            lines.Add(string.Empty);
        }

        int diverged = counted.Sum(static file => file.Findings.Count);
        lines.Add(
            counted.Count.ToString(CultureInfo.InvariantCulture) + " file(s) compared, "
                + diverged.ToString(CultureInfo.InvariantCulture) + " "
                + FindingCodes.SheetPageCount + ".");
        return lines;
    }

    private static string Sheets(int count) =>
        count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " sheet" : " sheets");
}
