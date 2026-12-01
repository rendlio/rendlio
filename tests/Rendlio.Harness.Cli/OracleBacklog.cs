namespace Rendlio.Harness.Cli;

/// <summary>What one corpus entry's oracle looks like under a given baseline.</summary>
internal enum OracleState
{
    /// <summary>A PDF and a sidecar are both there and the sidecar agrees with this baseline.</summary>
    Exported,

    /// <summary>No usable oracle under this baseline — FS-13 HRN002, and the queue this verb builds.</summary>
    Queued,

    /// <summary>
    /// A file whose tier and id do not agree with the tree it would be exported into — a
    /// confidential one outside the registered store, or a public one inside it. FS-13 §1.6 forbids
    /// a <c>CNF-</c> file leaving the confidential paths, so it is refused rather than queued —
    /// HRN008.
    /// </summary>
    Refused,
}

/// <summary>One corpus entry's place in the backlog.</summary>
/// <param name="Id">The corpus id, which FS-13 §1.1 makes the entry directory's name.</param>
/// <param name="RelativePath"><c>&lt;tier&gt;/&lt;id&gt;</c> — how a diagnostic names the entry.</param>
/// <param name="State">Whether it has an oracle, needs one, or may not have one.</param>
/// <param name="Reason">
/// Why, in one clause. FS-13's HRN002 template carries no slot for it, so this is written on stdout
/// beside the queue rather than folded into the diagnostic: the code's wording is the contract
/// (<c>HrnTableTests</c>), and a queue with no reason sends an operator to look at the wrong file.
/// </param>
internal sealed record OracleBacklogEntry(
    string Id,
    string RelativePath,
    OracleState State,
    string Reason);

/// <summary>
/// Which corpus entries lack an oracle under a baseline — FS-13 §7's <c>oracle-export</c> and the
/// scoreboard's oracle-backlog row.
/// </summary>
/// <remarks>
/// <para><strong>What counts as "an oracle exists".</strong> Both artefacts of §2.2 rule 3: the
/// exported PDF and the <c>&lt;id&gt;.oracle.json</c> beside it, with the sidecar naming this corpus
/// id and this build+channel. FS-13 does not spell out the half-written case, and the reading taken
/// here is the only one that is safe in both directions — a PDF whose sidecar will not parse cannot
/// be tied to a build, so it is not a baseline anything may be scored against, and re-exporting it is
/// cheap next to publishing a fidelity number measured against an unattributable file.</para>
/// <para><strong>Confidential entries outside the registered store are refused, not queued.</strong>
/// §1.2 places the public oracle tree in blob container <c>corpus-public</c>; §1.6 says any harness
/// invocation that would copy a <c>CNF-</c> file outside the confidential paths aborts with HRN008.
/// Queuing such an entry would be instructing the rig to write real Excel output derived from a
/// permissioned user file into the public container. Since RE-1274 FS-13 §1.2 <em>does</em>
/// state a confidential oracle tree — <c>&lt;store&gt;/oracle/&lt;build&gt;-&lt;channelCode&gt;/</c>,
/// which is <c>OPEN-16</c>'s answer — so an entry the registered store holds is queued into that
/// tree and exported. Everything else is unchanged: an entry in a git checkout is not in the store,
/// whatever machine the run is on, and the refusal is still the only behaviour that cannot cause the
/// incident.</para>
/// <para><strong>And "confidential" is decided by the tier OR the id, not the tier alone.</strong>
/// §1.6's sentence and HRN008's template are both about the <em>file</em>, so a <c>CNF-</c> entry
/// misfiled under <c>public/</c> is the case that matters: keyed on the directory it would be queued,
/// exported, and its PDF written into the public container. It is a corpus fault that
/// <c>harness validate</c> reports as a rule-1 breach — but this verb documents that it does not
/// validate, and <c>docs/ops/oracle-rig.md</c> §7.2 runs the export with no validate in front of it.
/// A refusal that depends on a different verb having been run first is not a refusal. The id match is
/// case-insensitive for the same reason it exists at all: <c>cnf-0007</c> is the same file and the
/// same incident.</para>
/// </remarks>
internal static class OracleBacklog
{
    /// <summary>
    /// The id prefix FS-13 §1.2 gives the confidential tier. A file carrying it is a confidential
    /// file wherever it is filed, and in whatever case it is spelled, which is what §1.6 and HRN008
    /// are written about.
    /// </summary>
    internal const string ConfidentialIdPrefix = "CNF";

