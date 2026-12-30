using System.IO.Enumeration;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// The gate itself: pure, side-effect-free evaluation of one dependency graph against one
/// policy. Everything that touches the filesystem lives in <see cref="RepoScanner"/>, which is
/// what lets <see cref="SelfTest"/> run the *same* evaluator over deliberately broken graphs and
/// prove the gate actually rejects them.
/// </summary>
internal static class PolicyEvaluator
{
    /// <summary>Evaluates the policy.</summary>
    /// <param name="policy">The parsed policy.</param>
    /// <param name="graph">Resolved packages plus pins.</param>
    /// <param name="observed">Nuspec licences read from the local cache, keyed by <c>id/version</c>.</param>
    /// <param name="requireNuspec">
    /// When true, a resolved package with no cache entry is DEP013 — the flag CI passes so a
    /// vacuous cross-check cannot pass for a real one.
    /// </param>
    /// <param name="vendored">
    /// What <see cref="VendoredAssetScanner"/> observed about the vendored non-NuGet components.
    /// <see cref="VendoredInventory.Empty"/> makes the vendored rules vacuous, which is right for a
    /// synthetic graph and wrong for a real run — <see cref="Program"/> always passes a real scan.
    /// </param>
    /// <param name="native">
    /// What <see cref="NativeComponentScanner"/> observed about the native crate trees.
    /// <see cref="NativeInventory.Empty"/> makes the native rules vacuous, on the same terms.
    /// </param>
    internal static IReadOnlyList<Finding> Evaluate(
        DependencyPolicy policy,
        DependencyGraph graph,
        IReadOnlyDictionary<string, NuspecLicence> observed,
        bool requireNuspec,
        VendoredInventory vendored,
        NativeInventory native)
    {
        var findings = new List<Finding>();

        CheckAllowedLicences(policy, findings);
        CheckCiOnlyTools(policy, graph, findings);
        CheckResolvedPackages(policy, graph, observed, requireNuspec, findings);
        CheckRestrictions(policy, graph, findings);
        CheckPins(policy, graph, findings);
        CheckStaleEntries(policy, graph, findings);
        CheckVendoredAssets(policy, vendored, findings);
        CheckNativeComponents(policy, native, findings);
        CheckPackagedLicences(policy, findings);
        CheckPackagedNatives(policy, native, findings);

        return [.. findings.Order(FindingComparer.Instance)];
    }

    /// <summary>Distinct (id, version) pairs, each attributed to the ordinally-first lock file using it.</summary>
    internal static IReadOnlyList<PackageUse> DistinctPackages(DependencyGraph graph) =>
        [.. graph.Uses
            .GroupBy(static use => use.CacheKey, StringComparer.Ordinal)
            .Select(static group => group.OrderBy(static use => use.LockFile, StringComparer.Ordinal).First())
            .OrderBy(static use => use.Id, StringComparer.Ordinal)
            .ThenBy(static use => use.Version, StringComparer.Ordinal)];

    /// <summary>Number of distinct projects contributing to the graph.</summary>
    internal static int ProjectCount(DependencyGraph graph) =>
        graph.Uses.Select(static use => use.ProjectDirectory).Distinct(StringComparer.Ordinal).Count();

    /// <summary>
    /// The rules over the two sections the SBOM merge writes from, on their own.
    /// <see cref="SbomMerge"/> runs them before it writes, so the SBOM step cannot emit a bill of
    /// materials that <c>check</c> would reject — a component the gate calls undeclared,
    /// undescribed or wrongly licensed is reported rather than quietly left out of the artifact a
    /// consumer audits.
    /// </summary>
    internal static IReadOnlyList<Finding> EvaluateMergeable(
        DependencyPolicy policy,
        VendoredInventory vendored,
        NativeInventory native)
    {
        var findings = new List<Finding>();
        CheckVendoredAssets(policy, vendored, findings);
        CheckNativeComponents(policy, native, findings);
        CheckPackagedLicences(policy, findings);
        return [.. findings.Order(FindingComparer.Instance)];
    }

    private static void CheckAllowedLicences(DependencyPolicy policy, List<Finding> findings)
    {
        // The allowed list is data, so it is also attack surface: widening it to a copyleft
        // licence would silently unblock every later check. Police the policy with itself.
        foreach (string licence in policy.AllowedLicences)
        {
            if (FirstMatch(policy.BannedLicencePatterns, licence) is { } pattern)
            {
                findings.Add(Finding.At(
                    Message.PolicyRelativePath,
                    Message.Dep005AllowList(licence, pattern)));
            }
        }
    }

