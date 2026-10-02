namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// One package appearing in one project's resolved graph, as recorded by that project's
/// <c>packages.lock.json</c>. Transitive entries count exactly as much as direct ones: a
/// licence arrives through the graph, not through the project file.
/// </summary>
/// <param name="ProjectDirectory">Repo-relative, forward-slashed project directory, e.g. <c>src/Rendlio.Text</c>.</param>
/// <param name="LockFile">Repo-relative path of the lock file this came from (findings are attributed to it).</param>
/// <param name="TargetFramework">The lock file's framework key, e.g. <c>net10.0</c>.</param>
/// <param name="Id">Package id, in the casing the lock file uses.</param>
/// <param name="Version">Resolved version, or the empty string when the lock file omits one.</param>
internal sealed record PackageUse(
    string ProjectDirectory,
    string LockFile,
    string TargetFramework,
    string Id,
    string Version)
{
    /// <summary>True when the consuming project ships to a consumer (anything under <c>src/</c>).</summary>
    internal bool IsSrcProject => ProjectDirectory.StartsWith("src/", StringComparison.Ordinal);

    /// <summary>Cache key for the nuspec cross-check: <c>id/version</c>, lowercased invariantly.</summary>
    internal string CacheKey => NuspecLicence.KeyFor(Id, Version);
}

/// <summary>
/// One <c>PackageVersion</c> pin from <c>Directory.Packages.props</c>. Pins are policed as well
/// as resolved packages: a pin is where the reviewer decides, and central transitive pinning
/// (<c>CentralPackageTransitivePinningEnabled</c>) means a pin can enter the graph the moment
/// anything in the repo requests that id.
/// </summary>
internal sealed record PinnedPackage(string Id, string Version);

/// <summary>Everything the gate polices: the resolved graph of every project, plus the pins.</summary>
internal sealed record DependencyGraph(IReadOnlyList<PackageUse> Uses, IReadOnlyList<PinnedPackage> Pins)
{
    /// <summary>An empty graph — the starting point the self-test scenarios build on.</summary>
    internal static DependencyGraph Empty { get; } = new([], []);

    /// <summary>This graph plus <paramref name="uses"/> (used by the self-test to inject violations).</summary>
    internal DependencyGraph With(params PackageUse[] uses) => this with { Uses = [.. Uses, .. uses] };

    /// <summary>This graph plus <paramref name="pins"/> (used by the self-test to inject violations).</summary>
    internal DependencyGraph WithPins(params PinnedPackage[] pins) => this with { Pins = [.. Pins, .. pins] };
}
