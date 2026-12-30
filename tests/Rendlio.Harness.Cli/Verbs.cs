namespace Rendlio.Harness.Cli;

/// <summary>Whether an option takes a single value, a list, or nothing.</summary>
internal enum OptionArity
{
    /// <summary>A switch: present or absent, no value.</summary>
    Flag,

    /// <summary>Exactly one value.</summary>
    Single,

    /// <summary>One or more values, up to the next option.</summary>
    List,
}

/// <summary>One option of one verb, as FS-13 §7 writes it.</summary>
/// <param name="Name">The option including its leading dashes.</param>
/// <param name="Arity">How many values it takes.</param>
/// <param name="Required">Whether §7 writes it outside square brackets.</param>
internal sealed record VerbOption(string Name, OptionArity Arity, bool Required);

/// <summary>One row of FS-13 §7's verb table.</summary>
/// <param name="Name">The verb.</param>
/// <param name="Options">Its options, in the order §7 writes them.</param>
/// <param name="Effect">§7's "Effect" cell, shortened to one line of usage text.</param>
/// <param name="Implemented">
/// Whether this build can carry the verb out. An unimplemented verb still parses and routes — it
/// exits 2 with a message naming itself — so that the grammar is settled once, here, rather than
/// grown a verb at a time by whichever change lands next.
/// </param>
internal sealed record Verb(
    string Name,
    IReadOnlyList<VerbOption> Options,
    string Effect,
    bool Implemented)
{
    /// <summary>
    /// Options of which a command line must give exactly one — FS-13 §7's <c>(a | b)</c>, as data.
    /// </summary>
    /// <value>The option names, in the order §7 writes them; empty when the verb has no such group.</value>
    /// <remarks>
    /// <para>A group rather than <c>Required</c> on each, because <c>Required</c> means "this one, and
    /// also that one" and §4's two gates are alternatives: <c>harness run --nightly --smoke</c> would
    /// be a full-corpus run under a ten-minute budget, which is neither gate. Expressed here so the
    /// parser stays branch-free — the grammar is the table, and a per-verb rule in
    /// <see cref="CommandLine"/> would be the first place the two could disagree.</para>
    /// <para>Every member must also appear in <see cref="Options"/>, so a line naming one is parsed
    /// like any other option; the group adds the count, not the option.</para>
    /// </remarks>
    internal IReadOnlyList<string> ExactlyOneOf { get; init; } = [];

    /// <summary>The usage line for this verb: <c>harness &lt;name&gt; [options]</c>.</summary>
    internal string Usage =>
        "harness " + Name + Group() + string.Concat(
            Options
                .Where(option => !ExactlyOneOf.Contains(option.Name, StringComparer.Ordinal))
                .Select(option => " " + (option.Required ? Syntax(option) : "[" + Syntax(option) + "]")));

    /// <summary>The <c>(a | b)</c> clause, or the empty string when the verb has no exclusive group.</summary>
    private string Group() =>
        ExactlyOneOf.Count == 0
            ? string.Empty
            : " (" + string.Join(
                " | ",
                ExactlyOneOf.Select(name =>
                    Syntax(Options.Single(option => string.Equals(option.Name, name, StringComparison.Ordinal)))))
                + ")";

    private static string Syntax(VerbOption option) => option.Arity switch
    {
        OptionArity.Flag => option.Name,
        OptionArity.Single => option.Name + " <v>",
        _ => option.Name + " <v> …",
    };
}

