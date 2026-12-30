using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §7's <c>harness export-benchmarks</c>: §5.1's aggregation of a run tree into
/// <c>data/benchmarks/&lt;yyyy-MM-dd&gt;.json</c> and <c>latest.json</c>.
/// </summary>
/// <remarks>
/// <para><strong>The gate is ahead of every reason but one, for <c>score</c>'s reason and one of its
/// own.</strong> An aggregate over corpus files is a fidelity result about the engine — it is the
/// document the public scoreboard is built from — so <see cref="RubricSignatureGate"/> runs before
/// the corpus root is resolved, before the registry is read and before a single <c>score.json</c>
/// is opened. While RUBRIC §12 is unsigned, the verb's whole answer to a run tree that holds a
/// score is that refusal, and no dated aggregate can be produced to be committed or circulated.
/// §12 was signed on 2026-11-27 (RE-1144).</para>
/// <para><strong>The one thing ahead of it is the tree walk, and that ordering is structural.</strong>
/// <see cref="RubricSignatureGate.Check"/> is given the list of documents the run would read, and
/// that list is what <see cref="Documents"/> produces — so the gate cannot precede it. The
/// consequence is worth stating rather than discovering: <c>runs/</c> is git-ignored and absent from
/// a checkout, so what a developer running this verb here actually sees is the empty-tree refusal and
/// not the gate's. Both are FS-13 §4.2's exit 2 and neither writes anything; a later front adding a
/// refusal near the front of this method should put it after the gate unless the gate needs its
/// output too.</para>
/// <para><strong>It aggregates; it never re-judges.</strong> Every band and every acceptance comes
/// out of a <c>score.json</c> that <see cref="ScoreSchema"/> has just held to RUBRIC §6 and §5 over
/// its own findings, and RUBRIC §8's verdicts come from the pipeline's own evaluator over the same
/// three inputs the scoring verb hands it. What this file adds is arithmetic.</para>
/// <para><strong>Nothing is written until everything reads.</strong> A run whose tree holds one
/// unreadable <c>score.json</c>, one missing sidecar or one unregistered tag writes no aggregate at
/// all: a percentage is a statement about a population, and one silently short by a file is worse
/// than none. So the diagnostics are collected over the whole tree — every one of them, so a fix
/// list is complete after one run — and the write happens only if none is error severity.</para>
/// <para><strong>The one clock in this tool.</strong> FS-13 §5.2's <c>generatedAtUtc</c> and §5.1's
/// dated file name are both facts about when a nightly ran, and no input carries one. It is reached
/// through <see cref="TimeProvider"/>, given at the composition root, so the impurity is a single
/// named argument rather than a call in the middle of the arithmetic: every other value in the
/// document is a pure function of the run tree, and a test drives the verb on a fixed instant.</para>
/// </remarks>
internal static class ExportBenchmarksRun
{
    /// <summary>FS-13 §1.2's committed scoreboard tree, relative to the repo root.</summary>
    internal const string DirectoryRelativePath = "data/benchmarks";

    /// <summary>The pointer FS-13 §5.1 updates beside the dated file.</summary>
    internal const string LatestFileName = "latest.json";

    /// <summary>FS-13 §5.1's <c>&lt;yyyy-MM-dd&gt;</c> — the dated aggregate's stem.</summary>
    internal const string DateFormat = "yyyy-MM-dd";

    /// <summary>The extension both artefacts carry.</summary>
    internal const string Extension = ".json";

    /// <summary>How long a <see cref="DateFormat"/> stem is.</summary>
    private const int DateStemLength = 10;

    /// <summary>One <c>score.json</c> the run tree holds.</summary>
    /// <param name="Path">Its absolute path.</param>
    /// <param name="Version">The <c>runs/&lt;engineVersion&gt;/</c> segment it is filed under.</param>
    /// <param name="Profile">The <c>&lt;profile&gt;/</c> segment.</param>
    /// <param name="Id">The <c>&lt;id&gt;/</c> segment — the corpus id, per FS-13 §1.2.</param>
    private sealed record RunDocument(string Path, string Version, string Profile, string Id);

    /// <summary>One document of the run tree, paired with the row the export read out of it.</summary>
    /// <param name="Document">Where it was filed — the <c>runs/</c> path and its three segments.</param>
    /// <param name="File">What it says.</param>
    /// <remarks>
    /// The two are carried together as far as <see cref="Pins"/> because that method's question is
    /// which <em>runs</em> the tree holds, and a run is a directory rather than a field: the
    /// <c>&lt;engineVersion&gt;</c> segment carries build metadata (<c>1.0.0+&lt;sha&gt;</c>) that
    /// the document's informational <c>engine.version</c> (<c>1.0.0</c>) does not, so two builds are
    /// two directories and one string. Everything past that method takes the rows alone, which is
    /// what keeps <see cref="ScoredFile"/> the aggregation's input and nothing else.
    /// </remarks>
    private sealed record ScoredDocument(RunDocument Document, ScoredFile File);

