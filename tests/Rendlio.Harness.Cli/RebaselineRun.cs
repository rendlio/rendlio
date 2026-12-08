using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §7's <c>harness rebaseline --old &lt;b1&gt; --new &lt;b2&gt;</c>: §2.4 step 3's
/// oracle-vs-oracle diff, and the review report step 4 is carried out on.
/// </summary>
/// <remarks>
/// <para><strong>Oracle against oracle, so step 1 does not run.</strong> §2.4 step 3 runs the §3
/// pipeline with "old baseline as 'oracle', new baseline as 'candidate'", and neither side is a
/// render: both are PDFs desktop Excel already produced. <see cref="DiffPipeline.RunAsync"/> takes a
/// null adapter for exactly this shape — it is half of what FS-13 asks of that pipeline — so the run
/// starts at step 2 and no engine is asked for anything. Nothing here is a fidelity result about
/// Rendlio Sheets: what it measures is how far one Excel build's output has moved from another's.</para>
/// <para><strong>It refuses on the same gate <c>score</c> does.</strong> An oracle-vs-oracle diff
/// over corpus trees is scoring output — its verdict bands are RUBRIC §6's, computed by the same
/// classifier — so an unsigned RUBRIC §12 stops it, before any tree is read and with nothing
/// written. §12 has been signed since 2026-11-27 (RE-1144), so on this repository the gate passes
/// and the run gets as far as the trees the pin names. The exemption is the same one and is decided the same way: a run whose every
/// input lies under <c>spec/fixtures/HARNESS/</c> of the repo the run resolved is a self-test, and a
/// self-test measures no corpus file.</para>
/// <para><strong>It moves no pin.</strong> §2.4 step 5 is an edit to <c>spec/harness-config.yaml</c>
/// that a person makes after the review, and <see cref="RebaselineLog"/> is what stops them making
/// it silently. This verb produces the evidence and says what the edit will be.</para>
/// </remarks>
internal static class RebaselineRun
{
    /// <summary>The verb's own options, as FS-13 §7 writes them.</summary>
    /// <param name="Old">The retiring baseline, <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</param>
    /// <param name="New">The proposed baseline, in the same form.</param>
    internal sealed record Options(string Old, string New);

    /// <summary>One file's place in the diff.</summary>
    /// <param name="Id">The corpus id, which is the PDF's file name without its suffix.</param>
    /// <param name="Verdict">RUBRIC §6's band and counts.</param>
    /// <param name="Worst">Up to ten findings, in FS-13 §3 step 6's order.</param>
    private sealed record Compared(string Id, RubricVerdict Verdict, IReadOnlyList<ScoreFinding> Worst);

    /// <summary>
    /// Runs the verb.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="options">The verb's options.</param>
    /// <param name="stdout">Where the verdict goes.</param>
    /// <param name="stderr">Where diagnostics go.</param>
    /// <param name="ct">Cancellation, threaded into every file's pipeline run.</param>
    /// <returns>The FS-13 §4.2 exit code.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static async Task<int> ExecuteAsync(
        string repoRoot,
        HarnessConfig config,
        Options options,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        if (Baseline(options.Old, "--old", stderr) is not { } oldBuild
            || Baseline(options.New, "--new", stderr) is not { } newBuild)
        {
            return Program.ExitInfrastructure;
        }

        if (oldBuild == newBuild)
        {
            // Not a diff of anything. Said rather than answered with "0 files changed", which is the
            // same output a genuinely unchanged re-baseline produces and would read as one.
            stderr.WriteLine(
                "harness rebaseline: --old and --new are both " + oldBuild.Directory + ". FS-13 §2.4"
                    + " step 3 compares the retiring baseline with the new one.");
            return Program.ExitInfrastructure;
        }

        string oracleRoot = RepoLocator.Absolute(repoRoot, config.Paths.Oracle);
        if (Tree(oracleRoot, oldBuild, repoRoot, stderr) is not { } oldTree
            || Tree(oracleRoot, newBuild, repoRoot, stderr) is not { } newTree)
        {
            return Program.ExitInfrastructure;
        }