/// <summary>
/// FS-13 §7's verb table, complete and in the FS's order.
/// </summary>
/// <remarks>
/// <para><strong>All twelve are here, and only these twelve.</strong> A verb is not "added" by a later
/// change: the grammar is the contract a workflow and an operator's muscle memory are written
/// against, so a verb that has no implementation yet parses, routes, and exits 2 saying so. The
/// alternative — a dispatcher that grows a verb at a time — spends the whole of M1 with
/// <c>harness rebaseline</c> failing as "unknown command", which reads exactly like a typo.</para>
/// <para><strong>Nine and not eight.</strong> <c>intake</c> is the ninth, added to FS-13 §7's table
/// by the amendment of 2026-10-27 in the same change that implemented it — which is the only way a
/// verb gets here. §1.5 is a five-step procedure with checkable halves and no verb to run them, and
/// the operator staging sweep of the 2026-10-07 amendment is that procedure applied to a
/// different input shape, which is why it is a mode of this verb rather than a tenth.</para>
/// <para><strong>Ten and not nine.</strong> <c>pagecount</c> is the tenth, added to FS-13 §7's table
/// by the amendment of 2026-11-27 under the same rule. It is a verb rather than a mode of
/// <c>score</c> because it answers a different question with a different cost: <c>score</c> is
/// steps 1–6 and rasterises two documents per file, and this is step 1 plus step 3's per-sheet half,
/// which is cheap enough to run over a corpus on a PR-time budget. <c>--profile</c> is optional here
/// and required there, because a page count is not a font-profile measurement — but a render still
/// has to be given a font directory, so the default is named in FS-13 §7 rather than chosen by the
/// parser.</para>
/// <para><strong>Eleven and not ten.</strong> <c>battery</c> is the eleventh, added to FS-13 §7's
/// table by the amendment of 2026-12-02 under the same rule. It is a verb rather than a mode of
/// <c>score</c> because <c>score</c> cannot carry it: every step of that verb reads a corpus entry —
/// a directory under a tier, a <c>meta.yaml</c> for the locale and the feature tags, an
/// <c>OracleBacklog</c> row keyed on a relative path under a corpus root — and FS-13 §1.8's
/// population has none of those by construction. Its <c>--score</c> mode therefore runs §3 steps 1–6
/// through <c>DiffPipeline</c> directly, under the same three gates in the same order, and the two
/// verbs share everything below step 1 and nothing above it. Its three modes are one verb for
/// <c>run</c>'s reason: a plan, a score and an aggregate over one run id are one run, and three
/// verbs would be three places to spell that id.</para>
/// <para><strong>Twelve and not eleven.</strong> <c>pdfa-sample</c> is the twelfth, added to FS-13
/// §7's table by the amendment of 2026-12-09 under the same rule — and it is the first whose
/// requirement is another module's. FS-07 §7's veraPDF row runs "on every PdfA2b fixture <em>and on
/// the corpus sample</em>", the fixture half has been wired since RE-690, and the corpus half could
/// not be until FS-13 §1's ruling of 2026-12-04 said what the sample was. It is a verb rather than a mode of
/// <c>run --smoke</c>, whose population is the same thirty-one files, because that verb is §4's BAND
/// gate: its exit code is a statement about fidelity against an oracle, and a conformance emission
/// folded into it would make one exit code answer two unrelated questions — and would put a
/// PDF/A-2b render behind §3.1's rubric-signature gate, which has nothing to say about ISO 19005-2.
/// It is also the only verb that renders without reading an oracle, for that same reason.</para>
/// <para>The global options are not in §7's table because they are not verb-specific: every verb
/// needs to know which repo and which corpus it is looking at. They are recorded in FS-13 §7 beside
/// the table.</para>
/// </remarks>
internal static class Verbs
{
    /// <summary>Override for the corpus root, otherwise <c>paths.corpus</c> from the config.</summary>
    internal const string CorpusOption = "--corpus";

    /// <summary>Override for the repo-root walk.</summary>
    internal const string RepoRootOption = "--repo-root";

    /// <summary>Where a verb writes its machine-readable report.</summary>
    internal const string ReportOption = "--report";

    /// <summary>The operator staging tree <c>intake</c> sweeps instead of a corpus root.</summary>
    internal const string StagingOption = "--staging";

    /// <summary>
    /// <c>oracle-export</c>'s baseline override — the <c>&lt;build&gt;-&lt;channelCode&gt;</c> of
    /// FS-13 §2.3, not a bare build number. §2.3 keys a tree on both halves, and §2.4 moves the two
    /// together; a value naming only the build could not name a directory.
    /// </summary>
    internal const string BuildOption = "--build";

    /// <summary>FS-13 §1.3's sidecar and tier rules over a corpus tree.</summary>
    internal const string ValidateVerb = "validate";

    /// <summary>FS-13 §1.5's intake procedure.</summary>
    internal const string IntakeVerb = "intake";

    /// <summary>FS-13 §1.7's feature-tag coverage matrix.</summary>
    internal const string CoverageVerb = "coverage";

    /// <summary>FS-13 §2.2's export queue.</summary>
    internal const string OracleExportVerb = "oracle-export";

    /// <summary>FS-13 §2.4's oracle-vs-oracle diff and review report.</summary>
    internal const string RebaselineVerb = "rebaseline";

    /// <summary>
    /// <c>rebaseline</c>'s retiring baseline — the <c>&lt;build&gt;-&lt;channelCode&gt;</c> of FS-13
    /// §2.3, for <see cref="BuildOption"/>'s reason: §2.4 moves the two halves together.
    /// </summary>
    internal const string OldOption = "--old";

    /// <summary><c>rebaseline</c>'s proposed baseline, in the same form.</summary>
    internal const string NewOption = "--new";

    /// <summary>FS-13 §3's differential pipeline, steps 1-6.</summary>
    internal const string ScoreVerb = "score";

