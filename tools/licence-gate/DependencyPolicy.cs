namespace Rendlio.Tools.LicenceGate;

/// <summary>Where a package is allowed to appear in the dependency graph.</summary>
internal enum Restriction
{
    /// <summary>Anywhere, including projects that ship to a consumer.</summary>
    None,

    /// <summary>Never in the graph of a <c>src/</c> project — test-only and tool-only packages.</summary>
    NotInSrc,

    /// <summary>Only in the graphs of the projects the entry lists. The FS-00 §5 harness exception.</summary>
    ProjectsOnly,
}

/// <summary>
/// One recorded dependency: the licence check FS-00 §5 requires, in machine-checkable form.
/// <see cref="Evidence"/> is the human attestation — where the licence was read from — and is
/// mandatory because a package whose nuspec carries no SPDX expression can be admitted no other
/// way.
/// </summary>
internal sealed record PolicyPackage(
    string Id,
    string Licence,
    string Evidence,
    Restriction Restriction,
    IReadOnlyList<string> Projects,
    string? Why)
{
    /// <summary>The restriction as it appears in the policy file (used in failure messages).</summary>
    internal string RestrictionToken => Restriction switch
    {
        Restriction.NotInSrc => "not-in-src",
        Restriction.ProjectsOnly => "projects-only",
        _ => "none",
    };
}

/// <summary>
/// A tool the pipeline invokes but never references. veraPDF (GPL) and CycloneDX (a
/// <c>DotnetTool</c> package) both belong here: their licences are recorded for the audit
/// trail, and the gate asserts that neither ever becomes a NuGet dependency of anything.
/// </summary>
internal sealed record CiOnlyTool(
    string Id,
    IReadOnlyList<string> Patterns,
    string Licence,
    string Evidence,
    string? Why);

/// <summary>
/// <c>spec/dependency-policy.json</c>, parsed. Encodes FS-00 §5 (allowed licences, banned
/// licences, banned package ids), the two documented FS-12 §15.6 exceptions, the vendored
/// non-NuGet components of <c>docs/DEVELOPMENT.md</c> §5, the native crate trees of
/// FS-11 §5 / FS-12 §15.1, and what the prebuilt native libraries inside NuGet packages hold.
/// </summary>
internal sealed record DependencyPolicy(
    IReadOnlyList<string> AllowedLicences,
    IReadOnlyList<string> BannedLicencePatterns,
    IReadOnlyList<string> BannedPackagePatterns,
    IReadOnlyList<CiOnlyTool> CiOnlyTools,
    IReadOnlyList<VendoredAsset> VendoredAssets,
    IReadOnlyList<NativeComponent> NativeComponents,
    IReadOnlyList<PolicyPackage> Packages)
{
    /// <summary>The prebuilt native libraries, and what each is compiled from.</summary>
    internal IReadOnlyList<PackagedNative> PackagedNatives { get; init; } = [];

    /// <summary>The allowed licences as they appear in a DEP004 message.</summary>
    internal string AllowedLicenceList => string.Join(", ", AllowedLicences);

    /// <summary>
    /// The entry for <paramref name="id"/>, or <see langword="null"/>. NuGet ids are
    /// case-insensitive, so the lookup is too.
    /// </summary>
    internal PolicyPackage? Find(string id) =>
        Packages.FirstOrDefault(package => string.Equals(package.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>This policy with one extra package entry (used by the self-test to inject violations).</summary>
    internal DependencyPolicy With(PolicyPackage package) => this with { Packages = [.. Packages, package] };
}