    /// <summary>The three run-wide values FS-13 §5.2 gives the aggregate one of each.</summary>
    /// <param name="EngineVersion">
    /// The engine under test, at the one version the tree holds — the documents' own
    /// <c>engine.version</c>, which is what §5.2's field names. Not the <c>runs/</c> segment: that
    /// carries the build too, and <see cref="Pins"/> compares it without publishing it.
    /// </param>
    /// <param name="Oracle">The Excel build and channel every score was measured against.</param>
    /// <param name="RubricVersion">The rubric version every score was computed under.</param>
    private sealed record RunPins(string EngineVersion, OracleInfo Oracle, string RubricVersion);

    /// <summary>One corpus entry as the export reads it.</summary>
    /// <param name="Meta">Its sidecar — the <c>features</c> list is <em>T(f)</em>.</param>
    /// <param name="Confidential">Whether it is in the confidential tier (FS-13 §1.6).</param>
    private sealed record CorpusSidecar(CorpusMeta Meta, bool Confidential);

    /// <summary>
    /// Runs the verb.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="roots">Where each tier's run tree lives.</param>
    /// <param name="isolation">
    /// What FS-13 §1.6 permits this run. The aggregate goes to <c>data/benchmarks/</c>, which is not
    /// inside the store under any configuration, so a confidential id in a row still aborts the run
    /// under HRN008 on the registered machine — §5's "counts inside aggregate percentages, never
    /// per-file rows" holds by the same guard rather than by a second rule.
    /// </param>
    /// <param name="corpus">
    /// How to resolve the corpus roots, deferred so the rubric gate is answered first — the
    /// arrangement <c>harness competitors</c> uses, for the same reason.
    /// </param>
    /// <param name="clock">Where <c>generatedAtUtc</c> and the dated file's name come from.</param>
    /// <param name="main">How to ask whether what makes the numbers is main's, given the repo root.</param>
    /// <param name="stdout">Where the verdict goes.</param>
    /// <param name="stderr">Where diagnostics go.</param>
    /// <returns>The FS-13 §4.2 exit code.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ConfidentialIsolationException">
    /// A confidential reference reached the verdict or the aggregate (FS-13 §1.6, HRN008).
    /// </exception>
    internal static int Execute(
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy isolation,
        Func<TierRoots?> corpus,
        TimeProvider clock,
        Func<string, MainState> main,
        TextWriter stdout,
        TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(isolation);
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(main);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        string runsRoot = roots.Runs;
        string runsName = RepoLocator.Display(repoRoot, runsRoot);

        // Both run trees, walked by one reader. A confidential score lives under the store's run
        // root and a public one under `paths.runs`; §5.1 aggregates "all score.json files", and a
        // walk that saw only one root would publish a percentage over a population one tier short
        // while looking complete — the failure mode §5's own refusals exist to prevent.
        List<RunDocument> documents = Documents(runsRoot);
        if (roots.Store is { } storeForRuns)
        {
            documents.AddRange(Documents(storeForRuns.Runs));
        }

        if (documents.Count == 0)
        {
            // The rule every other verb applies to an empty corpus: a run that aggregated nothing
            // must never report that nothing is wrong. FS-13 §5.1 aggregates the documents `score`
            // wrote, so an empty tree is a scoring run that has not happened rather than a clean
            // scoreboard.
            //
            // Both roots are named when both were walked, as `Program.Tiers` names both corpus roots
            // in the same situation: the refusal is a claim about what was searched, and naming one
            // of two trees would send an operator on the registered machine to look in the tree that
            // is not the one their score was missing from.
            stderr.WriteLine(
                "harness export-benchmarks: '" + runsName + "' holds no <engineVersion>/<profile>/"
                    + "<id>/" + ScoreDocument.FileName
                    + (roots.StoreRunsName is { } searched
                        ? ", and nor does '" + searched + "'"
                        : string.Empty)
                    + ", so there is nothing to aggregate. FS-13"
                    + " §5.1 aggregates the documents `harness score` writes.");
            return Program.ExitInfrastructure;
        }

        // THE GATE — ahead of the corpus, the registry, and any document being opened. An aggregate
        // is the scoreboard's own input, so producing one is exactly what RUBRIC §12's blank
        // signatures forbid; a refusal issued after the file had been written would be a refusal to
        // publish. It is not ahead of the walk above and cannot be: the list it is given is what the
        // walk produced.
        if (Authorise(repoRoot, config, documents, stderr) is not { } authority)
        {
            return Program.ExitInfrastructure;
        }

        if (corpus() is not { } tree)
        {
            return Program.ExitInfrastructure;
        }

        HonestFlaggingPolicy.Result loaded = HonestFlaggingPolicy.Load(repoRoot, config.Release);
        if (loaded.Policy is not { } policy)
        {
            stderr.WriteLine(
                "harness export-benchmarks: " + RepoLocator.RegistryRelativePath + " does not read,"
                    + " so no file's milestones are known and neither RUBRIC §7's denominator nor"
                    + " §8's obligations can be computed. Run gen-features validate.");
            foreach (string finding in loaded.Findings)
            {
                stderr.WriteLine("  " + finding);
            }

            return Program.ExitInfrastructure;
        }

        var sidecars = new SidecarReader(tree.Scan().Entries, tree.CorpusName);
        List<ScoredDocument> rows = [];
        bool failed = false;

        foreach (RunDocument document in documents)
        {
            (ScoredFile? file, bool errored) = Read(document, config, policy, sidecars, stderr);
            failed |= errored;
            if (file is not null)
            {
                rows.Add(new ScoredDocument(document, file));
            }
        }

        if (failed)
        {
            stderr.WriteLine(
                "harness export-benchmarks: no aggregate was written. A percentage over a population"
                    + " one file short of the run is a number nobody can attribute, so FS-13 §5's"
                    + " export produces a document only when every score in the tree reads.");
            return Program.ExitGateFailure;
        }

        if (Pins(rows, authority, repoRoot, stderr) is not { } pins)
        {
            return Program.ExitInfrastructure;
        }

        // The scoreboard is written from main, as the other tables are, and the scores say themselves what they were taken
        // on: main may have moved since, and the folder may be another one now.
        string? state = StateOf(rows, runsRoot);
        if (state is null)
        {
            MainState here = main(repoRoot);
            stderr.WriteLine("harness export-benchmarks: "
                + (here.Refusal ?? here.Note
                    ?? "the scores in '" + runsName + "' were not taken on main. Run `harness score` here first."));
            if (here.Note is null)
            {
                return Program.ExitInfrastructure;
            }
        }

        return Write(
            repoRoot,
            isolation,
            clock,
            pins,
            state,
            [.. rows.Select(row => row.File)],
            policy,
            tree.CorpusName,
            stdout);
    }

