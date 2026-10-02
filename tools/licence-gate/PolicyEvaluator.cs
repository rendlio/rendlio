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
    internal static IReadOnlyList<Finding> Evaluate(
        DependencyPolicy policy,
        DependencyGraph graph,
        IReadOnlyDictionary<string, NuspecLicence> observed,
        bool requireNuspec)
    {
        var findings = new List<Finding>();

        CheckAllowedLicences(policy, findings);
        CheckCiOnlyTools(policy, graph, findings);
        CheckResolvedPackages(policy, graph, observed, requireNuspec, findings);
        CheckRestrictions(policy, graph, findings);
        CheckPins(policy, graph, findings);
        CheckStaleEntries(policy, graph, findings);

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