    /// <summary>The FS-13 §2.5 font profile a scoring run measures under.</summary>
    internal const string ProfileOption = "--profile";

    /// <summary>The corpus ids a scoring run is narrowed to.</summary>
    internal const string IdsOption = "--ids";

    /// <summary>How many files <c>score</c> measures at the same time.</summary>
    internal const string JobsOption = "--jobs";

    /// <summary>A second directory for <c>score</c>'s page-1 table, e.g. <c>data/benchmarks</c>.</summary>
    internal const string TableOption = "--table";

    /// <summary>The directory of an earlier page-1 table that <c>score</c> says "before" of, in place of the published one.</summary>
    internal const string AgainstOption = "--against";

    /// <summary>
    /// Makes one question of <c>score</c>'s exit code: is a file worse than in the published page-1 table?
    /// </summary>
    internal const string NoWorseOption = "--no-worse";

    /// <summary>FS-13 §3 step 3's per-sheet page-count comparison, with no rasterisation.</summary>
    internal const string PageCountVerb = "pagecount";

    /// <summary>FS-13 §4's two CI gates — §4.2's nightly and §4.1's PR-time smoke set.</summary>
    internal const string RunVerb = "run";

    /// <summary>FS-13 §4.2's full-corpus nightly.</summary>
    internal const string NightlyOption = "--nightly";

    /// <summary>
    /// FS-13 §4.1 rule 2's smoke set. A mode of <c>run</c> and not a verb of its own: §4.1 and §4.2
    /// are the same comparison over a different file selection, and a second verb would be a second
    /// place for that comparison to be written.
    /// </summary>
    internal const string SmokeOption = "--smoke";

    /// <summary>FS-13 §6's competitor benchmark runs.</summary>
    internal const string CompetitorsVerb = "competitors";

    /// <summary>The pinned competitor a benchmark run is narrowed to.</summary>
    internal const string NameOption = "--name";

    /// <summary>FS-13 §5's aggregation of a run tree into <c>data/benchmarks/</c>.</summary>
    internal const string ExportBenchmarksVerb = "export-benchmarks";

    /// <summary>FS-13 §1.8's local fidelity battery — the fourth population, beside §1.1's tiers.</summary>
    internal const string BatteryVerb = "battery";

    /// <summary>
    /// FS-07 §7's corpus half: the committed sample rendered under <c>PdfProfile.PdfA2b</c> for
    /// <c>tools/verapdf-gate</c> to validate.
    /// </summary>
    internal const string PdfaSampleVerb = "pdfa-sample";

    /// <summary>Where <c>pdfa-sample</c> writes its documents.</summary>
    /// <remarks>
    /// A destination and not a report, so it is its own option rather than
    /// <see cref="ReportOption"/>: what this verb produces is the input to an outside validator, and
    /// <c>verapdf-gate.ps1 -Documents &lt;dir&gt;</c> is the reader.
    /// </remarks>
    internal const string OutOption = "--out";

    /// <summary>Walk a directory, sample it, screen the sample, mint the handles (FS-13 §1.8).</summary>
    internal const string PlanOption = "--plan";

    /// <summary>Run FS-13 §3 steps 1–6 over every handle desktop Excel opened.</summary>
    internal const string ScoreOption = "--score";

    /// <summary>Compose FS-13 §1.8's counts, and nothing that could identify a file.</summary>
    internal const string AggregateOption = "--aggregate";

    /// <summary>The local directory FS-13 §1.8's population lives in — never fetched, never committed.</summary>
    internal const string DirOption = "--dir";

    /// <summary>The name FS-13 §1.8's population is reported under; the only name it has.</summary>
    internal const string DatasetOption = "--dataset";

    /// <summary>How many in-scope files FS-13 §1.8's selection takes.</summary>
    internal const string SampleOption = "--sample";

    /// <summary>The seed FS-13 §1.8's selection key is composed from.</summary>
    internal const string SeedOption = "--seed";

    /// <summary>The FS-13 §1.8 run id a mode reads its ledger, plan and exports from.</summary>
    internal const string RunOption = "--run";