        IReadOnlyList<string> oldIds = Ids(oldTree);
        IReadOnlyList<string> newIds = Ids(newTree);
        string[] paired = [.. oldIds.Intersect(newIds, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        if (paired.Length == 0)
        {
            // The rule `validate`, `intake`, `oracle-export` and `score` all apply: a run that
            // compared nothing must never report that nothing changed.
            stderr.WriteLine(
                "harness rebaseline: no corpus id is exported under both " + oldBuild.Directory
                    + " and " + newBuild.Directory + ", so there is nothing to compare.");
            return Program.ExitInfrastructure;
        }

        // THE GATE, AND IT IS FIRST — before a tree is opened, for `score`'s reason: a refusal that
        // arrived after the diff had been measured and written would be a refusal to publish, and the
        // rule forbids producing the result. The list is every document the run WOULD read.
        if (Authorise(repoRoot, config, oldTree, newTree, paired, stderr) is null)
        {
            return Program.ExitInfrastructure;
        }

        List<Compared> compared = [];
        List<HarnessDiagnostic> diagnostics = [];

        foreach (string id in paired)
        {
            ct.ThrowIfCancellationRequested();
            compared.Add(await CompareAsync(id, oldTree, newTree, oldBuild, diagnostics, ct).ConfigureAwait(false));
        }

        foreach (HarnessDiagnostic diagnostic in diagnostics)
        {
            stderr.WriteLine(diagnostic.Line);
        }

        Compared[] changed = [.. compared.Where(static file => file.Verdict.Band != 'A')];

        // HRN011 — §2.4 step 3's summary, and warn severity: a re-baseline diff that found changes is
        // the procedure working. What it must never be is silent.
        stderr.WriteLine(Hrn.RebaselineDiff(changed.Length, oldBuild.Directory, newBuild.Directory).Line);

        RebaselineReport report = Compose(
            oldBuild,
            newBuild,
            compared,
            changed,
            Unpaired(oldIds, newIds, oldBuild, newBuild),
            Retention(oracleRoot, config, oldBuild, newBuild));

        string directory = RebaselineReports.Directory(
            RepoLocator.Absolute(repoRoot, config.Paths.Runs),
            oldBuild.Directory,
            newBuild.Directory);

        HarnessReports.Write(
            Path.Combine(directory, RebaselineReports.JsonFileName),
            RebaselineReports.RenderJson(report));
        HarnessReports.Write(
            Path.Combine(directory, RebaselineReports.MarkdownFileName),
            RebaselineReports.RenderMarkdown(report));

        ConfidentialIsolation.WriteLines(stdout, [.. Lines(report, repoRoot, directory)]);

        // Exit 1 only where the run judged and something error-severity happened — a tree that would
        // not rasterise, a text layer the reader refused, a page past the alignment bound. A diff
        // that needs review is exit 0: FS-13 §4.2's gate failure means the corpus said no, and a
        // re-baseline is not a gate over the corpus at all.
        return diagnostics.Any(static diagnostic => diagnostic.IsError)
            ? Program.ExitGateFailure
            : Program.ExitPass;
    }

    /// <summary>One file, through FS-13 §3 steps 2-6 with step 1 skipped by construction.</summary>
    private static async Task<Compared> CompareAsync(
        string id,
        string oldTree,
        string newTree,
        OracleBaseline oldBuild,
        List<HarnessDiagnostic> diagnostics,
        CancellationToken ct)
    {
        // NO PER-FILE BUDGET HERE either — FS-13 `OPEN-38`, and the same gap `BatteryRun` records
        // at its own call. Step 1 being absent does not make this safe: the unbounded case §3's
        // amendment of 2026-12-04 exists for is in step 2's rasteriser, and this rasterises both
        // sides. What keeps the budget out is that <see cref="Compared"/> is an input to §2.4 step
        // 3's report counts and has no "not measured" member, so a file this run gave up on would
        // have nowhere to go; giving §2.4's published report one is §2.4's decision.
        DiffPipelineState state = await DiffPipeline
            .RunAsync(
                new DiffPipelineRequest(
                    id,
                    Path.Combine(oldTree, id + OracleRecord.PdfSuffix),
                    Path.Combine(newTree, id + OracleRecord.PdfSuffix),

                    // No workbook, which is what makes the adapter below legitimately absent: FS-13
                    // §3 step 1 has nothing to render when both sides are already PDFs.
                    WorkbookPath: null,
                    oldBuild.Directory),
                adapter: null,

                // No raster cache and no extraction store, for `score`'s reasons: §1.2 pins no
                // directory for a cache, and the extractions RUBRIC §1.3 asks to be kept are the
                // evidence behind a published fidelity finding. Nothing here is published — the
                // report below carries every finding this run made, with its detail.
                cache: null,
                extractions: null,
                ct)
            .ConfigureAwait(false);

        // Step 4. Two sources, not three: the oracle's own text and table masks, and the workbook
        // probe recorded as unavailable — a re-baseline has no workbook in front of it, and an empty
        // region list that was never read must not look like one that was measured (HRN013).
        state = RegionAnalysis.Run(
            state,
            [
                new OracleRegionMasks(File.ReadAllBytes(Path.Combine(oldTree, id + OracleRecord.PdfSuffix))),
                RegionSources.WorkbookProbes(),
            ],
            ct);

        diagnostics.AddRange(state.Diagnostics);

        IReadOnlyList<PipelineFinding> classified = RubricClassifier.Classify(state, ct);
        ScoreFinding[] findings = [.. classified.Select(ScoreDocument.Finding)];

        return new Compared(id, RubricVerdict.From(classified), ScoreDocument.Worst(findings));
    }

    /// <summary>The rubric-signature gate over every document this run would read.</summary>
    /// <returns>The authority, or null when the run may not measure.</returns>
    private static ScoringAuthority? Authorise(
        string repoRoot,
        HarnessConfig config,
        string oldTree,
        string newTree,
        IReadOnlyList<string> ids,
        TextWriter stderr)
    {
        RubricDocument.Result rubric = RubricDocument.Version(repoRoot);
        if (rubric.Version is not { } documentVersion)
        {
            stderr.WriteLine("harness rebaseline: " + rubric.Failure);
            return null;
        }

        string[] inputs =
        [
            .. ids.SelectMany(id => new[]
            {
                Path.Combine(oldTree, id + OracleRecord.PdfSuffix),
                Path.Combine(newTree, id + OracleRecord.PdfSuffix),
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

    private static RebaselineReport Compose(
        OracleBaseline oldBuild,
        OracleBaseline newBuild,
        IReadOnlyList<Compared> compared,
        IReadOnlyList<Compared> changed,
        IReadOnlyList<RebaselineUnpairedFile> unpaired,
        RebaselineRetention retention) =>
        new(
            RebaselineReports.SchemaVersion,
            oldBuild.Directory,
            newBuild.Directory,
            compared.Count,
            changed.Count,
            compared.Count - changed.Count,
            RebaselineReports.Protocol,
            RebaselineReports.Classifications,
            [
                .. changed.Select(static file => new RebaselineReviewRow(
                    file.Id,
                    file.Verdict.Band,
                    file.Verdict.Criticals,
                    file.Verdict.Majors,
                    file.Verdict.Minors,
                    [
                        .. file.Worst.Select(static finding => new RebaselineFinding(
                            finding.Severity.ToString(),
                            finding.Code,
                            finding.Page,
                            finding.Detail)),
                    ],
                    Classification: null,
                    Reviewer: null,
                    ClassifiedOn: null,
                    Note: null)),
            ],
            unpaired,
            retention,
            PinMove(newBuild));

    /// <summary>What the operator does to the config once the review is complete (FS-13 §2.4 step 5).</summary>
    private static string PinMove(OracleBaseline newBuild) =>
        "FS-13 §2.4 step 5: only after review does the pin move. Add the review entry to "
            + RebaselineLog.RelativePath + " with `To build` " + newBuild.Directory + " and outcome `"
            + RebaselineLog.Accepted + "`, then set oracle.build, oracle.channel and "
            + RebaselineLog.ConfigKey + " in " + RepoLocator.ConfigRelativePath + " together. The "
            + "configuration refuses a pin that cites no accepted entry for its own build, so the "
            + "two edits cannot come apart.";

    /// <summary>The ids one tree holds and the other does not.</summary>
    /// <remarks>
    /// Reported rather than measured, and it does not fail the run: FS-13 §2.4 step 2 re-exports the
    /// full corpus, so an id missing from the new tree is an export that has not finished — a fact
    /// about the rig's progress, which the operator running the re-baseline already owns. Refusing
    /// the whole run for it would withhold the review of every file that DID export.
    /// </remarks>
    private static IReadOnlyList<RebaselineUnpairedFile> Unpaired(
        IReadOnlyList<string> oldIds,
        IReadOnlyList<string> newIds,
        OracleBaseline oldBuild,
        OracleBaseline newBuild) =>
        [
            .. oldIds
                .Except(newIds, StringComparer.Ordinal)
                .Select(id => new RebaselineUnpairedFile(id, oldBuild.Directory, newBuild.Directory))
                .Concat(newIds
                    .Except(oldIds, StringComparer.Ordinal)
                    .Select(id => new RebaselineUnpairedFile(id, newBuild.Directory, oldBuild.Directory)))
                .OrderBy(static file => file.Id, StringComparer.Ordinal)
                .ThenBy(static file => file.PresentIn, StringComparer.Ordinal),
        ];

    /// <summary>
    /// FS-13 §2.4 step 2's "keep the last 2 builds", applied to the trees that exist.
    /// </summary>
    /// <remarks>
    /// <para><strong>It proposes; it never deletes.</strong> An oracle tree costs a full corpus
    /// export to produce, so <see cref="OracleBaseline.Retain"/> reports what may go and the decision
    /// stays with the operator. This is the caller that rule was written for.</para>
    /// <para><strong>Three trees are never proposed</strong>, whatever the window says: the pinned
    /// build, because §2.3 makes it the one every published score is measured against and a pin
    /// outside the retention window is a rig fault rather than an instruction; and the two sides of
    /// this very diff, because the review being written is read from them.</para>
    /// </remarks>
    private static RebaselineRetention Retention(
        string oracleRoot,
        HarnessConfig config,
        OracleBaseline oldBuild,
        OracleBaseline newBuild)
    {
        OracleBaseline.Retention retention = OracleBaseline.Retain(OracleBacklog.Trees(oracleRoot));

        List<string> droppable = [];
        List<string> withheld = [];

        foreach (OracleBaseline tree in retention.Droppable)
        {
            if (tree == config.Oracle.Baseline)
            {
                withheld.Add(
                    tree.Directory + " is outside the last "
                        + OracleBaseline.RetainedBuilds.ToString(CultureInfo.InvariantCulture)
                        + " builds and is the build " + RepoLocator.ConfigRelativePath
                        + " pins. FS-13 §2.3 makes that the tree every published score is measured"
                        + " against, so this is a rig fault to resolve rather than a tree to prune.");
            }
            else if (tree == oldBuild || tree == newBuild)
            {
                withheld.Add(
                    tree.Directory + " is outside the window and is a side of this diff; the review"
                        + " it produced is read from it.");
            }
            else
            {
                droppable.Add(tree.Directory);
            }
        }

        return new RebaselineRetention(
            OracleBaseline.RetainedBuilds,
            [.. retention.Retained.Select(static tree => tree.Directory)],
            droppable,
            withheld);
    }

    /// <summary>Parses one of the two build options, writing the reason it is not one.</summary>
    private static OracleBaseline? Baseline(string value, string option, TextWriter stderr)
    {
        if (OracleBaseline.TryParse(value, out OracleBaseline? baseline))
        {
            return baseline;
        }

        stderr.WriteLine(
            "harness rebaseline: " + option + " '" + value + "' is not a <build>-<channelCode>"
                + " (FS-13 §2.3), e.g. 16.0.19029.20144-MEC.");
        return null;
    }

    /// <summary>One baseline's tree, or null when the oracle root does not hold it.</summary>
    private static string? Tree(
        string oracleRoot,
        OracleBaseline baseline,
        string repoRoot,
        TextWriter stderr)
    {
        string tree = Path.Combine(oracleRoot, baseline.Directory);
        if (Directory.Exists(tree))
        {
            return tree;
        }

        stderr.WriteLine(
            "harness rebaseline: no oracle tree at '" + RepoLocator.Display(repoRoot, tree)
                + "'. FS-13 §2.4 step 2 re-exports the full corpus into a new "
                + "oracle/<build>-<channelCode>/ before the diff is run, and step 2 keeps the last "
                + OracleBaseline.RetainedBuilds.ToString(CultureInfo.InvariantCulture) + " builds.");
        return null;
    }

    /// <summary>
    /// The corpus ids one tree holds: a <c>&lt;id&gt;.pdf</c> with a readable
    /// <c>&lt;id&gt;.oracle.json</c> beside it that names the same id.
    /// </summary>
    /// <remarks>
    /// Both artefacts, the rule <see cref="OracleBacklog"/> applies for §2.2 rule 3's reason: a PDF
    /// whose sidecar will not parse cannot be tied to a build, so it is not a baseline anything may
    /// be measured against — and here it would be measured against another build's file of the same
    /// name, which is the one comparison a re-baseline must not make silently. A file that fails the
    /// check is simply not an id of this tree, and the unpaired list is where it surfaces.
    /// </remarks>
    private static List<string> Ids(string tree)
    {
        var ids = new List<string>();

        foreach (string pdf in Directory.EnumerateFiles(tree, "*" + OracleRecord.PdfSuffix))
        {
            string id = Path.GetFileNameWithoutExtension(pdf);
            string sidecar = Path.Combine(tree, id + OracleRecord.FileSuffix);
            if (!File.Exists(sidecar))
            {
                continue;
            }

            if (OracleRecord.TryRead(File.ReadAllText(sidecar), out OracleRecord? record, out _)
                && string.Equals(record!.CorpusId, id, StringComparison.Ordinal))
            {
                ids.Add(id);
            }
        }

        ids.Sort(StringComparer.Ordinal);
        return ids;
    }

    /// <summary>The verdict a run writes to stdout.</summary>
    private static List<string> Lines(
        RebaselineReport report,
        string repoRoot,
        string directory)
    {
        List<string> lines =
        [
            report.OldBuild + " → " + report.NewBuild + ": "
                + Count(report.FilesCompared) + " compared, "
                + report.ReviewRequired.ToString(CultureInfo.InvariantCulture)
                + " worse than band A (FS-13 §2.4 step 3).",
        ];

        foreach (RebaselineReviewRow row in report.Review)
        {
            lines.Add(
                "  " + row.Id + " band " + row.Band + " — "
                + (row.WorstFindings.Count == 0
                    ? "no finding"
                    : string.Join(", ", row.WorstFindings.Select(static finding => finding.Code))));
        }

        foreach (RebaselineUnpairedFile file in report.Unpaired)
        {
            lines.Add(
                "  " + file.Id + " is in " + file.PresentIn + " and not in " + file.MissingFrom
                    + ", so it was not compared.");
        }

        lines.Add(
            "Review report: "
                + RepoLocator.Display(
                    repoRoot,
                    Path.Combine(directory, RebaselineReports.MarkdownFileName))
                + " (and " + RebaselineReports.JsonFileName + " beside it).");
        lines.Add(report.PinMove);

        return lines;
    }

    private static string Count(int files) =>
        files == 1 ? "1 file" : files.ToString(CultureInfo.InvariantCulture) + " files";
}
