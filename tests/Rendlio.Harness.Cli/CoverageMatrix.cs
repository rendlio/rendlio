using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>One feature's row of the FS-13 §1.7 tag matrix.</summary>
/// <param name="FeatureId">The registry id.</param>
/// <param name="PublicFiles">Public-tier corpus files tagging it — the count §1.7's M1 rule judges.</param>
/// <param name="ConfidentialFiles">
/// Confidential-tier files tagging it, counted through the redacted index (§1.2). Reported so the
/// corpus is described honestly; never part of the M1 verdict.
/// </param>
internal sealed record FeatureCoverage(string FeatureId, int PublicFiles, int ConfidentialFiles)
{
    /// <summary>Files of both tiers tagging this feature.</summary>
    internal int TotalFiles => PublicFiles + ConfidentialFiles;

    /// <summary>Whether the public tier alone satisfies §1.7's M1 rule for this feature.</summary>
    internal bool Satisfied => PublicFiles >= CoverageMatrix.MinimumFiles;
}

/// <summary>
/// <c>harness coverage</c> — FS-13 §1.7's feature-tag matrix over both corpus tiers, and the HRN007
/// gap list it produces.
/// </summary>
/// <remarks>
/// <para><strong>The rule this implements, in the FS's words.</strong> §1.7's M1 row: "Every feature
/// ID with milestone M1 in <c>spec/features.yaml</c> appears in the <c>features</c> tags of ≥ 3
/// corpus files. The public tier alone must satisfy this, so the scoreboard is reproducible from
/// public data." Both halves matter and they pull in opposite directions: the count that decides the
/// verdict is the public one, and the count that describes the corpus is both tiers together. The
/// row carries both; only <see cref="FeatureCoverage.Satisfied"/> decides.</para>
/// <para><strong>M1 and only M1.</strong> §1.7's table extends the rule at M4 (M1S + M4 ids, plus
/// chart-family counts) and at M5 (M5 ids, plus non-Latin locales). Those are that milestone's
/// change, and writing them now would mean a gate failing today for a requirement that is not due —
/// which is how a gate gets switched off. The milestone is a constant here rather than an option
/// because §1.7 states one rule per milestone and a run does not get to choose which one it is
/// judged by.</para>
/// <para><strong>Not <c>spec/gate.current</c>.</strong> That file is the <em>fixture</em>-coverage
/// gate of <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.3, over workbooks committed to git, and it
/// reads <c>none</c> today. Reusing it here would switch the corpus coverage requirement off
/// entirely and produce a green line saying the corpus is covered — the one outcome worse than no
/// gate at all.</para>
/// <para><strong>The confidential tier is counted, never read.</strong> Its numbers come from
/// <c>spec/corpus-confidential-index.yaml</c>, so a public runner with no access to the confidential
/// container computes the same matrix as the confidential one. A confidential tier directory that
/// happens to be present in the local corpus mirror is deliberately not scanned: two sources for one
/// count would eventually disagree, and the disagreement would be invisible.</para>
/// <para><strong>What this is not.</strong> Registry validity — the ids, the areas, the milestone
/// vocabulary, the FS cross-references — belongs to <c>gen-features validate</c>. Sidecar validity
/// belongs to <c>harness validate</c>. This verb answers one question: how many corpus files tag
/// each feature.</para>
/// </remarks>
internal static class CoverageMatrix
{
    /// <summary>The milestone whose §1.7 row this build applies.</summary>
    internal const string Milestone = "M1";

    /// <summary>Corpus files a feature must be tagged in — §1.7's "≥ 3".</summary>
    internal const int MinimumFiles = 3;

