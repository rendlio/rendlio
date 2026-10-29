namespace Rendlio.Harness.Cli;

/// <summary>What one corpus entry's oracle looks like under a given baseline.</summary>
internal enum OracleState
{
    /// <summary>A PDF and a sidecar are both there and the sidecar agrees with this baseline.</summary>
    Exported,

    /// <summary>No usable oracle under this baseline — FS-13 HRN002, and the queue this verb builds.</summary>
    Queued,

    /// <summary>
    /// A confidential entry. FS-13 §1.6 forbids it leaving the confidential paths and §1.2 puts the
    /// oracle tree in the <em>public</em> container, so it is refused rather than queued — HRN008.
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
/// <para><strong>Confidential entries are refused, not queued.</strong> §1.2 places the oracle tree in
/// blob container <c>corpus-public</c>; §1.6 says any harness invocation that would copy a
/// <c>CNF-</c> file outside the confidential paths aborts with HRN008. Queuing one would be
/// instructing the rig to write real Excel output derived from a permissioned customer file into the
/// public container. FS-13 states no confidential oracle tree — that gap is its own open decision —
/// and until it does, the refusal is the only behaviour that cannot cause the incident.</para>
/// </remarks>
internal static class OracleBacklog
{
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
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(oracleRoot);

        string tree = Path.Combine(oracleRoot, baseline.Directory);
        var backlog = new List<OracleBacklogEntry>(entries.Count);

        foreach (CorpusEntry entry in entries)
        {
            backlog.Add(Classify(entry, baseline, tree));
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

        if (entry.Tier == CorpusTier.Confidential)
        {
            return new OracleBacklogEntry(
                id,
                entry.RelativePath,
                OracleState.Refused,
                "FS-13 §1.2 puts the oracle tree in blob container corpus-public, so exporting a "
                    + "confidential file into it is the copy §1.6 forbids");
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