    /// <summary>The content of main every score of the engine was taken on, as the runs' own tables say it.</summary>
    /// <returns>Its number, or null when a run does not say one, or two say different ones.</returns>
    private static string? StateOf(IEnumerable<ScoredDocument> rows, string runsRoot)
    {
        string?[] states =
        [
            .. rows.Where(static row => Product(row.File))
                .Select(static row => Path.Combine(row.Document.Version, row.Document.Profile, FirstPageTable.JsonFileName))
                .Distinct(StringComparer.Ordinal)
                .Select(table => Path.Combine(runsRoot, table))
                .Select(static table => File.Exists(table) ? FirstPageTable.Read(File.ReadAllText(table))?.State : null)
                .Distinct(StringComparer.Ordinal),
        ];
        return states is [{ } state] ? state : null;
    }

    /// <summary>
    /// The newest dated aggregate already in the tree, or null — read before this run writes.
    /// </summary>
    /// <param name="directory">The <c>data/benchmarks/</c> directory, which need not exist.</param>
    /// <param name="date">Today's stem, excluded so a re-run does not become its own predecessor.</param>
    /// <returns>The predecessor's stem, or null.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// Ordinal maximum over the <c>yyyy-MM-dd</c> stems, which for that format is the chronological
    /// one — one of the reasons FS-13 §5.1 names the file by date rather than by a counter. Anything
    /// else in the directory is ignored: <c>latest.json</c> is a pointer, and the README and the
    /// schema note are prose; none of the three is a run.
    /// </remarks>
    internal static string? Previous(string directory, string date)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(date);

        if (!Directory.Exists(directory))
        {
            return null;
        }

