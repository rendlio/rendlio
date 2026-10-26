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
/// <para><strong>All eight are here, and only these eight.</strong> A verb is not "added" by a later
/// change: the grammar is the contract a workflow and an operator's muscle memory are written
/// against, so a verb that has no implementation yet parses, routes, and exits 2 saying so. The
/// alternative — a dispatcher that grows a verb at a time — spends the whole of M1 with
/// <c>harness rebaseline</c> failing as "unknown command", which reads exactly like a typo.</para>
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

    /// <summary>Every verb of FS-13 §7, in the FS's order.</summary>
    internal static readonly IReadOnlyList<Verb> All =
    [
        new(
            "validate",
            [],
            "Validate all meta.yaml sidecars and tier rules (FS-13 §1.3).",
            Implemented: true),
        new(
            "coverage",
            [],
            "Feature-tag coverage matrix + gap report (FS-13 §1.7).",
            Implemented: false),
        new(
            "oracle-export",
            [new("--build", OptionArity.Single, Required: false)],
            "Drive the rig runner for files lacking oracles under the pinned build (FS-13 §2.2).",
            Implemented: false),
        new(
            "rebaseline",
            [
                new("--old", OptionArity.Single, Required: true),
                new("--new", OptionArity.Single, Required: true),
            ],
            "Oracle-vs-oracle diff + review report (FS-13 §2.4).",
            Implemented: false),
        new(
            "score",
            [
                new("--profile", OptionArity.Single, Required: true),
                new("--ids", OptionArity.List, Required: false),
            ],
            "Steps 1-6 for the given files (FS-13 §3).",
            Implemented: false),
        new(
            "run",
            [new("--nightly", OptionArity.Flag, Required: true)],
            "Full corpus, both profiles, gate evaluation (FS-13 §4.2).",
            Implemented: false),
        new(
            "competitors",
            [new("--name", OptionArity.Single, Required: false)],
            "Competitor runs (FS-13 §6).",
            Implemented: false),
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
