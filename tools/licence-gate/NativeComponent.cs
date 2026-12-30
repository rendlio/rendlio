namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// One third-party crate a native component's build resolves, as the policy attests it. The
/// analogue of a <see cref="PolicyPackage"/> for the half of the supply chain <c>cargo</c> owns:
/// no <c>packages.lock.json</c> mentions a crate, no <c>Directory.Packages.props</c> pins one, and
/// <c>dotnet-CycloneDX</c> enumerates the NuGet graph, so without a row here a crate that links
/// into a shipped native library is checked by nothing and appears in no bill of materials.
/// </summary>
/// <param name="Name">The crate name, as <c>Cargo.lock</c> spells it.</param>
/// <param name="Version">The exact resolved version — a crate tree is locked, never ranged.</param>
/// <param name="Licence">
/// The ONE alternative of the crate's own SPDX expression that Rendlio relies on, or a conjunction
/// of them when the crate's expression is one (<c>unicode-ident</c> is
/// <c>(MIT OR Apache-2.0) AND Unicode-3.0</c>, and what is relied on there is <c>MIT AND
/// Unicode-3.0</c>). Every conjunct is held to <c>allowedLicences</c> and
/// <c>bannedLicencePatterns</c> exactly as a package's recorded licence is.
/// </param>
internal sealed record CrateAttestation(string Name, string Version, string Licence)
{
    /// <summary>
    /// False for a crate that the lock file resolves and no shipped library contains: one for another
    /// platform, or one that only runs while the library is built. It is attested like the others, and
    /// a release's bill of materials leaves it out.
    /// </summary>
    internal bool Linked { get; init; } = true;

    /// <summary>
    /// Identity within one component's attestation: <c>name/version</c>. Rows are ordered and
    /// duplicate-checked on this rather than on the name, because one crate at two versions is an
    /// ordinary state of a crate tree and the two versions can be licensed differently.
    /// </summary>
    internal string Key => $"{Name}/{Version}";
}

/// <summary>
/// One native library this repo builds and ships, and the crate tree behind it.
/// <para>
/// FS-11 §5.1 and §5.3 put a Rust <c>cdylib</c> — <c>rendlio-recalc-shim</c> — into
/// <c>runtimes/&lt;rid&gt;/native/</c>, built by Rendlio CI from a pinned upstream tag with a
/// checked-in <c>Cargo.lock</c> (FS-12 §15.1). A crate tree is a dependency graph in every sense
/// FS-00 §5 cares about and in none that the NuGet half can see, which is the same gap
/// <see cref="VendoredAsset"/> closes for files: a component no mechanism enumerates is a
/// component nothing checks.
/// </para>
/// </summary>
/// <param name="Id">
/// The component's name in a bill of materials, and the crate name the shim's own manifest
/// declares.
/// </param>
/// <param name="Licence">
/// The SPDX id Rendlio relies on for the pinned upstream this component wraps — the option taken
/// out of the upstream's own disjunction, with the reason in <see cref="Evidence"/>.
/// </param>
/// <param name="UpstreamUrl">The upstream repository the pin names.</param>
/// <param name="UpstreamTag">The exact upstream tag. A range is not a pin (FS-12 §15.1).</param>
/// <param name="UpstreamCommit">The commit that tag resolved to when the licence was read.</param>
/// <param name="CargoLock">
/// Repo-relative path of the committed <c>Cargo.lock</c>. It is an INPUT the gate reads, so an
/// absent or malformed one is DEP001 and no verdict — the same convention a
/// <see cref="VendoredAsset.Manifest"/> gets.
/// </param>
/// <param name="CrateLicences">
/// Repo-relative path of the committed licence snapshot (the shape <c>cargo license --json</c>
/// writes): one row per crate carrying the SPDX expression the crate itself declares. It is to a
/// crate what a restored package's nuspec is to a package — the automated half of the check, and
/// the record DEP011 holds the attestation against.
/// </param>
/// <param name="Rids">The runtime identifiers this native library ships for.</param>
/// <param name="Crates">
/// Every crate the <c>Cargo.lock</c> resolves, attested. Fail-closed: a crate the lock names and
/// this list does not is DEP003, and a row this list carries and the lock does not is DEP010.
/// </param>
/// <param name="Evidence">
/// Where the licence was read from — the FS-00 §5 "licence check recorded" requirement in machine
/// form, and mandatory for the reason it is on every other entry.
/// </param>
/// <param name="Why">Optional note on what the component is for.</param>
internal sealed record NativeComponent(
    string Id,
    string Licence,
    string UpstreamUrl,
    string UpstreamTag,
    string UpstreamCommit,
    string CargoLock,
    string CrateLicences,
    IReadOnlyList<string> Rids,
    IReadOnlyList<CrateAttestation> Crates,
    string Evidence,
    string? Why)
{
    /// <summary>
    /// The Rust release the library is built with. Its standard library is compiled in with the crates
    /// and is in no lock file.
    /// </summary>
    internal string RustVersion { get; init; } = "";
}

