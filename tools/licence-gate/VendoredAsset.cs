namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// One third-party component that arrived as files in this tree rather than as a NuGet package —
/// the class <c>docs/DEVELOPMENT.md</c> §5 calls "attribution-compliant vendoring", which it
/// requires to be recorded "in an ADR + SBOM". Nothing in the package graph can see such a
/// component: it is in no <c>packages.lock.json</c>, no pin, and no CycloneDX run over the
/// solution, so without an entry here it ships in no bill of materials and is checked by no gate.
/// </summary>
/// <param name="Id">
/// The component's name in a bill of materials, and the value its manifest rows carry in their
/// <c>name</c> column — that equality is what lets the gate compare the two records.
/// </param>
/// <param name="Licence">SPDX id, checked against <c>allowedLicences</c> exactly as a package's is.</param>
/// <param name="Manifest">
/// Repo-relative path of the provenance record that enumerates the component's files with their
/// hashes and upstream coordinates. The SBOM merge reads its rows rather than re-deriving anything,
/// so the hash a consumer verifies has one source in this repo.
/// </param>
/// <param name="Paths">Repo-relative, forward-slashed paths this entry declares.</param>
/// <param name="Evidence">
/// Where the licence was read from — the FS-00 §5 "licence check recorded" requirement in machine
/// form. Mandatory for the same reason it is on a package: a font file carries no SPDX expression
/// anywhere in its bytes, so it can be admitted no other way.
/// </param>
/// <param name="Why">Optional note on what the component is for.</param>
internal sealed record VendoredAsset(
    string Id,
    string Licence,
    string Manifest,
    IReadOnlyList<string> Paths,
    string Evidence,
    string? Why);

/// <summary>
/// One row of a vendored component's provenance manifest: a file, its licence, and the fields a
/// CycloneDX component needs. Read, never computed — the bytes-match-the-record assertion belongs
/// to the owning project's own tests (<c>tests/Rendlio.Text.Tests/BundledAssetsTests.cs</c> hashes
/// every embedded resource against its row), and re-deriving a hash here would give the same claim
/// two sources.
/// </summary>
/// <param name="Component">The manifest's <c>name</c> column — matched against <see cref="VendoredAsset.Id"/>.</param>
/// <param name="Manifest">Repo-relative path of the manifest this row came from.</param>
/// <param name="Path">Repo-relative, forward-slashed path, resolved against the manifest's own directory.</param>
/// <param name="Version">The component release this file came from.</param>
/// <param name="Licence">The row's own SPDX id, cross-checked against the policy entry's (DEP011).</param>
/// <param name="Supplier">Who published it — CycloneDX <c>supplier.name</c>.</param>
/// <param name="Originator">Who authored it — CycloneDX <c>author</c>.</param>
/// <param name="Copyright">The copyright line, verbatim.</param>
/// <param name="UpstreamUrl">The upstream repository.</param>
/// <param name="UpstreamCommit">The commit the bytes were taken at.</param>
/// <param name="UpstreamPath">The path within that commit.</param>
/// <param name="Sha256">Lower-case hex SHA-256 of the file, as the manifest records it.</param>
internal sealed record VendoredFile(
    string Component,
    string Manifest,
    string Path,
    string Version,
    string Licence,
    string Supplier,
    string Originator,
    string Copyright,
    string UpstreamUrl,
    string UpstreamCommit,
    string UpstreamPath,
    string Sha256);

/// <summary>
/// What the filesystem says about the vendored half of the policy: which declared paths are really
/// there, what the manifests record, and which vendorable binaries exist whether declared or not.
/// Facts only — every judgment about them is <see cref="PolicyEvaluator"/>'s, which is what keeps
/// the evaluation pure and lets <see cref="SelfTest"/> inject a violation the tree does not have.
/// </summary>
/// <param name="Files">
/// Repo-relative paths the scanner observed, gathered by listing directories and comparing names
/// ORDINALLY rather than by asking the filesystem whether a path exists. On Windows
/// <c>File.Exists</c> answers yes to a differently-cased name and on the Linux runner it answers
/// no, so a case-only drift would pass every local gate and fail CI — the
/// <c>docs/DEVELOPMENT.md</c> §6 row-2 hazard, made a finding instead of a surprise.
/// </param>
/// <param name="ManifestRows">Every row of every manifest the policy names, in file order.</param>
/// <param name="VendorableBinaries">
/// Every file under <c>src/</c> whose extension is one only vendoring produces
/// (<see cref="VendoredAssetScanner.VendorableExtensions"/>), declared or not. The inverse check
/// reads off this: an undeclared one is DEP015.
/// </param>
internal sealed record VendoredInventory(
    IReadOnlyList<string> Files,
    IReadOnlyList<VendoredFile> ManifestRows,
    IReadOnlyList<string> VendorableBinaries)
{
    /// <summary>An empty inventory — the starting point for a self-test scenario.</summary>
    internal static VendoredInventory Empty { get; } = new([], [], []);

    /// <summary>This inventory plus <paramref name="binaries"/> (used by the self-test to inject violations).</summary>
    internal VendoredInventory WithBinaries(params string[] binaries) =>
        this with { VendorableBinaries = [.. VendorableBinaries, .. binaries] };

    /// <summary>This inventory plus <paramref name="rows"/> (used by the self-test to inject violations).</summary>
    internal VendoredInventory WithRows(params VendoredFile[] rows) =>
        this with { ManifestRows = [.. ManifestRows, .. rows] };
}