    /// <summary>Every verb of FS-13 §7, in the FS's order.</summary>
    internal static readonly IReadOnlyList<Verb> All =
    [
        new(
            ValidateVerb,
            [],
            "Validate all meta.yaml sidecars and tier rules (FS-13 §1.3).",
            Implemented: true),
        new(
            IntakeVerb,
            [
                new(StagingOption, OptionArity.Single, Required: false),
                new(ReportOption, OptionArity.Single, Required: false),
            ],
            "Run the intake procedure over a corpus tree, or sweep an operator staging tree (FS-13 §1.5).",
            Implemented: true),
        new(
            CoverageVerb,
            [new(ReportOption, OptionArity.Single, Required: false)],
            "Feature-tag coverage matrix + gap report (FS-13 §1.7).",
            Implemented: true),
        new(
            OracleExportVerb,
            [new(BuildOption, OptionArity.Single, Required: false)],
            "Drive the rig runner for files lacking oracles under the pinned build (FS-13 §2.2).",
            Implemented: true),
        new(
            RebaselineVerb,
            [
                new(OldOption, OptionArity.Single, Required: true),
                new(NewOption, OptionArity.Single, Required: true),
            ],
            "Oracle-vs-oracle diff + review report (FS-13 §2.4).",
            Implemented: true),
        new(
            ScoreVerb,
            [
                new(ProfileOption, OptionArity.Single, Required: true),
                new(IdsOption, OptionArity.List, Required: false),
                new(JobsOption, OptionArity.Single, Required: false),
                new(TableOption, OptionArity.Single, Required: false),
                new(AgainstOption, OptionArity.Single, Required: false),
                new(NoWorseOption, OptionArity.Flag, Required: false),
            ],
            "Steps 1-6 for the given files (FS-13 §3) and the page-1 table (§3.2); --table also writes it to a"
                + " directory, --against compares with the one an earlier run left in a directory and not with the"
                + " published one, --no-worse fails only when a file is worse than in the table compared with.",
            Implemented: true),
        new(
            PageCountVerb,
            [
                new(IdsOption, OptionArity.List, Required: false),
                new(ProfileOption, OptionArity.Single, Required: false),
            ],
            "Step 3's per-sheet page-count compare, render only, no rasterisation (FS-13 §3).",
            Implemented: true),
        new(
            RunVerb,
            [
                new(NightlyOption, OptionArity.Flag, Required: false),
                new(SmokeOption, OptionArity.Flag, Required: false),
            ],
            "Full corpus (--nightly, FS-13 §4.2) or the smoke set (--smoke, §4.1), both profiles,"
                + " gate evaluation.",
            Implemented: true)
        {
            ExactlyOneOf = [NightlyOption, SmokeOption],
        },
        new(
            CompetitorsVerb,
            [new(NameOption, OptionArity.Single, Required: false)],
            "Competitor runs (FS-13 §6).",
            Implemented: true),
        new(
            ExportBenchmarksVerb,
            [],
            "Aggregate to data/benchmarks/ (FS-13 §5).",
            Implemented: true),
        new(
            BatteryVerb,
            [
                new(PlanOption, OptionArity.Flag, Required: false),
                new(ScoreOption, OptionArity.Flag, Required: false),
                new(AggregateOption, OptionArity.Flag, Required: false),
                new(DirOption, OptionArity.Single, Required: false),
                new(DatasetOption, OptionArity.Single, Required: false),
                new(SampleOption, OptionArity.Single, Required: false),
                new(SeedOption, OptionArity.Single, Required: false),
                new(RunOption, OptionArity.Single, Required: false),
                new(ProfileOption, OptionArity.Single, Required: false),
                new(ReportOption, OptionArity.Single, Required: false),
            ],
            "Local fidelity battery over a directory of third-party workbooks (FS-13 §1.8):"
                + " --plan mints the ledger, --score runs §3 steps 1-6, --aggregate composes the"
                + " counts.",
            Implemented: true)
        {
            // The three modes are `run`'s exclusive group one verb over, and for its reason: a line
            // giving none of them has not said which of §1.8's three steps it is, and a line giving
            // two has asked for a plan and a score at once, which is neither. Every other option is
            // optional HERE and required per MODE — the table's option list is per verb, and
            // BatteryRun refuses a mode that was given none of what §1.8 asks of it.
            ExactlyOneOf = [PlanOption, ScoreOption, AggregateOption],
        },
        new(
            PdfaSampleVerb,
            [
                new(OutOption, OptionArity.Single, Required: false),
                new(ProfileOption, OptionArity.Single, Required: false),
            ],
            "Render the committed corpus sample under PdfProfile.PdfA2b for tools/verapdf-gate"
                + " (FS-07 §7); --out defaults to artifacts/pdf-a2b-corpus and --profile to"
                + " ofl-only.",
            Implemented: true),
    ];

    /// <summary>The verb of that name, or null.</summary>
    /// <param name="name">The candidate verb.</param>
    /// <returns>The row, or null when §7 has no such verb.</returns>
    internal static Verb? Find(string? name) =>
        All.FirstOrDefault(verb => string.Equals(verb.Name, name, StringComparison.Ordinal));
}
