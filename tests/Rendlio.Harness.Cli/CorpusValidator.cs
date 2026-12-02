using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// <c>harness validate</c> — FS-13 §1.3's five rules, plus §1.4's declared size band, over every
/// entry of a corpus tree.
/// </summary>
/// <remarks>
/// <para><strong>Every violation is reported.</strong> §1.3 says "all violations are errors", so a
/// sidecar with three problems produces three HRN005 lines rather than the first one and a stop. The
/// exception is a sidecar that would not parse: nothing after that can be read, so it produces
/// exactly one and the entry is excluded (§1.3's own consequence for an invalid sidecar).</para>
/// <para><strong>Which code carries which rule.</strong> Rule 3 has a code of its own in FS-13's
/// table — HRN006, "Feature tag {featureId} in {id} not present in spec/features.yaml" — so unknown
/// tags are reported under it. Rules 1, 2, 4 and 5 have none, and HRN005's own "When" column reads
/// "Sidecar validation failure", so they are reported under HRN005 with the failed rule as the
/// reason. No sixth code is invented here: a new HRN is an edit to FS-13's table in the same change,
/// and this file is not the place that decides one is needed.</para>
/// <para><strong>Three things FS-13 does not state</strong> are marked <c>OPEN-9</c>,
/// <c>OPEN-10</c> and <c>OPEN-11</c> in FS-13's Open-decisions table, and implemented here as the
/// documented fallback each row records — a workbook that is absent, a declared <c>sizeClass</c>
/// that disagrees with the bytes, and a <c>permissionRef</c> that resolves outside the repo. All
/// three fail the run under HRN005 rather than passing quietly, because a corpus entry that cannot
/// be measured is not an entry that measured clean.</para>
/// </remarks>
internal static class CorpusValidator
{
    /// <summary>
    /// FS-13 §1.3 rule 5's approved redistribution list. Pinned against the FS by
    /// <c>Rendlio.Harness.Cli.Tests</c>: the same list is quoted in ADR-009 and asserted against
    /// FS-13 there, so a revision has to move every copy at once.
    /// </summary>
    internal static readonly string[] ApprovedRedistributionLicences =
        ["CC0-1.0", "CC-BY-4.0", "MIT", "Apache-2.0"];

    /// <summary>How many digits follow the tier prefix in an id (FS-13 §1.3: <c>^(PUB|CNF)-\d{4}$</c>).</summary>
    private const int IdDigits = 4;

    /// <summary>What one <c>validate</c> run concluded.</summary>
    /// <param name="Diagnostics">
    /// Every HRN occurrence, in entry order then rule order. Empty means the corpus is sound.
    /// </param>
    /// <param name="Entries">How many entry directories the tree held.</param>
    /// <param name="Accepted">How many of them came through every rule clean.</param>
    internal sealed record Result(
        IReadOnlyList<HarnessDiagnostic> Diagnostics,
        int Entries,
        int Accepted);