/// <summary>
/// One crate a committed <c>Cargo.lock</c> resolves — the crate half of a <see cref="PackageUse"/>.
/// </summary>
/// <param name="Component">The <see cref="NativeComponent.Id"/> whose lock file this came from.</param>
/// <param name="LockFile">Repo-relative path of that lock file (findings are attributed to it).</param>
/// <param name="Name">The crate name.</param>
/// <param name="Version">The exact resolved version.</param>
internal sealed record LockedCrate(string Component, string LockFile, string Name, string Version)
{
    /// <summary>Identity within one component's tree: a crate may appear twice at two versions.</summary>
    internal string Key => $"{Name}/{Version}";
}

/// <summary>
/// One row of a committed crate-licence snapshot: what the crate says about its own licence. The
/// crate half of <see cref="NuspecLicence"/>, and separate from it because Cargo's
/// <c>license</c> field admits two spellings NuGet's never produced — the legacy slash form
/// (<c>MIT/Apache-2.0</c>) and real conjunctions (<c>(MIT OR Apache-2.0) AND Unicode-3.0</c>).
/// </summary>
/// <param name="Component">The <see cref="NativeComponent.Id"/> whose snapshot this came from.</param>
/// <param name="Snapshot">Repo-relative path of that snapshot.</param>
/// <param name="Name">The crate name.</param>
/// <param name="Version">The exact version the row describes.</param>
/// <param name="Expression">
/// The crate's own SPDX expression, or <see langword="null"/> when it declares none — a crate that
/// carries only a <c>license-file</c> has nothing machine-comparable, and cannot satisfy FS-00 §5
/// under any attestation (DEP012).
/// </param>
internal sealed record CrateLicenceRow(
    string Component,
    string Snapshot,
    string Name,
    string Version,
    string? Expression)
{
    /// <summary>Identity within one component's snapshot — the key <see cref="LockedCrate.Key"/> joins on.</summary>
    internal string Key => $"{Name}/{Version}";

    /// <summary>True when the crate declares no SPDX expression at all.</summary>
    internal bool DeclaresNothing => string.IsNullOrWhiteSpace(Expression);

    /// <summary>
    /// True when <paramref name="recorded"/> is a set of licences this crate's own expression is
    /// satisfied by. See <see cref="SpdxExpression.IsSatisfiedBy"/> for the evaluation.
    /// </summary>
    internal bool Permits(string recorded) =>
        Expression is null || SpdxExpression.IsSatisfiedBy(Expression, recorded);
}

/// <summary>
/// What the filesystem says about the native half of the policy: which crates the committed lock
/// files resolve, what the committed licence snapshots declare about them, and every
/// <c>Cargo.lock</c> the sweep reaches, whether an entry names it or not. Facts
/// only, and the scanner's scope is the only judgment in them: what a fact MEANS is
/// <see cref="PolicyEvaluator"/>'s, which is what lets <see cref="SelfTest"/> inject a crate tree
/// this repo does not have.
/// </summary>
/// <param name="LockedCrates">Every crate every named <c>Cargo.lock</c> resolves, in file order.</param>
/// <param name="LicenceRows">Every row of every named licence snapshot, in file order.</param>
/// <param name="CargoLockFiles">
/// Every <c>Cargo.lock</c> the sweep reached, declared or not — the whole tree. The inverse check reads off this: an
/// undeclared one is DEP017, which is what makes the first commit of a native component turn the
/// whole section on rather than leaving it a place to write things down.
/// </param>
internal sealed record NativeInventory(
    IReadOnlyList<LockedCrate> LockedCrates,
    IReadOnlyList<CrateLicenceRow> LicenceRows,
    IReadOnlyList<string> CargoLockFiles)
{
    /// <summary>The restored packages of <c>src/</c> projects that have a native library in them.</summary>
    internal IReadOnlyList<NativePackage> Packages { get; init; } = [];

    /// <summary>Those libraries, with the recorded texts each one contains.</summary>
    internal IReadOnlyList<NativeImage> Images { get; init; } = [];

    /// <summary>An empty inventory — the starting point for a self-test scenario.</summary>
    internal static NativeInventory Empty { get; } = new([], [], []);

    /// <summary>This inventory plus <paramref name="crates"/> (used by the self-test to inject violations).</summary>
    internal NativeInventory WithCrates(params LockedCrate[] crates) =>
        this with { LockedCrates = [.. LockedCrates, .. crates] };

    /// <summary>This inventory plus <paramref name="rows"/> (used by the self-test to inject violations).</summary>
    internal NativeInventory WithRows(params CrateLicenceRow[] rows) =>
        this with { LicenceRows = [.. LicenceRows, .. rows] };

    /// <summary>This inventory plus <paramref name="locks"/> (used by the self-test to inject violations).</summary>
    internal NativeInventory WithLockFiles(params string[] locks) =>
        this with { CargoLockFiles = [.. CargoLockFiles, .. locks] };
}