    private static void CheckCiOnlyTools(DependencyPolicy policy, DependencyGraph graph, List<Finding> findings)
    {
        foreach (CiOnlyTool tool in policy.CiOnlyTools)
        {
            foreach (PolicyPackage entry in policy.Packages.Where(entry => Matches(tool.Patterns, entry.Id)))
            {
                findings.Add(Finding.At(
                    Message.PolicyRelativePath,
                    Message.Dep009PolicyEntry(tool.Id, entry.Id)));
            }

            var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PackageUse use in graph.Uses.Where(use => Matches(tool.Patterns, use.Id)))
            {
                if (reported.Add($"{use.Id}|{use.ProjectDirectory}"))
                {
                    findings.Add(Finding.At(
                        use.LockFile,
                        Message.Dep009(use.LockFile, tool.Id, use.Id, use.ProjectDirectory, use.IsSrcProject)));
                }
            }
        }
    }

    private static void CheckResolvedPackages(
        DependencyPolicy policy,
        DependencyGraph graph,
        IReadOnlyDictionary<string, NuspecLicence> observed,
        bool requireNuspec,
        List<Finding> findings)
    {
        foreach (PackageUse use in DistinctPackages(graph))
        {
            if (IsCiOnly(policy, use.Id))
            {
                // Already reported as DEP009 for every project that pulls it; a CI-only tool has
                // no `packages` entry by design, so the licence checks below do not apply.
                continue;
            }

            if (FirstMatch(policy.BannedPackagePatterns, use.Id) is { } banned)
            {
                findings.Add(Finding.At(use.LockFile, Message.Dep006(use.LockFile, use.Id, banned)));
            }

            PolicyPackage? entry = policy.Find(use.Id);
            if (entry is null)
            {
                findings.Add(Finding.At(use.LockFile, Message.Dep003(use.LockFile, use.Id, Version(use.Version))));
                continue;
            }

            CheckRecordedLicence(policy, entry, use.LockFile, use.Id, use.Version, findings);
            CrossCheckNuspec(use, entry, observed, requireNuspec, findings);
        }
    }

    /// <summary>
    /// The FS-00 §5 licence rules for one recorded entry: banned family first (so the message says
    /// *why*), then the allow list. Shared by the resolved-graph and the pin paths — when only the
    /// resolved path ran these, a pin carrying a GPL attestation passed the gate, which is exactly
    /// what this tool exists to stop.
    /// </summary>
    private static void CheckRecordedLicence(
        DependencyPolicy policy,
        PolicyPackage entry,
        string file,
        string id,
        string version,
        List<Finding> findings)
    {
        if (FirstMatch(policy.BannedLicencePatterns, entry.Licence) is { } banned)
        {
            findings.Add(Finding.At(
                file,
                Message.Dep005Package(file, id, Version(version), entry.Licence, banned)));
        }
        else if (!policy.AllowedLicences.Contains(entry.Licence, StringComparer.Ordinal))
        {
            findings.Add(Finding.At(
                file,
                Message.Dep004(file, id, Version(version), entry.Licence, policy.AllowedLicenceList)));
        }
    }

    private static void CrossCheckNuspec(
        PackageUse use,
        PolicyPackage entry,
        IReadOnlyDictionary<string, NuspecLicence> observed,
        bool requireNuspec,
        List<Finding> findings)
    {
        if (!observed.TryGetValue(use.CacheKey, out NuspecLicence? licence))
        {
            if (requireNuspec)
            {
                findings.Add(Finding.At(use.LockFile, Message.Dep013(use.LockFile, use.Id, Version(use.Version))));
            }

            return;
        }

        if (licence.DeclaresNothing)
        {
            findings.Add(Finding.At(use.LockFile, Message.Dep012(use.LockFile, use.Id, Version(use.Version))));
            return;
        }

        if (licence.Expression is { } expression && !licence.Permits(entry.Licence))
        {
            findings.Add(Finding.At(
                use.LockFile,
                Message.Dep011(use.LockFile, use.Id, Version(use.Version), entry.Licence, expression)));
        }
    }

    private static void CheckRestrictions(DependencyPolicy policy, DependencyGraph graph, List<Finding> findings)
    {
        var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (PackageUse use in graph.Uses.OrderBy(static use => use.LockFile, StringComparer.Ordinal))
        {
            PolicyPackage? entry = policy.Find(use.Id);
            if (entry is null || !reported.Add($"{use.Id}|{use.ProjectDirectory}"))
            {
                continue;
            }

            switch (entry.Restriction)
            {
                case Restriction.NotInSrc when use.IsSrcProject:
                    findings.Add(Finding.At(
                        use.LockFile,
                        Message.Dep007(use.LockFile, use.Id, Version(use.Version), use.ProjectDirectory)));
                    break;

                case Restriction.ProjectsOnly
                    when !entry.Projects.Contains(use.ProjectDirectory, StringComparer.Ordinal):
                    findings.Add(Finding.At(
                        use.LockFile,
                        Message.Dep008(
                            use.LockFile,
                            use.Id,
                            Version(use.Version),
                            use.ProjectDirectory,
                            string.Join(", ", entry.Projects))));
                    break;

                default:
                    break;
            }
        }
    }

    /// <summary>
    /// The pins in <c>Directory.Packages.props</c>. This is the surface
    /// <see cref="CheckResolvedPackages"/> cannot see — a pin nothing references yet appears in no
    /// lock file, and is the last moment a reviewer can say no. A pin that IS also resolved is
    /// skipped here: the resolved path already covers it with richer evidence (which project's
    /// graph, plus the nuspec cross-check), so reporting it twice would only add noise.
    /// </summary>
    private static void CheckPins(DependencyPolicy policy, DependencyGraph graph, List<Finding> findings)
    {
        var resolved = new HashSet<string>(
            graph.Uses.Select(static use => use.Id),
            StringComparer.OrdinalIgnoreCase);

        foreach (PinnedPackage pin in graph.Pins.OrderBy(static pin => pin.Id, StringComparer.Ordinal))
        {
            if (IsCiOnly(policy, pin.Id) || resolved.Contains(pin.Id))
            {
                continue;
            }

            if (FirstMatch(policy.BannedPackagePatterns, pin.Id) is { } banned)
            {
                findings.Add(Finding.At(
                    Message.PinsRelativePath,
                    Message.Dep006(Message.PinsRelativePath, pin.Id, banned)));
            }

            PolicyPackage? entry = policy.Find(pin.Id);
            if (entry is null)
            {
                findings.Add(Finding.At(
                    Message.PinsRelativePath,
                    Message.Dep003Pinned(pin.Id, Version(pin.Version))));
                continue;
            }

            CheckRecordedLicence(policy, entry, Message.PinsRelativePath, pin.Id, pin.Version, findings);
        }
    }

    private static void CheckStaleEntries(DependencyPolicy policy, DependencyGraph graph, List<Finding> findings)
    {
        var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (PackageUse use in graph.Uses)
        {
            live.Add(use.Id);
        }

        foreach (PinnedPackage pin in graph.Pins)
        {
            live.Add(pin.Id);
        }

        foreach (PolicyPackage entry in policy.Packages.Where(entry => !live.Contains(entry.Id)))
        {
            findings.Add(Finding.At(Message.PolicyRelativePath, Message.Dep010(entry.Id)));
        }
    }

    /// <summary>
    /// The vendored non-NuGet components (<c>docs/DEVELOPMENT.md</c> §5). Four rules, and the
    /// fourth is the one that keeps the other three alive:
    /// <list type="number">
    /// <item>the declared licence passes the same FS-00 §5 rules a package's does (DEP005/DEP004);</item>
    /// <item>the declared licence agrees with the manifest row the SBOM will carry (DEP011);</item>
    /// <item>every declared path is in the tree and every manifest row is declared (DEP014/DEP016);</item>
    /// <item>every vendorable binary under <c>src/</c> is declared by SOME entry (DEP015).</item>
    /// </list>
    /// Without the last one the section is a place to write things down, which rots in one commit;
    /// with it, vendoring a font — or a colour profile, or anything else
    /// <see cref="VendoredAssetScanner.VendorableExtensions"/> covers — without declaring it is a
    /// red build.
    /// </summary>
    private static void CheckVendoredAssets(
        DependencyPolicy policy,
        VendoredInventory vendored,
        List<Finding> findings)
    {
        var present = new HashSet<string>(vendored.Files, StringComparer.Ordinal);
        var declared = new HashSet<string>(StringComparer.Ordinal);

        foreach (VendoredAsset asset in policy.VendoredAssets.OrderBy(static asset => asset.Id, StringComparer.Ordinal))
        {
            if (FirstMatch(policy.BannedLicencePatterns, asset.Licence) is { } banned)
            {
                findings.Add(Finding.At(
                    Message.PolicyRelativePath,
                    Message.Dep005Vendored(asset.Id, asset.Licence, banned)));
            }
            else if (!policy.AllowedLicences.Contains(asset.Licence, StringComparer.Ordinal))
            {
                findings.Add(Finding.At(
                    Message.PolicyRelativePath,
                    Message.Dep004Vendored(asset.Id, asset.Licence, policy.AllowedLicenceList)));
            }

            var rows = new Dictionary<string, VendoredFile>(StringComparer.Ordinal);
            foreach (VendoredFile row in vendored.ManifestRows.Where(row => Describes(asset, row)))
            {
                rows[row.Path] = row;
            }

            foreach (string path in asset.Paths.Order(StringComparer.Ordinal))
            {
                declared.Add(path);

                if (!present.Contains(path))
                {
                    findings.Add(Finding.At(Message.PolicyRelativePath, Message.Dep014(asset.Id, path)));
                }

                if (!rows.TryGetValue(path, out VendoredFile? row))
                {
                    findings.Add(Finding.At(
                        Message.PolicyRelativePath,
                        Message.Dep016NoRow(asset.Id, path, asset.Manifest)));
                    continue;
                }

                if (!string.Equals(row.Licence, asset.Licence, StringComparison.Ordinal))
                {
                    findings.Add(Finding.At(
                        asset.Manifest,
                        Message.Dep011Vendored(asset.Manifest, asset.Id, path, asset.Licence, row.Licence)));
                }
            }

            foreach (string path in rows.Keys
                .Where(path => !asset.Paths.Contains(path, StringComparer.Ordinal))
                .Order(StringComparer.Ordinal))
            {
                findings.Add(Finding.At(
                    asset.Manifest,
                    Message.Dep016NoPath(asset.Manifest, asset.Id, path)));
            }
        }

        // A row no entry claims at all — a component the policy has never heard of, or one whose
        // entry names a different manifest. The loop above cannot see it, and SbomMerge builds
        // components from policy × rows, so it would be dropped from the BOM in silence.
        foreach (VendoredFile row in vendored.ManifestRows
            .Where(row => !policy.VendoredAssets.Any(asset => Describes(asset, row)))
            .OrderBy(static row => row.Manifest, StringComparer.Ordinal)
            .ThenBy(static row => row.Path, StringComparer.Ordinal))
        {
            findings.Add(Finding.At(row.Manifest, Message.Dep016NoPath(row.Manifest, row.Component, row.Path)));
        }

        string extensions = string.Join(" / ", VendoredAssetScanner.VendorableExtensions);
        foreach (string binary in vendored.VendorableBinaries
            .Where(binary => !declared.Contains(binary))
            .Order(StringComparer.Ordinal))
        {
            findings.Add(Finding.At(binary, Message.Dep015(binary, extensions)));
        }
    }

    /// <summary>
    /// The native components and their crate trees (FS-11 §5, FS-12 §15.1). The same four-rule
    /// shape the vendored section has, over the inputs Cargo owns:
    /// <list type="number">
    /// <item>the component's own licence, and every crate's, passes the FS-00 §5 rules
    /// (DEP005/DEP004) — a crate is as capable of arriving under a licence off the list as a package
    /// is, and the default-feature tree of the very engine ADR-019 chose reaches one
    /// (<c>zlib-rs</c>, licence <c>Zlib</c>) by two routes at once;</item>
    /// <item>the committed <c>Cargo.lock</c> and the attestation describe the same crates, in both
    /// directions (DEP003/DEP010) — fail-closed, exactly as the NuGet half is;</item>
    /// <item>the attested licence agrees with what the crate declares about itself, read from the
    /// committed snapshot (DEP011/DEP012), and every locked crate has a row there to be read
    /// (DEP018);</item>
    /// <item>every <c>Cargo.lock</c> the sweep reaches is named by SOME entry (DEP017) — the whole
    /// tree.</item>
    /// </list>
    /// The fourth is what kept the other three alive while the register was empty: with no crate
    /// tree in the repo rules 1–3 were vacuous, and the commit that first added one turned them on
    /// whether or not it remembered to declare the component. It did declare it — <c>d9d93c1ad</c>
    /// brought <c>native/rendlio-recalc-shim</c> and its <c>nativeComponents</c> entry together —
    /// so all four are live over one component today, and the fourth still speaks for the next
    /// crate tree to arrive.
    /// <para>
    /// A <c>Cargo.lock</c> records the RESOLVE graph, which is a superset of what links on any one
    /// target: ADR-019 §The transitive crate tree measures the four linked trees separately and
    /// names the crate (<c>r-efi</c>) that is in the resolve graph and in none of them. Attesting
    /// the superset is the conservative direction and the one a committed file can support —
    /// modelling <c>cargo tree -e normal --target …</c> per RID is not something a lock file
    /// answers.
    /// </para>
    /// </summary>
    private static void CheckNativeComponents(
        DependencyPolicy policy,
        NativeInventory native,
        List<Finding> findings)
    {
        var named = new HashSet<string>(StringComparer.Ordinal);

        foreach (NativeComponent component in policy.NativeComponents
            .OrderBy(static component => component.Id, StringComparer.Ordinal))
        {
            named.Add(component.CargoLock);
            CheckNativeLicence(policy, component, findings);

            var locked = new Dictionary<string, LockedCrate>(StringComparer.Ordinal);
            foreach (LockedCrate crate in native.LockedCrates.Where(crate => Resolves(component, crate)))
            {
                locked[crate.Key] = crate;
            }

            var rows = new Dictionary<string, CrateLicenceRow>(StringComparer.Ordinal);
            foreach (CrateLicenceRow row in native.LicenceRows.Where(row => Describes(component, row)))
            {
                rows[row.Key] = row;
            }

            var attested = new HashSet<string>(
                component.Crates.Select(static crate => crate.Key),
                StringComparer.Ordinal);

            foreach (CrateAttestation crate in component.Crates.OrderBy(static crate => crate.Key, StringComparer.Ordinal))
            {
                CheckCrateLicence(policy, component, crate, findings);

                if (!locked.ContainsKey(crate.Key))
                {
                    findings.Add(Finding.At(
                        Message.PolicyRelativePath,
                        Message.Dep010Crate(component.Id, crate.Name, crate.Version, component.CargoLock)));
                }

                // No row is not reported here. A crate the lock resolves and the snapshot omits is
                // DEP018 below, and a crate the lock does not resolve at all is the DEP010 just
                // above — saying it a second time from this side would make one fact two findings.
                if (!rows.TryGetValue(crate.Key, out CrateLicenceRow? row))
                {
                    continue;
                }

                if (row.DeclaresNothing)
                {
                    findings.Add(Finding.At(
                        row.Snapshot,
                        Message.Dep012Crate(row.Snapshot, component.Id, crate.Name, crate.Version)));
                }
                else if (!row.Permits(crate.Licence))
                {
                    findings.Add(Finding.At(
                        row.Snapshot,
                        Message.Dep011Crate(
                            row.Snapshot,
                            component.Id,
                            crate.Name,
                            crate.Version,
                            crate.Licence,
                            row.Expression!)));
                }
            }

            foreach (LockedCrate crate in locked.Values
                .OrderBy(static crate => crate.Key, StringComparer.Ordinal))
            {
                if (!attested.Contains(crate.Key))
                {
                    findings.Add(Finding.At(
                        crate.LockFile,
                        Message.Dep003Crate(crate.LockFile, component.Id, crate.Name, crate.Version)));
                }

                if (!rows.ContainsKey(crate.Key))
                {
                    findings.Add(Finding.At(
                        crate.LockFile,
                        Message.Dep018NoRow(
                            crate.LockFile,
                            component.Id,
                            crate.Name,
                            crate.Version,
                            component.CrateLicences)));
                }
            }

            foreach (CrateLicenceRow row in rows.Values
                .Where(row => !locked.ContainsKey(row.Key))
                .OrderBy(static row => row.Key, StringComparer.Ordinal))
            {
                findings.Add(Finding.At(
                    row.Snapshot,
                    Message.Dep018NoCrate(
                        row.Snapshot,
                        component.Id,
                        row.Name,
                        row.Version,
                        component.CargoLock)));
            }
        }

        foreach (string lockFile in native.CargoLockFiles
            .Where(lockFile => !named.Contains(lockFile))
            .Order(StringComparer.Ordinal))
        {
            findings.Add(Finding.At(lockFile, Message.Dep017(lockFile)));
        }
    }

    /// <summary>
    /// A native component's own recorded licence — the option Rendlio takes out of the pinned
    /// upstream's disjunction. Banned family first so the message says why, then the allow list:
    /// the same order, and the same reason, as <see cref="CheckRecordedLicence"/>.
    /// </summary>
    private static void CheckNativeLicence(
        DependencyPolicy policy,
        NativeComponent component,
        List<Finding> findings)
    {
        if (FirstMatch(policy.BannedLicencePatterns, component.Licence) is { } banned)
        {
            findings.Add(Finding.At(
                Message.PolicyRelativePath,
                Message.Dep005Native(component.Id, component.Licence, banned)));
        }
        else if (!policy.AllowedLicences.Contains(component.Licence, StringComparer.Ordinal))
        {
            findings.Add(Finding.At(
                Message.PolicyRelativePath,
                Message.Dep004Native(component.Id, component.Licence, policy.AllowedLicenceList)));
        }
    }

    /// <summary>
    /// One attested crate's licence. A crate attestation may be a CONJUNCTION — the tree ADR-019
    /// measured reaches <c>unicode-ident</c>, whose <c>(MIT OR Apache-2.0) AND Unicode-3.0</c> is
    /// relied on as <c>MIT AND Unicode-3.0</c> — so every conjunct is checked on its own. A
    /// conjunction grants only what all of its parts grant, which is why one banned conjunct bans
    /// the whole row rather than being outvoted by the others.
    /// </summary>
    private static void CheckCrateLicence(
        DependencyPolicy policy,
        NativeComponent component,
        CrateAttestation crate,
        List<Finding> findings)
    {
        IReadOnlyList<string> conjuncts = SpdxExpression.Conjuncts(crate.Licence);
        foreach (string conjunct in conjuncts)
        {
            if (FirstMatch(policy.BannedLicencePatterns, conjunct) is { } banned)
            {
                findings.Add(Finding.At(
                    Message.PolicyRelativePath,
                    Message.Dep005Crate(component.Id, crate.Name, crate.Version, crate.Licence, banned)));
                return;
            }
        }

        if (conjuncts.Count == 0 || !conjuncts.All(conjunct => policy.AllowedLicences.Contains(conjunct, StringComparer.Ordinal)))
        {
            findings.Add(Finding.At(
                Message.PolicyRelativePath,
                Message.Dep004Crate(
                    component.Id,
                    crate.Name,
                    crate.Version,
                    crate.Licence,
                    policy.AllowedLicenceList)));
        }
    }

    /// <summary>
    /// The licences of what is compiled into a prebuilt library. A banned family fails whatever is
    /// written beside it. A licence that is only not on the list needs its reason in the entry: a package
    /// brings its library whole, so the choice is to say it or to leave the package. A project that is in
    /// no library is not asked, which is the point of having looked.
    /// </summary>
    private static void CheckPackagedLicences(DependencyPolicy policy, List<Finding> findings)
    {
        foreach (PackagedNative entry in policy.PackagedNatives)
        {
            foreach (PackagedPart part in entry.Parts.Where(static part => part.In.Count > 0))
            {
                foreach (string conjunct in SpdxExpression.Conjuncts(part.Licence))
                {
                    // An exception is part of the licence: GPL-3.0-or-later WITH GCC-exception-3.1 lets a
                    // library compiled with GCC go out under its own terms, and the plain GPL does not.
                    bool excepted = conjunct.Contains(" WITH ", StringComparison.Ordinal);
                    if (!excepted && FirstMatch(policy.BannedLicencePatterns, conjunct) is { } banned)
                    {
                        findings.Add(Finding.At(
                            Message.PolicyRelativePath,
                            Message.Dep005Packaged(entry.Id, part.Name, part.Licence, banned)));
                    }
                    else if (part.OffListReason.Length == 0
                        && !policy.AllowedLicences.Contains(conjunct, StringComparer.Ordinal))
                    {
                        findings.Add(Finding.At(
                            Message.PolicyRelativePath,
                            Message.Dep004Packaged(entry.Id, part.Name, conjunct, policy.AllowedLicenceList)));
                    }
                }
            }
        }
    }

    /// <summary>
    /// Holds the record to the libraries in the restored packages. Every library a <c>src/</c> project
    /// takes from a package is measured, at the version that is resolved (DEP020); a project recorded
    /// as absent leaves no trace in any of them, and one recorded as present leaves one on each of its
    /// platforms (DEP019).
    /// </summary>
    private static void CheckPackagedNatives(DependencyPolicy policy, NativeInventory native, List<Finding> findings)
    {
        foreach (NativePackage package in native.Packages)
        {
            PackagedNative? entry = policy.PackagedNatives.FirstOrDefault(entry =>
                entry.Packages.Contains(package.Id, StringComparer.OrdinalIgnoreCase));
            if (entry is null)
            {
                findings.Add(Finding.At(
                    package.LockFile,
                    Message.Dep020(package.LockFile, package.Id, package.Version)));
            }
            else if (!string.Equals(entry.Version, package.Version, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(Finding.At(
                    package.LockFile,
                    Message.Dep020Version(package.LockFile, package.Id, package.Version, entry.Id, entry.Version)));
            }
        }

        foreach (PackagedNative entry in policy.PackagedNatives)
        {
            NativeImage[] images =
                [.. native.Images.Where(image => string.Equals(image.Library, entry.Id, StringComparison.Ordinal))];
            foreach (PackagedPart part in entry.Parts.Where(static part => part.Probes.Count > 0))
            {
                foreach (NativeImage image in images
                    .Where(image => !part.In.Contains(image.Family, StringComparer.Ordinal)))
                {
                    if (part.Probes.FirstOrDefault(image.Found.Contains) is { } probe)
                    {
                        findings.Add(Finding.At(
                            Message.PolicyRelativePath,
                            Message.Dep019Present(entry.Id, part.Name, image.File, probe)));
                    }
                }

                foreach (string family in part.In)
                {
                    NativeImage[] own =
                        [.. images.Where(image => string.Equals(image.Family, family, StringComparison.Ordinal))];
                    if (own.Length > 0 && !own.Any(image => part.Probes.Any(image.Found.Contains)))
                    {
                        findings.Add(Finding.At(
                            Message.PolicyRelativePath,
                            Message.Dep019Absent(entry.Id, part.Name, family)));
                    }
                }
            }
        }
    }

    /// <summary>Whether one locked crate came from one component's own lock file.</summary>
    private static bool Resolves(NativeComponent component, LockedCrate crate) =>
        string.Equals(crate.Component, component.Id, StringComparison.Ordinal)
        && string.Equals(crate.LockFile, component.CargoLock, StringComparison.Ordinal);

    /// <summary>Whether one snapshot row came from one component's own licence snapshot.</summary>
    private static bool Describes(NativeComponent component, CrateLicenceRow row) =>
        string.Equals(row.Component, component.Id, StringComparison.Ordinal)
        && string.Equals(row.Snapshot, component.CrateLicences, StringComparison.Ordinal);

    /// <summary>
    /// Whether one manifest row is part of one entry's record. Both halves matter: the row's
    /// <c>name</c> column is the entry id (one manifest describes two components today), and the
    /// file it was read from is the manifest the entry points the SBOM at.
    /// </summary>
    private static bool Describes(VendoredAsset asset, VendoredFile row) =>
        string.Equals(row.Component, asset.Id, StringComparison.Ordinal)
        && string.Equals(row.Manifest, asset.Manifest, StringComparison.Ordinal);

    private static bool IsCiOnly(DependencyPolicy policy, string id) =>
        policy.CiOnlyTools.Any(tool => Matches(tool.Patterns, id));

    private static bool Matches(IEnumerable<string> patterns, string value) =>
        patterns.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, value, ignoreCase: true));

    private static string? FirstMatch(IEnumerable<string> patterns, string value) =>
        patterns.FirstOrDefault(pattern =>
            FileSystemName.MatchesSimpleExpression(pattern, value, ignoreCase: true));

    /// <summary>A lock file can omit <c>resolved</c>; say so rather than printing an empty version.</summary>
    private static string Version(string version) => version.Length == 0 ? "(no resolved version)" : version;
}