    /// <summary>What one <c>coverage</c> run computed.</summary>
    /// <param name="Rows">
    /// One row per milestone-<see cref="Milestone"/> feature, ordinal by feature id. Ordinal so two
    /// hosts produce the same report bytes.
    /// </param>
    /// <param name="Diagnostics">
    /// Every HRN occurrence, in the order a run writes them: sidecars that could not be counted
    /// first, then unknown tags, then the gaps.
    /// </param>
    /// <param name="PublicFiles">Public-tier files counted.</param>
    /// <param name="ConfidentialFiles">
    /// Confidential-tier files counted. Through the redacted index in public mode, which is the only
    /// thing a public run can see; from the registered store's own tier in confidential mode, where
    /// the run is holding the files themselves and the index would be a second opinion about them.
    /// </param>
    /// <param name="IndexedFiles">
    /// Rows the redacted index declares, always. Equal to <paramref name="ConfidentialFiles"/> in
    /// public mode; reported beside it in confidential mode, so an index that has drifted from the
    /// store it describes is visible in the verdict rather than inferred from a total.
    /// </param>
    /// <param name="UnknownTags">
    /// Tags no registry entry declares — the HRN006 set — ordinal and deduplicated, as feature ids
    /// alone. Carried as data rather than recovered out of the diagnostics, because the report may
    /// not name the corpus file that carried the tag: a confidential file's unknown tag has to be
    /// reportable without the file appearing in an artefact (FS-13 §1.6).
    /// </param>
    /// <param name="Countable">
    /// Whether every public-tier entry could be counted. False means a sidecar did not read, and a
    /// matrix computed over a corpus that quietly shrank would report gaps the corpus may not have.
    /// </param>
    internal sealed record Result(
        IReadOnlyList<FeatureCoverage> Rows,
        IReadOnlyList<HarnessDiagnostic> Diagnostics,
        int PublicFiles,
        int ConfidentialFiles,
        int IndexedFiles,
        IReadOnlyList<string> UnknownTags,
        bool Countable)
    {
        /// <summary>Features the public tier does not cover — the HRN007 count.</summary>
        internal int Gaps => Rows.Count(row => !row.Satisfied);
    }

    /// <summary>Computes the matrix.</summary>
    /// <param name="scan">Every entry of the tree(s) this run reads.</param>
    /// <param name="store">The registered store, or null in public mode.</param>
    /// <param name="index">The redacted confidential index (§1.2), possibly empty.</param>
    /// <param name="registry">Every registry id paired with its milestone token.</param>
    /// <returns>The matrix and its diagnostics.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para><strong>Which source the confidential tier is counted from is the mode.</strong> In
    /// public mode it is the index and nothing else, for the reason this class's remarks give: a run
    /// with no access to the container computes the same matrix as one that has it. On the
    /// registered machine the files are right there, so they are counted the way the public tier is
    /// — from their own sidecars — and the index's own row count is carried beside the result rather
    /// than replaced by it, so a drift between the two shows up in the verdict instead of being
    /// silently resolved in favour of one of them.</para>
    /// <para><strong>§1.7's M1 verdict does not move either way.</strong> The rule is judged on the
    /// public tier alone and this changes no public count.</para>
    /// </remarks>
    internal static Result Compute(
        CorpusScanner.Result scan,
        ConfidentialStore? store,
        IReadOnlyList<ConfidentialIndexEntry> index,
        IReadOnlyList<(string Id, string Milestone)> registry)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(registry);

        var registered = registry.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var diagnostics = new List<HarnessDiagnostic>();
        var unknown = new HashSet<string>(StringComparer.Ordinal);
        var publicCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var confidentialCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        bool countable = true;
        int publicFiles = 0;
        int confidentialFiles = index.Count;

        foreach (CorpusEntry entry in scan.Entries
            .Where(candidate => candidate.Tier == CorpusTier.Public))
        {
            CorpusMeta? meta = ReadSidecar(entry, diagnostics);
            if (meta is null)
            {
                countable = false;
                continue;
            }

            publicFiles++;
            Count(meta.Id, meta.Features, registered, publicCounts, unknown, diagnostics);
        }