        return Directory
            .EnumerateFiles(directory, "*" + Extension)
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Where(IsDateStem)
            .Where(stem => string.CompareOrdinal(stem, date) < 0)
            .Order(StringComparer.Ordinal)
            .LastOrDefault();
    }

    /// <summary>
    /// Composes the run-wide pins, refusing a tree that holds more than one run of the engine under
    /// test, one file's score twice, or documents that do not agree on a pin.
    /// </summary>
    /// <returns>The pins, or null when the tree names more than one of anything.</returns>
    /// <remarks>
    /// <para>FS-13 §5.2 gives the aggregate one <c>engine{version}</c>, one <c>oracle</c> and one
    /// <c>rubricVersion</c>, and a document is not entitled to pick one of two: an aggregate that
    /// attributed one engine version's bands to another would be a benchmark figure nobody can
    /// reproduce, which is the one property RUBRIC §1.3 asks a published result to have. So a tree
    /// holding two of any of them is refused, naming both — FS-13 <c>OPEN-32</c>'s documented
    /// fallback for the engine version, and the same reading applied to the other two.</para>
    /// <para><strong>A build is a directory, not a field, and the first reading of this rule failed
    /// open because it compared the field (RE-1444).</strong> §1.2 keys <c>runs/</c> on
    /// <c>&lt;engineVersion&gt;</c>, and what the harness files there is the version the binary
    /// reported — <c>1.0.0+&lt;sha&gt;</c>, build metadata and all. The document's
    /// <c>engine.version</c> is the informational product version, <c>1.0.0</c>, which is the same
    /// string for every build of one release. So the tree that provoked this row — three commits'
    /// runs under one <c>1.0.0</c> — was two directories and one string to a guard reading the
    /// field, and it published: 385 rows over three builds, under one version, with one file counted
    /// twice (the unpublished fidelity note first-score §9 has the measurement). The
    /// comparison is therefore over the <em>pair</em>, segment and field, and the refusal names the
    /// segments, because a directory is what an operator has to move apart.</para>
    /// <para><strong>And a population is de-duplicated by what it is a population of.</strong>
    /// <c>ProfileAggregate</c> counts rows, so one corpus file scored twice under one profile is two
    /// files in every number above it — <c>files</c>, a band count, <c>acceptablePct</c>,
    /// <c>honestFlagging</c> — while <c>perFile</c> would hold the id twice, which §5's amendment
    /// gives a scoreboard no reading for. The build guard above catches the case where the two
    /// scores sit under two segments; it cannot catch two roots holding one segment, because the
    /// segments agree. So the key is <c>(engine, profile, id)</c>, which is exactly the population
    /// <see cref="BenchmarkAggregation.Compose"/> partitions on, and it covers a competitor's rows
    /// by the same rule rather than by a second one.</para>
    /// <para>Refused rather than failed: nothing about the corpus is wrong, the run tree simply
    /// holds more than one run. FS-13 §4.2's exit 2 is what says nothing was judged.</para>
    /// <para>A competitor's version is not checked against the engine's and cannot disagree with it:
    /// FS-13 §6 rule 3 makes it the <em>pin</em>, so every row of one competitor's benchmark carries
    /// the manifest's value, and a drift from what the build reported is <c>HRN009</c> in the run's
    /// own log. It is also why the build guard is scoped to the engine under test — §1.2 keys
    /// <c>runs/</c> on the version alone (FS-13 <c>OPEN-28</c>), so a competitor's leg writes a
    /// second <c>&lt;engineVersion&gt;</c> segment into a perfectly ordinary tree.</para>
    /// </remarks>
    private static RunPins? Pins(
        IReadOnlyList<ScoredDocument> rows,
        ScoringAuthority authority,
        string repoRoot,
        TextWriter stderr)
    {
        ScoredDocument[] product = [.. rows.Where(row => Product(row.File))];

        if (product.Length == 0)
        {
            stderr.WriteLine(
                "harness export-benchmarks: the run tree holds no " + RendlioSheetsCliAdapter.ProductName
                    + " score, so FS-13 §5.2's engine.version has nothing to name and every profile"
                    + " would be empty beside a competitor's numbers.");
            return null;
        }

        string[] builds = Distinct(product.Select(BuildOf));

        if (builds.Length > 1)
        {
            stderr.WriteLine(
                "harness export-benchmarks: the run tree holds " + RendlioSheetsCliAdapter.ProductName
                    + " scores under " + Joined(builds)
                    + ". FS-13 §5.2 gives the aggregate one engine.version and one document cannot"
                    + " carry two runs (FS-13 OPEN-32): aggregate a tree holding one run, by moving"
                    + " the other build's <engineVersion> directory out of every runs/ root this"
                    + " verb walks.");
            return null;
        }

        string[] twice = Twice(rows, repoRoot);

        if (twice.Length > 0)
        {
            stderr.WriteLine(
                "harness export-benchmarks: the run tree holds more than one score for the same file"
                    + " and profile — " + string.Join("; ", twice)
                    + ". FS-13 §5.1 aggregates one run, and a file counted twice moves files, a band"
                    + " count and every percentage over them while perFile would name it twice"
                    + " (FS-13 OPEN-32): aggregate a tree holding one score per file and profile.");
            return null;
        }

        string[] oracles = Distinct(
            rows.Select(row => row.File.Oracle.ExcelBuild + "-" + row.File.Oracle.Channel));

        if (oracles.Length > 1)
        {
            stderr.WriteLine(
                "harness export-benchmarks: the run tree was measured against " + Joined(oracles)
                    + ". FS-13 §2.4 step 5 has the scoreboard record which build a published score"
                    + " used, and one field cannot record two.");
            return null;
        }

        string[] rubrics = Distinct(rows.Select(row => row.File.RubricVersion));
        if (rubrics.Length > 1 || !string.Equals(rubrics[0], authority.RubricVersion, StringComparison.Ordinal))
        {
            stderr.WriteLine(
                "harness export-benchmarks: the run tree carries scores computed under rubric"
                    + " version " + Joined(rubrics) + " and " + RubricDocument.RelativePath
                    + " states " + authority.RubricVersion + ". A score is valid under the document"
                    + " it names (FS-13 §3.1), so re-score before publishing one under another.");
            return null;
        }

        // The document's value and not the segment: §5.2's field is `engine{version}`, which is what
        // the engine reports about itself, and the guard above has just proved the tree holds one of
        // it. What the segment carries beyond it is the build, and publishing that is a change to
        // what §5.2 names rather than a consequence of this refusal.
        ScoredFile first = product[0].File;
        return new RunPins(first.EngineVersion, first.Oracle, authority.RubricVersion);
    }

    /// <summary>Whether a row is the engine under test's rather than a competitor's.</summary>
    private static bool Product(ScoredFile file) =>
        string.Equals(file.EngineName, RendlioSheetsCliAdapter.ProductName, StringComparison.Ordinal);

    /// <summary>One run of the engine under test, as a refusal names it.</summary>
    /// <remarks>
    /// Both readings in one token, segment first: the segment is what an operator moves and the
    /// field is what would have been published, and a message naming only the second is the message
    /// that made the defect invisible — three builds of <c>1.0.0</c> read back as one <c>1.0.0</c>.
    /// </remarks>
    private static string BuildOf(ScoredDocument row) =>
        "runs/" + row.Document.Version + "/ (engine.version " + row.File.EngineVersion + ")";

    /// <summary>
    /// Every <c>(engine, profile, id)</c> the tree holds more than one score for, named by the
    /// documents that hold them.
    /// </summary>
    /// <remarks>
    /// Keyed on the engine too, so a competitor benchmarked over the same file under the same
    /// profile is not mistaken for a duplicate: §6's rows are aggregated apart from the engine's and
    /// a file appears once in each, which is one score per population and not two of one. The key is
    /// composed with a separator no engine name, §2.5 profile name or §1.2 corpus id carries — the
    /// shape <see cref="Pins"/>' own oracle comparison already uses for its two fields.
    /// <para>One string per key, its own documents joined inside it, so the caller can separate the
    /// keys from each other: a tree where a whole tier was scored into both roots has one of these
    /// per file, and a single flat list of paths would leave an operator pairing them by eye.</para>
    /// </remarks>
    private static string[] Twice(IReadOnlyList<ScoredDocument> rows, string repoRoot) =>
    [
        .. rows
            .GroupBy(
                row => row.File.EngineName + "/" + row.File.Profile + "/" + row.File.Id,
                StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => Joined(
                [
                    .. group
                        .Select(row => RepoLocator.Display(repoRoot, row.Document.Path))
                        .Order(StringComparer.Ordinal),
                ]))
            .Order(StringComparer.Ordinal),
    ];

    private static string[] Distinct(IEnumerable<string> values) =>
        [.. values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static string Joined(string[] values) => string.Join(" and ", values);

    /// <summary>Reads one <c>score.json</c> and everything RUBRIC §7 and §8 need beside it.</summary>
    /// <returns>The file, and whether an error-severity diagnostic was recorded.</returns>
    private static (ScoredFile? File, bool Errored) Read(
        RunDocument document,
        HarnessConfig config,
        HonestFlaggingPolicy policy,
        SidecarReader sidecars,
        TextWriter stderr)
    {
        string json = File.ReadAllText(document.Path);

        // HRN010, over the bytes rather than over a record: the document is what a scoreboard reads,
        // and a score whose verdict does not follow from its own findings must not become a
        // percentage. The same check `score` makes on each document after it writes it.
        if (ScoreSchema.Validate(json, document.Id) is { } invalid)
        {
            stderr.WriteLine(invalid.Line);
            return (null, true);
        }

        if (!ScoreSummary.TryRead(json, out ScoreSummary? summary, out string? unreadable))
        {
            // Unreachable past the check above, which proves every field present and typed. Recorded
            // rather than asserted: a reader that threw here would turn a bad document into a stack
            // trace in the middle of a tree walk.
            return (null, Invalid(document.Id, unreadable!, stderr));
        }

        if (!string.Equals(summary!.CorpusId, document.Id, StringComparison.Ordinal))
        {
            return (null, Invalid(
                document.Id,
                "it is filed under " + document.Id + " and records corpusId " + summary.CorpusId
                    + ", so FS-13 §1.2's directory and §3.1's field name two different files",
                stderr));
        }

        if (!string.Equals(summary.FontProfile, document.Profile, StringComparison.Ordinal))
        {
            return (null, Invalid(
                document.Id,
                "it is filed under profile " + document.Profile + " and records "
                    + summary.FontProfile,
                stderr));
        }

        // §2.3: exactly one build is current, and §2.4 step 5 has the scoreboard record which build a
        // published score used. A document measured against another build cannot be published under
        // this one's name, so HRN003 — the code for a build that is not the pinned one — fails it.
        if (config.Oracle.Baseline is { } baseline
            && new OracleBaseline(summary.Oracle.ExcelBuild, summary.Oracle.Channel) != baseline)
        {
            stderr.WriteLine(
                Hrn.BuildNotPinned(
                    summary.Oracle.ExcelBuild + "-" + summary.Oracle.Channel,
                    baseline.Directory).Line);
            stderr.WriteLine("  " + document.Id + " under " + document.Profile);
            return (null, true);
        }

        if (sidecars.Read(document.Id, stderr) is not { } entry)
        {
            return (null, true);
        }

        (IReadOnlyList<string> obligations, IReadOnlyList<string> unknown) =
            policy.Select(entry.Meta.Features);

        bool errored = false;
        foreach (string tag in unknown)
        {
            HarnessDiagnostic diagnostic = Hrn.UnknownTag(tag, document.Id);
            stderr.WriteLine(diagnostic.Line);
            stderr.WriteLine(
                "  RUBRIC §7's denominator turns on its milestone, and §8 on whether this file's"
                    + " report had to flag it.");
            errored |= diagnostic.IsError;
        }

        if (errored)
        {
            return (null, true);
        }

        string report = Path.Combine(
            Path.GetDirectoryName(document.Path)!,
            ICandidateAdapter.ReportFileName);

        return (
            new ScoredFile(
                document.Id,
                entry.Confidential,
                document.Profile,
                summary.Engine.Name,
                summary.Engine.Version,
                summary.Oracle,
                summary.RubricVersion,
                summary.Verdict,
                entry.Meta.Features,

                // RUBRIC §8 consumed, not recomputed: the pipeline's evaluator over the same three
                // inputs `score` hands it — the sidecar's tags, the report the run captured, and the
                // profile. A second implementation of §8's population here would be a second answer
                // to a question §8 admits only one of.
                HonestFlagging.Evaluate(
                    document.Id,
                    obligations,
                    File.Exists(report) ? CompatReportFacts.Read(File.ReadAllText(report)) : null,
                    document.Profile)),
            false);
    }

    /// <summary>Writes an HRN010 for a document that cannot become a row of the aggregate.</summary>
    /// <returns><see langword="true"/>, so a caller reads as "errored".</returns>
    private static bool Invalid(string id, string reason, TextWriter stderr)
    {
        stderr.WriteLine(
            new HarnessDiagnostic(
                Hrn.ScoreSchemaInvalid,
                Hrn.ScoreSchemaInvalid.Format(id, reason)).Line);
        return true;
    }

    /// <summary>Composes the document, writes both artefacts and prints the verdict.</summary>
    private static int Write(
        string repoRoot,
        IsolationPolicy isolation,
        TimeProvider clock,
        RunPins pins,
        string? state,
        IReadOnlyList<ScoredFile> scored,
        HonestFlaggingPolicy policy,
        string corpusName,
        TextWriter stdout)
    {
        DateTimeOffset now = clock.GetUtcNow().ToUniversalTime();
        string date = now.ToString(DateFormat, CultureInfo.InvariantCulture);
        string directory = RepoLocator.Absolute(repoRoot, DirectoryRelativePath);

        BenchmarkAggregate aggregate = BenchmarkAggregation.Compose(
            OracleRecord.Timestamp(now),
            new BenchmarkRun(date, Previous(directory, date), state),
            pins.EngineVersion,
            pins.Oracle,
            pins.RubricVersion,
            scored,
            RendlioSheetsCliAdapter.ProductName,
            policy.MilestoneOf);

        string json = BenchmarkAggregation.Render(aggregate);
        string dated = Path.Combine(directory, date + Extension);
        string latest = Path.Combine(directory, LatestFileName);

        // The time is the one field that is not of the run. A second run of a day that says nothing new leaves the first
        // one's file as it is: the tables are committed, and a commit is to mean that a number moved.
        if (File.Exists(dated) && File.ReadAllText(dated) is var there && Untimed(there) == Untimed(json))
        {
            json = there;
        }

        // Through HarnessReports, so FS-13 §1.6's guard sees the whole document before a byte of it
        // reaches the disk: a confidential id in any row aborts the run under HRN008 rather than
        // producing a file somebody then has to un-publish. The dated file first — it is the record,
        // and `latest.json` is a pointer at it.
        HarnessReports.Write(isolation, dated, json);
        HarnessReports.Write(isolation, latest, json);

        ConfidentialIsolation.WriteLines(
            isolation,
            stdout,
            [.. Lines(aggregate, scored, corpusName, RepoLocator.Display(repoRoot, dated))]);

        return Program.ExitPass;
    }

    /// <summary>A rendered aggregate without the line that says when it was exported.</summary>
    private static string Untimed(string json) =>
        string.Join('\n', json.Split('\n').Where(static line => !line.StartsWith("  \"generatedAtUtc\":", StringComparison.Ordinal)));

    /// <summary>The verdict a run writes to stdout.</summary>
    private static List<string> Lines(
        BenchmarkAggregate aggregate,
        IReadOnlyList<ScoredFile> scored,
        string corpusName,
        string dated)
    {
        List<string> lines =
        [
            corpusName + ": " + Count(scored.Count) + " aggregated into " + dated + " and "
                + LatestFileName + " (FS-13 §5.1).",
        ];

        foreach ((string profile, ProfileAggregate results) in aggregate.Profiles)
        {
            lines.Add(
                "  " + profile + ": " + Count(results.Files) + ", bands A/B/C/D "
                    + Counts(results.Bands) + ", G1 " + Of(results.G1.Acceptable, results.G1.Denominator)
                    + " " + Pct(results.G1.Pct) + ", honest flagging "
                    + Of(results.HonestFlagging.Pass, results.HonestFlagging.Files) + " "
                    + Pct(results.HonestFlagging.Pct));
        }

        lines.Add(
            aggregate.Run.Previous is { } previous
                ? "prior run: " + previous + " — the two consecutive nightlies an evidence pack asks"
                    + " for are walkable from these two files."
                : "prior run: none — this is the first aggregate in " + DirectoryRelativePath + "/.");

        return lines;
    }

    /// <summary>Whether a file stem is a <see cref="DateFormat"/> date.</summary>
    private static bool IsDateStem(string stem) =>
        stem.Length == DateStemLength
        && DateOnly.TryParseExact(
            stem,
            DateFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out _);

    /// <summary>Every <c>score.json</c> under a run tree, in a deterministic order.</summary>
    /// <remarks>
    /// <para>The shape is FS-13 §1.2's:
    /// <c>runs/&lt;engineVersion&gt;/&lt;profile&gt;/&lt;id&gt;/</c>. The middle segment is matched
    /// against the §2.5 profile names, which is also what keeps the two other things §1.2 puts under
    /// <c>runs/</c> out — <c>rebaseline/&lt;old&gt;__&lt;new&gt;/</c> has a pair directory where a
    /// profile would be, and the text-extraction store has a corpus id. A walk that took every
    /// third-level directory would aggregate a re-baseline review as a score.</para>
    /// <para>Ordinal at every level, with the profiles in the configuration reader's order, so two
    /// runs over one tree read the documents in one order and write one document.</para>
    /// </remarks>
    private static List<RunDocument> Documents(string runsRoot)
    {
        List<RunDocument> documents = [];
        if (!Directory.Exists(runsRoot))
        {
            return documents;
        }

        foreach (string version in Ordered(runsRoot))
        {
            foreach (string profile in HarnessConfigReader.KnownFontProfiles)
            {
                string directory = Path.Combine(version, profile);
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                foreach (string entry in Ordered(directory))
                {
                    string path = Path.Combine(entry, ScoreDocument.FileName);
                    if (File.Exists(path))
                    {
                        documents.Add(new RunDocument(
                            path,
                            Path.GetFileName(version),
                            profile,
                            Path.GetFileName(entry)));
                    }
                }
            }
        }

        return documents;
    }

    private static IEnumerable<string> Ordered(string directory) =>
        Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal);

    /// <summary>The rubric-signature gate over every document this run would aggregate.</summary>
    /// <returns>The authority, or null when the run may not produce an aggregate.</returns>
    private static ScoringAuthority? Authorise(
        string repoRoot,
        HarnessConfig config,
        IReadOnlyList<RunDocument> documents,
        TextWriter stderr)
    {
        RubricDocument.Result rubric = RubricDocument.Version(repoRoot);
        if (rubric.Version is not { } documentVersion)
        {
            stderr.WriteLine("harness export-benchmarks: " + rubric.Failure);
            return null;
        }

        RubricSignatureGate.Result gate = RubricSignatureGate.Check(
            repoRoot,
            config.Rubric.Version,
            config.Rubric.SignedDate,
            documentVersion,
            [.. documents.Select(document => document.Path)]);

        if (gate.Authority is { } authority)
        {
            return authority;
        }

        stderr.WriteLine(gate.Refusal);
        return null;
    }

    private static string Count(int files) =>
        files == 1 ? "1 file" : files.ToString(CultureInfo.InvariantCulture) + " files";

    private static string Of(int part, int whole) =>
        part.ToString(CultureInfo.InvariantCulture) + " of "
            + whole.ToString(CultureInfo.InvariantCulture);

    private static string Counts(BandCounts bands) => string.Join(
        "/",
        new[] { bands.A, bands.B, bands.C, bands.D }
            .Select(count => count.ToString(CultureInfo.InvariantCulture)));

    private static string Pct(double? value) => value is { } pct
        ? "(" + pct.ToString("0.0", CultureInfo.InvariantCulture) + " %)"
        : "(no population)";

    /// <summary>
    /// Resolves a corpus id to its sidecar, reading each one once.
    /// </summary>
    /// <remarks>
    /// Cached because a corpus is scored once per profile: FS-13 §4.2 runs both, so every sidecar
    /// would otherwise be parsed twice and a file whose sidecar is broken would produce two copies of
    /// one HRN005.
    /// </remarks>
    private sealed class SidecarReader(IReadOnlyList<CorpusEntry> entries, string corpusName)
    {
        private readonly Dictionary<string, CorpusSidecar?> read = new(StringComparer.Ordinal);

        internal CorpusSidecar? Read(string id, TextWriter stderr)
        {
            if (read.TryGetValue(id, out CorpusSidecar? cached))
            {
                return cached;
            }

            CorpusSidecar? sidecar = Load(id, stderr);
            read[id] = sidecar;
            return sidecar;
        }

        private CorpusSidecar? Load(string id, TextWriter stderr)
        {
            // Every match, not the first. A score document names an id and nothing else, and since
            // RE-1274 an id is unique only within ONE root: the checkout and the store can each hold
            // a `CNF-0001`, and this walk aggregates both run trees. `FirstOrDefault` would answer
            // with whichever the scan enumerated first — the checkout's — and read a store score's
            // denominator off a sidecar belonging to a file in the one tree §1.6 says is not the
            // corpus, silently.
            CorpusEntry[] matches =
            [
                .. entries.Where(candidate =>
                    string.Equals(candidate.DirectoryName, id, StringComparison.Ordinal)),
            ];

            if (matches.Length == 0)
            {
                // RUBRIC §7's denominator and §8's obligations are both read off the sidecar, so a
                // scored id the corpus does not hold cannot be aggregated at all — and dropping it
                // would shorten every percentage by one without saying so.
                stderr.WriteLine(
                    Hrn.Sidecar(
                        id,
                        "the run tree scores it and '" + corpusName + "' holds no entry of that"
                            + " name, so its feature tags cannot be read").Line);
                return null;
            }

            if (matches.Length > 1)
            {
                // Refused rather than resolved. FS-13 §1.3 rule 1 makes ids unique across both
                // tiers, so two entries of one name is a corpus fault `harness validate` names — and
                // an aggregate that picked one of them would publish a percentage computed from a
                // denominator nobody could attribute to a file. The same reason the absent case
                // above fails the run rather than dropping it.
                stderr.WriteLine(
                    Hrn.Sidecar(
                        id,
                        "the run tree scores it and '" + corpusName + "' holds "
                            + matches.Length.ToString(CultureInfo.InvariantCulture)
                            + " entries of that name ("
                            + string.Join(", ", matches.Select(match => match.RelativePath))
                            + "), so whose feature tags belong to this score is not decidable."
                            + " FS-13 §1.3 rule 1 makes ids unique across both tiers; run harness"
                            + " validate").Line);
                return null;
            }

            CorpusEntry entry = matches[0];

            if (!File.Exists(entry.SidecarPath))
            {
                stderr.WriteLine(
                    Hrn.Sidecar(entry.RelativePath, "no " + CorpusScanner.SidecarFileName).Line);
                return null;
            }

            CorpusMetaReader.Result meta = CorpusMetaReader.Read(File.ReadAllText(entry.SidecarPath));
            if (meta.Meta is not { } sidecar)
            {
                stderr.WriteLine(
                    Hrn.Sidecar(entry.SidecarRelativePath, string.Join("; ", meta.Reasons)).Line);
                return null;
            }

            return new CorpusSidecar(sidecar, entry.Tier == CorpusTier.Confidential);
        }
    }
}
