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
    /// <summary>The usage line for this verb: <c>harness &lt;name&gt; [options]</c>.</summary>
    internal string Usage =>
        "harness " + Name + string.Concat(Options.Select(option =>
            " " + (option.Required ? Syntax(option) : "[" + Syntax(option) + "]")));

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
/// <para><strong>All nine are here, and only these nine.</strong> A verb is not "added" by a later
/// change: the grammar is the contract a workflow and an operator's muscle memory are written
/// against, so a verb that has no implementation yet parses, routes, and exits 2 saying so. The
/// alternative — a dispatcher that grows a verb at a time — spends the whole of M1 with
/// <c>harness rebaseline</c> failing as "unknown command", which reads exactly like a typo.</para>
/// <para><strong>Nine and not eight.</strong> <c>intake</c> is the ninth, added to FS-13 §7's table
/// by the amendment of 2026-10-27 in the same change that implemented it — which is the only way a
/// verb gets here. §1.5 is a five-step procedure with checkable halves and no verb to run them, and
/// the operator staging sweep of the 2026-10-07 amendment is that procedure applied to a
/// different input shape, which is why it is a mode of this verb rather than a tenth.</para>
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

    /// <summary>FS-13 §6's competitor benchmark runs.</summary>
    internal const string CompetitorsVerb = "competitors";

    /// <summary>The pinned competitor a benchmark run is narrowed to.</summary>
    internal const string NameOption = "--name";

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
            ],
            "Steps 1-6 for the given files (FS-13 §3).",
            Implemented: true),
        new(
            "run",
            [new("--nightly", OptionArity.Flag, Required: true)],
            "Full corpus, both profiles, gate evaluation (FS-13 §4.2).",
            Implemented: false),
        new(
            CompetitorsVerb,
            [new(NameOption, OptionArity.Single, Required: false)],
            "Competitor runs (FS-13 §6).",
            Implemented: true),
        new(
            "export-benchmarks",
            [],
            "Aggregate to data/benchmarks/ (FS-13 §5).",
            Implemented: false),
    ];

    /// <summary>The verb of that name, or null.</summary>
    /// <param name="name">The candidate verb.</param>
    /// <returns>The row, or null when §7 has no such verb.</returns>
    internal static Verb? Find(string? name) =>
        All.FirstOrDefault(verb => string.Equals(verb.Name, name, StringComparison.Ordinal));
}