    /// <summary>Validates one scan of one or both roots.</summary>
    /// <param name="scan">
    /// Every entry of the tree(s) under review. Taken rather than walked here, so a caller that has
    /// already scanned validates the corpus it described and not a second reading of it.
    /// </param>
    /// <param name="repoRoot">
    /// Absolute repo root. Rule 4 resolves a public <c>permissionRef</c> against it and requires the
    /// result to stay under it: FS-13 §1.5 scans written permissions into <c>legal/permissions/</c>,
    /// which is a repo-root tree in the FS's vocabulary, and §1.3's example writes the reference in
    /// that form.
    /// </param>
    /// <param name="policy">
    /// What FS-13 §1.6 permits this run. Rule 4's confidential arm resolves a
    /// <c>kind: confidential</c> sidecar's <c>permissionRef</c> against the store's legal tree when
    /// there is one, and asks only for presence when there is not — which is what §1.3 rule 4 has
    /// always said, and all it could ask for while no confidential legal store existed.
    /// </param>
    /// <param name="registeredFeatureIds">Every id in <c>spec/features.yaml</c> (rule 3).</param>
    /// <returns>The verdict.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Validate(
        CorpusScanner.Result scan,
        string repoRoot,
        IsolationPolicy policy,
        IReadOnlySet<string> registeredFeatureIds)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(registeredFeatureIds);

        var diagnostics = new List<HarnessDiagnostic>();

        // The tree's own shape first, then each entry's contents. A file one level too high is a
        // corpus file nothing measures and nothing reports missing, so it is named under the same
        // code the entries use — §1.2 gives a tier `<id>/` directories and nothing else, and no
        // seventeenth HRN is invented for a case FS-13's table already covers as a layout failure.
        foreach (string stray in scan.StrayFiles)
        {
            diagnostics.Add(Hrn.Sidecar(
                stray,
                "§1.2 lays a tier out as <id>/ directories, so this file is in no entry and nothing"
                    + " measures it"));
        }

        // Rule 1's uniqueness half spans both tiers, so it needs the ids already seen. Keyed on the
        // id as the sidecar declares it, so two entries claiming one id collide even when their
        // directories differ.
        var claimed = new Dictionary<string, string>(StringComparer.Ordinal);
        int accepted = 0;

        foreach (CorpusEntry entry in scan.Entries)
        {
            int before = diagnostics.Count;
            ValidateEntry(entry, repoRoot, policy, registeredFeatureIds, claimed, diagnostics);
            if (diagnostics.Count == before)
            {
                accepted++;
            }
        }

        return new Result(diagnostics, scan.Entries.Count, accepted);
    }

    private static void ValidateEntry(
        CorpusEntry entry,
        string repoRoot,
        IsolationPolicy policy,
        IReadOnlySet<string> registeredFeatureIds,
        Dictionary<string, string> claimed,
        List<HarnessDiagnostic> diagnostics)
    {
        if (!File.Exists(entry.SidecarPath))
        {
            diagnostics.Add(Hrn.Sidecar(entry.RelativePath, CorpusScanner.SidecarFileName + " is missing"));
            return;
        }

        string text;
        try
        {
            text = File.ReadAllText(entry.SidecarPath);
        }
        catch (IOException ex)
        {
            diagnostics.Add(Hrn.Sidecar(entry.RelativePath, "cannot be read — " + ex.Message));
            return;
        }
        catch (UnauthorizedAccessException ex)
        {
            diagnostics.Add(Hrn.Sidecar(entry.RelativePath, "cannot be read — " + ex.Message));
            return;
        }

        CorpusMetaReader.Result read = CorpusMetaReader.Read(text);
        if (read.Meta is null)
        {
            foreach (string reason in read.Reasons)
            {
                diagnostics.Add(Hrn.Sidecar(entry.RelativePath, reason));
            }

            return;
        }

        CorpusMeta meta = read.Meta;

        RuleOneIdentity(entry, meta, claimed, diagnostics);
        RuleTwoWorkbookHash(entry, meta, diagnostics);
        RuleThreeFeatureTags(meta, registeredFeatureIds, diagnostics);
        RulesFourAndFivePermission(entry, meta, repoRoot, policy, diagnostics);
    }

    /// <summary>Rule 1 — the id's shape, its tier, its directory, and its uniqueness.</summary>
    private static void RuleOneIdentity(
        CorpusEntry entry,
        CorpusMeta meta,
        Dictionary<string, string> claimed,
        List<HarnessDiagnostic> diagnostics)
    {
        if (!IsWellFormedId(meta.Id))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 1: id '" + meta.Id + "' does not match ^(PUB|CNF)-\\d{4}$"));
        }
        else if (!meta.Id.StartsWith(entry.RequiredIdPrefix, StringComparison.Ordinal))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 1: id '" + meta.Id + "' does not carry the '" + entry.RequiredIdPrefix
                    + "' prefix of the " + Tier(entry.Tier) + " tier"));
        }

        // FS-13 §1.1 makes the blob prefix the file's id, so the directory name is not an
        // independent fact about the entry — it IS the id, and a sidecar that disagrees means one of
        // the two is about a different file.
        if (!string.Equals(meta.Id, entry.DirectoryName, StringComparison.Ordinal))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 1: id '" + meta.Id + "' does not match its directory '" + entry.DirectoryName
                    + "' (§1.1: the blob prefix is the id)"));
        }

        if (claimed.TryGetValue(meta.Id, out string? earlier))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 1: id '" + meta.Id + "' is already claimed by " + earlier
                    + " — ids are unique across both tiers"));
        }
        else
        {
            claimed[meta.Id] = entry.RelativePath;
        }
    }

    /// <summary>Rule 2 — the recorded hash against the workbook bytes; §1.4 against its length.</summary>
    private static void RuleTwoWorkbookHash(
        CorpusEntry entry,
        CorpusMeta meta,
        List<HarnessDiagnostic> diagnostics)
    {
        if (!IsSha256Hex(meta.Sha256))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 2: sha256 '" + meta.Sha256 + "' is not 64 hexadecimal characters"));
            return;
        }

        WorkbookLocation location = entry.LocateWorkbook();
        if (location.Ambiguous)
        {
            // §1.2 gives an entry one workbook and §1.3 gives it one sha256 and one sizeClass. With
            // both spellings present neither field says which bytes it describes, and a run that
            // picked one would score a file nobody chose.
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 2: the entry holds both " + CorpusScanner.WorkbookFileNameList
                    + ", so sha256 and sizeClass do not say which bytes they describe (FS-13 §1.2)"));
            return;
        }

        if (location.Path is null)
        {
            // FS-13 OPEN-9's documented fallback. §1.3 states the consequence of a sidecar without a
            // workbook nowhere, and rule 2 cannot be evaluated at all without the bytes, so the
            // sidecar is not valid FOR THIS ENTRY and the run fails. Reported rather than skipped:
            // a corpus that quietly shrinks is the failure mode §1.3 exists to prevent.
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 2: neither " + CorpusScanner.WorkbookFileNameList
                    + " is there, so the recorded sha256 cannot be verified (FS-13 OPEN-9)"));
            return;
        }

        var workbook = new FileInfo(location.Path);
        string actual;
        try
        {
            using FileStream stream = workbook.OpenRead();
            actual = Convert.ToHexStringLower(SHA256.HashData(stream));
        }
        catch (IOException ex)
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 2: " + location.Name + " cannot be read — " + ex.Message));
            return;
        }
        catch (UnauthorizedAccessException ex)
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 2: " + location.Name + " cannot be read — " + ex.Message));
            return;
        }

        // Case-insensitive: FS-13 writes the example hash in lower case but states no canonical
        // case, and inventing one here would fail a sidecar that records the right bytes.
        if (!string.Equals(actual, meta.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 2: sha256 records " + meta.Sha256 + " but "
                    + location.Name + " hashes to " + actual));
        }

        SizeClass measured = SizeClasses.Classify(workbook.Length);
        if (measured != meta.SizeClass)
        {
            // FS-13 OPEN-10's documented fallback. §1.4 defines the bands; §1.3's rule list does not
            // say who checks the declaration against them. Left unchecked the field is decoration,
            // and it is the field the run budget is planned from.
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "§1.4: sizeClass declares " + meta.SizeClass + " but "
                    + location.Name + " is "
                    + workbook.Length.ToString(CultureInfo.InvariantCulture) + " bytes, which is "
                    + measured + " (FS-13 OPEN-10)"));
        }
    }

    /// <summary>Rule 3 — every feature tag is in the registry, else HRN006.</summary>
    private static void RuleThreeFeatureTags(
        CorpusMeta meta,
        IReadOnlySet<string> registeredFeatureIds,
        List<HarnessDiagnostic> diagnostics)
    {
        foreach (string tag in meta.Features)
        {
            if (!registeredFeatureIds.Contains(tag))
            {
                diagnostics.Add(Hrn.UnknownTag(tag, meta.Id));
            }
        }
    }

    /// <summary>
    /// Rule 4's confidential arm, on the one machine that can evaluate it: the reference resolves
    /// inside the store's own legal tree, or it names nothing.
    /// </summary>
    /// <param name="entry">The entry under review.</param>
    /// <param name="permissionRef">The reference the sidecar declares.</param>
    /// <param name="store">The registered store.</param>
    /// <param name="diagnostics">Where a breach is recorded.</param>
    /// <remarks>
    /// Containment is asserted against <c>&lt;store&gt;/legal/</c> for exactly <c>OPEN-11</c>'s
    /// reason on the public side: resolved by <see cref="Path.Combine(string, string)"/> alone a
    /// rooted reference is satisfied by any file on the machine, and the evidence the confidential
    /// legal store exists to hold would never have to be in it.
    /// </remarks>
    private static void RuleFourConfidentialEvidence(
        CorpusEntry entry,
        string permissionRef,
        ConfidentialStore store,
        List<HarnessDiagnostic> diagnostics)
    {
        if (!RepoLocator.TryResolveInside(store.Legal, permissionRef, out string? evidence))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 4: source.permissionRef '" + permissionRef + "' does not resolve inside the"
                    + " confidential legal store, so the evidence it names is not in the one place"
                    + " FS-13 §1.3 rule 4 requires it to be"));
            return;
        }

        if (!File.Exists(evidence))
        {
            diagnostics.Add(Hrn.Sidecar(
                entry.RelativePath,
                "rule 4: source.permissionRef '" + permissionRef + "' names no document in the"
                    + " confidential legal store"));
        }
    }

    /// <summary>Rules 4 and 5 — the permission evidence each <c>source.kind</c> requires.</summary>
    private static void RulesFourAndFivePermission(
        CorpusEntry entry,
        CorpusMeta meta,
        string repoRoot,
        IsolationPolicy policy,
        List<HarnessDiagnostic> diagnostics)
    {
        switch (meta.Source.Kind)
        {
            case SourceKind.Contributed:
                if (meta.Source.PermissionRef is not { } contributedRef)
                {
                    diagnostics.Add(Hrn.Sidecar(
                        entry.RelativePath,
                        "rule 4: source.kind is contributed, which requires source.permissionRef"));
                    break;
                }

                // Repo-relative, per §1.5's `legal/permissions/`. The tree does not exist in this
                // repo yet and no contributed file does either; when the first one arrives, this is
                // the check that requires its evidence to arrive with it.
                //
                // FS-13 OPEN-11's documented fallback. Containment is asserted rather than assumed:
                // resolved by Path.Combine alone, a rooted or `..`-climbing reference is satisfied by
                // any file on the machine running the gate, and the evidence §1.5 step 1 exists to
                // collect never has to be committed at all.
                if (!RepoLocator.TryResolveInside(repoRoot, contributedRef, out string? evidence))
                {
                    diagnostics.Add(Hrn.Sidecar(
                        entry.RelativePath,
                        "rule 4: source.permissionRef '" + contributedRef
                            + "' is not a repo-relative path inside the repo, so the evidence it"
                            + " names is not committed (FS-13 OPEN-11)"));
                }
                else if (!File.Exists(evidence))
                {
                    diagnostics.Add(Hrn.Sidecar(
                        entry.RelativePath,
                        "rule 4: source.permissionRef '" + contributedRef
                            + "' names no file under the repo root"));
                }

                break;

            case SourceKind.Confidential:
                // §1.3 rule 4 asks for a different check on this half: the document is "present in
                // the confidential legal store". Off the registered machine that store is not
                // reachable, so presence of the reference is all `validate` can assert and asserting
                // more would be a check that passes by pretending. ON the registered machine the
                // store IS reachable — <store>/legal/ is the confidential legal store — so the
                // reference is resolved there and the rule means what it says.
                //
                // Gated on `entry.InStore` and not merely on there being a store, which is the one
                // predicate every consumer of this branch applies: confidential, and not in the
                // store. An entry sitting in a git CHECKOUT is never the confidential tier on any
                // machine (§1.2's amendment), so resolving its evidence inside <store>/legal/ would
                // make the verdict on a checkout depend on a tree it has no relationship to — it
                // could pass because some store entry's grant happens to be filed there — and, when
                // it failed, the diagnostic would tell an operator to put evidence for a checkout
                // entry into the store, which is advice to keep the file where it may not be. Off
                // the store the entry falls through to the presence-only check, which is all rule 4
                // could ask before RE-1274 and all it can ask of a tree this run may not read
                // evidence for.
                if (meta.Source.PermissionRef is not { } confidentialRef)
                {
                    diagnostics.Add(Hrn.Sidecar(
                        entry.RelativePath,
                        "rule 4: source.kind is confidential, which requires source.permissionRef"
                            + " naming the document in the confidential legal store"));
                }
                else if (entry.InStore && policy.Store is { } store)
                {
                    RuleFourConfidentialEvidence(entry, confidentialRef, store, diagnostics);
                }

                break;

            case SourceKind.PublicLicence:
                if (meta.Source.Url is null)
                {
                    diagnostics.Add(Hrn.Sidecar(
                        entry.RelativePath,
                        "rule 5: source.kind is public-licence, which requires source.url"));
                }

                if (meta.Source.Licence is not { } licence)
                {
                    diagnostics.Add(Hrn.Sidecar(
                        entry.RelativePath,
                        "rule 5: source.kind is public-licence, which requires an SPDX source.licence"
                            + " from " + string.Join(", ", ApprovedRedistributionLicences)));
                }
                else if (!ApprovedRedistributionLicences.Contains(licence, StringComparer.Ordinal))
                {
                    diagnostics.Add(Hrn.Sidecar(
                        entry.RelativePath,
                        "rule 5: source.licence '" + licence + "' is not on the approved"
                            + " redistribution list (" + string.Join(", ", ApprovedRedistributionLicences)
                            + ")"));
                }

                break;

            case SourceKind.Synthetic:
            default:
                // Authored by us: §1.5's permission evidence has nothing to prove.
                break;
        }
    }

    /// <summary>Whether an id matches <c>^(PUB|CNF)-\d{4}$</c>.</summary>
    /// <param name="id">The candidate.</param>
    /// <returns><see langword="true"/> when the shape holds.</returns>
    /// <remarks>
    /// Hand-checked rather than a <c>Regex</c>: the shape is four characters and four digits, and
    /// <c>tests/Rendlio.Cli.Tests/RegexMatchTimeoutPolicyTests</c> is a standing reminder that a
    /// regex in this tree is a decision with a policy attached to it.
    /// </remarks>
    internal static bool IsWellFormedId(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        if (id.Length != 4 + IdDigits)
        {
            return false;
        }

        if (!id.StartsWith("PUB-", StringComparison.Ordinal) && !id.StartsWith("CNF-", StringComparison.Ordinal))
        {
            return false;
        }

        for (int index = 4; index < id.Length; index++)
        {
            if (!char.IsAsciiDigit(id[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether a recorded hash is 64 hexadecimal characters.</summary>
    /// <param name="value">The recorded <c>sha256</c>.</param>
    /// <returns><see langword="true"/> when it could be a SHA-256 in hex.</returns>
    internal static bool IsSha256Hex(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length != 64)
        {
            return false;
        }

        foreach (char character in value)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    private static string Tier(CorpusTier tier) =>
        tier == CorpusTier.Public ? CorpusScanner.PublicTierDirectory : CorpusScanner.ConfidentialTierDirectory;
}