    /// <summary>
    /// Computes the backlog for one baseline.
    /// </summary>
    /// <param name="entries">The corpus entries, in the order a run reports them.</param>
    /// <param name="baseline">The baseline being exported under.</param>
    /// <param name="oracleRoot">Absolute path of the oracle root — the directory holding the trees.</param>
    /// <returns>One row per entry, in the order given.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<OracleBacklogEntry> Compute(
        IReadOnlyList<CorpusEntry> entries,
        OracleBaseline baseline,
        string oracleRoot)
    {
        ArgumentNullException.ThrowIfNull(oracleRoot);
        return Compute(entries, baseline, _ => oracleRoot);
    }

    /// <summary>
    /// Computes the backlog for one baseline over entries whose oracle roots are not all the same.
    /// </summary>
    /// <param name="entries">The corpus entries, in the order a run reports them.</param>
    /// <param name="baseline">The baseline being exported under.</param>
    /// <param name="oracleRootFor">
    /// The oracle root each entry's tree lives under — <see cref="TierRoots.OracleFor"/> in every
    /// caller that has two of them.
    /// </param>
    /// <returns>One row per entry, in the order given.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// The baseline directory is the same name under both roots, and that is FS-13 <c>OPEN-16</c>'s
    /// answer rather than an accident: a confidential export is keyed exactly as a public one, so a
    /// reader that can find <c>&lt;build&gt;-&lt;channelCode&gt;/PUB-0001.pdf</c> can find its
    /// confidential counterpart without a second rule for where it might be.
    /// </remarks>
    internal static IReadOnlyList<OracleBacklogEntry> Compute(
        IReadOnlyList<CorpusEntry> entries,
        OracleBaseline baseline,
        Func<CorpusEntry, string> oracleRootFor)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(oracleRootFor);

        var backlog = new List<OracleBacklogEntry>(entries.Count);

        foreach (CorpusEntry entry in entries)
        {
            backlog.Add(Classify(
                entry,
                baseline,
                Path.Combine(oracleRootFor(entry), baseline.Directory)));
        }

        return backlog;
    }

    /// <summary>The baseline trees that exist under an oracle root, newest first.</summary>
    /// <param name="oracleRoot">Absolute path of the oracle root.</param>
    /// <returns>The trees whose names FS-13 §2.3 can spell; an unparseable directory is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="oracleRoot"/> is null.</exception>
    /// <remarks>
    /// A directory whose name does not parse is skipped rather than reported: the oracle root is
    /// git-ignored working storage that an operator and a blob sync both write into, so a stray
    /// directory there is not a corpus fact. What consumes this is §2.4 step 2's retention, and
    /// retention must never propose deleting something it did not understand.
    /// </remarks>
    internal static IReadOnlyList<OracleBaseline> Trees(string oracleRoot)
    {
        ArgumentNullException.ThrowIfNull(oracleRoot);

        if (!Directory.Exists(oracleRoot))
        {
            return [];
        }

        var trees = new List<OracleBaseline>();
        foreach (string directory in Directory
            .EnumerateDirectories(oracleRoot)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            if (OracleBaseline.TryParse(Path.GetFileName(directory), out OracleBaseline? baseline))
            {
                trees.Add(baseline!);
            }
        }

        trees.Sort(OracleBaseline.CompareNewestFirst);
        return trees;
    }

    private static OracleBacklogEntry Classify(CorpusEntry entry, OracleBaseline baseline, string tree)
    {
        string id = entry.DirectoryName;

        // The tier OR the id. FS-13 §1.6 is written about the FILE — "any harness invocation that
        // would copy a CNF- file outside the confidential paths aborts with HRN008" — and HRN008's
        // own template names {id}, so the id is the subject of the rule. Keyed on the tier alone, a
        // CNF- entry misfiled under public/ is queued, exported, and its PDF written into the tree
        // §1.2 places in container corpus-public: exactly the copy this code exists to prevent, and
        // reached by the one mistake a human filing a corpus entry is most likely to make.
        //
        // `harness validate` does enforce the coupling (rule 1, via RequiredIdPrefix) and would
        // catch the misfiling — but oracle-export documents that it does not validate, and
        // docs/ops/oracle-rig.md §7.2 runs plan then export on the rig with no validate in front of
        // either. A refusal that depends on a different verb having been run is not a refusal.
        //
        // The mirror case (PUB- under confidential/) stays refused too, and by the tier arm: a file
        // the confidential tier holds is a confidential file whatever its id claims. Both directions
        // are a corpus fault; refusing costs one re-file and is the only branch that cannot cause
        // the incident.
        if (entry.Tier == CorpusTier.Confidential && !entry.InStore)
        {
            return new OracleBacklogEntry(
                id,
                entry.RelativePath,
                OracleState.Refused,
                "FS-13 §1.2 puts the oracle tree in blob container corpus-public, so exporting a "
                    + "confidential file into it is the copy §1.6 forbids");
        }

        // Case-INSENSITIVE, and that is the whole of the arm's reach. Ordinal, `cnf-0007` slips
        // through and is exported — the same incident as a `CNF-` id, reached by a lower-case shift
        // key. It cannot over-refuse: a legitimate public id is `^PUB-\d{4}$` (§1.3 rule 1), so no
        // id this verb should queue starts with any case-variant of `cnf`. Ordinal comparison is
        // this repo's default for a reason (one verdict on both operating systems), and the
        // exception is deliberate: what is being matched here is a marker in an id, not a path or a
        // sort key, and matching it in one case only would be a refusal a typo defeats.
        if (id.StartsWith(ConfidentialIdPrefix, StringComparison.OrdinalIgnoreCase) && !entry.InStore)
        {
            return new OracleBacklogEntry(
                id,
                entry.RelativePath,
                OracleState.Refused,
                "'" + id + "' carries the confidential id prefix while filed under "
                    + CorpusScanner.PublicTierDirectory + "/, so exporting it would put a "
                    + ConfidentialIdPrefix + "- file in the tree FS-13 §1.2 places in container "
                    + "corpus-public — the copy §1.6 forbids. `harness validate` names it as a rule-1"
                    + " breach; this refuses it whether or not validate has been run");
        }

        // The mirror misfiling, inside the store. Outside it the tier arm above has already refused
        // this entry and this one is unreachable; inside it the tier arm no longer fires, so a `PUB-`
        // id that somebody filed under the store's confidential/ would otherwise be exported into the
        // confidential oracle tree — a public corpus file whose only render lives somewhere nothing
        // publishes from, which is the opposite incident and just as much a corpus fault.
        if (entry.Tier == CorpusTier.Confidential
            && !id.StartsWith(ConfidentialIdPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return new OracleBacklogEntry(
                id,
                entry.RelativePath,
                OracleState.Refused,
                "'" + id + "' does not carry the " + ConfidentialIdPrefix + "- prefix while filed"
                    + " under " + CorpusScanner.ConfidentialTierDirectory + "/ in the registered"
                    + " store, so exporting it would put a public corpus file in the confidential"
                    + " oracle tree. FS-13 §1.3 rule 1 couples the id to the tier; this refuses it"
                    + " whether or not validate has been run");
        }

        string pdf = Path.Combine(tree, id + OracleRecord.PdfSuffix);
        string sidecar = Path.Combine(tree, id + OracleRecord.FileSuffix);

        if (!File.Exists(pdf))
        {
            return Queued(entry, id, "no " + id + OracleRecord.PdfSuffix + " in " + baseline.Directory);
        }

        if (!File.Exists(sidecar))
        {
            return Queued(
                entry,
                id,
                "no " + id + OracleRecord.FileSuffix + " beside the PDF, so the export cannot be "
                    + "tied to a build (FS-13 §2.2 rule 3)");
        }

        string json;
        try
        {
            json = File.ReadAllText(sidecar);
        }
        catch (IOException ex)
        {
            return Queued(entry, id, id + OracleRecord.FileSuffix + " cannot be read — " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Queued(entry, id, id + OracleRecord.FileSuffix + " cannot be read — " + ex.Message);
        }

        if (!OracleRecord.TryRead(json, out OracleRecord? record, out string? reason))
        {
            return Queued(entry, id, id + OracleRecord.FileSuffix + " " + reason);
        }

        if (!string.Equals(record!.CorpusId, id, StringComparison.Ordinal))
        {
            return Queued(
                entry,
                id,
                id + OracleRecord.FileSuffix + " records corpusId '" + record.CorpusId + "'");
        }

        if (record.Baseline != baseline)
        {
            return Queued(
                entry,
                id,
                id + OracleRecord.FileSuffix + " records build " + record.Baseline.Directory
                    + ", not " + baseline.Directory);
        }

        return new OracleBacklogEntry(id, entry.RelativePath, OracleState.Exported, string.Empty);
    }

    private static OracleBacklogEntry Queued(CorpusEntry entry, string id, string reason) =>
        new(id, entry.RelativePath, OracleState.Queued, reason);
}