        CorpusEntry[] stored = [.. scan.Entries.Where(candidate => candidate.InStore)];
        if (store is null)
        {
            foreach (ConfidentialIndexEntry entry in index)
            {
                Count(entry.Id, entry.Features, registered, confidentialCounts, unknown, diagnostics);
            }
        }
        else
        {
            confidentialFiles = 0;
            foreach (CorpusEntry entry in stored)
            {
                CorpusMeta? meta = ReadSidecar(entry, diagnostics);
                if (meta is null)
                {
                    // Same consequence as an uncountable public entry: a tier that quietly shrank
                    // reports gaps the corpus may not have.
                    countable = false;
                    continue;
                }

                confidentialFiles++;
                Count(meta.Id, meta.Features, registered, confidentialCounts, unknown, diagnostics);
            }
        }

        var rows = new List<FeatureCoverage>();
        foreach ((string id, string _) in registry
            .Where(entry => string.Equals(entry.Milestone, Milestone, StringComparison.Ordinal))
            .OrderBy(entry => entry.Id, StringComparer.Ordinal))
        {
            publicCounts.TryGetValue(id, out int inPublic);
            confidentialCounts.TryGetValue(id, out int inConfidential);
            rows.Add(new FeatureCoverage(id, inPublic, inConfidential));
        }

        foreach (FeatureCoverage row in rows.Where(candidate => !candidate.Satisfied))
        {
            // The count HRN007 names is the public one, because that is the count §1.7's M1 rule
            // judges. A gap reported as the two tiers' total would read as satisfied to anyone
            // holding the confidential container and as a gap to everyone else.
            diagnostics.Add(Hrn.Coverage(row.FeatureId, row.PublicFiles));
        }

        return new Result(
            rows,
            diagnostics,
            publicFiles,
            confidentialFiles,
            index.Count,
            [.. unknown.Order(StringComparer.Ordinal)],
            countable);
    }

    private static void Count(
        string corpusId,
        IReadOnlyList<string> features,
        HashSet<string> registered,
        Dictionary<string, int> counts,
        HashSet<string> unknown,
        List<HarnessDiagnostic> diagnostics)
    {
        // Distinct: §1.7 counts files, not tags, so a sidecar listing one feature twice is one file.
        // `harness validate` is where a duplicated tag is a sidecar problem; here it must not become
        // a second file that does not exist.
        foreach (string tag in features.Distinct(StringComparer.Ordinal))
        {
            if (!registered.Contains(tag))
            {
                unknown.Add(tag);
                diagnostics.Add(Hrn.UnknownTag(tag, corpusId));
                continue;
            }

            counts.TryGetValue(tag, out int seen);
            counts[tag] = seen + 1;
        }
    }

    private static CorpusMeta? ReadSidecar(CorpusEntry entry, List<HarnessDiagnostic> diagnostics)
    {
        if (!File.Exists(entry.SidecarPath))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                CorpusScanner.SidecarFileName + " is missing, so its feature tags cannot be counted"));
            return null;
        }

        string text;
        try
        {
            text = File.ReadAllText(entry.SidecarPath);
        }
        catch (IOException ex)
        {
            diagnostics.Add(Hrn.Sidecar(entry.RelativePath, "cannot be read — " + ex.Message));
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            diagnostics.Add(Hrn.Sidecar(entry.RelativePath, "cannot be read — " + ex.Message));
            return null;
        }

        CorpusMetaReader.Result read = CorpusMetaReader.Read(text);
        if (read.Meta is not null)
        {
            return read.Meta;
        }

        // One line, not the reader's whole list: the five rules and their wording belong to
        // `harness validate`, and a coverage run that reproduced them would be a second place to fix
        // when one of them moves. What coverage owns is the consequence — this file was not counted.
        diagnostics.Add(Hrn.Sidecar(
            entry.RelativePath,
            "does not read, so its feature tags cannot be counted (" + read.Reasons[0]
                + ") — run harness validate"));
        return null;
    }
}
